using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

/// <summary>P2-005 solution and project file formats (issue #101).</summary>
public sealed class SqlSolutionTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("tsdm-solution-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void P2005_01_NewProject_CreatesSolutionWithOneProject()
    {
        var solution = SqlSolutionFiles.CreateProject(new NewProjectRequest("BillingScripts", _root, "Billing", true));

        Assert.Equal("Billing", solution.Name);
        Assert.Equal(Path.Combine(_root, "Billing", "Billing.tsdmsln"), solution.FilePath);
        Assert.False(solution.IsDirty);
        var project = Assert.Single(solution.Projects);
        Assert.Equal("BillingScripts", project.Name);
        Assert.Equal(Path.Combine(_root, "Billing", "BillingScripts", "BillingScripts.tsdmproj"), project.FilePath);
        Assert.True(File.Exists(solution.FilePath));
        Assert.True(File.Exists(project.FilePath));
        Assert.Empty(project.Connections);
        Assert.Empty(project.Queries);
        Assert.Empty(project.Miscellaneous);
    }

    [Fact]
    public void P2005_01_WithoutSolutionDirectory_SolutionSitsInLocation()
    {
        var (solutionFile, projectFile) = SqlSolutionFiles.PlanPaths(new NewProjectRequest("Scripts", _root, "Ops", false));

        Assert.Equal(Path.Combine(_root, "Ops.tsdmsln"), solutionFile);
        Assert.Equal(Path.Combine(_root, "Scripts", "Scripts.tsdmproj"), projectFile);
    }

    [Fact]
    public void P2005_SolutionFile_ListsRelativeProjectPathsWithForwardSlashes()
    {
        var solution = SqlSolutionFiles.CreateProject(new NewProjectRequest("BillingScripts", _root, "Billing", true));

        var json = File.ReadAllText(solution.FilePath!);
        Assert.Contains("\"BillingScripts/BillingScripts.tsdmproj\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain(_root, json, StringComparison.Ordinal);
    }

    [Fact]
    public void P2005_ProjectFile_RoundTripsConnectionsQueriesAndMiscellaneous()
    {
        var solution = SqlSolutionFiles.CreateProject(new NewProjectRequest("BillingScripts", _root, "Billing", true));
        var project = solution.Projects[0];
        var created = new DateTimeOffset(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);
        project.Connections.Add(new ProjectConnection("srv01:sa",
            new ConnectionProfile("srv01", "sa") { Database = "Billing", ConnectionTimeoutSeconds = 15 }, created));
        project.Queries.Add(new ProjectQuery(Path.Combine(project.DirectoryPath, "monthly_close.sql"), "srv01:sa"));
        project.Miscellaneous.Add(Path.Combine(project.DirectoryPath, "notes", "notes.txt"));
        SqlSolutionFiles.SaveProject(project);

        var json = File.ReadAllText(project.FilePath);
        Assert.Contains("\"notes/notes.txt\"", json, StringComparison.Ordinal);
        Assert.Contains("\"SqlLogin\"", json, StringComparison.Ordinal);

        var reopened = SqlSolutionFiles.Open(solution.FilePath!);
        var loaded = Assert.Single(reopened.Projects);
        var connection = Assert.Single(loaded.Connections);
        Assert.Equal("srv01:sa", connection.Name);
        Assert.Equal("srv01", connection.Profile.Server);
        Assert.Equal("Billing", connection.Profile.Database);
        Assert.Equal(15, connection.Profile.ConnectionTimeoutSeconds);
        Assert.Equal(created, connection.Created);
        var query = Assert.Single(loaded.Queries);
        Assert.Equal(Path.Combine(project.DirectoryPath, "monthly_close.sql"), query.Path);
        Assert.Equal("srv01:sa", query.Connection);
        Assert.Equal(Path.Combine(project.DirectoryPath, "notes", "notes.txt"), Assert.Single(loaded.Miscellaneous));
        Assert.True(reopened.ContainsItem(query.Path));
    }

    [Fact]
    public void P2005_05_ProjectFilesContainNoPasswords()
    {
        const string secret = "Sup3r-Secret!";
        var solution = SqlSolutionFiles.CreateProject(new NewProjectRequest("BillingScripts", _root, "Billing", true));
        var project = solution.Projects[0];
        project.Connections.Add(new ProjectConnection("srv01:sa",
            new ConnectionProfile("srv01", "sa") { AdditionalParameters = $"Application Name=Ops;Password={secret};PWD={secret}" },
            DateTimeOffset.UnixEpoch));
        SqlSolutionFiles.SaveProject(project);

        foreach (var file in Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(file);
            Assert.DoesNotContain(secret, text, StringComparison.Ordinal);
            Assert.DoesNotContain("password", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("pwd", text, StringComparison.OrdinalIgnoreCase);
        }
        Assert.Equal("Application Name=Ops",
            SqlSolutionFiles.LoadProject(project.FilePath).Connections[0].Profile.AdditionalParameters);
    }

    [Fact]
    public void P2005_NewProjectWithOpenSolution_AddsProjectToIt()
    {
        var solution = SqlSolutionFiles.CreateProject(new NewProjectRequest("BillingScripts", _root, "Billing", true));

        var same = SqlSolutionFiles.CreateProject(new NewProjectRequest("Reports", _root, "", false), solution);

        Assert.Same(solution, same);
        Assert.Equal(["BillingScripts", "Reports"], solution.Projects.Select(project => project.Name));
        Assert.Equal(Path.Combine(_root, "Billing", "Reports", "Reports.tsdmproj"), solution.Projects[1].FilePath);
        Assert.Equal(2, SqlSolutionFiles.Open(solution.FilePath!).Projects.Count);
    }

    [Fact]
    public void P2005_OpenProjectFile_WrapsItInUnsavedSolution()
    {
        var solution = SqlSolutionFiles.CreateProject(new NewProjectRequest("BillingScripts", _root, "Billing", true));

        var opened = SqlSolutionFiles.Open(solution.Projects[0].FilePath);

        Assert.Null(opened.FilePath);
        Assert.True(opened.IsDirty);
        Assert.Equal("BillingScripts", opened.Name);
        Assert.Single(opened.Projects);
    }

    [Theory]
    [InlineData("", "Billing", "NewProjectNameRequired")]
    [InlineData("a/b", "Billing", "NewProjectNameInvalid")]
    [InlineData("Scripts", "", "NewProjectSolutionNameRequired")]
    [InlineData("Scripts", "..", "NewProjectSolutionNameInvalid")]
    public void P2005_Validate_RejectsBadNames(string project, string solution, string expected)
    {
        Assert.Equal(expected, SqlSolutionFiles.Validate(new NewProjectRequest(project, _root, solution, true)));
    }

    [Fact]
    public void P2005_Validate_RejectsRelativeLocationAndExistingSolution()
    {
        Assert.Equal("NewProjectLocationInvalid",
            SqlSolutionFiles.Validate(new NewProjectRequest("Scripts", "relative/dir", "Ops", true)));

        SqlSolutionFiles.CreateProject(new NewProjectRequest("Scripts", _root, "Ops", true));
        Assert.Equal("NewProjectSolutionExists",
            SqlSolutionFiles.Validate(new NewProjectRequest("Other", _root, "Ops", true)));
    }

    [Fact]
    public void P2005_NextProjectName_SkipsExistingDirectories()
    {
        Directory.CreateDirectory(Path.Combine(_root, "SQL Scripts1"));

        Assert.Equal("SQL Scripts2", SqlSolutionFiles.NextProjectName(_root, "SQL Scripts"));
    }

    [Fact]
    public void P2005_08_DefaultLocation_IsDocumentsTsdmProjects()
    {
        Assert.EndsWith(Path.Combine("TSDM", "Projects"), SqlSolutionFiles.DefaultProjectsLocation(), StringComparison.Ordinal);
    }

    [Fact]
    public void P2005_08_ProjectsFolderFor_IsTheFolderHoldingTheSolutionsOwnFolder()
    {
        Assert.Equal(_root, SqlSolutionFiles.ProjectsFolderFor(Path.Combine(_root, "Billing", "Billing.tsdmsln")));
        Assert.Equal(_root, SqlSolutionFiles.ProjectsFolderFor(Path.Combine(_root, "Billing.tsdmsln")));
        Assert.Equal(Path.Combine(_root, "Billing"),
            SqlSolutionFiles.ProjectsFolderFor(Path.Combine(_root, "Billing", "Scripts", "Scripts.tsdmproj")));
    }

    [Fact]
    public void P2005_08_ResolveProjectsLocation_FallsBackToDefaultWhenUnsetOrMissing()
    {
        Assert.Equal(_root, SqlSolutionFiles.ResolveProjectsLocation(_root));
        Assert.Equal(SqlSolutionFiles.DefaultProjectsLocation(), SqlSolutionFiles.ResolveProjectsLocation(""));
        Assert.Equal(SqlSolutionFiles.DefaultProjectsLocation(), SqlSolutionFiles.ResolveProjectsLocation(null));
        Assert.Equal(SqlSolutionFiles.DefaultProjectsLocation(),
            SqlSolutionFiles.ResolveProjectsLocation(Path.Combine(_root, "deleted")));
        Assert.Equal(SqlSolutionFiles.DefaultProjectsLocation(), SqlSolutionFiles.ResolveProjectsLocation("relative"));
    }

    [Fact]
    public void P2005_OpenInvalidFile_ThrowsInvalidData()
    {
        var path = Path.Combine(_root, "broken.tsdmsln");
        File.WriteAllText(path, "{ not json");

        Assert.Throws<InvalidDataException>(() => SqlSolutionFiles.Open(path));
    }
}
