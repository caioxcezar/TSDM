using System.Globalization;

namespace Tsdm.Core;

/// <summary>The built-in Query Store views under a database's Query Store folder (P2-015 §4; OQ-032 best guess).</summary>
public enum QueryStoreReportKind
{
    RegressedQueries,
    OverallResourceConsumption,
    TopResourceConsumingQueries,
    QueriesWithForcedPlans,
    QueriesWithHighVariation,
    QueryWaitStatistics,
    TrackedQueries
}

/// <summary>One Query Store report node: its kind, node text resource and whether TSDM can open it yet.</summary>
public sealed record QueryStoreReportDefinition(
    QueryStoreReportKind Kind,
    string LabelKey,
    string DefaultLabel,
    bool CanOpen);

/// <summary>Aggregate applied to a metric over the selected interval (P2-015 §5 Statistic).</summary>
public enum QueryStoreStatistic
{
    Total,
    Avg,
    Max,
    Min,
    StdDev
}

/// <summary>Which Query Store view holds a metric's per-interval statistics.</summary>
public enum QueryStoreMetricSource
{
    /// <summary><c>sys.query_store_runtime_stats</c>: <c>avg_/min_/max_/stdev_&lt;column&gt;</c> and <c>count_executions</c>.</summary>
    RuntimeStats,

    /// <summary><c>sys.query_store_wait_stats</c>: <c>total_/avg_/min_/max_/stdev_query_wait_time_ms</c>.</summary>
    WaitStats
}

/// <summary>One Metric choice: label, the Query Store column it reads and the factor that converts the stored
/// unit into the displayed one (microseconds to ms, 8 KB pages to KB, bytes to KB) (P2-015 §5).</summary>
public sealed record QueryStoreMetric(
    string Key,
    string LabelKey,
    QueryStoreMetricSource Source,
    string Column,
    double Scale,
    QueryStoreStatistic DefaultStatistic = QueryStoreStatistic.Total);

/// <summary>A Configure time interval preset (P2-015 §5), measured back from the server's current time.</summary>
public sealed record QueryStoreInterval(string Key, string LabelKey, int Minutes);

/// <summary>What one report run reads (P2-015 §5 Metric, Statistic, Configure). <see cref="Interval"/> is the time
/// interval of Top Resource Consuming Queries and the Recent interval of Regressed Queries; <see cref="HistoryInterval"/>
/// is the Regressed Queries History interval, which ends where the Recent interval starts.</summary>
public sealed record QueryStoreReportOptions(
    QueryStoreMetric Metric,
    QueryStoreStatistic Statistic,
    QueryStoreInterval Interval,
    int TopCount,
    int MinPlanCount,
    QueryStoreReportKind Kind = QueryStoreReportKind.TopResourceConsumingQueries,
    QueryStoreInterval? HistoryInterval = null)
{
    /// <summary>The documented defaults: Duration (ms), Total, Last hour, Top 25, at least one plan.</summary>
    public static QueryStoreReportOptions Default { get; } = new(
        QueryStore.Metrics[0], QueryStoreStatistic.Total, QueryStore.DefaultInterval,
        QueryStore.DefaultTopCount, QueryStore.DefaultMinPlanCount);

    /// <summary>The defaults of <paramref name="kind"/>: Regressed Queries compares the last hour against the week
    /// before it (P2-015 §5 †).</summary>
    public static QueryStoreReportOptions For(QueryStoreReportKind kind) => kind == QueryStoreReportKind.RegressedQueries
        ? Default with { Kind = kind, HistoryInterval = QueryStore.DefaultHistoryInterval }
        : Default with { Kind = kind };

    /// <summary>True when the run compares a Recent interval against a History interval.</summary>
    public bool ComparesHistory => Kind == QueryStoreReportKind.RegressedQueries && HistoryInterval != null;

    /// <summary>How far back the plan summary reads: the whole compared span for Regressed Queries.</summary>
    public int PlanSummaryMinutes => ComparesHistory ? HistoryInterval!.Minutes : Interval.Minutes;

    /// <summary>Returns these options with <paramref name="metric"/> and that metric's default statistic.</summary>
    public QueryStoreReportOptions WithMetric(QueryStoreMetric metric)
    {
        ArgumentNullException.ThrowIfNull(metric);
        return this with { Metric = metric, Statistic = metric.DefaultStatistic };
    }
}

/// <summary>One bar of the top-consumers chart: a query and its metric value over the interval. For Regressed Queries
/// <see cref="Value"/> is the regression and <see cref="RecentValue"/> / <see cref="HistoryValue"/> the compared
/// statistics; <see cref="ExecutionCount"/> counts the recent executions.</summary>
public sealed record QueryStoreTopQuery(
    long QueryId,
    double Value,
    long ExecutionCount,
    int PlanCount,
    string? ObjectName,
    double? RecentValue = null,
    double? HistoryValue = null);

/// <summary>One plan-summary point: a plan's metric value in one runtime-stats interval.</summary>
public sealed record QueryStorePlanPoint(
    long PlanId,
    DateTimeOffset IntervalStart,
    double Value,
    long ExecutionCount,
    bool IsForced);

/// <summary>Reads a database's Query Store for the report views (P2-015 §7, §9). Every read and write runs on the
/// report's own connection; forcing and unforcing a plan are the only writes (§7.4).</summary>
public interface IQueryStoreReportSource
{
    Task<IReadOnlyList<QueryStoreTopQuery>> LoadTopQueriesAsync(QueryStoreReportOptions options, CancellationToken cancellationToken);

    Task<IReadOnlyList<QueryStorePlanPoint>> LoadPlanSummaryAsync(long queryId, QueryStoreReportOptions options,
        CancellationToken cancellationToken);

    /// <summary>Returns the showplan XML of <paramref name="planId"/>, or null when Query Store no longer has it.</summary>
    Task<string?> LoadPlanXmlAsync(long planId, CancellationToken cancellationToken);

    /// <summary>Returns the statement text of <paramref name="queryId"/>, or null when Query Store no longer has it.</summary>
    Task<string?> LoadQueryTextAsync(long queryId, CancellationToken cancellationToken);

    /// <summary>Forces <paramref name="planId"/> for <paramref name="queryId"/>; a plan Query Store cannot force
    /// raises the server error (P2-015 §7.3).</summary>
    Task ForcePlanAsync(long queryId, long planId, CancellationToken cancellationToken);

    /// <summary>Removes the forcing of <paramref name="planId"/> for <paramref name="queryId"/>.</summary>
    Task UnforcePlanAsync(long queryId, long planId, CancellationToken cancellationToken);
}

/// <summary>Query Store folder, report nodes, metric catalog and the report SQL (P2-015; OE-002 §7.4).</summary>
public static class QueryStore
{
    public const string OpenReportCommandName = "OpenQueryStoreReport";
    public const string FolderKey = "Folder:QueryStore";
    public const string ReportKeyPrefix = "QueryStoreReport:";

    /// <summary>P2-015 §5 Configure defaults †: number of queries returned and minimum plan count.</summary>
    public const int DefaultTopCount = 25;
    public const int DefaultMinPlanCount = 1;
    public const int MaxTopCount = 1000;

    /// <summary>OE-002 §7.4: the folder shows when the store is not OFF (<c>actual_state</c> 0).</summary>
    public const string StateSql =
        "SELECT CAST(CASE WHEN EXISTS (SELECT 1 FROM sys.database_query_store_options WHERE actual_state <> 0) THEN 1 ELSE 0 END AS int);";

    public const string PlanXmlSql = "SELECT query_plan FROM sys.query_store_plan WHERE plan_id = @plan_id;";

    /// <summary>P2-015 §9 writes.</summary>
    public const string ForcePlanSql = "EXEC sys.sp_query_store_force_plan @query_id = @query_id, @plan_id = @plan_id;";

    public const string UnforcePlanSql = "EXEC sys.sp_query_store_unforce_plan @query_id = @query_id, @plan_id = @plan_id;";

    public const string QueryTextSql = """
        SELECT qt.query_sql_text
        FROM sys.query_store_query AS q
        JOIN sys.query_store_query_text AS qt ON qt.query_text_id = q.query_text_id
        WHERE q.query_id = @query_id;
        """;

    /// <summary>P2-015 §4 (OQ-032 best guess): the folder's children in order. Regressed Queries and Top Resource
    /// Consuming Queries open; the others belong to P-43.</summary>
    public static IReadOnlyList<QueryStoreReportDefinition> Reports { get; } =
    [
        new(QueryStoreReportKind.RegressedQueries, "QueryStoreRegressedQueries", "Regressed Queries", true),
        new(QueryStoreReportKind.OverallResourceConsumption, "QueryStoreOverallResourceConsumption", "Overall Resource Consumption", false),
        new(QueryStoreReportKind.TopResourceConsumingQueries, "QueryStoreTopResourceConsumingQueries", "Top Resource Consuming Queries", true),
        new(QueryStoreReportKind.QueriesWithForcedPlans, "QueryStoreQueriesWithForcedPlans", "Queries With Forced Plans", false),
        new(QueryStoreReportKind.QueriesWithHighVariation, "QueryStoreQueriesWithHighVariation", "Queries With High Variation", false),
        new(QueryStoreReportKind.QueryWaitStatistics, "QueryStoreQueryWaitStatistics", "Query Wait Statistics", false),
        new(QueryStoreReportKind.TrackedQueries, "QueryStoreTrackedQueries", "Tracked Queries", false)
    ];

    /// <summary>P2-015 §5 Metric list in order; Duration (ms) is the default.</summary>
    public static IReadOnlyList<QueryStoreMetric> Metrics { get; } =
    [
        new("Duration", "QueryStoreMetricDuration", QueryStoreMetricSource.RuntimeStats, "duration", 0.001),
        new("CpuTime", "QueryStoreMetricCpuTime", QueryStoreMetricSource.RuntimeStats, "cpu_time", 0.001),
        new("LogicalReads", "QueryStoreMetricLogicalReads", QueryStoreMetricSource.RuntimeStats, "logical_io_reads", 8),
        new("LogicalWrites", "QueryStoreMetricLogicalWrites", QueryStoreMetricSource.RuntimeStats, "logical_io_writes", 8),
        new("PhysicalReads", "QueryStoreMetricPhysicalReads", QueryStoreMetricSource.RuntimeStats, "physical_io_reads", 8),
        new("ClrTime", "QueryStoreMetricClrTime", QueryStoreMetricSource.RuntimeStats, "clr_time", 0.001),
        new("Dop", "QueryStoreMetricDop", QueryStoreMetricSource.RuntimeStats, "dop", 1, QueryStoreStatistic.Avg),
        new("Memory", "QueryStoreMetricMemory", QueryStoreMetricSource.RuntimeStats, "query_max_used_memory", 8),
        new("RowCount", "QueryStoreMetricRowCount", QueryStoreMetricSource.RuntimeStats, "rowcount", 1),
        new("LogMemory", "QueryStoreMetricLogMemory", QueryStoreMetricSource.RuntimeStats, "log_bytes_used", 1.0 / 1024),
        new("TempDbMemory", "QueryStoreMetricTempDbMemory", QueryStoreMetricSource.RuntimeStats, "tempdb_space_used", 8),
        new("WaitTime", "QueryStoreMetricWaitTime", QueryStoreMetricSource.WaitStats, "query_wait_time_ms", 1)
    ];

    /// <summary>P2-015 §5 Statistic list in order.</summary>
    public static IReadOnlyList<QueryStoreStatistic> Statistics { get; } =
        [QueryStoreStatistic.Total, QueryStoreStatistic.Avg, QueryStoreStatistic.Max, QueryStoreStatistic.Min, QueryStoreStatistic.StdDev];

    /// <summary>P2-015 §5 Configure time interval presets †. Custom ranges are not offered yet.</summary>
    public static IReadOnlyList<QueryStoreInterval> Intervals { get; } =
    [
        new("Last5Minutes", "QueryStoreIntervalLast5Minutes", 5),
        new("Last15Minutes", "QueryStoreIntervalLast15Minutes", 15),
        new("Last30Minutes", "QueryStoreIntervalLast30Minutes", 30),
        new("LastHour", "QueryStoreIntervalLastHour", 60),
        new("Last12Hours", "QueryStoreIntervalLast12Hours", 12 * 60),
        new("LastDay", "QueryStoreIntervalLastDay", 24 * 60),
        new("Last2Days", "QueryStoreIntervalLast2Days", 2 * 24 * 60),
        new("LastWeek", "QueryStoreIntervalLastWeek", 7 * 24 * 60),
        new("LastMonth", "QueryStoreIntervalLastMonth", 30 * 24 * 60)
    ];

    /// <summary>P2-015 §5 Configure default time interval †; also the Regressed Queries default Recent interval.</summary>
    public static QueryStoreInterval DefaultInterval => Intervals[3];

    /// <summary>P2-015 §5 Regressed Queries default History interval †.</summary>
    public static QueryStoreInterval DefaultHistoryInterval => Intervals[7];

    /// <summary>The Regressed Queries Recent choices: every preset that leaves a longer History preset.</summary>
    public static IReadOnlyList<QueryStoreInterval> RecentIntervals { get; } = Intervals.Take(Intervals.Count - 1).ToArray();

    /// <summary>The Regressed Queries History choices for <paramref name="recent"/>: the presets longer than it
    /// (P2-015 §5 †). The History interval covers the time before the Recent interval.</summary>
    public static IReadOnlyList<QueryStoreInterval> HistoryIntervalsFor(QueryStoreInterval recent)
    {
        ArgumentNullException.ThrowIfNull(recent);
        return Intervals.Where(interval => interval.Minutes > recent.Minutes).ToArray();
    }

    /// <summary>Keeps <paramref name="history"/> when it is longer than <paramref name="recent"/>; otherwise picks the
    /// shortest longer preset.</summary>
    public static QueryStoreInterval CoerceHistory(QueryStoreInterval recent, QueryStoreInterval? history)
    {
        var choices = HistoryIntervalsFor(recent);
        return history != null && choices.Contains(history) ? history : choices.Count > 0 ? choices[0] : Intervals[^1];
    }

    /// <summary>P2-015 §5 Force Plan: a selected plan that is not forced yet.</summary>
    public static bool CanForcePlan(IReadOnlyList<QueryStorePlanPoint> points, long? planId) =>
        planId is { } id && points.Any(point => point.PlanId == id) && !IsForced(points, id);

    /// <summary>P2-015 §5 Unforce Plan: a selected plan that is forced.</summary>
    public static bool CanUnforcePlan(IReadOnlyList<QueryStorePlanPoint> points, long? planId) =>
        planId is { } id && IsForced(points, id);

    /// <summary>True when Query Store reported <paramref name="planId"/> as forced.</summary>
    public static bool IsForced(IReadOnlyList<QueryStorePlanPoint> points, long planId) =>
        points.Any(point => point.PlanId == planId && point.IsForced);

    public static string StatisticLabelKey(QueryStoreStatistic statistic) => "QueryStoreStatistic" + statistic;

    public static QueryStoreReportDefinition GetReport(QueryStoreReportKind kind) =>
        Reports.First(report => report.Kind == kind);

    /// <summary>The Query Store folder placed after Programmability (OE-002 §4).</summary>
    public static ObjectExplorerNodeDescriptor CreateFolder(string databaseName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        return new(FolderKey, "Query Store", ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.QueryStore,
            LabelKey: "ObjectExplorerQueryStore", HasLazyChildren: true, DatabaseName: databaseName);
    }

    /// <summary>The report nodes of the Query Store folder in P2-015 §4 order.</summary>
    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateReportNodes(string databaseName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        return Reports.Select(report => new ObjectExplorerNodeDescriptor(
            ReportKeyPrefix + report.Kind, report.DefaultLabel, ObjectExplorerNodeKind.QueryStoreReport,
            LabelKey: report.LabelKey, DatabaseName: databaseName, ObjectName: report.Kind.ToString())).ToArray();
    }

    /// <summary>Returns the report behind a Query Store report node, or null for any other node.</summary>
    public static QueryStoreReportDefinition? GetReport(ObjectExplorerNode? node) =>
        node is { Kind: ObjectExplorerNodeKind.QueryStoreReport, Parent.FolderKind: ObjectExplorerFolderKind.QueryStore } &&
        Enum.TryParse<QueryStoreReportKind>(node.ObjectName, out var kind)
            ? Reports.FirstOrDefault(report => report.Kind == kind)
            : null;

    /// <summary>True for a Query Store report node whose report TSDM can open.</summary>
    public static bool CanOpen(ObjectExplorerNode? node) =>
        GetReport(node)?.CanOpen == true && !string.IsNullOrEmpty(node!.DatabaseName);

    /// <summary>Formats a chart or grid value with up to two decimals.</summary>
    public static string FormatValue(double value) => value.ToString("#,0.##", CultureInfo.CurrentCulture);

    /// <summary>Top Resource Consuming Queries: the <c>@top</c> queries with the highest statistic over the interval
    /// that have at least <c>@min_plans</c> plans (P2-015 §4, §9).</summary>
    public static string BuildTopQueriesSql(QueryStoreReportOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var (from, value, executions) = Aggregate(options);
        return $"""
            SELECT TOP (@top)
                   p.query_id,
                   {value} AS metric_value,
                   {executions} AS execution_count,
                   COUNT(DISTINCT p.plan_id) AS plan_count,
                   MAX(OBJECT_SCHEMA_NAME(q.object_id) + N'.' + OBJECT_NAME(q.object_id)) AS object_name
            {from}
            JOIN sys.query_store_query AS q ON q.query_id = p.query_id
            WHERE i.end_time > DATEADD(MINUTE, -@minutes, SYSDATETIMEOFFSET())
            GROUP BY p.query_id
            HAVING COUNT(DISTINCT p.plan_id) >= @min_plans
            ORDER BY metric_value DESC, p.query_id;
            """;
    }

    /// <summary>The top-consumers SQL of the options' report kind.</summary>
    public static string BuildReportSql(QueryStoreReportOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options.ComparesHistory ? BuildRegressedQueriesSql(options) : BuildTopQueriesSql(options);
    }

    /// <summary>Regressed Queries: the <c>@top</c> queries whose statistic grew most from the History interval
    /// (<c>@history_minutes</c> back to <c>@minutes</c> back) to the Recent interval (the last <c>@minutes</c>)
    /// (P2-015 §5, §9 †). Total compares the additional workload, <c>(recent avg − history avg) × recent executions</c>;
    /// the other statistics compare <c>recent − history</c>. Only queries that ran in both intervals and regressed
    /// are listed.</summary>
    public static string BuildRegressedQueriesSql(QueryStoreReportOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var (from, value, _) = Aggregate(options);
        const string recentWindow = "i.end_time > DATEADD(MINUTE, -@minutes, SYSDATETIMEOFFSET())";
        const string historyWindow = """
            i.end_time > DATEADD(MINUTE, -@history_minutes, SYSDATETIMEOFFSET())
                  AND i.end_time <= DATEADD(MINUTE, -@minutes, SYSDATETIMEOFFSET())
            """;
        // Executions always come from the runtime stats, so wait time totals can be compared per execution as well.
        const string runsFrom = """
            FROM sys.query_store_runtime_stats AS s
                JOIN sys.query_store_runtime_stats_interval AS i ON i.runtime_stats_interval_id = s.runtime_stats_interval_id
                JOIN sys.query_store_plan AS p ON p.plan_id = s.plan_id
            """;
        var regression = options.Statistic == QueryStoreStatistic.Total
            ? "(rv.metric_value / NULLIF(runs.recent_executions, 0) - hv.metric_value / NULLIF(runs.history_executions, 0)) * runs.recent_executions"
            : "rv.metric_value - hv.metric_value";
        return $"""
            WITH recent_values AS (
                SELECT p.query_id, {value} AS metric_value
                {from}
                WHERE {recentWindow}
                GROUP BY p.query_id),
            history_values AS (
                SELECT p.query_id, {value} AS metric_value
                {from}
                WHERE {historyWindow}
                GROUP BY p.query_id),
            runs AS (
                SELECT p.query_id,
                       SUM(CASE WHEN {recentWindow} THEN s.count_executions ELSE 0 END) AS recent_executions,
                       SUM(CASE WHEN {recentWindow} THEN 0 ELSE s.count_executions END) AS history_executions,
                       COUNT(DISTINCT p.plan_id) AS plan_count
                {runsFrom}
                WHERE i.end_time > DATEADD(MINUTE, -@history_minutes, SYSDATETIMEOFFSET())
                GROUP BY p.query_id),
            compared AS (
                SELECT rv.query_id,
                       rv.metric_value AS recent_value,
                       hv.metric_value AS history_value,
                       runs.recent_executions,
                       runs.plan_count,
                       ISNULL({regression}, 0) AS regression
                FROM recent_values AS rv
                JOIN history_values AS hv ON hv.query_id = rv.query_id
                JOIN runs ON runs.query_id = rv.query_id)
            SELECT TOP (@top)
                   c.query_id,
                   c.regression AS metric_value,
                   c.recent_executions AS execution_count,
                   c.plan_count,
                   OBJECT_SCHEMA_NAME(q.object_id) + N'.' + OBJECT_NAME(q.object_id) AS object_name,
                   c.recent_value,
                   c.history_value
            FROM compared AS c
            JOIN sys.query_store_query AS q ON q.query_id = c.query_id
            WHERE c.regression > 0 AND c.plan_count >= @min_plans
            ORDER BY metric_value DESC, c.query_id;
            """;
    }

    /// <summary>Plan summary: the statistic of each plan of <c>@query_id</c> per runtime-stats interval (P2-015 §4).</summary>
    public static string BuildPlanSummarySql(QueryStoreReportOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var (from, value, executions) = Aggregate(options);
        return $"""
            SELECT p.plan_id,
                   i.start_time,
                   {value} AS metric_value,
                   {executions} AS execution_count,
                   CAST(p.is_forced_plan AS int) AS is_forced_plan
            {from}
            WHERE p.query_id = @query_id
              AND i.end_time > DATEADD(MINUTE, -@minutes, SYSDATETIMEOFFSET())
            GROUP BY p.plan_id, i.start_time, p.is_forced_plan
            ORDER BY i.start_time, p.plan_id;
            """;
    }

    // Runtime stats keep per-interval averages, so totals and averages are weighted by count_executions and the
    // standard deviation pools the per-interval variances. Wait stats keep totals; their averages are unweighted †.
    private static (string From, string Value, string Executions) Aggregate(QueryStoreReportOptions options)
    {
        var metric = options.Metric;
        var scale = metric.Scale.ToString("R", CultureInfo.InvariantCulture);
        if (metric.Source == QueryStoreMetricSource.WaitStats)
        {
            const string waitFrom = """
                FROM sys.query_store_wait_stats AS s
                JOIN sys.query_store_runtime_stats_interval AS i ON i.runtime_stats_interval_id = s.runtime_stats_interval_id
                JOIN sys.query_store_plan AS p ON p.plan_id = s.plan_id
                """;
            var c = metric.Column;
            var waitValue = options.Statistic switch
            {
                QueryStoreStatistic.Total => $"SUM(CAST(s.total_{c} AS float))",
                QueryStoreStatistic.Avg => $"AVG(CAST(s.avg_{c} AS float))",
                QueryStoreStatistic.Max => $"MAX(CAST(s.max_{c} AS float))",
                QueryStoreStatistic.Min => $"MIN(CAST(s.min_{c} AS float))",
                _ => $"SQRT(AVG(SQUARE(CAST(s.stdev_{c} AS float))))"
            };
            return (waitFrom, $"ISNULL({waitValue}, 0) * {scale}", "CAST(0 AS bigint)");
        }

        const string runtimeFrom = """
            FROM sys.query_store_runtime_stats AS s
            JOIN sys.query_store_runtime_stats_interval AS i ON i.runtime_stats_interval_id = s.runtime_stats_interval_id
            JOIN sys.query_store_plan AS p ON p.plan_id = s.plan_id
            """;
        var column = metric.Column;
        var value = options.Statistic switch
        {
            QueryStoreStatistic.Total => $"SUM(CAST(s.avg_{column} AS float) * s.count_executions)",
            QueryStoreStatistic.Avg => $"SUM(CAST(s.avg_{column} AS float) * s.count_executions) / NULLIF(SUM(s.count_executions), 0)",
            QueryStoreStatistic.Max => $"MAX(CAST(s.max_{column} AS float))",
            QueryStoreStatistic.Min => $"MIN(CAST(s.min_{column} AS float))",
            _ => $"SQRT(SUM(SQUARE(CAST(s.stdev_{column} AS float)) * s.count_executions) / NULLIF(SUM(s.count_executions), 0))"
        };
        return (runtimeFrom, $"ISNULL({value}, 0) * {scale}", "SUM(s.count_executions)");
    }
}
