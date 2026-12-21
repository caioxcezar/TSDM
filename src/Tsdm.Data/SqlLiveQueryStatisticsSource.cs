using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;
using Tsdm.Core;

namespace Tsdm.Data;

/// <summary>Samples another session's running statement and its per-operator counters from
/// <c>sys.dm_exec_query_profiles</c> on a connection of its own (P2-001 §7.3, §9). The statement plan is read once
/// per statement from <c>sys.dm_exec_text_query_plan</c>.</summary>
public sealed class SqlLiveQueryStatisticsSource : ILiveQueryStatisticsSource
{
    internal const string SampleSql = """
        DECLARE @plan varbinary(64), @start int, @end int;
        SELECT TOP (1) @plan = plan_handle, @start = statement_start_offset, @end = statement_end_offset
        FROM sys.dm_exec_requests
        WHERE session_id = @session AND plan_handle IS NOT NULL
        ORDER BY request_id;
        SELECT @plan, @start, @end;
        SELECT node_id, SUM(row_count), MAX(estimate_row_count), MAX(elapsed_time_ms), SUM(cpu_time_ms),
            MAX(CASE WHEN open_time > 0 THEN 1 ELSE 0 END), MIN(CASE WHEN close_time > 0 THEN 1 ELSE 0 END)
        FROM sys.dm_exec_query_profiles
        WHERE session_id = @session AND plan_handle = @plan
        GROUP BY node_id;
        """;

    internal const string PlanSql = "SELECT query_plan FROM sys.dm_exec_text_query_plan(@plan, @start, @end);";

    private readonly Func<CancellationToken, Task<SqlConnection>> _open;
    private readonly Dictionary<string, string> _plans = new(StringComparer.Ordinal);
    private SqlConnection? _connection;

    public SqlLiveQueryStatisticsSource(Func<CancellationToken, Task<SqlConnection>> open)
    {
        ArgumentNullException.ThrowIfNull(open);
        _open = open;
    }

    public async Task<LiveQuerySample?> SampleAsync(int sessionId, CancellationToken cancellationToken = default)
    {
        var connection = _connection ??= await _open(cancellationToken).ConfigureAwait(false);
        byte[] plan;
        int start, end;
        List<LiveOperatorCounters> operators = [];
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = SampleSql;
            command.Parameters.Add(new SqlParameter("@session", SqlDbType.Int) { Value = sessionId });
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false) || reader.IsDBNull(0))
            {
                // Without VIEW SERVER STATE (VIEW SERVER PERFORMANCE STATE on 2022+) the other session's request
                // is invisible, so the denial on sys.dm_exec_query_profiles is the only sign; SqlClient raises it
                // only when that result is read, and dropping it would sample the run as idle forever.
                while (await reader.NextResultAsync(cancellationToken).ConfigureAwait(false))
                {
                }
                return null;
            }
            plan = (byte[])reader.GetValue(0);
            start = reader.IsDBNull(1) ? 0 : reader.GetInt32(1);
            end = reader.IsDBNull(2) ? -1 : reader.GetInt32(2);
            await reader.NextResultAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                operators.Add(new LiveOperatorCounters(
                    reader.GetInt32(0),
                    Long(reader, 1),
                    Long(reader, 2),
                    Long(reader, 3),
                    Long(reader, 4),
                    Long(reader, 5) > 0,
                    Long(reader, 6) > 0));
            }
        }

        var key = string.Create(CultureInfo.InvariantCulture, $"{Convert.ToHexString(plan)}:{start}:{end}");
        // A plan the server could not return yet is read again on the next sample.
        if (!_plans.TryGetValue(key, out string? xml))
        {
            xml = await ReadPlanAsync(connection, plan, start, end, cancellationToken).ConfigureAwait(false);
            if (xml is not null)
                _plans[key] = xml;
        }
        return new LiveQuerySample(key, xml, operators);
    }

    private static async Task<string?> ReadPlanAsync(SqlConnection connection, byte[] plan, int start, int end,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = PlanSql;
        command.Parameters.Add(new SqlParameter("@plan", SqlDbType.VarBinary, 64) { Value = plan });
        command.Parameters.Add(new SqlParameter("@start", SqlDbType.Int) { Value = start });
        command.Parameters.Add(new SqlParameter("@end", SqlDbType.Int) { Value = end });
        var value = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return value as string;
    }

    private static long Long(SqlDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? 0 : Convert.ToInt64(reader.GetValue(ordinal), CultureInfo.InvariantCulture);

    public async ValueTask DisposeAsync()
    {
        if (_connection is { } connection)
        {
            _connection = null;
            await connection.DisposeAsync().ConfigureAwait(false);
        }
    }
}
