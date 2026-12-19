using System.Reflection;

namespace Tsdm.Core;

/// <summary>One snippet folder of the picker and the Code Snippets Manager (P2-007 §4).</summary>
/// <param name="IsRemovable">True for a folder the user registered with Add... (Remove unregisters it).</param>
public sealed record CodeSnippetFolder(
    string Name,
    IReadOnlyList<CodeSnippet> Snippets,
    bool IsShipped,
    string? Path = null,
    bool IsRemovable = false);

/// <summary>What Import... did with one file (P2-007 §5, §7.4): copied, or rejected with the reason.</summary>
public sealed record CodeSnippetImportResult(string SourcePath, CodeSnippetFileResult File, string? CopiedTo)
{
    public bool IsImported => CopiedTo is not null;
}

/// <summary>P2-007 §4 / §10 snippet folders: the shipped T-SQL set plus the user's
/// <c>$XDG_DATA_HOME/tsdm/snippets/My Code Snippets</c>.</summary>
public sealed class CodeSnippetLibrary
{
    /// <summary>The user folder (P2-007 §4, name †).</summary>
    public const string MyCodeSnippets = "My Code Snippets";

    /// <summary>The shipped first-level folders in picker order (P2-007 §4).</summary>
    public static readonly IReadOnlyList<string> ShippedFolderNames =
    [
        "Function", "Index", "Login", "Role", "Schema", "Stored Procedure", "Synonym", "Table", "Trigger",
        "User", "User Defined Data Type", "User Defined Table Type", "User Defined Type", "View", SurroundWithFolder
    ];

    /// <summary>The shipped Surround With snippets (Begin, If, While; P2-007 §7.2). Insert Snippet hides the folder
    /// because it holds no expansion snippet.</summary>
    public const string SurroundWithFolder = "Surround With";

    /// <summary>The file under the user root listing folders registered with Add..., one path per line †.</summary>
    public const string RegisteredFoldersFile = "registered-folders.txt";

    private const string ResourcePrefix = "Tsdm.Core.Snippets.";
    private static readonly Lazy<IReadOnlyList<CodeSnippetFolder>> Shipped = new(LoadShipped);

    public CodeSnippetLibrary(IReadOnlyList<CodeSnippetFolder> folders, IReadOnlyList<CodeSnippetFileResult>? rejected = null)
    {
        Folders = folders;
        Rejected = rejected ?? [];
    }

    public IReadOnlyList<CodeSnippetFolder> Folders { get; }

    /// <summary>User files skipped because they are not valid snippets (P2-007 §7.4).</summary>
    public IReadOnlyList<CodeSnippetFileResult> Rejected { get; }

    /// <summary>The user snippet root under the XDG data directory (P2-007 §10).</summary>
    public static string UserRoot(AppPaths paths) => System.IO.Path.Combine(paths.Data, "snippets");

    /// <summary>Loads the shipped folders and, when <paramref name="userRoot"/> is given, the
    /// <see cref="MyCodeSnippets"/> folder beneath it. File names match case-sensitively (P2-007 §10).</summary>
    public static CodeSnippetLibrary Load(string? userRoot)
    {
        var folders = new List<CodeSnippetFolder>(Shipped.Value);
        var rejected = new List<CodeSnippetFileResult>();
        var userFolder = userRoot is null ? null : System.IO.Path.Combine(userRoot, MyCodeSnippets);
        folders.Add(new CodeSnippetFolder(MyCodeSnippets, ReadFolder(userFolder, rejected), IsShipped: false, userFolder));
        if (userRoot is not null)
        {
            foreach (var registered in RegisteredFolders(userRoot))
            {
                folders.Add(new CodeSnippetFolder(System.IO.Path.GetFileName(System.IO.Path.TrimEndingDirectorySeparator(registered)),
                    ReadFolder(registered, rejected), IsShipped: false, registered, IsRemovable: true));
            }
        }
        return new CodeSnippetLibrary(folders, rejected);
    }

    /// <summary>Folders registered with Add..., in the order they were added.</summary>
    public static IReadOnlyList<string> RegisteredFolders(string userRoot)
    {
        var file = System.IO.Path.Combine(userRoot, RegisteredFoldersFile);
        if (!File.Exists(file))
            return [];
        return File.ReadAllLines(file).Select(line => line.Trim()).Where(line => line.Length > 0).Distinct(StringComparer.Ordinal).ToList();
    }

    /// <summary>Add...: registers <paramref name="folder"/>; returns false when it is already listed.</summary>
    public static bool Register(string userRoot, string folder)
    {
        var full = System.IO.Path.GetFullPath(folder);
        var current = RegisteredFolders(userRoot);
        if (current.Contains(full, StringComparer.Ordinal) ||
            string.Equals(full, System.IO.Path.GetFullPath(System.IO.Path.Combine(userRoot, MyCodeSnippets)), StringComparison.Ordinal))
            return false;
        WriteRegistered(userRoot, [.. current, full]);
        return true;
    }

    /// <summary>Remove: unregisters <paramref name="folder"/>; its files stay on disk.</summary>
    public static bool Unregister(string userRoot, string folder)
    {
        var current = RegisteredFolders(userRoot);
        if (!current.Contains(folder, StringComparer.Ordinal))
            return false;
        WriteRegistered(userRoot, current.Where(path => !string.Equals(path, folder, StringComparison.Ordinal)).ToList());
        return true;
    }

    /// <summary>Import...: validates each file and copies the valid ones into <paramref name="targetFolder"/>,
    /// replacing a file of the same name †. Invalid files are skipped and reported (P2-007 §7.4).</summary>
    public static IReadOnlyList<CodeSnippetImportResult> Import(IEnumerable<string> files, string targetFolder)
    {
        ArgumentNullException.ThrowIfNull(files);
        var results = new List<CodeSnippetImportResult>();
        foreach (var source in files)
        {
            CodeSnippetFileResult file;
            try
            {
                file = CodeSnippetFile.Read(source);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                file = new CodeSnippetFileResult(System.IO.Path.GetFileName(source), [], CodeSnippetFileError.NotXml, exception.Message);
            }
            if (!file.IsValid)
            {
                results.Add(new CodeSnippetImportResult(source, file, null));
                continue;
            }
            Directory.CreateDirectory(targetFolder);
            var target = System.IO.Path.Combine(targetFolder, System.IO.Path.GetFileName(source));
            if (!string.Equals(System.IO.Path.GetFullPath(source), System.IO.Path.GetFullPath(target), StringComparison.Ordinal))
                File.Copy(source, target, overwrite: true);
            results.Add(new CodeSnippetImportResult(source, file, target));
        }
        return results;
    }

    private static void WriteRegistered(string userRoot, IReadOnlyList<string> folders)
    {
        Directory.CreateDirectory(userRoot);
        File.WriteAllLines(System.IO.Path.Combine(userRoot, RegisteredFoldersFile), folders);
    }

    /// <summary>Reads every <c>.snippet</c> file in <paramref name="folder"/>; invalid files go to <paramref name="rejected"/>.</summary>
    public static IReadOnlyList<CodeSnippet> ReadFolder(string? folder, ICollection<CodeSnippetFileResult> rejected)
    {
        if (folder is null || !Directory.Exists(folder))
            return [];

        var snippets = new List<CodeSnippet>();
        var options = new EnumerationOptions { MatchCasing = MatchCasing.CaseSensitive, IgnoreInaccessible = true };
        foreach (var file in Directory.EnumerateFiles(folder, "*" + CodeSnippetFile.Extension, options).Order(StringComparer.Ordinal))
        {
            CodeSnippetFileResult result;
            try
            {
                result = CodeSnippetFile.Read(file);
            }
            catch (IOException exception)
            {
                result = new CodeSnippetFileResult(System.IO.Path.GetFileName(file), [], CodeSnippetFileError.NotXml, exception.Message);
            }
            catch (UnauthorizedAccessException exception)
            {
                result = new CodeSnippetFileResult(System.IO.Path.GetFileName(file), [], CodeSnippetFileError.NotXml, exception.Message);
            }

            if (result.IsValid)
                snippets.AddRange(result.Snippets);
            else
                rejected.Add(result);
        }

        return Sort(snippets);
    }

    private static IReadOnlyList<CodeSnippet> Sort(IEnumerable<CodeSnippet> snippets) =>
        snippets.OrderBy(snippet => snippet.Title, StringComparer.CurrentCultureIgnoreCase).ToList();

    private static IReadOnlyList<CodeSnippetFolder> LoadShipped()
    {
        var assembly = typeof(CodeSnippetLibrary).Assembly;
        var byFolder = new Dictionary<string, List<CodeSnippet>>(StringComparer.Ordinal);
        foreach (var name in assembly.GetManifestResourceNames())
        {
            if (!name.StartsWith(ResourcePrefix, StringComparison.Ordinal) ||
                !name.EndsWith(CodeSnippetFile.Extension, StringComparison.Ordinal))
                continue;

            // Logical names are Tsdm.Core.Snippets.<Folder>/<File>.snippet.
            var relative = name[ResourcePrefix.Length..].Replace('\\', '/');
            var slash = relative.IndexOf('/', StringComparison.Ordinal);
            if (slash <= 0)
                continue;
            var folder = relative[..slash];
            var result = CodeSnippetFile.Parse(ReadResource(assembly, name), relative[(slash + 1)..]);
            if (!result.IsValid)
                throw new InvalidOperationException($"Shipped snippet {relative} is invalid: {result.Error} {result.Detail}");
            if (!byFolder.TryGetValue(folder, out var list))
                byFolder[folder] = list = [];
            list.AddRange(result.Snippets);
        }

        return ShippedFolderNames
            .Select(folder => new CodeSnippetFolder(folder,
                byFolder.TryGetValue(folder, out var list) ? Sort(list) : [], IsShipped: true))
            .ToList();
    }

    private static string ReadResource(Assembly assembly, string name)
    {
        using var stream = assembly.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}

/// <summary>P2-007 §7.2: how Surround With places the selected lines inside a snippet's <c>$selected$</c>.</summary>
public static class CodeSnippetSurround
{
    /// <summary>Removes the indentation the lines share (the snippet starts at that column) and indents every
    /// non-blank line one more level with <paramref name="indentUnit"/>. Line breaks become <c>\n</c>.</summary>
    public static string Reindent(string lines, string indentUnit)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var split = lines.ReplaceLineEndings("\n").Split('\n');
        var common = split.Where(line => line.Trim().Length > 0)
            .Select(line => line.Length - line.TrimStart(' ', '\t').Length)
            .DefaultIfEmpty(0)
            .Min();
        return string.Join('\n', split.Select(line =>
            line.Trim().Length == 0 ? string.Empty : indentUnit + line[Math.Min(common, line.Length)..]));
    }
}
