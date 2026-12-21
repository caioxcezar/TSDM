using Microsoft.Data.SqlClient;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.IntegrationTests;

/// <summary>P2-015: the Query Store folder follows the database's Query Store state, Top Resource Consuming Queries
/// reads the top queries, their plan summary, the plan XML and the query text, Regressed Queries reads its comparison,
/// and Force Plan / Unforce Plan change <c>sys.query_store_plan.is_forced_plan</c>.</summary>
public class QueryStoreIntegrationTests
{
    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task P2015_1_6_QueryStoreFolderFollowsTheDatabaseQueryStoreState(int port)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var explorer = await OpenExplorerAsync(port);
        await using var setup = await explorer.OpenQuerySessionAsync("master", ct);
        var database = $"tsdm_p41_{Guid.NewGuid():N}"[..20];
        try
        {
            // 2022 and later enable Query Store for new databases; turn it off explicitly first.
            await ExecuteAsync(setup, $"CREATE DATABASE [{database}]; ALTER DATABASE [{database}] SET QUERY_STORE = OFF;", ct);
            var model = new ObjectExplorerModel();
            var (root, _) = model.ConnectServer(explorer);
            var databases = root.Children.Single(node => node.FolderKind == ObjectExplorerFolderKind.Databases);
            await model.ExpandNodeAsync(databases);
            var node = databases.Children.Single(child => child.DatabaseName == database);
            await model.ExpandNodeAsync(node);
            Assert.Equal(["Tables", "Views", "Synonyms", "Programmability", "Storage", "Security"],
                node.Children.Select(child => child.Text));

            await ExecuteAsync(setup, $"ALTER DATABASE [{database}] SET QUERY_STORE = ON (OPERATION_MODE = READ_WRITE);", ct);
            await model.RefreshNodeAsync(node);
            Assert.Equal(["Tables", "Views", "Synonyms", "Programmability", "Query Store", "Storage", "Security"],
                node.Children.Select(child => child.Text));
            var folder = node.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.QueryStore);
            await model.ExpandNodeAsync(folder);
            Assert.Equal(QueryStore.Reports.Select(report => report.DefaultLabel), folder.Children.Select(child => child.Text));

            // master never has a Query Store folder.
            var system = databases.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.SystemDatabases);
            await model.ExpandNodeAsync(system);
            var master = system.Children.Single(child => child.DatabaseName == "master");
            await model.ExpandNodeAsync(master);
            Assert.DoesNotContain(master.Children, child => child.FolderKind == ObjectExplorerFolderKind.QueryStore);
        }
        finally
        {
            await DropAsync(setup, database, ct);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task P2015_2_3_5_TopResourceConsumingQueriesReadsChartPlanSummaryPlanAndText(int port)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var explorer = await OpenExplorerAsync(port);
        await using var setup = await explorer.OpenQuerySessionAsync("master", ct);
        var database = $"tsdm_p41_{Guid.NewGuid():N}"[..20];
        const string marker = "tsdm_p41_marker";
        try
        {
            await ExecuteAsync(setup, $"""
                CREATE DATABASE [{database}];
                ALTER DATABASE [{database}] SET QUERY_STORE = ON (OPERATION_MODE = READ_WRITE, QUERY_CAPTURE_MODE = ALL);
                """, ct);
            await using (var work = await explorer.OpenQuerySessionAsync(database, ct))
            {
                await ExecuteAsync(work, $"""
                    CREATE TABLE dbo.Orders (id int NOT NULL PRIMARY KEY, amount int NOT NULL);
                    INSERT dbo.Orders (id, amount) SELECT TOP (2000) ROW_NUMBER() OVER (ORDER BY (SELECT 1)), 1 FROM sys.all_objects a CROSS JOIN sys.all_objects b;
                    """, ct);
                for (var i = 0; i < 5; i++)
                    await ExecuteAsync(work, $"SELECT COUNT(*) AS {marker} FROM dbo.Orders AS o1 CROSS JOIN dbo.Orders AS o2 WHERE o1.amount = o2.amount;", ct);
            }

            var source = explorer.OpenQueryStoreReportSource(database);
            var options = QueryStoreReportOptions.Default;
            var top = await source.LoadTopQueriesAsync(options, ct);
            Assert.NotEmpty(top);
            Assert.True(top.Count <= options.TopCount);
            Assert.Equal(top.OrderByDescending(row => row.Value).Select(row => row.Value), top.Select(row => row.Value));

            // Find the marker query through its text, as View query text would.
            QueryStoreTopQuery? query = null;
            foreach (var row in top)
            {
                if ((await source.LoadQueryTextAsync(row.QueryId, ct))?.Contains(marker, StringComparison.Ordinal) == true)
                {
                    query = row;
                    break;
                }
            }
            Assert.NotNull(query);
            Assert.Equal(5, query.ExecutionCount);
            Assert.True(query.Value > 0);
            Assert.True(query.PlanCount >= 1);

            var points = await source.LoadPlanSummaryAsync(query.QueryId, options, ct);
            Assert.NotEmpty(points);
            Assert.All(points, point => Assert.False(point.IsForced));
            Assert.Equal(5, points.Sum(point => point.ExecutionCount));
            var xml = await source.LoadPlanXmlAsync(points[^1].PlanId, ct);
            Assert.True(ExecutionPlan.TryParse(xml, out var plan));
            Assert.Contains(marker, plan!.Statements[0].Text, StringComparison.Ordinal);

            // Every metric and statistic reads without error (P2-015 §5).
            foreach (var metric in QueryStore.Metrics)
            {
                foreach (var statistic in QueryStore.Statistics)
                {
                    var current = options.WithMetric(metric) with { Statistic = statistic };
                    var rows = await source.LoadTopQueriesAsync(current, ct);
                    Assert.All(rows, row => Assert.True(row.Value >= 0));
                    await source.LoadPlanSummaryAsync(query.QueryId, current, ct);
                }
            }

            // A higher minimum plan count leaves out single-plan queries; unknown ids read as missing.
            var multiPlan = await source.LoadTopQueriesAsync(options with { MinPlanCount = 50 }, ct);
            Assert.Empty(multiPlan);
            Assert.Null(await source.LoadQueryTextAsync(long.MaxValue, ct));
            Assert.Null(await source.LoadPlanXmlAsync(long.MaxValue, ct));
        }
        finally
        {
            await DropAsync(setup, database, ct);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task P2015_4_ForcePlanSetsIsForcedPlanAndUnforceResetsIt(int port)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var explorer = await OpenExplorerAsync(port);
        await using var setup = await explorer.OpenQuerySessionAsync("master", ct);
        var database = $"tsdm_p42_{Guid.NewGuid():N}"[..20];
        const string marker = "tsdm_p42_marker";
        try
        {
            await ExecuteAsync(setup, $"""
                CREATE DATABASE [{database}];
                ALTER DATABASE [{database}] SET QUERY_STORE = ON (OPERATION_MODE = READ_WRITE, QUERY_CAPTURE_MODE = ALL);
                """, ct);
            await using (var work = await explorer.OpenQuerySessionAsync(database, ct))
            {
                await ExecuteAsync(work, "CREATE TABLE dbo.Orders (id int NOT NULL PRIMARY KEY, amount int NOT NULL);", ct);
                for (var i = 0; i < 3; i++)
                    await ExecuteAsync(work, $"SELECT COUNT(*) AS {marker} FROM dbo.Orders WHERE amount > 0;", ct);
            }

            var source = explorer.OpenQueryStoreReportSource(database);
            var options = QueryStoreReportOptions.Default;
            var query = await FindQueryAsync(source, options, marker, ct);
            var planId = (await source.LoadPlanSummaryAsync(query.QueryId, options, ct))[^1].PlanId;
            Assert.Equal(0, await ReadIsForcedPlanAsync(port, database, planId, ct));

            await source.ForcePlanAsync(query.QueryId, planId, ct);
            Assert.Equal(1, await ReadIsForcedPlanAsync(port, database, planId, ct));
            var points = await source.LoadPlanSummaryAsync(query.QueryId, options, ct);
            Assert.True(QueryStore.CanUnforcePlan(points, planId));
            Assert.False(QueryStore.CanForcePlan(points, planId));

            await source.UnforcePlanAsync(query.QueryId, planId, ct);
            Assert.Equal(0, await ReadIsForcedPlanAsync(port, database, planId, ct));
            points = await source.LoadPlanSummaryAsync(query.QueryId, options, ct);
            Assert.All(points, point => Assert.False(point.IsForced));
            Assert.True(QueryStore.CanForcePlan(points, planId));

            // P2-015 §7.3: a plan Query Store does not have raises the server error.
            var error = await Assert.ThrowsAsync<SqlException>(() => source.ForcePlanAsync(query.QueryId, long.MaxValue, ct));
            Assert.False(string.IsNullOrWhiteSpace(error.Message));
        }
        finally
        {
            await DropAsync(setup, database, ct);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task P2015_5_RegressedQueriesReadsEveryMetricAndStatistic(int port)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var explorer = await OpenExplorerAsync(port);
        await using var setup = await explorer.OpenQuerySessionAsync("master", ct);
        var database = $"tsdm_p42_{Guid.NewGuid():N}"[..20];
        const string marker = "tsdm_p42_regressed";
        try
        {
            await ExecuteAsync(setup, $"""
                CREATE DATABASE [{database}];
                ALTER DATABASE [{database}] SET QUERY_STORE = ON (OPERATION_MODE = READ_WRITE, QUERY_CAPTURE_MODE = ALL);
                """, ct);
            await using (var work = await explorer.OpenQuerySessionAsync(database, ct))
            {
                for (var i = 0; i < 3; i++)
                    await ExecuteAsync(work, $"SELECT COUNT(*) AS {marker} FROM sys.objects;", ct);
            }

            var source = explorer.OpenQueryStoreReportSource(database);
            var options = QueryStoreReportOptions.For(QueryStoreReportKind.RegressedQueries);
            var query = await FindQueryAsync(source, QueryStoreReportOptions.Default, marker, ct);
            foreach (var metric in QueryStore.Metrics)
            {
                foreach (var statistic in QueryStore.Statistics)
                {
                    var current = options.WithMetric(metric) with { Statistic = statistic };
                    // The queries only ran in the Recent interval, so nothing regressed against an empty History.
                    var rows = await source.LoadTopQueriesAsync(current, ct);
                    Assert.All(rows, row =>
                    {
                        Assert.True(row.Value > 0);
                        Assert.NotNull(row.RecentValue);
                        Assert.NotNull(row.HistoryValue);
                    });
                    Assert.DoesNotContain(rows, row => row.QueryId == query.QueryId);
                    // The plan summary spans the History interval, too; a short query records no waits.
                    var points = await source.LoadPlanSummaryAsync(query.QueryId, current, ct);
                    if (metric.Source == QueryStoreMetricSource.RuntimeStats)
                        Assert.Equal(3, points.Sum(point => point.ExecutionCount));
                }
            }
        }
        finally
        {
            await DropAsync(setup, database, ct);
        }
    }

    private static async Task<QueryStoreTopQuery> FindQueryAsync(IQueryStoreReportSource source, QueryStoreReportOptions options,
        string marker, CancellationToken ct)
    {
        foreach (var row in await source.LoadTopQueriesAsync(options with { TopCount = QueryStore.MaxTopCount }, ct))
        {
            if ((await source.LoadQueryTextAsync(row.QueryId, ct))?.Contains(marker, StringComparison.Ordinal) == true)
                return row;
        }
        Assert.Fail($"Query Store did not record the {marker} query.");
        return null!;
    }

    // Reads the plan's forcing state on a separate connection, as an independent check of the report's write.
    private static async Task<int> ReadIsForcedPlanAsync(int port, string database, long planId, CancellationToken ct)
    {
        var (profile, password) = Profile(port);
        await using var connection = await SqlConnections.OpenAsync(profile, password, ct, pooled: false);
        await connection.ChangeDatabaseAsync(database, ct);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT CAST(is_forced_plan AS int) FROM sys.query_store_plan WHERE plan_id = @plan_id;";
        command.Parameters.AddWithValue("@plan_id", planId);
        return Convert.ToInt32(await command.ExecuteScalarAsync(ct), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task DropAsync(IQuerySession setup, string database, CancellationToken ct)
    {
        SqlPools.ClearBeforeRollbackImmediate();
        await ExecuteAsync(setup, $"IF DB_ID(N'{database}') IS NOT NULL BEGIN ALTER DATABASE [{database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{database}]; END;", ct);
    }

    private static async Task ExecuteAsync(IQuerySession session, string sql, CancellationToken cancellationToken)
    {
        var result = await session.ExecuteAsync(sql, _ => { }, cancellationToken);
        Assert.Equal(BatchOutcome.Succeeded, result.Outcome);
    }

    private static (ConnectionProfile Profile, string Password) Profile(int port)
    {
        var password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        return (new ConnectionProfile(FormattableString.Invariant($"127.0.0.1,{port}"), "sa") { TrustServerCertificate = true }, password!);
    }

    private static async Task<ObjectExplorerSession> OpenExplorerAsync(int port)
    {
        var (profile, password) = Profile(port);
        return await ObjectExplorerSession.OpenAsync(
            profile,
            token => SqlConnections.OpenAsync(profile, password, token, pooled: false),
            token => SqlConnections.OpenAsync(profile, password, token, pooled: false),
            TestContext.Current.CancellationToken);
    }
}
