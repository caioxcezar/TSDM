using System.Text.Json;

namespace Tsdm.Core;

/// <summary>A Registered Servers export file (P2-004 §7.5): the exported groups and servers. It never holds
/// passwords; with <see cref="RegisteredServerExchange.Export"/>'s <c>includeUserNames</c> off it holds no
/// user names either.</summary>
public sealed class RegisteredServerExportFile
{
    public const string FormatName = "tsdm-registered-servers";
    public const int CurrentVersion = 1;

    /// <summary>Empty unless the file says so, so other JSON files are not taken for exports.</summary>
    public string Format { get; set; } = "";

    public int Version { get; set; }

    public List<RegisteredServerGroup> Groups { get; set; } = [];

    public List<RegisteredServer> Servers { get; set; } = [];
}

/// <summary>What an import did (P2-004 §7.6).</summary>
public sealed record RegisteredServerImportResult(int GroupsAdded, int ServersAdded, int ServersReplaced, int ServersSkipped);

/// <summary>Export and Import of Registered Servers (P2-004 §7.5, §7.6, §10).</summary>
public static class RegisteredServerExchange
{
    /// <summary>The export file extension; TSDM writes JSON only †.</summary>
    public const string FileExtension = ".json";

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    /// <summary>Builds the export of a group or server. Exporting <c>Local Server Groups</c> exports its
    /// content; another group exports itself with its content. Copies get new ids; user names are kept
    /// only with <paramref name="includeUserNames"/>.</summary>
    public static RegisteredServerExportFile Export(RegisteredServerStore store, Guid id, bool includeUserNames)
    {
        ArgumentNullException.ThrowIfNull(store);
        var file = new RegisteredServerExportFile
        {
            Format = RegisteredServerExportFile.FormatName,
            Version = RegisteredServerExportFile.CurrentVersion
        };
        if (id == store.Root.Id)
        {
            file.Groups.AddRange(store.Root.Groups.Select(group => Copy(group, includeUserNames)));
            file.Servers.AddRange(store.Root.Servers.Select(server => Copy(server, includeUserNames)));
        }
        else if (store.FindGroup(id) is { } group)
        {
            file.Groups.Add(Copy(group, includeUserNames));
        }
        else if (store.FindServer(id) is { } server)
        {
            file.Servers.Add(Copy(server, includeUserNames));
        }
        else
        {
            throw new InvalidOperationException(Localizer.CoreText("RegisteredServersMissing"));
        }
        return file;
    }

    public static string Serialize(RegisteredServerExportFile file) => JsonSerializer.Serialize(file, Options);

    /// <summary>Reads an export file; anything that is not one reports
    /// <c>RegisteredServersImportInvalid</c>.</summary>
    public static RegisteredServerExportFile Deserialize(string json)
    {
        RegisteredServerExportFile? file;
        try
        {
            file = JsonSerializer.Deserialize<RegisteredServerExportFile>(json, Options);
        }
        catch (JsonException)
        {
            file = null;
        }
        if (file is null || !string.Equals(file.Format, RegisteredServerExportFile.FormatName, StringComparison.Ordinal) ||
            file.Version < 1)
            throw new InvalidOperationException(Localizer.CoreText("RegisteredServersImportInvalid"));
        if (file.Version > RegisteredServerExportFile.CurrentVersion)
            throw new InvalidOperationException(Localizer.CoreText("RegisteredServersImportNewer"));
        file.Groups ??= [];
        file.Servers ??= [];
        return file;
    }

    private static RegisteredServerGroup Copy(RegisteredServerGroup group, bool includeUserNames) => new()
    {
        Name = group.Name,
        Description = group.Description,
        Groups = [.. group.Groups.Select(child => Copy(child, includeUserNames))],
        Servers = [.. group.Servers.Select(server => Copy(server, includeUserNames))]
    };

    private static RegisteredServer Copy(RegisteredServer server, bool includeUserNames)
    {
        // P2-004 §10: passwords never leave the keyring.
        var profile = ConnectionHistory.StripSecrets(server.Profile);
        return new RegisteredServer
        {
            Name = server.Name,
            Description = server.Description,
            Profile = includeUserNames ? profile : profile with { Login = "" }
        };
    }
}
