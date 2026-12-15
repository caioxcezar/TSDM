using System.Data;
using System.Data.SqlTypes;
using System.Globalization;
using System.Text;
using Microsoft.Data.SqlClient;
using Microsoft.SqlServer.Types;
using Tsdm.Core;

namespace Tsdm.Data;

/// <summary>Dedicated SqlClient session for Edit Top Rows metadata discovery, row loading, and optimistic-concurrency updates (OE-007 §7, §9).</summary>
public sealed class SqlEditRowsSession(SqlConnection connection, string schemaName, string tableName) : IEditRowsSession
{
    private const int MaxRepresentableDecimalDigits = 27;

    private readonly SqlConnection _connection = connection ?? throw new ArgumentNullException(nameof(connection));
    private readonly string _schemaName = schemaName ?? throw new ArgumentNullException(nameof(schemaName));
    private readonly string _tableName = tableName ?? throw new ArgumentNullException(nameof(tableName));
    private bool _disposed;

    public int? CommandTimeoutSeconds { get; set; }

    public async Task<EditRowsTableMetadata> LoadMetadataAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        await using var command = CreateCommand("""
            DECLARE @objectId int = OBJECT_ID(QUOTENAME(@schema) + N'.' + QUOTENAME(@table));
            DECLARE @isView bit = CASE WHEN OBJECTPROPERTY(@objectId, 'IsView') = 1 THEN 1 ELSE 0 END;
            DECLARE @viewColumns TABLE (
                name sysname NULL, is_hidden bit NULL, is_updateable bit NULL, is_computed_column bit NULL,
                source_object_id int NULL, source_column sysname NULL
            );
            DECLARE @baseId int;

            IF @isView = 1
            BEGIN
                DECLARE @projection nvarchar(600) = N'SELECT * FROM ' + QUOTENAME(@schema) + N'.' + QUOTENAME(@table);
                INSERT INTO @viewColumns
                    SELECT name, is_hidden, is_updateable, is_computed_column,
                           CASE WHEN source_server IS NULL AND source_database = DB_NAME()
                                THEN OBJECT_ID(QUOTENAME(source_schema) + N'.' + QUOTENAME(source_table))
                           END,
                           source_column
                    FROM sys.dm_exec_describe_first_result_set(@projection, NULL, 1);

                SELECT @baseId = MIN(source_object_id)
                FROM @viewColumns
                WHERE source_column IS NOT NULL
                HAVING COUNT(DISTINCT source_object_id) = 1 AND COUNT(source_object_id) = COUNT(*);

                IF OBJECTPROPERTY(@baseId, 'IsUserTable') <> 1 SET @baseId = NULL;
            END;

            SELECT c.column_id,
                   c.name,
                   CASE WHEN userType.name = N'vector' AND userType.schema_id = SCHEMA_ID(N'sys')
                        THEN userType.name ELSE COALESCE(sysType.name, userType.name)
                   END AS system_type_name,
                   c.is_nullable,
                   c.is_identity,
                   CAST(CASE WHEN c.is_computed = 1 OR v.is_computed_column = 1 THEN 1 ELSE 0 END AS bit),
                   c.generated_always_type,
                   c.max_length,
                   c.precision,
                   c.scale,
                   c.collation_name,
                   CASE c.graph_type
                       WHEN 2 THEN CASE WHEN t.is_edge = 1 THEN '$edge_id' ELSE '$node_id' END
                       WHEN 5 THEN '$from_id'
                       WHEN 8 THEN '$to_id'
                   END,
                   CAST(CASE WHEN @isView = 0 OR v.is_updateable = 1 THEN 1 ELSE 0 END AS bit)
            FROM sys.columns AS c
            JOIN sys.types AS userType ON userType.user_type_id = c.user_type_id
            LEFT JOIN sys.types AS sysType ON sysType.user_type_id = c.system_type_id
            LEFT JOIN sys.tables AS t ON t.object_id = c.object_id
            LEFT JOIN @viewColumns AS v ON v.name = c.name AND v.is_hidden = 0
            WHERE c.object_id = @objectId AND c.is_hidden = 0
            ORDER BY c.column_id;

            SELECT i.index_id,
                   i.is_primary_key,
                   ic.key_ordinal,
                   CASE WHEN i.object_id = @objectId THEN ic.column_id ELSE mapped.column_id END,
                   COUNT(*) OVER (PARTITION BY i.object_id, i.index_id) AS column_count,
                   i.object_id
            FROM sys.indexes AS i
            JOIN sys.index_columns AS ic
              ON ic.object_id = i.object_id
             AND ic.index_id = i.index_id
             AND ic.is_included_column = 0
             AND ic.key_ordinal > 0
            OUTER APPLY (
                SELECT TOP (1) projected.column_id
                FROM sys.columns AS baseColumn
                JOIN @viewColumns AS v ON v.source_object_id = baseColumn.object_id
                                     AND v.source_column = baseColumn.name AND v.is_hidden = 0
                JOIN sys.columns AS projected ON projected.object_id = @objectId AND projected.name = v.name
                WHERE i.object_id = @baseId AND baseColumn.object_id = ic.object_id
                  AND baseColumn.column_id = ic.column_id
                ORDER BY projected.column_id
            ) AS mapped
            WHERE (i.object_id = @objectId OR i.object_id = @baseId)
              AND i.is_disabled = 0
              AND i.is_hypothetical = 0
              AND i.has_filter = 0
              AND (i.is_primary_key = 1 OR i.is_unique = 1)
            ORDER BY i.is_primary_key DESC, CASE WHEN i.object_id = @objectId THEN 0 ELSE 1 END,
                     i.object_id, i.index_id, ic.key_ordinal;
            """);
        command.Parameters.Add("@schema", SqlDbType.NVarChar, 128).Value = _schemaName;
        command.Parameters.Add("@table", SqlDbType.NVarChar, 128).Value = _tableName;

        var columns = new List<EditRowsColumn>();
        var columnIndexById = new Dictionary<int, int>();

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            int columnId = reader.GetInt32(0);
            var name = reader.GetString(1);
            var sqlType = SqlDisplayValue.TypeName(reader.GetString(2)).ToLowerInvariant();
            bool isNullable = reader.GetBoolean(3);
            bool isIdentity = reader.GetBoolean(4);
            bool isComputed = reader.GetBoolean(5);
            bool isGenerated = reader.GetByte(6) != 0;
            int maxLength = reader.GetInt16(7);
            byte precision = reader.GetByte(8);
            byte scale = reader.GetByte(9);
            columnIndexById[columnId] = columns.Count;
            string? collation = reader.IsDBNull(10) ? null : reader.GetString(10);
            string? projectionName = reader.IsDBNull(11) ? null : reader.GetString(11);
            columns.Add(new EditRowsColumn(name, sqlType, isNullable, isIdentity, isComputed,
                isGenerated || projectionName != null, maxLength, precision, scale, collation, projectionName,
                IsUpdatable: reader.GetBoolean(12)));
        }

        if (columns.Count == 0)
            throw new InvalidOperationException(Localizer.CoreText("EditRowsObjectNotReadable", _schemaName, _tableName));

        var indexes = new List<((int ObjectId, int IndexId) Id, bool IsPrimaryKey, List<int> ColumnIndices, int ExpectedCount)>();
        if (await reader.NextResultAsync(cancellationToken).ConfigureAwait(false))
        {
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                bool isPk = reader.GetBoolean(1);
                if (reader.IsDBNull(3) || !columnIndexById.TryGetValue(reader.GetInt32(3), out int colIdx))
                    continue;

                var id = (reader.GetInt32(5), reader.GetInt32(0));
                if (indexes.Count == 0 || indexes[^1].Id != id)
                    indexes.Add((id, isPk, [colIdx], reader.GetInt32(4)));
                else
                    indexes[^1].ColumnIndices.Add(colIdx);
            }
        }

        var keyColumns = SelectKeyColumns(columns, indexes.Where(i => i.ColumnIndices.Count == i.ExpectedCount)
            .Select(i => (i.IsPrimaryKey, i.ColumnIndices)));
        return new EditRowsTableMetadata(_schemaName, _tableName, columns, keyColumns);
    }

    public async Task LoadRowsAsync(
        EditRowsTableMetadata metadata,
        int rowLimit,
        Action<EditRowSnapshot> onRow,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        ArgumentNullException.ThrowIfNull(onRow);
        ObjectDisposedException.ThrowIf(_disposed, this);

        var sql = BuildSelectSql(metadata, rowLimit > 0 ? rowLimit : null);
        await using var command = CreateCommand(sql);
        await using var reader = await command.ExecuteReaderAsync(CommandBehavior.SequentialAccess, cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            onRow(ReadSnapshot(reader, metadata));
    }

    public async Task<EditRowCommitResult> UpdateRowAsync(
        EditRowsTableMetadata metadata,
        EditRowSnapshot originalRow,
        IReadOnlyList<EditRowCellUpdate> changes,
        bool overwriteConcurrencyConflict = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        ArgumentNullException.ThrowIfNull(originalRow);
        ArgumentNullException.ThrowIfNull(changes);
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (changes.Count == 0)
            return EditRowCommitResult.Committed(originalRow);

        foreach (var change in changes)
        {
            var column = metadata.Columns[change.ColumnIndex];
            if (column.SqlType == "time" && !change.IsNull && change.Value is TimeSpan time &&
                !EditRowValueParser.IsValidTimeOfDay(time))
            {
                return EditRowCommitResult.ValidationError(Localizer.CoreText("EditRowsInvalidValue",
                    change.RawText ?? time.ToString("c", CultureInfo.InvariantCulture), column.Name, column.SqlType));
            }
        }

        var tableRef = FormatTableReference(metadata);
        await using var transaction = (SqlTransaction)await _connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        int affected;
        EditRowSnapshot? refreshed = null;
        try
        {
            await using var command = CreateCommand(string.Empty, transaction);
            var sql = new StringBuilder();
            var validation = new StringBuilder();
            sql.Append("UPDATE TOP (2) ").Append(tableRef).Append(" SET ");
            for (int i = 0; i < changes.Count; i++)
            {
                if (i > 0)
                    sql.Append(", ");
                var change = changes[i];
                var column = metadata.Columns[change.ColumnIndex];
                string paramName = FormattableString.Invariant($"@new_{i}");
                var paramExpr = AddTypedParameter(command, paramName, column, change.IsNull ? null : change.Value);
                sql.Append(ObjectExplorerCommands.EscapeBracketIdentifier(column.Name)).Append(" = ").Append(paramExpr);
                if (IsAnsi(column) && !change.IsNull)
                {
                    validation.Append("IF NOT ");
                    AppendExactTextMatch(validation, $"CONVERT(varchar(max), {paramExpr})", paramName);
                    validation.AppendLine(FormattableString.Invariant($" BEGIN SET @__tsdm_encoding_error = {i}; RETURN; END;"));
                }
            }

            sql.Append(" WHERE ");
            var predicateColumns = overwriteConcurrencyConflict && metadata.HasKey
                ? metadata.KeyColumnIndices
                : GetComparableColumnIndices(metadata, originalRow);
            if (predicateColumns.Count == 0)
            {
                await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
                return EditRowCommitResult.ServerError(Localizer.CoreText("EditRowsRowNotUniquelyIdentified"));
            }

            var rowCountParam = command.Parameters.Add("@__tsdm_rowcount", SqlDbType.Int);
            rowCountParam.Direction = ParameterDirection.Output;

            AppendWherePredicate(
                sql,
                command,
                metadata,
                predicateColumns,
                originalRow.OriginalValues,
                "orig",
                exactValueMatch: !overwriteConcurrencyConflict);
            var reloadParam = command.Parameters.Add("@__tsdm_reload", SqlDbType.Bit);
            reloadParam.Direction = ParameterDirection.Output;
            SqlParameter? encodingErrorParam = null;
            if (validation.Length > 0)
            {
                encodingErrorParam = command.Parameters.Add("@__tsdm_encoding_error", SqlDbType.Int);
                encodingErrorParam.Direction = ParameterDirection.Output;
            }
            command.Parameters.Add("@__tsdm_target", SqlDbType.NVarChar, 517).Value = tableRef;
            sql.Append("""
                ; SET @__tsdm_rowcount = @@ROWCOUNT;
                DECLARE @targetId int = OBJECT_ID(@__tsdm_target);
                SELECT @__tsdm_reload = CASE WHEN OBJECTPROPERTY(@targetId, 'IsUserTable') = 1
                    AND OBJECTPROPERTY(@targetId, 'TableHasUpdateTrigger') = 0 THEN 0 ELSE 1 END;
                """);
            command.CommandText = validation.Append(sql).ToString();

            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            if (encodingErrorParam?.Value is int failedChange)
            {
                await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
                return EditRowCommitResult.ServerError(Localizer.CoreText(
                    "EditRowsUnrepresentableText", metadata.Columns[changes[failedChange].ColumnIndex].Name));
            }

            affected = rowCountParam.Value is int count
                ? count
                : Convert.ToInt32(rowCountParam.Value, CultureInfo.InvariantCulture);

            if (affected == 1)
            {
                var lookupColumns = metadata.HasKey
                    ? metadata.KeyColumnIndices
                    : GetComparableColumnIndices(metadata, originalRow);
                // A trigger or an updatable view can change several rows or reassign the predicted key.
                // Changing a variant key also requires a new server snapshot of its stored representation.
                if (reloadParam.Value is false && lookupColumns.Count > 0 &&
                    !changes.Any(change => lookupColumns.Contains(change.ColumnIndex) &&
                        (metadata.Columns[change.ColumnIndex].SqlType == "sql_variant" ||
                         CompareAsText(metadata.Columns[change.ColumnIndex]) ||
                         CompareAsBinary(metadata.Columns[change.ColumnIndex]))))
                {
                    var updatedValues = originalRow.OriginalValues.ToArray();
                    foreach (var change in changes)
                        updatedValues[change.ColumnIndex] = change.IsNull ? null : change.Value;

                    refreshed = await ReadRowByColumnsAsync(
                        metadata,
                        lookupColumns,
                        updatedValues,
                        cancellationToken,
                        transaction,
                        exactValueMatch: !metadata.HasKey).ConfigureAwait(false);
                }

                await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            }
            else
            {
                await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is SqlException or SqlTypeException or OverflowException)
        {
            try
            {
                await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (InvalidOperationException)
            {
            }
            return EditRowCommitResult.ServerError(ex.Message, OperationErrors.Capture(ex));
        }

        if (affected > 1)
            return EditRowCommitResult.MultipleRowsMatched();

        if (affected == 0)
            return await ReadConflictAsync(metadata, originalRow, cancellationToken).ConfigureAwait(false);

        return EditRowCommitResult.Committed(refreshed);
    }

    public async Task<EditRowCommitResult> InsertRowAsync(
        EditRowsTableMetadata metadata,
        IReadOnlyList<EditRowCellUpdate> values,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        string table = FormatTableReference(metadata);
        await using var transaction = (SqlTransaction)await _connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await using var command = CreateCommand(string.Empty, transaction);
            var names = new List<string>();
            var parameters = new List<string>();
            var sql = new StringBuilder();
            var encodingError = command.Parameters.Add("@__tsdm_encoding_error", SqlDbType.Int);
            encodingError.Direction = ParameterDirection.Output;
            for (int i = 0; i < values.Count; i++)
            {
                var value = values[i];
                var column = metadata.Columns[value.ColumnIndex];
                names.Add(ObjectExplorerCommands.EscapeBracketIdentifier(column.Name));
                string name = FormattableString.Invariant($"@new_{i}");
                string expression = AddTypedParameter(command, name, column, value.IsNull ? null : value.Value);
                parameters.Add(expression);
                if (IsAnsi(column) && !value.IsNull)
                {
                    sql.Append("IF NOT ");
                    AppendExactTextMatch(sql, $"CONVERT(varchar(max), {expression})", name);
                    sql.AppendLine(FormattableString.Invariant($" BEGIN SET @__tsdm_encoding_error = {i}; RETURN; END;"));
                }
            }

            // Capture the key in the INSERT batch, then read the actual row after triggers have run.
            // An identity alone can also locate the row if it matches exactly one server row.
            var keyIndices = metadata.HasKey ? metadata.KeyColumnIndices :
                metadata.Columns.Select((column, index) => (column, index))
                    .Where(item => item.column.IsIdentity).Select(item => item.index).ToArray();
            var keys = keyIndices.Select(index => metadata.Columns[index]).ToArray();
            string keyTable = $"#TsdmInsert_{Guid.NewGuid():N}";
            string marker = $"TsdmInsert_{Guid.NewGuid():N}";
            if (keys.Length > 0)
            {
                string columns = string.Join(", ", keys.Select(column =>
                {
                    var name = ColumnReference(column);
                    if (column.IsIdentity)
                        return $"CONVERT(decimal(38,0), {name}) AS {name}";
                    return column.IsRowVersion ? $"CONVERT(binary(8), {name}) AS {name}" : name;
                }));
                sql.AppendLine(CultureInfo.InvariantCulture, $"SELECT TOP (0) {columns} INTO {keyTable} FROM {table};");
            }
            sql.Append("INSERT INTO ").Append(table);
            if (names.Count > 0)
                sql.Append(" (").AppendJoin(", ", names).Append(')');
            if (keys.Length > 0)
            {
                sql.Append(" OUTPUT ").AppendJoin(", ", keys.Select(column => $"INSERTED.{ColumnReference(column)}"))
                    .Append(" INTO ").Append(keyTable);
            }
            if (names.Count > 0)
                sql.Append(" VALUES (").AppendJoin(", ", parameters).Append(')');
            else
                sql.Append(" DEFAULT VALUES");
            var affected = command.Parameters.Add("@__tsdm_rowcount", SqlDbType.Int);
            affected.Direction = ParameterDirection.Output;
            sql.AppendLine("; SET @__tsdm_rowcount = @@ROWCOUNT;");

            if (keys.Length > 0)
            {
                var match = string.Join(" AND ", keys.Select(column =>
                {
                    string name = ColumnReference(column);
                    return $"(target.{name} = inserted_key.{name} OR (target.{name} IS NULL AND inserted_key.{name} IS NULL))";
                }));
                sql.Append(BuildSelectSql(metadata, topLimit: 2, marker))
                    .AppendLine(CultureInfo.InvariantCulture, $" AS target WHERE EXISTS (SELECT 1 FROM {keyTable} AS inserted_key WHERE {match});")
                    .Append("DROP TABLE ").Append(keyTable).Append(';');
            }
            command.CommandText = sql.ToString();
            EditRowSnapshot? refreshed = null;
            await using (var reader = await command.ExecuteReaderAsync(CommandBehavior.SequentialAccess, cancellationToken).ConfigureAwait(false))
            {
                do
                {
                    if (reader.FieldCount == 0 || reader.GetName(reader.FieldCount - 1) != marker ||
                        !await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                        continue;
                    refreshed = ReadSnapshot(reader, metadata);
                    if (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                        refreshed = null;
                }
                while (await reader.NextResultAsync(cancellationToken).ConfigureAwait(false));
            }
            if (encodingError.Value is int failedChange)
                return EditRowCommitResult.ServerError(Localizer.CoreText("EditRowsUnrepresentableText",
                    metadata.Columns[values[failedChange].ColumnIndex].Name));
            if (affected.Value is not 1)
                return EditRowCommitResult.ServerError(Localizer.CoreText("EditRowsInsertNotApplied"));
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return EditRowCommitResult.Committed(refreshed);
        }
        catch (Exception ex) when (ex is SqlException or SqlTypeException or OverflowException)
        {
            return EditRowCommitResult.ServerError(ex.Message, OperationErrors.Capture(ex));
        }
    }

    public async Task<EditRowsDeleteResult> DeleteRowsAsync(
        EditRowsTableMetadata metadata,
        IReadOnlyList<EditRowSnapshot> rows,
        CancellationToken cancellationToken = default,
        IReadOnlySet<int>? overwriteRowIndices = null)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (rows.Count == 0)
            return new(EditRowCommitResult.Committed(null));

        string table = FormatTableReference(metadata);
        int? currentRow = null;
        try
        {
            await using var transaction = (SqlTransaction)await _connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            for (int i = 0; i < rows.Count; i++)
            {
                currentRow = i;
                var row = rows[i];
                bool overwrite = metadata.HasKey && overwriteRowIndices?.Contains(i) == true;
                var columns = overwrite ? metadata.KeyColumnIndices : GetComparableColumnIndices(metadata, row);
                if (columns.Count == 0)
                    return new(EditRowCommitResult.ServerError(Localizer.CoreText("EditRowsRowNotUniquelyIdentified")), i);

                await using var command = CreateCommand(string.Empty, transaction);
                var sql = new StringBuilder("DELETE TOP (2) ").Append(table).Append(" WHERE ");
                AppendWherePredicate(sql, command, metadata, columns, row.OriginalValues, "orig", exactValueMatch: !overwrite);
                sql.Append("; SET @__tsdm_rowcount = @@ROWCOUNT;");
                var affected = command.Parameters.Add("@__tsdm_rowcount", SqlDbType.Int);
                affected.Direction = ParameterDirection.Output;
                command.CommandText = sql.ToString();
                await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                if (affected.Value is int count && count > 1)
                    return new(EditRowCommitResult.MultipleRowsMatched(), i);
                if (affected.Value is not 1)
                {
                    // The read must see the server state after any earlier deletes in this batch are undone.
                    await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
                    var conflict = await ReadConflictAsync(metadata, row, cancellationToken).ConfigureAwait(false);
                    return new(conflict, i);
                }
            }
            currentRow = null;
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return new(EditRowCommitResult.Committed(null));
        }
        catch (Exception ex) when (ex is SqlException or SqlTypeException or OverflowException)
        {
            return new(EditRowCommitResult.ServerError(ex.Message, OperationErrors.Capture(ex)), currentRow);
        }
    }

    private async Task<EditRowCommitResult> ReadConflictAsync(
        EditRowsTableMetadata metadata, EditRowSnapshot originalRow, CancellationToken cancellationToken)
    {
        var currentRow = metadata.HasKey
            ? await ReadRowByColumnsAsync(metadata, metadata.KeyColumnIndices, originalRow.OriginalValues,
                cancellationToken).ConfigureAwait(false)
            : null;
        return EditRowCommitResult.ConcurrencyConflict(currentRow, rowDeletedOnServer: currentRow is null);
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
            return;
        _disposed = true;
        await _connection.DisposeAsync().ConfigureAwait(false);
    }

    private async Task<EditRowSnapshot?> ReadRowByColumnsAsync(
        EditRowsTableMetadata metadata,
        IReadOnlyList<int> matchColumns,
        IReadOnlyList<object?> matchValues,
        CancellationToken cancellationToken,
        SqlTransaction? transaction = null,
        bool exactValueMatch = false)
    {
        var sql = new StringBuilder(BuildSelectSql(metadata, topLimit: 1));
        sql.Append(" WHERE ");
        await using var command = CreateCommand(string.Empty, transaction);
        AppendWherePredicate(sql, command, metadata, matchColumns, matchValues, "k", exactValueMatch);
        command.CommandText = sql.ToString();

        await using var reader = await command.ExecuteReaderAsync(CommandBehavior.SequentialAccess, cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            return null;
        return ReadSnapshot(reader, metadata);
    }

    private static string BuildSelectSql(EditRowsTableMetadata metadata, int? topLimit, string? marker = null)
    {
        var sql = new StringBuilder("SELECT ");
        if (topLimit is > 0)
            sql.Append(FormattableString.Invariant($"TOP ({topLimit.Value}) "));
        for (int i = 0; i < metadata.Columns.Count; i++)
        {
            if (i > 0)
                sql.Append(", ");
            var column = metadata.Columns[i];
            var identifier = ColumnReference(column);
            if (CompareAsText(column))
                sql.Append("CONVERT(nvarchar(max), ").Append(identifier).Append(')');
            else
                sql.Append(identifier);
            if (column.SqlType == "sql_variant")
                sql.Append(", ").Append(VariantProperties(identifier)).Append(", ").Append(VariantBytes(identifier));
        }
        if (marker != null)
            sql.Append(", 1 AS ").Append(marker);
        sql.Append(" FROM ").Append(FormatTableReference(metadata));
        return sql.ToString();
    }

    private static string ColumnReference(EditRowsColumn column) =>
        column.ProjectionName ?? ObjectExplorerCommands.EscapeBracketIdentifier(column.Name);

    // These expressions preserve details SqlClient's CLR variant conversion can discard.
    private static string VariantProperties(string column) =>
        $"CONCAT(CONVERT(nvarchar(128), SQL_VARIANT_PROPERTY({column}, 'BaseType')), ':', CONVERT(nvarchar(128), SQL_VARIANT_PROPERTY({column}, 'Collation')), ':', CONVERT(nvarchar(128), SQL_VARIANT_PROPERTY({column}, 'Precision')), ':', CONVERT(nvarchar(128), SQL_VARIANT_PROPERTY({column}, 'Scale')), ':', CONVERT(nvarchar(128), SQL_VARIANT_PROPERTY({column}, 'MaxLength')))";

    private static string VariantBytes(string column) => $"CONVERT(varbinary(8000), {column})";

    private static bool CompareAsText(EditRowsColumn column) =>
        column.SqlType is "xml" or "text" or "ntext" or "json" or "vector";

    private static bool CompareAsBinary(EditRowsColumn column) =>
        column.SqlType is "geography" or "geometry" or "image";

    private static bool IsAnsi(EditRowsColumn column) =>
        column.SqlType is "char" or "varchar" or "text";

    private static string FormatTableReference(EditRowsTableMetadata metadata) =>
        $"{ObjectExplorerCommands.EscapeBracketIdentifier(metadata.SchemaName)}.{ObjectExplorerCommands.EscapeBracketIdentifier(metadata.TableName)}";

    private static IReadOnlyList<int> SelectKeyColumns(
        IReadOnlyList<EditRowsColumn> columns,
        IEnumerable<(bool IsPrimaryKey, List<int> ColumnIndices)> indexes)
    {
        foreach (var index in indexes)
        {
            if (index.IsPrimaryKey && index.ColumnIndices.Count > 0 && index.ColumnIndices.All(i => columns[i].IsComparable))
                return index.ColumnIndices;
        }
        foreach (var index in indexes)
        {
            if (index.ColumnIndices.Count > 0 && index.ColumnIndices.All(i => columns[i].IsComparable && !columns[i].IsNullable))
                return index.ColumnIndices;
        }
        foreach (var index in indexes)
        {
            if (index.ColumnIndices.Count > 0 && index.ColumnIndices.All(i => columns[i].IsComparable))
                return index.ColumnIndices;
        }
        return [];
    }

    private static List<int> GetComparableColumnIndices(EditRowsTableMetadata metadata, EditRowSnapshot row)
    {
        var list = new List<int>(metadata.Columns.Count);
        for (int i = 0; i < metadata.Columns.Count; i++)
        {
            var column = metadata.Columns[i];
            if (column.ProjectionName == null && (column.IsComparable || CompareAsText(column) || CompareAsBinary(column)) &&
                (!row.IsCellUnreadable(i) || row.OriginalValues[i] is EditRowsDecimalValue or byte[] or EditRowsVariantValue ||
                    (CompareAsText(column) && row.OriginalValues[i] is string)))
                list.Add(i);
        }
        return list;
    }

    private static void AppendWherePredicate(
        StringBuilder sql,
        SqlCommand command,
        EditRowsTableMetadata metadata,
        IReadOnlyList<int> columnIndices,
        IReadOnlyList<object?> values,
        string prefix,
        bool exactValueMatch = false)
    {
        for (int i = 0; i < columnIndices.Count; i++)
        {
            if (i > 0)
                sql.Append(" AND ");
            int colIdx = columnIndices[i];
            var column = metadata.Columns[colIdx];
            var escaped = ColumnReference(column);
            var value = values[colIdx];
            if (value is null)
            {
                sql.Append('(').Append(escaped).Append(" IS NULL)");
            }
            else
            {
                string paramName = FormattableString.Invariant($"@{prefix}_{i}");
                if (value is EditRowsVariantValue variant)
                {
                    // Bundle both original values so each compared column consumes one parameter.
                    byte[] properties = Encoding.Unicode.GetBytes(variant.Properties);
                    var payload = new byte[properties.Length + 2 + variant.Bytes.Length];
                    properties.CopyTo(payload, 0);
                    variant.Bytes.CopyTo(payload, properties.Length + 2);
                    command.Parameters.Add(paramName, SqlDbType.VarBinary, -1).Value = payload;
                    var stored = $"CONVERT(varbinary(max), {VariantProperties(escaped)}) + 0x0000 + {VariantBytes(escaped)}";
                    AppendExactBinaryMatch(sql, $"({stored})", paramName);
                    continue;
                }

                if (CompareAsText(column))
                {
                    command.Parameters.Add(paramName, SqlDbType.NVarChar, -1).Value = value;
                    AppendExactTextMatch(sql, escaped, paramName);
                    continue;
                }

                if (CompareAsBinary(column))
                {
                    command.Parameters.Add(paramName, SqlDbType.VarBinary, -1).Value = value;
                    AppendExactBinaryMatch(sql, $"CONVERT(varbinary(max), {escaped})", paramName);
                    continue;
                }

                string paramExpr = AddTypedParameter(command, paramName, column, value);
                sql.Append('(').Append(escaped).Append(" = ").Append(paramExpr);
                if (exactValueMatch && column.IsComparableString)
                {
                    sql.Append(" AND ");
                    AppendExactTextMatch(sql, escaped, paramExpr);
                }
                else if (exactValueMatch && column.IsBinary)
                {
                    sql.Append(" AND DATALENGTH(").Append(escaped)
                        .Append(") = DATALENGTH(").Append(paramExpr).Append(')');
                }
                else if (exactValueMatch && column.SqlType is "datetimeoffset")
                {
                    sql.Append(" AND DATEPART(tzoffset, ").Append(escaped)
                        .Append(") = DATEPART(tzoffset, ").Append(paramExpr).Append(')');
                }
                sql.Append(')');
            }
        }
    }

    private static void AppendExactTextMatch(StringBuilder sql, string column, string parameter)
    {
        string left = $"CONVERT(varbinary(max), CONVERT(nvarchar(max), {column}))";
        string right = $"CONVERT(varbinary(max), CONVERT(nvarchar(max), {parameter}))";
        AppendExactBinaryMatch(sql, left, right);
    }

    private static void AppendExactBinaryMatch(StringBuilder sql, string left, string right)
    {
        sql.Append('(').Append(left).Append(" = ").Append(right)
            .Append(" AND DATALENGTH(").Append(left).Append(") = DATALENGTH(").Append(right).Append("))");
    }

    private static EditRowSnapshot ReadSnapshot(SqlDataReader reader, EditRowsTableMetadata metadata)
    {
        int count = metadata.Columns.Count;
        var display = new string?[count];
        var original = new object?[count];
        bool[]? unreadable = null;

        int nextOrdinal = 0;
        for (int i = 0; i < count; i++)
        {
            var column = metadata.Columns[i];
            int ordinal = nextOrdinal;
            nextOrdinal += column.SqlType == "sql_variant" ? 3 : 1;
            if (reader.IsDBNull(ordinal))
            {
                display[i] = null;
                original[i] = null;
                continue;
            }

            if (column.IsBinary || column.IsRowVersion)
            {
                original[i] = reader.GetSqlBytes(ordinal).Value;
                display[i] = "<Binary data>";
                continue;
            }

            if (column.SqlType is "decimal" or "numeric")
            {
                var sqlDec = reader.GetSqlDecimal(ordinal);
                int[] words = sqlDec.Data;
                original[i] = new EditRowsDecimalValue(sqlDec.Precision, sqlDec.Scale, sqlDec.IsPositive,
                    words[0], words[1], words[2], words[3]);
                string text = sqlDec.ToString();
                if (CountDigits(text) > MaxRepresentableDecimalDigits)
                {
                    unreadable ??= new bool[count];
                    unreadable[i] = true;
                    display[i] = "<Unable to read data>";
                }
                else
                {
                    display[i] = text;
                }
                continue;
            }

            if (column.SqlType is "datetimeoffset")
            {
                var dto = reader.GetDateTimeOffset(ordinal);
                original[i] = dto;
                display[i] = FormatDisplayValue(dto, column);
                continue;
            }

            if (column.SqlType is "time")
            {
                var ts = reader.GetTimeSpan(ordinal);
                original[i] = ts;
                display[i] = FormatDisplayValue(ts, column);
                continue;
            }

            if (column.SqlType is "date" or "datetime" or "smalldatetime" or "datetime2")
            {
                var dt = reader.GetDateTime(ordinal);
                original[i] = dt;
                display[i] = FormatDisplayValue(dt, column);
                continue;
            }

            if (column.SqlType is "uniqueidentifier")
            {
                var guid = reader.GetGuid(ordinal);
                original[i] = guid;
                display[i] = guid.ToString().ToUpperInvariant();
                continue;
            }

            if (column.SqlType is "bit")
            {
                var b = reader.GetBoolean(ordinal);
                original[i] = b;
                display[i] = b ? "1" : "0";
                continue;
            }

            if (column.SqlType is "money" or "smallmoney")
            {
                var dec = reader.GetDecimal(ordinal);
                original[i] = dec;
                display[i] = dec.ToString("0.00##", CultureInfo.CurrentCulture);
                continue;
            }

            if (column.SqlType is "sql_variant")
            {
                ReadVariantCell(reader.GetSqlValue(ordinal), i, count, display, ref unreadable);
                original[i] = new EditRowsVariantValue(reader.GetString(ordinal + 1), reader.GetSqlBytes(ordinal + 2).Value);
                continue;
            }

            if (column.SqlType is "hierarchyid")
            {
                using var binary = new BinaryReader(reader.GetSqlBytes(ordinal).Stream);
                var hierarchy = new SqlHierarchyId();
                hierarchy.Read(binary);
                var text = hierarchy.ToString();
                original[i] = text;
                display[i] = text;
                continue;
            }

            if (column.SqlType is "geometry" or "geography")
            {
                var bytes = reader.GetSqlBytes(ordinal).Value;
                original[i] = bytes;
                unreadable ??= new bool[count];
                unreadable[i] = true;
                display[i] = "0x" + Convert.ToHexString(bytes);
                continue;
            }

            if (column.SqlType is "vector")
            {
                var json = reader.GetString(ordinal);
                original[i] = json;
                unreadable ??= new bool[count];
                unreadable[i] = true;
                display[i] = json;
                continue;
            }

            // General CLR value (strings, integers, float/real, xml, etc.)
            var value = reader.GetValue(ordinal);
            original[i] = value;
            display[i] = value switch
            {
                byte[] bytes => "0x" + Convert.ToHexString(bytes),
                double d => d.ToString("R", CultureInfo.CurrentCulture),
                float f => f.ToString("R", CultureInfo.CurrentCulture),
                _ => Convert.ToString(value, CultureInfo.InvariantCulture)
            };
        }

        return new EditRowSnapshot(display, original, unreadable);
    }

    private static string FormatDisplayValue(object value, EditRowsColumn column)
    {
        int scale = SqlDisplayValue.TimeScale(column.Scale);
        var invariant = CultureInfo.InvariantCulture;
        return (column.SqlType, value) switch
        {
            ("date", DateTime dt) => dt.ToString("yyyy-MM-dd", invariant),
            ("datetime", DateTime dt) => dt.ToString("yyyy-MM-dd HH:mm:ss.fff", invariant),
            ("smalldatetime", DateTime dt) => dt.ToString("yyyy-MM-dd HH:mm:ss", invariant),
            ("datetime2", DateTime dt) => dt.ToString(scale == 0 ? "yyyy-MM-dd HH:mm:ss" : "yyyy-MM-dd HH:mm:ss." + new string('f', scale), invariant),
            ("datetimeoffset", DateTimeOffset dto) => dto.ToString(scale == 0 ? "yyyy-MM-dd HH:mm:ss zzz" : "yyyy-MM-dd HH:mm:ss." + new string('f', scale) + " zzz", invariant),
            ("time", TimeSpan ts) => ts.ToString(scale == 0 ? @"hh\:mm\:ss" : @"hh\:mm\:ss\." + new string('f', scale), invariant),
            _ => Convert.ToString(value, invariant) ?? string.Empty
        };
    }

    private static int CountDigits(string decimalText)
    {
        var magnitude = decimalText.AsSpan().TrimStart('-');
        // The zero before the decimal point is a display placeholder for an empty integer part.
        if (magnitude.StartsWith("0.", StringComparison.Ordinal))
            magnitude = magnitude[1..];
        int digits = 0;
        foreach (char c in magnitude)
        {
            if (char.IsAsciiDigit(c))
                digits++;
        }
        return digits;
    }

    private static void ReadVariantCell(
        object sqlValue,
        int ordinal,
        int columnCount,
        string?[] display,
        ref bool[]? unreadable)
    {
        switch (sqlValue)
        {
            case SqlDecimal sqlDec:
                string decText = sqlDec.ToString();
                if (CountDigits(decText) > MaxRepresentableDecimalDigits)
                {
                    unreadable ??= new bool[columnCount];
                    unreadable[ordinal] = true;
                    display[ordinal] = "<Unable to read data>";
                }
                else
                {
                    display[ordinal] = decText;
                }
                break;

            case SqlBytes:
                unreadable ??= new bool[columnCount];
                unreadable[ordinal] = true;
                display[ordinal] = "<Binary data>";
                break;

            case SqlBinary:
                unreadable ??= new bool[columnCount];
                unreadable[ordinal] = true;
                display[ordinal] = "<Binary data>";
                break;

            case SqlBoolean sqlBool:
                display[ordinal] = sqlBool.Value ? "1" : "0";
                break;

            case SqlByte sqlByte:
                display[ordinal] = sqlByte.Value.ToString(CultureInfo.InvariantCulture);
                break;

            case SqlInt16 sqlInt16:
                display[ordinal] = sqlInt16.Value.ToString(CultureInfo.InvariantCulture);
                break;

            case SqlInt32 sqlInt32:
                display[ordinal] = sqlInt32.Value.ToString(CultureInfo.InvariantCulture);
                break;

            case SqlInt64 sqlInt64:
                display[ordinal] = sqlInt64.Value.ToString(CultureInfo.InvariantCulture);
                break;

            case SqlSingle sqlSingle:
                display[ordinal] = sqlSingle.Value.ToString("R", CultureInfo.CurrentCulture);
                break;

            case SqlDouble sqlDouble:
                display[ordinal] = sqlDouble.Value.ToString("R", CultureInfo.CurrentCulture);
                break;

            case SqlMoney sqlMoney:
                display[ordinal] = sqlMoney.Value.ToString("0.00##", CultureInfo.CurrentCulture);
                break;

            case SqlDateTime sqlDateTime:
                display[ordinal] = sqlDateTime.Value.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
                break;

            case SqlGuid sqlGuid:
                display[ordinal] = sqlGuid.Value.ToString().ToUpperInvariant();
                break;

            case SqlString sqlString:
                display[ordinal] = sqlString.Value;
                break;

            case SqlChars sqlChars:
                var str = new string(sqlChars.Value);
                display[ordinal] = str;
                break;

            case DateTimeOffset dto:
                display[ordinal] = dto.ToString("yyyy-MM-dd HH:mm:ss.fffffff zzz", CultureInfo.InvariantCulture);
                break;

            case TimeSpan ts:
                display[ordinal] = ts.ToString(@"hh\:mm\:ss\.fffffff", CultureInfo.InvariantCulture);
                break;

            case DateTime dt:
                display[ordinal] = dt.TimeOfDay == TimeSpan.Zero
                    ? dt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                    : dt.ToString("yyyy-MM-dd HH:mm:ss.fffffff", CultureInfo.InvariantCulture);
                break;

            default:
                display[ordinal] = Convert.ToString(sqlValue, CultureInfo.InvariantCulture);
                break;
        }
    }

    private static string AddTypedParameter(SqlCommand command, string name, EditRowsColumn column, object? value)
    {
        if (column.SqlType is "datetime" or "smalldatetime")
        {
            // Send full precision so SQL Server applies the legacy type's range and rounding rules.
            var dateTime = command.Parameters.Add(name, SqlDbType.DateTime2);
            dateTime.Scale = 7;
            dateTime.Value = value ?? DBNull.Value;
            return $"CONVERT({column.SqlType}, {name})";
        }

        bool ansi = IsAnsi(column);
        var dbType = ansi ? SqlDbType.NVarChar : MapSqlDbType(column.SqlType);
        var param = command.Parameters.Add(name, dbType);

        if (value is null)
        {
            if (dbType is SqlDbType.Decimal && column.Precision > 0)
            {
                param.Precision = column.Precision;
                param.Scale = column.Scale;
            }
            else if (dbType is SqlDbType.NVarChar or SqlDbType.VarChar or SqlDbType.NChar or SqlDbType.Char or SqlDbType.VarBinary or SqlDbType.Binary)
            {
                param.Size = -1;
            }
            param.Value = DBNull.Value;
            return name;
        }

        if (value is EditRowsDecimalValue sqlDec)
        {
            param.Precision = sqlDec.Precision;
            param.Scale = sqlDec.Scale;
            param.Value = new SqlDecimal(sqlDec.Precision, sqlDec.Scale, sqlDec.IsPositive,
                [sqlDec.Word0, sqlDec.Word1, sqlDec.Word2, sqlDec.Word3]);
            return name;
        }

        if (value is decimal dec && dbType == SqlDbType.Decimal)
        {
            if (column.Precision > 0)
            {
                param.Precision = column.Precision;
                param.Scale = column.Scale;
            }
            param.Value = dec;
            return name;
        }

        if (value is byte[] bytes)
        {
            param.Size = bytes.Length == 0 ? -1 : bytes.Length;
            param.Value = bytes;
            return name;
        }

        if (dbType is SqlDbType.DateTime2 or SqlDbType.DateTimeOffset or SqlDbType.Time)
        {
            // SqlClient truncates fractional digits at the parameter scale. Let SQL Server round.
            param.Scale = 7;
            param.Value = value;
            return FormattableString.Invariant($"CONVERT({column.SqlType}({column.Scale}), {name})");
        }

        if (column.SqlType == "sql_variant" && value is string variantText)
        {
            param.Size = variantText.Length > 4000 ? -1 : Math.Max(variantText.Length, 1);
            param.Value = variantText;
            return $"CAST({name} AS sql_variant)";
        }

        if (dbType is SqlDbType.NVarChar or SqlDbType.NChar)
        {
            // Use -1 so SQL Server enforces the column length rather than SqlClient silently truncating.
            param.Size = -1;
            param.Value = value;
            // COLLATE requires a literal collation name. The catalog supplies simple identifiers.
            if (ansi && column.Collation is { } collation)
            {
                if (collation.Length == 0 || collation.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_'))
                    throw new InvalidOperationException(Localizer.CoreText("EditRowsUnrepresentableText", column.Name));
                return $"{name} COLLATE {collation}";
            }
            return name;
        }

        param.Value = value;
        return name;
    }

    private static SqlDbType MapSqlDbType(string sqlType) => sqlType switch
    {
        "bigint" => SqlDbType.BigInt,
        "binary" => SqlDbType.Binary,
        "bit" => SqlDbType.Bit,
        "char" => SqlDbType.Char,
        "date" => SqlDbType.Date,
        "datetime2" => SqlDbType.DateTime2,
        "datetimeoffset" => SqlDbType.DateTimeOffset,
        "decimal" or "numeric" => SqlDbType.Decimal,
        "float" => SqlDbType.Float,
        "image" => SqlDbType.Image,
        "int" => SqlDbType.Int,
        "money" => SqlDbType.Money,
        "nchar" => SqlDbType.NChar,
        "ntext" => SqlDbType.NText,
        "nvarchar" or "sysname" => SqlDbType.NVarChar,
        "real" => SqlDbType.Real,
        "smallint" => SqlDbType.SmallInt,
        "smallmoney" => SqlDbType.SmallMoney,
        "sql_variant" => SqlDbType.NVarChar,
        "text" => SqlDbType.Text,
        "time" => SqlDbType.Time,
        "timestamp" or "rowversion" => SqlDbType.Timestamp,
        "tinyint" => SqlDbType.TinyInt,
        "uniqueidentifier" => SqlDbType.UniqueIdentifier,
        "varbinary" => SqlDbType.VarBinary,
        "varchar" => SqlDbType.VarChar,
        "xml" => SqlDbType.Xml,
        _ => SqlDbType.NVarChar
    };

    private SqlCommand CreateCommand(string sql, SqlTransaction? transaction = null)
    {
        var command = _connection.CreateCommand();
        command.CommandText = sql;
        command.Transaction = transaction;
        if (CommandTimeoutSeconds is { } timeout)
            command.CommandTimeout = timeout;
        return command;
    }
}
