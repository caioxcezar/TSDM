using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;
using Tsdm.Core;

namespace Tsdm.Data;

/// <summary>SqlClient session that applies Table Designer saves in one transaction (DLG-008 §7 10, §9).</summary>
public sealed partial class SqlTableDesignerSession(SqlConnection connection) : ITableDesignerSession
{
    private readonly SqlConnection _connection = connection ?? throw new ArgumentNullException(nameof(connection));

    public async Task<TableDesignerTable?> LoadTableAsync(
        string schemaName,
        string tableName,
        CancellationToken cancellationToken = default)
    {
        await using var command = _connection.CreateCommand();
        command.CommandText = """
            DECLARE @tableId int = OBJECT_ID(QUOTENAME(@schema) + N'.' + QUOTENAME(@table));

            SELECT CONVERT(bit, CASE WHEN t.is_memory_optimized = 1 OR t.temporal_type <> 0
                OR t.is_node = 1 OR t.is_edge = 1 OR t.is_external = 1
                OR EXISTS (SELECT 1 FROM sys.columns AS c WHERE c.object_id = t.object_id
                    AND (c.generated_always_type <> 0 OR c.is_hidden = 1 OR c.is_filestream = 1
                        OR c.xml_collection_id <> 0 OR c.encryption_type IS NOT NULL OR c.is_column_set = 1))
                THEN 1 ELSE 0 END)
            FROM sys.tables AS t WHERE t.object_id = @tableId;

            SELECT c.name, ty.name, SCHEMA_NAME(ty.schema_id), ty.is_user_defined,
                c.max_length, c.precision, c.scale, c.is_nullable,
                COALESCE(dc.definition, OBJECT_NAME(NULLIF(c.default_object_id, 0)), N''), dc.name,
                NULLIF(c.collation_name, CONVERT(sysname, DATABASEPROPERTYEX(DB_NAME(), 'Collation'))),
                cc.definition, cc.is_persisted, TRY_CONVERT(nvarchar(4000), ep.value),
                c.is_identity, TRY_CONVERT(bigint, ic.seed_value), TRY_CONVERT(bigint, ic.increment_value),
                c.is_sparse, c.is_rowguidcol,
                CONVERT(bit, CASE WHEN dc.object_id IS NULL AND c.default_object_id <> 0 THEN 1 ELSE 0 END),
                CONVERT(bit, CASE WHEN ep.major_id IS NULL THEN 0 ELSE 1 END)
            FROM sys.columns AS c
            JOIN sys.types AS ty ON ty.user_type_id = c.user_type_id
            LEFT JOIN sys.default_constraints AS dc ON dc.object_id = c.default_object_id
            LEFT JOIN sys.computed_columns AS cc ON cc.object_id = c.object_id AND cc.column_id = c.column_id
            LEFT JOIN sys.identity_columns AS ic ON ic.object_id = c.object_id AND ic.column_id = c.column_id
            LEFT JOIN sys.extended_properties AS ep ON ep.class = 1 AND ep.major_id = c.object_id
                AND ep.minor_id = c.column_id AND ep.name = N'MS_Description'
            WHERE c.object_id = @tableId
            ORDER BY c.column_id;

            SELECT k.name, c.name
            FROM sys.key_constraints AS k
            JOIN sys.index_columns AS ic ON ic.object_id = k.parent_object_id AND ic.index_id = k.unique_index_id
            JOIN sys.columns AS c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
            WHERE k.parent_object_id = @tableId AND k.type = 'PK' AND ic.key_ordinal > 0
            ORDER BY ic.key_ordinal;

            SELECT ty.name, SCHEMA_NAME(ty.schema_id)
            FROM sys.types AS ty WHERE ty.is_user_defined = 1 AND ty.is_table_type = 0
            ORDER BY ty.name, ty.schema_id;
            """;
        command.Parameters.Add("@schema", SqlDbType.NVarChar, 128).Value = schemaName;
        command.Parameters.Add("@table", SqlDbType.NVarChar, 128).Value = tableName;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            return null;

        var readOnly = reader.GetBoolean(0);
        await reader.NextResultAsync(cancellationToken).ConfigureAwait(false);
        var columns = new List<TableDesignerColumnDefinition>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var identity = reader.GetBoolean(14);
            readOnly |= identity && (reader.IsDBNull(15) || reader.IsDBNull(16));
            columns.Add(new(
                reader.GetString(0), ReadType(reader), reader.GetBoolean(7), reader.GetString(8),
                ReadOptionalString(reader, 9), ReadOptionalString(reader, 10), ReadOptionalString(reader, 11) ?? "",
                !reader.IsDBNull(12) && reader.GetBoolean(12), ReadOptionalString(reader, 13) ?? "", identity,
                reader.IsDBNull(15) ? TableDesignerModel.DefaultIdentityValue : reader.GetInt64(15),
                reader.IsDBNull(16) ? TableDesignerModel.DefaultIdentityValue : reader.GetInt64(16),
                reader.GetBoolean(17), reader.GetBoolean(18), reader.GetBoolean(19), reader.GetBoolean(20)));
        }

        await reader.NextResultAsync(cancellationToken).ConfigureAwait(false);
        string? keyName = null;
        var keyColumns = new List<string>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            keyName ??= reader.GetString(0);
            keyColumns.Add(reader.GetString(1));
        }

        await reader.NextResultAsync(cancellationToken).ConfigureAwait(false);
        var userTypes = new List<string>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            userTypes.Add(TableDesignerDataTypeCatalog.FormatUserDefinedType(reader.GetString(0), reader.GetString(1)));

        readOnly |= columns.Any(column => !TableDesignerDataTypeCatalog.TryParse(column.DataType, out _, userTypes));
        return new(columns, userTypes, keyName, keyColumns, readOnly);
    }

    private static string? ReadOptionalString(SqlDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);

    private static string ReadType(SqlDataReader reader)
    {
        var name = reader.GetString(1);
        if (reader.GetBoolean(3))
            return TableDesignerDataTypeCatalog.FormatUserDefinedType(name, reader.GetString(2));

        var length = reader.GetInt16(4);
        var precision = reader.GetByte(5);
        var scale = reader.GetByte(6);
        return name switch
        {
            "varchar" or "varbinary" or "nvarchar" when length == -1 => $"{name}(MAX)",
            "char" or "varchar" or "binary" or "varbinary" => $"{name}({length.ToString(CultureInfo.InvariantCulture)})",
            "nchar" or "nvarchar" => FormattableString.Invariant($"{name}({length / 2})"),
            "decimal" or "numeric" => FormattableString.Invariant($"{name}({precision}, {scale})"),
            "time" or "datetime2" or "datetimeoffset" => FormattableString.Invariant($"{name}({scale})"),
            _ => name
        };
    }

    public async Task ExecuteInTransactionAsync(
        IReadOnlyList<string> batches,
        int? commandTimeoutSeconds,
        CancellationToken cancellationToken = default)
    {
        await ExecuteInTransactionAsync(batches, commandTimeoutSeconds, null, cancellationToken).ConfigureAwait(false);
    }

    public Task<IReadOnlyDictionary<string, string>> SaveChangesAsync(
        string schemaName,
        string tableName,
        IReadOnlyList<string> batches,
        int? commandTimeoutSeconds,
        CancellationToken cancellationToken = default) =>
        ExecuteInTransactionAsync(batches, commandTimeoutSeconds, (schemaName, tableName), cancellationToken);

    private async Task<IReadOnlyDictionary<string, string>> ExecuteInTransactionAsync(
        IReadOnlyList<string> batches,
        int? commandTimeoutSeconds,
        (string Schema, string Table)? changedTable,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(batches);
        await using var transaction = (SqlTransaction)await _connection.BeginTransactionAsync(cancellationToken)
            .ConfigureAwait(false);
        try
        {
            for (var index = 0; index < batches.Count; index++)
            {
                await using var command = _connection.CreateCommand();
                command.Transaction = transaction;
                command.CommandText = batches[index];
                if (commandTimeoutSeconds is { } timeout)
                    command.CommandTimeout = timeout;
                try
                {
                    await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (SqlException error)
                {
                    throw new TableDesignerBatchException(index, error);
                }
            }

            var defaults = new Dictionary<string, string>(StringComparer.Ordinal);
            if (changedTable is { } table)
            {
                await using var command = _connection.CreateCommand();
                command.Transaction = transaction;
                command.CommandText = """
                    SELECT c.name, dc.name
                    FROM sys.columns AS c
                    JOIN sys.default_constraints AS dc ON dc.object_id = c.default_object_id
                    WHERE c.object_id = OBJECT_ID(QUOTENAME(@schema) + N'.' + QUOTENAME(@table));
                    """;
                command.Parameters.Add("@schema", SqlDbType.NVarChar, 128).Value = table.Schema;
                command.Parameters.Add("@table", SqlDbType.NVarChar, 128).Value = table.Table;
                if (commandTimeoutSeconds is { } timeout)
                    command.CommandTimeout = timeout;

                try
                {
                    await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                    while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                        defaults.Add(reader.GetString(0), reader.GetString(1));
                }
                catch (Exception error) when (error is SqlException or InvalidOperationException)
                {
                    throw new TableDesignerBatchException(batches.Count, error);
                }
            }

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return defaults;
        }
        catch
        {
            try
            {
                await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is InvalidOperationException or SqlException)
            {
                // The server already rolled the transaction back (e.g. a batch-aborting error).
            }

            throw;
        }
    }

    public ValueTask DisposeAsync() => _connection.DisposeAsync();
}
