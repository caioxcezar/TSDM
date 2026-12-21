using System.Globalization;
using System.Text;

namespace Tsdm.Core;

/// <summary>One row returned by <c>EXEC master.sys.xp_readerrorlog &lt;archive&gt;, 2;</c> (P2-013 §4, §9).
/// <see cref="ErrorLevel"/> is 1 = Error, 2 = Warning, 3 = Information.</summary>
public sealed record AgentErrorLogEntry(
    DateTime LogDate,
    int ErrorLevel,
    string Text,
    int ArchiveNumber = 0);

/// <summary>Units offered by the History page's one-time purge control (P2-013 §4).</summary>
public enum AgentHistoryRetentionUnit
{
    Days,
    Weeks,
    Months
}

/// <summary>Server catalog choices shown on SQL Server Agent Properties (P2-013 §4).</summary>
public sealed record AgentPropertiesCatalog(
    string ServiceState,
    IReadOnlyList<string> MailProfiles,
    IReadOnlyList<string> Operators)
{
    public static AgentPropertiesCatalog Empty { get; } = new(string.Empty, [], []);
}

/// <summary>Editable SQL Server Agent service properties across General, Advanced, Alert System, Job System,
/// Connection and History pages (P2-013 §4, §9).</summary>
public sealed record AgentPropertiesDefinition
{
    // General
    public bool AutoRestartSqlServer { get; init; }
    public bool AutoRestartAgent { get; init; }
    public string ErrorLogFile { get; init; } = string.Empty;
    public int ErrorLoggingLevel { get; init; } = AgentProperties.DefaultErrorLoggingLevel;
    public bool WriteOemErrorLog { get; init; }

    // Advanced
    public bool ForwardEvents { get; init; }
    public string ForwardingServer { get; init; } = string.Empty;
    public bool ForwardAllEvents { get; init; }
    public int ForwardingSeverity { get; init; } = AgentProperties.DefaultForwardingSeverity;
    public bool DefineIdleCpuCondition { get; init; }
    public int IdleCpuPercent { get; init; } = AgentProperties.DefaultIdleCpuPercent;
    public int IdleCpuDuration { get; init; } = AgentProperties.DefaultIdleCpuDuration;

    // Alert System
    public bool EnableMailProfile { get; init; }
    public string MailSystem { get; init; } = AgentProperties.DatabaseMailSystem;
    public string MailProfile { get; init; } = string.Empty;
    public string PagerToPrefix { get; init; } = string.Empty;
    public string PagerToSuffix { get; init; } = string.Empty;
    public string PagerCcPrefix { get; init; } = string.Empty;
    public string PagerCcSuffix { get; init; } = string.Empty;
    public string PagerSubjectPrefix { get; init; } = string.Empty;
    public string PagerSubjectSuffix { get; init; } = string.Empty;
    public bool IncludeBodyInEmail { get; init; } = true;
    public bool EnableFailSafeOperator { get; init; }
    public string FailSafeOperator { get; init; } = string.Empty;
    public bool FailSafeNotifyEmail { get; init; }
    public bool FailSafeNotifyPager { get; init; }
    public bool ReplaceTokensForAlerts { get; init; }

    // Job System
    public int ShutdownTimeoutSeconds { get; init; } = AgentProperties.DefaultShutdownTimeoutSeconds;

    // Connection
    public string LocalHostServerAlias { get; init; } = string.Empty;
    public bool UseSqlServerAuthentication { get; init; }
    public string SqlLogin { get; init; } = string.Empty;
    public string SqlPassword { get; init; } = string.Empty;

    // History
    public bool LimitJobHistoryLogSize { get; init; } = true;
    public int MaxJobHistoryLogRows { get; init; } = AgentProperties.DefaultMaxJobHistoryLogRows;
    public int MaxJobHistoryRowsPerJob { get; init; } = AgentProperties.DefaultMaxJobHistoryRowsPerJob;
    public bool RemoveAgentHistory { get; init; }
    public int RemoveHistoryOlderThan { get; init; } = AgentProperties.DefaultRemoveHistoryOlderThan;
    public AgentHistoryRetentionUnit RemoveHistoryUnit { get; init; } = AgentHistoryRetentionUnit.Weeks;

    /// <summary>True when bit 4 (Information / execution trace messages) is set in <see cref="ErrorLoggingLevel"/>.</summary>
    public bool IncludeExecutionTraceMessages => (ErrorLoggingLevel & AgentProperties.ErrorLogLevelInformation) != 0;
}

/// <summary>Dedicated connection for SQL Server Agent Properties and Configure SQL Server Agent Error Logs
/// (P2-013 §4, §6, §9).</summary>
public interface IAgentPropertiesSession : IAsyncDisposable
{
    Task<AgentPropertiesCatalog> LoadCatalogAsync(CancellationToken cancellationToken = default);
    Task<AgentPropertiesDefinition> LoadPropertiesAsync(CancellationToken cancellationToken = default);
    Task ExecuteAsync(string script, CancellationToken cancellationToken = default);
}

/// <summary>SQL Server Agent Properties rules, error log helpers, validation and T-SQL script builder
/// (P2-013 §4, §6, §9).</summary>
public static class AgentProperties
{
    public const int ErrorLogLevelErrors = 1;
    public const int ErrorLogLevelWarnings = 2;
    public const int ErrorLogLevelInformation = 4;
    public const int DefaultErrorLoggingLevel = ErrorLogLevelErrors | ErrorLogLevelWarnings;
    public const int DefaultForwardingSeverity = 10;
    public const int DefaultIdleCpuPercent = 10;
    public const int DefaultIdleCpuDuration = 600;
    public const int DefaultShutdownTimeoutSeconds = 15;
    public const int DefaultMaxJobHistoryLogRows = 1000;
    public const int DefaultMaxJobHistoryRowsPerJob = 100;
    public const int DefaultRemoveHistoryOlderThan = 4;
    public const string DatabaseMailSystem = "Database Mail";
    public const string PagerAddressToken = "<#A#>";

    public static IReadOnlyList<int> ForwardingSeverities { get; } = Enumerable.Range(1, 25).ToArray();

    /// <summary>True when <paramref name="node"/> is an Agent error log leaf under <c>SQL Server Agent ▸ Error Logs</c>.</summary>
    public static bool IsAgentErrorLog(ObjectExplorerNode? node) =>
        node?.Kind == ObjectExplorerNodeKind.AgentErrorLog;

    /// <summary>Returns the archive number <c>xp_readerrorlog &lt;n&gt;, 2</c> expects (0 = Current).</summary>
    public static int? GetErrorLogArchiveNumber(ObjectExplorerNode? node) =>
        node?.Kind == ObjectExplorerNodeKind.AgentErrorLog ? node.ObjectId ?? 0 : null;

    /// <summary>Builds <c>Current</c> and <c>Archive #n</c> descriptors for <c>SQL Server Agent ▸ Error Logs</c>.
    /// On SQL Server for Linux, <c>xp_enumerrorlogs 2</c> omits archive 0 (<c>sqlagent.out</c>) even though
    /// <c>xp_readerrorlog 0, 2</c> reads it, so archive 0 is always included.</summary>
    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateErrorLogNodes(IEnumerable<int> archiveNumbers)
    {
        ArgumentNullException.ThrowIfNull(archiveNumbers);
        var normalized = NormalizeArchiveNumbers(archiveNumbers);
        return normalized.Select(CreateErrorLogNode).ToArray();
    }

    /// <summary>Returns distinct non-negative archive numbers sorted ascending, always including 0 (Current).</summary>
    public static IReadOnlyList<int> NormalizeArchiveNumbers(IEnumerable<int> archiveNumbers)
    {
        ArgumentNullException.ThrowIfNull(archiveNumbers);
        var numbers = new SortedSet<int> { 0 };
        foreach (var number in archiveNumbers)
        {
            if (number >= 0)
                numbers.Add(number);
        }
        return numbers.ToArray();
    }

    private static ObjectExplorerNodeDescriptor CreateErrorLogNode(int archiveNumber)
    {
        var number = archiveNumber.ToString(CultureInfo.InvariantCulture);
        var key = $"AgentErrorLog:{number}";
        return archiveNumber == 0
            ? new(key, "Current", ObjectExplorerNodeKind.AgentErrorLog,
                LabelKey: "ObjectExplorerCurrentErrorLog", ObjectId: archiveNumber)
            : new(key, $"Archive #{number}", ObjectExplorerNodeKind.AgentErrorLog,
                LabelKey: "ObjectExplorerArchivedErrorLog", ObjectId: archiveNumber,
                LabelFormatArgument: number, DefaultLabelFormat: "Archive #{0}");
    }

    /// <summary>Resource key for <see cref="AgentErrorLogEntry.ErrorLevel"/> (1 = Error, 2 = Warning, 3 = Information).</summary>
    public static string ErrorLevelKey(int errorLevel) => errorLevel switch
    {
        1 => "AgentErrorLogLevelError",
        2 => "AgentErrorLogLevelWarning",
        _ => "AgentErrorLogLevelInformation"
    };

    /// <summary>Toggles bit 4 (Information / execution trace messages) while keeping Errors and Warnings intact.</summary>
    public static int WithExecutionTraceMessages(int currentLevel, bool includeTrace)
    {
        var baseLevel = currentLevel <= 0 ? DefaultErrorLoggingLevel : currentLevel;
        return includeTrace
            ? baseLevel | ErrorLogLevelInformation
            : (baseLevel & ~ErrorLogLevelInformation) is var cleared && cleared > 0
                ? cleared
                : DefaultErrorLoggingLevel;
    }

    /// <summary>Splits a SQL Server Agent pager template (<c>prefix&lt;#A#&gt;suffix</c>) into prefix and suffix.</summary>
    public static (string Prefix, string Suffix) ParsePagerTemplate(string? template)
    {
        if (string.IsNullOrEmpty(template))
            return (string.Empty, string.Empty);
        var index = template.IndexOf(PagerAddressToken, StringComparison.Ordinal);
        return index < 0
            ? (template, string.Empty)
            : (template[..index], template[(index + PagerAddressToken.Length)..]);
    }

    /// <summary>Combines prefix and suffix into SQL Server Agent's <c>prefix&lt;#A#&gt;suffix</c> template format,
    /// or empty string when both are empty.</summary>
    public static string FormatPagerTemplate(string? prefix, string? suffix)
    {
        var left = prefix ?? string.Empty;
        var right = suffix ?? string.Empty;
        return left.Length == 0 && right.Length == 0
            ? string.Empty
            : string.Concat(left, PagerAddressToken, right);
    }

    /// <summary>Computes the cutoff timestamp for <c>sp_purge_jobhistory @oldest_date</c>.</summary>
    public static DateTime ComputePurgeCutoff(DateTime now, int amount, AgentHistoryRetentionUnit unit) => unit switch
    {
        AgentHistoryRetentionUnit.Days => now.AddDays(-amount),
        AgentHistoryRetentionUnit.Weeks => now.AddDays(-7 * amount),
        AgentHistoryRetentionUnit.Months => now.AddMonths(-amount),
        _ => now.AddDays(-7 * amount)
    };

    /// <summary>Validates all six SQL Server Agent Properties pages; returns a resource key on failure or null.</summary>
    public static string? Validate(AgentPropertiesDefinition edited)
    {
        ArgumentNullException.ThrowIfNull(edited);
        if (edited.ForwardEvents && string.IsNullOrWhiteSpace(edited.ForwardingServer))
            return "AgentPropertiesValidationForwardingServer";
        if (edited.ForwardEvents && (edited.ForwardingSeverity < 1 || edited.ForwardingSeverity > 25))
            return "AgentPropertiesValidationForwardingSeverity";
        if (edited.DefineIdleCpuCondition && (edited.IdleCpuPercent < 10 || edited.IdleCpuPercent > 100))
            return "AgentPropertiesValidationIdleCpuPercent";
        if (edited.DefineIdleCpuCondition && (edited.IdleCpuDuration < 20 || edited.IdleCpuDuration > 86400))
            return "AgentPropertiesValidationIdleCpuDuration";
        if (edited.EnableFailSafeOperator && string.IsNullOrWhiteSpace(edited.FailSafeOperator))
            return "AgentPropertiesValidationFailSafeOperator";
        if (edited.EnableFailSafeOperator && !edited.FailSafeNotifyEmail && !edited.FailSafeNotifyPager)
            return "AgentPropertiesValidationFailSafeMethod";
        if (edited.ShutdownTimeoutSeconds < 5 || edited.ShutdownTimeoutSeconds > 600)
            return "AgentPropertiesValidationShutdownTimeout";
        if (edited.UseSqlServerAuthentication && string.IsNullOrWhiteSpace(edited.SqlLogin))
            return "AgentPropertiesValidationSqlLogin";
        if (edited.LimitJobHistoryLogSize &&
            (edited.MaxJobHistoryLogRows < 1 || edited.MaxJobHistoryRowsPerJob < 1 ||
             edited.MaxJobHistoryRowsPerJob > edited.MaxJobHistoryLogRows))
            return "AgentPropertiesValidationHistoryRows";
        if (edited.RemoveAgentHistory && edited.RemoveHistoryOlderThan < 1)
            return "AgentPropertiesValidationRemoveHistory";
        return null;
    }

    /// <summary>Validates the Configure SQL Server Agent Error Logs dialog; returns a resource key on failure or null.</summary>
    public static string? ValidateErrorLogConfig(string errorLogFile, int errorLoggingLevel)
    {
        if (string.IsNullOrWhiteSpace(errorLogFile))
            return "AgentErrorLogConfigValidationFile";
        if ((errorLoggingLevel & (ErrorLogLevelErrors | ErrorLogLevelWarnings | ErrorLogLevelInformation)) == 0)
            return "AgentErrorLogConfigValidationLevel";
        return null;
    }

    /// <summary>True when any persisted property differs or the one-time history purge is requested.</summary>
    public static bool HasChanges(AgentPropertiesDefinition original, AgentPropertiesDefinition edited)
    {
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(edited);
        return !original.Equals(edited) || edited.RemoveAgentHistory;
    }

    /// <summary>Builds the transactional T-SQL script applying the changed properties across
    /// <c>sp_set_sqlagent_properties</c>, <c>sp_MSsetalertinfo</c> and optional <c>sp_purge_jobhistory</c>.</summary>
    public static string BuildScript(
        AgentPropertiesDefinition original,
        AgentPropertiesDefinition edited,
        DateTime? now = null)
    {
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(edited);

        var statements = new List<string>();
        var agentParams = BuildAgentPropertyParameters(original, edited);
        if (agentParams.Count > 0)
        {
            if (edited.UseSqlServerAuthentication && !string.IsNullOrEmpty(edited.SqlPassword))
                statements.Add($"DECLARE @host_login_password varbinary(512) = CONVERT(varbinary(512), {Quote(edited.SqlPassword)});");
            statements.Add($"EXEC msdb.dbo.sp_set_sqlagent_properties\n    {string.Join(",\n    ", agentParams)};");
        }

        var alertParams = BuildAlertInfoParameters(original, edited);
        if (alertParams.Count > 0)
            statements.Add($"EXEC msdb.dbo.sp_MSsetalertinfo\n    {string.Join(",\n    ", alertParams)};");

        if (edited.RemoveAgentHistory)
        {
            var cutoff = ComputePurgeCutoff(now ?? DateTime.Now, edited.RemoveHistoryOlderThan, edited.RemoveHistoryUnit);
            statements.Add(string.Create(CultureInfo.InvariantCulture,
                $"EXEC msdb.dbo.sp_purge_jobhistory @oldest_date = N'{cutoff:yyyy-MM-ddTHH:mm:ss}';"));
        }

        if (statements.Count == 0)
            return string.Empty;

        var script = new StringBuilder();
        foreach (var statement in statements)
            script.AppendLine(statement);
        return script.ToString();
    }

    /// <summary>Builds the script for Configure SQL Server Agent Error Logs (file path, logging level, OEM flag).</summary>
    public static string BuildErrorLogConfigScript(AgentPropertiesDefinition original, AgentPropertiesDefinition edited)
    {
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(edited);
        var projected = original with
        {
            ErrorLogFile = edited.ErrorLogFile,
            ErrorLoggingLevel = edited.ErrorLoggingLevel,
            WriteOemErrorLog = edited.WriteOemErrorLog
        };
        return BuildScript(original, projected);
    }

    private static List<string> BuildAgentPropertyParameters(AgentPropertiesDefinition original, AgentPropertiesDefinition edited)
    {
        var parameters = new List<string>();

        if (original.AutoRestartSqlServer != edited.AutoRestartSqlServer)
            parameters.Add($"@sqlserver_restart = {(edited.AutoRestartSqlServer ? 1 : 0)}");
        if (original.AutoRestartAgent != edited.AutoRestartAgent)
            parameters.Add($"@monitor_autostart = {(edited.AutoRestartAgent ? 1 : 0)}");
        if (!string.Equals(original.ErrorLogFile, edited.ErrorLogFile, StringComparison.Ordinal))
            parameters.Add($"@errorlog_file = {Quote(edited.ErrorLogFile.Trim())}");
        if (original.ErrorLoggingLevel != edited.ErrorLoggingLevel)
            parameters.Add(string.Create(CultureInfo.InvariantCulture, $"@errorlogging_level = {edited.ErrorLoggingLevel}"));
        if (original.WriteOemErrorLog != edited.WriteOemErrorLog)
            parameters.Add($"@oem_errorlog = {(edited.WriteOemErrorLog ? 1 : 0)}");

        if (original.DefineIdleCpuCondition != edited.DefineIdleCpuCondition)
            parameters.Add($"@cpu_poller_enabled = {(edited.DefineIdleCpuCondition ? 1 : 0)}");
        if (edited.DefineIdleCpuCondition && original.IdleCpuPercent != edited.IdleCpuPercent)
            parameters.Add(string.Create(CultureInfo.InvariantCulture, $"@idle_cpu_percent = {edited.IdleCpuPercent}"));
        if (edited.DefineIdleCpuCondition && original.IdleCpuDuration != edited.IdleCpuDuration)
            parameters.Add(string.Create(CultureInfo.InvariantCulture, $"@idle_cpu_duration = {edited.IdleCpuDuration}"));

        if (original.EnableMailProfile != edited.EnableMailProfile)
            parameters.Add($"@use_databasemail = {(edited.EnableMailProfile ? 1 : 0)}");
        if (edited.EnableMailProfile && !string.Equals(original.MailProfile, edited.MailProfile, StringComparison.Ordinal))
            parameters.Add($"@databasemail_profile = {Quote(edited.MailProfile.Trim())}");
        else if (!edited.EnableMailProfile && original.EnableMailProfile)
            parameters.Add("@databasemail_profile = N''");

        if (original.ReplaceTokensForAlerts != edited.ReplaceTokensForAlerts)
            parameters.Add($"@alert_replace_runtime_tokens = {(edited.ReplaceTokensForAlerts ? 1 : 0)}");

        if (original.ShutdownTimeoutSeconds != edited.ShutdownTimeoutSeconds)
            parameters.Add(string.Create(CultureInfo.InvariantCulture, $"@job_shutdown_timeout = {edited.ShutdownTimeoutSeconds}"));

        if (!string.Equals(original.LocalHostServerAlias, edited.LocalHostServerAlias, StringComparison.Ordinal))
            parameters.Add($"@local_host_server = {Quote(edited.LocalHostServerAlias.Trim())}");
        if (original.UseSqlServerAuthentication != edited.UseSqlServerAuthentication)
            parameters.Add($"@regular_connections = {(edited.UseSqlServerAuthentication ? 1 : 0)}");
        if (edited.UseSqlServerAuthentication && !string.Equals(original.SqlLogin, edited.SqlLogin, StringComparison.Ordinal))
            parameters.Add($"@host_login_name = {Quote(edited.SqlLogin.Trim())}");
        if (edited.UseSqlServerAuthentication && !string.IsNullOrEmpty(edited.SqlPassword))
            parameters.Add("@host_login_password = @host_login_password");

        var originalMaxRows = original.LimitJobHistoryLogSize ? original.MaxJobHistoryLogRows : -1;
        var editedMaxRows = edited.LimitJobHistoryLogSize ? edited.MaxJobHistoryLogRows : -1;
        var originalMaxPerJob = original.LimitJobHistoryLogSize ? original.MaxJobHistoryRowsPerJob : -1;
        var editedMaxPerJob = edited.LimitJobHistoryLogSize ? edited.MaxJobHistoryRowsPerJob : -1;
        if (originalMaxRows != editedMaxRows)
            parameters.Add(string.Create(CultureInfo.InvariantCulture, $"@jobhistory_max_rows = {editedMaxRows}"));
        if (originalMaxPerJob != editedMaxPerJob)
            parameters.Add(string.Create(CultureInfo.InvariantCulture, $"@jobhistory_max_rows_per_job = {editedMaxPerJob}"));

        return parameters;
    }

    private static List<string> BuildAlertInfoParameters(AgentPropertiesDefinition original, AgentPropertiesDefinition edited)
    {
        var parameters = new List<string>();

        var originalForwardServer = original.ForwardEvents ? original.ForwardingServer.Trim() : string.Empty;
        var editedForwardServer = edited.ForwardEvents ? edited.ForwardingServer.Trim() : string.Empty;
        if (!string.Equals(originalForwardServer, editedForwardServer, StringComparison.Ordinal))
            parameters.Add($"@forwardingserver = {Quote(editedForwardServer)}");
        if (edited.ForwardEvents && (original.ForwardEvents != edited.ForwardEvents || original.ForwardAllEvents != edited.ForwardAllEvents))
            parameters.Add($"@forwardalways = {(edited.ForwardAllEvents ? 1 : 0)}");
        if (edited.ForwardEvents && (original.ForwardEvents != edited.ForwardEvents || original.ForwardingSeverity != edited.ForwardingSeverity))
            parameters.Add(string.Create(CultureInfo.InvariantCulture, $"@forwardingseverity = {edited.ForwardingSeverity}"));

        var originalTo = FormatPagerTemplate(original.PagerToPrefix, original.PagerToSuffix);
        var editedTo = FormatPagerTemplate(edited.PagerToPrefix, edited.PagerToSuffix);
        if (!string.Equals(originalTo, editedTo, StringComparison.Ordinal))
            parameters.Add($"@pagertotemplate = {Quote(editedTo)}");

        var originalCc = FormatPagerTemplate(original.PagerCcPrefix, original.PagerCcSuffix);
        var editedCc = FormatPagerTemplate(edited.PagerCcPrefix, edited.PagerCcSuffix);
        if (!string.Equals(originalCc, editedCc, StringComparison.Ordinal))
            parameters.Add($"@pagercctemplate = {Quote(editedCc)}");

        var originalSubject = FormatPagerTemplate(original.PagerSubjectPrefix, original.PagerSubjectSuffix);
        var editedSubject = FormatPagerTemplate(edited.PagerSubjectPrefix, edited.PagerSubjectSuffix);
        if (!string.Equals(originalSubject, editedSubject, StringComparison.Ordinal))
            parameters.Add($"@pagersubjecttemplate = {Quote(editedSubject)}");

        if (original.IncludeBodyInEmail != edited.IncludeBodyInEmail)
            parameters.Add($"@pagersendsubjectonly = {(edited.IncludeBodyInEmail ? 0 : 1)}");

        var originalFailSafe = original.EnableFailSafeOperator ? original.FailSafeOperator.Trim() : string.Empty;
        var editedFailSafe = edited.EnableFailSafeOperator ? edited.FailSafeOperator.Trim() : string.Empty;
        var originalMethod = original.EnableFailSafeOperator
            ? (original.FailSafeNotifyEmail ? 1 : 0) | (original.FailSafeNotifyPager ? 2 : 0)
            : 0;
        var editedMethod = edited.EnableFailSafeOperator
            ? (edited.FailSafeNotifyEmail ? 1 : 0) | (edited.FailSafeNotifyPager ? 2 : 0)
            : 0;
        if (!string.Equals(originalFailSafe, editedFailSafe, StringComparison.Ordinal))
            parameters.Add($"@failsafeoperator = {Quote(editedFailSafe)}");
        if (originalMethod != editedMethod)
            parameters.Add(string.Create(CultureInfo.InvariantCulture, $"@notificationmethod = {editedMethod}"));

        return parameters;
    }

    private static string Quote(string value) => $"N'{value.Replace("'", "''", StringComparison.Ordinal)}'";
}
