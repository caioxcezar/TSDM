using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class QueryStoreTests
{
    [Fact]
    public async Task P2015_1_DatabaseWithQueryStoreShowsFolderAfterProgrammabilityWithReportNodes()
    {
        var (model, database) = await ExpandDatabaseAsync(queryStoreOn: true);

        Assert.Equal(["Tables", "Views", "Synonyms", "Programmability", "Query Store", "Storage", "Security"],
            database.Children.Select(node => node.Text));
        var folder = Assert.Single(database.Children, node => node.FolderKind == ObjectExplorerFolderKind.QueryStore);
        Assert.Equal("ObjectExplorerQueryStore", folder.LabelKey);
        Assert.Equal(["Refresh"], ObjectExplorerContextMenuBuilder.Build(folder).Select(item => item.DefaultLabel));

        await model.ExpandNodeAsync(folder);

        Assert.Equal(
            ["Regressed Queries", "Overall Resource Consumption", "Top Resource Consuming Queries", "Queries With Forced Plans",
                "Queries With High Variation", "Query Wait Statistics", "Tracked Queries"],
            folder.Children.Select(node => node.Text));
        Assert.All(folder.Children, node =>
        {
            Assert.Equal(ObjectExplorerNodeKind.QueryStoreReport, node.Kind);
            Assert.Equal("Sales", node.DatabaseName);
            Assert.False(node.ShowExpander);
            Assert.Equal("report", ObjectExplorerIcons.ResolveKey(node.Kind));
            Assert.NotNull(QueryStore.GetReport(node));
        });
    }

    [Fact]
    public async Task P2015_6_DatabaseWithQueryStoreOffShowsNoFolder()
    {
        var (_, database) = await ExpandDatabaseAsync(queryStoreOn: false);

        Assert.Equal(["Tables", "Views", "Synonyms", "Programmability", "Storage", "Security"],
            database.Children.Select(node => node.Text));
        Assert.DoesNotContain(database.Children, node => node.FolderKind == ObjectExplorerFolderKind.QueryStore);
    }

    [Fact]
    public async Task P2015_1_RefreshAfterEnablingQueryStoreAddsTheFolder()
    {
        var connection = new StubConnection(queryStoreOn: false);
        var (model, database) = await ExpandDatabaseAsync(connection);
        Assert.DoesNotContain(database.Children, node => node.FolderKind == ObjectExplorerFolderKind.QueryStore);

        connection.QueryStoreOn = true;
        await model.RefreshNodeAsync(database);

        Assert.Single(database.Children, node => node.FolderKind == ObjectExplorerFolderKind.QueryStore);
    }

    [Fact]
    public async Task P2015_6_ReportNodeOpenIsTheBoldDefaultActionAndOnlyShippedReportsOpen()
    {
        var (model, database) = await ExpandDatabaseAsync(queryStoreOn: true);
        var folder = database.Children.Single(node => node.FolderKind == ObjectExplorerFolderKind.QueryStore);
        await model.ExpandNodeAsync(folder);

        foreach (var node in folder.Children)
        {
            var menu = ObjectExplorerContextMenuBuilder.Build(node);
            var open = Assert.Single(menu);
            Assert.Equal("Open", open.DefaultLabel);
            Assert.True(open.IsDefault);
            Assert.Equal(QueryStore.OpenReportCommandName, open.CommandName);
            var action = ObjectExplorerContextMenuBuilder.GetDefaultAction(node);
            Assert.Equal(ObjectExplorerDefaultActionKind.Open, action?.Kind);
            Assert.Equal(node.Text is "Top Resource Consuming Queries" or "Regressed Queries", QueryStore.CanOpen(node));
        }
    }

    [Fact]
    public void P2015_5_MetricsAndStatisticsFollowTheSpecOrderAndDefaults()
    {
        Assert.Equal(
            ["QueryStoreMetricDuration", "QueryStoreMetricCpuTime", "QueryStoreMetricLogicalReads", "QueryStoreMetricLogicalWrites",
                "QueryStoreMetricPhysicalReads", "QueryStoreMetricClrTime", "QueryStoreMetricDop", "QueryStoreMetricMemory",
                "QueryStoreMetricRowCount", "QueryStoreMetricLogMemory", "QueryStoreMetricTempDbMemory", "QueryStoreMetricWaitTime"],
            QueryStore.Metrics.Select(metric => metric.LabelKey));
        Assert.Equal([QueryStoreStatistic.Total, QueryStoreStatistic.Avg, QueryStoreStatistic.Max, QueryStoreStatistic.Min,
            QueryStoreStatistic.StdDev], QueryStore.Statistics);

        var defaults = QueryStoreReportOptions.Default;
        Assert.Equal("Duration", defaults.Metric.Key);
        Assert.Equal(QueryStoreStatistic.Total, defaults.Statistic);
        Assert.Equal(60, defaults.Interval.Minutes);
        Assert.Equal(25, defaults.TopCount);
        Assert.Equal(1, defaults.MinPlanCount);

        // DOP has no meaningful total, so choosing it switches the statistic to Avg.
        var dop = defaults.WithMetric(QueryStore.Metrics.Single(metric => metric.Key == "Dop"));
        Assert.Equal(QueryStoreStatistic.Avg, dop.Statistic);
        Assert.Equal(QueryStoreStatistic.Total, dop.WithMetric(QueryStore.Metrics[1]).Statistic);
    }

    [Theory]
    [InlineData("Duration", QueryStoreStatistic.Total, "SUM(CAST(s.avg_duration AS float) * s.count_executions)", "0.001")]
    [InlineData("CpuTime", QueryStoreStatistic.Avg, "/ NULLIF(SUM(s.count_executions), 0)", "0.001")]
    [InlineData("LogicalReads", QueryStoreStatistic.Max, "MAX(CAST(s.max_logical_io_reads AS float))", "* 8")]
    [InlineData("Memory", QueryStoreStatistic.Min, "MIN(CAST(s.min_query_max_used_memory AS float))", "* 8")]
    [InlineData("RowCount", QueryStoreStatistic.StdDev, "SQRT(SUM(SQUARE(CAST(s.stdev_rowcount AS float)) * s.count_executions)", "* 1")]
    [InlineData("LogMemory", QueryStoreStatistic.Total, "s.avg_log_bytes_used", "0.0009765625")]
    public void P2015_3_RuntimeMetricSqlReadsTheMetricColumnWithTheStatistic(string metricKey, QueryStoreStatistic statistic,
        string expression, string scale)
    {
        var options = QueryStoreReportOptions.Default.WithMetric(QueryStore.Metrics.Single(metric => metric.Key == metricKey))
            with
        { Statistic = statistic };

        foreach (var sql in new[] { QueryStore.BuildTopQueriesSql(options), QueryStore.BuildPlanSummarySql(options) })
        {
            Assert.Contains("FROM sys.query_store_runtime_stats AS s", sql, StringComparison.Ordinal);
            Assert.Contains(expression, sql, StringComparison.Ordinal);
            Assert.Contains(scale, sql, StringComparison.Ordinal);
            Assert.Contains("DATEADD(MINUTE, -@minutes, SYSDATETIMEOFFSET())", sql, StringComparison.Ordinal);
        }
        var top = QueryStore.BuildTopQueriesSql(options);
        Assert.Contains("SELECT TOP (@top)", top, StringComparison.Ordinal);
        Assert.Contains("HAVING COUNT(DISTINCT p.plan_id) >= @min_plans", top, StringComparison.Ordinal);
        Assert.Contains("ORDER BY metric_value DESC", top, StringComparison.Ordinal);
        Assert.Contains("WHERE p.query_id = @query_id", QueryStore.BuildPlanSummarySql(options), StringComparison.Ordinal);
    }

    [Fact]
    public void P2015_3_WaitTimeReadsQueryStoreWaitStats()
    {
        var options = QueryStoreReportOptions.Default.WithMetric(QueryStore.Metrics.Single(metric => metric.Key == "WaitTime"));

        var sql = QueryStore.BuildTopQueriesSql(options);

        Assert.Contains("FROM sys.query_store_wait_stats AS s", sql, StringComparison.Ordinal);
        Assert.Contains("SUM(CAST(s.total_query_wait_time_ms AS float))", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("count_executions", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void P2015_5_ConfigureIntervalsRunFromFiveMinutesToAMonth()
    {
        Assert.Equal([5, 15, 30, 60, 720, 1440, 2880, 10080, 43200], QueryStore.Intervals.Select(interval => interval.Minutes));
        Assert.Same(QueryStore.Intervals[3], QueryStore.DefaultInterval);
    }

    [Fact]
    public void P2015_5_RegressedQueriesComparesTheLastHourWithTheWeekBeforeIt()
    {
        var options = QueryStoreReportOptions.For(QueryStoreReportKind.RegressedQueries);
        Assert.True(options.ComparesHistory);
        Assert.Same(QueryStore.DefaultInterval, options.Interval);
        Assert.Equal("LastWeek", options.HistoryInterval?.Key);
        Assert.Equal(7 * 24 * 60, options.PlanSummaryMinutes);
        Assert.Equal(QueryStore.Metrics[0], options.Metric);
        Assert.Equal(QueryStoreStatistic.Total, options.Statistic);

        var top = QueryStoreReportOptions.For(QueryStoreReportKind.TopResourceConsumingQueries);
        Assert.Equal(QueryStoreReportOptions.Default, top);
        Assert.False(top.ComparesHistory);
        Assert.Equal(60, top.PlanSummaryMinutes);
        Assert.Equal(QueryStore.BuildTopQueriesSql(top), QueryStore.BuildReportSql(top));
        Assert.Equal(QueryStore.BuildRegressedQueriesSql(options), QueryStore.BuildReportSql(options));
    }

    [Fact]
    public void P2015_5_RegressedHistoryIsAlwaysLongerThanRecent()
    {
        Assert.DoesNotContain(QueryStore.Intervals[^1], QueryStore.RecentIntervals);
        foreach (var recent in QueryStore.RecentIntervals)
        {
            var history = QueryStore.HistoryIntervalsFor(recent);
            Assert.NotEmpty(history);
            Assert.All(history, interval => Assert.True(interval.Minutes > recent.Minutes));
        }
        var lastDay = QueryStore.Intervals.Single(interval => interval.Key == "LastDay");
        var lastHour = QueryStore.DefaultInterval;
        Assert.Same(QueryStore.DefaultHistoryInterval, QueryStore.CoerceHistory(lastHour, QueryStore.DefaultHistoryInterval));
        // A History no longer than Recent moves to the shortest longer preset.
        Assert.Equal("Last2Days", QueryStore.CoerceHistory(lastDay, lastHour).Key);
        Assert.Equal("Last2Days", QueryStore.CoerceHistory(lastDay, null).Key);
    }

    [Theory]
    [InlineData(QueryStoreStatistic.Total,
        "(rv.metric_value / NULLIF(runs.recent_executions, 0) - hv.metric_value / NULLIF(runs.history_executions, 0)) * runs.recent_executions")]
    [InlineData(QueryStoreStatistic.Avg, "ISNULL(rv.metric_value - hv.metric_value, 0)")]
    [InlineData(QueryStoreStatistic.Max, "ISNULL(rv.metric_value - hv.metric_value, 0)")]
    public void P2015_9_RegressedQueriesSqlComparesRecentWithTheHistoryBeforeIt(QueryStoreStatistic statistic, string regression)
    {
        var options = QueryStoreReportOptions.For(QueryStoreReportKind.RegressedQueries) with { Statistic = statistic };

        var sql = QueryStore.BuildRegressedQueriesSql(options);

        Assert.Contains(regression, sql, StringComparison.Ordinal);
        // Recent is the last @minutes; History runs from @history_minutes back to where Recent starts.
        Assert.Contains("i.end_time > DATEADD(MINUTE, -@minutes, SYSDATETIMEOFFSET())", sql, StringComparison.Ordinal);
        Assert.Contains("i.end_time > DATEADD(MINUTE, -@history_minutes, SYSDATETIMEOFFSET())", sql, StringComparison.Ordinal);
        Assert.Contains("i.end_time <= DATEADD(MINUTE, -@minutes, SYSDATETIMEOFFSET())", sql, StringComparison.Ordinal);
        Assert.Contains("JOIN history_values AS hv ON hv.query_id = rv.query_id", sql, StringComparison.Ordinal);
        Assert.Contains("WHERE c.regression > 0 AND c.plan_count >= @min_plans", sql, StringComparison.Ordinal);
        Assert.Contains("SELECT TOP (@top)", sql, StringComparison.Ordinal);
        Assert.Contains("ORDER BY metric_value DESC", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void P2015_9_RegressedWaitTimeComparesWaitStatsPerRecordedExecution()
    {
        var options = QueryStoreReportOptions.For(QueryStoreReportKind.RegressedQueries)
            .WithMetric(QueryStore.Metrics.Single(metric => metric.Key == "WaitTime"));

        var sql = QueryStore.BuildRegressedQueriesSql(options);

        Assert.Contains("FROM sys.query_store_wait_stats AS s", sql, StringComparison.Ordinal);
        Assert.Contains("SUM(CAST(s.total_query_wait_time_ms AS float))", sql, StringComparison.Ordinal);
        // Executions come from the runtime stats.
        Assert.Contains("FROM sys.query_store_runtime_stats AS s", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void P2015_4_ForceIsOfferedForAnUnforcedPlanAndUnforceForTheForcedOne()
    {
        var start = DateTimeOffset.UnixEpoch;
        QueryStorePlanPoint[] points = [new(1, start, 1, 1, true), new(2, start, 1, 1, false), new(2, start.AddHours(1), 1, 1, false)];

        Assert.False(QueryStore.CanForcePlan(points, 1));
        Assert.True(QueryStore.CanUnforcePlan(points, 1));
        Assert.True(QueryStore.CanForcePlan(points, 2));
        Assert.False(QueryStore.CanUnforcePlan(points, 2));
        Assert.False(QueryStore.CanForcePlan(points, null));
        Assert.False(QueryStore.CanUnforcePlan(points, null));
        Assert.False(QueryStore.CanForcePlan(points, 3));
        Assert.Contains("sys.sp_query_store_force_plan @query_id = @query_id, @plan_id = @plan_id", QueryStore.ForcePlanSql,
            StringComparison.Ordinal);
        Assert.Contains("sys.sp_query_store_unforce_plan @query_id = @query_id, @plan_id = @plan_id", QueryStore.UnforcePlanSql,
            StringComparison.Ordinal);
    }

    private static Task<(ObjectExplorerModel Model, ObjectExplorerNode Database)> ExpandDatabaseAsync(bool queryStoreOn) =>
        ExpandDatabaseAsync(new StubConnection(queryStoreOn));

    private static async Task<(ObjectExplorerModel Model, ObjectExplorerNode Database)> ExpandDatabaseAsync(StubConnection connection)
    {
        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(connection);
        var databases = root.Children.Single(node => node.FolderKind == ObjectExplorerFolderKind.Databases);
        await model.ExpandNodeAsync(databases);
        var database = databases.Children.Single(node => node.FolderKind == ObjectExplorerFolderKind.Database);
        await model.ExpandNodeAsync(database);
        return (model, database);
    }

    private sealed class StubConnection(bool queryStoreOn) : IObjectExplorerConnection
    {
        public bool QueryStoreOn { get; set; } = queryStoreOn;
        public ConnectionProfile Profile { get; } = new("srv01", "sa");
        public ServerFacts Facts { get; } = new("srv01", "16.0.4135", "sa");
        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) => Task.FromResult(Facts);

        public Task LoadChildrenAsync(ObjectExplorerNode node, Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default)
        {
            var children = node.FolderKind switch
            {
                ObjectExplorerFolderKind.Databases =>
                    [ObjectExplorerDatabases.CreateDatabaseNode(new DatabaseCatalogEntry("Sales", 5, "ONLINE", false, "MULTI_USER"))],
                ObjectExplorerFolderKind.Database => ObjectExplorerDatabases.CreateDatabaseChildFolders(node.DatabaseName!, QueryStoreOn),
                ObjectExplorerFolderKind.QueryStore => QueryStore.CreateReportNodes(node.DatabaseName!),
                _ => (IReadOnlyList<ObjectExplorerNodeDescriptor>)[]
            };
            foreach (var child in children)
                onChild(child);
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
