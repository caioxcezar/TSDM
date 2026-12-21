namespace Tsdm.Core;

/// <summary>One <c>msdb.dbo.sysjobhistory</c> row (P2-013 §4 Log File Viewer). Step 0 is the job outcome.</summary>
public sealed record AgentJobHistoryEntry(
    long InstanceId,
    string JobName,
    int StepId,
    string StepName,
    int RunStatus,
    DateTime RunAt,
    TimeSpan Duration,
    string Server,
    string Message,
    int SqlSeverity,
    int SqlMessageId,
    string OperatorEmailed,
    string OperatorPaged,
    int RetriesAttempted)
{
    public bool IsJobOutcome => StepId == 0;
}

/// <summary>One job run: its outcome row and the step rows that ran before it. A run still in progress has no
/// outcome row; <see cref="Outcome"/> is then a synthetic In progress row built from its first step.</summary>
public sealed record AgentJobHistoryRun(AgentJobHistoryEntry Outcome, IReadOnlyList<AgentJobHistoryEntry> Steps);

/// <summary>A Log File Viewer column: its name and App resource (P2-013 §4 †).</summary>
public sealed record AgentJobHistoryColumn(string Name, string TitleKey, double Width);

/// <summary>Filter... for the Log File Viewer: date range, computer (server), message text and outcome; null or
/// empty means any (P2-013 §7.7). A run matches when its outcome row does; its steps come with it.</summary>
public sealed record AgentJobHistoryFilter(
    DateTime? From = null,
    DateTime? To = null,
    string Server = "",
    string Message = "",
    int? Outcome = null)
{
    public bool IsEmpty => From is null && To is null && string.IsNullOrWhiteSpace(Server) && string.IsNullOrWhiteSpace(Message) &&
        Outcome is null;

    public bool Matches(AgentJobHistoryRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        var outcome = run.Outcome;
        return (From is not { } from || outcome.RunAt >= from) &&
            (To is not { } to || outcome.RunAt <= to) &&
            (string.IsNullOrWhiteSpace(Server) || outcome.Server.Contains(Server.Trim(), StringComparison.OrdinalIgnoreCase)) &&
            (string.IsNullOrWhiteSpace(Message) ||
                run.Steps.Prepend(outcome).Any(entry => entry.Message.Contains(Message.Trim(), StringComparison.OrdinalIgnoreCase))) &&
            (Outcome is null || outcome.RunStatus == Outcome);
    }

    public bool Matches(AgentErrorLogEntry entry, string serverName)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return (From is not { } from || entry.LogDate >= from) &&
            (To is not { } to || entry.LogDate <= to) &&
            (string.IsNullOrWhiteSpace(Server) || serverName.Contains(Server.Trim(), StringComparison.OrdinalIgnoreCase)) &&
            (string.IsNullOrWhiteSpace(Message) || entry.Text.Contains(Message.Trim(), StringComparison.OrdinalIgnoreCase)) &&
            Outcome is null;
    }
}

/// <summary>Log File Viewer rules for job history (P2-013 §4, §7.7).</summary>
public static class AgentJobHistory
{
    /// <summary>The run status of a run that has not written its outcome yet.</summary>
    public const int InProgress = 4;

    /// <summary>Columns in order †: Date, Step ID, Server, Job Name, Step Name, Notifications, Message, Duration,
    /// Sql Severity, Sql Message ID, Operator Emailed, Retries Attempted.</summary>
    public static IReadOnlyList<AgentJobHistoryColumn> Columns { get; } =
    [
        new("Date", "JobHistoryColumnDate", 170),
        new("StepId", "JobHistoryColumnStepId", 60),
        new("Server", "JobHistoryColumnServer", 110),
        new("JobName", "JobHistoryColumnJobName", 150),
        new("StepName", "JobHistoryColumnStepName", 150),
        new("Notifications", "JobHistoryColumnNotifications", 120),
        new("Message", "JobHistoryColumnMessage", 360),
        new("Duration", "JobHistoryColumnDuration", 80),
        new("SqlSeverity", "JobHistoryColumnSqlSeverity", 80),
        new("SqlMessageId", "JobHistoryColumnSqlMessageId", 100),
        new("OperatorEmailed", "JobHistoryColumnOperatorEmailed", 120),
        new("RetriesAttempted", "JobHistoryColumnRetriesAttempted", 110)
    ];

    /// <summary><c>run_status</c> values offered in Filter...: Failed, Succeeded, Retry, Canceled, In progress.</summary>
    public static IReadOnlyList<int> Outcomes { get; } = [0, 1, 2, 3, 4];

    public static string OutcomeKey(int status) => status switch
    {
        0 => "JobHistoryOutcomeFailed",
        1 => "JobHistoryOutcomeSucceeded",
        2 => "JobHistoryOutcomeRetry",
        3 => "JobHistoryOutcomeCanceled",
        _ => "JobHistoryOutcomeInProgress"
    };

    /// <summary>Groups rows into runs, newest first. Per job, the steps written after one outcome row and up to the
    /// next belong to that next run; steps after the last outcome form a run still in progress.</summary>
    public static IReadOnlyList<AgentJobHistoryRun> GroupRuns(IEnumerable<AgentJobHistoryEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var runs = new List<AgentJobHistoryRun>();
        foreach (var job in entries.GroupBy(entry => entry.JobName, StringComparer.Ordinal))
        {
            var pending = new List<AgentJobHistoryEntry>();
            foreach (var entry in job.OrderBy(entry => entry.InstanceId))
            {
                if (!entry.IsJobOutcome)
                {
                    pending.Add(entry);
                    continue;
                }
                runs.Add(new AgentJobHistoryRun(entry, pending.OrderByDescending(step => step.InstanceId).ToList()));
                pending = [];
            }
            if (pending.Count > 0)
            {
                var first = pending[0];
                var outcome = first with
                {
                    InstanceId = pending[^1].InstanceId,
                    StepId = 0,
                    StepName = "",
                    RunStatus = InProgress,
                    Duration = TimeSpan.Zero,
                    Message = "",
                    SqlSeverity = 0,
                    SqlMessageId = 0,
                    OperatorEmailed = "",
                    OperatorPaged = "",
                    RetriesAttempted = 0
                };
                runs.Add(new AgentJobHistoryRun(outcome, pending.OrderByDescending(step => step.InstanceId).ToList()));
            }
        }
        return runs.OrderByDescending(run => run.Outcome.RunAt).ThenByDescending(run => run.Outcome.InstanceId).ToList();
    }

    /// <summary>Agent stores durations as hhmmss integers (hours may exceed 99).</summary>
    public static TimeSpan FromAgentDuration(int duration) =>
        duration <= 0 ? TimeSpan.Zero : new TimeSpan(duration / 10000, duration / 100 % 100, duration % 100);

    /// <summary>Agent stores dates as yyyymmdd and times as hhmmss integers.</summary>
    public static DateTime FromAgentDateTime(int date, int time) =>
        date <= 0 ? DateTime.MinValue : new DateTime(date / 10000, date / 100 % 100, date % 100, time / 10000, time / 100 % 100,
            time % 100, DateTimeKind.Unspecified);
}
