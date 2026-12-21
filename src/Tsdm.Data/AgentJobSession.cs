using System.Globalization;
using Microsoft.Data.SqlClient;
using Tsdm.Core;

namespace Tsdm.Data;

/// <summary>SqlClient implementation of <see cref="IAgentJobSession"/> (P2-013 §9).</summary>
public sealed class SqlAgentJobSession(SqlConnection connection) : IAgentJobSession
{
    internal const string JobSql = """
        SELECT j.job_id, j.name, j.enabled, ISNULL(j.description, N''), ISNULL(c.name, N''),
               ISNULL(SUSER_SNAME(j.owner_sid), N''), j.start_step_id, j.notify_level_eventlog,
               j.notify_level_email, j.notify_level_page, j.delete_level, ISNULL(oe.name, N''),
               ISNULL(op.name, N''), j.date_created, j.date_modified,
               ISNULL(js.last_run_date, 0), ISNULL(js.last_run_time, 0)
        FROM msdb.dbo.sysjobs_view AS j
        LEFT JOIN msdb.dbo.syscategories AS c ON c.category_id = j.category_id
        LEFT JOIN msdb.dbo.sysoperators AS oe ON oe.id = j.notify_email_operator_id
        LEFT JOIN msdb.dbo.sysoperators AS op ON op.id = j.notify_page_operator_id
        LEFT JOIN msdb.dbo.sysjobservers AS js ON js.job_id = j.job_id
        WHERE j.name = @job_name;
        """;

    internal const string StepsSql = """
        SELECT s.step_id, s.step_name, s.subsystem, ISNULL(s.command, N''), ISNULL(s.database_name, N''),
               ISNULL(s.database_user_name, N''), ISNULL(p.name, N''), s.on_success_action, s.on_success_step_id,
               s.on_fail_action, s.on_fail_step_id, s.retry_attempts, s.retry_interval,
               ISNULL(s.output_file_name, N''), s.flags, s.cmdexec_success_code
        FROM msdb.dbo.sysjobsteps AS s
        LEFT JOIN msdb.dbo.sysproxies AS p ON p.proxy_id = s.proxy_id
        WHERE s.job_id = @job_id
        ORDER BY s.step_id;
        """;

    internal const string SchedulesSql = """
        SELECT sc.schedule_id, sc.name, sc.enabled, sc.freq_type, sc.freq_interval, sc.freq_subday_type,
               sc.freq_subday_interval, sc.freq_relative_interval, sc.freq_recurrence_factor,
               sc.active_start_date, sc.active_end_date, sc.active_start_time, sc.active_end_time,
               (SELECT COUNT(*) FROM msdb.dbo.sysjobschedules AS uses WHERE uses.schedule_id = sc.schedule_id)
        FROM msdb.dbo.sysjobschedules AS js
        INNER JOIN msdb.dbo.sysschedules AS sc ON sc.schedule_id = js.schedule_id
        WHERE js.job_id = @job_id
        ORDER BY sc.schedule_id;
        """;

    /// <summary>Pick Schedule for Job lists the schedules the job owner owns (P2-013 §4).</summary>
    internal const string OwnerSchedulesSql = """
        SELECT sc.schedule_id, sc.name, sc.enabled, sc.freq_type, sc.freq_interval, sc.freq_subday_type,
               sc.freq_subday_interval, sc.freq_relative_interval, sc.freq_recurrence_factor,
               sc.active_start_date, sc.active_end_date, sc.active_start_time, sc.active_end_time,
               (SELECT COUNT(*) FROM msdb.dbo.sysjobschedules AS uses WHERE uses.schedule_id = sc.schedule_id)
        FROM msdb.dbo.sysschedules AS sc
        WHERE sc.owner_sid = SUSER_SID(@owner)
        ORDER BY sc.name, sc.schedule_id;
        """;

    internal const string DefaultsSql = """
        SELECT ISNULL(SUSER_SNAME(), N''), CONVERT(int, ISNULL(IS_SRVROLEMEMBER('sysadmin'), 0));
        SELECT name FROM msdb.dbo.syscategories WHERE category_class = 1 ORDER BY name;
        SELECT name FROM sys.databases WHERE state = 0 ORDER BY name;
        """;

    internal const string OperatorsSql = "SELECT name FROM msdb.dbo.sysoperators ORDER BY name;";

    internal const string JobAlertsSql = """
        SELECT a.name, a.enabled, a.message_id, a.severity, a.database_name, a.event_description_keyword,
               a.performance_condition, j.name, a.include_event_description, a.notification_message,
               a.delay_between_responses
        FROM msdb.dbo.sysalerts AS a
        LEFT JOIN msdb.dbo.sysjobs_view AS j ON j.job_id = a.job_id
        WHERE a.job_id = @job_id
        ORDER BY a.name;
        SELECT a.name, o.name, n.notification_method
        FROM msdb.dbo.sysnotifications AS n
        JOIN msdb.dbo.sysalerts AS a ON a.id = n.alert_id
        JOIN msdb.dbo.sysoperators AS o ON o.id = n.operator_id
        WHERE a.job_id = @job_id
        ORDER BY a.name, o.name;
        """;

    internal const string CmdExecProxiesSql = """
        SELECT p.name
        FROM msdb.dbo.sysproxies AS p
        INNER JOIN msdb.dbo.sysproxysubsystem AS ps ON ps.proxy_id = p.proxy_id
        INNER JOIN msdb.dbo.syssubsystems AS ss ON ss.subsystem_id = ps.subsystem_id
        WHERE ss.subsystem = N'CmdExec'
        ORDER BY p.name;
        """;

    public async Task<AgentJobDefaults> LoadDefaultsAsync(CancellationToken cancellationToken = default)
    {
        var owner = "";
        var canAlterAlerts = false;
        var categories = new List<string>();
        var databases = new List<string>();
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = DefaultsSql;
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            if (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                owner = reader.GetString(0);
                canAlterAlerts = Int(reader, 1) == 1;
            }
            await reader.NextResultAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                categories.Add(reader.GetString(0));
            await reader.NextResultAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                databases.Add(reader.GetString(0));
        }

        var proxies = new List<string>();
        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = CmdExecProxiesSql;
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                proxies.Add(reader.GetString(0));
        }
        catch (SqlException)
        {
            // Logins outside sysadmin may not read the proxy tables; Run as then offers only the Agent account.
        }

        var operators = new List<string>();
        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = OperatorsSql;
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                operators.Add(reader.GetString(0));
        }
        catch (SqlException)
        {
            // Logins without permission on sysoperators still open Job Properties.
        }
        return new AgentJobDefaults(owner, categories, databases, proxies, operators, canAlterAlerts);
    }

    public async Task<AgentJobRecord?> LoadJobAsync(string jobName, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobName);
        Guid jobId;
        Func<IReadOnlyList<AgentJobStepRecord>, IReadOnlyList<AgentJobScheduleRecord>, IReadOnlyList<AgentAlertDefinition>, AgentJobRecord> build;
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = JobSql;
            command.Parameters.Add(new SqlParameter("@job_name", System.Data.SqlDbType.NVarChar, 128) { Value = jobName });
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                return null;
            jobId = reader.GetGuid(0);
            var name = reader.GetString(1);
            var enabled = Int(reader, 2) == 1;
            var description = reader.GetString(3);
            var category = reader.GetString(4);
            var owner = reader.GetString(5);
            var startStep = Int(reader, 6);
            var eventLog = Int(reader, 7);
            var email = Int(reader, 8);
            var page = Int(reader, 9);
            var delete = Int(reader, 10);
            var emailOperator = reader.GetString(11);
            var pageOperator = reader.GetString(12);
            DateTime? created = reader.IsDBNull(13) ? null : reader.GetDateTime(13);
            DateTime? modified = reader.IsDBNull(14) ? null : reader.GetDateTime(14);
            var lastRun = AgentDateTime(Int(reader, 15), Int(reader, 16));
            build = (steps, schedules, alerts) => new AgentJobRecord(jobId, name, enabled, description, category, owner, startStep,
                eventLog, email, page, delete, emailOperator, pageOperator, created, modified, lastRun, steps, schedules, alerts);
        }

        var stepRows = new List<AgentJobStepRecord>();
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = StepsSql;
            command.Parameters.Add(new SqlParameter("@job_id", System.Data.SqlDbType.UniqueIdentifier) { Value = jobId });
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                stepRows.Add(new AgentJobStepRecord(
                    Int(reader, 0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetString(4),
                    reader.GetString(5), reader.GetString(6), (AgentJobStepAction)Int(reader, 7), Int(reader, 8),
                    (AgentJobStepAction)Int(reader, 9), Int(reader, 10), Int(reader, 11), Int(reader, 12),
                    reader.GetString(13), (AgentJobStepFlags)Int(reader, 14), Int(reader, 15)));
            }
        }

        var schedules = new List<AgentJobScheduleRecord>();
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = SchedulesSql;
            command.Parameters.Add(new SqlParameter("@job_id", System.Data.SqlDbType.UniqueIdentifier) { Value = jobId });
            await ReadSchedulesAsync(command, schedules, cancellationToken).ConfigureAwait(false);
        }

        var alerts = new List<AgentAlertDefinition>();
        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = JobAlertsSql;
            command.Parameters.Add(new SqlParameter("@job_id", System.Data.SqlDbType.UniqueIdentifier) { Value = jobId });
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                alerts.Add(SqlAgentAlertSession.ReadAlert(reader));

            var byAlert = new Dictionary<string, List<AgentAlertNotification>>(StringComparer.OrdinalIgnoreCase);
            await reader.NextResultAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                var alertName = reader.GetString(0);
                var method = Int(reader, 2);
                if (!byAlert.TryGetValue(alertName, out var list))
                    byAlert[alertName] = list = [];
                list.Add(new(reader.GetString(1), (method & 1) != 0, (method & 2) != 0));
            }
            for (var i = 0; i < alerts.Count; i++)
            {
                if (byAlert.TryGetValue(alerts[i].Name, out var list))
                    alerts[i] = alerts[i] with { Notifications = list };
            }
        }
        catch (SqlException)
        {
            // Logins without permission on sysalerts still load the job.
        }
        return build(stepRows, schedules, alerts);
    }

    public Task<AgentAlertCatalog> LoadAlertCatalogAsync(CancellationToken cancellationToken = default) =>
        SqlAgentAlertSession.LoadCatalogAsync(connection, cancellationToken);

    public async Task<IReadOnlyList<AgentJobScheduleRecord>> LoadOwnerSchedulesAsync(string owner,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(owner);
        var schedules = new List<AgentJobScheduleRecord>();
        await using var command = connection.CreateCommand();
        command.CommandText = OwnerSchedulesSql;
        command.Parameters.Add(new SqlParameter("@owner", System.Data.SqlDbType.NVarChar, 128) { Value = owner.Trim() });
        await ReadSchedulesAsync(command, schedules, cancellationToken).ConfigureAwait(false);
        return schedules;
    }

    private static async Task ReadSchedulesAsync(SqlCommand command, List<AgentJobScheduleRecord> schedules,
        CancellationToken cancellationToken)
    {
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            schedules.Add(new AgentJobScheduleRecord(
                Int(reader, 0), reader.GetString(1), Int(reader, 2) == 1, Int(reader, 3), Int(reader, 4), Int(reader, 5),
                Int(reader, 6), Int(reader, 7), Int(reader, 8), Int(reader, 9), Int(reader, 10), Int(reader, 11),
                Int(reader, 12), Int(reader, 13)));
        }
    }

    public async Task ExecuteAsync(string script, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(script);
        await using var command = connection.CreateCommand();
        command.CommandText = script;
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<string?> ParseAsync(string command, CancellationToken cancellationToken = default)
    {
        await Run("SET PARSEONLY ON;").ConfigureAwait(false);
        try
        {
            await Run(command).ConfigureAwait(false);
            return null;
        }
        catch (SqlException error)
        {
            return error.Message;
        }
        finally
        {
            await Run("SET PARSEONLY OFF;").ConfigureAwait(false);
        }

        async Task Run(string text)
        {
            await using var sql = connection.CreateCommand();
            sql.CommandText = text;
            await sql.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    public ValueTask DisposeAsync() => connection.DisposeAsync();

    private static int Int(SqlDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? 0 : Convert.ToInt32(reader.GetValue(ordinal), CultureInfo.InvariantCulture);

    /// <summary>Agent stores run dates as yyyymmdd and times as hhmmss integers; 0 means never.</summary>
    internal static DateTime? AgentDateTime(int date, int time) =>
        date <= 0 ? null : new DateTime(date / 10000, date / 100 % 100, date % 100, time / 10000, time / 100 % 100, time % 100,
            DateTimeKind.Unspecified);
}
