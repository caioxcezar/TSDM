using System.Text.Json;
using System.Text.Json.Serialization;

namespace Tsdm.Core;

/// <summary>A saved connection definition in a project's Connections folder (P2-005 §4, §7.7).
/// The profile carries no password; secrets never reach project files (P2-005 §10).</summary>
public sealed record ProjectConnection(string Name, ConnectionProfile Profile, DateTimeOffset Created);

/// <summary>A query file in a project's Queries folder with its associated connection name
/// (P2-005 §7.2–§7.3). <paramref name="Path"/> is absolute in memory and relative on disk.</summary>
public sealed record ProjectQuery(string Path, string? Connection);

/// <summary>A script project: Connections, Queries and Miscellaneous folders (P2-005 §4).</summary>
public sealed class SqlProject
{
    public SqlProject(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        FilePath = System.IO.Path.GetFullPath(filePath);
    }

    /// <summary>Absolute path of the <c>.tsdmproj</c> file.</summary>
    public string FilePath { get; private set; }

    public string Name => System.IO.Path.GetFileNameWithoutExtension(FilePath);

    public string DirectoryPath => System.IO.Path.GetDirectoryName(FilePath)!;

    public List<ProjectConnection> Connections { get; } = [];

    public List<ProjectQuery> Queries { get; } = [];

    /// <summary>Absolute paths of the Miscellaneous folder's files.</summary>
    public List<string> Miscellaneous { get; } = [];

    /// <summary>Absolute paths of every file item in the project.</summary>
    public IEnumerable<string> ItemPaths => Queries.Select(query => query.Path).Concat(Miscellaneous);

    internal void MoveTo(string filePath) => FilePath = System.IO.Path.GetFullPath(filePath);
}

/// <summary>The one open solution (P2-005 §7.1): a named list of projects saved as <c>.tsdmsln</c>.</summary>
public sealed class SqlSolution
{
    public SqlSolution(string name, string? filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name;
        FilePath = filePath == null ? null : System.IO.Path.GetFullPath(filePath);
    }

    public string Name { get; private set; }

    /// <summary>Absolute path of the <c>.tsdmsln</c> file, or null while the solution is unsaved
    /// (a project opened on its own).</summary>
    public string? FilePath { get; private set; }

    public List<SqlProject> Projects { get; } = [];

    /// <summary>True when the solution structure has changes not yet written to disk.</summary>
    public bool IsDirty { get; set; }

    /// <summary>True when <paramref name="path"/> is a file item of one of the solution's projects.</summary>
    public bool ContainsItem(string path)
    {
        var target = CanonicalFilePath.Resolve(path);
        return Projects.Any(project => project.ItemPaths.Any(item =>
            string.Equals(CanonicalFilePath.Resolve(item), target, StringComparison.Ordinal)));
    }

    internal void SetFilePath(string filePath)
    {
        FilePath = System.IO.Path.GetFullPath(filePath);
        Name = System.IO.Path.GetFileNameWithoutExtension(FilePath);
    }
}

/// <summary>Values of the New Project dialog (P2-005 §4 New Project dialog).</summary>
public sealed record NewProjectRequest(
    string ProjectName,
    string Location,
    string SolutionName,
    bool CreateDirectoryForSolution);

/// <summary>Reads and writes TSDM's own solution and project formats (P2-005 §7.7, §10):
/// <c>&lt;name&gt;.tsdmsln</c> lists project paths; <c>&lt;name&gt;.tsdmproj</c> holds connections
/// without secrets, queries with their connection reference, and miscellaneous files. Paths in
/// both files are relative with <c>/</c> separators.</summary>
public static class SqlSolutionFiles
{
    public const string SolutionExtension = ".tsdmsln";
    public const string ProjectExtension = ".tsdmproj";
    public const int FormatVersion = 1;

    /// <summary>The single template in the New Project dialog (P2-005 §4).</summary>
    public const string SqlScriptsTemplate = "SQL Scripts";

    private static readonly HashSet<string> PasswordKeywords = new(StringComparer.OrdinalIgnoreCase) { "Password", "PWD" };

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>Default location for new projects: <c>~/Documents/TSDM/Projects</c> (P2-005 §7.8).</summary>
    public static string DefaultProjectsLocation()
    {
        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments, Environment.SpecialFolderOption.DoNotVerify);
        if (string.IsNullOrEmpty(documents))
            documents = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Documents");
        return Path.Combine(documents, "TSDM", "Projects");
    }

    /// <summary>The folder remembered after creating, opening or saving <paramref name="filePath"/>
    /// (P2-005 §7.8): the folder that holds the solution's or project's own folder
    /// (<c>Location/Billing/Billing.tsdmsln</c> → <c>Location</c>), or the file's folder when the file
    /// does not sit in a folder named after it.</summary>
    public static string ProjectsFolderFor(string filePath)
    {
        var full = Path.GetFullPath(filePath);
        var directory = Path.GetDirectoryName(full)!;
        return string.Equals(Path.GetFileName(directory), Path.GetFileNameWithoutExtension(full), StringComparison.Ordinal) &&
            Path.GetDirectoryName(directory) is { Length: > 0 } parent
            ? parent
            : directory;
    }

    /// <summary>Where New Project, Open Project/Solution and Save Solution start (P2-005 §7.8): the
    /// remembered folder while it exists, otherwise <see cref="DefaultProjectsLocation"/>.</summary>
    public static string ResolveProjectsLocation(string? remembered) =>
        remembered is { Length: > 0 } && Path.IsPathFullyQualified(remembered) && Directory.Exists(remembered)
            ? remembered
            : DefaultProjectsLocation();

    /// <summary>First <c>&lt;prefix&gt;&lt;n&gt;</c> name whose project directory does not exist in
    /// <paramref name="location"/>.</summary>
    public static string NextProjectName(string location, string prefix)
    {
        for (var n = 1; ; n++)
        {
            var name = prefix + n;
            if (string.IsNullOrWhiteSpace(location) ||
                (!Directory.Exists(Path.Combine(location, name)) && !File.Exists(Path.Combine(location, name + SolutionExtension))))
                return name;
        }
    }

    /// <summary>Resource key of the first problem with <paramref name="request"/>, or null.</summary>
    public static string? Validate(NewProjectRequest request, SqlSolution? openSolution = null)
    {
        if (string.IsNullOrWhiteSpace(request.ProjectName))
            return "NewProjectNameRequired";
        if (!IsValidFileName(request.ProjectName))
            return "NewProjectNameInvalid";
        if (string.IsNullOrWhiteSpace(request.Location) || !Path.IsPathFullyQualified(request.Location))
            return "NewProjectLocationInvalid";
        if (openSolution == null)
        {
            if (string.IsNullOrWhiteSpace(request.SolutionName))
                return "NewProjectSolutionNameRequired";
            if (!IsValidFileName(request.SolutionName))
                return "NewProjectSolutionNameInvalid";
        }

        var (solutionFile, projectFile) = PlanPaths(request, openSolution);
        if (solutionFile != null && File.Exists(solutionFile))
            return "NewProjectSolutionExists";
        if (Directory.Exists(Path.GetDirectoryName(projectFile)) &&
            Directory.EnumerateFileSystemEntries(Path.GetDirectoryName(projectFile)!).Any())
            return "NewProjectDirectoryExists";
        if (openSolution?.Projects.Any(project => string.Equals(project.Name, request.ProjectName, StringComparison.OrdinalIgnoreCase)) == true)
            return "NewProjectDirectoryExists";
        return null;
    }

    /// <summary>Creates a project on disk. With no open solution it also creates the solution
    /// (P2-005 §7.1); otherwise it adds the project to <paramref name="openSolution"/> and saves it.</summary>
    public static SqlSolution CreateProject(NewProjectRequest request, SqlSolution? openSolution = null)
    {
        if (Validate(request, openSolution) is { } error)
            throw new InvalidOperationException(Localizer.CoreText(error));

        var (solutionFile, projectFile) = PlanPaths(request, openSolution);
        Directory.CreateDirectory(Path.GetDirectoryName(projectFile)!);
        var project = new SqlProject(projectFile);
        SaveProject(project);

        var solution = openSolution ?? new SqlSolution(request.SolutionName.Trim(), solutionFile);
        solution.Projects.Add(project);
        if (solution.FilePath != null)
            SaveSolution(solution);
        else
            solution.IsDirty = true;
        return solution;
    }

    /// <summary>The solution file (null when adding to an open solution) and project file the request creates.
    /// "Create directory for solution" puts both under <c>Location/SolutionName</c>.</summary>
    public static (string? SolutionFile, string ProjectFile) PlanPaths(NewProjectRequest request, SqlSolution? openSolution = null)
    {
        var projectName = request.ProjectName.Trim();
        string root;
        string? solutionFile = null;
        if (openSolution != null)
        {
            root = openSolution.FilePath is { } existing ? Path.GetDirectoryName(existing)! : request.Location;
        }
        else
        {
            var solutionName = request.SolutionName.Trim();
            root = request.CreateDirectoryForSolution ? Path.Combine(request.Location, solutionName) : request.Location;
            solutionFile = Path.Combine(root, solutionName + SolutionExtension);
        }
        var projectFile = Path.Combine(root, projectName, projectName + ProjectExtension);
        return (solutionFile is null ? null : Path.GetFullPath(solutionFile), Path.GetFullPath(projectFile));
    }

    public static void SaveSolution(SqlSolution solution, string? filePath = null)
    {
        ArgumentNullException.ThrowIfNull(solution);
        var target = filePath ?? solution.FilePath ?? throw new InvalidOperationException("The solution has no file path.");
        var directory = Path.GetDirectoryName(Path.GetFullPath(target))!;
        var dto = new SolutionDto(FormatVersion,
            [.. solution.Projects.Select(project => ToRelative(directory, project.FilePath))]);
        WriteAtomically(target, JsonSerializer.Serialize(dto, Json));
        solution.SetFilePath(target);
        solution.IsDirty = false;
    }

    public static void SaveProject(SqlProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        var directory = project.DirectoryPath;
        var dto = new ProjectDto(
            FormatVersion,
            [.. project.Connections.Select(connection => new ConnectionDto(
                connection.Name, WithoutSecrets(connection.Profile), connection.Created))],
            [.. project.Queries.Select(query => new QueryDto(ToRelative(directory, query.Path), query.Connection))],
            [.. project.Miscellaneous.Select(path => ToRelative(directory, path))]);
        WriteAtomically(project.FilePath, JsonSerializer.Serialize(dto, Json));
    }

    /// <summary>Opens a <c>.tsdmsln</c>, or a <c>.tsdmproj</c> wrapped in a new unsaved solution named
    /// after the project.</summary>
    public static SqlSolution Open(string path)
    {
        var full = Path.GetFullPath(path);
        if (string.Equals(Path.GetExtension(full), ProjectExtension, StringComparison.OrdinalIgnoreCase))
        {
            var single = new SqlSolution(Path.GetFileNameWithoutExtension(full), null) { IsDirty = true };
            single.Projects.Add(LoadProject(full));
            return single;
        }

        var dto = Deserialize<SolutionDto>(full);
        var solution = new SqlSolution(Path.GetFileNameWithoutExtension(full), full);
        var directory = Path.GetDirectoryName(full)!;
        foreach (var relative in dto.Projects ?? [])
        {
            if (string.IsNullOrWhiteSpace(relative))
                continue;
            solution.Projects.Add(LoadProject(FromRelative(directory, relative)));
        }
        return solution;
    }

    public static SqlProject LoadProject(string path)
    {
        var project = new SqlProject(path);
        var dto = Deserialize<ProjectDto>(project.FilePath);
        var directory = project.DirectoryPath;
        foreach (var connection in dto.Connections ?? [])
        {
            if (connection?.Profile is { } profile && !string.IsNullOrWhiteSpace(connection.Name))
                project.Connections.Add(new ProjectConnection(connection.Name, WithoutSecrets(profile), connection.Created));
        }
        foreach (var query in dto.Queries ?? [])
        {
            if (!string.IsNullOrWhiteSpace(query?.Path))
                project.Queries.Add(new ProjectQuery(FromRelative(directory, query.Path), query.Connection));
        }
        foreach (var misc in dto.Miscellaneous ?? [])
        {
            if (!string.IsNullOrWhiteSpace(misc))
                project.Miscellaneous.Add(FromRelative(directory, misc));
        }
        return project;
    }

    /// <summary>Relative path from <paramref name="directory"/> with <c>/</c> separators (P2-005 §10).</summary>
    public static string ToRelative(string directory, string path) =>
        Path.GetRelativePath(directory, path).Replace(Path.DirectorySeparatorChar, '/');

    public static string FromRelative(string directory, string relative) =>
        Path.GetFullPath(Path.Combine(directory, relative.Replace('/', Path.DirectorySeparatorChar)));

    /// <summary>Drops any <c>Password</c>/<c>PWD</c> pair from the additional parameters so no secret
    /// reaches a project file, even from a hand-edited profile.</summary>
    internal static ConnectionProfile WithoutSecrets(ConnectionProfile profile)
    {
        if (string.IsNullOrWhiteSpace(profile.AdditionalParameters))
            return profile;
        var pairs = profile.AdditionalParameters.ReplaceLineEndings(";")
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(pair => !PasswordKeywords.Contains(pair.Split('=', 2)[0].Trim()));
        return profile with { AdditionalParameters = string.Join(";", pairs) };
    }

    private static bool IsValidFileName(string name)
    {
        var trimmed = name.Trim();
        return trimmed.Length > 0 && trimmed is not ("." or "..") &&
            trimmed.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && !trimmed.Contains('\\', StringComparison.Ordinal);
    }

    private static T Deserialize<T>(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<T>(File.ReadAllText(path), Json)
                ?? throw new InvalidDataException(Localizer.CoreText("SolutionFileInvalid", path));
        }
        catch (JsonException error)
        {
            throw new InvalidDataException(Localizer.CoreText("SolutionFileInvalid", path), error);
        }
    }

    private static void WriteAtomically(string path, string content)
    {
        var full = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        var temp = full + ".tmp";
        File.WriteAllText(temp, content + Environment.NewLine);
        File.Move(temp, full, overwrite: true);
    }

    private sealed record SolutionDto(int Version, string[]? Projects);

    private sealed record ProjectDto(int Version, ConnectionDto[]? Connections, QueryDto[]? Queries, string[]? Miscellaneous);

    private sealed record ConnectionDto(string Name, ConnectionProfile? Profile, DateTimeOffset Created);

    private sealed record QueryDto(string Path, string? Connection);
}

/// <summary>Holds the one open solution (P2-005 §7.1) and announces when it opens, closes or changes.</summary>
public sealed class SolutionWorkspace
{
    public SqlSolution? Current { get; private set; }

    public event EventHandler? Changed;

    public void Open(SqlSolution solution)
    {
        ArgumentNullException.ThrowIfNull(solution);
        Current = solution;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Close()
    {
        if (Current == null)
            return;
        Current = null;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Announces a structural change to <see cref="Current"/> (a project added or saved).</summary>
    public void NotifyChanged() => Changed?.Invoke(this, EventArgs.Empty);
}
