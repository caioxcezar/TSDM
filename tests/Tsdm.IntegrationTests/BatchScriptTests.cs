using Tsdm.Core;
using Tsdm.Data;
using Xunit;
using static Tsdm.Data.BatchEvent;

namespace Tsdm.IntegrationTests;

public class BatchScriptTests
{
    private static async Task<QuerySession> Open(int port)
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var profile = new ConnectionProfile($"127.0.0.1,{port}", "sa") { TrustServerCertificate = true };
        return await QuerySession.OpenAsync("fixture", token => SqlConnections.OpenAsync(profile, password!, token),
            TestContext.Current.CancellationToken);
    }

    private static async Task<(BatchOutcome Outcome, List<BatchEvent> Events)> Run(int port, string script,
        int firstLine = 1)
    {
        await using var session = await Open(port);
        List<BatchEvent> events = [];
        var result = await BatchScriptRunner.RunAsync(session, BatchSplitter.Split(script), events.Add, firstLine,
            TestContext.Current.CancellationToken);
        return (result.Outcome, events);
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task QE003_04_GoSplitsTwoBatchesWithOneResultSetEach(int port)
    {
        var (outcome, events) = await Run(port, "SELECT 1 AS a\nGO\nSELECT 2 AS b");
        Assert.Equal(BatchOutcome.Succeeded, outcome);
        // Each batch reports its own set 0, so two batches produce two sets numbered 0.
        Assert.Equal([0, 0], events.OfType<Columns>().Select(columns => columns.Set));
        Assert.Equal(["1", "2"], events.OfType<Row>().Select(row => row.Cells[0]));
        Assert.Equal(2, events.Count(item => item is BatchEnd { Success: true }));
        // The server would reject a GO token.
        Assert.DoesNotContain(events, item => item is Diagnostic { Severity: > 10 });
    }

    [Fact]
    public async Task QE003_05_GoThreePrintsThreeTimes()
    {
        var (outcome, events) = await Run(15417, "PRINT 'x'\nGO 3");
        Assert.Equal(BatchOutcome.Succeeded, outcome);
        Assert.Collection(events.Where(item => item is not BatchEnd),
            item => Assert.Equal(new LoopStart(3), item),
            item => Assert.Equal("x", Assert.IsType<Diagnostic>(item).Text),
            item => Assert.Equal("x", Assert.IsType<Diagnostic>(item).Text),
            item => Assert.Equal("x", Assert.IsType<Diagnostic>(item).Text),
            item => Assert.Equal(new LoopEnd(3), item));
    }

    [Fact]
    public async Task QE003_06_LowerCaseAndCommentedGoSplitButGoInLiteralDoesNot()
    {
        var (outcome, events) = await Run(15417,
            "PRINT 'one'\ngo\nPRINT 'two'\nGO -- comment\nPRINT 'three\nGO\nstill three'");
        Assert.Equal(BatchOutcome.Succeeded, outcome);
        Assert.Equal(["one", "two", "three\nGO\nstill three"],
            events.OfType<Diagnostic>().Select(message => message.Text.ReplaceLineEndings("\n")));
        Assert.Equal(3, events.Count(item => item is BatchEnd));
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task QE003_07_SyntaxErrorInSecondBatchReportsEditorLineAndOthersRun(int port)
    {
        const string script = "SELECT 1 AS a\nGO\n-- second batch\nSELECT 2 AS b\nSELEC 3\nGO\nSELECT 4 AS c";
        var (outcome, events) = await Run(port, script);
        Assert.Equal(BatchOutcome.Failed, outcome);
        Assert.Equal(["1", "4"], events.OfType<Row>().Select(row => row.Cells[0]));
        var error = Assert.Single(events.OfType<Diagnostic>(), message => message.Severity > 10);
        Assert.Equal(102, error.Number);
        // The server reports line 3 of the batch; `SELEC 3` is editor line 5.
        Assert.Equal(5, error.Line);

        (_, events) = await Run(port, script, firstLine: 20);
        Assert.Equal(24, Assert.Single(events.OfType<Diagnostic>(), message => message.Severity > 10).Line);
    }

    [Fact]
    public async Task RS004_EngineReportsCountsPrintMissingTableAndProcedureLinesInOrder()
    {
        const string script = """
            CREATE TABLE #rs004 (i int);
            GO
            SET NOCOUNT ON;
            INSERT INTO #rs004 VALUES (1), (2), (3);
            GO
            SET NOCOUNT OFF;
            UPDATE #rs004 SET i = i;
            UPDATE #rs004 SET i = i WHERE i = 1;
            PRINT 'hello';
            GO
            SELECT * FROM dbo.TsdmRs004MissingTable;
            GO
            CREATE PROCEDURE #rs004_bad AS
            RAISERROR ('procedure failed', 16, 1);
            GO
            EXEC #rs004_bad;
            """;
        var (outcome, events) = await Run(15417, script);
        Assert.Equal(BatchOutcome.Failed, outcome);
        Assert.Equal(new BatchEnd(true), events[0]);
        Assert.Equal(new BatchEnd(true), events[1]);
        Assert.Equal([3, 1], events.OfType<RowCount>().Select(count => count.Count));
        Assert.Collection(events.OfType<Diagnostic>(),
            print => Assert.Equal("hello", print.Text),
            missing =>
            {
                Assert.Equal(208, missing.Number);
                Assert.Equal(16, missing.Severity);
                Assert.Equal(1, missing.State);
                Assert.Equal(11, missing.Line);
            },
            procedure =>
            {
                Assert.Equal("#rs004_bad", procedure.Procedure);
                Assert.Equal(2, procedure.Line);
            });
    }
}
