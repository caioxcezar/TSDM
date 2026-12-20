using System.Globalization;

namespace Tsdm.Core;

/// <summary>One row of the Processes pane, read from <c>sys.dm_exec_sessions</c> ⟕
/// <c>sys.dm_exec_requests</c> ⟕ <c>sys.dm_os_waiting_tasks</c> (P2-002 §4, §9; OQ-030).
/// <see cref="IsHeadBlocker"/> is filled by <see cref="ActivityMonitorProcesses.MarkHeadBlockers"/>.</summary>
public sealed record ActivityMonitorProcess(
    int SessionId,
    bool IsUserProcess,
    string Login,
    string Database,
    string TaskState,
    string Command,
    string Application,
    long? WaitTimeMs,
    string WaitType,
    string WaitResource,
    int? BlockedBy,
    long MemoryUseKb,
    string HostName,
    string WorkloadGroup,
    bool IsHeadBlocker = false);

/// <summary>A Processes pane column: its name, its App resource and how a row shows and sorts in it.</summary>
public sealed record ActivityMonitorProcessColumn(
    string Name,
    string TitleKey,
    double Width,
    Func<ActivityMonitorProcess, IComparable?> Value,
    bool IsNumeric = false)
{
    /// <summary>The cell text; numbers use the invariant culture so grids copy and sort predictably.</summary>
    public string Text(ActivityMonitorProcess process) => Value(process) switch
    {
        null => "",
        bool flag => flag ? "1" : "0",
        IFormattable number => number.ToString(null, CultureInfo.InvariantCulture),
        var other => other.ToString() ?? ""
    };
}

/// <summary>Processes pane rules: columns, sorting, head blockers, the blocking chain and the Kill
/// request (P2-002 §4, §6, §7.4).</summary>
public static class ActivityMonitorProcesses
{
    /// <summary>The OQ-030 best-guess columns in display order.</summary>
    public static IReadOnlyList<ActivityMonitorProcessColumn> Columns { get; } =
    [
        new("SessionId", "ActivityMonitorProcessSessionId", 80, row => row.SessionId, IsNumeric: true),
        new("UserProcess", "ActivityMonitorProcessUserProcess", 90, row => row.IsUserProcess, IsNumeric: true),
        new("Login", "ActivityMonitorProcessLogin", 120, row => row.Login),
        new("Database", "ActivityMonitorProcessDatabase", 110, row => row.Database),
        new("TaskState", "ActivityMonitorProcessTaskState", 90, row => row.TaskState),
        new("Command", "ActivityMonitorProcessCommand", 110, row => row.Command),
        new("Application", "ActivityMonitorProcessApplication", 160, row => row.Application),
        new("WaitTime", "ActivityMonitorProcessWaitTime", 100, row => row.WaitTimeMs, IsNumeric: true),
        new("WaitType", "ActivityMonitorProcessWaitType", 120, row => row.WaitType),
        new("WaitResource", "ActivityMonitorProcessWaitResource", 140, row => row.WaitResource),
        new("BlockedBy", "ActivityMonitorProcessBlockedBy", 80, row => row.BlockedBy, IsNumeric: true),
        new("HeadBlocker", "ActivityMonitorProcessHeadBlocker", 90, row => row.IsHeadBlocker ? true : null, IsNumeric: true),
        new("MemoryUse", "ActivityMonitorProcessMemoryUse", 110, row => row.MemoryUseKb, IsNumeric: true),
        new("HostName", "ActivityMonitorProcessHostName", 120, row => row.HostName),
        new("WorkloadGroup", "ActivityMonitorProcessWorkloadGroup", 110, row => row.WorkloadGroup)
    ];

    /// <summary>The column the pane sorts by when it opens.</summary>
    public static ActivityMonitorProcessColumn DefaultSort => Columns[0];

    /// <summary>Sets <see cref="ActivityMonitorProcess.IsHeadBlocker"/> on sessions that block another session
    /// while not being blocked themselves.</summary>
    public static IReadOnlyList<ActivityMonitorProcess> MarkHeadBlockers(IEnumerable<ActivityMonitorProcess> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var list = rows.ToList();
        var blockers = list.Where(row => row.BlockedBy is { } blocker && blocker != row.SessionId)
            .Select(row => row.BlockedBy!.Value).ToHashSet();
        return list.Select(row => row with { IsHeadBlocker = blockers.Contains(row.SessionId) && row.BlockedBy is null }).ToList();
    }

    /// <summary>Sorts rows by <paramref name="column"/>; blanks sort first ascending, ties keep session order.</summary>
    public static IReadOnlyList<ActivityMonitorProcess> Sort(IEnumerable<ActivityMonitorProcess> rows,
        ActivityMonitorProcessColumn column, bool descending)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(column);
        var comparer = Comparer<IComparable?>.Create(Compare);
        var ordered = descending
            ? rows.OrderByDescending(column.Value, comparer)
            : rows.OrderBy(column.Value, comparer);
        return ordered.ThenBy(row => row.SessionId).ToList();

        static int Compare(IComparable? left, IComparable? right) => (left, right) switch
        {
            (null, null) => 0,
            (null, _) => -1,
            (_, null) => 1,
            (string a, string b) => StringComparer.CurrentCultureIgnoreCase.Compare(a, b),
            _ => left.CompareTo(right)
        };
    }

    /// <summary>Show Blocking Sessions † filters to the chain through <paramref name="sessionId"/>: the
    /// sessions it waits on up to the head blocker, and every session that head blocks directly or not.</summary>
    public static IReadOnlyList<ActivityMonitorProcess> BlockingChain(IReadOnlyList<ActivityMonitorProcess> rows, int sessionId)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var bySession = rows.GroupBy(row => row.SessionId).ToDictionary(group => group.Key, group => group.First());
        if (!bySession.TryGetValue(sessionId, out var start))
            return [];
        var head = start;
        var seen = new HashSet<int> { head.SessionId };
        while (head.BlockedBy is { } blocker && bySession.TryGetValue(blocker, out var next) && seen.Add(next.SessionId))
            head = next;

        var chain = new HashSet<int> { head.SessionId };
        var pending = new Queue<int>([head.SessionId]);
        while (pending.Count > 0)
        {
            var current = pending.Dequeue();
            foreach (var waiter in rows.Where(row => row.BlockedBy == current && chain.Add(row.SessionId)))
                pending.Enqueue(waiter.SessionId);
        }
        return rows.Where(row => chain.Contains(row.SessionId)).ToList();
    }

    /// <summary>Null when the session may be killed; otherwise the App resource key of the refusal. The
    /// monitor's own session (P2-002 §7.4) and system sessions † are refused.</summary>
    public static string? KillRefusal(ActivityMonitorProcess process, int monitorSessionId)
    {
        ArgumentNullException.ThrowIfNull(process);
        return process.SessionId == monitorSessionId ? "ActivityMonitorKillOwnSession"
            : !process.IsUserProcess ? "ActivityMonitorKillSystemSession"
            : null;
    }

    /// <summary>The Kill statement (P2-002 §9).</summary>
    public static string KillStatement(int sessionId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sessionId);
        return "KILL " + sessionId.ToString(CultureInfo.InvariantCulture) + ";";
    }
}
