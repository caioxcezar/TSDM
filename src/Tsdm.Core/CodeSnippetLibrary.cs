using System.Reflection;

namespace Tsdm.Core;

/// <summary>One snippet folder of the picker and the Code Snippets Manager (P2-007 §4).</summary>
public sealed record CodeSnippetFolder(string Name, IReadOnlyList<CodeSnippet> Snippets, bool IsShipped, string? Path = null);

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
        "User", "User Defined Data Type", "User Defined Table Type", "User Defined Type", "View"
    ];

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
        return new CodeSnippetLibrary(folders, rejected);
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
