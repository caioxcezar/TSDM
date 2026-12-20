using Tsdm.Core;
using Tsdm.Data;
using Xunit;
using static Tsdm.Data.BatchEvent;

namespace Tsdm.Data.Tests;

public partial class BatchScriptRunnerTests
{
    [Fact]
    public async Task QE003_04_EachBatchIsSentSeparatelyWithoutTheSeparator()
    {
        var session = new FakeSession();
        var outcome = await BatchScriptRunner.RunAsync(session, BatchSplitter.Split("SELECT 1\nGO\nSELECT 2"),
            _ => { }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(new BatchResult(BatchOutcome.Succeeded, true), outcome);
        Assert.Equal(["SELECT 1\n", "SELECT 2"], session.Sent);
    }

    [Fact]
    public async Task QE003_05_RepeatedBatchRunsCountTimesBetweenLoopMessages()
    {
        var session = new FakeSession();
        List<BatchEvent> events = [];
        await BatchScriptRunner.RunAsync(session, BatchSplitter.Split("PRINT 'x'\nGO 3"), events.Add,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(["PRINT 'x'\n", "PRINT 'x'\n", "PRINT 'x'\n"], session.Sent);
        Assert.Equal(new LoopStart(3), events[0]);
        Assert.Equal(new LoopEnd(3), events[^1]);
        Assert.Equal(3, events.Count(item => item is BatchEnd));
    }

    [Fact]
    public async Task QE003_07_ErrorLineIsTranslatedAndLaterBatchesStillRun()
    {
        var session = new FakeSession
        {
            Respond = sql => sql.Contains("SELEC ", StringComparison.Ordinal)
                ? (BatchOutcome.Failed, [new Diagnostic(102, 15, 1, 2, null, "Incorrect syntax")])
                : (BatchOutcome.Succeeded, [])
        };
        List<BatchEvent> events = [];
        var outcome = await BatchScriptRunner.RunAsync(session,
            BatchSplitter.Split("SELECT 1\nGO\nPRINT 'a'\nSELEC 2\nGO\nSELECT 3"), events.Add, firstLine: 10,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(new BatchResult(BatchOutcome.Failed, true), outcome);
        Assert.Equal(3, session.Sent.Count);
        // Server line 2 of the batch starting on script line 3, run from editor line 10.
        Assert.Equal(13, Assert.Single(events.OfType<Diagnostic>()).Line);
    }

    [Fact]
    public async Task P2008_03_UndefinedVariable_ReportsAndSendsNoFurtherBatches()
    {
        var session = new FakeSession();
        List<BatchEvent> events = [];
        var outcome = await BatchScriptRunner.RunAsync(session,
            SqlCmdScript.Split("SELECT 1\nGO\nSELECT $(x)\nGO\nSELECT 3", "GO", _ => null), events.Add, firstLine: 5,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(BatchOutcome.Failed, outcome.Outcome);
        Assert.True(outcome.CanReuseConnection);
        Assert.Equal(["SELECT 1\n"], session.Sent);
        Assert.Equal(new ScriptIssue(SqlCmdIssueKind.UndefinedVariable, "x", 7), Assert.Single(events.OfType<ScriptIssue>()));
    }

    [Fact]
    public async Task P2008_UnsupportedCommand_WarnsAndRunsTheRest()
    {
        var session = new FakeSession();
        List<BatchEvent> events = [];
        var outcome = await BatchScriptRunner.RunAsync(session, SqlCmdScript.Split("SELECT 1\nGO\n:help", "GO", _ => null),
            events.Add, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(BatchOutcome.Succeeded, outcome.Outcome);
        Assert.Equal(["SELECT 1\n"], session.Sent);
        Assert.Equal(SqlCmdIssueKind.UnsupportedCommand, Assert.Single(events.OfType<ScriptIssue>()).Kind);
    }

    [Theory]
    [InlineData(BatchOutcome.Canceled, true)]
    [InlineData(BatchOutcome.Canceled, false)]
    [InlineData(BatchOutcome.ConnectionLost, false)]
    [InlineData(BatchOutcome.TimedOut, false)]
    public async Task CancelOrUnusableSessionStopsRemainingBatches(BatchOutcome first, bool reusable)
    {
        var session = new FakeSession { Respond = _ => (first, []), Reusable = reusable };
        List<BatchEvent> events = [];
        var outcome = await BatchScriptRunner.RunAsync(session, BatchSplitter.Split("SELECT 1\nGO 2\nSELECT 2"),
            events.Add, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(new BatchResult(first, reusable), outcome);
        Assert.Single(session.Sent);
        Assert.DoesNotContain(events, item => item is LoopEnd);
    }

    [Fact]
    public async Task TimeoutOnReusableSessionContinuesWithNextBatch()
    {
        var session = new FakeSession
        {
            Respond = sql => sql.StartsWith("WAITFOR", StringComparison.Ordinal) ? (BatchOutcome.TimedOut, []) : (BatchOutcome.Succeeded, [])
        };
        var outcome = await BatchScriptRunner.RunAsync(session, BatchSplitter.Split("WAITFOR DELAY '00:00:10'\nGO\nSELECT 2"),
            _ => { }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(new BatchResult(BatchOutcome.TimedOut, true), outcome);
        Assert.Equal(2, session.Sent.Count);
    }

    [Fact]
    public async Task CancellationBeforeNextBatchStopsTheScript()
    {
        using var cancel = new CancellationTokenSource();
        var session = new FakeSession { Respond = _ => { cancel.Cancel(); return (BatchOutcome.Succeeded, []); } };
        var outcome = await BatchScriptRunner.RunAsync(session, BatchSplitter.Split("SELECT 1\nGO\nSELECT 2"),
            _ => { }, cancellationToken: cancel.Token);
        Assert.Equal(new BatchResult(BatchOutcome.Canceled, true), outcome);
        Assert.Single(session.Sent);
    }

    [Theory]
    [InlineData("tempdb", false)]
    [InlineData(null, true)]
    public async Task QE003_LostBatchDatabaseStateReachesTheCaller(string? database, bool unknown)
    {
        // A canceled run discards its queued events, so the lost session's database travels in the result.
        var session = new FakeSession
        {
            Respond = sql => (sql.StartsWith("USE", StringComparison.Ordinal) ? BatchOutcome.Canceled : BatchOutcome.Succeeded, []),
            Result = sql => sql.StartsWith("USE", StringComparison.Ordinal)
                ? new BatchResult(BatchOutcome.Canceled, false, database, unknown)
                : null
        };
        var outcome = await BatchScriptRunner.RunAsync(session,
            BatchSplitter.Split("SELECT 1\nGO\nUSE tempdb; WAITFOR DELAY '00:00:10'\nGO\nSELECT 2"),
            _ => { }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(new BatchResult(BatchOutcome.Canceled, false, database, unknown), outcome);
        Assert.Equal(2, session.Sent.Count);
    }

    [Theory]
    [InlineData(BatchOutcome.Canceled)]
    [InlineData(BatchOutcome.ConnectionLost)]
    public async Task QE003_EarlierBatchDatabaseChangeReachesTheCallerWhenALaterBatchReportsNone(BatchOutcome lost)
    {
        // A reusable batch reports USE only as an event; a later batch that starts on a closed
        // connection reports no database. The result still carries tempdb for a caller that discards events.
        var session = new FakeSession
        {
            Respond = sql => sql.StartsWith("USE", StringComparison.Ordinal)
                ? (BatchOutcome.Succeeded, [new DatabaseChanged("tempdb")])
                : (lost, []),
            Result = sql => sql.StartsWith("USE", StringComparison.Ordinal) ? null : new BatchResult(lost, false)
        };
        var outcome = await BatchScriptRunner.RunAsync(session, BatchSplitter.Split("USE tempdb;\nGO\nSELECT 1;"),
            _ => { }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(new BatchResult(lost, false, "tempdb"), outcome);
    }

    [Fact]
    public async Task QE003_CancelAtTheSessionLockStillCarriesTheEarlierBatchDatabase()
    {
        // QuerySession waits on its command lock with the execution token. Cancel that arrives after
        // the runner's own check throws from that wait before the executor can return a result.
        using var execution = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        using var sessionLock = new SemaphoreSlim(0, 1);
        int runs = 0;
        var outcome = await BatchScriptRunner.RunAsync(async (sql, receive, token) =>
        {
            if (++runs == 1)
            {
                receive(new DatabaseChanged("tempdb"));
                receive(new BatchEnd(true));
                return new BatchResult(BatchOutcome.Succeeded, true);
            }
            await execution.CancelAsync();
            await sessionLock.WaitAsync(token);
            throw new InvalidOperationException("The session lock must not be acquired.");
        }, BatchSplitter.Split("USE tempdb;\nGO\nSELECT 1;"), _ => { }, 1, repeatBatches: true, execution.Token);
        Assert.Equal(2, runs);
        Assert.Equal(new BatchResult(BatchOutcome.Canceled, false, "tempdb"), outcome);
    }

    [Fact]
    public async Task QE003_CancelAtTheSessionLockKeepsAnEarlierUnknownDatabase()
    {
        using var execution = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        using var sessionLock = new SemaphoreSlim(0, 1);
        int runs = 0;
        var outcome = await BatchScriptRunner.RunAsync(async (sql, receive, token) =>
        {
            if (++runs == 1)
            {
                receive(new BatchEvent.DatabaseUnknown());
                receive(new BatchEnd(true));
                return new BatchResult(BatchOutcome.Succeeded, true);
            }
            await execution.CancelAsync();
            await sessionLock.WaitAsync(token);
            throw new InvalidOperationException("The session lock must not be acquired.");
        }, BatchSplitter.Split("USE tempdb;\nGO\nSELECT 1;"), _ => { }, 1, repeatBatches: true, execution.Token);
        Assert.Equal(new BatchResult(BatchOutcome.Canceled, false, null, true), outcome);
    }

    [Fact]
    public async Task QE003_EarlierUnknownDatabaseIsNotReplacedByAnOlderConfirmedOne()
    {
        var session = new FakeSession
        {
            Respond = sql => sql.StartsWith("USE", StringComparison.Ordinal)
                ? (BatchOutcome.Succeeded, [new DatabaseChanged("tempdb"), new BatchEvent.DatabaseUnknown()])
                : (BatchOutcome.ConnectionLost, []),
            Result = sql => sql.StartsWith("USE", StringComparison.Ordinal) ? null : new BatchResult(BatchOutcome.ConnectionLost, false)
        };
        var outcome = await BatchScriptRunner.RunAsync(session, BatchSplitter.Split("USE tempdb;\nGO\nSELECT 1;"),
            _ => { }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(new BatchResult(BatchOutcome.ConnectionLost, false, null, true), outcome);
    }

    private sealed class FakeSession : IQuerySession
    {
        public Func<string, BatchResult?> Result { get; init; } = _ => null;
        public List<string> Sent { get; } = [];
        public Func<string, (BatchOutcome, BatchEvent[])> Respond { get; init; } = _ => (BatchOutcome.Succeeded, []);
        public bool Reusable { get; init; } = true;
        public string Server => "srv";
        public string Login => "sa";
        public int Spid => 51;
        public string Database => "master";

        public Task<IQuerySession> OpenSiblingAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<BatchResult> ExecuteAsync(string sql, Action<BatchEvent> receive,
            CancellationToken cancellationToken = default)
        {
            Sent.Add(sql);
            var (outcome, events) = Respond(sql);
            foreach (var item in events)
                receive(item);
            receive(new BatchEnd(outcome == BatchOutcome.Succeeded));
            return Task.FromResult(Result(sql) ?? new BatchResult(outcome, Reusable));
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
