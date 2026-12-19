using System.Data;
using Microsoft.Data.SqlClient;
using Tsdm.Core;

namespace Tsdm.Data;

/// <summary>Runs a declarative standard report on a dedicated connection in the node's context
/// (P2-016 §7 Behavior 1–4).</summary>
public static class SqlReportRunner
{
    /// <summary>SQL Server errors that mean the login lacks a permission the report needs: 229 object
    /// permission denied, 262 statement permission denied in the database, 297 no permission for the
    /// action, 300 server-level permission (VIEW SERVER STATE and its 2022 split) denied, 371 the 2025
    /// form of that denial (external policy action or permission), 916 cannot access the database under
    /// the current security context.</summary>
    internal static readonly IReadOnlySet<int> PermissionErrors = new HashSet<int> { 229, 262, 297, 300, 371, 916, 8189 };

    /// <summary>Opens a connection through <paramref name="openConnection"/>, runs every query of
    /// <paramref name="definition"/> inside a transaction that is always rolled back, so a report can never
    /// modify data, and closes the connection. A permission error becomes
    /// <see cref="ReportOutcome.PermissionDenied"/>; other errors propagate.</summary>
    public static async Task<ReportData> RunAsync(
        ReportDefinition definition,
        ReportContext context,
        Func<CancellationToken, Task<SqlConnection>> openConnection,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(openConnection);
        if (definition.Scope == ReportScope.Database && string.IsNullOrEmpty(context.Database))
            throw new ArgumentException("A database report needs a database.", nameof(context));

        var timestamp = DateTime.Now;
        try
        {
            await using var connection = await openConnection(cancellationToken).ConfigureAwait(false);
            if (definition.Scope == ReportScope.Database &&
                !string.Equals(connection.Database, context.Database, StringComparison.Ordinal))
                await connection.ChangeDatabaseAsync(context.Database!, cancellationToken).ConfigureAwait(false);

            var tables = new Dictionary<string, ReportTable>(StringComparer.Ordinal);
            await using var transaction = (SqlTransaction)await connection
                .BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken).ConfigureAwait(false);
            try
            {
                foreach (var query in definition.Queries)
                    tables[query.Name] = await ReadAsync(connection, transaction, definition, context, query, cancellationToken)
                        .ConfigureAwait(false);
            }
            finally
            {
                if (transaction.Connection != null)
                    await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
            }
            return new ReportData(timestamp, tables);
        }
        catch (SqlException) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }
        catch (SqlException error) when (IsPermissionError(error))
        {
            return ReportData.Denied(timestamp, error.Message);
        }
    }

    internal static bool IsPermissionError(SqlException error) =>
        error.Errors.Cast<SqlError>().Any(entry => PermissionErrors.Contains(entry.Number));

    private static async Task<ReportTable> ReadAsync(SqlConnection connection, SqlTransaction transaction,
        ReportDefinition definition, ReportContext context, ReportQuery query, CancellationToken cancellationToken)
    {
        await using var command = new SqlCommand(query.Sql, connection, transaction) { CommandTimeout = 0 };
        foreach (var parameter in definition.Parameters)
        {
            var value = parameter == ReportParameters.DatabaseName ? context.Database : context.Server;
            command.Parameters.Add(new SqlParameter("@" + parameter, SqlDbType.NVarChar, 128) { Value = (object?)value ?? DBNull.Value });
        }

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var columns = Enumerable.Range(0, reader.FieldCount).Select(reader.GetName).ToArray();
        var rows = new List<IReadOnlyList<object?>>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var values = new object?[columns.Length];
            for (var i = 0; i < values.Length; i++)
                values[i] = await reader.IsDBNullAsync(i, cancellationToken).ConfigureAwait(false) ? null : reader.GetValue(i);
            rows.Add(values);
        }
        return new ReportTable(columns, rows);
    }
}
