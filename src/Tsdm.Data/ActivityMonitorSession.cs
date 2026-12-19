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
}

/// <summary>SqlClient implementation of <see cref="IActivityMonitorSession"/>.</summary>
public sealed class SqlActivityMonitorSession(SqlConnection connection) : IActivityMonitorSession
{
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

    public async Task<bool> HasViewServerStateAsync(CancellationToken cancellationToken = default)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = ViewServerStateSql;
        var result = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return result is int granted && granted == 1;
    }

    public async Task<ActivityMonitorOverviewSample> ReadOverviewAsync(CancellationToken cancellationToken = default)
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
    }

    public ValueTask DisposeAsync() => connection.DisposeAsync();
}
