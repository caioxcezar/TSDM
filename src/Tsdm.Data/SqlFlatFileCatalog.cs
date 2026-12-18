using System.Data;
using Microsoft.Data.SqlClient;
using Tsdm.Core;

namespace Tsdm.Data;

internal sealed class SqlFlatFileCatalog(
    string database, Func<CancellationToken, Task<SqlConnection>> openConnection) : IFlatFileCatalog
{
    private const int BatchSize = 10_000;

    public async Task<IReadOnlyList<string>> ReadSchemasAsync(CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT name FROM sys.schemas ORDER BY name;";
        var schemas = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            schemas.Add(reader.GetString(0));

        return schemas;
    }

    public async Task<bool> IsTableNameAvailableAsync(string schema, string table, CancellationToken cancellationToken)
    {
        if (!FlatFileImport.IsValidTableName(table) || !FlatFileImport.IsValidTableName(schema))
            return false;

        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT CONVERT(bit, CASE
                WHEN SCHEMA_ID(@schema) IS NULL OR EXISTS (
                    SELECT 1 FROM sys.tables WHERE schema_id = SCHEMA_ID(@schema) AND name = @table
                ) THEN 0 ELSE 1 END);
            """;
        command.Parameters.Add("@schema", SqlDbType.NVarChar, 128).Value = schema;
        command.Parameters.Add("@table", SqlDbType.NVarChar, 128).Value = table;
        return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is true;
    }

    public async Task ImportAsync(FlatFileImportRequest request, Action<long> reportRows, CancellationToken cancellationToken)
    {
        var columns = request.Columns.ToArray();
        if (!FlatFileImport.IsValidTableName(request.Table) || !FlatFileImport.IsValidTableName(request.Schema) ||
            columns.Length != request.Sample.Columns.Count || !FlatFileImport.AreValidColumns(columns))
            throw new ArgumentException(null, nameof(request));

        var target = $"{ObjectExplorerSession.QuoteIdentifier(request.Schema)}.{ObjectExplorerSession.QuoteIdentifier(request.Table)}";
        var names = columns.Select(column => ObjectExplorerSession.QuoteIdentifier(column.Name)).ToArray();
        var types = columns.Select(column =>
        {
            TableDesignerDataTypeCatalog.TryParse(column.SqlType, out var type);
            return type;
        }).ToArray();
        var definitions = columns.Select((column, index) =>
            $"{names[index]} {types[index].FormattedText} {(column.AllowNulls ? "NULL" : "NOT NULL")}").ToList();
        var key = names.Where((_, index) => columns[index].PrimaryKey).ToArray();
        if (key.Length > 0)
            definitions.Add($"PRIMARY KEY ({string.Join(", ", key)})");

        const string staging = "#TsdmFlatFileRows";
        var sources = columns.Select((_, index) => FormattableString.Invariant($"[c{index}]")).ToArray();
        var stagingTypes = sources.Select(source => $"{source} nvarchar(max) COLLATE DATABASE_DEFAULT NULL");
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"""
            SET XACT_ABORT OFF;
            SET ANSI_WARNINGS ON;
            SET DATEFORMAT mdy;
            CREATE TABLE {target} ({string.Join(", ", definitions)});
            CREATE TABLE {staging} ([row] int NOT NULL PRIMARY KEY, {string.Join(", ", stagingTypes)});
            """;
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);

        using var buffer = new DataTable { Locale = System.Globalization.CultureInfo.InvariantCulture };
        buffer.Columns.Add("row", typeof(int));
        foreach (var source in sources)
            buffer.Columns.Add(source, typeof(string));

        using var bulk = new SqlBulkCopy(connection, SqlBulkCopyOptions.TableLock, transaction)
        {
            DestinationTableName = staging,
            BatchSize = BatchSize
        };
        var insertable = Enumerable.Range(0, columns.Length)
            .Where(index => types[index].BaseType is not ("timestamp" or "rowversion")).ToArray();
        var converted = types.Select((type, index) => ConvertSource(sources[index], type)).ToArray();
        var checks = new List<string>();
        foreach (int index in insertable)
        {
            var source = sources[index];
            var type = types[index];
            if (!columns[index].AllowNulls)
                checks.Add($"{source} IS NULL");
            if (converted[index] != source)
                checks.Add($"({source} IS NOT NULL AND {converted[index]} IS NULL)");
            if (type.BaseType is "char" or "varchar" && type.Length is { } length)
                checks.Add(FormattableString.Invariant($"DATALENGTH({converted[index]}) > {length}"));
        }
        await using var validate = connection.CreateCommand();
        validate.Transaction = transaction;
        if (checks.Count > 0)
            validate.CommandText = $"SELECT MIN([row]) FROM {staging} WHERE {string.Join(" OR ", checks)};";

        await using var insert = connection.CreateCommand();
        insert.Transaction = transaction;
        insert.CommandText = insertable.Length == 0 ? $"INSERT INTO {target} DEFAULT VALUES;" : $"""
            INSERT INTO {target} ({string.Join(", ", insertable.Select(index => names[index]))})
            SELECT {string.Join(", ", insertable.Select(index => converted[index]))}
            FROM {staging} WHERE [row] >= @first AND [row] < @end;
            """;
        var first = insert.Parameters.Add("@first", SqlDbType.Int);
        var end = insert.Parameters.Add("@end", SqlDbType.Int);
        command.CommandText = $"TRUNCATE TABLE {staging};";
        long imported = 0;
        foreach (var batch in request.Sample.ReadRows(request.Path, cancellationToken).Chunk(BatchSize))
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (int row = 0; row < batch.Length; row++)
            {
                var values = buffer.NewRow();
                values[0] = row;
                for (int column = 0; column < columns.Length; column++)
                {
                    var value = batch[row][column];
                    if (!string.IsNullOrWhiteSpace(value) && WouldLoseData(value, types[column]))
                        throw new FlatFileRowException(imported + row + 1, batch[row]);
                    values[column + 1] = string.IsNullOrWhiteSpace(value) ? DBNull.Value : value;
                }
                buffer.Rows.Add(values);
            }

            if (insertable.Length == 0)
            {
                for (int row = 0; row < batch.Length; row++)
                    await insert.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }
            else
            {
                await bulk.WriteToServerAsync(buffer, cancellationToken).ConfigureAwait(false);
                // A throwing conversion in an INSERT can invalidate the whole SQL transaction.
                // Check conversions before inserting so Results can still name the rejected record.
                if (checks.Count > 0 && await validate.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is int rejected)
                    throw new FlatFileRowException(imported + rejected + 1, batch[rejected]);
                await InsertRangeAsync(batch, 0, batch.Length).ConfigureAwait(false);
                await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }
            buffer.Clear();
            imported += batch.Length;
            reportRows(imported);
        }

        cancellationToken.ThrowIfCancellationRequested();
        await transaction.CommitAsync(CancellationToken.None).ConfigureAwait(false);

        async Task InsertRangeAsync(string[][] batch, int start, int count)
        {
            first.Value = start;
            end.Value = start + count;
            try
            {
                await insert.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (SqlException error) when (error.Number is 1946 or 2601 or 2627 && !cancellationToken.IsCancellationRequested)
            {
                if (count == 1)
                    throw new FlatFileRowException(imported + start + 1, batch[start], error);

                // A failed INSERT is atomic. Reapply smaller ranges in source order so a duplicate
                // key identifies the later record. An escaping exception rolls back every range.
                int half = count / 2;
                await InsertRangeAsync(batch, start, half).ConfigureAwait(false);
                await InsertRangeAsync(batch, start + half, count - half).ConfigureAwait(false);
            }
        }
    }

    // SQL Server can truncate these inputs without raising an error during conversion.
    private static bool WouldLoseData(string value, TableDesignerDataTypeSpec type) => type.BaseType switch
    {
        "timestamp" or "rowversion" => true,
        "nchar" or "nvarchar" => value.Length > type.Length,
        "binary" or "varbinary" => (value.Length - 2) / 2 > type.Length,
        "sysname" => value.Length > 128,
        "sql_variant" => value.Length > 4000,
        "uniqueidentifier" => !Guid.TryParse(value, out _),
        _ => false
    };

    private static string ConvertSource(string source, TableDesignerDataTypeSpec type) => type.BaseType switch
    {
        "binary" or "varbinary" or "image" => $"TRY_CONVERT(varbinary(max), {source}, 1)",
        "char" or "varchar" or "text" => $"CONVERT(varchar(max), {source})",
        "sql_variant" => $"CONVERT(nvarchar(4000), {source})",
        "nchar" or "nvarchar" or "ntext" or "sysname" => source,
        "xml" or "geometry" or "geography" or "hierarchyid" => $"TRY_CONVERT({type.FormattedText}, {source})",
        // Scalar conversions can throw on nvarchar(max) inputs longer than 4,000 characters,
        // even with TRY_CONVERT. Bound the argument without accepting a truncated value.
        _ => $"TRY_CONVERT({type.FormattedText}, CASE WHEN DATALENGTH({source}) <= 8000 THEN CONVERT(nvarchar(4000), {source}) END)"
    };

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
}
