using System.Reflection;
using System.Text;

namespace Tsdm.Core;

/// <summary>Kind of a Template Browser item (P2-003 §4).</summary>
public enum TemplateItemKind
{
    Folder,
    Template
}

/// <summary>Why a folder or template name was refused (P2-003 §6 New, Rename).</summary>
public enum TemplateNameError
{
    Empty,
    Invalid,
    Exists
}

/// <summary>One folder or template under the library root. <see cref="Path"/> is relative to the root,
/// with <c>/</c> separators; templates keep their <c>.sql</c> extension.</summary>
public sealed record TemplateItem(string Path, TemplateItemKind Kind, bool IsShipped, bool HasUserCopy)
{
    /// <summary>Name shown in the tree: the last path segment, without <c>.sql</c> for templates.</summary>
    public string Name => TemplateLibrary.DisplayName(Path, Kind);

    /// <summary>Shipped items are read-only: they cannot be renamed, moved or deleted (P2-003 §7.5 †).</summary>
    public bool IsReadOnly => IsShipped;
}

/// <summary>The Template Browser's library (P2-003 §5–§7, §10): original templates shipped as read-only
/// resources, merged with the user's template folder (<c>$XDG_DATA_HOME/tsdm/templates/sql/</c>). A user
/// file at the same relative path as a shipped template replaces it; a shipped template is copied to the
/// user folder the first time it is edited (§7.5). Opening reads the text and never writes (§11).</summary>
public sealed class TemplateLibrary
{
    /// <summary>Extension of template files.</summary>
    public const string Extension = ".sql";

    private const string ResourcePrefix = "Tsdm.Core.Templates/";
    private static readonly Lazy<IReadOnlyDictionary<string, string>> Shipped = new(LoadShipped);

    private readonly IReadOnlyDictionary<string, string> _shipped;
    private readonly HashSet<string> _shippedFolders;

    /// <summary>Library over <paramref name="userRoot"/> and the templates shipped with TSDM.</summary>
    public TemplateLibrary(string userRoot) : this(userRoot, Shipped.Value) { }

    /// <summary>Library over <paramref name="userRoot"/> and the given shipped templates (relative path → text).</summary>
    public TemplateLibrary(string userRoot, IReadOnlyDictionary<string, string> shipped)
    {
        ArgumentException.ThrowIfNullOrEmpty(userRoot);
        ArgumentNullException.ThrowIfNull(shipped);
        UserRoot = System.IO.Path.GetFullPath(userRoot);
        _shipped = shipped;
        _shippedFolders = new HashSet<string>(StringComparer.Ordinal);
        foreach (var path in shipped.Keys)
        {
            for (var folder = Parent(path); folder.Length > 0; folder = Parent(folder))
                _shippedFolders.Add(folder);
        }
    }

    /// <summary>User template folder below <paramref name="dataDirectory"/> (P2-003 §10).</summary>
    public static string UserRootFor(string dataDirectory) =>
        System.IO.Path.Combine(dataDirectory, "templates", "sql");

    /// <summary>Templates shipped with TSDM, relative path → text.</summary>
    public static IReadOnlyDictionary<string, string> ShippedTemplates => Shipped.Value;

    /// <summary>Absolute path of the user template folder.</summary>
    public string UserRoot { get; }

    /// <summary>Folders first, then templates, each in alphabetical order (P2-003 §7.5).</summary>
    public IReadOnlyList<TemplateItem> GetChildren(string folder)
    {
        folder = Normalize(folder, allowRoot: true);
        var items = new Dictionary<string, TemplateItem>(StringComparer.Ordinal);
        foreach (var shippedFolder in _shippedFolders.Where(f => Parent(f) == folder))
            items[shippedFolder] = new TemplateItem(shippedFolder, TemplateItemKind.Folder, true, false);
        foreach (var path in _shipped.Keys.Where(p => Parent(p) == folder))
            items[path] = new TemplateItem(path, TemplateItemKind.Template, true, false);

        var directory = FullPath(folder);
        if (Directory.Exists(directory))
        {
            foreach (var child in SafeEnumerate(() => Directory.EnumerateDirectories(directory)))
            {
                var path = Join(folder, System.IO.Path.GetFileName(child));
                items[path] = items.TryGetValue(path, out var shipped) && shipped.Kind == TemplateItemKind.Folder
                    ? shipped with { HasUserCopy = true }
                    : new TemplateItem(path, TemplateItemKind.Folder, false, true);
            }
            foreach (var child in SafeEnumerate(() => Directory.EnumerateFiles(directory, "*" + Extension)))
            {
                var path = Join(folder, System.IO.Path.GetFileName(child));
                if (!path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase))
                    continue;
                items[path] = items.TryGetValue(path, out var shipped) && shipped.Kind == TemplateItemKind.Template
                    ? shipped with { HasUserCopy = true }
                    : new TemplateItem(path, TemplateItemKind.Template, false, true);
            }
        }

        return items.Values
            .OrderBy(item => item.Kind)
            .ThenBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(item => item.Path, StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>The item at <paramref name="path"/>, or null when neither the user folder nor the shipped
    /// templates have it.</summary>
    public TemplateItem? Find(string path)
    {
        path = Normalize(path);
        var full = FullPath(path);
        if (_shipped.ContainsKey(path) || File.Exists(full) && path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase))
            return new TemplateItem(path, TemplateItemKind.Template, _shipped.ContainsKey(path), File.Exists(full));
        if (_shippedFolders.Contains(path) || Directory.Exists(full))
            return new TemplateItem(path, TemplateItemKind.Folder, _shippedFolders.Contains(path), Directory.Exists(full));
        return null;
    }

    /// <summary>The template's text: the user file when there is one, else the shipped text. Never writes.</summary>
    public string ReadText(string path)
    {
        path = Normalize(path);
        var full = FullPath(path);
        if (File.Exists(full))
            return TextFileCodec.Decode(File.ReadAllBytes(full)).Text;
        return _shipped.TryGetValue(path, out var text)
            ? text
            : throw new FileNotFoundException(null, full);
    }

    /// <summary>Returns the user file to edit for <paramref name="path"/>, copying the shipped template
    /// there first when the user has no copy yet (P2-003 §7.2, §7.5).</summary>
    public string PrepareForEdit(string path)
    {
        path = Normalize(path);
        var full = FullPath(path);
        if (File.Exists(full))
            return full;
        if (!_shipped.TryGetValue(path, out var text))
            throw new FileNotFoundException(null, full);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        return full;
    }

    /// <summary>Absolute path an item has (or would have) in the user folder.</summary>
    public string FullPath(string path)
    {
        path = Normalize(path, allowRoot: true);
        return path.Length == 0 ? UserRoot : System.IO.Path.Combine(UserRoot, path.Replace('/', System.IO.Path.DirectorySeparatorChar));
    }

    /// <summary>A name not yet used in <paramref name="folder"/>: <paramref name="baseName"/>, then
    /// <c>baseName (2)</c>, <c>baseName (3)</c>… (P2-003 §7.3).</summary>
    public string UniqueName(string folder, string baseName, TemplateItemKind kind)
    {
        folder = Normalize(folder, allowRoot: true);
        var name = baseName;
        for (var n = 2; Find(Join(folder, FileName(name, kind))) != null; n++)
            name = FormattableString.Invariant($"{baseName} ({n})");
        return name;
    }

    /// <summary>Checks a new name for an item in <paramref name="folder"/>.</summary>
    public TemplateNameError? ValidateName(string folder, string name, TemplateItemKind kind, string? renaming = null)
    {
        folder = Normalize(folder, allowRoot: true);
        var trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
            return TemplateNameError.Empty;
        if (trimmed is "." or ".." || trimmed.IndexOfAny(['/', '\\', '\0']) >= 0 ||
            trimmed.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0)
            return TemplateNameError.Invalid;
        var path = Join(folder, FileName(trimmed, kind));
        if (Find(path) != null && !string.Equals(path, renaming, StringComparison.Ordinal))
            return TemplateNameError.Exists;
        return null;
    }

    /// <summary>Creates a user folder named <paramref name="name"/> in <paramref name="parent"/> (P2-003 §6 New ▸ Folder).</summary>
    public string CreateFolder(string parent, string name)
    {
        var path = CheckedPath(parent, name, TemplateItemKind.Folder);
        Directory.CreateDirectory(FullPath(path));
        return path;
    }

    /// <summary>Creates an empty user template in <paramref name="parent"/> (P2-003 §6 New ▸ Template, §7.3).</summary>
    public string CreateTemplate(string parent, string name)
    {
        var path = CheckedPath(parent, name, TemplateItemKind.Template);
        var full = FullPath(path);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
        using (new FileStream(full, FileMode.CreateNew, FileAccess.Write)) { }
        return path;
    }

    /// <summary>Renames a user item; templates keep the <c>.sql</c> extension. Returns the new path.</summary>
    public string Rename(string path, string newName)
    {
        var item = Writable(path);
        var target = CheckedPath(Parent(item.Path), newName, item.Kind, renaming: item.Path);
        if (string.Equals(target, item.Path, StringComparison.Ordinal))
            return target;
        MoveEntry(item, FullPath(target));
        return target;
    }

    /// <summary>Deletes a user item (a folder with its contents).</summary>
    public void Delete(string path)
    {
        var item = Writable(path);
        if (item.Kind == TemplateItemKind.Folder)
            Directory.Delete(FullPath(item.Path), recursive: true);
        else
            File.Delete(FullPath(item.Path));
    }

    /// <summary>Pastes <paramref name="source"/> into <paramref name="targetFolder"/>: a copy (shipped items
    /// included) or a move (user items only). A clash gets a unique name. Returns the new path.</summary>
    public string Paste(string source, string targetFolder, bool move)
    {
        var item = move ? Writable(source) : Find(source) ?? throw new FileNotFoundException(null, FullPath(source));
        targetFolder = Normalize(targetFolder, allowRoot: true);
        if (item.Kind == TemplateItemKind.Folder &&
            (targetFolder == item.Path || targetFolder.StartsWith(item.Path + "/", StringComparison.Ordinal)))
            throw new InvalidOperationException("A folder cannot be pasted into itself.");
        if (move && Parent(item.Path) == targetFolder)
            return item.Path;
        var name = UniqueName(targetFolder, item.Name, item.Kind);
        var target = Join(targetFolder, FileName(name, item.Kind));
        Directory.CreateDirectory(FullPath(targetFolder));
        if (move)
            MoveEntry(item, FullPath(target));
        else
            CopyEntry(item, target);
        return target;
    }

    internal static string DisplayName(string path, TemplateItemKind kind)
    {
        var name = path[(path.LastIndexOf('/') + 1)..];
        return kind == TemplateItemKind.Template && name.EndsWith(Extension, StringComparison.OrdinalIgnoreCase)
            ? name[..^Extension.Length]
            : name;
    }

    /// <summary>Parent folder of a relative path; the root is the empty string.</summary>
    public static string Parent(string path)
    {
        var slash = path.LastIndexOf('/');
        return slash < 0 ? string.Empty : path[..slash];
    }

    private void CopyEntry(TemplateItem item, string target)
    {
        if (item.Kind == TemplateItemKind.Template)
        {
            var full = FullPath(target);
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
            var source = FullPath(item.Path);
            if (File.Exists(source))
                File.Copy(source, full);
            else
                File.WriteAllText(full, ReadText(item.Path), new UTF8Encoding(false));
            return;
        }
        Directory.CreateDirectory(FullPath(target));
        foreach (var child in GetChildren(item.Path))
            CopyEntry(child, Join(target, child.Path[(child.Path.LastIndexOf('/') + 1)..]));
    }

    private void MoveEntry(TemplateItem item, string targetFull)
    {
        var sourceFull = FullPath(item.Path);
        if (item.Kind == TemplateItemKind.Folder)
            Directory.Move(sourceFull, targetFull);
        else
            File.Move(sourceFull, targetFull);
    }

    private TemplateItem Writable(string path)
    {
        var item = Find(path) ?? throw new FileNotFoundException(null, FullPath(path));
        if (item.IsReadOnly || !item.HasUserCopy)
            throw new UnauthorizedAccessException($"The template item '{item.Path}' is read-only.");
        return item;
    }

    private string CheckedPath(string parent, string name, TemplateItemKind kind, string? renaming = null)
    {
        parent = Normalize(parent, allowRoot: true);
        if (ValidateName(parent, name, kind, renaming) is { } error)
            throw new ArgumentException(error.ToString(), nameof(name));
        return Join(parent, FileName(name.Trim(), kind));
    }

    private static string FileName(string name, TemplateItemKind kind) =>
        kind == TemplateItemKind.Template ? name + Extension : name;

    private static string Join(string folder, string name) => folder.Length == 0 ? name : folder + "/" + name;

    private static string Normalize(string path, bool allowRoot = false)
    {
        ArgumentNullException.ThrowIfNull(path);
        var normalized = path.Replace('\\', '/').Trim('/');
        if (normalized.Length == 0)
            return allowRoot ? normalized : throw new ArgumentException("A template path is required.", nameof(path));
        if (normalized.Split('/').Any(segment => segment is "" or "." or ".."))
            throw new ArgumentException("Template paths stay inside the library.", nameof(path));
        return normalized;
    }

    private static IEnumerable<string> SafeEnumerate(Func<IEnumerable<string>> enumerate)
    {
        try
        {
            return enumerate().ToArray();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static IReadOnlyDictionary<string, string> LoadShipped()
    {
        var assembly = typeof(TemplateLibrary).Assembly;
        var templates = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var resource in assembly.GetManifestResourceNames())
        {
            if (!resource.StartsWith(ResourcePrefix, StringComparison.Ordinal))
                continue;
            using var stream = assembly.GetManifestResourceStream(resource)!;
            using var reader = new StreamReader(stream, Encoding.UTF8);
            templates[resource[ResourcePrefix.Length..].Replace('\\', '/')] = reader.ReadToEnd();
        }
        return templates;
    }
}

/// <summary>The Template Browser's "Recently Used Templates" list (P2-003 §5): the last
/// <see cref="Capacity"/> opened templates, newest first, kept in settings.</summary>
public static class TemplateRecentList
{
    public const int Capacity = 10;

    public static readonly Setting<string[]> Setting = new("session.recentTemplates", []);

    /// <summary>Recent templates that still exist in <paramref name="library"/>.</summary>
    public static IReadOnlyList<TemplateItem> Read(SettingsStore settings, TemplateLibrary library)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(library);
        List<TemplateItem> items = [];
        foreach (var path in settings.Get(Setting) ?? [])
        {
            if (string.IsNullOrWhiteSpace(path))
                continue;
            try
            {
                if (library.Find(path) is { Kind: TemplateItemKind.Template } item &&
                    items.All(existing => existing.Path != item.Path))
                    items.Add(item);
            }
            catch (ArgumentException)
            {
                // A hand-edited entry outside the library is ignored.
            }
            if (items.Count == Capacity)
                break;
        }
        return items;
    }

    /// <summary>Moves <paramref name="path"/> to the top of the list.</summary>
    public static void Record(SettingsStore settings, string path)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentException.ThrowIfNullOrEmpty(path);
        settings.Update(Setting, paths => (paths ?? []).Where(p => !string.Equals(p, path, StringComparison.Ordinal))
            .Prepend(path).Take(Capacity).ToArray());
    }

    /// <summary>Points an entry at the item's new path after a rename or move.</summary>
    public static void Rename(SettingsStore settings, string oldPath, string newPath)
    {
        ArgumentNullException.ThrowIfNull(settings);
        settings.Update(Setting, paths => (paths ?? [])
            .Select(p => p == oldPath ? newPath
                : p.StartsWith(oldPath + "/", StringComparison.Ordinal) ? newPath + p[oldPath.Length..] : p)
            .Distinct(StringComparer.Ordinal).Take(Capacity).ToArray());
    }
}
