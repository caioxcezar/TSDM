using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.IntegrationTests;

public class QuerySessionTests
{
    private static async Task<QuerySession> Open(int port)
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var profile = new ConnectionProfile($"127.0.0.1,{port}", "sa") { TrustServerCertificate = true };
        return await QuerySession.OpenAsync("fixture", token => SqlConnections.OpenAsync(profile, password!, token),
            TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData(15417, 14)]
    [InlineData(15422, 16)]
    [InlineData(15425, 17)]
    public async Task QE001_SessionReportsTitleFactsAndTracksUseDatabase(int port, int expectedMajorVersion)
    {
        await using var session = await Open(port);
        Assert.Equal("fixture", session.Server);
        Assert.Equal("sa", session.Login);
        Assert.Equal("master", session.Database);
        Assert.InRange(session.Spid, 1, short.MaxValue);
        Assert.Equal(expectedMajorVersion, session.EngineMajorVersion);

        var result = await session.ExecuteAsync("USE tempdb;", _ => { }, TestContext.Current.CancellationToken);
        Assert.Equal(BatchOutcome.Succeeded, result.Outcome);
        Assert.Equal("tempdb", session.Database);

        await using var sibling = await session.OpenSiblingAsync(TestContext.Current.CancellationToken);
        Assert.Equal("fixture", sibling.Server);
        Assert.Equal("sa", sibling.Login);
        Assert.Equal("tempdb", sibling.Database);
        Assert.NotEqual(session.Spid, sibling.Spid);
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task QE005_OpenTransactionsCountAndCommitWorkOnLiveSession(int port)
    {
        await using var session = await Open(port);
        var ct = TestContext.Current.CancellationToken;
        Assert.Equal(0, await session.GetOpenTransactionCountAsync(ct));

        var begin = await session.ExecuteAsync("BEGIN TRANSACTION;", _ => { }, ct);
        Assert.Equal(BatchOutcome.Succeeded, begin.Outcome);
        Assert.Equal(1, await session.GetOpenTransactionCountAsync(ct));

        await session.CommitTransactionsAsync(ct);
        Assert.Equal(0, await session.GetOpenTransactionCountAsync(ct));
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task QE003_ParseReportsSelecSyntaxErrorButAcceptsMissingTableAndNeverExecutes(int port)
    {
        await using var session = await Open(port);
        var ct = TestContext.Current.CancellationToken;
        List<BatchEvent> output = [];

        var invalid = await session.ParseAsync(BatchSplitter.Split("SELECT 1;\nGO\nSELEC 1;\nGO 2"),
            output.Add, firstLine: 5, cancellationToken: ct);
        Assert.Equal(new BatchResult(BatchOutcome.Failed, true), invalid);
        var error = Assert.IsType<BatchEvent.Diagnostic>(Assert.Single(output));
        Assert.Equal(102, error.Number);
        Assert.Equal(7, error.Line);

        var before = await session.ExecuteAsync(
            "SET QUOTED_IDENTIFIER ON; CREATE TABLE #ParseProbe (id int); BEGIN TRAN;", _ => { }, ct);
        Assert.Equal(BatchOutcome.Succeeded, before.Outcome);
        output.Clear();
        var valid = await session.ParseAsync(BatchSplitter.Split("""
            SELECT * FROM missing_table;
            GO
            SET QUOTED_IDENTIFIER OFF;
            SET NOCOUNT, /* do not leave parse mode */ PARSEONLY
                OFF;
            INSERT INTO #ParseProbe VALUES (1);
            COMMIT TRAN;
            GO
            SELECT 'SET PARSEONLY OFF', 1 AS [SET PARSEONLY OFF];
            """), output.Add, cancellationToken: ct);
        Assert.Equal(new BatchResult(BatchOutcome.Succeeded, true), valid);
        Assert.Empty(output);
        Assert.Equal(1, await session.GetOpenTransactionCountAsync(ct));

        var after = await session.ExecuteAsync(
            "SELECT COUNT(*) FROM #ParseProbe; SELECT CONVERT(int, SESSIONPROPERTY('QUOTED_IDENTIFIER'));", output.Add, ct);
        Assert.Equal(BatchOutcome.Succeeded, after.Outcome);
        Assert.Equal(["0", "1"], output.OfType<BatchEvent.Row>().Select(row => Assert.Single(row.Cells)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task QE001_CommitBeforeDisposalPersistsChangesAndDisposalAloneRollsBack(bool commit)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var observer = await Open(15417);
        // The observer keeps the global temporary table alive while the editor disconnects.
        var table = $"##TsdmClose_{Guid.NewGuid():N}";
        var create = await observer.ExecuteAsync($"CREATE TABLE {table} (id int);", _ => { }, ct);
        Assert.Equal(BatchOutcome.Succeeded, create.Outcome);
        await using (var editor = await observer.OpenSiblingAsync(ct))
        {
            var begin = await editor.ExecuteAsync($"BEGIN TRAN; BEGIN TRAN; INSERT INTO {table} VALUES (1);", _ => { }, ct);
            Assert.Equal(BatchOutcome.Succeeded, begin.Outcome);
            Assert.Equal(2, await editor.GetOpenTransactionCountAsync(ct));
            if (commit)
            {
                await editor.CommitTransactionsAsync(ct);
                Assert.Equal(0, await editor.GetOpenTransactionCountAsync(ct));
            }
        }
        List<BatchEvent> output = [];
        var count = await observer.ExecuteAsync($"SELECT COUNT(*) FROM {table};", output.Add, ct);
        Assert.Equal(BatchOutcome.Succeeded, count.Outcome);
        Assert.Equal(commit ? "1" : "0", Assert.Single(Assert.Single(output.OfType<BatchEvent.Row>()).Cells));
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task QE001_NoExecReportsUnavailableTransactionCountAndCommitStillPersists(int port)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var observer = await Open(port);
        var table = $"##TsdmNoExecClose_{Guid.NewGuid():N}";
        var create = await observer.ExecuteAsync($"CREATE TABLE {table} (id int);", _ => { }, ct);
        Assert.Equal(BatchOutcome.Succeeded, create.Outcome);

        await using (var editor = await observer.OpenSiblingAsync(ct))
        {
            var begin = await editor.ExecuteAsync($"BEGIN TRAN; INSERT INTO {table} VALUES (1);", _ => { }, ct);
            Assert.Equal(BatchOutcome.Succeeded, begin.Outcome);
            var noExec = await editor.ExecuteAsync("SET NOEXEC ON;", _ => { }, ct);
            Assert.Equal(BatchOutcome.Succeeded, noExec.Outcome);

            Assert.Null(await editor.GetOpenTransactionCountAsync(ct));

            await editor.CommitTransactionsAsync(ct);
            Assert.Equal(0, await editor.GetOpenTransactionCountAsync(ct));
        }

        List<BatchEvent> output = [];
        var count = await observer.ExecuteAsync($"SELECT COUNT(*) FROM {table};", output.Add, ct);
        Assert.Equal(BatchOutcome.Succeeded, count.Outcome);
        Assert.Equal("1", Assert.Single(Assert.Single(output.OfType<BatchEvent.Row>()).Cells));
    }
}
