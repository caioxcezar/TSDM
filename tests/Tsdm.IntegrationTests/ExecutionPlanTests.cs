using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.IntegrationTests;

/// <summary>P2-001 §7.1–7.2, §9: estimated and actual plan capture against the SQL fixtures.</summary>
[Collection(nameof(DatabaseAccessScanCollection))]
public class ExecutionPlanTests
{
    private static async Task<QuerySession> Open(int port)
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var profile = new ConnectionProfile($"127.0.0.1,{port}", "sa") { TrustServerCertificate = true };
        return await QuerySession.OpenAsync("fixture", token => SqlConnections.OpenAsync(profile, password!, token),
            TestContext.Current.CancellationToken);
    }

    private static async Task<int> CountAsync(IQuerySession session, string sql)
    {
        int? count = null;
        var result = await session.ExecuteAsync(sql, item =>
        {
            if (item is BatchEvent.Row { Cells: [var cell] })
                count = int.Parse(cell!, System.Globalization.CultureInfo.InvariantCulture);
        }, TestContext.Current.CancellationToken);
        Assert.Equal(BatchOutcome.Succeeded, result.Outcome);
        return Assert.NotNull(count);
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task P2001_1_EstimatedPlanReturnsPlansWithoutRunningTheQuery(int port)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var session = await Open(port);
        Assert.Equal(BatchOutcome.Succeeded, (await session.ExecuteAsync("""
            CREATE TABLE #Plan (n int PRIMARY KEY);
            INSERT #Plan VALUES (1), (2), (3);
            """, _ => { }, ct)).Outcome);

        List<BatchEvent> events = [];
        var result = await session.DisplayEstimatedPlanAsync(BatchSplitter.Split("""
            INSERT #Plan VALUES (4);
            DELETE #Plan WHERE n = 1;
            GO
            SELECT n FROM #Plan WHERE n > 1;
            """), events.Add, cancellationToken: ct);

        Assert.Equal(BatchOutcome.Succeeded, result.Outcome);
        Assert.True(result.CanReuseConnection);
        Assert.DoesNotContain(events, item => item is BatchEvent.Columns or BatchEvent.Row);
        Assert.DoesNotContain(events, item => item is BatchEvent.Diagnostic { Severity: > 10 });
        // A plan is not a statement result: no row counts reach Messages.
        Assert.DoesNotContain(events, item => item is BatchEvent.RowCount);
        var plans = events.OfType<BatchEvent.Plan>().Select(plan => plan.Xml).ToArray();
        // One showplan document per batch.
        Assert.Equal(2, plans.Length);
        var plan = ExecutionPlan.Parse([[plans[0]], [plans[1]]]);
        Assert.False(plan.IsActual);
        Assert.Equal(3, plan.Statements.Count);
        Assert.Equal(1.0, plan.Statements.Where(s => s.Batch == 0).Sum(s => s.RelativeCost), 6);
        Assert.Equal(1.0, plan.Statements.Single(s => s.Batch == 1).RelativeCost, 6);
        Assert.All(plan.Statements, statement => Assert.Null(statement.Root!.ActualRows));

        // Nothing ran, and the session executes normally again afterwards.
        Assert.Equal(3, await CountAsync(session, "SELECT COUNT(*) FROM #Plan;"));
        List<BatchEvent> after = [];
        await session.ExecuteAsync("SELECT n FROM #Plan;", after.Add, ct);
        Assert.Equal(3, after.OfType<BatchEvent.Row>().Count());
        Assert.DoesNotContain(after, item => item is BatchEvent.Plan);
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task P2001_1_EstimatedPlanErrorsAreDiagnostics(int port)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var session = await Open(port);
        List<BatchEvent> events = [];
        var result = await session.DisplayEstimatedPlanAsync(BatchSplitter.Split("SELECT * FROM dbo.NoSuchTable_P01;"),
            events.Add, cancellationToken: ct);

        Assert.Equal(BatchOutcome.Failed, result.Outcome);
        Assert.True(result.CanReuseConnection);
        Assert.Contains(events, item => item is BatchEvent.Diagnostic { Number: 208 });
        Assert.Equal(1, await CountAsync(session, "SELECT 1;"));
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task P2001_2_ActualPlanReturnsResultsAndPlansWithActualRowCounts(int port)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var session = await Open(port);
        Assert.Equal(BatchOutcome.Succeeded, (await session.ExecuteAsync("""
            CREATE TABLE #Actual (n int PRIMARY KEY);
            INSERT #Actual VALUES (1), (2), (3), (4), (5);
            """, _ => { }, ct)).Outcome);

        List<BatchEvent> events = [];
        var result = await session.ExecuteWithActualPlanAsync(BatchSplitter.Split("""
            SELECT n FROM #Actual WHERE n > 2;
            UPDATE #Actual SET n = n + 10 WHERE n = 1;
            """), events.Add, collectStatistics: false, cancellationToken: ct);

        Assert.Equal(BatchOutcome.Succeeded, result.Outcome);
        Assert.True(result.CanReuseConnection);
        var columns = Assert.Single(events.OfType<BatchEvent.Columns>());
        Assert.Equal("n", Assert.Single(columns.Items).Name);
        Assert.Equal(3, events.OfType<BatchEvent.Row>().Count());
        // The plan result sets add no row counts of their own to Messages.
        Assert.Equal([3, 1], events.OfType<BatchEvent.RowCount>().Select(count => count.Count));
        var plan = ExecutionPlan.Parse(events.OfType<BatchEvent.Plan>().Select(item => item.Xml).ToArray());
        Assert.True(plan.IsActual);
        Assert.Equal(2, plan.Statements.Count);
        Assert.Equal(3, plan.Statements[0].Root!.Flatten().Last().Operator.ActualRows);
        Assert.Equal(1.0, plan.Statements.Sum(s => s.RelativeCost), 6);

        // The data changed, and STATISTICS XML is off again for the next run.
        Assert.Equal(1, await CountAsync(session, "SELECT COUNT(*) FROM #Actual WHERE n = 11;"));
        List<BatchEvent> after = [];
        await session.ExecuteAsync("SELECT n FROM #Actual;", after.Add, ct);
        Assert.DoesNotContain(after, item => item is BatchEvent.Plan);
        Assert.Single(after.OfType<BatchEvent.Columns>());
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task P2001_2_ActualPlanComposesWithClientStatistics(int port)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var session = await Open(port);
        Assert.Equal(BatchOutcome.Succeeded,
            (await session.ExecuteAsync("CREATE TABLE #Measured (n int); INSERT #Measured VALUES (1);", _ => { }, ct)).Outcome);
        List<BatchEvent> events = [];
        // A constant SELECT has no plan, so each batch reads the table.
        var result = await session.ExecuteWithActualPlanAsync(
            BatchSplitter.Split("SELECT n FROM #Measured;\nGO\nSELECT n FROM #Measured;"),
            events.Add, collectStatistics: true, cancellationToken: ct);

        Assert.Equal(BatchOutcome.Succeeded, result.Outcome);
        var stats = Assert.IsType<ClientStatistics>(result.Statistics);
        // The SET STATISTICS XML statements are not part of the measured script.
        Assert.Equal(2, stats.RoundTrips);
        Assert.Equal(2, events.OfType<BatchEvent.Plan>().Count());
        Assert.Equal(2, events.OfType<BatchEvent.Row>().Count());
    }
}
