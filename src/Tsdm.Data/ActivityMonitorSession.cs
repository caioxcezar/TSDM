using Microsoft.Data.SqlClient;
using Tsdm.Core;

namespace Tsdm.Data;

/// <summary>A server connection that can open the Activity Monitor's own connection (P2-002 §7.1).</summary>
public interface IActivityMonitorSource
{
    /// <summary>Opens a dedicated connection for one Activity Monitor tab. The caller owns and
    /// disposes the returned session; disposing it closes the connection (P2-002 §7.5).</summary>
    Task<IActivityMonitorSession> OpenActivityMonitorSessionAsync(CancellationToken cancellationToken = default);
}

/// <summary>The Activity Monitor's dedicated connection (P2-002 §7, §9).</summary>
public interface IActivityMonitorSession : IAsyncDisposable
{
    /// <summary>True when the login holds VIEW SERVER STATE, which every pane needs (P2-002 §7.1).</summary>
    Task<bool> HasViewServerStateAsync(CancellationToken cancellationToken = default);

    /// <summary>Reads one sample of the Overview counters (P2-002 §9 Overview row).</summary>
    Task<ActivityMonitorOverviewSample> ReadOverviewAsync(CancellationToken cancellationToken = default);

    /// <summary>The monitor connection's own session id, which Kill refuses (P2-002 §7.4).</summary>
    Task<int> ReadOwnSessionIdAsync(CancellationToken cancellationToken = default);

    /// <summary>Reads the Processes pane rows (P2-002 §9 Processes row); head blockers are marked.</summary>
    Task<IReadOnlyList<ActivityMonitorProcess>> ReadProcessesAsync(CancellationToken cancellationToken = default);

    /// <summary>The last T-SQL batch of a session for Details, or empty when the session is gone (P2-002 §6).</summary>
    Task<string> ReadLastBatchAsync(int sessionId, CancellationToken cancellationToken = default);

    /// <summary>Runs <c>KILL</c> on a session; needs ALTER ANY CONNECTION (P2-002 §7.4).</summary>
    Task KillAsync(int sessionId, CancellationToken cancellationToken = default);

    /// <summary>Reads raw wait stats from <c>sys.dm_os_wait_stats</c> (P2-002 §9 Resource Waits).</summary>
    Task<IReadOnlyList<ActivityMonitorWaitSample>> ReadResourceWaitsAsync(CancellationToken cancellationToken = default);

    /// <summary>Reads file I/O counters from <c>sys.dm_io_virtual_file_stats</c> ⟕ <c>sys.master_files</c>
    /// (P2-002 §9 Data File I/O).</summary>
    Task<IReadOnlyList<ActivityMonitorDataFileIoSample>> ReadDataFileIoAsync(CancellationToken cancellationToken = default);

    /// <summary>Reads recent expensive queries from <c>sys.dm_exec_query_stats</c> ⨝ <c>sys.dm_exec_sql_text</c>,
    /// excluding Activity Monitor's own queries (P2-002 §7.6, §9).</summary>
    Task<IReadOnlyList<ActivityMonitorExpensiveQuery>> ReadRecentExpensiveQueriesAsync(CancellationToken cancellationToken = default);

    /// <summary>Reads active expensive queries from <c>sys.dm_exec_requests</c>, excluding Activity Monitor's
    /// own queries (P2-002 §7.6, §9).</summary>
    Task<IReadOnlyList<ActivityMonitorExpensiveQuery>> ReadActiveExpensiveQueriesAsync(CancellationToken cancellationToken = default);

    /// <summary>Reads the cached Showplan XML for <paramref name="planHandle"/>, or null if evicted (P2-002 §6).</summary>
    Task<string?> ReadQueryPlanXmlAsync(byte[] planHandle, CancellationToken cancellationToken = default);
}

/// <summary>SqlClient implementation of <see cref="IActivityMonitorSession"/>.</summary>
public sealed class SqlActivityMonitorSession(SqlConnection connection) : IActivityMonitorSession
{
    // One connection serves the background refresh, Details and Kill. SqlConnection runs one command at a time, so
    // a Kill or Details clicked during a refresh waits for it instead of failing with "connection busy" (P2-002 §7.1).
    private readonly SemaphoreSlim _gate = new(1, 1);

    private async Task<T> RunAsync<T>(Func<Task<T>> action, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await action().ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    internal const string ViewServerStateSql =
        "/* TSDM_ACTIVITY_MONITOR */ SELECT HAS_PERMS_BY_NAME(NULL, NULL, N'VIEW SERVER STATE');";

    // CPU comes from the engine's scheduler monitor ring buffer, so it works on any host OS
    // (P2-002 §10). Waiting tasks count user sessions only; I/O and batch requests are cumulative
    // counters that the Overview model turns into rates.
    internal const string OverviewSql = """
        /* TSDM_ACTIVITY_MONITOR */
        SELECT
            CAST(ISNULL((
                SELECT TOP (1) rb.record.value('(./Record/SchedulerMonitorEvent/SystemHealth/ProcessUtilization)[1]', 'int')
                FROM (SELECT CONVERT(xml, record) AS record, [timestamp]
                      FROM sys.dm_os_ring_buffers
                      WHERE ring_buffer_type = N'RING_BUFFER_SCHEDULER_MONITOR'
                        AND record LIKE N'%<SystemHealth>%') AS rb
                ORDER BY rb.[timestamp] DESC), 0) AS float) AS processor_percent,
            (SELECT COUNT_BIG(*)
             FROM sys.dm_os_waiting_tasks AS wt
             INNER JOIN sys.dm_exec_sessions AS s ON s.session_id = wt.session_id
             WHERE s.is_user_process = 1) AS waiting_tasks,
            (SELECT ISNULL(SUM(fs.num_of_bytes_read + fs.num_of_bytes_written), 0)
             FROM sys.dm_io_virtual_file_stats(NULL, NULL) AS fs) AS database_io_bytes,
            ISNULL((SELECT TOP (1) pc.cntr_value
             FROM sys.dm_os_performance_counters AS pc
             WHERE pc.counter_name = N'Batch Requests/sec'
               AND pc.[object_name] LIKE N'%SQL Statistics%'), 0) AS batch_requests;
        """;

    // One row per session. The longest wait of each session's tasks gives the wait columns; Task State is
    // the request status (blank for idle sessions) †. Memory is in 8 KB pages.
    internal const string ProcessesSql = """
        /* TSDM_ACTIVITY_MONITOR */
        SELECT
            s.session_id,
            s.is_user_process,
            ISNULL(s.login_name, N''),
            ISNULL(DB_NAME(COALESCE(r.database_id, s.database_id)), N''),
            ISNULL(UPPER(r.status), N''),
            ISNULL(r.command, N''),
            ISNULL(s.program_name, N''),
            wt.wait_duration_ms,
            ISNULL(wt.wait_type, N''),
            ISNULL(wt.resource_description, N''),
            COALESCE(NULLIF(r.blocking_session_id, 0), wt.blocking_session_id),
            CAST(s.memory_usage AS bigint) * 8,
            ISNULL(s.host_name, N''),
            ISNULL(wg.name, N'')
        FROM sys.dm_exec_sessions AS s
        LEFT JOIN sys.dm_exec_requests AS r ON r.session_id = s.session_id
        OUTER APPLY (
            SELECT TOP (1) w.wait_duration_ms, w.wait_type, w.resource_description,
                NULLIF(w.blocking_session_id, w.session_id) AS blocking_session_id
            FROM sys.dm_os_waiting_tasks AS w
            WHERE w.session_id = s.session_id
            ORDER BY w.wait_duration_ms DESC) AS wt
        LEFT JOIN sys.dm_resource_governor_workload_groups AS wg ON wg.group_id = s.group_id
        ORDER BY s.session_id;
        """;

    // The most recent batch of the session's connection; sessions without one (system sessions, or a
    // connection that has not sent a batch yet) fall back to the input buffer.
    internal const string LastBatchSql = """
        /* TSDM_ACTIVITY_MONITOR */
        SELECT COALESCE(
            (SELECT TOP (1) t.text
             FROM sys.dm_exec_connections AS c
             CROSS APPLY sys.dm_exec_sql_text(c.most_recent_sql_handle) AS t
             WHERE c.session_id = @session_id),
            (SELECT TOP (1) b.event_info FROM sys.dm_exec_input_buffer(@session_id, NULL) AS b),
            N'');
        """;

    internal const string ResourceWaitsSql = """
        /* TSDM_ACTIVITY_MONITOR */
        SELECT wait_type, waiting_tasks_count, wait_time_ms
        FROM sys.dm_os_wait_stats
        WHERE wait_time_ms > 0;
        """;

    internal const string DataFileIoSql = """
        /* TSDM_ACTIVITY_MONITOR */
        SELECT
            fs.database_id,
            fs.file_id,
            ISNULL(DB_NAME(fs.database_id), N''),
            ISNULL(mf.physical_name, N''),
            fs.num_of_reads,
            fs.num_of_bytes_read,
            fs.num_of_writes,
            fs.num_of_bytes_written,
            fs.io_stall
        FROM sys.dm_io_virtual_file_stats(NULL, NULL) AS fs
        LEFT JOIN sys.master_files AS mf
            ON mf.database_id = fs.database_id AND mf.file_id = fs.file_id
        ORDER BY DB_NAME(fs.database_id), mf.physical_name;
        """;

    internal const string RecentExpensiveQueriesSql = """
        /* TSDM_ACTIVITY_MONITOR */
        WITH grouped AS (
            SELECT
                qs.sql_handle,
                qs.statement_start_offset,
                qs.statement_end_offset,
                MAX(qs.plan_handle) AS plan_handle,
                SUM(qs.execution_count) AS execution_count,
                SUM(qs.total_worker_time) AS total_worker_time,
                SUM(qs.total_physical_reads) AS total_physical_reads,
                SUM(qs.total_logical_writes) AS total_logical_writes,
                SUM(qs.total_logical_reads) AS total_logical_reads,
                SUM(qs.total_elapsed_time) AS total_elapsed_time,
                COUNT(DISTINCT qs.plan_handle) AS plan_count,
                CASE
                    WHEN DATEDIFF(second, MIN(qs.creation_time), MAX(qs.last_execution_time)) > 0
                        THEN CAST(DATEDIFF(second, MIN(qs.creation_time), MAX(qs.last_execution_time)) AS float)
                    ELSE 1.0
                END AS active_seconds
            FROM sys.dm_exec_query_stats AS qs
            GROUP BY qs.sql_handle, qs.statement_start_offset, qs.statement_end_offset
        )
        SELECT TOP (50)
            ISNULL(SUBSTRING(t.text, (g.statement_start_offset / 2) + 1,
                CASE
                    WHEN ((CASE g.statement_end_offset
                        WHEN -1 THEN DATALENGTH(t.text)
                        ELSE g.statement_end_offset
                      END - g.statement_start_offset) / 2) + 1 > 0
                    THEN ((CASE g.statement_end_offset
                        WHEN -1 THEN DATALENGTH(t.text)
                        ELSE g.statement_end_offset
                      END - g.statement_start_offset) / 2) + 1
                    ELSE 1
                END), N'') AS query_text,
            CAST(g.execution_count AS float) * 60.0 / g.active_seconds AS executions_per_min,
            (CAST(g.total_worker_time AS float) / 1000.0) / g.active_seconds AS cpu_ms_per_sec,
            CAST(g.total_physical_reads AS float) / g.active_seconds AS physical_reads_per_sec,
            CAST(g.total_logical_writes AS float) / g.active_seconds AS logical_writes_per_sec,
            CAST(g.total_logical_reads AS float) / g.active_seconds AS logical_reads_per_sec,
            CASE WHEN g.execution_count > 0
                 THEN (CAST(g.total_elapsed_time AS float) / 1000.0) / CAST(g.execution_count AS float)
                 ELSE 0.0
            END AS avg_duration_ms,
            CAST(g.plan_count AS int) AS plan_count,
            ISNULL(DB_NAME(COALESCE(t.dbid, TRY_CAST(pa.value AS int))), N'') AS database_name,
            g.plan_handle
        FROM grouped AS g
        CROSS APPLY sys.dm_exec_sql_text(g.sql_handle) AS t
        OUTER APPLY (
            SELECT TOP (1) a.value
            FROM sys.dm_exec_plan_attributes(g.plan_handle) AS a
            WHERE a.attribute = N'dbid') AS pa
        WHERE t.text IS NOT NULL
          AND t.text NOT LIKE N'%TSDM_ACTIVITY_MONITOR%'
        ORDER BY g.total_worker_time DESC;
        """;

    internal const string ActiveExpensiveQueriesSql = """
        /* TSDM_ACTIVITY_MONITOR */
        SELECT TOP (50)
            ISNULL(SUBSTRING(t.text, (r.statement_start_offset / 2) + 1,
                CASE
                    WHEN ((CASE r.statement_end_offset
                        WHEN -1 THEN DATALENGTH(t.text)
                        ELSE r.statement_end_offset
                      END - r.statement_start_offset) / 2) + 1 > 0
                    THEN ((CASE r.statement_end_offset
                        WHEN -1 THEN DATALENGTH(t.text)
                        ELSE r.statement_end_offset
                      END - r.statement_start_offset) / 2) + 1
                    ELSE 1
                END), N'') AS query_text,
            CASE WHEN r.total_elapsed_time > 0
                 THEN 60000.0 / CAST(r.total_elapsed_time AS float)
                 ELSE 0.0
            END AS executions_per_min,
            CASE WHEN r.total_elapsed_time > 0
                 THEN CAST(r.cpu_time AS float) * 1000.0 / CAST(r.total_elapsed_time AS float)
                 ELSE CAST(r.cpu_time AS float)
            END AS cpu_ms_per_sec,
            CASE WHEN r.total_elapsed_time > 0
                 THEN CAST(r.reads AS float) * 1000.0 / CAST(r.total_elapsed_time AS float)
                 ELSE CAST(r.reads AS float)
            END AS physical_reads_per_sec,
            CASE WHEN r.total_elapsed_time > 0
                 THEN CAST(r.writes AS float) * 1000.0 / CAST(r.total_elapsed_time AS float)
                 ELSE CAST(r.writes AS float)
            END AS logical_writes_per_sec,
            CASE WHEN r.total_elapsed_time > 0
                 THEN CAST(r.logical_reads AS float) * 1000.0 / CAST(r.total_elapsed_time AS float)
                 ELSE CAST(r.logical_reads AS float)
            END AS logical_reads_per_sec,
            CAST(r.total_elapsed_time AS float) AS avg_duration_ms,
            1 AS plan_count,
            ISNULL(DB_NAME(r.database_id), N'') AS database_name,
            r.plan_handle,
            CAST(r.session_id AS int) AS session_id,
            CAST(r.total_elapsed_time AS bigint) AS elapsed_time_ms,
            CAST(r.row_count AS bigint) AS row_count,
            CAST(r.granted_query_memory AS bigint) * 8 AS allocated_memory_kb
        FROM sys.dm_exec_requests AS r
        INNER JOIN sys.dm_exec_sessions AS s ON s.session_id = r.session_id
        CROSS APPLY sys.dm_exec_sql_text(r.sql_handle) AS t
        WHERE r.session_id <> @@SPID
          AND s.is_user_process = 1
          AND t.text IS NOT NULL
          AND t.text NOT LIKE N'%TSDM_ACTIVITY_MONITOR%'
        ORDER BY r.cpu_time DESC, r.total_elapsed_time DESC;
        """;

    internal const string QueryPlanXmlSql = """
        /* TSDM_ACTIVITY_MONITOR */
        SELECT CAST(query_plan AS nvarchar(max))
        FROM sys.dm_exec_query_plan(@plan_handle);
        """;

    public Task<int> ReadOwnSessionIdAsync(CancellationToken cancellationToken = default) =>
        RunAsync(async () =>
        {
            await using var command = connection.CreateCommand();
            command.CommandText = "/* TSDM_ACTIVITY_MONITOR */ SELECT CAST(@@SPID AS int);";
            return (int)(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
        }, cancellationToken);

    public Task<IReadOnlyList<ActivityMonitorProcess>> ReadProcessesAsync(CancellationToken cancellationToken = default) =>
        RunAsync(async () =>
        {
            await using var command = connection.CreateCommand();
            command.CommandText = ProcessesSql;
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            var rows = new List<ActivityMonitorProcess>();
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                rows.Add(new ActivityMonitorProcess(
                    reader.GetInt16(0),
                    reader.GetBoolean(1),
                    reader.GetString(2),
                    reader.GetString(3),
                    reader.GetString(4),
                    reader.GetString(5),
                    reader.GetString(6),
                    reader.IsDBNull(7) ? null : reader.GetInt64(7),
                    reader.GetString(8),
                    reader.GetString(9),
                    reader.IsDBNull(10) ? null : Convert.ToInt32(reader.GetValue(10), System.Globalization.CultureInfo.InvariantCulture),
                    reader.GetInt64(11),
                    reader.GetString(12),
                    reader.GetString(13)));
            }
            return ActivityMonitorProcesses.MarkHeadBlockers(rows);
        }, cancellationToken);

    public Task<string> ReadLastBatchAsync(int sessionId, CancellationToken cancellationToken = default) =>
        RunAsync(async () =>
        {
            await using var command = connection.CreateCommand();
            command.CommandText = LastBatchSql;
            command.Parameters.Add(new SqlParameter("@session_id", System.Data.SqlDbType.Int) { Value = sessionId });
            return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) as string ?? "";
        }, cancellationToken);

    public Task KillAsync(int sessionId, CancellationToken cancellationToken = default) =>
        RunAsync(async () =>
        {
            await using var command = connection.CreateCommand();
            command.CommandText = ActivityMonitorProcesses.KillStatement(sessionId);
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }, cancellationToken);

    public Task<bool> HasViewServerStateAsync(CancellationToken cancellationToken = default) =>
        RunAsync(async () =>
        {
            await using var command = connection.CreateCommand();
            command.CommandText = ViewServerStateSql;
            var result = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
            return result is int granted && granted == 1;
        }, cancellationToken);

    public Task<ActivityMonitorOverviewSample> ReadOverviewAsync(CancellationToken cancellationToken = default) =>
        RunAsync(async () =>
        {
            await using var command = connection.CreateCommand();
            command.CommandText = OverviewSql;
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                return new ActivityMonitorOverviewSample(0, 0, 0, 0);
            return new ActivityMonitorOverviewSample(
                reader.GetDouble(0),
                reader.GetInt64(1),
                reader.GetInt64(2),
                reader.GetInt64(3));
        }, cancellationToken);

    public Task<IReadOnlyList<ActivityMonitorWaitSample>> ReadResourceWaitsAsync(CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<ActivityMonitorWaitSample>>(async () =>
        {
            await using var command = connection.CreateCommand();
            command.CommandText = ResourceWaitsSql;
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            var rows = new List<ActivityMonitorWaitSample>();
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                rows.Add(new ActivityMonitorWaitSample(
                    reader.GetString(0),
                    reader.GetInt64(1),
                    reader.GetInt64(2)));
            }
            return rows;
        }, cancellationToken);

    public Task<IReadOnlyList<ActivityMonitorDataFileIoSample>> ReadDataFileIoAsync(CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<ActivityMonitorDataFileIoSample>>(async () =>
        {
            await using var command = connection.CreateCommand();
            command.CommandText = DataFileIoSql;
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            var rows = new List<ActivityMonitorDataFileIoSample>();
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                rows.Add(new ActivityMonitorDataFileIoSample(
                    reader.GetInt16(0),
                    reader.GetInt16(1),
                    reader.GetString(2),
                    reader.GetString(3),
                    reader.GetInt64(4),
                    reader.GetInt64(5),
                    reader.GetInt64(6),
                    reader.GetInt64(7),
                    reader.GetInt64(8)));
            }
            return rows;
        }, cancellationToken);

    public Task<IReadOnlyList<ActivityMonitorExpensiveQuery>> ReadRecentExpensiveQueriesAsync(CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<ActivityMonitorExpensiveQuery>>(async () =>
        {
            await using var command = connection.CreateCommand();
            command.CommandText = RecentExpensiveQueriesSql;
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            var rows = new List<ActivityMonitorExpensiveQuery>();
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                rows.Add(new ActivityMonitorExpensiveQuery(
                    reader.GetString(0),
                    reader.GetDouble(1),
                    reader.GetDouble(2),
                    reader.GetDouble(3),
                    reader.GetDouble(4),
                    reader.GetDouble(5),
                    reader.GetDouble(6),
                    reader.GetInt32(7),
                    reader.GetString(8),
                    reader.IsDBNull(9) ? null : (byte[])reader.GetValue(9)));
            }
            return rows;
        }, cancellationToken);

    public Task<IReadOnlyList<ActivityMonitorExpensiveQuery>> ReadActiveExpensiveQueriesAsync(CancellationToken cancellationToken = default) =>
        RunAsync<IReadOnlyList<ActivityMonitorExpensiveQuery>>(async () =>
        {
            await using var command = connection.CreateCommand();
            command.CommandText = ActiveExpensiveQueriesSql;
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            var rows = new List<ActivityMonitorExpensiveQuery>();
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                rows.Add(new ActivityMonitorExpensiveQuery(
                    reader.GetString(0),
                    reader.GetDouble(1),
                    reader.GetDouble(2),
                    reader.GetDouble(3),
                    reader.GetDouble(4),
                    reader.GetDouble(5),
                    reader.GetDouble(6),
                    reader.GetInt32(7),
                    reader.GetString(8),
                    reader.IsDBNull(9) ? null : (byte[])reader.GetValue(9),
                    reader.GetInt32(10),
                    reader.GetInt64(11),
                    reader.GetInt64(12),
                    reader.GetInt64(13)));
            }
            return rows;
        }, cancellationToken);

    public Task<string?> ReadQueryPlanXmlAsync(byte[] planHandle, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(planHandle);
        return RunAsync(async () =>
        {
            await using var command = connection.CreateCommand();
            command.CommandText = QueryPlanXmlSql;
            command.Parameters.Add(new SqlParameter("@plan_handle", System.Data.SqlDbType.VarBinary, 64) { Value = planHandle });
            return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) as string;
        }, cancellationToken);
    }

    // _gate is not disposed: a command still in flight releases it after the connection closes.
    public ValueTask DisposeAsync() => connection.DisposeAsync();
}
