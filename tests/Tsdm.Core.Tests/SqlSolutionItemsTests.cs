using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

/// <summary>P2-005 project item operations (issue #129).</summary>
public sealed class SqlSolutionItemsTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("tsdm-items-").FullName;
    private readonly SqlSolution _solution;

    public SqlSolutionItemsTests()
    {
        _solution = SqlSolutionFiles.CreateProject(new NewProjectRequest("Billing", _root, "Ops", true));
        SqlSolutionFiles.CreateProject(new NewProjectRequest("Reports", _root, "", false), _solution);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private SqlProject Billing => _solution.Projects[0];

    private SqlProject Reports => _solution.Projects[1];

    [Fact]
    public void P2005_02_AddNewQuery_CreatesNumberedFileWithConnection()
    {
        var connection = SqlSolutionItems.AddConnection(Billing, new ConnectionProfile("srv01", "sa"), DateTimeOffset.UnixEpoch);

        var first = SqlSolutionItems.AddNewQuery(Billing, connection);
        var second = SqlSolutionItems.AddNewQuery(Billing, null);

        Assert.Equal(Path.Combine(Billing.DirectoryPath, "SQLQuery1.sql"), first);
        Assert.Equal(Path.Combine(Billing.DirectoryPath, "SQLQuery2.sql"), second);
        Assert.True(File.Exists(first));
        var reloaded = SqlSolutionFiles.LoadProject(Billing.FilePath);
        Assert.Equal([("SQLQuery1.sql", "srv01:sa"), ("SQLQuery2.sql", (string?)null)],
            reloaded.Queries.Select(query => (Path.GetFileName(query.Path), query.Connection)));
    }

    [Fact]
    public void P2005_03_ProfileFor_ReturnsAssociatedConnectionAfterReopen()
    {
        var connection = SqlSolutionItems.AddConnection(Billing,
            new ConnectionProfile("srv01", "sa") { Database = "Billing" }, DateTimeOffset.UnixEpoch);
        var query = SqlSolutionItems.AddNewQuery(Billing, connection);

        var reopened = SqlSolutionFiles.Open(_solution.FilePath!);
        var project = Assert.IsType<SqlProject>(SqlSolutionItems.FindProject(reopened, query));

        var profile = Assert.IsType<ConnectionProfile>(SqlSolutionItems.ProfileFor(project, query));
        Assert.Equal("srv01", profile.Server);
        Assert.Equal("Billing", profile.Database);
    }

    [Fact]
    public void P2005_AddConnection_NumbersDuplicatesAndStoresNoPassword()
    {
        var profile = new ConnectionProfile("srv01", "sa") { AdditionalParameters = "PWD=secret;Application Name=x" };

        Assert.Equal("srv01:sa", SqlSolutionItems.AddConnection(Billing, profile, DateTimeOffset.UnixEpoch));
        Assert.Equal("srv01:sa (2)", SqlSolutionItems.AddConnection(Billing, profile, DateTimeOffset.UnixEpoch));
        Assert.DoesNotContain("secret", File.ReadAllText(Billing.FilePath), StringComparison.Ordinal);
    }

    [Fact]
    public void P2005_04_Rename_MovesFileKeepsExtensionAndConnection()
    {
        var connection = SqlSolutionItems.AddConnection(Billing, new ConnectionProfile("srv01", "sa"), DateTimeOffset.UnixEpoch);
        var query = SqlSolutionItems.AddNewQuery(Billing, connection);

        var renamed = SqlSolutionItems.Rename(Billing, query, "monthly_close");

        Assert.Equal(Path.Combine(Billing.DirectoryPath, "monthly_close.sql"), renamed);
        Assert.False(File.Exists(query));
        Assert.True(File.Exists(renamed));
        Assert.Equal("srv01:sa", Assert.Single(SqlSolutionFiles.LoadProject(Billing.FilePath).Queries).Connection);
    }

    [Theory]
    [InlineData("", "SolutionItemNameRequired")]
    [InlineData("a/b.sql", "SolutionItemNameInvalid")]
    public void P2005_04_Rename_RejectsBadNames(string name, string key)
    {
        var query = SqlSolutionItems.AddNewQuery(Billing, null);

        var error = Assert.Throws<InvalidOperationException>(() => SqlSolutionItems.Rename(Billing, query, name));
        Assert.Equal(Localizer.CoreText(key), error.Message);
    }

    [Fact]
    public void P2005_04_Rename_RejectsExistingFile()
    {
        var first = SqlSolutionItems.AddNewQuery(Billing, null);
        SqlSolutionItems.AddNewQuery(Billing, null);

        Assert.Throws<InvalidOperationException>(() => SqlSolutionItems.Rename(Billing, first, "SQLQuery2.sql"));
        Assert.True(File.Exists(first));
    }

    [Fact]
    public void P2005_04_Remove_KeepsFileAndDeleteRemovesIt()
    {
        var kept = SqlSolutionItems.AddNewQuery(Billing, null);
        var deleted = SqlSolutionItems.AddNewQuery(Billing, null);

        SqlSolutionItems.Remove(Billing, kept);
        SqlSolutionItems.Delete(Billing, deleted);

        Assert.Empty(SqlSolutionFiles.LoadProject(Billing.FilePath).Queries);
        Assert.True(File.Exists(kept));
        Assert.False(File.Exists(deleted));
    }

    [Fact]
    public void P2005_04_MoveBetweenProjects_MovesFileAndCopiesConnectionDefinition()
    {
        var connection = SqlSolutionItems.AddConnection(Billing, new ConnectionProfile("srv01", "sa"), DateTimeOffset.UnixEpoch);
        var query = SqlSolutionItems.AddNewQuery(Billing, connection);

        var moved = SqlSolutionItems.Transfer(Billing, query, Reports, copy: false);

        Assert.Equal(Path.Combine(Reports.DirectoryPath, "SQLQuery1.sql"), moved);
        Assert.False(File.Exists(query));
        Assert.True(File.Exists(moved));
        Assert.Empty(SqlSolutionFiles.LoadProject(Billing.FilePath).Queries);
        var target = SqlSolutionFiles.LoadProject(Reports.FilePath);
        Assert.Equal("srv01:sa", Assert.Single(target.Queries).Connection);
        Assert.Equal("srv01:sa", Assert.Single(target.Connections).Name);
    }

    [Fact]
    public void P2005_04_CopyBetweenProjects_KeepsSourceAndNumbersCollisions()
    {
        var query = SqlSolutionItems.AddNewQuery(Billing, null);
        SqlSolutionItems.AddNewQuery(Reports, null); // Reports already has SQLQuery1.sql

        var copied = SqlSolutionItems.Transfer(Billing, query, Reports, copy: true);

        Assert.Equal(Path.Combine(Reports.DirectoryPath, "SQLQuery1 (2).sql"), copied);
        Assert.True(File.Exists(query));
        Assert.Single(Billing.Queries);
        Assert.Equal(2, SqlSolutionFiles.LoadProject(Reports.FilePath).Queries.Count);
    }

    [Fact]
    public void P2005_04_CopyWithinProject_CreatesCopy()
    {
        var query = SqlSolutionItems.AddNewQuery(Billing, null);

        var copied = SqlSolutionItems.Transfer(Billing, query, Billing, copy: true);

        Assert.Equal(Path.Combine(Billing.DirectoryPath, "SQLQuery1 - Copy.sql"), copied);
        Assert.Equal(2, Billing.Queries.Count);
    }

    [Fact]
    public void P2005_AddExistingItem_CopiesOutsideFilesAndSortsByType()
    {
        var outsideSql = Path.Combine(_root, "fix_rounding.sql");
        var outsideText = Path.Combine(_root, "notes.txt");
        File.WriteAllText(outsideSql, "SELECT 1;");
        File.WriteAllText(outsideText, "notes");

        var sql = SqlSolutionItems.AddExistingItem(Billing, outsideSql);
        var text = SqlSolutionItems.AddExistingItem(Billing, outsideText);

        Assert.Equal(Path.Combine(Billing.DirectoryPath, "fix_rounding.sql"), sql);
        Assert.Equal("SELECT 1;", File.ReadAllText(sql));
        Assert.True(File.Exists(outsideSql));
        Assert.Equal([sql], Billing.Queries.Select(query => query.Path));
        Assert.Equal([text], Billing.Miscellaneous);
    }

    [Fact]
    public void P2005_RemoveConnection_ClearsAssociations()
    {
        var connection = SqlSolutionItems.AddConnection(Billing, new ConnectionProfile("srv01", "sa"), DateTimeOffset.UnixEpoch);
        var query = SqlSolutionItems.AddNewQuery(Billing, connection);

        SqlSolutionItems.RemoveConnection(Billing, connection);

        Assert.Empty(Billing.Connections);
        Assert.Null(Assert.Single(Billing.Queries).Connection);
        Assert.Null(SqlSolutionItems.ProfileFor(Billing, query));
    }

    [Fact]
    public void P2005_03_Associate_UpdatesAndClearsConnection()
    {
        var connection = SqlSolutionItems.AddConnection(Billing, new ConnectionProfile("srv01", "sa"), DateTimeOffset.UnixEpoch);
        var query = SqlSolutionItems.AddNewQuery(Billing, null);

        SqlSolutionItems.Associate(Billing, query, connection);
        Assert.Equal("srv01:sa", SqlSolutionFiles.LoadProject(Billing.FilePath).Queries[0].Connection);

        SqlSolutionItems.Associate(Billing, query, "unknown");
        Assert.Null(SqlSolutionFiles.LoadProject(Billing.FilePath).Queries[0].Connection);
    }
}
