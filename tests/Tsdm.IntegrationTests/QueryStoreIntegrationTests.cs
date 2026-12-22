using Microsoft.Data.SqlClient;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.IntegrationTests;

/// <summary>P2-015: the Query Store folder follows the database's Query Store state, Top Resource Consuming Queries
/// reads the top queries, their plan summary, the plan XML and the query text, Regressed Queries reads its comparison,
/// and Force Plan / Unforce Plan change <c>sys.query_store_plan.is_forced_plan</c>. P-43 adds Overall Resource
/// Consumption, Queries With Forced Plans, Queries With High Variation, Query Wait Statistics and the Database
/// Properties Query Store page.</summary>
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
            await WaitForCaptureAsync(port, database, ct);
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
            await FindQueryAsync(source, options, marker, executions: 5, ct);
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
            await WaitForCaptureAsync(port, database, ct);
            await using (var work = await explorer.OpenQuerySessionAsync(database, ct))
            {
                await ExecuteAsync(work, "CREATE TABLE dbo.Orders (id int NOT NULL PRIMARY KEY, amount int NOT NULL);", ct);
                for (var i = 0; i < 3; i++)
                    await ExecuteAsync(work, $"SELECT COUNT(*) AS {marker} FROM dbo.Orders WHERE amount > 0;", ct);
            }

            var source = explorer.OpenQueryStoreReportSource(database);
            var options = QueryStoreReportOptions.Default;
            var query = await FindQueryAsync(source, options, marker, executions: 1, ct);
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
            await WaitForCaptureAsync(port, database, ct);
            await using (var work = await explorer.OpenQuerySessionAsync(database, ct))
            {
                for (var i = 0; i < 3; i++)
                    await ExecuteAsync(work, $"SELECT COUNT(*) AS {marker} FROM sys.objects;", ct);
            }

            var source = explorer.OpenQueryStoreReportSource(database);
            var options = QueryStoreReportOptions.For(QueryStoreReportKind.RegressedQueries);
            var query = await FindQueryAsync(source, QueryStoreReportOptions.Default, marker, executions: 3, ct);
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

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task P2015_5_RemainingReportsReadConsumptionForcedPlansVariationAndWaits(int port)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var explorer = await OpenExplorerAsync(port);
        await using var setup = await explorer.OpenQuerySessionAsync("master", ct);
        var database = $"tsdm_p43_{Guid.NewGuid():N}"[..20];
        const string marker = "tsdm_p43_marker";
        const string blocked = "tsdm_p43_blocked";
        try
        {
            await ExecuteAsync(setup, $"""
                CREATE DATABASE [{database}];
                ALTER DATABASE [{database}] SET QUERY_STORE = ON (OPERATION_MODE = READ_WRITE, QUERY_CAPTURE_MODE = ALL, WAIT_STATS_CAPTURE_MODE = ON);
                """, ct);
            await WaitForCaptureAsync(port, database, ct);
            await using (var work = await explorer.OpenQuerySessionAsync(database, ct))
            await using (var blocker = await explorer.OpenQuerySessionAsync(database, ct))
            {
                await ExecuteAsync(work, "CREATE TABLE dbo.Orders (id int NOT NULL PRIMARY KEY, amount int NOT NULL); INSERT dbo.Orders VALUES (1, 1), (2, 2);", ct);
                for (var i = 0; i < 4; i++)
                    await ExecuteAsync(work, $"SELECT COUNT(*) AS {marker} FROM dbo.Orders WHERE amount > {i % 2};", ct);
                // A reader blocked by an open update records a Lock wait (P2-015 §5 Query Wait Statistics).
                await ExecuteAsync(blocker, "BEGIN TRANSACTION; UPDATE dbo.Orders SET amount = amount + 1 WHERE id = 1;", ct);
                var read = ExecuteAsync(work, $"SELECT amount AS {blocked} FROM dbo.Orders WHERE id = 1;", ct);
                await Task.Delay(1500, ct);
                await ExecuteAsync(blocker, "COMMIT;", ct);
                await read;
            }

            var source = explorer.OpenQueryStoreReportSource(database);

            // Overall Resource Consumption: totals per interval over every query.
            var overall = QueryStoreReportOptions.For(QueryStoreReportKind.OverallResourceConsumption);
            var consumption = await Polling.ReadUntilAsync(() => source.LoadConsumptionAsync(overall, ct),
                points => points.Sum(point => point.ExecutionCount) >= 5, ct);
            Assert.NotEmpty(consumption);
            Assert.True(consumption.Sum(point => point.ExecutionCount) >= 5);
            Assert.All(consumption, point => Assert.True(point.DurationMs >= 0 && point.CpuTimeMs >= 0 && point.LogicalReadsKb >= 0));
            Assert.Equal(consumption.OrderBy(point => point.IntervalStart).Select(point => point.IntervalStart),
                consumption.Select(point => point.IntervalStart));

            // Queries With Forced Plans follows Force / Unforce Plan.
            Assert.Empty(await source.LoadForcedPlanQueriesAsync(ct));
            // Queries With High Variation below needs more than one execution.
            var query = await FindQueryAsync(source, QueryStoreReportOptions.Default, marker, executions: 2, ct);
            var planId = (await source.LoadPlanSummaryAsync(query.QueryId, QueryStoreReportOptions.Default, ct))[^1].PlanId;
            await source.ForcePlanAsync(query.QueryId, planId, ct);
            var forced = Assert.Single(await source.LoadForcedPlanQueriesAsync(ct));
            Assert.Equal((query.QueryId, planId, 0L, (string?)null), (forced.QueryId, forced.ForcedPlanId, forced.ForceFailureCount, forced.LastForceFailure));
            Assert.True(forced.PlanCount >= 1);
            await source.UnforcePlanAsync(query.QueryId, planId, ct);
            Assert.Empty(await source.LoadForcedPlanQueriesAsync(ct));

            // Queries With High Variation reads every metric with Std Dev and Variation; queries that ran once are left out.
            var variation = QueryStoreReportOptions.For(QueryStoreReportKind.QueriesWithHighVariation);
            foreach (var metric in QueryStore.Metrics)
            {
                foreach (var statistic in QueryStore.StatisticsFor(variation.Kind))
                {
                    var rows = await source.LoadTopQueriesAsync(variation.WithMetric(metric) with { Statistic = statistic, TopCount = QueryStore.MaxTopCount }, ct);
                    Assert.All(rows, row => Assert.True(row.Value >= 0));
                    if (metric.Source == QueryStoreMetricSource.RuntimeStats)
                    {
                        Assert.Contains(rows, row => row.QueryId == query.QueryId);
                        Assert.All(rows, row => Assert.True(row.ExecutionCount > 1));
                    }
                }
            }

            // Query Wait Statistics: the categories, then the queries and plan summary of the Lock category.
            var waits = QueryStoreReportOptions.For(QueryStoreReportKind.QueryWaitStatistics);
            var drilled = waits with { WaitCategory = "Lock", TopCount = QueryStore.MaxTopCount };
            // Wait statistics have no execution count.
            await FindQueryAsync(source, drilled, blocked, executions: 0, ct);
            foreach (var statistic in QueryStore.Statistics)
            {
                var categories = await source.LoadWaitCategoriesAsync(waits with { Statistic = statistic }, ct);
                Assert.Equal(categories.OrderByDescending(category => category.Value).Select(category => category.Value),
                    categories.Select(category => category.Value));
            }
            var lockCategory = Assert.Single(await source.LoadWaitCategoriesAsync(waits, ct), category => category.Category == "Lock");
            Assert.True(lockCategory.Value >= 1000);
            var lockQueries = await source.LoadTopQueriesAsync(drilled, ct);
            QueryStoreTopQuery? blockedQuery = null;
            foreach (var row in lockQueries)
            {
                if ((await source.LoadQueryTextAsync(row.QueryId, ct))?.Contains(blocked, StringComparison.Ordinal) == true)
                    blockedQuery = row;
            }
            Assert.NotNull(blockedQuery);
            Assert.True(blockedQuery.Value >= 1000);
            var lockPoints = await source.LoadPlanSummaryAsync(blockedQuery.QueryId, drilled, ct);
            Assert.True(lockPoints.Sum(point => point.Value) >= 1000);
            // The marker query never waited on a lock.
            Assert.Empty(await source.LoadPlanSummaryAsync(query.QueryId, drilled, ct));
            Assert.DoesNotContain(await source.LoadTopQueriesAsync(drilled with { WaitCategory = "No Such Category" }, ct),
                row => row.QueryId == blockedQuery.QueryId);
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
    public async Task P2015_6_DatabasePropertiesQueryStorePageReadsAppliesAndPurges(int port)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var explorer = await OpenExplorerAsync(port);
        await using var setup = await explorer.OpenQuerySessionAsync("master", ct);
        var database = $"tsdm_p43_{Guid.NewGuid():N}"[..20];
        try
        {
            await ExecuteAsync(setup, $"CREATE DATABASE [{database}]; ALTER DATABASE [{database}] SET QUERY_STORE = OFF;", ct);
            var dialog = await explorer.OpenDatabasePropertiesSessionAsync(database, ct);
            await using var session = dialog.Connection;
            var model = new DatabasePropertiesQueryStoreModel(key => key);
            var off = await session.LoadQueryStoreAsync(ct);
            Assert.Equal(("OFF", "OFF", true), (off.ActualState, off.DesiredState, off.CanEdit));
            Assert.True(off.DatabaseSizeMb > 0);
            model.Load(off);
            Assert.False(model.CanPurge);

            // Turning Query Store on with options applies through the page's batches.
            model.SetValue(DatabaseQueryStoreOptionIds.OperationModeRequested, DatabasePropertiesQueryStoreModel.ReadWrite);
            model.SetValue(DatabaseQueryStoreOptionIds.MaxSize, "123");
            model.SetValue(DatabaseQueryStoreOptionIds.DataFlushInterval, "5");
            model.SetValue(DatabaseQueryStoreOptionIds.StatisticsCollectionInterval, "15");
            model.SetValue(DatabaseQueryStoreOptionIds.CaptureMode, "ALL");
            model.SetValue(DatabaseQueryStoreOptionIds.StaleQueryThreshold, "10");
            model.SetValue(DatabaseQueryStoreOptionIds.MaxPlansPerQuery, "50");
            model.SetValue(DatabaseQueryStoreOptionIds.WaitStatsCaptureMode, "OFF");
            Assert.Null(model.Validate());
            await session.ApplyBatchesAsync(model.BuildBatches(), ct);
            var on = await session.LoadQueryStoreAsync(ct);
            Assert.Equal(
                ("READ_WRITE", "READ_WRITE", 123L, 300L, 15L, "ALL", 10L, 50L, "OFF"),
                (on.ActualState, on.DesiredState, on.MaxStorageSizeMb, on.FlushIntervalSeconds, on.IntervalLengthMinutes,
                    on.QueryCaptureMode, on.StaleQueryThresholdDays, on.MaxPlansPerQuery, on.WaitStatsCaptureMode));

            // Purge Query Data clears the recorded queries.
            await WaitForCaptureAsync(port, database, ct);
            await using (var work = await explorer.OpenQuerySessionAsync(database, ct))
                await ExecuteAsync(work, "SELECT COUNT(*) AS tsdm_p43_purge FROM sys.objects;", ct);
            var source = explorer.OpenQueryStoreReportSource(database);
            await FindQueryAsync(source, QueryStoreReportOptions.Default, "tsdm_p43_purge", executions: 1, ct);
            Assert.NotEmpty(await source.LoadTopQueriesAsync(QueryStoreReportOptions.Default, ct));
            model.Load(on);
            Assert.True(model.CanPurge);
            await session.ApplyBatchesAsync([model.BuildPurgeBatch()], ct);
            Assert.Empty(await source.LoadTopQueriesAsync(QueryStoreReportOptions.Default, ct));

            // Turning it off again.
            model.SetValue(DatabaseQueryStoreOptionIds.OperationModeRequested, DatabasePropertiesQueryStoreModel.Off);
            await session.ApplyBatchesAsync(model.BuildBatches(), ct);
            Assert.Equal("OFF", (await session.LoadQueryStoreAsync(ct)).ActualState);

            // master cannot use Query Store: the page is read-only there.
            var masterDialog = await explorer.OpenDatabasePropertiesSessionAsync("master", ct);
            await using var masterSession = masterDialog.Connection;
            Assert.False((await masterSession.LoadQueryStoreAsync(ct)).CanEdit);
        }
        finally
        {
            await DropAsync(setup, database, ct);
        }
    }

    // Right after Query Store is turned on, SQL Server 2025 can miss executions for good. Runs a new probe query each
    // time until one is recorded, so the test's own queries run once capture works.
    private static async Task WaitForCaptureAsync(int port, string database, CancellationToken ct)
    {
        var (profile, password) = Profile(port);
        await using var connection = await SqlConnections.OpenAsync(profile, password, ct, pooled: false);
        await connection.ChangeDatabaseAsync(database, ct);
        var probe = 0;
        var recorded = await Polling.ReadUntilAsync(async () =>
        {
            await using var command = connection.CreateCommand();
            command.CommandText = $"SELECT COUNT(*) AS tsdm_capture_probe_{probe++} FROM sys.objects;";
            await command.ExecuteScalarAsync(ct);
            command.CommandText = """
                SELECT COUNT(*)
                FROM sys.query_store_query_text AS t
                JOIN sys.query_store_query AS q ON q.query_text_id = t.query_text_id
                JOIN sys.query_store_plan AS p ON p.query_id = q.query_id
                JOIN sys.query_store_runtime_stats AS s ON s.plan_id = p.plan_id
                WHERE t.query_sql_text LIKE N'SELECT COUNT(*) AS tsdm[_]capture[_]probe[_]%';
                """;
            return Convert.ToInt32(await command.ExecuteScalarAsync(ct), System.Globalization.CultureInfo.InvariantCulture);
        }, count => count > 0, ct);
        Assert.True(recorded > 0,
            $"Query Store recorded none of {probe} probe queries within {Polling.Timeout.TotalSeconds} s of being turned on.");
    }

    // Query Store can report an execution some time after it ran. Waits until the report shows at least the given
    // number of executions.
    private static async Task<QueryStoreTopQuery> FindQueryAsync(IQueryStoreReportSource source, QueryStoreReportOptions options,
        string marker, long executions, CancellationToken ct)
    {
        var (query, reported) = await Polling.ReadUntilAsync(async () =>
        {
            var rows = await source.LoadTopQueriesAsync(options with { TopCount = QueryStore.MaxTopCount }, ct);
            foreach (var row in rows)
            {
                if ((await source.LoadQueryTextAsync(row.QueryId, ct))?.Contains(marker, StringComparison.Ordinal) == true)
                    return (Query: row, Reported: rows.Count);
            }
            return (Query: (QueryStoreTopQuery?)null, Reported: rows.Count);
        }, result => result.Query?.ExecutionCount >= executions, ct);
        Assert.True(query != null,
            $"Query Store did not record the {marker} query within {Polling.Timeout.TotalSeconds} s; the report has {reported} other queries.");
        Assert.True(query.ExecutionCount >= executions,
            $"Query Store recorded {query.ExecutionCount} of {executions} executions of the {marker} query within {Polling.Timeout.TotalSeconds} s.");
        return query;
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
