using System.Text.Json.Serialization;

namespace Tsdm.Core;

/// <summary>A named server connection stored in Registered Servers (P2-004 §5). The profile never holds a
/// password; a remembered password lives in the keyring under the DLG-001 key.</summary>
public sealed class RegisteredServer
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Registered server name: the friendly name shown in the tree (defaults to the server name).</summary>
    public string Name { get; set; } = "";

    public string Description { get; set; } = "";

    public ConnectionProfile Profile { get; set; } = new("", "");
}

/// <summary>A server group under <c>Local Server Groups</c>; groups nest (P2-004 §4, §5).</summary>
public sealed class RegisteredServerGroup
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Name { get; set; } = "";

    public string Description { get; set; } = "";

    public List<RegisteredServerGroup> Groups { get; set; } = [];

    public List<RegisteredServer> Servers { get; set; } = [];

    /// <summary>The servers of this group, optionally including every nested group (depth first), for
    /// group-wide actions such as Object Explorer (connect all) and multi-server queries (P2-004 §6, §7.7).</summary>
    public IEnumerable<RegisteredServer> ServersIn(bool recursive)
    {
        foreach (var server in Servers)
            yield return server;
        if (!recursive)
            yield break;
        foreach (var group in Groups)
        {
            foreach (var server in group.ServersIn(recursive: true))
                yield return server;
        }
    }

    /// <summary>This group and every nested group, depth first.</summary>
    public IEnumerable<RegisteredServerGroup> SelfAndDescendants()
    {
        yield return this;
        foreach (var group in Groups)
        {
            foreach (var nested in group.SelfAndDescendants())
                yield return nested;
        }
    }

    [JsonIgnore]
    public bool IsEmpty => Groups.Count == 0 && Servers.Count == 0;
}

/// <summary>Registered Servers storage in <c>$XDG_CONFIG_HOME/tsdm/registered-servers.json</c> (P2-004 §7.8).
/// The root is the <c>Local Server Groups</c> node; every change is written immediately.</summary>
public sealed class RegisteredServerStore
{
    public const string FileName = "registered-servers.json";
    public const int MaximumNameLength = 128;
    private static readonly Setting<RegisteredServerGroup?> RootSetting = new("localServerGroups", null);
    private readonly SettingsStore _store;
    private readonly Action<string> _report;

    public RegisteredServerStore(AppPaths paths, Action<string> report)
    {
        _report = report;
        _store = new SettingsStore(paths, report, FileName);
        Root = new RegisteredServerGroup();
        Reload();
    }

    public string FilePath => _store.FilePath;

    /// <summary>The <c>Local Server Groups</c> node. Its name and description are not stored.</summary>
    public RegisteredServerGroup Root { get; private set; }

    /// <summary>Raised after every change or reload.</summary>
    public event EventHandler? Changed;

    public void Reload()
    {
        try
        {
            _store.Reload();
            Root = Normalize(_store.Get(RootSetting)) ?? new RegisteredServerGroup();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            _report(Localizer.CoreText("RegisteredServersStorageError", error.Message));
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public RegisteredServerGroup? FindGroup(Guid id) => Root.SelfAndDescendants().FirstOrDefault(group => group.Id == id);

    public RegisteredServer? FindServer(Guid id) =>
        Root.ServersIn(recursive: true).FirstOrDefault(server => server.Id == id);

    /// <summary>The group that holds a group or server, or null for the root and unknown ids.</summary>
    public RegisteredServerGroup? ParentOf(Guid id) =>
        Root.SelfAndDescendants().FirstOrDefault(group =>
            group.Groups.Any(child => child.Id == id) || group.Servers.Any(server => server.Id == id));

    /// <summary>Creates a group under <paramref name="parent"/>. Names are unique among sibling groups.</summary>
    public RegisteredServerGroup AddGroup(RegisteredServerGroup parent, string name, string description = "")
    {
        var trimmed = ValidateName(name);
        EnsureUniqueGroup(parent, trimmed, except: null);
        var group = new RegisteredServerGroup { Name = trimmed, Description = description.Trim() };
        Commit(() => Require(parent).Groups.Add(group));
        return group;
    }

    public void UpdateGroup(RegisteredServerGroup group, string name, string description)
    {
        var trimmed = ValidateName(name);
        if (ParentOf(group.Id) is { } parent)
            EnsureUniqueGroup(parent, trimmed, group.Id);
        Commit(() =>
        {
            var target = Require(group);
            target.Name = trimmed;
            target.Description = description.Trim();
        });
    }

    /// <summary>Registers a server under <paramref name="parent"/>. Names are unique among sibling servers.</summary>
    public RegisteredServer AddServer(RegisteredServerGroup parent, string name, string description, ConnectionProfile profile)
    {
        var trimmed = ValidateName(name);
        EnsureUniqueServer(parent, trimmed, except: null);
        var server = new RegisteredServer
        {
            Name = trimmed,
            Description = description.Trim(),
            Profile = ConnectionHistory.StripSecrets(profile)
        };
        Commit(() => Require(parent).Servers.Add(server));
        return server;
    }

    public void UpdateServer(RegisteredServer server, string name, string description, ConnectionProfile profile)
    {
        var trimmed = ValidateName(name);
        if (ParentOf(server.Id) is { } parent)
            EnsureUniqueServer(parent, trimmed, server.Id);
        Commit(() =>
        {
            var target = Require(server);
            target.Name = trimmed;
            target.Description = description.Trim();
            target.Profile = ConnectionHistory.StripSecrets(profile);
        });
    }

    /// <summary>Renames a group or server (F2, P2-004 §8).</summary>
    public void Rename(Guid id, string name)
    {
        if (FindGroup(id) is { } group && group != Root)
            UpdateGroup(group, name, group.Description);
        else if (FindServer(id) is { } server)
            UpdateServer(server, name, server.Description, server.Profile);
    }

    /// <summary>Deletes a group with all of its content, or a server (P2-004 §7.3).</summary>
    public bool Delete(Guid id)
    {
        if (ParentOf(id) is not { } parent)
            return false;
        Commit(() =>
        {
            parent.Groups.RemoveAll(group => group.Id == id);
            parent.Servers.RemoveAll(server => server.Id == id);
        });
        return true;
    }

    /// <summary>True when <paramref name="id"/> can move into <paramref name="target"/>: a group never moves
    /// into itself or one of its descendants, and the name must be free among the target's children.</summary>
    public bool CanMove(Guid id, RegisteredServerGroup target)
    {
        if (ParentOf(id) is not { } parent || FindGroup(target.Id) is not { } destination)
            return false;
        if (FindServer(id) is { } server)
            return destination == parent || !destination.Servers.Any(other => SameName(other.Name, server.Name));
        if (FindGroup(id) is not { } group || group.SelfAndDescendants().Contains(destination))
            return false;
        return destination == parent || !destination.Groups.Any(other => SameName(other.Name, group.Name));
    }

    /// <summary>Moves a group or server into another group (Move To..., drag and drop, P2-004 §7.4).</summary>
    public void Move(Guid id, RegisteredServerGroup target)
    {
        if (ParentOf(id) is not { } parent || FindGroup(target.Id) is not { } destination)
            throw new InvalidOperationException(Localizer.CoreText("RegisteredServersMissing"));
        if (destination == parent)
            return;
        if (!CanMove(id, destination))
        {
            if (FindGroup(id) is { } moving && moving.SelfAndDescendants().Contains(destination))
                throw new InvalidOperationException(Localizer.CoreText("RegisteredServersMoveIntoSelf", moving.Name));
            var name = FindServer(id)?.Name ?? FindGroup(id)?.Name ?? "";
            throw new InvalidOperationException(Localizer.CoreText("RegisteredServersDuplicateName", name));
        }
        Commit(() =>
        {
            if (parent.Servers.FirstOrDefault(server => server.Id == id) is { } server)
            {
                parent.Servers.Remove(server);
                destination.Servers.Add(server);
            }
            else if (parent.Groups.FirstOrDefault(group => group.Id == id) is { } group)
            {
                parent.Groups.Remove(group);
                destination.Groups.Add(group);
            }
        });
    }

    /// <summary>Imports an export file into <paramref name="target"/> (P2-004 §7.6). A group whose name is
    /// already used among the target's groups is merged into that group; a server whose name is already used
    /// asks <paramref name="overwrite"/> (with the group that holds it), which replaces it (keeping its id) or
    /// skips it. One write at the end.</summary>
    public RegisteredServerImportResult Import(RegisteredServerGroup target, RegisteredServerExportFile file,
        Func<RegisteredServerGroup, string, bool> overwrite)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(overwrite);
        var destination = Require(target);
        int groupsAdded = 0, serversAdded = 0, replaced = 0, skipped = 0;
        Commit(() => Merge(destination, file.Groups, file.Servers));
        return new RegisteredServerImportResult(groupsAdded, serversAdded, replaced, skipped);

        void Merge(RegisteredServerGroup into, IEnumerable<RegisteredServerGroup> groups, IEnumerable<RegisteredServer> servers)
        {
            foreach (var server in servers.Where(server => server is not null && !string.IsNullOrWhiteSpace(server.Name) &&
                server.Profile is not null && !string.IsNullOrWhiteSpace(server.Profile.Server)))
            {
                var name = Clip(server.Name);
                var profile = ConnectionHistory.StripSecrets(server.Profile);
                if (into.Servers.FirstOrDefault(other => SameName(other.Name, name)) is { } existing)
                {
                    if (overwrite(into, name))
                    {
                        existing.Description = server.Description?.Trim() ?? "";
                        existing.Profile = profile;
                        replaced++;
                    }
                    else
                    {
                        skipped++;
                    }
                    continue;
                }
                into.Servers.Add(new RegisteredServer { Name = name, Description = server.Description?.Trim() ?? "", Profile = profile });
                serversAdded++;
            }
            foreach (var group in groups.Where(group => group is not null && !string.IsNullOrWhiteSpace(group.Name)))
            {
                var name = Clip(group.Name);
                var child = into.Groups.FirstOrDefault(other => SameName(other.Name, name));
                if (child is null)
                {
                    child = new RegisteredServerGroup { Name = name, Description = group.Description?.Trim() ?? "" };
                    into.Groups.Add(child);
                    groupsAdded++;
                }
                Merge(child, group.Groups ?? [], group.Servers ?? []);
            }
        }

        static string Clip(string name)
        {
            var trimmed = name.Trim();
            return trimmed.Length > MaximumNameLength ? trimmed[..MaximumNameLength] : trimmed;
        }
    }

    /// <summary>The existing servers an import into <paramref name="target"/> would overwrite, with the group
    /// that holds each, in import order; lets the caller ask before <see cref="Import"/> (P2-004 §7.6).</summary>
    public IReadOnlyList<(RegisteredServerGroup Group, RegisteredServer Server)> FindImportConflicts(
        RegisteredServerGroup target, RegisteredServerExportFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        var conflicts = new List<(RegisteredServerGroup, RegisteredServer)>();
        Visit(Require(target), file.Groups, file.Servers);
        return conflicts;

        void Visit(RegisteredServerGroup? into, IEnumerable<RegisteredServerGroup> groups, IEnumerable<RegisteredServer> servers)
        {
            if (into is null)
                return;
            foreach (var server in servers.Where(server => server is not null && !string.IsNullOrWhiteSpace(server.Name)))
            {
                if (into.Servers.FirstOrDefault(other => SameName(other.Name, server.Name)) is { } existing)
                    conflicts.Add((into, existing));
            }
            foreach (var group in groups.Where(group => group is not null && !string.IsNullOrWhiteSpace(group.Name)))
                Visit(into.Groups.FirstOrDefault(other => SameName(other.Name, group.Name)), group.Groups ?? [], group.Servers ?? []);
        }
    }

    /// <summary>True when <paramref name="name"/> is free among the servers of <paramref name="parent"/>.</summary>
    public static bool IsServerNameAvailable(RegisteredServerGroup parent, string name, Guid? except = null) =>
        !parent.Servers.Any(server => server.Id != except && SameName(server.Name, name.Trim()));

    private static string ValidateName(string name)
    {
        var trimmed = name?.Trim() ?? "";
        if (trimmed.Length == 0)
            throw new InvalidOperationException(Localizer.CoreText("RegisteredServersNameRequired"));
        if (trimmed.Length > MaximumNameLength)
            throw new InvalidOperationException(Localizer.CoreText("RegisteredServersNameTooLong", MaximumNameLength));
        return trimmed;
    }

    private static void EnsureUniqueGroup(RegisteredServerGroup parent, string name, Guid? except)
    {
        if (parent.Groups.Any(group => group.Id != except && SameName(group.Name, name)))
            throw new InvalidOperationException(Localizer.CoreText("RegisteredServersDuplicateName", name));
    }

    private static void EnsureUniqueServer(RegisteredServerGroup parent, string name, Guid? except)
    {
        if (!IsServerNameAvailable(parent, name, except))
            throw new InvalidOperationException(Localizer.CoreText("RegisteredServersDuplicateName", name));
    }

    private static bool SameName(string first, string second) =>
        string.Equals(first.Trim(), second.Trim(), StringComparison.OrdinalIgnoreCase);

    private T Require<T>(T node) where T : class
    {
        var found = node switch
        {
            RegisteredServerGroup group => FindGroup(group.Id) == group,
            RegisteredServer server => FindServer(server.Id) == server,
            _ => false
        };
        return found ? node : throw new InvalidOperationException(Localizer.CoreText("RegisteredServersMissing"));
    }

    /// <summary>Applies a change and writes the whole tree; a failed write keeps the change in memory and
    /// reports the error.</summary>
    private void Commit(Action change)
    {
        change();
        try
        {
            _store.Set(RootSetting, Root);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            _report(Localizer.CoreText("RegisteredServersStorageError", error.Message));
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Drops invalid entries from a file edited by hand and gives missing ids new values.</summary>
    private static RegisteredServerGroup? Normalize(RegisteredServerGroup? group)
    {
        if (group is null)
            return null;
        var seen = new HashSet<Guid>();
        Visit(group);
        return group;

        void Visit(RegisteredServerGroup current)
        {
            if (current.Id == Guid.Empty || !seen.Add(current.Id))
                current.Id = Guid.NewGuid();
            current.Name ??= "";
            current.Description ??= "";
            current.Groups = (current.Groups ?? []).Where(child => child is not null && !string.IsNullOrWhiteSpace(child.Name)).ToList();
            current.Servers = (current.Servers ?? []).Where(server => server is not null && !string.IsNullOrWhiteSpace(server.Name) &&
                server.Profile is not null && !string.IsNullOrWhiteSpace(server.Profile.Server)).ToList();
            foreach (var server in current.Servers)
            {
                if (server.Id == Guid.Empty || !seen.Add(server.Id))
                    server.Id = Guid.NewGuid();
                server.Description ??= "";
            }
            foreach (var child in current.Groups)
                Visit(child);
        }
    }
}
