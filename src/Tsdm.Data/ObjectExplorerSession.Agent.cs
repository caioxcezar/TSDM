using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;
using Tsdm.Core;

namespace Tsdm.Data;

/// <summary>SQL Server Agent reads and job commands (P2-013 §9).</summary>
public sealed partial class ObjectExplorerSession
{
    /// <summary>Jobs folder (P2-013 §9). <c>sysjobs_view</c> limits the list to the jobs the login may see
    /// through the msdb Agent roles.</summary>
    internal const string AgentJobsSql = """
        SELECT name,
               enabled
        FROM msdb.dbo.sysjobs_view;
        """;

    /// <summary>Alerts folder (P2-013 §9).</summary>
    internal const string AgentAlertsSql = """
        SELECT name,
               enabled
        FROM msdb.dbo.sysalerts;
        """;

    /// <summary>Operators folder (P2-013 §9).</summary>
    internal const string AgentOperatorsSql = """
        SELECT name,
               enabled
        FROM msdb.dbo.sysoperators;
        """;

    /// <summary>Proxies folder (P2-013 §4, §9): every subsystem but TSQL (job steps of that type cannot run as a proxy)
    /// with the proxies active in it, then the proxies active in no subsystem.</summary>
    internal const string AgentProxiesSql = """
        SELECT s.subsystem_id,
               s.subsystem,
               p.name,
               p.enabled
        FROM msdb.dbo.syssubsystems AS s
        LEFT JOIN msdb.dbo.sysproxysubsystem AS ps ON ps.subsystem_id = s.subsystem_id
        LEFT JOIN msdb.dbo.sysproxies AS p ON p.proxy_id = ps.proxy_id
        WHERE s.subsystem <> N'TSQL'
        UNION ALL
        SELECT NULL,
               NULL,
               p.name,
               p.enabled
        FROM msdb.dbo.sysproxies AS p
        WHERE NOT EXISTS (SELECT 1 FROM msdb.dbo.sysproxysubsystem AS ps WHERE ps.proxy_id = p.proxy_id);
        """;

    internal const string UpdateAgentAlertProcedure = "msdb.dbo.sp_update_alert";
    internal const string StartAgentJobProcedure = "msdb.dbo.sp_start_job";
    internal const string StopAgentJobProcedure = "msdb.dbo.sp_stop_job";
    internal const string UpdateAgentJobProcedure = "msdb.dbo.sp_update_job";
    internal const string HelpJobStepProcedure = "msdb.dbo.sp_help_jobstep";
    internal const string HelpJobActivityProcedure = "msdb.dbo.sp_help_jobactivity";
    internal const string AgentErrorLogsSql = "EXEC master.sys.xp_enumerrorlogs 2;";
    internal const string ReadAgentErrorLogSqlFormat = "EXEC master.sys.xp_readerrorlog {0}, 2;";
    internal const string RecycleAgentErrorLogProcedure = "msdb.dbo.sp_cycle_agent_errorlog";

    private static AgentAlertCatalogEntry ReadAgentAlertEntry(SqlDataReader reader) => new(
        Name: ReadString(reader, 0),
        IsEnabled: !reader.IsDBNull(1) && Convert.ToInt32(reader.GetValue(1), CultureInfo.InvariantCulture) == 1);

    public async Task SetAgentAlertEnabledAsync(
        string alertName,
        bool enabled,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(alertName);
        ObjectDisposedException.ThrowIf(_disposed, this);

        await using var connection = await _openPooled(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandType = CommandType.StoredProcedure;
        command.CommandText = UpdateAgentAlertProcedure;
        command.Parameters.Add(new SqlParameter("@name", SqlDbType.NVarChar, 128) { Value = alertName });
        command.Parameters.Add(new SqlParameter("@enabled", SqlDbType.TinyInt) { Value = enabled ? (byte)1 : (byte)0 });
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static AgentOperatorCatalogEntry ReadAgentOperatorEntry(SqlDataReader reader) => new(
        Name: ReadString(reader, 0),
        IsEnabled: !reader.IsDBNull(1) && Convert.ToInt32(reader.GetValue(1), CultureInfo.InvariantCulture) == 1);

    private static AgentProxyFolderEntry ReadAgentProxyEntry(SqlDataReader reader) => new(
        SubsystemId: reader.IsDBNull(0) ? null : Convert.ToInt32(reader.GetValue(0), CultureInfo.InvariantCulture),
        Subsystem: reader.IsDBNull(1) ? null : ReadString(reader, 1),
        ProxyName: reader.IsDBNull(2) ? null : ReadString(reader, 2),
        IsEnabled: !reader.IsDBNull(3) && Convert.ToInt32(reader.GetValue(3), CultureInfo.InvariantCulture) == 1);

    public async Task<TaskDialogSession<IAgentProxySession>> OpenAgentProxySessionAsync(
        CancellationToken cancellationToken = default)
    {
        // Proxies are changed by sysadmin only (sp_add_proxy, sp_update_proxy, the grant procedures).
        var raw = await OpenTaskSessionAsync(SqlAgentAlertSession.CanAlterAsync, cancellationToken).ConfigureAwait(false);
        return new TaskDialogSession<IAgentProxySession>(new SqlAgentProxySession(raw.Connection), raw.Facts, raw.CanAlter);
    }

    public async Task<TaskDialogSession<IAgentOperatorSession>> OpenAgentOperatorSessionAsync(
        CancellationToken cancellationToken = default)
    {
        // Operators are changed by sysadmin only (sp_add_operator, sp_update_operator), like alerts.
        var raw = await OpenTaskSessionAsync(SqlAgentAlertSession.CanAlterAsync, cancellationToken).ConfigureAwait(false);
        return new TaskDialogSession<IAgentOperatorSession>(new SqlAgentOperatorSession(raw.Connection), raw.Facts, raw.CanAlter);
    }

    public async Task<TaskDialogSession<IAgentAlertSession>> OpenAgentAlertSessionAsync(
        CancellationToken cancellationToken = default)
    {
        var raw = await OpenTaskSessionAsync(SqlAgentAlertSession.CanAlterAsync, cancellationToken).ConfigureAwait(false);
        return new TaskDialogSession<IAgentAlertSession>(new SqlAgentAlertSession(raw.Connection), raw.Facts, raw.CanAlter);
    }

    public async Task<TaskDialogSession<IAgentPropertiesSession>> OpenAgentPropertiesSessionAsync(
        CancellationToken cancellationToken = default)
    {
        // Agent properties are changed by sysadmin only (sp_set_sqlagent_properties, sp_MSsetalertinfo).
        var raw = await OpenTaskSessionAsync(SqlAgentAlertSession.CanAlterAsync, cancellationToken).ConfigureAwait(false);
        return new TaskDialogSession<IAgentPropertiesSession>(new SqlAgentPropertiesSession(raw.Connection), raw.Facts, raw.CanAlter);
    }

    public async Task<IReadOnlyList<int>> LoadAgentErrorLogArchivesAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var archives = await ReadServerScopedEntriesAsync(
            AgentErrorLogsSql,
            reader => Convert.ToInt32(reader.GetValue(0), CultureInfo.InvariantCulture),
            cancellationToken).ConfigureAwait(false);
        return AgentProperties.NormalizeArchiveNumbers(archives);
    }

    public async Task<IReadOnlyList<AgentErrorLogEntry>> ReadAgentErrorLogAsync(
        int archiveNumber,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(archiveNumber);
        ObjectDisposedException.ThrowIf(_disposed, this);
        var sql = string.Format(CultureInfo.InvariantCulture, ReadAgentErrorLogSqlFormat, archiveNumber);
        return await ReadServerScopedEntriesAsync(
            sql,
            reader => ReadAgentErrorLogEntry(reader, archiveNumber),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task RecycleAgentErrorLogAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        await using var connection = await _openPooled(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandType = CommandType.StoredProcedure;
        command.CommandText = RecycleAgentErrorLogProcedure;
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static AgentErrorLogEntry ReadAgentErrorLogEntry(SqlDataReader reader, int archiveNumber) => new(
        LogDate: reader.IsDBNull(0) ? DateTime.MinValue : reader.GetDateTime(0),
        ErrorLevel: reader.IsDBNull(1) ? 3 : Convert.ToInt32(reader.GetValue(1), CultureInfo.InvariantCulture),
        Text: reader.IsDBNull(2) ? string.Empty : ReadString(reader, 2).TrimEnd('\r', '\n'),
        ArchiveNumber: archiveNumber);

    private static AgentJobCatalogEntry ReadAgentJobEntry(SqlDataReader reader) => new(
        Name: ReadString(reader, 0),
        IsEnabled: !reader.IsDBNull(1) && Convert.ToInt32(reader.GetValue(1), CultureInfo.InvariantCulture) == 1);

    public async Task<IReadOnlyList<AgentJobStep>> LoadAgentJobStepsAsync(
        string jobName,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobName);
        ObjectDisposedException.ThrowIf(_disposed, this);

        await using var connection = await _openPooled(cancellationToken).ConfigureAwait(false);
        await using var command = CreateAgentProcedure(connection, HelpJobStepProcedure, jobName);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var steps = new List<AgentJobStep>();
        var idOrdinal = reader.GetOrdinal("step_id");
        var nameOrdinal = reader.GetOrdinal("step_name");
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            steps.Add(new AgentJobStep(
                Convert.ToInt32(reader.GetValue(idOrdinal), CultureInfo.InvariantCulture),
                ReadString(reader, nameOrdinal)));
        }
        return steps.OrderBy(step => step.Id).ToArray();
    }

    public async Task StartAgentJobAsync(
        string jobName,
        string? stepName,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobName);
        ObjectDisposedException.ThrowIf(_disposed, this);

        await using var connection = await _openPooled(cancellationToken).ConfigureAwait(false);
        await using var command = CreateAgentProcedure(connection, StartAgentJobProcedure, jobName);
        if (!string.IsNullOrEmpty(stepName))
            command.Parameters.Add(new SqlParameter("@step_name", SqlDbType.NVarChar, 128) { Value = stepName });
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task StopAgentJobAsync(
        string jobName,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobName);
        ObjectDisposedException.ThrowIf(_disposed, this);

        await using var connection = await _openPooled(cancellationToken).ConfigureAwait(false);
        await using var command = CreateAgentProcedure(connection, StopAgentJobProcedure, jobName);
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task SetAgentJobEnabledAsync(
        string jobName,
        bool enabled,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobName);
        ObjectDisposedException.ThrowIf(_disposed, this);

        await using var connection = await _openPooled(cancellationToken).ConfigureAwait(false);
        await using var command = CreateAgentProcedure(connection, UpdateAgentJobProcedure, jobName);
        command.Parameters.Add(new SqlParameter("@enabled", SqlDbType.TinyInt) { Value = enabled ? (byte)1 : (byte)0 });
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<AgentJobActivity?> ReadAgentJobActivityAsync(
        string jobName,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobName);
        ObjectDisposedException.ThrowIf(_disposed, this);

        await using var connection = await _openPooled(cancellationToken).ConfigureAwait(false);
        await using var command = CreateAgentProcedure(connection, HelpJobActivityProcedure, jobName);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            return null;

        return new AgentJobActivity(
            RunRequested: ReadDate(reader, "run_requested_date"),
            StartExecution: ReadDate(reader, "start_execution_date"),
            StopExecution: ReadDate(reader, "stop_execution_date"),
            RunStatus: reader.GetOrdinal("run_status") is var status && !reader.IsDBNull(status)
                ? Convert.ToInt32(reader.GetValue(status), CultureInfo.InvariantCulture)
                : null,
            Message: reader.GetOrdinal("message") is var message && !reader.IsDBNull(message)
                ? Convert.ToString(reader.GetValue(message), CultureInfo.InvariantCulture)
                : null);

        static DateTime? ReadDate(SqlDataReader reader, string column)
        {
            var ordinal = reader.GetOrdinal(column);
            return reader.IsDBNull(ordinal) ? null : reader.GetDateTime(ordinal);
        }
    }

    internal const string HelpJobProcedure = "msdb.dbo.sp_help_job";

    /// <summary>Job Activity Monitor rows (P2-013 §4). <c>sp_help_job</c> reports the Agent's live execution status;
    /// Runnable means the job has a step and a target server, Scheduled that it has a schedule †.</summary>
    public async Task<IReadOnlyList<AgentJobActivityRow>> LoadAgentJobActivityAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        await using var connection = await _openPooled(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandType = CommandType.StoredProcedure;
        command.CommandText = HelpJobProcedure;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        int Ordinal(string name) => reader.GetOrdinal(name);
        int Int(string name) => reader.IsDBNull(Ordinal(name)) ? 0 : Convert.ToInt32(reader.GetValue(Ordinal(name)), CultureInfo.InvariantCulture);
        var rows = new List<AgentJobActivityRow>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            rows.Add(new AgentJobActivityRow(
                Name: ReadString(reader, Ordinal("name")),
                Enabled: Int("enabled") == 1,
                Status: Int("current_execution_status"),
                LastRunOutcome: Int("last_run_outcome"),
                LastRun: AgentJobActivityMonitor.FromAgentDateTime(Int("last_run_date"), Int("last_run_time")),
                NextRun: AgentJobActivityMonitor.FromAgentDateTime(Int("next_run_date"), Int("next_run_time")),
                Category: ReadString(reader, Ordinal("category")),
                Runnable: Int("has_step") > 0 && Int("has_target") > 0,
                Scheduled: Int("has_schedule") > 0));
        }
        return rows;
    }

    private static SqlCommand CreateAgentProcedure(SqlConnection connection, string procedure, string jobName)
    {
        var command = connection.CreateCommand();
        command.CommandType = CommandType.StoredProcedure;
        command.CommandText = procedure;
        command.Parameters.Add(new SqlParameter("@job_name", SqlDbType.NVarChar, 128) { Value = jobName });
        return command;
    }
}

public sealed partial class ObjectExplorerSession
{
    /// <summary>Job Properties and New Job use their own connection (P2-013 §4; DLG-002).</summary>
    public async Task<TaskDialogSession<IAgentJobSession>> OpenAgentJobSessionAsync(CancellationToken cancellationToken = default)
    {
        var raw = await OpenTaskSessionAsync((_, _) => Task.FromResult(true), cancellationToken).ConfigureAwait(false);
        return new TaskDialogSession<IAgentJobSession>(new SqlAgentJobSession(raw.Connection), raw.Facts, raw.CanAlter);
    }

    /// <summary>Reads a job for Script Job as (P2-013 #10), or null when it no longer exists.</summary>
    public async Task<AgentJobRecord?> LoadAgentJobAsync(string jobName, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobName);
        ObjectDisposedException.ThrowIf(_disposed, this);
        var connection = await _openPooled(cancellationToken).ConfigureAwait(false);
        await using var session = new SqlAgentJobSession(connection);
        return await session.LoadJobAsync(jobName, cancellationToken).ConfigureAwait(false);
    }
}
