using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public partial class SqlCmdScriptTests
{
    private static IReadOnlyList<ScriptBatch> SplitWithFiles(string text, Dictionary<string, string> files,
        string baseDirectory = "/scripts") =>
        SqlCmdScript.Split(text, BatchSplitter.DefaultSeparator, NoEnvironment,
            new SqlCmdOptions(baseDirectory, "/home/me", path => files.TryGetValue(path, out var content)
                ? content
                : throw new FileNotFoundException("Could not find file.", path)));

    [Fact]
    public void P2008_04_IncludedFileBatchesRunInPlaceAndMapToTheRLine()
    {
        var files = new Dictionary<string, string>
        {
            ["/scripts/other.sql"] = "SELECT 2\nGO\nSELECT 3 AS [in other]\n",
            ["/scripts/sub/inner.sql"] = ":setvar who inner\nSELECT '$(who)'"
        };
        var batches = SplitWithFiles("SELECT 1\nGO\n:r other.sql\nSELECT 4\nGO\n:r \"sub/inner.sql\"\nGO\nSELECT 5", files);

        Assert.Equal(["SELECT 1\n", "SELECT 2\n", "SELECT 3 AS [in other]\nSELECT 4\n", "\nSELECT 'inner'\n", "SELECT 5"],
            batches.Select(batch => batch.Text));
        // Lines from other.sql map to the :r line (editor line 3); SELECT 4 keeps its own line 4.
        Assert.Equal(3, batches[1].EditorLine(1));
        Assert.Equal(3, batches[2].EditorLine(1));
        Assert.Equal(4, batches[2].EditorLine(2));
        Assert.Equal(6, batches[3].EditorLine(2));
        Assert.Equal(8, batches[4].EditorLine(1));
        Assert.All(batches, batch => Assert.Empty(batch.ScriptIssues));
    }

    [Fact]
    public void P2008_04_IncludePathsResolveRelativeToTheIncludingFileWithHomeAndBackslashes()
    {
        var files = new Dictionary<string, string>
        {
            ["/scripts/a/first.sql"] = ":r second.sql",
            ["/scripts/a/second.sql"] = "SELECT 'second'",
            ["/home/me/lib/third.sql"] = "SELECT 'third'"
        };
        Assert.Equal("SELECT 'second'\n", SplitWithFiles(":r a\\first.sql\n", files)[0].Text);
        Assert.Equal("SELECT 'third'", SplitWithFiles(":r ~/lib/third.sql", files)[0].Text);
        Assert.Equal("\nSELECT 'third'", SplitWithFiles(":setvar lib ~/lib\n:r $(lib)/third.sql", files)[0].Text);
    }

    [Fact]
    public void P2008_04_MissingOrTooDeepIncludesStopTheRun()
    {
        var missing = SplitWithFiles("SELECT 1\nGO\n:r nope.sql\nSELECT 2", []);
        var issue = Assert.Single(missing.SelectMany(batch => batch.ScriptIssues));
        Assert.Equal(SqlCmdIssueKind.IncludeFailed, issue.Kind);
        Assert.StartsWith("/scripts/nope.sql: ", issue.Argument, StringComparison.Ordinal);
        Assert.True(issue.StopsRun);
        Assert.Equal(2, issue.Line);

        var loop = SplitWithFiles(":r self.sql", new Dictionary<string, string> { ["/scripts/self.sql"] = ":r self.sql" });
        Assert.Equal(SqlCmdIssueKind.IncludeTooDeep, Assert.Single(loop.SelectMany(batch => batch.ScriptIssues)).Kind);
    }

    [Fact]
    public void P2008_05_OnErrorAndRedirectsBecomeActionsOfTheirBatch()
    {
        var batches = Split("SELECT 1\nGO\n:on error exit\n:out /tmp/out.txt\n:error STDERR\nSELECT 2\n:On Error ignore");
        Assert.Empty(batches[0].SqlCmdActions);
        Assert.Equal(
            [
                new SqlCmdOnError(2, true),
                new SqlCmdRedirect(3, false, SqlCmdTarget.File, "/tmp/out.txt"),
                new SqlCmdRedirect(4, true, SqlCmdTarget.Stderr, null),
                new SqlCmdOnError(6, false)
            ],
            batches[1].SqlCmdActions);
        Assert.Same(batches[0].SqlCmdRun, batches[1].SqlCmdRun);
        Assert.Equal(SqlCmdIssueKind.SyntaxError, Assert.Single(Split(":on error maybe").Single().ScriptIssues).Kind);
    }

    [Fact]
    public void P2008_06_ShellCommandIsAnActionWithTheScriptFolder()
    {
        var batch = Assert.Single(SplitWithFiles(":setvar word hi\n!! echo $(word)", []));
        Assert.Equal(new SqlCmdShell(1, "echo hi", "/scripts"), Assert.Single(batch.SqlCmdActions));
        Assert.Empty(batch.ScriptIssues);
    }

    [Fact]
    public void P2008_07_ConnectParsesServerTimeoutAndSqlLogin()
    {
        var connect = Assert.IsType<SqlCmdConnect>(Assert.Single(Assert.Single(
            Split(":setvar pw \"s3 cret\"\n:connect 127.0.0.1,15417 -l 5 -U sa -P \"$(pw)\"\nSELECT @@VERSION")).SqlCmdActions));
        Assert.Equal(new SqlCmdConnect(1, "127.0.0.1,15417", 5, "sa", "s3 cret"), connect);
        Assert.DoesNotContain("s3 cret", connect.ToString(), StringComparison.Ordinal);
        Assert.Equal(new SqlCmdConnect(0, @"srv\inst", null, null, null),
            Assert.Single(Split(@":connect srv\inst").Single().SqlCmdActions));
        // -P without a value (or without -U) fails rather than prompting (P2-008 §7.4).
        Assert.Equal(SqlCmdIssueKind.SyntaxError, Assert.Single(Split(":connect srv -U sa -P").Single().ScriptIssues).Kind);
        Assert.Equal(SqlCmdIssueKind.SyntaxError, Assert.Single(Split(":connect").Single().ScriptIssues).Kind);
    }

    [Fact]
    public void P2008_ExitStopsReadingAndTheStatementFormSendsTheBatch()
    {
        var bare = Split("SELECT 1\nGO\nSELECT 2\n:exit\nSELECT 3");
        Assert.Equal(["SELECT 1\n", "SELECT 2\n"], bare.Select(batch => batch.Text));
        Assert.Equal(new SqlCmdExit(3, false), Assert.Single(bare[1].SqlCmdActions));

        var quit = Split(":QUIT\nSELECT 3");
        Assert.Equal(new SqlCmdExit(0, false), Assert.Single(quit.Single().SqlCmdActions));

        var statement = Split("SELECT 1\n:exit(SELECT 2)\nSELECT 3");
        Assert.Equal("SELECT 1\nSELECT 2", Assert.Single(statement).Text);
        Assert.Equal(new SqlCmdExit(1, true), Assert.Single(statement[0].SqlCmdActions));
    }
}
