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

    internal const string ViewServerStateSql = "SELECT HAS_PERMS_BY_NAME(NULL, NULL, N'VIEW SERVER STATE');";

    // CPU comes from the engine's scheduler monitor ring buffer, so it works on any host OS
    // (P2-002 §10). Waiting tasks count user sessions only; I/O and batch requests are cumulative
    // counters that the Overview model turns into rates.
    internal const string OverviewSql = """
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
        SELECT COALESCE(
            (SELECT TOP (1) t.text
             FROM sys.dm_exec_connections AS c
             CROSS APPLY sys.dm_exec_sql_text(c.most_recent_sql_handle) AS t
             WHERE c.session_id = @session_id),
            (SELECT TOP (1) b.event_info FROM sys.dm_exec_input_buffer(@session_id, NULL) AS b),
            N'');
        """;

    public Task<int> ReadOwnSessionIdAsync(CancellationToken cancellationToken = default) =>
        RunAsync(async () =>
        {
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT CAST(@@SPID AS int);";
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

    // _gate is not disposed: a command still in flight releases it after the connection closes.
    public ValueTask DisposeAsync() => connection.DisposeAsync();
}
