using System.Data;
using System.Text;
using Microsoft.Data.SqlClient;
using Tsdm.Core;

namespace Tsdm.Data;

/// <summary>Object Explorer Details optional column queries (OE-008 §5 Columns, §9). Each folder type has a
/// fixed FROM clause and one select expression per column; only the requested columns are selected.</summary>
public sealed partial class ObjectExplorerSession
{
    private const string DetailsNameAlias = "__tsdm_name";
    private const string DetailsIdAlias = "__tsdm_id";

    internal sealed record DetailsQuery(
        string NameExpression,
        string? IdExpression,
        string From,
        IReadOnlyDictionary<string, string> Columns,
        string? Prelude = null,
        IReadOnlySet<string>? PreludeColumns = null);

    private static readonly IReadOnlyDictionary<string, string> UserTypeNames = new Dictionary<string, string>
    {
        ["S"] = "SqlLogin",
        ["U"] = "WindowsUser",
        ["G"] = "WindowsGroup",
        ["C"] = "Certificate",
        ["K"] = "AsymmetricKey",
        ["E"] = "ExternalUser",
        ["X"] = "ExternalGroup"
    };

    private static string PrincipalTypeExpression(string column) =>
        "CASE " + column + string.Concat(UserTypeNames.Select(pair => $" WHEN '{pair.Key}' THEN N'{pair.Value}'")) +
        " END";

    private static string Flag(string expression) => $"CAST({expression} AS bit)";

    private static string Exists(string query) => $"CAST(CASE WHEN EXISTS ({query}) THEN 1 ELSE 0 END AS bit)";

    private const string DatabaseSpacePrelude = """
        DECLARE @space TABLE (database_id int PRIMARY KEY, data_kb bigint, index_kb bigint, available_kb bigint, default_fg sysname NULL);
        DECLARE @db_id int = 0, @db_name sysname, @db_sql nvarchar(max);
        WHILE 1 = 1
        BEGIN
            SELECT TOP (1) @db_id = database_id, @db_name = name
            FROM sys.databases
            WHERE database_id > @db_id AND state = 0 AND HAS_DBACCESS(name) = 1
            ORDER BY database_id;
            IF @@ROWCOUNT = 0 BREAK;
            SET @db_sql = N'USE ' + QUOTENAME(@db_name) + N';
                SELECT DB_ID(),
                       ISNULL(SUM(CASE WHEN p.index_id < 2 THEN a.used_pages ELSE 0 END), 0) * 8,
                       ISNULL(SUM(CASE WHEN p.index_id >= 2 THEN a.used_pages ELSE 0 END), 0) * 8,
                       (SELECT SUM(CAST(f.size - ISNULL(FILEPROPERTY(f.name, ''SpaceUsed''), 0) AS bigint)) * 8
                        FROM sys.database_files AS f WHERE f.type = 0),
                       (SELECT name FROM sys.filegroups WHERE is_default = 1)
                FROM sys.partitions AS p
                JOIN sys.allocation_units AS a ON a.container_id = p.partition_id;';
            BEGIN TRY
                INSERT INTO @space EXEC (@db_sql);
            END TRY
            BEGIN CATCH
            END CATCH;
        END;

        """;

    internal static readonly DetailsQuery DatabasesDetails = new(
        "d.name",
        null,
        """
        FROM sys.databases AS d
        LEFT JOIN sys.database_recovery_status AS rs ON rs.database_id = d.database_id
        LEFT JOIN @space AS sp ON sp.database_id = d.database_id
        """,
        new Dictionary<string, string>
        {
            ["recoveryModel"] = "CASE d.recovery_model WHEN 1 THEN N'Full' WHEN 2 THEN N'BulkLogged' WHEN 3 THEN N'Simple' END",
            ["compatibilityLevel"] = "CAST(d.compatibility_level AS int)",
            ["collation"] = "d.collation_name",
            ["owner"] = "SUSER_SNAME(d.owner_sid)",
            ["containmentType"] = "CASE d.containment WHEN 0 THEN N'None' WHEN 1 THEN N'Partial' END",
            ["dateCreated"] = "d.create_date",
            ["id"] = "d.database_id",
            ["lastBackupDate"] =
                "(SELECT MAX(b.backup_finish_date) FROM msdb.dbo.backupset AS b WHERE b.database_name = d.name AND b.type = 'D')",
            ["lastLogBackupDate"] =
                "(SELECT MAX(b.backup_finish_date) FROM msdb.dbo.backupset AS b WHERE b.database_name = d.name AND b.type = 'L')",
            ["sizeMb"] =
                "(SELECT CAST(SUM(CAST(mf.size AS bigint)) * 8 / 1024.0 AS decimal(18, 2)) FROM sys.master_files AS mf WHERE mf.database_id = d.database_id)",
            ["spaceAvailableKb"] = "sp.available_kb",
            ["dataSpaceUsedKb"] = "sp.data_kb",
            ["indexSpaceUsedKb"] = "sp.index_kb",
            ["systemDatabase"] = Flag("CASE WHEN d.database_id <= 4 THEN 1 ELSE 0 END"),
            ["readOnly"] = "d.is_read_only",
            ["defaultFileGroup"] = "sp.default_fg",
            ["primaryFilePath"] =
                "(SELECT LEFT(mf.physical_name, LEN(mf.physical_name) - CHARINDEX(N'/', REVERSE(REPLACE(mf.physical_name, N'\\', N'/')))) FROM sys.master_files AS mf WHERE mf.database_id = d.database_id AND mf.file_id = 1)",
            ["caseSensitive"] = Flag("CASE WHEN d.collation_name LIKE N'%[_]CS[_]%' OR d.collation_name LIKE N'%[_]BIN%' THEN 1 ELSE 0 END"),
            ["ownershipChaining"] = "d.is_db_chaining_on",
            ["trustworthyEnabled"] = "d.is_trustworthy_on",
            ["brokerEnabled"] = "d.is_broker_enabled",
            ["fullTextEnabled"] = "d.is_fulltext_enabled",
            ["autoCloseEnabled"] = "d.is_auto_close_on",
            ["autoShrinkEnabled"] = "d.is_auto_shrink_on",
            ["autoCreateStatisticsEnabled"] = "d.is_auto_create_stats_on",
            ["autoUpdateStatisticsEnabled"] = "d.is_auto_update_stats_on",
            ["ansiNullDefault"] = "d.is_ansi_null_default_on",
            ["ansiNullEnabled"] = "d.is_ansi_nulls_on",
            ["ansiPaddingEnabled"] = "d.is_ansi_padding_on",
            ["ansiWarningsEnabled"] = "d.is_ansi_warnings_on",
            ["arithabortEnabled"] = "d.is_arithabort_on",
            ["quotedIdentifiers"] = "d.is_quoted_identifier_on",
            ["guid"] = "rs.database_guid"
        },
        DatabaseSpacePrelude,
        new HashSet<string>(StringComparer.Ordinal) { "spaceAvailableKb", "dataSpaceUsedKb", "indexSpaceUsedKb", "defaultFileGroup" });

    private const string ObjectSpaceApply = """
        OUTER APPLY (
            SELECT ISNULL(SUM(CASE WHEN p.index_id < 2 THEN a.used_pages ELSE 0 END), 0) * 8 AS data_kb,
                   ISNULL(SUM(CASE WHEN p.index_id >= 2 THEN a.used_pages ELSE 0 END), 0) * 8 AS index_kb
            FROM sys.partitions AS p
            JOIN sys.allocation_units AS a ON a.container_id = p.partition_id
            WHERE p.object_id = t.object_id) AS sz
        """;

    internal static readonly DetailsQuery TablesDetails = new(
        "t.name",
        "t.object_id",
        $"""
        FROM sys.tables AS t
        JOIN sys.schemas AS s ON s.schema_id = t.schema_id
        {ObjectSpaceApply}
        """,
        new Dictionary<string, string>
        {
            ["createDate"] = "t.create_date",
            ["systemObject"] = "t.is_ms_shipped",
            ["rowCount"] =
                "(SELECT ISNULL(SUM(p.rows), 0) FROM sys.partitions AS p WHERE p.object_id = t.object_id AND p.index_id < 2)",
            ["dataSpaceUsedKb"] = "sz.data_kb",
            ["indexSpaceUsedKb"] = "sz.index_kb",
            ["fileGroup"] =
                "(SELECT TOP (1) ds.name FROM sys.indexes AS i JOIN sys.data_spaces AS ds ON ds.data_space_id = i.data_space_id WHERE i.object_id = t.object_id AND i.index_id < 2)",
            ["owner"] = "USER_NAME(COALESCE(t.principal_id, s.principal_id))",
            ["replicated"] = "t.is_replicated",
            ["memoryOptimized"] = "t.is_memory_optimized",
            ["durability"] = "CASE t.durability WHEN 0 THEN N'SchemaAndData' WHEN 1 THEN N'SchemaOnly' END",
            ["isPartitioned"] = Exists(
                "SELECT 1 FROM sys.indexes AS i JOIN sys.partition_schemes AS ps ON ps.data_space_id = i.data_space_id WHERE i.object_id = t.object_id AND i.index_id < 2"),
            ["hasCompressedPartitions"] = Exists(
                "SELECT 1 FROM sys.partitions AS p WHERE p.object_id = t.object_id AND p.data_compression > 0")
        });

    private static readonly DetailsQuery ViewsDetails = new(
        "v.name",
        "v.object_id",
        """
        FROM sys.all_views AS v
        JOIN sys.schemas AS s ON s.schema_id = v.schema_id
        """,
        new Dictionary<string, string>
        {
            ["createDate"] = "v.create_date",
            ["owner"] = "USER_NAME(COALESCE(v.principal_id, s.principal_id))",
            ["dateLastModified"] = "v.modify_date",
            ["encrypted"] = Flag("ISNULL(OBJECTPROPERTY(v.object_id, 'IsEncrypted'), 0)")
        });

    private static readonly DetailsQuery ModulesDetails = new(
        "o.name",
        "o.object_id",
        """
        FROM sys.all_objects AS o
        JOIN sys.schemas AS s ON s.schema_id = o.schema_id
        LEFT JOIN sys.all_sql_modules AS m ON m.object_id = o.object_id
        LEFT JOIN sys.assembly_modules AS am ON am.object_id = o.object_id
        LEFT JOIN sys.assemblies AS asm ON asm.assembly_id = am.assembly_id
        WHERE o.type IN ('P', 'PC', 'X', 'RF', 'FN', 'IF', 'TF', 'FS', 'FT', 'AF')
        """,
        new Dictionary<string, string>
        {
            ["createDate"] = "o.create_date",
            ["owner"] = "USER_NAME(COALESCE(o.principal_id, s.principal_id))",
            ["dateLastModified"] = "o.modify_date",
            ["markedForReplication"] = Flag("ISNULL(OBJECTPROPERTY(o.object_id, 'IsReplProc'), 0)"),
            ["encrypted"] = Flag("ISNULL(OBJECTPROPERTY(o.object_id, 'IsEncrypted'), 0)"),
            ["systemObject"] = "o.is_ms_shipped",
            ["recompile"] = "ISNULL(m.is_recompiled, CAST(0 AS bit))",
            ["nativelyCompiled"] = "ISNULL(m.uses_native_compilation, CAST(0 AS bit))",
            ["schemaBound"] = "ISNULL(m.is_schema_bound, CAST(0 AS bit))",
            ["assemblyName"] = "asm.name",
            ["className"] = "am.assembly_class"
        });

    private static readonly DetailsQuery IndexesDetails = new(
        "i.name",
        null,
        """
        FROM sys.indexes AS i
        LEFT JOIN sys.data_spaces AS ds ON ds.data_space_id = i.data_space_id
        LEFT JOIN sys.key_constraints AS kc ON kc.parent_object_id = i.object_id AND kc.unique_index_id = i.index_id
        WHERE i.object_id = @id AND i.index_id > 0 AND i.name IS NOT NULL
        """,
        new Dictionary<string, string>
        {
            ["fileGroup"] = "ds.name",
            ["fillFactor"] = "CAST(i.fill_factor AS int)",
            ["indexType"] =
                "CASE i.type WHEN 1 THEN N'Clustered' WHEN 2 THEN N'NonClustered' WHEN 3 THEN N'Xml' WHEN 4 THEN N'Spatial' " +
                "WHEN 5 THEN N'ClusteredColumnstore' WHEN 6 THEN N'NonClusteredColumnstore' WHEN 7 THEN N'NonClusteredHash' ELSE i.type_desc END",
            ["systemNamed"] = "ISNULL(kc.is_system_named, CAST(0 AS bit))",
            ["unique"] = "i.is_unique",
            ["spaceUsedKb"] =
                "(SELECT ISNULL(SUM(a.used_pages), 0) * 8 FROM sys.partitions AS p JOIN sys.allocation_units AS a ON a.container_id = p.partition_id WHERE p.object_id = i.object_id AND p.index_id = i.index_id)",
            ["memoryOptimized"] = Flag("ISNULL(OBJECTPROPERTY(i.object_id, 'TableIsMemoryOptimized'), 0)"),
            ["isPartitioned"] = Flag("CASE WHEN ds.type = 'PS' THEN 1 ELSE 0 END"),
            ["hasCompressedPartitions"] = Exists(
                "SELECT 1 FROM sys.partitions AS p WHERE p.object_id = i.object_id AND p.index_id = i.index_id AND p.data_compression > 0"),
            ["compressionDelay"] = "i.compression_delay"
        });

    private static readonly DetailsQuery LoginsDetails = new(
        "p.name",
        "p.principal_id",
        "FROM sys.server_principals AS p WHERE p.type IN ('S', 'U', 'G', 'E', 'X', 'C', 'K')",
        new Dictionary<string, string>
        {
            ["createDate"] = "p.create_date",
            ["defaultDatabase"] = "p.default_database_name",
            ["disabled"] = "p.is_disabled",
            ["locked"] = Flag("ISNULL(CAST(LOGINPROPERTY(p.name, 'IsLocked') AS int), 0)"),
            ["passwordExpired"] = Flag("ISNULL(CAST(LOGINPROPERTY(p.name, 'IsExpired') AS int), 0)"),
            ["systemObject"] = Flag("CASE WHEN p.principal_id = 1 OR p.name LIKE N'##%' OR p.name LIKE N'NT SERVICE\\%' OR p.name LIKE N'NT AUTHORITY\\%' THEN 1 ELSE 0 END"),
            ["loginType"] = PrincipalTypeExpression("p.type"),
            ["windowsLoginAccessType"] =
                "CASE WHEN p.type NOT IN ('U', 'G') THEN N'NonNTLogin' WHEN EXISTS (SELECT 1 FROM sys.server_permissions AS sp " +
                "WHERE sp.grantee_principal_id = p.principal_id AND sp.type = 'COSQ' AND sp.state = 'D') THEN N'Deny' ELSE N'Grant' END"
        });

    private static readonly DetailsQuery UsersDetails = new(
        "u.name",
        "u.principal_id",
        "FROM sys.database_principals AS u WHERE u.type IN ('S', 'U', 'G', 'E', 'X', 'C', 'K')",
        new Dictionary<string, string>
        {
            ["schema"] = "u.default_schema_name",
            ["createDate"] = "u.create_date",
            ["login"] = "SUSER_SNAME(u.sid)",
            ["loginType"] = PrincipalTypeExpression("u.type"),
            ["dateLastModified"] = "u.modify_date",
            ["defaultSchema"] = "u.default_schema_name"
        });

    /// <summary>Builds the details query for <paramref name="query"/> selecting only <paramref name="columnIds"/>,
    /// or null when none of them has an expression.</summary>
    internal static string? BuildDetailsSql(DetailsQuery query, IReadOnlyCollection<string> columnIds)
    {
        var selected = columnIds.Where(query.Columns.ContainsKey).Distinct(StringComparer.Ordinal).ToArray();
        if (selected.Length == 0)
            return null;

        var sql = new StringBuilder();
        var needsPrelude = query.Prelude != null &&
            selected.Any(id => query.PreludeColumns?.Contains(id) == true);
        if (query.Prelude != null)
        {
            if (needsPrelude)
                sql.Append(query.Prelude);
            else
                sql.Append("DECLARE @space TABLE (database_id int, data_kb bigint, index_kb bigint, available_kb bigint, default_fg sysname NULL);\n");
        }

        sql.Append("SELECT ").Append(query.NameExpression).Append(" AS ").Append(DetailsNameAlias);
        sql.Append(", ").Append(query.IdExpression ?? "CAST(NULL AS int)").Append(" AS ").Append(DetailsIdAlias);
        foreach (var id in selected)
            sql.Append(",\n       ").Append(query.Columns[id]).Append(" AS ").Append(QuoteIdentifier(id));
        sql.Append('\n').Append(query.From).Append(';');
        return sql.ToString();
    }

    public async Task<IReadOnlyList<ObjectExplorerDetailsRow>> LoadDetailsAsync(
        ObjectExplorerNode folder,
        IReadOnlyCollection<string> columnIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(folder);
        ArgumentNullException.ThrowIfNull(columnIds);
        ObjectDisposedException.ThrowIf(_disposed, this);

        var type = ObjectExplorerDetailsColumns.ResolveFolderType(folder);
        var query = type switch
        {
            ObjectExplorerDetailsFolderType.Databases => DatabasesDetails,
            ObjectExplorerDetailsFolderType.Tables => TablesDetails,
            ObjectExplorerDetailsFolderType.Views => ViewsDetails,
            ObjectExplorerDetailsFolderType.StoredProcedures => ModulesDetails,
            ObjectExplorerDetailsFolderType.Indexes => IndexesDetails,
            ObjectExplorerDetailsFolderType.Logins => LoginsDetails,
            ObjectExplorerDetailsFolderType.Users => UsersDetails,
            _ => null
        };
        if (query == null || BuildDetailsSql(query, columnIds) is not { } sql)
            return [];

        var serverScoped = type is ObjectExplorerDetailsFolderType.Databases or ObjectExplorerDetailsFolderType.Logins;
        if (!serverScoped && string.IsNullOrWhiteSpace(folder.DatabaseName))
            return [];
        int? objectId = null;
        if (type == ObjectExplorerDetailsFolderType.Indexes)
        {
            objectId = folder.ObjectId ?? folder.Parent?.ObjectId;
            if (objectId == null)
                return [];
        }

        await using var connection = await _openPooled(cancellationToken).ConfigureAwait(false);
        var initialDatabase = connection.Database;
        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = serverScoped ? sql : BuildDatabaseScopedSql(folder.DatabaseName!, initialDatabase, sql);
            if (objectId is { } id)
                command.Parameters.Add("@id", SqlDbType.Int).Value = id;
            using var cancelCommand = cancellationToken.Register(() =>
            {
                try
                {
                    command.Cancel();
                }
                catch (Exception)
                {
                    // Best-effort server cancel when the details view moves to another folder.
                }
            });

            try
            {
                await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                var rows = new List<ObjectExplorerDetailsRow>();
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    var values = new Dictionary<string, object?>(StringComparer.Ordinal);
                    for (var i = 2; i < reader.FieldCount; i++)
                        values[reader.GetName(i)] = reader.IsDBNull(i) ? null : reader.GetValue(i);
                    rows.Add(new ObjectExplorerDetailsRow(
                        reader.GetString(0),
                        reader.IsDBNull(1) ? null : reader.GetInt32(1),
                        values));
                }
                return rows;
            }
            catch (SqlException) when (cancellationToken.IsCancellationRequested)
            {
                throw new OperationCanceledException(cancellationToken);
            }
        }
        finally
        {
            if (!serverScoped)
                await RestoreDatabaseContextAsync(connection, initialDatabase).ConfigureAwait(false);
        }
    }
}
