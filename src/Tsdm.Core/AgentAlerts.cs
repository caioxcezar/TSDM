using System.Globalization;
using System.Text;

namespace Tsdm.Core;

/// <summary>One row of the Alerts folder (P2-013 §4): <c>msdb.dbo.sysalerts</c> name and enabled flag.</summary>
public sealed record AgentAlertCatalogEntry(string Name, bool IsEnabled);

/// <summary>Alert types TSDM offers (P2-013 Alert Properties: the WMI type is not offered).</summary>
public enum AgentAlertType
{
    Event,
    PerformanceCondition
}

/// <summary>"Alert if counter" choices; the script writes <c>&lt;</c>, <c>=</c> and <c>&gt;</c>.</summary>
public enum AgentAlertComparison
{
    FallsBelow,
    EqualTo,
    RisesAbove
}

/// <summary>One operator row of the Response page grid: Operator | E-mail | Pager.</summary>
public sealed record AgentAlertNotification(string OperatorName, bool Email, bool Pager)
{
    /// <summary><c>@notification_method</c>: 1 e-mail, 2 pager, 3 both; 0 means no notification.</summary>
    public int Method => (Email ? 1 : 0) | (Pager ? 2 : 0);
}

/// <summary>One performance counter offered by the General page (<c>sys.dm_os_performance_counters</c>).</summary>
public sealed record AgentPerformanceCounter(string ObjectName, string CounterName, string InstanceName);

/// <summary>Choices the Alert Properties pages list: databases, jobs, operators and performance counters.</summary>
public sealed record AgentAlertCatalog(
    IReadOnlyList<string> Databases,
    IReadOnlyList<string> Jobs,
    IReadOnlyList<string> Operators,
    IReadOnlyList<AgentPerformanceCounter> Counters)
{
    public static AgentAlertCatalog Empty { get; } = new([], [], [], []);

    public IReadOnlyList<string> Objects => Counters.Select(counter => counter.ObjectName)
        .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToArray();

    public IReadOnlyList<string> CountersOf(string? objectName) => Counters
        .Where(counter => string.Equals(counter.ObjectName, objectName, StringComparison.OrdinalIgnoreCase))
        .Select(counter => counter.CounterName).Distinct(StringComparer.OrdinalIgnoreCase)
        .Order(StringComparer.OrdinalIgnoreCase).ToArray();

    public IReadOnlyList<string> InstancesOf(string? objectName, string? counterName) => Counters
        .Where(counter => string.Equals(counter.ObjectName, objectName, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(counter.CounterName, counterName, StringComparison.OrdinalIgnoreCase) &&
            counter.InstanceName.Length > 0)
        .Select(counter => counter.InstanceName).Distinct(StringComparer.OrdinalIgnoreCase)
        .Order(StringComparer.OrdinalIgnoreCase).ToArray();
}

/// <summary>Everything the General, Response and Options pages edit (P2-013 Alert Properties).</summary>
public sealed record AgentAlertDefinition
{
    public string Name { get; init; } = string.Empty;
    public bool Enabled { get; init; } = true;
    public AgentAlertType Type { get; init; } = AgentAlertType.Event;

    /// <summary>Event alert database; null means <c>&lt;all databases&gt;</c>.</summary>
    public string? DatabaseName { get; init; }

    /// <summary>True for <c>(•) Error number</c>, false for <c>( ) Severity</c>.</summary>
    public bool UseErrorNumber { get; init; } = true;
    public int MessageId { get; init; }
    public int Severity { get; init; } = 1;

    /// <summary><c>Raise alert when message contains</c>; empty means the box is cleared.</summary>
    public string MessageText { get; init; } = string.Empty;

    public string PerformanceObject { get; init; } = string.Empty;
    public string PerformanceCounter { get; init; } = string.Empty;
    public string PerformanceInstance { get; init; } = string.Empty;
    public AgentAlertComparison Comparison { get; init; } = AgentAlertComparison.RisesAbove;
    public decimal Value { get; init; }

    /// <summary>Response ▸ Execute job; null leaves it cleared.</summary>
    public string? JobName { get; init; }
    public IReadOnlyList<AgentAlertNotification> Notifications { get; init; } = [];

    public bool IncludeTextInEmail { get; init; }
    public bool IncludeTextInPager { get; init; }
    public string NotificationMessage { get; init; } = string.Empty;
    public int DelayMinutes { get; init; }
    public int DelaySeconds { get; init; }

    /// <summary><c>@delay_between_responses</c> in seconds; 0 responds every time.</summary>
    public int DelayBetweenResponses => DelayMinutes * 60 + DelaySeconds;

    /// <summary><c>@include_event_description_in</c>: 1 e-mail, 2 pager.</summary>
    public int IncludeEventDescriptionIn => (IncludeTextInEmail ? 1 : 0) | (IncludeTextInPager ? 2 : 0);

    /// <summary>Notifications that still send something, one per operator.</summary>
    public IReadOnlyList<AgentAlertNotification> ActiveNotifications => Notifications
        .Where(notification => notification.Method != 0)
        .DistinctBy(notification => notification.OperatorName, StringComparer.OrdinalIgnoreCase)
        .ToArray();

    /// <summary>The <c>object|counter|instance|comparator|value</c> string <c>sp_add_alert</c> expects.</summary>
    public string PerformanceCondition => string.Join('|', PerformanceObject, PerformanceCounter, PerformanceInstance,
        AgentAlerts.ComparatorText(Comparison), Value.ToString(CultureInfo.InvariantCulture));

    public bool Equals(AgentAlertDefinition? other) =>
        other is not null &&
        string.Equals(Name, other.Name, StringComparison.Ordinal) &&
        Enabled == other.Enabled && Type == other.Type &&
        string.Equals(DatabaseName, other.DatabaseName, StringComparison.Ordinal) &&
        UseErrorNumber == other.UseErrorNumber && MessageId == other.MessageId && Severity == other.Severity &&
        string.Equals(MessageText, other.MessageText, StringComparison.Ordinal) &&
        string.Equals(PerformanceObject, other.PerformanceObject, StringComparison.Ordinal) &&
        string.Equals(PerformanceCounter, other.PerformanceCounter, StringComparison.Ordinal) &&
        string.Equals(PerformanceInstance, other.PerformanceInstance, StringComparison.Ordinal) &&
        Comparison == other.Comparison && Value == other.Value &&
        string.Equals(JobName, other.JobName, StringComparison.Ordinal) &&
        ActiveNotifications.SequenceEqual(other.ActiveNotifications) &&
        IncludeTextInEmail == other.IncludeTextInEmail && IncludeTextInPager == other.IncludeTextInPager &&
        string.Equals(NotificationMessage, other.NotificationMessage, StringComparison.Ordinal) &&
        DelayBetweenResponses == other.DelayBetweenResponses;

    public override int GetHashCode() => HashCode.Combine(Name, Type, MessageId, Severity, JobName);
}

/// <summary>Opens on a dedicated connection for the Alert Properties dialog (P2-013 §9).</summary>
public interface IAgentAlertSession : IAsyncDisposable
{
    Task<AgentAlertCatalog> LoadCatalogAsync(CancellationToken cancellationToken = default);

    /// <summary>Reads the alert and its notifications, or null when it no longer exists.</summary>
    Task<AgentAlertDefinition?> LoadAlertAsync(string name, CancellationToken cancellationToken = default);

    /// <summary>Runs the script <see cref="AgentAlerts.BuildScript"/> produced as one batch.</summary>
    Task ExecuteAsync(string script, CancellationToken cancellationToken = default);
}

/// <summary>Alert node helpers, validation and the <c>sp_add_alert</c> / <c>sp_update_alert</c> /
/// <c>sp_*_notification</c> script (P2-013 Alert Properties, §9).</summary>
public static class AgentAlerts
{
    public const int MinimumSeverity = 1;
    public const int MaximumSeverity = 25;

    /// <summary>User-defined and system messages start above 0; the engine rejects unknown numbers on save.</summary>
    public const int MinimumMessageId = 1;

    public static ObjectExplorerNodeDescriptor CreateNode(AgentAlertCatalogEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentException.ThrowIfNullOrWhiteSpace(entry.Name);
        return new($"Alert:{entry.Name}", entry.Name,
            entry.IsEnabled ? ObjectExplorerNodeKind.AgentAlert : ObjectExplorerNodeKind.DisabledAgentAlert,
            ObjectName: entry.Name);
    }

    /// <summary>Alert nodes ordered A–Z by name, case-insensitive (OE-002 §5).</summary>
    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateNodes(IEnumerable<AgentAlertCatalogEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        return entries.Select(CreateNode).OrderBy(node => node.Text, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public static bool IsAlert(ObjectExplorerNode? node) =>
        node is { Kind: ObjectExplorerNodeKind.AgentAlert or ObjectExplorerNodeKind.DisabledAgentAlert, ObjectName.Length: > 0 } &&
        node.Parent?.FolderKind == ObjectExplorerFolderKind.AgentAlerts;

    public static bool IsDisabledAlert(ObjectExplorerNode? node) =>
        IsAlert(node) && node!.Kind == ObjectExplorerNodeKind.DisabledAgentAlert;

    public static string ComparatorText(AgentAlertComparison comparison) => comparison switch
    {
        AgentAlertComparison.FallsBelow => "<",
        AgentAlertComparison.EqualTo => "=",
        _ => ">"
    };

    /// <summary>Splits a stored <c>performance_condition</c>; null when it is not five <c>|</c>-separated parts.</summary>
    public static (string Object, string Counter, string Instance, AgentAlertComparison Comparison, decimal Value)? ParsePerformanceCondition(
        string? condition)
    {
        var parts = condition?.Split('|');
        if (parts is not { Length: 5 })
            return null;
        AgentAlertComparison? comparison = parts[3] switch
        {
            "<" => AgentAlertComparison.FallsBelow,
            "=" => AgentAlertComparison.EqualTo,
            ">" => AgentAlertComparison.RisesAbove,
            _ => null
        };
        if (comparison is null ||
            !decimal.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
            return null;
        return (parts[0], parts[1], parts[2], comparison.Value, value);
    }

    /// <summary>Returns the resource key of the first problem the General page must fix, or null.</summary>
    public static string? Validate(AgentAlertDefinition alert)
    {
        ArgumentNullException.ThrowIfNull(alert);
        if (string.IsNullOrWhiteSpace(alert.Name))
            return "AgentAlertNameRequired";
        if (alert.Name.Length > 128)
            return "AgentAlertNameTooLong";
        if (alert.Type == AgentAlertType.Event)
        {
            if (alert.UseErrorNumber && alert.MessageId < MinimumMessageId)
                return "AgentAlertErrorNumberRequired";
            if (!alert.UseErrorNumber && alert.Severity is < MinimumSeverity or > MaximumSeverity)
                return "AgentAlertSeverityRange";
        }
        else if (string.IsNullOrWhiteSpace(alert.PerformanceObject) || string.IsNullOrWhiteSpace(alert.PerformanceCounter))
        {
            return "AgentAlertCounterRequired";
        }
        if (alert.DelayMinutes < 0 || alert.DelaySeconds is < 0 or > 59)
            return "AgentAlertDelayRange";
        return null;
    }

    /// <summary>Builds the T-SQL that creates (<paramref name="original"/> null) or updates the alert and
    /// brings its notifications in line with the Response page. Returns an empty string when nothing changed.
    /// When <paramref name="jobIdExpression"/> is provided (e.g. <c>@jobId</c> or a GUID literal from Job
    /// Properties), the alert is bound with <c>@job_id</c> instead of <c>@job_name</c>.</summary>
    public static string BuildScript(AgentAlertDefinition? original, AgentAlertDefinition alert,
        string? jobIdExpression = null)
    {
        ArgumentNullException.ThrowIfNull(alert);
        var script = new StringBuilder();
        if (original is null)
        {
            script.Append("EXEC msdb.dbo.sp_add_alert @name = ").Append(Literal(alert.Name));
            AppendSettings(script, alert, clearing: false, jobIdExpression);
            script.AppendLine(";");
        }
        else if (!SameSettings(original, alert, ignoreJob: jobIdExpression is not null))
        {
            script.Append("EXEC msdb.dbo.sp_update_alert @name = ").Append(Literal(original.Name));
            if (!string.Equals(original.Name, alert.Name, StringComparison.Ordinal))
                script.Append(",\n    @new_name = ").Append(Literal(alert.Name));
            AppendSettings(script, alert, clearing: true, jobIdExpression);
            script.AppendLine(";");
        }

        var before = (original?.ActiveNotifications ?? [])
            .ToDictionary(notification => notification.OperatorName, StringComparer.OrdinalIgnoreCase);
        var after = alert.ActiveNotifications.ToDictionary(notification => notification.OperatorName, StringComparer.OrdinalIgnoreCase);
        foreach (var removed in before.Values.Where(notification => !after.ContainsKey(notification.OperatorName)))
        {
            script.Append("EXEC msdb.dbo.sp_delete_notification @alert_name = ").Append(Literal(alert.Name))
                .Append(", @operator_name = ").Append(Literal(removed.OperatorName)).AppendLine(";");
        }
        foreach (var notification in alert.ActiveNotifications)
        {
            if (before.TryGetValue(notification.OperatorName, out var existing))
            {
                if (existing.Method == notification.Method)
                    continue;
                script.Append("EXEC msdb.dbo.sp_update_notification @alert_name = ");
            }
            else
            {
                script.Append("EXEC msdb.dbo.sp_add_notification @alert_name = ");
            }
            script.Append(Literal(alert.Name)).Append(", @operator_name = ").Append(Literal(notification.OperatorName))
                .Append(", @notification_method = ").Append(notification.Method.ToString(CultureInfo.InvariantCulture)).AppendLine(";");
        }
        return script.ToString();
    }

    /// <summary>Dissociates an alert from its job (Job Properties ▸ Alerts ▸ Remove).</summary>
    public static string BuildDetachJobScript(string alertName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(alertName);
        return $"EXEC msdb.dbo.sp_update_alert @name = {Literal(alertName)},\n    @job_id = '00000000-0000-0000-0000-000000000000';\n";
    }

    private static bool SameSettings(AgentAlertDefinition original, AgentAlertDefinition alert, bool ignoreJob) =>
        ignoreJob
            ? (original with { Notifications = [], JobName = null }).Equals(alert with { Notifications = [], JobName = null })
            : (original with { Notifications = [] }).Equals(alert with { Notifications = [] });

    private static void AppendSettings(StringBuilder script, AgentAlertDefinition alert, bool clearing,
        string? jobIdExpression)
    {
        var isEvent = alert.Type == AgentAlertType.Event;
        Parameter("enabled", alert.Enabled ? "1" : "0");
        Parameter("message_id", (isEvent && alert.UseErrorNumber ? alert.MessageId : 0).ToString(CultureInfo.InvariantCulture));
        Parameter("severity", (isEvent && !alert.UseErrorNumber ? alert.Severity : 0).ToString(CultureInfo.InvariantCulture));
        Parameter("delay_between_responses", alert.DelayBetweenResponses.ToString(CultureInfo.InvariantCulture));
        Parameter("include_event_description_in", alert.IncludeEventDescriptionIn.ToString(CultureInfo.InvariantCulture));
        if (alert.NotificationMessage.Length > 0 || clearing)
            Parameter("notification_message", Literal(alert.NotificationMessage));

        // sp_update_alert treats an empty string as "clear" for the database, keyword and condition.
        if (isEvent && alert.DatabaseName is { Length: > 0 } database)
            Parameter("database_name", Literal(database));
        else if (clearing)
            Parameter("database_name", "N''");
        if (isEvent && alert.MessageText.Length > 0)
            Parameter("event_description_keyword", Literal(alert.MessageText));
        else if (clearing)
            Parameter("event_description_keyword", "N''");
        if (!isEvent)
            Parameter("performance_condition", Literal(alert.PerformanceCondition));
        else if (clearing)
            Parameter("performance_condition", "N''");

        if (jobIdExpression is not null)
            Parameter("job_id", jobIdExpression);
        else if (alert.JobName is { Length: > 0 } job)
            Parameter("job_name", Literal(job));
        else if (clearing)
            Parameter("job_id", "'00000000-0000-0000-0000-000000000000'");

        void Parameter(string name, string value) => script.Append(",\n    @").Append(name).Append(" = ").Append(value);
    }

    private static string Literal(string value) => "N'" + value.Replace("'", "''", StringComparison.Ordinal) + "'";
}
