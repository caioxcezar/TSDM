namespace Tsdm.Core;

/// <summary>Project item operations (P2-005 §5–§7): add new and existing items, rename, remove,
/// delete, move and copy between projects, and saved connections. Each operation writes the
/// affected project files.</summary>
public static class SqlSolutionItems
{
    public const string QueryExtension = ".sql";

    /// <summary>Adds <c>SQLQuery&lt;n&gt;.sql</c> under Queries, associated with <paramref name="connection"/>
    /// (P2-005 §7.2). Returns the new file's path.</summary>
    public static string AddNewQuery(SqlProject project, string? connection, string? fileName = null)
    {
        ArgumentNullException.ThrowIfNull(project);
        string path;
        if (fileName == null)
        {
            path = UniquePath(project.DirectoryPath, "SQLQuery", QueryExtension, numbered: true);
        }
        else
        {
            if (ValidateName(fileName) is { } error)
                throw new InvalidOperationException(Localizer.CoreText(error));
            path = Path.Combine(project.DirectoryPath, fileName.Trim());
            if (File.Exists(path))
                throw new InvalidOperationException(Localizer.CoreText("SolutionItemExists", Path.GetFileName(path)));
            Directory.CreateDirectory(project.DirectoryPath);
        }
        File.WriteAllText(path, string.Empty);
        project.Queries.Add(new ProjectQuery(path, NormalizeConnection(project, connection)));
        SqlSolutionFiles.SaveProject(project);
        return path;
    }

    /// <summary>The default name for the next new query: <c>SQLQuery&lt;n&gt;.sql</c>.</summary>
    public static string NextQueryName(SqlProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        return Path.GetFileName(UniquePath(project.DirectoryPath, "SQLQuery", QueryExtension, numbered: true));
    }

    /// <summary>Adds an existing file: <c>.sql</c> files go to Queries, others to Miscellaneous. A file
    /// outside the project directory is copied into it. Returns the item's path in the project.</summary>
    public static string AddExistingItem(SqlProject project, string sourcePath)
    {
        ArgumentNullException.ThrowIfNull(project);
        var source = Path.GetFullPath(sourcePath);
        if (!File.Exists(source))
            throw new FileNotFoundException(Localizer.CoreText("SolutionItemMissing", source), source);

        var path = source;
        if (!IsInside(project.DirectoryPath, source))
        {
            path = UniquePath(project.DirectoryPath, Path.GetFileNameWithoutExtension(source), Path.GetExtension(source), numbered: false);
            File.Copy(source, path);
        }
        if (FindItem(project, path) == null)
        {
            if (IsQuery(path))
                project.Queries.Add(new ProjectQuery(path, null));
            else
                project.Miscellaneous.Add(path);
            SqlSolutionFiles.SaveProject(project);
        }
        return path;
    }

    /// <summary>Renames an item's file in place (F2). The extension is kept when <paramref name="newName"/>
    /// has none. Returns the new path.</summary>
    public static string Rename(SqlProject project, string itemPath, string newName)
    {
        ArgumentNullException.ThrowIfNull(project);
        var current = Path.GetFullPath(itemPath);
        if (FindItem(project, current) is not { } kind)
            throw new InvalidOperationException(Localizer.CoreText("SolutionItemMissing", current));
        if (ValidateName(newName) is { } error)
            throw new InvalidOperationException(Localizer.CoreText(error));

        var name = newName.Trim();
        if (!Path.HasExtension(name))
            name += Path.GetExtension(current);
        var target = Path.Combine(Path.GetDirectoryName(current)!, name);
        if (string.Equals(target, current, StringComparison.Ordinal))
            return current;
        if (File.Exists(target) && !string.Equals(target, current, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(Localizer.CoreText("SolutionItemExists", name));

        if (File.Exists(current))
            File.Move(current, target);
        Replace(project, current, kind, target, ConnectionOf(project, current));
        SqlSolutionFiles.SaveProject(project);
        return target;
    }

    /// <summary>Takes an item out of the project; the file stays on disk (P2-005 §7.4 Remove).</summary>
    public static void Remove(SqlProject project, string itemPath)
    {
        ArgumentNullException.ThrowIfNull(project);
        var full = Path.GetFullPath(itemPath);
        project.Queries.RemoveAll(query => SamePath(query.Path, full));
        project.Miscellaneous.RemoveAll(path => SamePath(path, full));
        SqlSolutionFiles.SaveProject(project);
    }

    /// <summary>Removes an item and deletes its file (P2-005 §7.4 Delete, after confirmation).</summary>
    public static void Delete(SqlProject project, string itemPath)
    {
        Remove(project, itemPath);
        if (File.Exists(itemPath))
            File.Delete(itemPath);
    }

    /// <summary>Moves or copies an item into <paramref name="target"/> (drag, Ctrl+drag, Cut/Copy and
    /// Paste). The file goes to the target's directory under a free name; the query keeps its
    /// connection, and the connection definition is copied when the target lacks it. Returns the new path.</summary>
    public static string Transfer(SqlProject source, string itemPath, SqlProject target, bool copy)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(target);
        var current = Path.GetFullPath(itemPath);
        if (FindItem(source, current) is not { } kind)
            throw new InvalidOperationException(Localizer.CoreText("SolutionItemMissing", current));

        var connection = ConnectionOf(source, current);
        if (ReferenceEquals(source, target))
        {
            if (!copy)
                return current;
            var duplicate = UniquePath(source.DirectoryPath, Path.GetFileNameWithoutExtension(current) + " - Copy",
                Path.GetExtension(current), numbered: false);
            File.Copy(current, duplicate);
            Add(source, kind, duplicate, connection);
            SqlSolutionFiles.SaveProject(source);
            return duplicate;
        }

        var destination = UniquePath(target.DirectoryPath, Path.GetFileNameWithoutExtension(current),
            Path.GetExtension(current), numbered: false);
        if (copy)
            File.Copy(current, destination);
        else
            File.Move(current, destination);

        if (connection != null && target.Connections.All(item => !NameEquals(item.Name, connection)) &&
            source.Connections.FirstOrDefault(item => NameEquals(item.Name, connection)) is { } definition)
        {
            target.Connections.Add(definition);
        }
        Add(target, kind, destination, connection);
        SqlSolutionFiles.SaveProject(target);
        if (!copy)
        {
            Replace(source, current, kind, null, null);
            SqlSolutionFiles.SaveProject(source);
        }
        return destination;
    }

    /// <summary>Saves a connection definition in the project's Connections folder (DLG-001, without
    /// password). Its name is <c>server:login</c>, numbered when taken. Returns the name.</summary>
    public static string AddConnection(SqlProject project, ConnectionProfile profile, DateTimeOffset created)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(profile);
        var baseName = string.IsNullOrWhiteSpace(profile.Login) ? profile.Server : $"{profile.Server}:{profile.Login}";
        var name = baseName;
        for (var n = 2; project.Connections.Any(item => NameEquals(item.Name, name)); n++)
            name = $"{baseName} ({n})";
        project.Connections.Add(new ProjectConnection(name, SqlSolutionFiles.WithoutSecrets(profile), created));
        SqlSolutionFiles.SaveProject(project);
        return name;
    }

    /// <summary>Removes a connection; queries that used it lose their association.</summary>
    public static void RemoveConnection(SqlProject project, string name)
    {
        ArgumentNullException.ThrowIfNull(project);
        project.Connections.RemoveAll(item => NameEquals(item.Name, name));
        for (var i = 0; i < project.Queries.Count; i++)
        {
            if (project.Queries[i].Connection is { } used && NameEquals(used, name))
                project.Queries[i] = project.Queries[i] with { Connection = null };
        }
        SqlSolutionFiles.SaveProject(project);
    }

    /// <summary>Associates a query with a connection, or clears it (P2-005 §7.3).</summary>
    public static void Associate(SqlProject project, string queryPath, string? connection)
    {
        ArgumentNullException.ThrowIfNull(project);
        var full = Path.GetFullPath(queryPath);
        var index = project.Queries.FindIndex(query => SamePath(query.Path, full));
        if (index < 0)
            throw new InvalidOperationException(Localizer.CoreText("SolutionItemMissing", full));
        project.Queries[index] = project.Queries[index] with { Connection = NormalizeConnection(project, connection) };
        SqlSolutionFiles.SaveProject(project);
    }

    /// <summary>The connection profile associated with a query, or null.</summary>
    public static ConnectionProfile? ProfileFor(SqlProject project, string queryPath)
    {
        ArgumentNullException.ThrowIfNull(project);
        return ConnectionOf(project, Path.GetFullPath(queryPath)) is { } name
            ? project.Connections.FirstOrDefault(item => NameEquals(item.Name, name))?.Profile
            : null;
    }

    /// <summary>The project holding <paramref name="itemPath"/>, or null.</summary>
    public static SqlProject? FindProject(SqlSolution solution, string itemPath)
    {
        ArgumentNullException.ThrowIfNull(solution);
        var full = Path.GetFullPath(itemPath);
        return solution.Projects.FirstOrDefault(project => FindItem(project, full) != null);
    }

    /// <summary>Resource key of the problem with an item name, or null.</summary>
    public static string? ValidateName(string? name)
    {
        var trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
            return "SolutionItemNameRequired";
        if (trimmed is "." or ".." || trimmed.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            trimmed.Contains('\\', StringComparison.Ordinal))
            return "SolutionItemNameInvalid";
        return null;
    }

    private enum ItemKind { Query, Miscellaneous }

    private static ItemKind? FindItem(SqlProject project, string full) =>
        project.Queries.Any(query => SamePath(query.Path, full)) ? ItemKind.Query
        : project.Miscellaneous.Any(path => SamePath(path, full)) ? ItemKind.Miscellaneous
        : null;

    private static string? ConnectionOf(SqlProject project, string full) =>
        project.Queries.FirstOrDefault(query => SamePath(query.Path, full))?.Connection;

    private static void Add(SqlProject project, ItemKind kind, string path, string? connection)
    {
        if (kind == ItemKind.Query)
            project.Queries.Add(new ProjectQuery(path, connection));
        else
            project.Miscellaneous.Add(path);
    }

    private static void Replace(SqlProject project, string current, ItemKind kind, string? replacement, string? connection)
    {
        if (kind == ItemKind.Query)
        {
            var index = project.Queries.FindIndex(query => SamePath(query.Path, current));
            if (replacement == null)
                project.Queries.RemoveAt(index);
            else
                project.Queries[index] = new ProjectQuery(replacement, connection);
        }
        else
        {
            var index = project.Miscellaneous.FindIndex(path => SamePath(path, current));
            if (replacement == null)
                project.Miscellaneous.RemoveAt(index);
            else
                project.Miscellaneous[index] = replacement;
        }
    }

    private static string? NormalizeConnection(SqlProject project, string? connection) =>
        connection != null && project.Connections.FirstOrDefault(item => NameEquals(item.Name, connection)) is { } found
            ? found.Name
            : null;

    private static string UniquePath(string directory, string stem, string extension, bool numbered)
    {
        Directory.CreateDirectory(directory);
        if (!numbered)
        {
            var plain = Path.Combine(directory, stem + extension);
            if (!File.Exists(plain))
                return plain;
        }
        for (var n = numbered ? 1 : 2; ; n++)
        {
            var candidate = Path.Combine(directory, numbered ? $"{stem}{n}{extension}" : $"{stem} ({n}){extension}");
            if (!File.Exists(candidate))
                return candidate;
        }
    }

    private static bool IsQuery(string path) =>
        string.Equals(Path.GetExtension(path), QueryExtension, StringComparison.OrdinalIgnoreCase);

    private static bool IsInside(string directory, string path)
    {
        var relative = Path.GetRelativePath(directory, path);
        return !relative.StartsWith("..", StringComparison.Ordinal) && !Path.IsPathRooted(relative);
    }

    private static bool SamePath(string a, string b) =>
        string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.Ordinal);

    private static bool NameEquals(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
