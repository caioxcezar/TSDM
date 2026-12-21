using System.Globalization;
using Microsoft.Data.SqlClient;
using Tsdm.Core;

namespace Tsdm.Data;

/// <summary>SQL Server Agent Properties connection (P2-013 §4, §9): reads <c>sp_get_sqlagent_properties</c>,
/// <c>sp_MSgetalertinfo</c>, Database Mail registry settings, <c>sysoperators</c>, <c>sysmail_profile</c> and
/// <c>sys.dm_server_services</c>, and saves through <see cref="AgentProperties.BuildScript"/>.</summary>
public sealed class SqlAgentPropertiesSession(SqlConnection connection) : IAgentPropertiesSession
{
    internal const string GetAgentPropertiesSql = "EXEC msdb.dbo.sp_get_sqlagent_properties;";
    internal const string GetAlertInfoSql = "EXEC msdb.dbo.sp_MSgetalertinfo;";
    internal const string GetDatabaseMailSql = """
        DECLARE @use_dbmail int = 0;
        DECLARE @dbmail_profile sysname = NULL;
        EXEC master.dbo.xp_instance_regread
            N'HKEY_LOCAL_MACHINE',
            N'SOFTWARE\Microsoft\MSSQLServer\SQLServerAgent',
            N'UseDatabaseMail',
            @use_dbmail OUTPUT;
        EXEC master.dbo.xp_instance_regread
            N'HKEY_LOCAL_MACHINE',
            N'SOFTWARE\Microsoft\MSSQLServer\SQLServerAgent',
            N'DatabaseMailProfile',
            @dbmail_profile OUTPUT;
        SELECT ISNULL(@use_dbmail, 0) AS use_dbmail, ISNULL(@dbmail_profile, N'') AS dbmail_profile;
        """;

    internal const string ServiceStateSql = """
        SELECT TOP 1 status_desc
        FROM sys.dm_server_services
        WHERE servicename LIKE N'SQL Server Agent%';
        """;

    internal const string MailProfilesSql = "SELECT name FROM msdb.dbo.sysmail_profile ORDER BY name;";
    internal const string OperatorsSql = "SELECT name FROM msdb.dbo.sysoperators ORDER BY name;";

    private readonly SqlConnection _connection = connection ?? throw new ArgumentNullException(nameof(connection));

    public async Task<AgentPropertiesCatalog> LoadCatalogAsync(CancellationToken cancellationToken = default)
    {
        var serviceState = await TryReadScalarStringAsync(ServiceStateSql, cancellationToken).ConfigureAwait(false);
        var mailProfiles = await TryReadStringListAsync(MailProfilesSql, cancellationToken).ConfigureAwait(false);
        var operators = await TryReadStringListAsync(OperatorsSql, cancellationToken).ConfigureAwait(false);
        return new AgentPropertiesCatalog(serviceState, mailProfiles, operators);
    }

    public async Task<AgentPropertiesDefinition> LoadPropertiesAsync(CancellationToken cancellationToken = default)
    {
        var props = new AgentPropertiesDefinition();

        await using (var command = _connection.CreateCommand())
        {
            command.CommandText = GetAgentPropertiesSql;
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            if (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                var maxRows = ReadInt(reader, "jobhistory_max_rows", AgentProperties.DefaultMaxJobHistoryLogRows);
                var maxPerJob = ReadInt(reader, "jobhistory_max_rows_per_job", AgentProperties.DefaultMaxJobHistoryRowsPerJob);
                var emailProfile = ReadString(reader, "email_profile");
                props = props with
                {
                    AutoRestartSqlServer = ReadInt(reader, "sqlserver_restart", 0) != 0,
                    AutoRestartAgent = ReadInt(reader, "monitor_autostart", 0) != 0,
                    ErrorLogFile = ReadString(reader, "errorlog_file"),
                    ErrorLoggingLevel = ReadInt(reader, "errorlogging_level", AgentProperties.DefaultErrorLoggingLevel),
                    WriteOemErrorLog = ReadInt(reader, "oem_errorlog", 0) != 0,
                    DefineIdleCpuCondition = ReadInt(reader, "cpu_poller_enabled", 0) != 0,
                    IdleCpuPercent = Clamp(ReadInt(reader, "idle_cpu_percent", AgentProperties.DefaultIdleCpuPercent), 10, 100),
                    IdleCpuDuration = Clamp(ReadInt(reader, "idle_cpu_duration", AgentProperties.DefaultIdleCpuDuration), 20, 86400),
                    MailProfile = emailProfile,
                    EnableMailProfile = !string.IsNullOrWhiteSpace(emailProfile),
                    ReplaceTokensForAlerts = ReadInt(reader, "alert_replace_runtime_tokens", 0) != 0,
                    ShutdownTimeoutSeconds = Clamp(ReadInt(reader, "job_shutdown_timeout", AgentProperties.DefaultShutdownTimeoutSeconds), 5, 600),
                    LocalHostServerAlias = ReadString(reader, "local_host_server"),
                    UseSqlServerAuthentication = ReadInt(reader, "regular_connections", 0) != 0,
                    SqlLogin = ReadString(reader, "host_login_name"),
                    LimitJobHistoryLogSize = maxRows != -1,
                    MaxJobHistoryLogRows = maxRows > 0 ? maxRows : AgentProperties.DefaultMaxJobHistoryLogRows,
                    MaxJobHistoryRowsPerJob = maxPerJob > 0 ? maxPerJob : AgentProperties.DefaultMaxJobHistoryRowsPerJob
                };
            }
        }

        try
        {
            await using var mailCommand = _connection.CreateCommand();
            mailCommand.CommandText = GetDatabaseMailSql;
            await using var mailReader = await mailCommand.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            if (await mailReader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                var useDbMail = ReadInt(mailReader, "use_dbmail", 0) != 0;
                var dbMailProfile = ReadString(mailReader, "dbmail_profile");
                props = props with
                {
                    EnableMailProfile = useDbMail,
                    MailSystem = AgentProperties.DatabaseMailSystem,
                    MailProfile = dbMailProfile
                };
            }
        }
        catch (SqlException)
        {
            // Non-sysadmin logins may not have execute rights on xp_instance_regread; keep sp_get_sqlagent_properties values.
        }

        try
        {
            await using var alertCommand = _connection.CreateCommand();
            alertCommand.CommandText = GetAlertInfoSql;
            await using var alertReader = await alertCommand.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            if (await alertReader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                var forwardingServer = ReadString(alertReader, "AlertForwardingServer");
                var rawSeverity = ReadInt(alertReader, "AlertForwardingSeverity", AgentProperties.DefaultForwardingSeverity);
                var severity = rawSeverity is >= 1 and <= 25 ? rawSeverity : AgentProperties.DefaultForwardingSeverity;
                var failSafe = ReadString(alertReader, "AlertFailSafeOperator");
                var method = ReadInt(alertReader, "AlertNotificationMethod", 0);
                var (toPrefix, toSuffix) = AgentProperties.ParsePagerTemplate(ReadString(alertReader, "AlertPagerToTemplate"));
                var (ccPrefix, ccSuffix) = AgentProperties.ParsePagerTemplate(ReadString(alertReader, "AlertPagerCCTemplate"));
                var (subPrefix, subSuffix) = AgentProperties.ParsePagerTemplate(ReadString(alertReader, "AlertPagerSubjectTemplate"));
                props = props with
                {
                    ForwardEvents = !string.IsNullOrWhiteSpace(forwardingServer),
                    ForwardingServer = forwardingServer,
                    ForwardAllEvents = ReadInt(alertReader, "AlertForwardAlways", 0) != 0,
                    ForwardingSeverity = severity,
                    PagerToPrefix = toPrefix,
                    PagerToSuffix = toSuffix,
                    PagerCcPrefix = ccPrefix,
                    PagerCcSuffix = ccSuffix,
                    PagerSubjectPrefix = subPrefix,
                    PagerSubjectSuffix = subSuffix,
                    IncludeBodyInEmail = ReadInt(alertReader, "AlertPagerSendSubjectOnly", 0) == 0,
                    EnableFailSafeOperator = !string.IsNullOrWhiteSpace(failSafe),
                    FailSafeOperator = failSafe,
                    FailSafeNotifyEmail = (method & 1) != 0,
                    FailSafeNotifyPager = (method & 2) != 0
                };
            }
        }
        catch (SqlException)
        {
            // Keep defaults when sp_MSgetalertinfo is inaccessible.
        }

        return props;
    }

    public async Task ExecuteAsync(string script, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(script))
            return;
        await using var command = _connection.CreateCommand();
        command.CommandText = script;
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public ValueTask DisposeAsync() => _connection.DisposeAsync();

    private async Task<string> TryReadScalarStringAsync(string sql, CancellationToken cancellationToken)
    {
        try
        {
            await using var command = _connection.CreateCommand();
            command.CommandText = sql;
            var value = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
            return value is null or DBNull ? string.Empty : Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
        }
        catch (SqlException)
        {
            return string.Empty;
        }
    }

    private async Task<IReadOnlyList<string>> TryReadStringListAsync(string sql, CancellationToken cancellationToken)
    {
        try
        {
            await using var command = _connection.CreateCommand();
            command.CommandText = sql;
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            var list = new List<string>();
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                if (!reader.IsDBNull(0))
                    list.Add(reader.GetString(0));
            }
            return list;
        }
        catch (SqlException)
        {
            return [];
        }
    }

    private static int TryOrdinal(SqlDataReader reader, string column)
    {
        for (var i = 0; i < reader.FieldCount; i++)
        {
            if (string.Equals(reader.GetName(i), column, StringComparison.OrdinalIgnoreCase))
                return i;
        }
        return -1;
    }

    private static string ReadString(SqlDataReader reader, string column)
    {
        var ordinal = TryOrdinal(reader, column);
        return ordinal < 0 || reader.IsDBNull(ordinal)
            ? string.Empty
            : Convert.ToString(reader.GetValue(ordinal), CultureInfo.InvariantCulture) ?? string.Empty;
    }

    private static int ReadInt(SqlDataReader reader, string column, int fallback)
    {
        var ordinal = TryOrdinal(reader, column);
        return ordinal < 0 || reader.IsDBNull(ordinal)
            ? fallback
            : Convert.ToInt32(reader.GetValue(ordinal), CultureInfo.InvariantCulture);
    }

    private static int Clamp(int value, int min, int max) => value < min ? min : value > max ? max : value;
}
