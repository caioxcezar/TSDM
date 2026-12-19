using System.Globalization;
using System.Text;

namespace Tsdm.Core;

/// <summary>One row of the Operators folder (P2-013 §4): <c>msdb.dbo.sysoperators</c> name and enabled flag.</summary>
public sealed record AgentOperatorCatalogEntry(string Name, bool IsEnabled);

/// <summary><c>pager_days</c> bits as stored by <c>sp_add_operator</c>.</summary>
[Flags]
public enum AgentPagerDays
{
    None = 0,
    Sunday = 1,
    Monday = 2,
    Tuesday = 4,
    Wednesday = 8,
    Thursday = 16,
    Friday = 32,
    Saturday = 64
}

/// <summary>One row of the Notifications page: an alert or a job and whether it e-mails or pages the operator.</summary>
public sealed record AgentOperatorNotification(string Name, bool Email, bool Pager)
{
    public int Method => (Email ? 1 : 0) | (Pager ? 2 : 0);
}

/// <summary>Everything the Operator Properties pages edit (P2-013 Operator Properties). Job notifications are
/// read-only here: a job chooses its operators on its own Notifications page.</summary>
public sealed record AgentOperatorDefinition
{
    public static readonly TimeSpan DefaultWorkdayBegin = new(8, 0, 0);
    public static readonly TimeSpan DefaultWorkdayEnd = new(18, 0, 0);

    public string Name { get; init; } = string.Empty;
    public bool Enabled { get; init; } = true;
    public string EmailAddress { get; init; } = string.Empty;
    public string PagerAddress { get; init; } = string.Empty;
    public AgentPagerDays PagerDays { get; init; }
    public TimeSpan WeekdayBegin { get; init; } = DefaultWorkdayBegin;
    public TimeSpan WeekdayEnd { get; init; } = DefaultWorkdayEnd;
    public TimeSpan SaturdayBegin { get; init; } = DefaultWorkdayBegin;
    public TimeSpan SaturdayEnd { get; init; } = DefaultWorkdayEnd;
    public TimeSpan SundayBegin { get; init; } = DefaultWorkdayBegin;
    public TimeSpan SundayEnd { get; init; } = DefaultWorkdayEnd;

    /// <summary>Alerts that notify the operator; an alert with neither box checked has no notification.</summary>
    public IReadOnlyList<AgentOperatorNotification> AlertNotifications { get; init; } = [];

    /// <summary>Jobs that e-mail or page the operator (shown, not edited).</summary>
    public IReadOnlyList<AgentOperatorNotification> JobNotifications { get; init; } = [];

    public IReadOnlyList<AgentOperatorNotification> ActiveAlertNotifications => AlertNotifications
        .Where(notification => notification.Method != 0)
        .DistinctBy(notification => notification.Name, StringComparer.OrdinalIgnoreCase)
        .ToArray();

    public bool Equals(AgentOperatorDefinition? other) =>
        other is not null &&
        string.Equals(Name, other.Name, StringComparison.Ordinal) && Enabled == other.Enabled &&
        string.Equals(EmailAddress, other.EmailAddress, StringComparison.Ordinal) &&
        string.Equals(PagerAddress, other.PagerAddress, StringComparison.Ordinal) &&
        PagerDays == other.PagerDays &&
        WeekdayBegin == other.WeekdayBegin && WeekdayEnd == other.WeekdayEnd &&
        SaturdayBegin == other.SaturdayBegin && SaturdayEnd == other.SaturdayEnd &&
        SundayBegin == other.SundayBegin && SundayEnd == other.SundayEnd &&
        ActiveAlertNotifications.SequenceEqual(other.ActiveAlertNotifications);

    public override int GetHashCode() => HashCode.Combine(Name, Enabled, EmailAddress, PagerAddress, PagerDays);
}

/// <summary>Opens on a dedicated connection for the Operator Properties dialog (P2-013 §9).</summary>
public interface IAgentOperatorSession : IAsyncDisposable
{
    /// <summary>Names of every alert, for the Notifications page.</summary>
    Task<IReadOnlyList<string>> LoadAlertNamesAsync(CancellationToken cancellationToken = default);

    /// <summary>Reads the operator with its alert and job notifications, or null when it no longer exists.</summary>
    Task<AgentOperatorDefinition?> LoadOperatorAsync(string name, CancellationToken cancellationToken = default);

    Task ExecuteAsync(string script, CancellationToken cancellationToken = default);
}

/// <summary>Operator node helpers, validation and the <c>sp_add_operator</c> / <c>sp_update_operator</c> /
/// <c>sp_*_notification</c> script (P2-013 Operator Properties, §9).</summary>
public static class AgentOperators
{
    public static ObjectExplorerNodeDescriptor CreateNode(AgentOperatorCatalogEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentException.ThrowIfNullOrWhiteSpace(entry.Name);
        return new($"Operator:{entry.Name}", entry.Name,
            entry.IsEnabled ? ObjectExplorerNodeKind.AgentOperator : ObjectExplorerNodeKind.DisabledAgentOperator,
            ObjectName: entry.Name);
    }

    /// <summary>Operator nodes ordered A–Z by name, case-insensitive (OE-002 §5).</summary>
    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateNodes(IEnumerable<AgentOperatorCatalogEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        return entries.Select(CreateNode).OrderBy(node => node.Text, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public static bool IsOperator(ObjectExplorerNode? node) =>
        node is { Kind: ObjectExplorerNodeKind.AgentOperator or ObjectExplorerNodeKind.DisabledAgentOperator, ObjectName.Length: > 0 } &&
        node.Parent?.FolderKind == ObjectExplorerFolderKind.AgentOperators;

    /// <summary>Converts the <c>HHMMSS</c> integer <c>sysoperators</c> stores.</summary>
    public static TimeSpan FromAgentTime(int value) =>
        value is >= 0 and <= 235959 ? new TimeSpan(value / 10000, value / 100 % 100, value % 100) : TimeSpan.Zero;

    public static int ToAgentTime(TimeSpan value) => value.Hours * 10000 + value.Minutes * 100 + value.Seconds;

    /// <summary>Returns the resource key of the first problem the General page must fix, or null.</summary>
    public static string? Validate(AgentOperatorDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        if (string.IsNullOrWhiteSpace(definition.Name))
            return "AgentOperatorNameRequired";
        if (definition.Name.Length > 128)
            return "AgentOperatorNameTooLong";
        if (definition.EmailAddress.Length > 100 || definition.PagerAddress.Length > 100)
            return "AgentOperatorAddressTooLong";
        return null;
    }

    /// <summary>Builds the T-SQL that creates (<paramref name="original"/> null) or updates the operator and
    /// brings its alert notifications in line with the Notifications page. Empty when nothing changed.</summary>
    public static string BuildScript(AgentOperatorDefinition? original, AgentOperatorDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        var script = new StringBuilder();
        if (original is null)
        {
            script.Append("EXEC msdb.dbo.sp_add_operator @name = ").Append(Literal(definition.Name));
            AppendSettings(script, definition, clearing: false);
            script.AppendLine(";");
        }
        else if (!(original with { AlertNotifications = [] }).Equals(definition with { AlertNotifications = [] }))
        {
            script.Append("EXEC msdb.dbo.sp_update_operator @name = ").Append(Literal(original.Name));
            if (!string.Equals(original.Name, definition.Name, StringComparison.Ordinal))
                script.Append(",\n    @new_name = ").Append(Literal(definition.Name));
            AppendSettings(script, definition, clearing: true);
            script.AppendLine(";");
        }

        var before = (original?.ActiveAlertNotifications ?? [])
            .ToDictionary(notification => notification.Name, StringComparer.OrdinalIgnoreCase);
        var after = definition.ActiveAlertNotifications.ToDictionary(notification => notification.Name, StringComparer.OrdinalIgnoreCase);
        var operatorName = Literal(definition.Name);
        foreach (var removed in before.Values.Where(notification => !after.ContainsKey(notification.Name)))
        {
            script.Append("EXEC msdb.dbo.sp_delete_notification @alert_name = ").Append(Literal(removed.Name))
                .Append(", @operator_name = ").Append(operatorName).AppendLine(";");
        }
        foreach (var notification in definition.ActiveAlertNotifications)
        {
            if (before.TryGetValue(notification.Name, out var existing))
            {
                if (existing.Method == notification.Method)
                    continue;
                script.Append("EXEC msdb.dbo.sp_update_notification @alert_name = ");
            }
            else
            {
                script.Append("EXEC msdb.dbo.sp_add_notification @alert_name = ");
            }
            script.Append(Literal(notification.Name)).Append(", @operator_name = ").Append(operatorName)
                .Append(", @notification_method = ").Append(notification.Method.ToString(CultureInfo.InvariantCulture)).AppendLine(";");
        }
        return script.ToString();
    }

    private static void AppendSettings(StringBuilder script, AgentOperatorDefinition definition, bool clearing)
    {
        Parameter("enabled", definition.Enabled ? "1" : "0");
        // sp_update_operator turns N'' into NULL, which clears the address.
        if (definition.EmailAddress.Length > 0 || clearing)
            Parameter("email_address", Literal(definition.EmailAddress));
        if (definition.PagerAddress.Length > 0 || clearing)
            Parameter("pager_address", Literal(definition.PagerAddress));
        Parameter("weekday_pager_start_time", Time(definition.WeekdayBegin));
        Parameter("weekday_pager_end_time", Time(definition.WeekdayEnd));
        Parameter("saturday_pager_start_time", Time(definition.SaturdayBegin));
        Parameter("saturday_pager_end_time", Time(definition.SaturdayEnd));
        Parameter("sunday_pager_start_time", Time(definition.SundayBegin));
        Parameter("sunday_pager_end_time", Time(definition.SundayEnd));
        Parameter("pager_days", ((int)definition.PagerDays).ToString(CultureInfo.InvariantCulture));

        void Parameter(string name, string value) => script.Append(",\n    @").Append(name).Append(" = ").Append(value);
        static string Time(TimeSpan value) => ToAgentTime(value).ToString(CultureInfo.InvariantCulture);
    }

    private static string Literal(string value) => "N'" + value.Replace("'", "''", StringComparison.Ordinal) + "'";
}
