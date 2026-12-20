using Tsdm.Core;
using Tsdm.Data;
using Xunit;
using static Tsdm.Data.BatchEvent;

namespace Tsdm.Data.Tests;

public partial class BatchScriptRunnerTests
{
    private static readonly Func<string, string?> NoEnvironment = _ => null;

    private static IReadOnlyList<ScriptBatch> SqlCmd(string text) => SqlCmdScript.Split(text, "GO", NoEnvironment);

    private static FakeSession FailingOn(string marker) => new()
    {
        Respond = sql => sql.Contains(marker, StringComparison.Ordinal)
            ? (BatchOutcome.Failed, [new Diagnostic(208, 16, 1, 1, null, "Invalid object name 'nope'.")])
            : (BatchOutcome.Succeeded, [])
    };

    [Fact]
    public async Task P2008_05_OnErrorExitStopsAtTheFirstFailingBatch()
    {
        var session = FailingOn("nope");
        List<BatchEvent> events = [];
        var batches = SqlCmd(":on error exit\nSELECT 1\nGO\nSELECT * FROM nope\nGO\nSELECT 3");
        var outcome = await BatchScriptRunner.RunAsync(session, batches, events.Add,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(BatchOutcome.Failed, outcome.Outcome);
        Assert.Equal(["\nSELECT 1\n", "SELECT * FROM nope\n"], session.Sent);
        Assert.Equal(new SqlCmdNotice(SqlCmdNoticeKind.StoppedOnError, string.Empty), events.OfType<SqlCmdNotice>().Single());
        Assert.True(batches[0].SqlCmdRun!.Stopped);
    }

    [Fact]
    public async Task P2008_05_OnErrorIgnoreKeepsGoing()
    {
        var session = FailingOn("nope");
        await BatchScriptRunner.RunAsync(session, SqlCmd(":on error exit\n:on error ignore\nSELECT * FROM nope\nGO\nSELECT 3"),
            _ => { }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(2, session.Sent.Count);
    }

    [Fact]
    public async Task P2008_ExitSkipsItsBatchAndExitStatementSendsItThenStops()
    {
        var session = new FakeSession();
        await BatchScriptRunner.RunAsync(session, SqlCmd("SELECT 1\nGO\nSELECT 2\n:exit\nGO\nSELECT 3"), _ => { },
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(["SELECT 1\n"], session.Sent);

        session = new FakeSession();
        await BatchScriptRunner.RunAsync(session, SqlCmd("SELECT 1\nGO\n:exit(SELECT 2)\nGO\nSELECT 3"), _ => { },
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(["SELECT 1\n", "SELECT 2"], session.Sent);
    }

    [Fact]
    public async Task P2008_06_ShellOutputArrivesBeforeItsBatchWithTheShellNoticeOnce()
    {
        var session = new FakeSession();
        List<BatchEvent> events = [];
        await BatchScriptRunner.RunAsync(session, SqlCmd("!! echo hi\nSELECT 1\nGO\n!! echo oops 1>&2"), events.Add,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(new SqlCmdNotice(SqlCmdNoticeKind.ShellUsed, SqlCmdShellRunner.ShellPath), events[0]);
        Assert.Equal(new SqlCmdOutput("hi", false), events[1]);
        Assert.IsType<BatchEnd>(events[2]);
        Assert.Equal(new SqlCmdOutput("oops", true), events[3]);
        Assert.Single(events.OfType<SqlCmdNotice>());
    }

    [Fact]
    public async Task P2008_ShellCommandsAreSkippedWhenNotAllowed()
    {
        var batches = SqlCmd("!! echo hi\nSELECT 1");
        batches[0].SqlCmdRun!.AllowShell = false;
        List<BatchEvent> events = [];
        await BatchScriptRunner.RunAsync(new FakeSession(), batches, events.Add,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(new SqlCmdNotice(SqlCmdNoticeKind.ShellSkipped, "echo hi"), events[0]);
        Assert.DoesNotContain(events, item => item is SqlCmdOutput);
    }

    [Fact]
    public async Task P2008_OutAndErrorFilesReceiveResultsAndErrorsAsText()
    {
        var directory = Directory.CreateTempSubdirectory("tsdm-sqlcmd-");
        try
        {
            var output = Path.Combine(directory.FullName, "out.txt");
            var errors = Path.Combine(directory.FullName, "err.txt");
            var session = new FakeSession
            {
                Respond = sql => sql.Contains("nope", StringComparison.Ordinal)
                    ? (BatchOutcome.Failed, [new Diagnostic(208, 16, 1, 1, null, "Invalid object name 'nope'.")])
                    : (BatchOutcome.Succeeded,
                        [new Columns(0, [new ResultColumn("n", "int", false)]), new Row(0, ["1"]), new SetEnd(0), new RowCount(0, 1)])
            };
            List<BatchEvent> events = [];
            var batches = SqlCmd($":out {output}\n:error \"{errors}\"\nSELECT 1 AS n\nGO\nSELECT * FROM nope\nGO\n:out stdout\nSELECT 1 AS n");
            await BatchScriptRunner.RunAsync(session, batches, events.Add, cancellationToken: TestContext.Current.CancellationToken);
            batches[0].SqlCmdRun!.Dispose();

            var text = File.ReadAllText(output);
            Assert.Contains("n", text, StringComparison.Ordinal);
            Assert.Contains("1", text, StringComparison.Ordinal);
            Assert.Equal("Msg 208, Level 16, State 1, Line 5\nInvalid object name 'nope'.\n", File.ReadAllText(errors).ReplaceLineEndings("\n"));
            // Errors went to the file; results of the last batch are back in the results pane.
            Assert.DoesNotContain(events, item => item is Diagnostic);
            Assert.Single(events.OfType<Columns>());
            Assert.Equal(2, events.OfType<RowCount>().Count());
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task P2008_OutStderrSendsResultsToMessagesAsText()
    {
        var session = new FakeSession
        {
            Respond = _ => (BatchOutcome.Succeeded, [new Columns(0, [new ResultColumn("name", "nvarchar", false, 10)]), new Row(0, ["Sales"]), new SetEnd(0)])
        };
        List<BatchEvent> events = [];
        await BatchScriptRunner.RunAsync(session, SqlCmd(":out stderr\nSELECT name"), events.Add,
            cancellationToken: TestContext.Current.CancellationToken);
        var lines = events.OfType<SqlCmdOutput>().Select(line => line.Text).ToList();
        Assert.StartsWith("name", lines[0], StringComparison.Ordinal);
        Assert.StartsWith("----", lines[1], StringComparison.Ordinal);
        Assert.StartsWith("Sales", lines[2], StringComparison.Ordinal);
        Assert.DoesNotContain(events, item => item is Columns or Row);
    }

    [Fact]
    public async Task P2008_RedirectToAnUnwritableFileStopsTheRun()
    {
        var session = new FakeSession();
        List<BatchEvent> events = [];
        var outcome = await BatchScriptRunner.RunAsync(session, SqlCmd(":out /nonexistent-folder/x/out.txt\nSELECT 1"), events.Add,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(BatchOutcome.Failed, outcome.Outcome);
        Assert.Empty(session.Sent);
        Assert.Equal(SqlCmdNoticeKind.RedirectFailed, Assert.Single(events.OfType<SqlCmdNotice>()).Kind);
    }
}
