using System.Data;
using Microsoft.Data.SqlClient;
using Tsdm.Core;

namespace Tsdm.Data;

/// <summary>The database side of the Import and Export Wizard (P2-010 §9) for one server and database.</summary>
public sealed class SqlImportExportCatalog(string database, Func<CancellationToken, Task<SqlConnection>> openConnection)
    : IImportExportCatalog
{
    public async Task<IReadOnlyList<ImportExportTable>> ListTablesAndViewsAsync(CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT s.name, t.name, CONVERT(bit, 0) FROM sys.tables AS t JOIN sys.schemas AS s ON s.schema_id = t.schema_id
            WHERE t.is_ms_shipped = 0
            UNION ALL
            SELECT s.name, v.name, CONVERT(bit, 1) FROM sys.views AS v JOIN sys.schemas AS s ON s.schema_id = v.schema_id
            WHERE v.is_ms_shipped = 0
            ORDER BY 1, 2;
            """;
        var tables = new List<ImportExportTable>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            tables.Add(new ImportExportTable(reader.GetString(0), reader.GetString(1), reader.GetBoolean(2)));
        return tables;
    }

    public async Task<ImportExportParseResult> ParseQueryAsync(string query, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(query);
        IReadOnlyList<ImportExportColumn> columns;
        try
        {
            columns = await DescribeFirstResultSetAsync(query, cancellationToken).ConfigureAwait(false);
        }
        catch (SqlException error) when (!cancellationToken.IsCancellationRequested)
        {
            return ImportExportParseResult.Failed(error.Message);
        }

        // A statement without a result set (for example UPDATE) has nothing to copy.
        return columns.Count == 0 ? ImportExportParseResult.NoResultSet : new ImportExportParseResult(columns);
    }

    public Task<IReadOnlyList<ImportExportColumn>> DescribeAsync(ImportExportSource source, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        return DescribeFirstResultSetAsync(source.SelectStatement, cancellationToken);
    }

    /// <summary>Describes the first result set through <c>sys.sp_describe_first_result_set</c> (P2-010 §9 Query
    /// parse), skipping hidden browse-mode columns.</summary>
    private async Task<IReadOnlyList<ImportExportColumn>> DescribeFirstResultSetAsync(string statement,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "sys.sp_describe_first_result_set";
        command.CommandType = CommandType.StoredProcedure;
        command.CommandTimeout = ImportExportSource.ParseTimeoutSeconds;
        command.Parameters.Add("@tsql", SqlDbType.NVarChar, -1).Value = statement;
        var columns = new List<ImportExportColumn>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var hidden = reader.GetOrdinal("is_hidden");
        var name = reader.GetOrdinal("name");
        var type = reader.GetOrdinal("system_type_name");
        var nullable = reader.GetOrdinal("is_nullable");
        var identity = reader.GetOrdinal("is_identity_column");
        var computed = reader.GetOrdinal("is_computed_column");
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            if (reader.GetBoolean(hidden))
                continue;
            columns.Add(new ImportExportColumn(
                reader.IsDBNull(name) ? string.Empty : reader.GetString(name),
                reader.IsDBNull(type) ? string.Empty : reader.GetString(type),
                reader.IsDBNull(nullable) ? null : reader.GetBoolean(nullable),
                !reader.IsDBNull(identity) && reader.GetBoolean(identity),
                !reader.IsDBNull(computed) && reader.GetBoolean(computed)));
        }
        return columns;
    }

    public async Task<long> ReadAsync(ImportExportSource source, int? maxRows,
        Action<IReadOnlyList<ImportExportColumn>> onColumns, Action<object?[]> onRow, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(onColumns);
        ArgumentNullException.ThrowIfNull(onRow);
        if (maxRows is < 0)
            throw new ArgumentOutOfRangeException(nameof(maxRows));

        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = source.SelectStatement;
        command.CommandTimeout = 0;
        await using var reader = await command.ExecuteReaderAsync(CommandBehavior.SequentialAccess, cancellationToken)
            .ConfigureAwait(false);
        // The first statement that returns columns is the source; row counts of earlier statements are skipped.
        while (reader.FieldCount == 0)
        {
            if (!await reader.NextResultAsync(cancellationToken).ConfigureAwait(false))
            {
                onColumns([]);
                return 0;
            }
        }

        var columns = new ImportExportColumn[reader.FieldCount];
        for (var index = 0; index < columns.Length; index++)
            columns[index] = new ImportExportColumn(reader.GetName(index), reader.GetDataTypeName(index));
        onColumns(columns);

        long rows = 0;
        while ((maxRows is null || rows < maxRows) && await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var values = new object?[columns.Length];
            for (var index = 0; index < values.Length; index++)
            {
                var value = await reader.IsDBNullAsync(index, cancellationToken).ConfigureAwait(false)
                    ? null
                    : reader.GetValue(index);
                values[index] = value;
            }
            onRow(values);
            rows++;
        }

        // Preview stops early: cancel the rest of the result instead of draining it.
        if (maxRows is not null && rows == maxRows)
            command.Cancel();
        return rows;
    }

    public async Task<IImportExportDestinationSession> OpenDestinationAsync(CancellationToken cancellationToken)
    {
        var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var transaction = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            return new SqlImportExportDestinationSession(connection, transaction);
        }
        catch
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private async Task<SqlConnection> OpenAsync(CancellationToken cancellationToken)
    {
        var connection = await openConnection(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!string.Equals(database, connection.Database, StringComparison.Ordinal))
                await connection.ChangeDatabaseAsync(database, cancellationToken).ConfigureAwait(false);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private sealed class SqlImportExportDestinationSession(SqlConnection connection, SqlTransaction transaction)
        : IImportExportDestinationSession
    {
        private bool _completed;

        public async Task ExecuteNonQueryAsync(string sql, CancellationToken cancellationToken)
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = sql;
            command.CommandTimeout = 0;
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        public async Task WriteBatchAsync(ImportExportTable destination, IReadOnlyList<ImportExportColumnMapping> columns,
            IReadOnlyList<object?[]> rows, bool enableIdentityInsert, CancellationToken cancellationToken)
        {
            if (rows.Count == 0)
                return;

            using var buffer = new DataTable { Locale = System.Globalization.CultureInfo.InvariantCulture };
            for (var i = 0; i < columns.Count; i++)
                buffer.Columns.Add(FormattableString.Invariant($"c{i}"), ResolveClrType(columns[i].Type));

            foreach (var row in rows)
            {
                var dataRow = buffer.NewRow();
                for (var i = 0; i < columns.Count; i++)
                    dataRow[i] = row[i] ?? DBNull.Value;
                buffer.Rows.Add(dataRow);
            }

            var options = enableIdentityInsert ? SqlBulkCopyOptions.KeepIdentity : SqlBulkCopyOptions.Default;
            using var bulk = new SqlBulkCopy(connection, options, transaction)
            {
                DestinationTableName = destination.DisplayName,
                BatchSize = rows.Count,
                BulkCopyTimeout = 0
            };
            for (var i = 0; i < columns.Count; i++)
                bulk.ColumnMappings.Add(i, columns[i].Destination!);

            await bulk.WriteToServerAsync(buffer, cancellationToken).ConfigureAwait(false);
        }

        public async Task CommitAsync(CancellationToken cancellationToken)
        {
            if (_completed)
                return;
            _completed = true;
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }

        public async Task RollbackAsync(CancellationToken cancellationToken)
        {
            if (_completed)
                return;
            _completed = true;
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
        }

        public async ValueTask DisposeAsync()
        {
            await transaction.DisposeAsync().ConfigureAwait(false);
            await connection.DisposeAsync().ConfigureAwait(false);
        }

        private static Type ResolveClrType(string sqlType)
        {
            if (!TableDesignerDataTypeCatalog.TryParse(sqlType, out var spec))
                return typeof(object);

            return spec.BaseType switch
            {
                "tinyint" => typeof(byte),
                "smallint" => typeof(short),
                "int" => typeof(int),
                "bigint" => typeof(long),
                "bit" => typeof(bool),
                "decimal" or "numeric" or "money" or "smallmoney" => typeof(decimal),
                "float" => typeof(double),
                "real" => typeof(float),
                "date" or "datetime" or "datetime2" or "smalldatetime" => typeof(DateTime),
                "datetimeoffset" => typeof(DateTimeOffset),
                "time" => typeof(TimeSpan),
                "uniqueidentifier" => typeof(Guid),
                "binary" or "varbinary" or "image" => typeof(byte[]),
                "char" or "varchar" or "text" or "nchar" or "nvarchar" or "ntext" or "sysname" or "xml" => typeof(string),
                _ => typeof(object)
            };
        }
    }
}
