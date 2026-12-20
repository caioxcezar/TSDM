using System.Globalization;
using System.Text;

namespace Tsdm.Core;

/// <summary>One raw wait-stat row from <c>sys.dm_os_wait_stats</c> (P2-002 §9).</summary>
public sealed record ActivityMonitorWaitSample(string WaitType, long WaitingTasksCount, long WaitTimeMs);

/// <summary>One aggregated row in the Resource Waits pane (P2-002 §4; OQ-030).</summary>
public sealed record ActivityMonitorWaitRow(
    string WaitCategory,
    double WaitTimeMsPerSec,
    double RecentWaitTimeMsPerSec,
    double AverageWaiterCount,
    double CumulativeWaitTimeSec);

/// <summary>Resource Waits pane rules: OQ-030 columns, wait-type categorization and rolling rate math
/// (P2-002 §4, §7.2, §9).</summary>
public static class ActivityMonitorWaits
{
    private static readonly HashSet<string> BenignWaitTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "BROKER_EVENTHANDLER",
        "BROKER_RECEIVE_WAITFOR",
        "BROKER_TASK_STOP",
        "BROKER_TO_FLUSH",
        "BROKER_TRANSMITTER",
        "CHECKPOINT_QUEUE",
        "CHKPT",
        "CLR_AUTO_EVENT",
        "CLR_MANUAL_EVENT",
        "CLR_SEMAPHORE",
        "DIRTY_PAGE_POLL",
        "DISPATCHER_QUEUE_SEMAPHORE",
        "EXECSYNC",
        "FSAGENT",
        "FT_IFTS_SCHEDULER_IDLE_WAIT",
        "FT_IFTSHC_MUTEX",
        "HADR_CLUSAPI_CALL",
        "HADR_FILESTREAM_IOMGR_IOCOMPLETION",
        "HADR_LOGCAPTURE_WAIT",
        "HADR_NOTIFICATION_DEQUEUE",
        "HADR_TIMER_TASK",
        "HADR_WORK_QUEUE",
        "KSOURCE_WAKEUP",
        "LAZYWRITER_SLEEP",
        "LOGMGR_QUEUE",
        "MEMORY_ALLOCATION_EXT",
        "ONDEMAND_TASK_QUEUE",
        "PARALLEL_REDO_DRAIN_WORKER",
        "PARALLEL_REDO_LOG_CACHE",
        "PARALLEL_REDO_TRAN_LIST",
        "PARALLEL_REDO_WORKER_SYNC",
        "PARALLEL_REDO_WORKER_WAIT_WORK",
        "PREEMPTIVE_OS_FLUSHFILEBUFFERS",
        "PREEMPTIVE_XE_GETTARGETSTATE",
        "PVS_PREALLOCATE",
        "PWAIT_ALL_COMPONENTS_INITIALIZED",
        "PWAIT_DIRECTLOGCONSUMER_GETNEXT",
        "QDS_ASYNC_QUEUE",
        "QDS_CLEANUP_STALE_QUERIES_TASK_MAIN_LOOP_SLEEP",
        "QDS_PERSIST_TASK_MAIN_LOOP_SLEEP",
        "QDS_SHUTDOWN_QUEUE",
        "REDO_THREAD_PENDING_WORK",
        "REQUEST_FOR_DEADLOCK_SEARCH",
        "RESOURCE_QUEUE",
        "SERVER_IDLE_CHECK",
        "SLEEP_BPOOL_FLUSH",
        "SLEEP_DBSTARTUP",
        "SLEEP_DCOMSTARTUP",
        "SLEEP_MASTERDBREADY",
        "SLEEP_MASTERMDREADY",
        "SLEEP_MASTERUPGRADED",
        "SLEEP_MSDBSTARTUP",
        "SLEEP_SYSTEMTASK",
        "SLEEP_TASK",
        "SLEEP_TEMPDBSTARTUP",
        "SNI_HTTP_ACCEPT",
        "SOS_WORK_DISPATCHER",
        "SP_SERVER_DIAGNOSTICS_SLEEP",
        "SQLTRACE_BUFFER_FLUSH",
        "SQLTRACE_INCREMENTAL_FLUSH_SLEEP",
        "SQLTRACE_WAIT_ENTRIES",
        "UCS_SESSION_REGISTRATION",
        "VDI_CLIENT_OTHER",
        "WAIT_FOR_RESULTS",
        "WAIT_XTP_CKPT_CLOSE",
        "WAIT_XTP_HOST_WAIT",
        "WAIT_XTP_OFFLINE_CKPT_NEW_LOG",
        "WAIT_XTP_RECOVERY",
        "WAITFOR",
        "WAITFOR_TASKSHUTDOWN",
        "XE_BUFFERMGR_ALLPROCESSED_EVENT",
        "XE_DISPATCHER_JOIN",
        "XE_DISPATCHER_WAIT",
        "XE_LIVE_TARGET_TVF",
        "XE_TIMER_EVENT"
    };

    /// <summary>The OQ-030 best-guess columns in display order.</summary>
    public static IReadOnlyList<ActivityMonitorColumn<ActivityMonitorWaitRow>> Columns { get; } =
    [
        new("WaitCategory", "ActivityMonitorWaitCategory", 160, row => row.WaitCategory),
        new("WaitTime", "ActivityMonitorWaitTime", 170, row => row.WaitTimeMsPerSec, IsNumeric: true,
            Format: row => row.WaitTimeMsPerSec.ToString("0.0", CultureInfo.InvariantCulture)),
        new("RecentWaitTime", "ActivityMonitorRecentWaitTime", 205, row => row.RecentWaitTimeMsPerSec, IsNumeric: true,
            Format: row => row.RecentWaitTimeMsPerSec.ToString("0.0", CultureInfo.InvariantCulture)),
        new("AverageWaiterCount", "ActivityMonitorAverageWaiterCount", 175, row => row.AverageWaiterCount, IsNumeric: true,
            Format: row => row.AverageWaiterCount.ToString("0.00", CultureInfo.InvariantCulture)),
        new("CumulativeWaitTime", "ActivityMonitorCumulativeWaitTime", 205, row => row.CumulativeWaitTimeSec, IsNumeric: true,
            Format: row => row.CumulativeWaitTimeSec.ToString("0.0", CultureInfo.InvariantCulture))
    ];

    public static ActivityMonitorColumn<ActivityMonitorWaitRow> DefaultSort => Columns[1];

    /// <summary>Maps a SQL Server wait type to its Activity Monitor category, or null for benign idle waits.</summary>
    public static string? Categorize(string waitType)
    {
        if (string.IsNullOrWhiteSpace(waitType) || BenignWaitTypes.Contains(waitType))
            return null;
        if (waitType.StartsWith("LCK_M_", StringComparison.OrdinalIgnoreCase))
            return "Lock";
        if (waitType.StartsWith("PAGEIOLATCH_", StringComparison.OrdinalIgnoreCase))
            return "Buffer I/O";
        if (waitType.StartsWith("PAGELATCH_", StringComparison.OrdinalIgnoreCase))
            return "Buffer Latch";
        if (waitType.StartsWith("LATCH_", StringComparison.OrdinalIgnoreCase))
            return "Latch";
        if (waitType.Equals("SOS_SCHEDULER_YIELD", StringComparison.OrdinalIgnoreCase) ||
            waitType.Equals("THREADPOOL", StringComparison.OrdinalIgnoreCase))
            return "CPU";
        if (waitType.Equals("CXPACKET", StringComparison.OrdinalIgnoreCase) ||
            waitType.Equals("CXCONSUMER", StringComparison.OrdinalIgnoreCase) ||
            waitType.Equals("EXCHANGE", StringComparison.OrdinalIgnoreCase))
            return "Parallelism";
        if (waitType.Equals("RESOURCE_SEMAPHORE_QUERY_COMPILE", StringComparison.OrdinalIgnoreCase))
            return "Compilation";
        if (waitType.StartsWith("RESOURCE_SEMAPHORE", StringComparison.OrdinalIgnoreCase) ||
            waitType.Equals("CMEMTHREAD", StringComparison.OrdinalIgnoreCase) ||
            waitType.Equals("SOS_RESERVEDMEMBLOCKLIST", StringComparison.OrdinalIgnoreCase))
            return "Memory";
        if (waitType.Equals("WRITELOG", StringComparison.OrdinalIgnoreCase) ||
            waitType.Equals("LOGBUFFER", StringComparison.OrdinalIgnoreCase) ||
            waitType.StartsWith("LOGMGR", StringComparison.OrdinalIgnoreCase))
            return "Logging";
        if (waitType.Equals("ASYNC_NETWORK_IO", StringComparison.OrdinalIgnoreCase) ||
            waitType.Equals("NET_WAITFOR_PACKET", StringComparison.OrdinalIgnoreCase))
            return "Network I/O";
        if (waitType.StartsWith("BACKUP", StringComparison.OrdinalIgnoreCase) ||
            waitType.Equals("ASYNC_IO_COMPLETION", StringComparison.OrdinalIgnoreCase) ||
            waitType.Equals("IO_COMPLETION", StringComparison.OrdinalIgnoreCase))
            return "Backup";
        if (waitType.StartsWith("CLR_", StringComparison.OrdinalIgnoreCase))
            return "SQLCLR";
        if (waitType.StartsWith("DBMIRROR", StringComparison.OrdinalIgnoreCase) ||
            waitType.StartsWith("HADR_", StringComparison.OrdinalIgnoreCase))
            return "Mirroring";
        if (waitType.StartsWith("BROKER_", StringComparison.OrdinalIgnoreCase))
            return "Service Broker";
        if (waitType.StartsWith("FT_", StringComparison.OrdinalIgnoreCase) ||
            waitType.Equals("MSSEARCH", StringComparison.OrdinalIgnoreCase))
            return "Full Text Search";
        if (waitType.StartsWith("PREEMPTIVE_", StringComparison.OrdinalIgnoreCase))
            return "Preemptive";
        return "Other";
    }
}

/// <summary>Turns successive <see cref="ActivityMonitorWaitSample"/> polls into Resource Waits rows with
/// per-second rates and a rolling recent-wait average (P2-002 §7.2).</summary>
public sealed class ActivityMonitorWaitsTracker
{
    private readonly TimeSpan _recentWindow;
    private readonly Dictionary<string, List<(DateTimeOffset At, double Rate)>> _history = new(StringComparer.Ordinal);
    private (DateTimeOffset At, Dictionary<string, long> Totals)? _previous;

    public ActivityMonitorWaitsTracker(TimeSpan? recentWindow = null) =>
        _recentWindow = recentWindow ?? ActivityMonitorLayout.GraphWindow;

    public IReadOnlyList<ActivityMonitorWaitRow> Add(DateTimeOffset at, IEnumerable<ActivityMonitorWaitSample> samples)
    {
        ArgumentNullException.ThrowIfNull(samples);
        var totals = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var sample in samples)
        {
            if (ActivityMonitorWaits.Categorize(sample.WaitType) is not { } category)
                continue;
            totals[category] = totals.GetValueOrDefault(category) + Math.Max(0, sample.WaitTimeMs);
        }

        var rows = new List<ActivityMonitorWaitRow>(totals.Count);
        var hasDelta = _previous is { } prev && at > prev.At;
        var seconds = hasDelta ? (at - _previous!.Value.At).TotalSeconds : 0;

        foreach (var (category, totalMs) in totals)
        {
            var rate = 0.0;
            if (hasDelta)
            {
                var before = _previous!.Value.Totals.GetValueOrDefault(category);
                rate = totalMs < before ? 0.0 : (totalMs - before) / seconds;
                if (!_history.TryGetValue(category, out var points))
                    _history[category] = points = [];
                points.Add((at, rate));
                points.RemoveAll(point => point.At < at - _recentWindow);
            }

            var recent = _history.TryGetValue(category, out var history) && history.Count > 0
                ? history.Average(point => point.Rate)
                : 0.0;
            rows.Add(new ActivityMonitorWaitRow(
                category,
                rate,
                recent,
                rate / 1000.0,
                totalMs / 1000.0));
        }

        _previous = (at, totals);
        return rows;
    }

    /// <summary>Drops the rate baseline so the next sample after a pause or collapse does not average over idle time.</summary>
    public void ResetBaseline() => _previous = null;
}

/// <summary>One raw file-stat row from <c>sys.dm_io_virtual_file_stats</c> ⟕ <c>sys.master_files</c> (P2-002 §9).</summary>
public sealed record ActivityMonitorDataFileIoSample(
    int DatabaseId,
    int FileId,
    string Database,
    string FileName,
    long NumOfReads,
    long BytesRead,
    long NumOfWrites,
    long BytesWritten,
    long IoStallMs);

/// <summary>One row in the Data File I/O pane (P2-002 §4; OQ-030).</summary>
public sealed record ActivityMonitorDataFileIoRow(
    int DatabaseId,
    int FileId,
    string Database,
    string FileName,
    double MbPerSecRead,
    double MbPerSecWritten,
    double ResponseTimeMs);

/// <summary>Data File I/O pane columns (P2-002 §4; OQ-030).</summary>
public static class ActivityMonitorDataFileIo
{
    /// <summary>The OQ-030 best-guess columns in display order.</summary>
    public static IReadOnlyList<ActivityMonitorColumn<ActivityMonitorDataFileIoRow>> Columns { get; } =
    [
        new("Database", "ActivityMonitorIoDatabase", 125, row => row.Database),
        new("FileName", "ActivityMonitorIoFileName", 270, row => row.FileName),
        new("MbPerSecRead", "ActivityMonitorIoMbRead", 130, row => row.MbPerSecRead, IsNumeric: true,
            Format: row => row.MbPerSecRead.ToString("0.00", CultureInfo.InvariantCulture)),
        new("MbPerSecWritten", "ActivityMonitorIoMbWritten", 145, row => row.MbPerSecWritten, IsNumeric: true,
            Format: row => row.MbPerSecWritten.ToString("0.00", CultureInfo.InvariantCulture)),
        new("ResponseTime", "ActivityMonitorIoResponseTime", 165, row => row.ResponseTimeMs, IsNumeric: true,
            Format: row => row.ResponseTimeMs.ToString("0.0", CultureInfo.InvariantCulture))
    ];

    public static ActivityMonitorColumn<ActivityMonitorDataFileIoRow> DefaultSort => Columns[0];
}

/// <summary>Turns successive <see cref="ActivityMonitorDataFileIoSample"/> polls into Data File I/O rows
/// with MB/sec and response-time rates (P2-002 §7.2).</summary>
public sealed class ActivityMonitorDataFileIoTracker
{
    private const double BytesPerMegabyte = 1024 * 1024;
    private (DateTimeOffset At, Dictionary<(int DatabaseId, int FileId), ActivityMonitorDataFileIoSample> Samples)? _previous;

    public IReadOnlyList<ActivityMonitorDataFileIoRow> Add(DateTimeOffset at, IEnumerable<ActivityMonitorDataFileIoSample> samples)
    {
        ArgumentNullException.ThrowIfNull(samples);
        var current = new Dictionary<(int DatabaseId, int FileId), ActivityMonitorDataFileIoSample>();
        var rows = new List<ActivityMonitorDataFileIoRow>();
        var hasDelta = _previous is { } prev && at > prev.At;
        var seconds = hasDelta ? (at - _previous!.Value.At).TotalSeconds : 0;

        foreach (var sample in samples)
        {
            var key = (sample.DatabaseId, sample.FileId);
            current[key] = sample;
            var mbRead = 0.0;
            var mbWritten = 0.0;
            var responseMs = 0.0;
            if (hasDelta && _previous!.Value.Samples.TryGetValue(key, out var before))
            {
                var deltaBytesRead = Math.Max(0, sample.BytesRead - before.BytesRead);
                var deltaBytesWritten = Math.Max(0, sample.BytesWritten - before.BytesWritten);
                var deltaOps = Math.Max(0, sample.NumOfReads - before.NumOfReads) +
                    Math.Max(0, sample.NumOfWrites - before.NumOfWrites);
                var deltaStall = Math.Max(0, sample.IoStallMs - before.IoStallMs);
                mbRead = deltaBytesRead / BytesPerMegabyte / seconds;
                mbWritten = deltaBytesWritten / BytesPerMegabyte / seconds;
                responseMs = deltaOps > 0 ? (double)deltaStall / deltaOps : 0.0;
            }
            rows.Add(new ActivityMonitorDataFileIoRow(
                sample.DatabaseId,
                sample.FileId,
                sample.Database,
                sample.FileName,
                mbRead,
                mbWritten,
                responseMs));
        }

        _previous = (at, current);
        return rows;
    }

    public void ResetBaseline() => _previous = null;
}

/// <summary>One row in either Recent Expensive Queries or Active Expensive Queries (P2-002 §4, §6, §9; OQ-030).</summary>
public sealed record ActivityMonitorExpensiveQuery(
    string QueryText,
    double ExecutionsPerMin,
    double CpuMsPerSec,
    double PhysicalReadsPerSec,
    double LogicalWritesPerSec,
    double LogicalReadsPerSec,
    double AverageDurationMs,
    int PlanCount,
    string Database,
    byte[]? PlanHandle = null,
    int? SessionId = null,
    long? ElapsedTimeMs = null,
    long? RowCount = null,
    long? AllocatedMemoryKb = null)
{
    /// <summary>Single-line summary for the grid cell while <see cref="QueryText"/> keeps full formatting.</summary>
    public string QuerySnippet => ActivityMonitorExpensiveQueries.NormalizeSnippet(QueryText);
}

/// <summary>Columns and helpers for Recent Expensive Queries and Active Expensive Queries (P2-002 §4, §7.6; OQ-030).</summary>
public static class ActivityMonitorExpensiveQueries
{
    /// <summary>Marker comment placed in Activity Monitor SQL so its own queries are excluded from expensive-query
    /// panes (P2-002 §7.6).</summary>
    public const string MonitorQueryTag = "/* TSDM_ACTIVITY_MONITOR */";

    /// <summary>True when <paramref name="sql"/> belongs to Activity Monitor itself.</summary>
    public static bool IsMonitorQuery(string? sql) =>
        !string.IsNullOrEmpty(sql) && sql.Contains("TSDM_ACTIVITY_MONITOR", StringComparison.OrdinalIgnoreCase);

    /// <summary>The OQ-030 columns for Recent Expensive Queries in display order.</summary>
    public static IReadOnlyList<ActivityMonitorColumn<ActivityMonitorExpensiveQuery>> RecentColumns { get; } =
    [
        new("Query", "ActivityMonitorQueryText", 260, row => row.QuerySnippet),
        new("ExecutionsPerMin", "ActivityMonitorQueryExecutionsPerMin", 125, row => row.ExecutionsPerMin, IsNumeric: true,
            Format: row => row.ExecutionsPerMin.ToString("0.0", CultureInfo.InvariantCulture)),
        new("CpuMsPerSec", "ActivityMonitorQueryCpu", 110, row => row.CpuMsPerSec, IsNumeric: true,
            Format: row => row.CpuMsPerSec.ToString("0.0", CultureInfo.InvariantCulture)),
        new("PhysicalReadsPerSec", "ActivityMonitorQueryPhysicalReads", 135, row => row.PhysicalReadsPerSec, IsNumeric: true,
            Format: row => row.PhysicalReadsPerSec.ToString("0.0", CultureInfo.InvariantCulture)),
        new("LogicalWritesPerSec", "ActivityMonitorQueryLogicalWrites", 135, row => row.LogicalWritesPerSec, IsNumeric: true,
            Format: row => row.LogicalWritesPerSec.ToString("0.0", CultureInfo.InvariantCulture)),
        new("LogicalReadsPerSec", "ActivityMonitorQueryLogicalReads", 135, row => row.LogicalReadsPerSec, IsNumeric: true,
            Format: row => row.LogicalReadsPerSec.ToString("0.0", CultureInfo.InvariantCulture)),
        new("AverageDurationMs", "ActivityMonitorQueryAverageDuration", 155, row => row.AverageDurationMs, IsNumeric: true,
            Format: row => row.AverageDurationMs.ToString("0.0", CultureInfo.InvariantCulture)),
        new("PlanCount", "ActivityMonitorQueryPlanCount", 90, row => row.PlanCount, IsNumeric: true),
        new("Database", "ActivityMonitorQueryDatabase", 120, row => row.Database)
    ];

    /// <summary>The OQ-030 columns for Active Expensive Queries in display order (Recent columns plus Session ID,
    /// Elapsed Time, Row Count, Allocated Memory).</summary>
    public static IReadOnlyList<ActivityMonitorColumn<ActivityMonitorExpensiveQuery>> ActiveColumns { get; } =
    [
        .. RecentColumns,
        new("SessionId", "ActivityMonitorQuerySessionId", 90, row => row.SessionId, IsNumeric: true),
        new("ElapsedTime", "ActivityMonitorQueryElapsedTime", 120, row => row.ElapsedTimeMs, IsNumeric: true),
        new("RowCount", "ActivityMonitorQueryRowCount", 95, row => row.RowCount, IsNumeric: true),
        new("AllocatedMemory", "ActivityMonitorQueryAllocatedMemory", 140, row => row.AllocatedMemoryKb, IsNumeric: true)
    ];

    public static ActivityMonitorColumn<ActivityMonitorExpensiveQuery> DefaultRecentSort => RecentColumns[2];

    public static ActivityMonitorColumn<ActivityMonitorExpensiveQuery> DefaultActiveSort => ActiveColumns[2];

    internal static string NormalizeSnippet(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return "";
        var builder = new StringBuilder(Math.Min(text.Length, 200));
        var inSpace = false;
        foreach (var ch in text.Trim())
        {
            if (char.IsWhiteSpace(ch))
            {
                if (!inSpace)
                {
                    builder.Append(' ');
                    inSpace = true;
                }
            }
            else
            {
                builder.Append(ch);
                inSpace = false;
            }
            if (builder.Length >= 200)
                break;
        }
        return builder.ToString();
    }
}
