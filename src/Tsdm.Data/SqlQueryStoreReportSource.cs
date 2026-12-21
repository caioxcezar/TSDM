using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;
using Tsdm.Core;

namespace Tsdm.Data;

/// <summary>Reads a database's Query Store for the report views. Each read or write opens its own connection in the
/// database; reads only select from the Query Store catalog views and the only writes force or unforce a plan
/// (P2-015 §7.2, §7.4, §9).</summary>
internal sealed class SqlQueryStoreReportSource(
    Func<CancellationToken, Task<SqlConnection>> openConnection,
    string database) : IQueryStoreReportSource
{
    public Task<IReadOnlyList<QueryStoreTopQuery>> LoadTopQueriesAsync(QueryStoreReportOptions options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        var compares = options.ComparesHistory;
        return ReadAsync(QueryStore.BuildReportSql(options), command =>
        {
            command.Parameters.Add("@top", SqlDbType.Int).Value = Math.Clamp(options.TopCount, 1, QueryStore.MaxTopCount);
            command.Parameters.Add("@min_plans", SqlDbType.Int).Value = Math.Max(1, options.MinPlanCount);
            command.Parameters.Add("@minutes", SqlDbType.Int).Value = options.Interval.Minutes;
            if (compares)
                command.Parameters.Add("@history_minutes", SqlDbType.Int).Value = options.HistoryInterval!.Minutes;
            BindWaitCategory(command, options);
        }, reader => new QueryStoreTopQuery(
            QueryId: Convert.ToInt64(reader.GetValue(0), CultureInfo.InvariantCulture),
            Value: Number(reader, 1) ?? 0,
            ExecutionCount: reader.IsDBNull(2) ? 0 : Convert.ToInt64(reader.GetValue(2), CultureInfo.InvariantCulture),
            PlanCount: Convert.ToInt32(reader.GetValue(3), CultureInfo.InvariantCulture),
            ObjectName: reader.IsDBNull(4) ? null : reader.GetString(4),
            RecentValue: compares ? Number(reader, 5) ?? 0 : null,
            HistoryValue: compares ? Number(reader, 6) ?? 0 : null), cancellationToken);

        static double? Number(SqlDataReader reader, int ordinal) =>
            reader.IsDBNull(ordinal) ? null : Convert.ToDouble(reader.GetValue(ordinal), CultureInfo.InvariantCulture);
    }

    public Task<IReadOnlyList<QueryStorePlanPoint>> LoadPlanSummaryAsync(long queryId, QueryStoreReportOptions options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        return ReadAsync(QueryStore.BuildPlanSummarySql(options), command =>
        {
            command.Parameters.Add("@query_id", SqlDbType.BigInt).Value = queryId;
            command.Parameters.Add("@minutes", SqlDbType.Int).Value = options.PlanSummaryMinutes;
            BindWaitCategory(command, options);
        }, reader => new QueryStorePlanPoint(
            PlanId: Convert.ToInt64(reader.GetValue(0), CultureInfo.InvariantCulture),
            IntervalStart: reader.GetDateTimeOffset(1),
            Value: reader.IsDBNull(2) ? 0 : Convert.ToDouble(reader.GetValue(2), CultureInfo.InvariantCulture),
            ExecutionCount: reader.IsDBNull(3) ? 0 : Convert.ToInt64(reader.GetValue(3), CultureInfo.InvariantCulture),
            IsForced: !reader.IsDBNull(4) && Convert.ToInt32(reader.GetValue(4), CultureInfo.InvariantCulture) == 1),
            cancellationToken);
    }

    public Task<IReadOnlyList<QueryStoreWaitCategory>> LoadWaitCategoriesAsync(QueryStoreReportOptions options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        return ReadAsync(QueryStore.BuildWaitCategoriesSql(options),
            command => command.Parameters.Add("@minutes", SqlDbType.Int).Value = options.Interval.Minutes,
            reader => new QueryStoreWaitCategory(
                reader.IsDBNull(0) ? string.Empty : reader.GetString(0),
                reader.IsDBNull(1) ? 0 : Convert.ToDouble(reader.GetValue(1), CultureInfo.InvariantCulture)),
            cancellationToken);
    }

    public Task<IReadOnlyList<QueryStoreTopQuery>> LoadForcedPlanQueriesAsync(CancellationToken cancellationToken) =>
        ReadAsync(QueryStore.ForcedPlanQueriesSql, _ => { }, reader => new QueryStoreTopQuery(
            QueryId: Convert.ToInt64(reader.GetValue(0), CultureInfo.InvariantCulture),
            Value: 0,
            ExecutionCount: 0,
            PlanCount: Convert.ToInt32(reader.GetValue(3), CultureInfo.InvariantCulture),
            ObjectName: reader.IsDBNull(2) ? null : reader.GetString(2),
            ForcedPlanId: Convert.ToInt64(reader.GetValue(1), CultureInfo.InvariantCulture),
            ForceFailureCount: reader.IsDBNull(4) ? 0 : Convert.ToInt64(reader.GetValue(4), CultureInfo.InvariantCulture),
            LastForceFailure: reader.IsDBNull(5) ? null : reader.GetString(5)), cancellationToken);

    public Task<IReadOnlyList<QueryStoreConsumptionPoint>> LoadConsumptionAsync(QueryStoreReportOptions options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        return ReadAsync(QueryStore.ConsumptionSql,
            command => command.Parameters.Add("@minutes", SqlDbType.Int).Value = options.Interval.Minutes,
            reader => new QueryStoreConsumptionPoint(
                IntervalStart: reader.GetDateTimeOffset(0),
                DurationMs: Convert.ToDouble(reader.GetValue(1), CultureInfo.InvariantCulture),
                ExecutionCount: Convert.ToInt64(reader.GetValue(2), CultureInfo.InvariantCulture),
                CpuTimeMs: Convert.ToDouble(reader.GetValue(3), CultureInfo.InvariantCulture),
                LogicalReadsKb: Convert.ToDouble(reader.GetValue(4), CultureInfo.InvariantCulture)),
            cancellationToken);
    }

    private static void BindWaitCategory(SqlCommand command, QueryStoreReportOptions options)
    {
        if (QueryStore.FiltersWaitCategory(options))
            command.Parameters.Add("@wait_category", SqlDbType.NVarChar, 60).Value = options.WaitCategory;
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

    public Task ForcePlanAsync(long queryId, long planId, CancellationToken cancellationToken) =>
        ExecuteAsync(QueryStore.ForcePlanSql, queryId, planId, cancellationToken);

    public Task UnforcePlanAsync(long queryId, long planId, CancellationToken cancellationToken) =>
        ExecuteAsync(QueryStore.UnforcePlanSql, queryId, planId, cancellationToken);

    private async Task ExecuteAsync(string sql, long queryId, long planId, CancellationToken cancellationToken)
    {
        try
        {
            await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.Parameters.Add("@query_id", SqlDbType.BigInt).Value = queryId;
            command.Parameters.Add("@plan_id", SqlDbType.BigInt).Value = planId;
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (SqlException) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }
    }

    private async Task<SqlConnection> OpenAsync(CancellationToken cancellationToken)
    {
        var connection = await openConnection(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!string.Equals(connection.Database, database, StringComparison.Ordinal))
                await connection.ChangeDatabaseAsync(database, cancellationToken).ConfigureAwait(false);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private async Task<IReadOnlyList<T>> ReadAsync<T>(string sql, Action<SqlCommand> bind, Func<SqlDataReader, T> read,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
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
