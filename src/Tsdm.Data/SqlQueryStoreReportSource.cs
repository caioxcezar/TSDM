using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;
using Tsdm.Core;

namespace Tsdm.Data;

/// <summary>Reads a database's Query Store for the report views. Each read opens its own connection in the
/// database and only selects from the Query Store catalog views (P2-015 §7.2, §7.4, §9).</summary>
internal sealed class SqlQueryStoreReportSource(
    Func<CancellationToken, Task<SqlConnection>> openConnection,
    string database) : IQueryStoreReportSource
{
    public Task<IReadOnlyList<QueryStoreTopQuery>> LoadTopQueriesAsync(QueryStoreReportOptions options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        return ReadAsync(QueryStore.BuildTopQueriesSql(options), command =>
        {
            command.Parameters.Add("@top", SqlDbType.Int).Value = Math.Clamp(options.TopCount, 1, QueryStore.MaxTopCount);
            command.Parameters.Add("@min_plans", SqlDbType.Int).Value = Math.Max(1, options.MinPlanCount);
            command.Parameters.Add("@minutes", SqlDbType.Int).Value = options.Interval.Minutes;
        }, reader => new QueryStoreTopQuery(
            QueryId: Convert.ToInt64(reader.GetValue(0), CultureInfo.InvariantCulture),
            Value: reader.IsDBNull(1) ? 0 : Convert.ToDouble(reader.GetValue(1), CultureInfo.InvariantCulture),
            ExecutionCount: reader.IsDBNull(2) ? 0 : Convert.ToInt64(reader.GetValue(2), CultureInfo.InvariantCulture),
            PlanCount: Convert.ToInt32(reader.GetValue(3), CultureInfo.InvariantCulture),
            ObjectName: reader.IsDBNull(4) ? null : reader.GetString(4)), cancellationToken);
    }

    public Task<IReadOnlyList<QueryStorePlanPoint>> LoadPlanSummaryAsync(long queryId, QueryStoreReportOptions options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        return ReadAsync(QueryStore.BuildPlanSummarySql(options), command =>
        {
            command.Parameters.Add("@query_id", SqlDbType.BigInt).Value = queryId;
            command.Parameters.Add("@minutes", SqlDbType.Int).Value = options.Interval.Minutes;
        }, reader => new QueryStorePlanPoint(
            PlanId: Convert.ToInt64(reader.GetValue(0), CultureInfo.InvariantCulture),
            IntervalStart: reader.GetDateTimeOffset(1),
            Value: reader.IsDBNull(2) ? 0 : Convert.ToDouble(reader.GetValue(2), CultureInfo.InvariantCulture),
            ExecutionCount: reader.IsDBNull(3) ? 0 : Convert.ToInt64(reader.GetValue(3), CultureInfo.InvariantCulture),
            IsForced: !reader.IsDBNull(4) && Convert.ToInt32(reader.GetValue(4), CultureInfo.InvariantCulture) == 1),
            cancellationToken);
    }

    public async Task<string?> LoadPlanXmlAsync(long planId, CancellationToken cancellationToken)
    {
        var rows = await ReadAsync(QueryStore.PlanXmlSql,
            command => command.Parameters.Add("@plan_id", SqlDbType.BigInt).Value = planId,
            reader => reader.IsDBNull(0) ? null : reader.GetString(0), cancellationToken).ConfigureAwait(false);
        return rows.FirstOrDefault();
    }

    public async Task<string?> LoadQueryTextAsync(long queryId, CancellationToken cancellationToken)
    {
        var rows = await ReadAsync(QueryStore.QueryTextSql,
            command => command.Parameters.Add("@query_id", SqlDbType.BigInt).Value = queryId,
            reader => reader.IsDBNull(0) ? null : reader.GetString(0), cancellationToken).ConfigureAwait(false);
        return rows.FirstOrDefault();
    }

    private async Task<IReadOnlyList<T>> ReadAsync<T>(string sql, Action<SqlCommand> bind, Func<SqlDataReader, T> read,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var connection = await openConnection(cancellationToken).ConfigureAwait(false);
            if (!string.Equals(connection.Database, database, StringComparison.Ordinal))
                await connection.ChangeDatabaseAsync(database, cancellationToken).ConfigureAwait(false);
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            bind(command);
            var rows = new List<T>();
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                rows.Add(read(reader));
            return rows;
        }
        catch (SqlException) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }
    }
}
