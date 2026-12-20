namespace Tsdm.Core;

/// <summary>One Job Activity Monitor row, from <c>msdb.dbo.sp_help_job</c> (P2-013 §4). <paramref name="Status"/> is
/// <c>current_execution_status</c>; <paramref name="LastRunOutcome"/> is <c>last_run_outcome</c>.</summary>
public sealed record AgentJobActivityRow(
    string Name,
    bool Enabled,
    int Status,
    int LastRunOutcome,
    DateTime? LastRun,
    DateTime? NextRun,
    string Category,
    bool Runnable,
    bool Scheduled);

/// <summary>A Job Activity Monitor column: its name, App resource and sort value.</summary>
public sealed record AgentJobActivityColumn(string Name, string TitleKey, Func<AgentJobActivityRow, IComparable?> Value);

/// <summary>Filter... choices; null means <c>(All)</c> (P2-013 §4).</summary>
public sealed record AgentJobActivityFilter(
    string Name = "",
    string? Category = null,
    bool? Enabled = null,
    int? Status = null,
    int? LastRunOutcome = null,
    bool? Runnable = null,
    bool? Scheduled = null)
{
    public bool IsEmpty => string.IsNullOrWhiteSpace(Name) && Category is null && Enabled is null && Status is null &&
        LastRunOutcome is null && Runnable is null && Scheduled is null;

    public bool Matches(AgentJobActivityRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return (string.IsNullOrWhiteSpace(Name) || row.Name.Contains(Name.Trim(), StringComparison.OrdinalIgnoreCase)) &&
            (Category is null || string.Equals(row.Category, Category, StringComparison.Ordinal)) &&
            (Enabled is null || row.Enabled == Enabled) &&
            (Status is null || ActivityMonitorStatus(row.Status) == Status) &&
            (LastRunOutcome is null || row.LastRunOutcome == LastRunOutcome) &&
            (Runnable is null || row.Runnable == Runnable) &&
            (Scheduled is null || row.Scheduled == Scheduled);
    }

    private static int ActivityMonitorStatus(int status) => AgentJobActivityMonitor.NormalizeStatus(status);
}

/// <summary>Job Activity Monitor rules: the documented columns, status and outcome labels, sorting (P2-013 §4).</summary>
public static class AgentJobActivityMonitor
{
    /// <summary>The documented columns in order: Name, Enabled, Status, Last Run Outcome, Last Run, Next Run,
    /// Category, Runnable, Scheduled.</summary>
    public static IReadOnlyList<AgentJobActivityColumn> Columns { get; } =
    [
        new("Name", "JobActivityColumnName", row => row.Name),
        new("Enabled", "JobActivityColumnEnabled", row => row.Enabled),
        new("Status", "JobActivityColumnStatus", row => NormalizeStatus(row.Status)),
        new("LastRunOutcome", "JobActivityColumnLastRunOutcome", row => row.LastRunOutcome),
        new("LastRun", "JobActivityColumnLastRun", row => row.LastRun),
        new("NextRun", "JobActivityColumnNextRun", row => row.NextRun),
        new("Category", "JobActivityColumnCategory", row => row.Category),
        new("Runnable", "JobActivityColumnRunnable", row => row.Runnable),
        new("Scheduled", "JobActivityColumnScheduled", row => row.Scheduled)
    ];

    /// <summary><c>current_execution_status</c> values offered in Status (and Filter...).</summary>
    public static IReadOnlyList<int> Statuses { get; } = [1, 2, 3, 4, 5, 7];

    /// <summary><c>last_run_outcome</c> values: Failed, Succeeded, Canceled, Unknown (never run).</summary>
    public static IReadOnlyList<int> Outcomes { get; } = [0, 1, 3, 5];

    /// <summary>Unknown statuses read as Idle.</summary>
    public static int NormalizeStatus(int status) => Statuses.Contains(status) ? status : 4;

    public static string StatusKey(int status) => NormalizeStatus(status) switch
    {
        1 => "JobActivityStatusExecuting",
        2 => "JobActivityStatusWaitingForThread",
        3 => "JobActivityStatusBetweenRetries",
        5 => "JobActivityStatusSuspended",
        7 => "JobActivityStatusPerformingCompletionActions",
        _ => "JobActivityStatusIdle"
    };

    public static string OutcomeKey(int outcome) => outcome switch
    {
        0 => "JobActivityOutcomeFailed",
        1 => "JobActivityOutcomeSucceeded",
        3 => "JobActivityOutcomeCanceled",
        _ => "JobActivityOutcomeUnknown"
    };

    /// <summary>Runs the filter, then sorts; blanks sort first ascending, ties by name.</summary>
    public static IReadOnlyList<AgentJobActivityRow> Arrange(IEnumerable<AgentJobActivityRow> rows, AgentJobActivityFilter filter,
        AgentJobActivityColumn column, bool descending)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(column);
        var comparer = Comparer<IComparable?>.Create(Compare);
        var matching = rows.Where(filter.Matches);
        var ordered = descending ? matching.OrderByDescending(column.Value, comparer) : matching.OrderBy(column.Value, comparer);
        return ordered.ThenBy(row => row.Name, StringComparer.OrdinalIgnoreCase).ToList();

        static int Compare(IComparable? left, IComparable? right) => (left, right) switch
        {
            (null, null) => 0,
            (null, _) => -1,
            (_, null) => 1,
            (string a, string b) => StringComparer.CurrentCultureIgnoreCase.Compare(a, b),
            _ => left.CompareTo(right)
        };
    }

    /// <summary>Agent stores dates as yyyymmdd and times as hhmmss integers; 0 means none.</summary>
    public static DateTime? FromAgentDateTime(int date, int time) =>
        date <= 0 ? null : new DateTime(date / 10000, date / 100 % 100, date % 100, time / 10000, time / 100 % 100, time % 100,
            DateTimeKind.Unspecified);
}
