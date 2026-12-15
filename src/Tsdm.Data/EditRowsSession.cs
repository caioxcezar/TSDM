using System.Data;
using System.Data.SqlTypes;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.Data.SqlTypes;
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

            SELECT c.column_id,
                   c.name,
                   COALESCE(sysType.name, userType.name) AS system_type_name,
                   c.is_nullable,
                   c.is_identity,
                   c.is_computed,
                   c.generated_always_type,
                   c.max_length,
                   c.precision,
                   c.scale
            FROM sys.columns AS c
            JOIN sys.types AS userType ON userType.user_type_id = c.user_type_id
            LEFT JOIN sys.types AS sysType ON sysType.user_type_id = c.system_type_id
            WHERE c.object_id = @objectId
            ORDER BY c.column_id;

            SELECT i.index_id,
                   i.is_primary_key,
                   ic.key_ordinal,
                   ic.column_id
            FROM sys.indexes AS i
            JOIN sys.index_columns AS ic
              ON ic.object_id = i.object_id
             AND ic.index_id = i.index_id
             AND ic.is_included_column = 0
             AND ic.key_ordinal > 0
            WHERE i.object_id = @objectId
              AND i.is_disabled = 0
              AND i.is_hypothetical = 0
              AND i.has_filter = 0
              AND (i.is_primary_key = 1 OR i.is_unique = 1)
            ORDER BY i.is_primary_key DESC, i.index_id, ic.key_ordinal;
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
            columns.Add(new EditRowsColumn(name, sqlType, isNullable, isIdentity, isComputed, isGenerated, maxLength, precision, scale));
        }

        if (columns.Count == 0)
            throw new InvalidOperationException(Localizer.CoreText("EditRowsObjectNotReadable", _schemaName, _tableName));

        var indexes = new List<(int IndexId, bool IsPrimaryKey, List<int> ColumnIndices)>();
        if (await reader.NextResultAsync(cancellationToken).ConfigureAwait(false))
        {
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                int indexId = reader.GetInt32(0);
                bool isPk = reader.GetBoolean(1);
                int columnId = reader.GetInt32(3);
                if (!columnIndexById.TryGetValue(columnId, out int colIdx))
                    continue;

                if (indexes.Count == 0 || indexes[^1].IndexId != indexId)
                    indexes.Add((indexId, isPk, [colIdx]));
                else
                    indexes[^1].ColumnIndices.Add(colIdx);
            }
        }

        var keyColumns = SelectKeyColumns(columns, indexes);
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

        var tableRef = FormatTableReference(metadata);
        await using var transaction = (SqlTransaction)await _connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        int affected;
        EditRowSnapshot? refreshed = null;
        try
        {
            await using var command = CreateCommand(string.Empty, transaction);
            var sql = new StringBuilder();
            sql.Append("UPDATE TOP (2) ").Append(tableRef).Append(" SET ");
            for (int i = 0; i < changes.Count; i++)
            {
                if (i > 0)
                    sql.Append(", ");
                var change = changes[i];
                var column = metadata.Columns[change.ColumnIndex];
                string paramName = FormattableString.Invariant($"@new_{i}");
                sql.Append(ObjectExplorerCommands.EscapeBracketIdentifier(column.Name))
                    .Append(" = ")
                    .Append(paramName);
                AddTypedParameter(command, paramName, column, change.IsNull ? null : change.Value);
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
            sql.Append("; SET @__tsdm_rowcount = @@ROWCOUNT;");
            command.CommandText = sql.ToString();

            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            affected = rowCountParam.Value is int count
                ? count
                : Convert.ToInt32(rowCountParam.Value, CultureInfo.InvariantCulture);

            if (affected == 1)
            {
                // Re-read inside the transaction before committing so defaults, computed columns,
                // triggers, and rowversion are captured atomically and a re-read error rolls back.
                var updatedValues = originalRow.OriginalValues.ToArray();
                foreach (var change in changes)
                    updatedValues[change.ColumnIndex] = change.IsNull ? null : change.Value;

                var lookupColumns = metadata.HasKey
                    ? metadata.KeyColumnIndices
                    : GetComparableColumnIndices(metadata, originalRow);
                if (lookupColumns.Count > 0)
                {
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
        catch (SqlException ex)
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
        {
            if (metadata.HasKey)
            {
                var currentRow = await ReadRowByColumnsAsync(
                    metadata, metadata.KeyColumnIndices, originalRow.OriginalValues, cancellationToken).ConfigureAwait(false);
                return EditRowCommitResult.ConcurrencyConflict(currentRow, rowDeletedOnServer: currentRow is null);
            }
            return EditRowCommitResult.ConcurrencyConflict(null, rowDeletedOnServer: true);
        }

        return EditRowCommitResult.Committed(refreshed);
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

    private static string BuildSelectSql(EditRowsTableMetadata metadata, int? topLimit)
    {
        var sql = new StringBuilder("SELECT ");
        if (topLimit is > 0)
            sql.Append(FormattableString.Invariant($"TOP ({topLimit.Value}) "));
        for (int i = 0; i < metadata.Columns.Count; i++)
        {
            if (i > 0)
                sql.Append(", ");
            sql.Append(ObjectExplorerCommands.EscapeBracketIdentifier(metadata.Columns[i].Name));
        }
        sql.Append(" FROM ").Append(FormatTableReference(metadata));
        return sql.ToString();
    }

    private static string FormatTableReference(EditRowsTableMetadata metadata) =>
        $"{ObjectExplorerCommands.EscapeBracketIdentifier(metadata.SchemaName)}.{ObjectExplorerCommands.EscapeBracketIdentifier(metadata.TableName)}";

    private static IReadOnlyList<int> SelectKeyColumns(
        IReadOnlyList<EditRowsColumn> columns,
        List<(int IndexId, bool IsPrimaryKey, List<int> ColumnIndices)> indexes)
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
            if (metadata.Columns[i].IsComparable && (!row.IsCellUnreadable(i) || row.OriginalValues[i] is SqlDecimal or byte[]))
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
            var escaped = ObjectExplorerCommands.EscapeBracketIdentifier(column.Name);
            var value = values[colIdx];
            if (value is null)
            {
                sql.Append('(').Append(escaped).Append(" IS NULL)");
            }
            else
            {
                string paramName = FormattableString.Invariant($"@{prefix}_{i}");
                string paramExpr = AddTypedParameter(command, paramName, column, value);
                if (exactValueMatch && column.IsComparableString)
                {
                    sql.Append('(').Append(escaped).Append(" = ").Append(paramExpr)
                        .Append(" AND CAST(CAST(").Append(escaped)
                        .Append(" AS nvarchar(max)) AS varbinary(max)) = CAST(CAST(")
                        .Append(paramExpr).Append(" AS nvarchar(max)) AS varbinary(max)))");
                }
                else if (exactValueMatch && column.SqlType is "datetimeoffset")
                {
                    sql.Append('(').Append(escaped).Append(" = ").Append(paramExpr)
                        .Append(" AND DATEPART(tzoffset, ").Append(escaped)
                        .Append(") = DATEPART(tzoffset, ").Append(paramExpr).Append("))");
                }
                else if (exactValueMatch && column.SqlType is "sql_variant" && value is string)
                {
                    sql.Append('(').Append(escaped).Append(" = ").Append(paramExpr)
                        .Append(" AND CAST(CONVERT(nvarchar(4000), ").Append(escaped)
                        .Append(") AS varbinary(8000)) = CAST(CONVERT(nvarchar(4000), ")
                        .Append(paramExpr).Append(") AS varbinary(8000)))");
                }
                else if (exactValueMatch && column.SqlType is "sql_variant" && value is DateTimeOffset)
                {
                    sql.Append('(').Append(escaped).Append(" = ").Append(paramExpr)
                        .Append(" AND RIGHT(CONVERT(nvarchar(64), ").Append(escaped)
                        .Append(", 121), 6) = RIGHT(CONVERT(nvarchar(64), ")
                        .Append(paramExpr).Append(", 121), 6))");
                }
                else
                {
                    sql.Append('(').Append(escaped).Append(" = ").Append(paramExpr).Append(')');
                }
            }
        }
    }

    private static EditRowSnapshot ReadSnapshot(SqlDataReader reader, EditRowsTableMetadata metadata)
    {
        int count = metadata.Columns.Count;
        var display = new string?[count];
        var original = new object?[count];
        bool[]? unreadable = null;

        for (int i = 0; i < count; i++)
        {
            if (reader.IsDBNull(i))
            {
                display[i] = null;
                original[i] = null;
                continue;
            }

            var column = metadata.Columns[i];
            if (column.IsBinary || column.IsRowVersion)
            {
                original[i] = reader.GetSqlBytes(i).Value;
                display[i] = "<Binary data>";
                continue;
            }

            if (column.SqlType is "decimal" or "numeric")
            {
                var sqlDec = reader.GetSqlDecimal(i);
                original[i] = sqlDec;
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
                var dto = reader.GetDateTimeOffset(i);
                original[i] = dto;
                display[i] = FormatDisplayValue(dto, column);
                continue;
            }

            if (column.SqlType is "time")
            {
                var ts = reader.GetTimeSpan(i);
                original[i] = ts;
                display[i] = FormatDisplayValue(ts, column);
                continue;
            }

            if (column.SqlType is "date" or "datetime" or "smalldatetime" or "datetime2")
            {
                var dt = reader.GetDateTime(i);
                original[i] = dt;
                display[i] = FormatDisplayValue(dt, column);
                continue;
            }

            if (column.SqlType is "uniqueidentifier")
            {
                var guid = reader.GetGuid(i);
                original[i] = guid;
                display[i] = guid.ToString().ToUpperInvariant();
                continue;
            }

            if (column.SqlType is "bit")
            {
                var b = reader.GetBoolean(i);
                original[i] = b;
                display[i] = b ? "1" : "0";
                continue;
            }

            if (column.SqlType is "money" or "smallmoney")
            {
                var dec = reader.GetDecimal(i);
                original[i] = dec;
                display[i] = dec.ToString("0.00##", CultureInfo.CurrentCulture);
                continue;
            }

            if (column.SqlType is "sql_variant")
            {
                ReadVariantCell(reader, i, count, display, original, ref unreadable);
                continue;
            }

            if (column.SqlType is "hierarchyid")
            {
                using var binary = new BinaryReader(reader.GetSqlBytes(i).Stream);
                var hierarchy = new SqlHierarchyId();
                hierarchy.Read(binary);
                var text = hierarchy.ToString();
                original[i] = text;
                display[i] = text;
                continue;
            }

            if (column.SqlType is "geometry" or "geography")
            {
                var bytes = reader.GetSqlBytes(i).Value;
                original[i] = bytes;
                unreadable ??= new bool[count];
                unreadable[i] = true;
                display[i] = "0x" + Convert.ToHexString(bytes);
                continue;
            }

            if (column.SqlType is "vector")
            {
                var json = JsonSerializer.Serialize(reader.GetFieldValue<SqlVector<float>>(i).Memory);
                original[i] = json;
                unreadable ??= new bool[count];
                unreadable[i] = true;
                display[i] = json;
                continue;
            }

            // General CLR value (strings, integers, float/real, xml, etc.)
            var value = reader.GetValue(i);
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
        int digits = 0;
        foreach (char c in decimalText)
        {
            if (char.IsAsciiDigit(c))
                digits++;
        }
        return digits;
    }

    private static void ReadVariantCell(
        SqlDataReader reader,
        int ordinal,
        int columnCount,
        string?[] display,
        object?[] original,
        ref bool[]? unreadable)
    {
        var sqlValue = reader.GetSqlValue(ordinal);
        switch (sqlValue)
        {
            case SqlDecimal sqlDec:
                original[ordinal] = sqlDec;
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

            case SqlBytes sqlBytes:
                original[ordinal] = sqlBytes.Value;
                unreadable ??= new bool[columnCount];
                unreadable[ordinal] = true;
                display[ordinal] = "<Binary data>";
                break;

            case SqlBinary sqlBinary:
                original[ordinal] = sqlBinary.Value;
                unreadable ??= new bool[columnCount];
                unreadable[ordinal] = true;
                display[ordinal] = "<Binary data>";
                break;

            case SqlBoolean sqlBool:
                original[ordinal] = sqlBool.Value;
                display[ordinal] = sqlBool.Value ? "1" : "0";
                break;

            case SqlByte sqlByte:
                original[ordinal] = sqlByte.Value;
                display[ordinal] = sqlByte.Value.ToString(CultureInfo.InvariantCulture);
                break;

            case SqlInt16 sqlInt16:
                original[ordinal] = sqlInt16.Value;
                display[ordinal] = sqlInt16.Value.ToString(CultureInfo.InvariantCulture);
                break;

            case SqlInt32 sqlInt32:
                original[ordinal] = sqlInt32.Value;
                display[ordinal] = sqlInt32.Value.ToString(CultureInfo.InvariantCulture);
                break;

            case SqlInt64 sqlInt64:
                original[ordinal] = sqlInt64.Value;
                display[ordinal] = sqlInt64.Value.ToString(CultureInfo.InvariantCulture);
                break;

            case SqlSingle sqlSingle:
                original[ordinal] = sqlSingle.Value;
                display[ordinal] = sqlSingle.Value.ToString("R", CultureInfo.CurrentCulture);
                break;

            case SqlDouble sqlDouble:
                original[ordinal] = sqlDouble.Value;
                display[ordinal] = sqlDouble.Value.ToString("R", CultureInfo.CurrentCulture);
                break;

            case SqlMoney sqlMoney:
                original[ordinal] = sqlMoney.Value;
                display[ordinal] = sqlMoney.Value.ToString("0.00##", CultureInfo.CurrentCulture);
                break;

            case SqlDateTime sqlDateTime:
                original[ordinal] = sqlDateTime.Value;
                display[ordinal] = sqlDateTime.Value.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
                break;

            case SqlGuid sqlGuid:
                original[ordinal] = sqlGuid.Value;
                display[ordinal] = sqlGuid.Value.ToString().ToUpperInvariant();
                break;

            case SqlString sqlString:
                original[ordinal] = sqlString.Value;
                display[ordinal] = sqlString.Value;
                break;

            case SqlChars sqlChars:
                var str = new string(sqlChars.Value);
                original[ordinal] = str;
                display[ordinal] = str;
                break;

            case DateTimeOffset dto:
                original[ordinal] = dto;
                display[ordinal] = dto.ToString("yyyy-MM-dd HH:mm:ss.fffffff zzz", CultureInfo.InvariantCulture);
                break;

            case TimeSpan ts:
                original[ordinal] = ts;
                display[ordinal] = ts.ToString(@"hh\:mm\:ss\.fffffff", CultureInfo.InvariantCulture);
                break;

            case DateTime dt:
                original[ordinal] = dt;
                display[ordinal] = dt.TimeOfDay == TimeSpan.Zero
                    ? dt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                    : dt.ToString("yyyy-MM-dd HH:mm:ss.fffffff", CultureInfo.InvariantCulture);
                break;

            default:
                original[ordinal] = sqlValue;
                display[ordinal] = Convert.ToString(sqlValue, CultureInfo.InvariantCulture);
                break;
        }
    }

    private static string AddTypedParameter(SqlCommand command, string name, EditRowsColumn column, object? value)
    {
        if (column.SqlType is "sql_variant")
        {
            if (value is SqlDecimal variantDec)
            {
                var decParam = command.Parameters.Add(name, SqlDbType.Decimal);
                decParam.Precision = variantDec.Precision;
                decParam.Scale = variantDec.Scale;
                decParam.Value = variantDec;
                return $"CAST({name} AS sql_variant)";
            }

            if (value is DateTimeOffset variantDto)
            {
                var dtoParam = command.Parameters.Add(name, SqlDbType.DateTimeOffset);
                dtoParam.Scale = 7;
                dtoParam.Value = variantDto;
                return $"CAST({name} AS sql_variant)";
            }

            if (value is TimeSpan variantTs)
            {
                var tsParam = command.Parameters.Add(name, SqlDbType.Time);
                tsParam.Scale = 7;
                tsParam.Value = variantTs;
                return $"CAST({name} AS sql_variant)";
            }

            var variantParam = command.Parameters.Add(name, SqlDbType.Variant);
            variantParam.Value = value ?? DBNull.Value;
            return name;
        }

        var dbType = MapSqlDbType(column.SqlType);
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

        if (value is SqlDecimal sqlDec)
        {
            param.Precision = sqlDec.Precision;
            param.Scale = sqlDec.Scale;
            param.Value = sqlDec;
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
            param.Scale = column.Scale;
            param.Value = value;
            return name;
        }

        if (dbType is SqlDbType.NVarChar or SqlDbType.VarChar or SqlDbType.NChar or SqlDbType.Char)
        {
            // Use -1 so SQL Server enforces the column length rather than SqlClient silently truncating.
            param.Size = -1;
            param.Value = value;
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
        "datetime" => SqlDbType.DateTime,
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
        "smalldatetime" => SqlDbType.SmallDateTime,
        "smallint" => SqlDbType.SmallInt,
        "smallmoney" => SqlDbType.SmallMoney,
        "sql_variant" => SqlDbType.Variant,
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
