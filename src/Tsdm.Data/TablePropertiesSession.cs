using System.Data;
using System.Globalization;
using System.Text;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using Tsdm.Core;

namespace Tsdm.Data;

/// <summary>Dedicated SqlClient session for the Table Properties task dialog (DLG-006 §7, §9).</summary>
public sealed class SqlTablePropertiesSession(
    SqlConnection connection,
    string databaseName,
    string schemaName,
    string tableName) : ITablePropertiesSession
{
    internal const string CanAlterSql = """
        DECLARE @sql nvarchar(max) =
            N'USE ' + QUOTENAME(@dbName) + N';
              DECLARE @target nvarchar(520) = QUOTENAME(@schemaName) + N''.'' + QUOTENAME(@tableName);
              SELECT CASE
                  WHEN IS_SRVROLEMEMBER(''sysadmin'') = 1
                    OR IS_MEMBER(''db_owner'') = 1
                    OR HAS_PERMS_BY_NAME(@target, ''OBJECT'', ''ALTER'') = 1
                  THEN 1 ELSE 0 END;';
        EXEC sp_executesql @sql,
            N'@schemaName nvarchar(128), @tableName nvarchar(128)',
            @schemaName = @schemaName,
            @tableName = @tableName;
        """;

    internal const string GeneralSql = """
        DECLARE @sql nvarchar(max) =
            N'USE ' + QUOTENAME(@dbName) + N';
              SELECT DB_NAME() AS database_name,
                     CONVERT(nvarchar(256), SERVERPROPERTY(''ServerName'')) AS server_name,
                     SUSER_SNAME() AS user_name,
                     t.create_date,
                     t.name,
                     SCHEMA_NAME(t.schema_id) AS schema_name,
                     t.is_ms_shipped,
                     t.uses_ansi_nulls,
                     CAST(ISNULL(OBJECTPROPERTY(t.object_id, ''IsQuotedIdentOn''), 0) AS bit) AS is_quoted_ident_on,
                     t.lock_escalation_desc,
                     t.is_replicated
              FROM sys.tables AS t
              WHERE t.schema_id = SCHEMA_ID(@schemaName)
                AND t.name = @tableName;';
        EXEC sp_executesql @sql,
            N'@schemaName nvarchar(128), @tableName nvarchar(128)',
            @schemaName = @schemaName,
            @tableName = @tableName;
        """;

    internal const string StorageSql = """
        DECLARE @sql nvarchar(max) =
            N'USE ' + QUOTENAME(@dbName) + N';
              DECLARE @id int = (
                  SELECT t.object_id
                  FROM sys.tables AS t
                  WHERE t.schema_id = SCHEMA_ID(@schemaName)
                    AND t.name = @tableName
              );
              IF @id IS NULL
              BEGIN
                  SELECT CAST(NULL AS int) AS object_id;
                  RETURN;
              END

              SELECT t.object_id,
                     CAST(ISNULL(OBJECTPROPERTY(t.object_id, ''TableHasVarDecimalStorageFormat''), 0) AS bit) AS is_vardecimal,
                     ds.name AS data_space_name,
                     ds.type AS data_space_type,
                     lob_ds.name AS lob_data_space_name,
                     fs_ds.name AS filestream_data_space_name,
                     fs_ds.type AS filestream_data_space_type,
                     part_col.name AS partition_column_name
              FROM sys.tables AS t
              LEFT JOIN sys.indexes AS i
                  ON i.object_id = t.object_id AND i.index_id < 2
              LEFT JOIN sys.data_spaces AS ds
                  ON ds.data_space_id = i.data_space_id
              LEFT JOIN sys.data_spaces AS lob_ds
                  ON lob_ds.data_space_id = t.lob_data_space_id AND t.lob_data_space_id > 0
              LEFT JOIN sys.data_spaces AS fs_ds
                  ON fs_ds.data_space_id = t.filestream_data_space_id AND t.filestream_data_space_id > 0
              LEFT JOIN sys.index_columns AS ic
                  ON ic.object_id = t.object_id AND ic.index_id = i.index_id AND ic.partition_ordinal = 1
              LEFT JOIN sys.columns AS part_col
                  ON part_col.object_id = ic.object_id AND part_col.column_id = ic.column_id
              WHERE t.object_id = @id;

              SELECT ISNULL(SUM(CASE WHEN index_id < 2 THEN row_count ELSE 0 END), 0) AS row_count,
                     ISNULL(SUM(CASE WHEN index_id < 2 THEN in_row_data_page_count + lob_used_page_count + row_overflow_used_page_count ELSE 0 END), 0) * 8 AS data_kb,
                     ISNULL(SUM(used_page_count), 0) * 8 AS used_kb
              FROM sys.dm_db_partition_stats
              WHERE object_id = @id;

              SELECT partition_number,
                     data_compression_desc
              FROM sys.partitions
              WHERE object_id = @id AND index_id < 2
              ORDER BY partition_number;';
        EXEC sp_executesql @sql,
            N'@schemaName nvarchar(128), @tableName nvarchar(128)',
            @schemaName = @schemaName,
            @tableName = @tableName;
        """;

    internal const string ChangeTrackingSql = """
        DECLARE @sql nvarchar(max) =
            N'USE ' + QUOTENAME(@dbName) + N';
              DECLARE @id int = (
                  SELECT t.object_id
                  FROM sys.tables AS t
                  WHERE t.schema_id = SCHEMA_ID(@schemaName)
                    AND t.name = @tableName
              );
              IF @id IS NULL
              BEGIN
                  SELECT CAST(NULL AS int) AS object_id;
                  RETURN;
              END

              SELECT @id AS object_id,
                     CAST(CASE WHEN EXISTS (SELECT 1 FROM sys.change_tracking_databases WHERE database_id = DB_ID()) THEN 1 ELSE 0 END AS bit) AS is_db_enabled,
                     CAST(CASE WHEN EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = @id AND is_primary_key = 1) THEN 1 ELSE 0 END AS bit) AS has_primary_key,
                     CAST(CASE WHEN ct.object_id IS NOT NULL THEN 1 ELSE 0 END AS bit) AS is_enabled,
                     CAST(ISNULL(ct.is_track_columns_updated_on, 0) AS bit) AS is_track_columns_updated_on,
                     t.is_ms_shipped,
                     t.is_memory_optimized
              FROM sys.tables AS t
              LEFT JOIN sys.change_tracking_tables AS ct
                  ON ct.object_id = t.object_id
              WHERE t.object_id = @id;';
        EXEC sp_executesql @sql,
            N'@schemaName nvarchar(128), @tableName nvarchar(128)',
            @schemaName = @schemaName,
            @tableName = @tableName;
        """;

    internal const string ExtendedPropertiesSql = """
        DECLARE @sql nvarchar(max) =
            N'USE ' + QUOTENAME(@dbName) + N';
              DECLARE @id int = (
                  SELECT t.object_id
                  FROM sys.tables AS t
                  WHERE t.schema_id = SCHEMA_ID(@schemaName)
                    AND t.name = @tableName
              );
              IF @id IS NULL
              BEGIN
                  SELECT CAST(NULL AS int) AS object_id;
                  RETURN;
              END

              DECLARE @collation sysname = ISNULL(
                  CAST(SQL_VARIANT_PROPERTY(N'''' COLLATE CATALOG_DEFAULT, ''Collation'') AS sysname),
                  CAST(DATABASEPROPERTYEX(DB_NAME(), ''Collation'') AS sysname));
              DECLARE @comparison_style int = CAST(COLLATIONPROPERTY(@collation, ''ComparisonStyle'') AS int);

              SELECT @id AS object_id,
                     DB_NAME() AS database_name,
                     SCHEMA_NAME(t.schema_id) AS schema_name,
                     t.name AS table_name,
                     t.is_ms_shipped,
                     CAST(CASE WHEN (ISNULL(@comparison_style, 1) & 1) = 0 THEN 1 ELSE 0 END AS bit) AS is_case_sensitive,
                     @collation AS database_collation,
                     CAST(COLLATIONPROPERTY(@collation, ''LCID'') AS int) AS collation_lcid,
                     @comparison_style AS collation_comparison_style,
                     t.is_memory_optimized
              FROM sys.tables AS t
              WHERE t.object_id = @id;

              SELECT ep.name,
                     CONVERT(nvarchar(max), ep.value) AS value
              FROM sys.extended_properties AS ep
              WHERE ep.class = 1
                AND ep.major_id = @id
                AND ep.minor_id = 0
              ORDER BY ep.name;';
        EXEC sp_executesql @sql,
            N'@schemaName nvarchar(128), @tableName nvarchar(128)',
            @schemaName = @schemaName,
            @tableName = @tableName;
        """;

    internal const string ValidateExtendedPropertyDuplicatesSql = """
        DECLARE @sql nvarchar(max) =
            N'USE ' + QUOTENAME(@dbName) + N';
              DECLARE @id int = (
                  SELECT t.object_id
                  FROM sys.tables AS t
                  WHERE t.schema_id = SCHEMA_ID(@schemaName)
                    AND t.name = @tableName
              );
              WITH names AS (
                  SELECT n.value(''@index'', ''int'') AS idx,
                         CONVERT(nvarchar(128), n.value(''xs:base64Binary((text())[1])'', ''varbinary(256)'')) COLLATE CATALOG_DEFAULT AS name
                  FROM @names.nodes(''/names/name'') AS entries(n)
              ),
              excluded AS (
                  SELECT CONVERT(nvarchar(128), e.value(''xs:base64Binary((text())[1])'', ''varbinary(256)'')) COLLATE CATALOG_DEFAULT AS name
                  FROM @excluded.nodes(''/names/name'') AS entries(e)
              ),
              catalog_names AS (
                  SELECT ep.name COLLATE CATALOG_DEFAULT AS name
                  FROM sys.extended_properties AS ep
                  WHERE @id IS NOT NULL
                    AND ep.class = 1
                    AND ep.major_id = @id
                    AND ep.minor_id = 0
                    AND NOT EXISTS (
                        SELECT 1
                        FROM excluded AS ex
                        WHERE ex.name = ep.name COLLATE CATALOG_DEFAULT
                    )
              )
              SELECT TOP (1) candidate.idx
              FROM names AS candidate
              WHERE candidate.idx >= @first
                AND (
                    EXISTS (
                        SELECT 1
                        FROM names AS earlier
                        WHERE earlier.idx < candidate.idx
                          AND earlier.name = candidate.name
                    )
                    OR EXISTS (
                        SELECT 1
                        FROM catalog_names AS existing
                        WHERE existing.name = candidate.name
                    )
                )
              ORDER BY candidate.idx;';
        EXEC sp_executesql @sql,
            N'@schemaName nvarchar(128), @tableName nvarchar(128), @names xml, @first int, @excluded xml',
            @schemaName = @schemaName,
            @tableName = @tableName,
            @names = @names,
            @first = @first,
            @excluded = @excluded;
        """;

    private readonly SqlConnection _connection = connection ?? throw new ArgumentNullException(nameof(connection));
    private readonly string _databaseName = !string.IsNullOrWhiteSpace(databaseName)
        ? databaseName
        : throw new ArgumentException("Database name is required.", nameof(databaseName));
    private readonly string _schemaName = !string.IsNullOrWhiteSpace(schemaName)
        ? schemaName
        : throw new ArgumentException("Schema name is required.", nameof(schemaName));
    private readonly string _tableName = !string.IsNullOrWhiteSpace(tableName)
        ? tableName
        : throw new ArgumentException("Table name is required.", nameof(tableName));

    public static async Task<bool> CanAlterTableAsync(
        SqlConnection connection,
        string databaseName,
        string schemaName,
        string tableName,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentException.ThrowIfNullOrWhiteSpace(schemaName);
        ArgumentException.ThrowIfNullOrWhiteSpace(tableName);

        await using var command = connection.CreateCommand();
        command.CommandText = CanAlterSql;
        AddTableParameters(command, databaseName, schemaName, tableName);
        var result = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return result is not null && result is not DBNull && Convert.ToInt32(result, CultureInfo.InvariantCulture) == 1;
    }

    public async Task<TableGeneralProperties> LoadGeneralAsync(CancellationToken cancellationToken = default)
    {
        await using var command = _connection.CreateCommand();
        command.CommandText = GeneralSql;
        AddTableParameters(command, _databaseName, _schemaName, _tableName);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException($"Table '{_schemaName}.{_tableName}' was not found in database '{_databaseName}'.");

        return new TableGeneralProperties(
            Database: ReadString(reader, 0, _databaseName),
            Server: ReadString(reader, 1),
            User: ReadString(reader, 2),
            CreatedDate: ReadNullableDateTime(reader, 3),
            Name: ReadString(reader, 4, _tableName),
            Schema: ReadString(reader, 5, _schemaName),
            IsSystemObject: ReadBoolean(reader, 6),
            AnsiNulls: ReadBoolean(reader, 7),
            QuotedIdentifier: ReadBoolean(reader, 8),
            LockEscalation: TablePropertiesGeneralModel.NormalizeLockEscalation(ReadString(reader, 9)),
            IsReplicated: ReadBoolean(reader, 10));
    }

    public async Task<TableStorageProperties> LoadStorageAsync(CancellationToken cancellationToken = default)
    {
        await using var command = _connection.CreateCommand();
        command.CommandText = StorageSql;
        AddTableParameters(command, _databaseName, _schemaName, _tableName);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false) || reader.IsDBNull(0))
            throw new InvalidOperationException($"Table '{_schemaName}.{_tableName}' was not found in database '{_databaseName}'.");

        var isVardecimal = ReadBoolean(reader, 1);
        var dataSpaceName = ReadNullableString(reader, 2);
        var dataSpaceType = ReadNullableString(reader, 3)?.Trim();
        var lobDataSpaceName = ReadNullableString(reader, 4);
        var filestreamDataSpaceName = ReadNullableString(reader, 5);
        var filestreamDataSpaceType = ReadNullableString(reader, 6)?.Trim();
        var partitionColumnName = ReadNullableString(reader, 7);

        long rowCount = 0;
        long dataKb = 0;
        long usedKb = 0;
        if (await reader.NextResultAsync(cancellationToken).ConfigureAwait(false) &&
            await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            rowCount = ReadInt64(reader, 0);
            dataKb = ReadInt64(reader, 1);
            usedKb = ReadInt64(reader, 2);
        }

        var partitions = new List<(int Number, string CompressionDesc)>();
        if (await reader.NextResultAsync(cancellationToken).ConfigureAwait(false))
        {
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                partitions.Add((ReadInt32(reader, 0), ReadString(reader, 1, "NONE")));
            }
        }

        var isPartitioned = string.Equals(dataSpaceType, "PS", StringComparison.OrdinalIgnoreCase);
        var indexKb = Math.Max(0L, usedKb - dataKb);

        var pageCompressed = new List<int>();
        var uncompressed = new List<int>();
        var rowCompressed = new List<int>();
        foreach (var (number, desc) in partitions)
        {
            switch (desc.Trim().ToUpperInvariant())
            {
                case "PAGE":
                    pageCompressed.Add(number);
                    break;
                case "ROW":
                    rowCompressed.Add(number);
                    break;
                case "NONE":
                    uncompressed.Add(number);
                    break;
            }
        }

        var compressionType = !isPartitioned
            ? (partitions.Count > 0 ? partitions[0].CompressionDesc : "NONE")
            : null;

        var filestreamFilegroup = string.Equals(filestreamDataSpaceType, "FD", StringComparison.OrdinalIgnoreCase)
            ? filestreamDataSpaceName
            : null;
        var filestreamPartitionScheme = string.Equals(filestreamDataSpaceType, "PS", StringComparison.OrdinalIgnoreCase)
            ? filestreamDataSpaceName
            : null;

        return new TableStorageProperties(
            IsPartitioned: isPartitioned,
            CompressionType: compressionType,
            PageCompressedPartitions: pageCompressed,
            UncompressedPartitions: uncompressed,
            RowCompressedPartitions: rowCompressed,
            TextFilegroup: lobDataSpaceName,
            Filegroup: isPartitioned ? null : dataSpaceName,
            FilestreamFilegroup: filestreamFilegroup,
            IsVardecimalEnabled: isVardecimal,
            RowCount: rowCount,
            DataSpaceKb: dataKb,
            IndexSpaceKb: indexKb,
            PartitionColumn: isPartitioned ? partitionColumnName : null,
            PartitionScheme: isPartitioned ? dataSpaceName : null,
            NumberOfPartitions: isPartitioned ? partitions.Count : null,
            FilestreamPartitionScheme: isPartitioned ? filestreamPartitionScheme : null);
    }

    public async Task<TableChangeTrackingProperties> LoadChangeTrackingAsync(CancellationToken cancellationToken = default)
    {
        await using var command = _connection.CreateCommand();
        command.CommandText = ChangeTrackingSql;
        AddTableParameters(command, _databaseName, _schemaName, _tableName);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false) || reader.IsDBNull(0))
            throw new InvalidOperationException($"Table '{_schemaName}.{_tableName}' was not found in database '{_databaseName}'.");

        return new TableChangeTrackingProperties(
            IsDatabaseEnabled: ReadBoolean(reader, 1),
            HasPrimaryKey: ReadBoolean(reader, 2),
            IsEnabled: ReadBoolean(reader, 3),
            TrackColumnsUpdated: ReadBoolean(reader, 4),
            IsSystemObject: ReadBoolean(reader, 5),
            IsMemoryOptimized: ReadBoolean(reader, 6));
    }

    public async Task<TableExtendedPropertiesData> LoadExtendedPropertiesAsync(CancellationToken cancellationToken = default)
    {
        await using var command = _connection.CreateCommand();
        command.CommandText = ExtendedPropertiesSql;
        AddTableParameters(command, _databaseName, _schemaName, _tableName);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false) || reader.IsDBNull(0))
            throw new InvalidOperationException($"Table '{_schemaName}.{_tableName}' was not found in database '{_databaseName}'.");

        var database = ReadString(reader, 1, _databaseName);
        var schema = ReadString(reader, 2, _schemaName);
        var tableName = ReadString(reader, 3, _tableName);
        var isSystemObject = ReadBoolean(reader, 4);
        var isCaseSensitive = ReadBoolean(reader, 5);
        var collationName = ReadNullableString(reader, 6);
        var collationLcid = ReadNullableInt32(reader, 7);
        var collationComparisonStyle = ReadNullableInt32(reader, 8);
        var isMemoryOptimized = ReadBoolean(reader, 9);

        var properties = new List<TableExtendedProperty>();
        if (await reader.NextResultAsync(cancellationToken).ConfigureAwait(false))
        {
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                var name = ReadString(reader, 0);
                var value = ReadString(reader, 1);
                properties.Add(new TableExtendedProperty(name, value));
            }
        }

        return new TableExtendedPropertiesData(
            Database: database,
            Schema: schema,
            TableName: tableName,
            Properties: properties,
            IsSystemObject: isSystemObject,
            IsCaseSensitive: isCaseSensitive,
            CollationName: collationName,
            CollationLcid: collationLcid,
            CollationComparisonStyle: collationComparisonStyle,
            IsMemoryOptimized: isMemoryOptimized);
    }

    public async Task<int?> FindDuplicateExtendedPropertyIndexAsync(
        IReadOnlyList<string> names,
        int firstNewIndex,
        IReadOnlyList<string>? excludedCatalogNames = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(names);
        if (names.Count == 0 || firstNewIndex >= names.Count)
            return null;

        // Encode UTF-16LE bytes as base64 so XML escaping/whitespace normalization cannot alter property names,
        // then compare under the target database's CATALOG_DEFAULT collation on SQL Server against both earlier
        // submitted names and live sys.extended_properties entries (minus properties queued for deletion/update).
        var payload = new XElement("names", names.Select((name, index) =>
            new XElement("name", new XAttribute("index", index), Convert.ToBase64String(Encoding.Unicode.GetBytes(name)))));
        var excludedPayload = new XElement("names", (excludedCatalogNames ?? []).Select(name =>
            new XElement("name", Convert.ToBase64String(Encoding.Unicode.GetBytes(name)))));

        await using var command = _connection.CreateCommand();
        command.CommandText = ValidateExtendedPropertyDuplicatesSql;
        AddTableParameters(command, _databaseName, _schemaName, _tableName);
        command.Parameters.Add(new SqlParameter("@names", SqlDbType.Xml) { Value = payload.ToString(SaveOptions.DisableFormatting) });
        command.Parameters.Add(new SqlParameter("@first", SqlDbType.Int) { Value = Math.Max(0, firstNewIndex) });
        command.Parameters.Add(new SqlParameter("@excluded", SqlDbType.Xml) { Value = excludedPayload.ToString(SaveOptions.DisableFormatting) });

        var result = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return result is null || result is DBNull ? null : Convert.ToInt32(result, CultureInfo.InvariantCulture);
    }

    public async Task ApplyBatchesAsync(IReadOnlyList<string> batches, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(batches);

        foreach (var batch in batches)
        {
            if (string.IsNullOrWhiteSpace(batch))
                continue;

            await using var command = _connection.CreateCommand();
            command.CommandText = batch;
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private SqlObjectPermissions Permissions => new(_connection, new(ObjectPermissionKind.Table, _databaseName, _schemaName, _tableName));

    public Task<ObjectPermissionSnapshot> LoadObjectPermissionsAsync(CancellationToken token) =>
        Permissions.LoadAsync(token);

    public Task<IReadOnlyList<EffectiveObjectPermission>> LoadEffectiveObjectPermissionsAsync(
        ObjectPermissionPrincipal principal, CancellationToken token) => Permissions.LoadEffectiveAsync(principal, token);

    public Task ApplyObjectPermissionAsync(string sql, CancellationToken token) => Permissions.ApplyAsync(sql, token);

    public ValueTask DisposeAsync() => _connection.DisposeAsync();

    private static void AddTableParameters(SqlCommand command, string databaseName, string schemaName, string tableName)
    {
        command.Parameters.Add(new SqlParameter("@dbName", SqlDbType.NVarChar, 128) { Value = databaseName });
        command.Parameters.Add(new SqlParameter("@schemaName", SqlDbType.NVarChar, 128) { Value = schemaName });
        command.Parameters.Add(new SqlParameter("@tableName", SqlDbType.NVarChar, 128) { Value = tableName });
    }

    private static string ReadString(SqlDataReader reader, int ordinal, string fallback = "") =>
        reader.IsDBNull(ordinal) ? fallback : Convert.ToString(reader.GetValue(ordinal), CultureInfo.InvariantCulture) ?? fallback;

    private static string? ReadNullableString(SqlDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : Convert.ToString(reader.GetValue(ordinal), CultureInfo.InvariantCulture);

    private static bool ReadBoolean(SqlDataReader reader, int ordinal) =>
        !reader.IsDBNull(ordinal) && Convert.ToBoolean(reader.GetValue(ordinal), CultureInfo.InvariantCulture);

    private static int ReadInt32(SqlDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? 0 : Convert.ToInt32(reader.GetValue(ordinal), CultureInfo.InvariantCulture);

    private static int? ReadNullableInt32(SqlDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : Convert.ToInt32(reader.GetValue(ordinal), CultureInfo.InvariantCulture);

    private static long ReadInt64(SqlDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? 0L : Convert.ToInt64(reader.GetValue(ordinal), CultureInfo.InvariantCulture);

    private static DateTime? ReadNullableDateTime(SqlDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : reader.GetDateTime(ordinal);
}
