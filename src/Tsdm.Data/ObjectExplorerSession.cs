using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;
using Tsdm.Core;

namespace Tsdm.Data;

/// <summary>An Object Explorer server connection that owns pooled metadata access and opens
/// independent non-pooled query sessions (OE-001 §7, QE-005 §7).</summary>
public interface IServerSession : IObjectExplorerConnection
{
    Task<IQuerySession> OpenQuerySessionAsync(CancellationToken cancellationToken = default);

    /// <summary>Opens a query session whose current database is <paramref name="database"/>
    /// (New Query from an Object Explorer database node, SH-003 §7 Behavior 4).</summary>
    Task<IQuerySession> OpenQuerySessionAsync(string database, CancellationToken cancellationToken = default);

    /// <summary>Opens a dedicated SQL connection for SMO scripting (OE-006 §7). The caller owns
    /// and disposes the returned connection.</summary>
    Task<SqlConnection> OpenScriptingConnectionAsync(CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Scripting connection is not supported by this session.");

    /// <summary>Opens a scripting connection with the specified initial catalog for SMO data reads.</summary>
    Task<SqlConnection> OpenScriptingConnectionAsync(string database, CancellationToken cancellationToken) =>
        OpenScriptingConnectionAsync(cancellationToken);

    IFlatFileCatalog CreateFlatFileCatalog(string database) =>
        throw new NotSupportedException("Flat file catalog is not supported by this session.");

    /// <summary>Opens a dedicated task dialog session for New Database (DLG-002 §7.1, DLG-005 §9).</summary>
    Task<TaskDialogSession<INewDatabaseSession>> OpenNewDatabaseSessionAsync(CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("New Database session is not supported by this session.");

    /// <summary>Opens a dedicated task dialog session for Server Properties (DLG-002 §7.1, DLG-003 §9).</summary>
    Task<TaskDialogSession<IServerPropertiesSession>> OpenServerPropertiesSessionAsync(CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Server Properties session is not supported by this session.");

    /// <summary>Opens a dedicated task dialog session for Database Properties (DLG-002 §7.1, DLG-004 §9).</summary>
    Task<TaskDialogSession<IDatabasePropertiesSession>> OpenDatabasePropertiesSessionAsync(
        string databaseName,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Database Properties session is not supported by this session.");

    /// <summary>Opens a dedicated task dialog session for Table Properties (DLG-002 §7.1, DLG-006 §9).</summary>
    Task<TaskDialogSession<ITablePropertiesSession>> OpenTablePropertiesSessionAsync(
        string databaseName,
        string schemaName,
        string tableName,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Table Properties session is not supported by this session.");

    /// <summary>Opens a dedicated task dialog session for Login - New (<paramref name="loginName"/> null)
    /// or Login Properties (DLG-002 §7.1, DLG-007 §7.1, §9).</summary>
    Task<TaskDialogSession<ILoginSession>> OpenLoginSessionAsync(
        string? loginName,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Login session is not supported by this session.");

    /// <summary>Opens a dedicated connection for New Alert / Alert Properties (P2-013 §9).</summary>
    Task<TaskDialogSession<IAgentAlertSession>> OpenAgentAlertSessionAsync(
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Agent alert session is not supported by this session.");

    /// <summary>Opens a dedicated connection for New Operator / Operator Properties (P2-013 §9).</summary>
    Task<TaskDialogSession<IAgentOperatorSession>> OpenAgentOperatorSessionAsync(
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Agent operator session is not supported by this session.");

    /// <summary>Opens a dedicated connection for New Proxy / Proxy Account Properties (P2-013 §9).</summary>
    Task<TaskDialogSession<IAgentProxySession>> OpenAgentProxySessionAsync(
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Agent proxy session is not supported by this session.");

    /// <summary>Returns the reader of <paramref name="databaseName"/>'s Query Store reports; each read opens its own
    /// connection in that database (P2-015 §7.2).</summary>
    IQueryStoreReportSource OpenQueryStoreReportSource(string databaseName) =>
        throw new NotSupportedException("Query Store reports are not supported by this session.");

    /// <summary>Opens a dedicated connection for SQL Server Agent Properties and Configure Agent Error Logs (P2-013 §4, §9).</summary>
    Task<TaskDialogSession<IAgentPropertiesSession>> OpenAgentPropertiesSessionAsync(
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Agent properties session is not supported by this session.");

    /// <summary>Opens a dedicated connection in <paramref name="databaseName"/> for Table Designer saves
    /// (DLG-008 §7 Save and change script 10).</summary>
    Task<ITableDesignerSession> OpenTableDesignerSessionAsync(
        string databaseName,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Table Designer session is not supported by this session.");

    /// <summary>Opens a dedicated session in <paramref name="databaseName"/> for Edit Top Rows (OE-007 §7, §9).
    /// Returns <see langword="null"/> when the session only supports read-only query loading.</summary>
    Task<IEditRowsSession?> OpenEditRowsSessionAsync(
        string databaseName,
        string schemaName,
        string tableName,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IEditRowsSession?>(null);

    /// <summary>Opens a dedicated task dialog session for Delete Object and Object Dependencies (DLG-011 §7, §9; OE-004 §6.12).</summary>
    Task<TaskDialogSession<IDeleteObjectSession>> OpenDeleteObjectSessionAsync(
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Delete Object session is not supported by this session.");

    /// <summary>Reads the entries of database engine error log <paramref name="archiveNumber"/>
    /// (0 = current) for the read-only viewer tab (OE-004 §6.11, §9).</summary>
    Task<IReadOnlyList<ErrorLogEntry>> ReadErrorLogAsync(
        int archiveNumber,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Error log reading is not supported by this session.");
}

public sealed partial class ObjectExplorerSession : IServerSession
{
    internal const string SessionFactsSql = """
        SELECT @@SPID AS spid,
               SUSER_SNAME() AS login_name,
               DB_NAME() AS database_name,
               SERVERPROPERTY('ServerName') AS server_name,
               SERVERPROPERTY('ProductVersion') AS product_version,
               SERVERPROPERTY('ProductLevel') AS product_level,
               SERVERPROPERTY('Edition') AS edition,
               SERVERPROPERTY('EngineEdition') AS engine_edition,
               IS_SRVROLEMEMBER('sysadmin') AS is_sysadmin,
               (SELECT CONVERT(int, value_in_use) FROM sys.configurations WHERE name = N'Agent XPs') AS agent_xps,
               (SELECT CONVERT(int, value_in_use) FROM sys.configurations WHERE name = N'default trace enabled') AS default_trace;
        """;

    internal const string DatabasesSql = """
        SELECT name,
               database_id,
               state_desc,
               is_read_only,
               user_access_desc,
               source_database_id
        FROM sys.databases
        WHERE database_id > 4 AND source_database_id IS NULL;
        """;

    internal const string SystemDatabasesSql = """
        SELECT name,
               database_id,
               state_desc,
               is_read_only,
               user_access_desc,
               source_database_id
        FROM sys.databases
        WHERE database_id <= 4;
        """;

    internal const string DatabaseSnapshotsSql = """
        SELECT name,
               database_id,
               state_desc,
               is_read_only,
               user_access_desc,
               source_database_id
        FROM sys.databases
        WHERE source_database_id IS NOT NULL;
        """;

    internal const string DatabaseAccessSql = "SELECT HAS_DBACCESS(@name);";

    internal const string UserTablesSql = """
        SELECT s.name,
               t.name,
               t.object_id,
               t.is_ms_shipped,
               t.create_date,
               t.temporal_type,
               t.is_external,
               t.is_node,
               t.is_edge,
               t.is_filetable
        FROM sys.tables AS t
        JOIN sys.schemas AS s ON s.schema_id = t.schema_id
        WHERE t.is_ms_shipped = 0
          AND t.is_filetable = 0
          AND t.is_external = 0
          AND t.is_node = 0
          AND t.is_edge = 0;
        """;

    internal const string SystemTablesSql = """
        SELECT s.name,
               t.name,
               t.object_id,
               t.is_ms_shipped,
               t.create_date,
               t.temporal_type,
               t.is_external,
               t.is_node,
               t.is_edge,
               t.is_filetable
        FROM sys.tables AS t
        JOIN sys.schemas AS s ON s.schema_id = t.schema_id
        WHERE t.is_ms_shipped = 1;
        """;

    internal const string FileTablesSql = """
        SELECT s.name,
               t.name,
               t.object_id,
               t.is_ms_shipped,
               t.create_date,
               t.temporal_type,
               t.is_external,
               t.is_node,
               t.is_edge,
               t.is_filetable
        FROM sys.tables AS t
        JOIN sys.schemas AS s ON s.schema_id = t.schema_id
        WHERE t.is_ms_shipped = 0
          AND t.is_filetable = 1;
        """;

    internal const string ExternalTablesSql = """
        SELECT s.name,
               t.name,
               t.object_id,
               t.is_ms_shipped,
               t.create_date,
               t.temporal_type,
               t.is_external,
               t.is_node,
               t.is_edge,
               t.is_filetable
        FROM sys.tables AS t
        JOIN sys.schemas AS s ON s.schema_id = t.schema_id
        WHERE t.is_ms_shipped = 0
          AND t.is_filetable = 0
          AND t.is_external = 1;
        """;

    internal const string GraphTablesSql = """
        SELECT s.name,
               t.name,
               t.object_id,
               t.is_ms_shipped,
               t.create_date,
               t.temporal_type,
               t.is_external,
               t.is_node,
               t.is_edge,
               t.is_filetable
        FROM sys.tables AS t
        JOIN sys.schemas AS s ON s.schema_id = t.schema_id
        WHERE t.is_ms_shipped = 0
          AND t.is_filetable = 0
          AND t.is_external = 0
          AND (t.is_node = 1 OR t.is_edge = 1);
        """;

    internal const string UserViewsSql = """
        SELECT s.name,
               v.name,
               v.object_id,
               v.is_ms_shipped,
               v.create_date
        FROM sys.views AS v
        JOIN sys.schemas AS s ON s.schema_id = v.schema_id
        WHERE v.is_ms_shipped = 0;
        """;

    internal const string SystemViewsSql = """
        SELECT s.name,
               v.name,
               v.object_id,
               v.is_ms_shipped,
               v.create_date
        FROM sys.all_views AS v
        JOIN sys.schemas AS s ON s.schema_id = v.schema_id
        WHERE v.is_ms_shipped = 1;
        """;

    private const string ColumnsSql = """
        SELECT c.name, c.column_id, t.name,
               CASE WHEN t.is_user_defined = 1
                    THEN QUOTENAME(SCHEMA_NAME(t.schema_id)) + N'.' + QUOTENAME(t.name) END,
               c.max_length, c.precision, c.scale,
               CAST(CASE WHEN c.xml_collection_id > 0 THEN 1 ELSE 0 END AS bit),
               c.is_nullable,
               CAST(CASE WHEN EXISTS (
                   SELECT 1
                   FROM sys.index_columns AS ic
                   JOIN sys.indexes AS i ON i.object_id = ic.object_id AND i.index_id = ic.index_id
                   WHERE ic.object_id = c.object_id AND ic.column_id = c.column_id
                     AND ic.key_ordinal > 0 AND i.is_primary_key = 1
               ) THEN 1 ELSE 0 END AS bit),
               CAST(CASE WHEN EXISTS (
                   SELECT 1 FROM sys.foreign_key_columns AS fk
                   WHERE fk.parent_object_id = c.object_id AND fk.parent_column_id = c.column_id
               ) THEN 1 ELSE 0 END AS bit),
               c.is_computed
        FROM sys.all_columns AS c
        JOIN sys.types AS t ON t.user_type_id = c.user_type_id
        WHERE c.object_id = @id
        ORDER BY c.column_id;
        """;

    private const string SelectColumnNamesSql = """
        SELECT c.name
        FROM sys.all_columns AS c
        WHERE c.object_id = @id
        ORDER BY c.column_id;
        """;

    private const string KeysSql = """
        SELECT name, type FROM sys.key_constraints WHERE parent_object_id = @id
        UNION ALL
        SELECT name, type FROM sys.foreign_keys WHERE parent_object_id = @id;
        """;

    private const string ConstraintsSql = """
        SELECT name, type FROM sys.check_constraints WHERE parent_object_id = @id
        UNION ALL
        SELECT name, type FROM sys.default_constraints WHERE parent_object_id = @id;
        """;

    internal const string TableTriggersSql = """
        SELECT t.name,
               t.object_id,
               t.is_disabled,
               OBJECT_SCHEMA_NAME(t.object_id)
        FROM sys.triggers AS t
        WHERE t.parent_class = 1
          AND t.parent_id = @id;
        """;

    internal const string TableIndexesSql = """
        SELECT name,
               index_id,
               type,
               type_desc,
               is_unique,
               is_primary_key,
               is_unique_constraint,
               is_disabled
        FROM sys.indexes
        WHERE object_id = @id
          AND index_id > 0
          AND is_hypothetical = 0
          AND name IS NOT NULL;
        """;

    internal const string TableStatisticsSql = """
        SELECT s.name,
               s.stats_id,
               CAST(CASE WHEN EXISTS (
                   SELECT 1
                   FROM sys.indexes AS i
                   WHERE i.object_id = s.object_id
                     AND i.index_id = s.stats_id
                     AND i.index_id > 0)
                   THEN 1 ELSE 0 END AS bit) AS is_index_stat
        FROM sys.stats AS s
        WHERE s.object_id = @id;
        """;

    internal const string ServerLoginsSql = """
        SELECT name,
               principal_id,
               type,
               is_disabled
        FROM sys.server_principals
        WHERE type IN ('S', 'U', 'G', 'E', 'X', 'C', 'K');
        """;

    internal const string ServerRolesSql = """
        SELECT name,
               principal_id,
               is_fixed_role
        FROM sys.server_principals
        WHERE type = 'R';
        """;

    internal const string CredentialsSql = """
        SELECT name,
               credential_id
        FROM sys.credentials;
        """;

    private const string BackupDevicesSql = "SELECT name FROM sys.backup_devices;";
    private const string LinkedServersSql = "SELECT name, server_id FROM sys.servers WHERE is_linked = 1;";
    private const string ServerTriggersSql = "SELECT name, object_id, is_disabled FROM sys.server_triggers;";
    private const string ErrorLogsSql = "EXEC master.sys.xp_enumerrorlogs;";
    private const string ReadErrorLogSqlFormat = "EXEC master.sys.xp_readerrorlog {0}, 1;";

    private const string EventSessionsSql = """
        IF HAS_PERMS_BY_NAME(NULL, NULL, CASE WHEN CONVERT(int, SERVERPROPERTY('ProductMajorVersion')) >= 16
            THEN 'VIEW SERVER PERFORMANCE STATE' ELSE 'VIEW SERVER STATE' END) = 1
        BEGIN
            SELECT s.name, s.event_session_id, CONVERT(bit, CASE WHEN r.name IS NULL THEN 0 ELSE 1 END)
            FROM sys.server_event_sessions AS s
            LEFT JOIN sys.dm_xe_sessions AS r ON r.name = s.name;
        END
        ELSE
        BEGIN
            SELECT name, event_session_id, CONVERT(bit, NULL)
            FROM sys.server_event_sessions;
        END;
        """;

    internal const string UserStoredProceduresSql = """
        SELECT s.name,
               p.name,
               p.object_id,
               p.is_ms_shipped,
               p.create_date
        FROM sys.procedures AS p
        JOIN sys.schemas AS s ON s.schema_id = p.schema_id
        WHERE p.is_ms_shipped = 0;
        """;

    internal const string SystemStoredProceduresSql = """
        SELECT s.name,
               o.name,
               o.object_id,
               o.is_ms_shipped,
               o.create_date
        FROM sys.all_objects AS o
        JOIN sys.schemas AS s ON s.schema_id = o.schema_id
        WHERE o.type IN ('P', 'PC', 'RF', 'X')
          AND o.is_ms_shipped = 1;
        """;

    internal const string TableValuedFunctionsSql = """
        SELECT s.name,
               o.name,
               o.object_id,
               o.type,
               o.is_ms_shipped,
               o.create_date
        FROM sys.objects AS o
        JOIN sys.schemas AS s ON s.schema_id = o.schema_id
        WHERE o.type IN ('IF', 'TF', 'FT')
          AND o.is_ms_shipped = 0;
        """;

    internal const string ScalarValuedFunctionsSql = """
        SELECT s.name,
               o.name,
               o.object_id,
               o.type,
               o.is_ms_shipped,
               o.create_date
        FROM sys.objects AS o
        JOIN sys.schemas AS s ON s.schema_id = o.schema_id
        WHERE o.type IN ('FN', 'FS')
          AND o.is_ms_shipped = 0;
        """;

    internal const string AggregateFunctionsSql = """
        SELECT s.name,
               o.name,
               o.object_id,
               o.type,
               o.is_ms_shipped,
               o.create_date
        FROM sys.objects AS o
        JOIN sys.schemas AS s ON s.schema_id = o.schema_id
        WHERE o.type = 'AF'
          AND o.is_ms_shipped = 0;
        """;

    internal const string ParametersSql = """
        SELECT p.name,
               p.parameter_id,
               t.name,
               CASE WHEN t.is_user_defined = 1
                    THEN QUOTENAME(SCHEMA_NAME(t.schema_id)) + N'.' + QUOTENAME(t.name) END,
               p.max_length,
               p.precision,
               p.scale,
               CAST(CASE WHEN p.xml_collection_id > 0 THEN 1 ELSE 0 END AS bit),
               p.is_output,
               p.has_default_value
        FROM sys.all_parameters AS p
        JOIN sys.types AS t ON t.user_type_id = p.user_type_id
        WHERE p.object_id = @id
        ORDER BY p.parameter_id;
        SELECT OBJECT_DEFINITION(@id);
        """;

    internal const string ExecuteProcedureParametersSql = """
        SELECT p.name,
               p.parameter_id,
               t.name,
               CASE WHEN t.is_user_defined = 1
                    THEN QUOTENAME(SCHEMA_NAME(t.schema_id)) + N'.' + QUOTENAME(t.name) END,
               p.max_length,
               p.precision,
               p.scale,
               CAST(CASE WHEN p.xml_collection_id > 0 THEN 1 ELSE 0 END AS bit),
               p.is_output,
               p.has_default_value,
               CASE WHEN t.is_user_defined = 1 THEN TYPE_NAME(t.system_type_id) END,
               t.is_table_type
        FROM sys.all_parameters AS p
        JOIN sys.types AS t ON t.user_type_id = p.user_type_id
        WHERE p.object_id = @id
          AND p.parameter_id > 0
        ORDER BY p.parameter_id;
        SELECT OBJECT_DEFINITION(@id);
        """;

    internal const string DatabaseTriggersSql = """
        SELECT tr.name,
               tr.object_id,
               tr.is_disabled
        FROM sys.triggers AS tr
        WHERE tr.parent_class = 0;
        """;

    internal const string UserDefinedDataTypesSql = """
        SELECT s.name,
               t.name,
               t.user_type_id
        FROM sys.types AS t
        JOIN sys.schemas AS s ON s.schema_id = t.schema_id
        WHERE t.is_user_defined = 1
          AND t.is_table_type = 0;
        """;

    internal const string UserDefinedTableTypesSql = """
        SELECT s.name,
               tt.name,
               tt.user_type_id
        FROM sys.table_types AS tt
        JOIN sys.schemas AS s ON s.schema_id = tt.schema_id;
        """;

    internal const string SequencesSql = """
        SELECT s.name,
               sq.name,
               sq.object_id,
               sq.create_date
        FROM sys.sequences AS sq
        JOIN sys.schemas AS s ON s.schema_id = sq.schema_id;
        """;

    internal const string SynonymsSql = """
        SELECT s.name,
               sn.name,
               sn.object_id,
               sn.create_date
        FROM sys.synonyms AS sn
        JOIN sys.schemas AS s ON s.schema_id = sn.schema_id;
        """;

    internal const string FilegroupsSql = """
        SELECT name,
               data_space_id
        FROM sys.filegroups;
        """;

    internal const string PartitionSchemesSql = """
        SELECT name,
               data_space_id
        FROM sys.partition_schemes;
        """;

    internal const string PartitionFunctionsSql = """
        SELECT name,
               function_id
        FROM sys.partition_functions;
        """;

    internal const string DatabaseUsersSql = """
        SELECT p.name,
               p.principal_id,
               p.type,
               CAST(CASE
                   WHEN p.principal_id = 1 THEN 1
                   WHEN EXISTS (
                       SELECT 1
                       FROM sys.database_permissions AS perm
                       WHERE perm.grantee_principal_id = p.principal_id
                         AND perm.class = 0
                         AND perm.type = 'CO'
                         AND perm.state IN ('G', 'W')
                   )
                   AND NOT EXISTS (
                       SELECT 1
                       FROM sys.database_permissions AS perm
                       WHERE perm.grantee_principal_id = p.principal_id
                         AND perm.class = 0
                         AND perm.type = 'CO'
                         AND perm.state = 'D'
                   ) THEN 1
                   ELSE 0
               END AS bit)
        FROM sys.database_principals AS p
        WHERE p.type IN ('S', 'U', 'G', 'E', 'X', 'C', 'K');
        """;

    internal const string DatabaseRolesSql = """
        SELECT name,
               principal_id,
               is_fixed_role
        FROM sys.database_principals
        WHERE type = 'R';
        """;

    internal const string ApplicationRolesSql = """
        SELECT name,
               principal_id
        FROM sys.database_principals
        WHERE type = 'A';
        """;

    internal const string SchemasSql = """
        SELECT name,
               schema_id,
               principal_id
        FROM sys.schemas;
        """;

    private readonly Func<CancellationToken, Task<SqlConnection>> _openPooled;
    private readonly Func<CancellationToken, Task<SqlConnection>> _openQuery;
    private readonly Func<string, CancellationToken, Task<SqlConnection>>? _openScripting;
    private readonly OutputLogStore? _outputLog;
    private string? _pooledConnectionString;
    private bool _disposed;

    private ObjectExplorerSession(
        ConnectionProfile profile,
        ServerFacts facts,
        string? pooledConnectionString,
        Func<CancellationToken, Task<SqlConnection>> openPooled,
        Func<CancellationToken, Task<SqlConnection>> openQuery,
        Func<string, CancellationToken, Task<SqlConnection>>? openScripting,
        OutputLogStore? outputLog)
    {
        Profile = profile;
        Facts = facts;
        _pooledConnectionString = pooledConnectionString;
        _openPooled = openPooled;
        _openQuery = openQuery;
        _openScripting = openScripting;
        _outputLog = outputLog;
    }

    public ConnectionProfile Profile { get; }

    public ServerFacts Facts { get; private set; }

    /// <summary>Opens a pooled metadata connection, runs the DLG-001 §9 session facts batch,
    /// and returns the session handle.</summary>
    public static async Task<ObjectExplorerSession> OpenAsync(
        ConnectionProfile profile,
        Func<CancellationToken, Task<SqlConnection>> openPooled,
        Func<CancellationToken, Task<SqlConnection>> openQuery,
        CancellationToken cancellationToken = default,
        Func<string, CancellationToken, Task<SqlConnection>>? openScripting = null,
        OutputLogStore? outputLog = null)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(openPooled);
        ArgumentNullException.ThrowIfNull(openQuery);

        var (facts, connectionString) = await ReadFactsAsync(profile, openPooled, outputLog, cancellationToken)
            .ConfigureAwait(false);
        return new ObjectExplorerSession(profile, facts, connectionString, openPooled, openQuery, openScripting, outputLog);
    }

    public async Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var (facts, connectionString) = await ReadFactsAsync(Profile, _openPooled, _outputLog, cancellationToken)
            .ConfigureAwait(false);
        Facts = facts;
        if (!string.IsNullOrEmpty(connectionString))
            _pooledConnectionString = connectionString;
        return facts;
    }

    /// <summary>Loads ordered column names for a table or view node without mutating tree expansion (OE-007 §9).</summary>
    public async Task<IReadOnlyList<string>> LoadColumnNamesAsync(
        ObjectExplorerNode node,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(node);
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (string.IsNullOrWhiteSpace(node.DatabaseName) || node.ObjectId is not { } objectId)
            return [];

        return await ReadDatabaseScopedEntriesAsync(
            node.DatabaseName,
            SelectColumnNamesSql,
            reader => reader.GetString(0),
            cancellationToken,
            objectId).ConfigureAwait(false);
    }

    /// <summary>Loads the parameters of a stored procedure for the Execute Stored Procedure dialog
    /// (OE-004 §6.8). Defaults come from the catalog and, for T-SQL procedures, the definition.</summary>
    public async Task<IReadOnlyList<ExecuteProcedureParameter>> LoadProcedureParametersAsync(
        ObjectExplorerNode procedure,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(procedure);
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (string.IsNullOrWhiteSpace(procedure.DatabaseName) || procedure.ObjectId is not { } objectId)
            return [];

        await using var connection = await _openPooled(cancellationToken).ConfigureAwait(false);
        var initialDatabase = connection.Database;
        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = BuildDatabaseScopedSql(procedure.DatabaseName, initialDatabase, ExecuteProcedureParametersSql);
            command.Parameters.Add("@id", SqlDbType.Int).Value = objectId;

            var rows = new List<(ParameterCatalogEntry Entry, string? BaseType, bool IsTableType)>();
            string? definition = null;
            await using (var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
            {
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    rows.Add((
                        ReadParameterEntry(reader),
                        reader.IsDBNull(10) ? null : reader.GetString(10),
                        !reader.IsDBNull(11) && reader.GetBoolean(11)));
                }

                if (await reader.NextResultAsync(cancellationToken).ConfigureAwait(false) &&
                    await reader.ReadAsync(cancellationToken).ConfigureAwait(false) &&
                    !reader.IsDBNull(0))
                {
                    definition = reader.GetString(0);
                }
            }

            var defaults = ObjectExplorerProgrammability.ParseParametersWithDefaults(definition);
            return rows
                .Where(row => !string.IsNullOrWhiteSpace(row.Entry.Name))
                .Select(row => ExecuteProcedureParameter.FromCatalog(
                    row.Entry, row.BaseType, row.IsTableType, defaults.Contains(row.Entry.Name)))
                .ToArray();
        }
        finally
        {
            await RestoreDatabaseContextAsync(connection, initialDatabase).ConfigureAwait(false);
        }
    }

    public Task LoadChildrenAsync(
        ObjectExplorerNode node,
        Action<ObjectExplorerNodeDescriptor> onChild,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(onChild);
        ObjectDisposedException.ThrowIf(_disposed, this);

        return node.FolderKind switch
        {
            ObjectExplorerFolderKind.Databases => LoadDatabaseGroupAsync(
                node,
                DatabasesSql,
                ObjectExplorerDatabases.CreateDatabasesFolderChildren,
                onChild,
                cancellationToken,
                node.Filter,
                filterColumns: new("name", Owner: "SUSER_SNAME(owner_sid)", CreateDate: "create_date")),
            ObjectExplorerFolderKind.SystemDatabases => LoadDatabaseGroupAsync(
                node,
                SystemDatabasesSql,
                ObjectExplorerDatabases.CreateSystemDatabaseNodes,
                onChild,
                cancellationToken),
            ObjectExplorerFolderKind.DatabaseSnapshots => LoadDatabaseGroupAsync(
                node,
                DatabaseSnapshotsSql,
                ObjectExplorerDatabases.CreateSnapshotNodes,
                onChild,
                cancellationToken),
            ObjectExplorerFolderKind.Database => LoadDatabaseChildrenAsync(node, onChild, cancellationToken),
            ObjectExplorerFolderKind.Tables => LoadTableGroupAsync(
                node,
                UserTablesSql,
                ObjectExplorerTablesAndViews.CreateTablesFolderChildren,
                onChild,
                cancellationToken,
                node.Filter),
            ObjectExplorerFolderKind.SystemTables => LoadTableGroupAsync(
                node,
                SystemTablesSql,
                ObjectExplorerTablesAndViews.CreateSystemTableNodes,
                onChild,
                cancellationToken,
                node.Filter),
            ObjectExplorerFolderKind.FileTables => LoadTableGroupAsync(
                node,
                FileTablesSql,
                ObjectExplorerTablesAndViews.CreateFileTableNodes,
                onChild,
                cancellationToken),
            ObjectExplorerFolderKind.ExternalTables => LoadTableGroupAsync(
                node,
                ExternalTablesSql,
                ObjectExplorerTablesAndViews.CreateExternalTableNodes,
                onChild,
                cancellationToken),
            ObjectExplorerFolderKind.GraphTables => LoadTableGroupAsync(
                node,
                GraphTablesSql,
                ObjectExplorerTablesAndViews.CreateGraphTableNodes,
                onChild,
                cancellationToken),
            ObjectExplorerFolderKind.Views => LoadViewGroupAsync(
                node,
                UserViewsSql,
                ObjectExplorerTablesAndViews.CreateViewsFolderChildren,
                onChild,
                cancellationToken,
                node.Filter),
            ObjectExplorerFolderKind.SystemViews => LoadViewGroupAsync(
                node,
                SystemViewsSql,
                ObjectExplorerTablesAndViews.CreateSystemViewNodes,
                onChild,
                cancellationToken,
                node.Filter),
            ObjectExplorerFolderKind.Table => EmitObjectChildFoldersAsync(
                node,
                ObjectExplorerTablesAndViews.CreateTableChildFolders,
                onChild,
                cancellationToken),
            ObjectExplorerFolderKind.View => EmitObjectChildFoldersAsync(
                node,
                ObjectExplorerTablesAndViews.CreateViewChildFolders,
                onChild,
                cancellationToken),
            ObjectExplorerFolderKind.Columns when node.Parent?.FolderKind is ObjectExplorerFolderKind.Table or ObjectExplorerFolderKind.View =>
                LoadObjectGroupAsync(node, ColumnsSql, ReadColumnEntry, ObjectExplorerTableChildren.CreateColumns,
                    onChild, cancellationToken),
            ObjectExplorerFolderKind.Keys =>
                LoadObjectGroupAsync(node, KeysSql, ReadNamedEntry, ObjectExplorerTableChildren.CreateNamedNodes,
                    onChild, cancellationToken),
            ObjectExplorerFolderKind.Constraints =>
                LoadObjectGroupAsync(node, ConstraintsSql, ReadNamedEntry, ObjectExplorerTableChildren.CreateNamedNodes,
                    onChild, cancellationToken),
            ObjectExplorerFolderKind.Triggers when node.Parent?.FolderKind == ObjectExplorerFolderKind.Table =>
                LoadObjectGroupAsync(node, TableTriggersSql, ReadTriggerEntry,
                    entries => ObjectExplorerTableChildren.CreateTriggers(entries, node.DatabaseName, node.SchemaName),
                    onChild, cancellationToken),
            ObjectExplorerFolderKind.Indexes when node.Parent?.FolderKind == ObjectExplorerFolderKind.Table =>
                LoadObjectGroupAsync(node, TableIndexesSql, ReadIndexEntry,
                    entries => ObjectExplorerTableChildren.CreateIndexes(entries, node.DatabaseName, node.SchemaName),
                    onChild, cancellationToken, node.Filter, filterColumns: new("name")),
            ObjectExplorerFolderKind.Statistics when node.Parent?.FolderKind == ObjectExplorerFolderKind.Table =>
                LoadObjectGroupAsync(node, TableStatisticsSql, ReadStatisticsEntry,
                    entries => ObjectExplorerTableChildren.CreateStatistics(entries, node.DatabaseName, node.SchemaName),
                    onChild, cancellationToken),
            ObjectExplorerFolderKind.Security => EmitStaticDescriptorsAsync(
                ObjectExplorerServerSecurity.CreateSecurityChildFolders(),
                onChild,
                cancellationToken),
            ObjectExplorerFolderKind.Logins => LoadServerScopedGroupAsync(
                node,
                ServerLoginsSql,
                ReadServerLoginEntry,
                ObjectExplorerServerSecurity.CreateLoginNodes,
                onChild,
                cancellationToken,
                node.Filter,
                filterColumns: new("name", CreateDate: "create_date")),
            ObjectExplorerFolderKind.ServerRoles => LoadServerScopedGroupAsync(
                node,
                ServerRolesSql,
                ReadServerRoleEntry,
                ObjectExplorerServerSecurity.CreateServerRoleNodes,
                onChild,
                cancellationToken,
                node.Filter,
                filterColumns: new("name")),
            ObjectExplorerFolderKind.Credentials => LoadServerScopedGroupAsync(
                node,
                CredentialsSql,
                ReadCredentialEntry,
                ObjectExplorerServerSecurity.CreateCredentialNodes,
                onChild,
                cancellationToken),
            ObjectExplorerFolderKind.ServerObjects => EmitStaticDescriptorsAsync(
                ObjectExplorerServerCatalog.CreateServerObjectsFolders(), onChild, cancellationToken),
            ObjectExplorerFolderKind.Management => EmitStaticDescriptorsAsync(
                ObjectExplorerServerCatalog.CreateManagementFolders(), onChild, cancellationToken),
            ObjectExplorerFolderKind.ExtendedEvents => EmitStaticDescriptorsAsync(
                ObjectExplorerServerCatalog.CreateExtendedEventsFolders(), onChild, cancellationToken),
            ObjectExplorerFolderKind.XEventProfiler => LoadXEventProfilerAsync(node, onChild, cancellationToken),
            ObjectExplorerFolderKind.BackupDevices => LoadServerScopedGroupAsync(
                node,
                BackupDevicesSql,
                reader => ObjectExplorerServerCatalog.CreateObject(reader.GetString(0), ObjectExplorerNodeKind.BackupDevice),
                ObjectExplorerServerCatalog.SortObjects, onChild, cancellationToken),
            ObjectExplorerFolderKind.LinkedServers => LoadServerScopedGroupAsync(
                node,
                LinkedServersSql,
                reader => ObjectExplorerServerCatalog.CreateObject(
                    reader.GetString(0), ObjectExplorerNodeKind.LinkedServer, reader.GetInt32(1)),
                ObjectExplorerServerCatalog.SortObjects, onChild, cancellationToken),
            ObjectExplorerFolderKind.ServerTriggers => LoadServerScopedGroupAsync(
                node,
                ServerTriggersSql,
                reader => ObjectExplorerServerCatalog.CreateObject(reader.GetString(0),
                    reader.GetBoolean(2) ? ObjectExplorerNodeKind.DisabledTrigger : ObjectExplorerNodeKind.Trigger,
                    reader.GetInt32(1)),
                ObjectExplorerServerCatalog.SortObjects, onChild, cancellationToken),
            ObjectExplorerFolderKind.EventSessions => LoadServerScopedGroupAsync(
                node,
                EventSessionsSql, ReadEventSessionNode, ObjectExplorerServerCatalog.SortObjects, onChild, cancellationToken),
            ObjectExplorerFolderKind.Agent => EmitStaticDescriptorsAsync(
                ObjectExplorerAgent.CreateAgentChildren(), onChild, cancellationToken),
            ObjectExplorerFolderKind.Jobs => LoadServerScopedGroupAsync(
                node,
                AgentJobsSql,
                ReadAgentJobEntry,
                ObjectExplorerAgent.CreateJobNodes,
                onChild,
                cancellationToken,
                node.Filter,
                filterColumns: new("name", CreateDate: "date_created")),
            ObjectExplorerFolderKind.AgentAlerts => LoadServerScopedGroupAsync(
                node,
                AgentAlertsSql,
                ReadAgentAlertEntry,
                AgentAlerts.CreateNodes,
                onChild,
                cancellationToken),
            ObjectExplorerFolderKind.AgentOperators => LoadServerScopedGroupAsync(
                node,
                AgentOperatorsSql,
                ReadAgentOperatorEntry,
                AgentOperators.CreateNodes,
                onChild,
                cancellationToken),
            ObjectExplorerFolderKind.AgentProxies => LoadServerScopedGroupAsync(
                node,
                AgentProxiesSql,
                ReadAgentProxyEntry,
                AgentProxies.CreateFolders,
                onChild,
                cancellationToken),
            ObjectExplorerFolderKind.AgentErrorLogs => LoadServerScopedGroupAsync(
                node,
                AgentErrorLogsSql,
                reader => Convert.ToInt32(reader.GetValue(0), CultureInfo.InvariantCulture),
                AgentProperties.CreateErrorLogNodes,
                onChild,
                cancellationToken),
            ObjectExplorerFolderKind.ErrorLogs => LoadServerScopedGroupAsync(
                node,
                ErrorLogsSql, reader => reader.GetInt32(0),
                ObjectExplorerServerCatalog.CreateErrorLogNodes, onChild, cancellationToken),
            ObjectExplorerFolderKind.Programmability => EmitDatabaseStaticFoldersAsync(
                node,
                ObjectExplorerProgrammability.CreateProgrammabilityChildFolders,
                onChild,
                cancellationToken),
            ObjectExplorerFolderKind.Functions => EmitDatabaseStaticFoldersAsync(
                node,
                ObjectExplorerProgrammability.CreateFunctionsChildFolders,
                onChild,
                cancellationToken),
            ObjectExplorerFolderKind.StoredProcedures => LoadDatabaseScopedGroupAsync(
                node,
                UserStoredProceduresSql,
                ReadStoredProcedureEntry,
                ObjectExplorerProgrammability.CreateStoredProceduresFolderChildren,
                onChild,
                cancellationToken,
                filter: node.Filter,
                filterColumns: ObjectExplorerFilterColumns.SchemaObject("p")),
            ObjectExplorerFolderKind.SystemStoredProcedures => LoadDatabaseScopedGroupAsync(
                node,
                SystemStoredProceduresSql,
                ReadStoredProcedureEntry,
                ObjectExplorerProgrammability.CreateSystemStoredProcedureNodes,
                onChild,
                cancellationToken,
                filter: node.Filter,
                filterColumns: ObjectExplorerFilterColumns.SchemaObject("o")),
            ObjectExplorerFolderKind.TableValuedFunctions => LoadDatabaseScopedGroupAsync(
                node,
                TableValuedFunctionsSql,
                ReadFunctionEntry,
                ObjectExplorerProgrammability.CreateTableValuedFunctionNodes,
                onChild,
                cancellationToken,
                filter: node.Filter,
                filterColumns: ObjectExplorerFilterColumns.SchemaObject("o")),
            ObjectExplorerFolderKind.ScalarValuedFunctions => LoadDatabaseScopedGroupAsync(
                node,
                ScalarValuedFunctionsSql,
                ReadFunctionEntry,
                ObjectExplorerProgrammability.CreateScalarValuedFunctionNodes,
                onChild,
                cancellationToken,
                filter: node.Filter,
                filterColumns: ObjectExplorerFilterColumns.SchemaObject("o")),
            ObjectExplorerFolderKind.AggregateFunctions => LoadDatabaseScopedGroupAsync(
                node,
                AggregateFunctionsSql,
                ReadFunctionEntry,
                ObjectExplorerProgrammability.CreateAggregateFunctionNodes,
                onChild,
                cancellationToken,
                filter: node.Filter,
                filterColumns: ObjectExplorerFilterColumns.SchemaObject("o")),
            ObjectExplorerFolderKind.StoredProcedure
                or ObjectExplorerFolderKind.TableValuedFunction
                or ObjectExplorerFolderKind.ScalarValuedFunction
                or ObjectExplorerFolderKind.AggregateFunction => EmitObjectChildFoldersAsync(
                node,
                ObjectExplorerProgrammability.CreateRoutineChildFolders,
                onChild,
                cancellationToken),
            ObjectExplorerFolderKind.Parameters => LoadParametersAsync(node, onChild, cancellationToken),
            ObjectExplorerFolderKind.SystemFunctions => EmitDatabaseStaticFoldersAsync(
                node,
                databaseName => ObjectExplorerSystemCatalog.CreateFunctionCategoryFolders(databaseName, Facts.EngineMajorVersion),
                onChild,
                cancellationToken),
            ObjectExplorerFolderKind.DatabaseTriggers => LoadDatabaseScopedGroupAsync(
                node,
                DatabaseTriggersSql,
                ReadDatabaseTriggerEntry,
                ObjectExplorerProgrammability.CreateDatabaseTriggerNodes,
                onChild,
                cancellationToken),
            ObjectExplorerFolderKind.Types => EmitDatabaseStaticFoldersAsync(
                node,
                ObjectExplorerProgrammability.CreateTypesChildFolders,
                onChild,
                cancellationToken),
            ObjectExplorerFolderKind.SystemDataTypes => EmitDatabaseStaticFoldersAsync(
                node,
                databaseName => ObjectExplorerSystemCatalog.CreateDataTypeCategoryFolders(databaseName, Facts.EngineMajorVersion),
                onChild,
                cancellationToken),
            ObjectExplorerFolderKind.SystemDataTypeCategory
                or ObjectExplorerFolderKind.SystemFunctionCategory => EmitStaticDescriptorsAsync(
                ObjectExplorerSystemCatalog.CreateCategoryEntries(
                    node.FolderKind,
                    ObjectExplorerSystemCatalog.GetCategoryId(node) ?? string.Empty,
                    node.DatabaseName,
                    Facts.EngineMajorVersion),
                onChild,
                cancellationToken),
            ObjectExplorerFolderKind.UserDefinedDataTypes => LoadDatabaseScopedGroupAsync(
                node,
                UserDefinedDataTypesSql,
                ReadUserDefinedTypeEntry,
                ObjectExplorerProgrammability.CreateUserDefinedDataTypeNodes,
                onChild,
                cancellationToken,
                filter: node.Filter,
                filterColumns: ObjectExplorerFilterColumns.UserDefinedDataType),
            ObjectExplorerFolderKind.UserDefinedTableTypes => LoadDatabaseScopedGroupAsync(
                node,
                UserDefinedTableTypesSql,
                ReadUserDefinedTypeEntry,
                ObjectExplorerProgrammability.CreateUserDefinedTableTypeNodes,
                onChild,
                cancellationToken,
                filter: node.Filter,
                filterColumns: ObjectExplorerFilterColumns.UserDefinedTableType),
            ObjectExplorerFolderKind.Sequences => LoadDatabaseScopedGroupAsync(
                node,
                SequencesSql,
                ReadSequenceEntry,
                ObjectExplorerProgrammability.CreateSequenceNodes,
                onChild,
                cancellationToken,
                filter: node.Filter,
                filterColumns: ObjectExplorerFilterColumns.SchemaObject("sq")),
            ObjectExplorerFolderKind.Synonyms => LoadDatabaseScopedGroupAsync(
                node,
                SynonymsSql,
                ReadSynonymEntry,
                ObjectExplorerDatabaseSecuritySynonymsStorage.CreateSynonymNodes,
                onChild,
                cancellationToken,
                filter: node.Filter,
                filterColumns: ObjectExplorerFilterColumns.SchemaObject("sn")),
            ObjectExplorerFolderKind.QueryStore => EmitDatabaseStaticFoldersAsync(
                node,
                QueryStore.CreateReportNodes,
                onChild,
                cancellationToken),
            ObjectExplorerFolderKind.Storage => EmitDatabaseStaticFoldersAsync(
                node,
                ObjectExplorerDatabaseSecuritySynonymsStorage.CreateStorageChildFolders,
                onChild,
                cancellationToken),
            ObjectExplorerFolderKind.Filegroups => LoadDatabaseScopedGroupAsync(
                node,
                FilegroupsSql,
                ReadFilegroupEntry,
                ObjectExplorerDatabaseSecuritySynonymsStorage.CreateFilegroupNodes,
                onChild,
                cancellationToken),
            ObjectExplorerFolderKind.PartitionSchemes => LoadDatabaseScopedGroupAsync(
                node,
                PartitionSchemesSql,
                ReadPartitionSchemeEntry,
                ObjectExplorerDatabaseSecuritySynonymsStorage.CreatePartitionSchemeNodes,
                onChild,
                cancellationToken),
            ObjectExplorerFolderKind.PartitionFunctions => LoadDatabaseScopedGroupAsync(
                node,
                PartitionFunctionsSql,
                ReadPartitionFunctionEntry,
                ObjectExplorerDatabaseSecuritySynonymsStorage.CreatePartitionFunctionNodes,
                onChild,
                cancellationToken),
            ObjectExplorerFolderKind.DatabaseSecurity => EmitDatabaseStaticFoldersAsync(
                node,
                ObjectExplorerDatabaseSecuritySynonymsStorage.CreateDatabaseSecurityChildFolders,
                onChild,
                cancellationToken),
            ObjectExplorerFolderKind.Users => LoadDatabaseScopedGroupAsync(
                node,
                DatabaseUsersSql,
                ReadDatabaseUserEntry,
                ObjectExplorerDatabaseSecuritySynonymsStorage.CreateUserNodes,
                onChild,
                cancellationToken,
                filter: node.Filter,
                filterColumns: new("p.name", Owner: "USER_NAME(p.owning_principal_id)", CreateDate: "p.create_date")),
            ObjectExplorerFolderKind.Roles => EmitDatabaseStaticFoldersAsync(
                node,
                ObjectExplorerDatabaseSecuritySynonymsStorage.CreateRolesChildFolders,
                onChild,
                cancellationToken),
            ObjectExplorerFolderKind.DatabaseRoles => LoadDatabaseScopedGroupAsync(
                node,
                DatabaseRolesSql,
                ReadDatabaseRoleEntry,
                ObjectExplorerDatabaseSecuritySynonymsStorage.CreateDatabaseRoleNodes,
                onChild,
                cancellationToken,
                filter: node.Filter,
                filterColumns: ObjectExplorerFilterColumns.DatabasePrincipal),
            ObjectExplorerFolderKind.ApplicationRoles => LoadDatabaseScopedGroupAsync(
                node,
                ApplicationRolesSql,
                ReadApplicationRoleEntry,
                ObjectExplorerDatabaseSecuritySynonymsStorage.CreateApplicationRoleNodes,
                onChild,
                cancellationToken,
                filter: node.Filter,
                filterColumns: ObjectExplorerFilterColumns.DatabasePrincipal),
            ObjectExplorerFolderKind.Schemas => LoadDatabaseScopedGroupAsync(
                node,
                SchemasSql,
                ReadSchemaEntry,
                ObjectExplorerDatabaseSecuritySynonymsStorage.CreateSchemaNodes,
                onChild,
                cancellationToken,
                filter: node.Filter,
                filterColumns: new("name", Owner: "USER_NAME(principal_id)")),
            _ => Task.CompletedTask
        };
    }

    internal static string QuoteIdentifier(string identifier)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(identifier);
        return "[" + identifier.Replace("]", "]]", StringComparison.Ordinal) + "]";
    }

    internal static string BuildDatabaseScopedSql(string databaseName, string currentDatabase, string sql)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentNullException.ThrowIfNull(sql);
        if (string.Equals(currentDatabase, databaseName, StringComparison.OrdinalIgnoreCase))
            return sql;
        var quotedTarget = QuoteIdentifier(databaseName);
        if (string.IsNullOrWhiteSpace(currentDatabase))
            return $"USE {quotedTarget};\n{sql}";
        return $"USE {quotedTarget};\n{sql}\nUSE {QuoteIdentifier(currentDatabase)};";
    }

    private static async Task RestoreDatabaseContextAsync(SqlConnection connection, string originalDatabase)
    {
        if (string.IsNullOrWhiteSpace(originalDatabase) ||
            connection.State != ConnectionState.Open ||
            string.Equals(connection.Database, originalDatabase, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        try
        {
            await connection.ChangeDatabaseAsync(originalDatabase, CancellationToken.None).ConfigureAwait(false);
        }
        catch
        {
            // Best-effort: if the connection is broken or cannot switch back, SqlClient will discard it.
        }
    }

    /// <summary>Appends parameterized <c>WHERE</c>/<c>AND</c> predicates for <paramref name="filter"/>
    /// to a catalog query (OE-005 §9). Criteria whose property has no column in
    /// <paramref name="columns"/>, or whose date value is invalid, are skipped.</summary>
    internal static (string Sql, IReadOnlyList<ObjectExplorerFilterParameter> Parameters) ApplyFilterToSql(
        string baseSql,
        ObjectExplorerFolderFilter? filter,
        ObjectExplorerFilterColumns? columns)
    {
        ArgumentNullException.ThrowIfNull(baseSql);
        if (filter is not { HasActiveCriteria: true } || columns is null)
            return (baseSql, Array.Empty<ObjectExplorerFilterParameter>());

        var predicates = new List<string>();
        var parameters = new List<ObjectExplorerFilterParameter>();

        for (var i = 0; i < filter.Criteria.Count; i++)
        {
            var criterion = filter.Criteria[i];
            var column = columns.For(criterion.Property);
            if (string.IsNullOrWhiteSpace(column))
                continue;

            var paramName = $"@filter_{criterion.Property.ToString().ToLowerInvariant()}_{i}";
            if (criterion.Property == ObjectExplorerFilterProperty.CreationDate)
            {
                if (!ObjectExplorerFolderFilter.TryGetDateRange(criterion, out var range))
                    continue;

                var bounds = new List<string>(2);
                if (range.From is { } from)
                {
                    bounds.Add($"{column} >= {paramName}_from");
                    parameters.Add(new($"{paramName}_from", SqlDbType.DateTime2, from));
                }
                if (range.Before is { } before)
                {
                    bounds.Add($"{column} < {paramName}_before");
                    parameters.Add(new($"{paramName}_before", SqlDbType.DateTime2, before));
                }

                var joinedBounds = string.Join(" AND ", bounds);
                predicates.Add(range.Negate ? $"NOT ({joinedBounds})" : joinedBounds);
                continue;
            }

            switch (criterion.Operator)
            {
                case ObjectExplorerFilterOperator.Equals:
                    predicates.Add($"{column} = {paramName}");
                    parameters.Add(new(paramName, SqlDbType.NVarChar, criterion.Value));
                    break;
                case ObjectExplorerFilterOperator.DoesNotEqual:
                    predicates.Add($"({column} IS NULL OR {column} <> {paramName})");
                    parameters.Add(new(paramName, SqlDbType.NVarChar, criterion.Value));
                    break;
                case ObjectExplorerFilterOperator.Contains:
                    predicates.Add($"{column} LIKE N'%' + {paramName} + N'%' ESCAPE N'\\'");
                    parameters.Add(new(paramName, SqlDbType.NVarChar, ObjectExplorerFolderFilter.EscapeLikeLiteral(criterion.Value)));
                    break;
                case ObjectExplorerFilterOperator.DoesNotContain:
                    predicates.Add($"{column} NOT LIKE N'%' + {paramName} + N'%' ESCAPE N'\\'");
                    parameters.Add(new(paramName, SqlDbType.NVarChar, ObjectExplorerFolderFilter.EscapeLikeLiteral(criterion.Value)));
                    break;
            }
        }

        if (predicates.Count == 0)
            return (baseSql, Array.Empty<ObjectExplorerFilterParameter>());

        var trimmed = baseSql.TrimEnd();
        var hadSemicolon = trimmed.EndsWith(';');
        if (hadSemicolon)
            trimmed = trimmed[..^1].TrimEnd();

        var hasTopLevelWhere = HasTopLevelWhereClause(trimmed);
        var joined = string.Join("\n  AND ", predicates);
        var filteredSql = hasTopLevelWhere
            ? $"{trimmed}\n  AND {joined}"
            : $"{trimmed}\nWHERE {joined}";
        if (hadSemicolon)
            filteredSql += ";";

        return (filteredSql, parameters);
    }

    private static bool HasTopLevelWhereClause(string sql)
    {
        var depth = 0;
        var inString = false;
        for (var i = 0; i < sql.Length; i++)
        {
            var ch = sql[i];
            if (inString)
            {
                if (ch == '\'')
                {
                    if (i + 1 < sql.Length && sql[i + 1] == '\'')
                        i++;
                    else
                        inString = false;
                }
                continue;
            }

            if (ch == '\'')
            {
                inString = true;
                continue;
            }

            if (ch == '(')
            {
                depth++;
                continue;
            }

            if (ch == ')')
            {
                if (depth > 0)
                    depth--;
                continue;
            }

            if (depth == 0 &&
                i + 5 <= sql.Length &&
                sql.AsSpan(i, 5).Equals("WHERE", StringComparison.OrdinalIgnoreCase) &&
                (i == 0 || !char.IsLetterOrDigit(sql[i - 1])) &&
                (i + 5 == sql.Length || !char.IsLetterOrDigit(sql[i + 5])))
            {
                return true;
            }
        }

        return false;
    }

    private Task LoadTableGroupAsync(
        ObjectExplorerNode node,
        string sql,
        Func<string, IEnumerable<TableCatalogEntry>, IReadOnlyList<ObjectExplorerNodeDescriptor>> buildDescriptors,
        Action<ObjectExplorerNodeDescriptor> onChild,
        CancellationToken cancellationToken,
        ObjectExplorerFolderFilter? filter = null) =>
        LoadDatabaseScopedGroupAsync(node, sql, ReadTableEntry, buildDescriptors, onChild, cancellationToken,
            filter: filter, filterColumns: ObjectExplorerFilterColumns.SchemaObject("t"));

    private Task LoadViewGroupAsync(
        ObjectExplorerNode node,
        string sql,
        Func<string, IEnumerable<ViewCatalogEntry>, IReadOnlyList<ObjectExplorerNodeDescriptor>> buildDescriptors,
        Action<ObjectExplorerNodeDescriptor> onChild,
        CancellationToken cancellationToken,
        ObjectExplorerFolderFilter? filter = null) =>
        LoadDatabaseScopedGroupAsync(node, sql, ReadViewEntry, buildDescriptors, onChild, cancellationToken,
            filter: filter, filterColumns: ObjectExplorerFilterColumns.SchemaObject("v"));

    private async Task LoadDatabaseScopedGroupAsync<TEntry>(
        ObjectExplorerNode node,
        string sql,
        Func<SqlDataReader, TEntry> readEntry,
        Func<string, IEnumerable<TEntry>, IEnumerable<ObjectExplorerNodeDescriptor>> buildDescriptors,
        Action<ObjectExplorerNodeDescriptor> onChild,
        CancellationToken cancellationToken,
        int? objectId = null,
        ObjectExplorerFolderFilter? filter = null,
        ObjectExplorerFilterColumns? filterColumns = null)
    {
        var databaseName = node.DatabaseName;
        if (string.IsNullOrWhiteSpace(databaseName))
            return;

        var (filteredSql, filterParameters) = ApplyFilterToSql(sql, filter, filterColumns);
        var entries = await ReadDatabaseScopedEntriesAsync(
            databaseName,
            filteredSql,
            readEntry,
            cancellationToken,
            objectId,
            filterParameters,
            GetQueryPath(node)).ConfigureAwait(false);
        foreach (var descriptor in buildDescriptors(databaseName, entries))
        {
            cancellationToken.ThrowIfCancellationRequested();
            onChild(descriptor);
        }
    }

    private Task LoadObjectGroupAsync<TEntry>(
        ObjectExplorerNode node,
        string sql,
        Func<SqlDataReader, TEntry> readEntry,
        Func<IEnumerable<TEntry>, IEnumerable<ObjectExplorerNodeDescriptor>> buildDescriptors,
        Action<ObjectExplorerNodeDescriptor> onChild,
        CancellationToken cancellationToken,
        ObjectExplorerFolderFilter? filter = null,
        ObjectExplorerFilterColumns? filterColumns = null) =>
        node.ObjectId is { } objectId
            ? LoadDatabaseScopedGroupAsync(node, sql, readEntry, (_, entries) => buildDescriptors(entries),
                onChild, cancellationToken, objectId, filter, filterColumns)
            : Task.CompletedTask;

    private static ColumnCatalogEntry ReadColumnEntry(SqlDataReader reader) => new(
        reader.GetString(0), reader.GetInt32(1), reader.GetString(2),
        reader.IsDBNull(3) ? null : reader.GetString(3),
        reader.GetInt16(4), reader.GetByte(5), reader.GetByte(6),
        reader.GetBoolean(7), reader.GetBoolean(8), reader.GetBoolean(9),
        reader.GetBoolean(10), reader.GetBoolean(11));

    private static (string Name, ObjectExplorerNodeKind Kind) ReadNamedEntry(SqlDataReader reader) =>
        (reader.GetString(0), reader.GetString(1).TrimEnd() switch
        {
            "PK" => ObjectExplorerNodeKind.PrimaryKey,
            "UQ" => ObjectExplorerNodeKind.UniqueKey,
            "F" => ObjectExplorerNodeKind.ForeignKey,
            "C" => ObjectExplorerNodeKind.CheckConstraint,
            "D" => ObjectExplorerNodeKind.DefaultConstraint,
            _ => throw new InvalidOperationException("Unexpected table constraint type.")
        });

    private static TriggerCatalogEntry ReadTriggerEntry(SqlDataReader reader) => new(
        reader.GetString(0),
        reader.GetInt32(1),
        reader.GetBoolean(2),
        SchemaName: reader.IsDBNull(3) ? null : reader.GetString(3));

    private static IndexCatalogEntry ReadIndexEntry(SqlDataReader reader) => new(
        reader.GetString(0),
        reader.GetInt32(1),
        reader.GetByte(2),
        reader.IsDBNull(3) ? string.Empty : reader.GetString(3),
        reader.GetBoolean(4),
        reader.GetBoolean(5),
        reader.GetBoolean(6),
        reader.GetBoolean(7));

    private static StatisticsCatalogEntry ReadStatisticsEntry(SqlDataReader reader) => new(
        reader.GetString(0),
        reader.GetInt32(1),
        reader.GetBoolean(2));

    private async Task<List<TEntry>> ReadDatabaseScopedEntriesAsync<TEntry>(
        string databaseName,
        string sql,
        Func<SqlDataReader, TEntry> readEntry,
        CancellationToken cancellationToken,
        int? objectId = null,
        IReadOnlyList<ObjectExplorerFilterParameter>? filterParameters = null,
        string? nodePath = null)
    {
        await using var connection = await _openPooled(cancellationToken).ConfigureAwait(false);
        var initialDatabase = connection.Database;
        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = BuildDatabaseScopedSql(databaseName, initialDatabase, sql);
            if (objectId is { } id)
                command.Parameters.Add("@id", SqlDbType.Int).Value = id;
            if (filterParameters != null)
            {
                foreach (var parameter in filterParameters)
                    command.Parameters.Add(parameter.ToSqlParameter());
            }
            return await ReadCatalogEntriesAsync(command, readEntry, nodePath, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            await RestoreDatabaseContextAsync(connection, initialDatabase).ConfigureAwait(false);
        }
    }

    private async Task<List<TEntry>> ReadCatalogEntriesAsync<TEntry>(
        SqlCommand command,
        Func<SqlDataReader, TEntry> readEntry,
        string? nodePath,
        CancellationToken cancellationToken,
        Action<TEntry>? onEntry = null)
    {
        using var cancelCommand = cancellationToken.Register(() =>
        {
            try
            {
                command.Cancel();
            }
            catch (Exception)
            {
                // Best-effort server cancel when Stop or Refresh invalidates the query.
            }
        });

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            return await ObjectExplorerQueryLog.RunAsync(_outputLog, nodePath, command, ReadAsync, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (SqlException) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }

        async Task<List<TEntry>> ReadAsync()
        {
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            var entries = new List<TEntry>();
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var entry = readEntry(reader);
                if (onEntry != null)
                    onEntry(entry);
                else
                    entries.Add(entry);
            }
            return entries;
        }
    }

    private static Task EmitObjectChildFoldersAsync(
        ObjectExplorerNode node,
        Func<string, string?, string?, int?, IReadOnlyList<ObjectExplorerNodeDescriptor>> buildFolders,
        Action<ObjectExplorerNodeDescriptor> onChild,
        CancellationToken cancellationToken)
    {
        var databaseName = node.DatabaseName;
        if (string.IsNullOrWhiteSpace(databaseName))
            return Task.CompletedTask;

        foreach (var folder in buildFolders(databaseName, node.SchemaName, node.ObjectName, node.ObjectId))
        {
            cancellationToken.ThrowIfCancellationRequested();
            onChild(folder);
        }
        return Task.CompletedTask;
    }

    private static TableCatalogEntry ReadTableEntry(SqlDataReader reader) => new(
        SchemaName: ReadString(reader, 0),
        Name: ReadString(reader, 1),
        ObjectId: reader.IsDBNull(2) ? 0 : Convert.ToInt32(reader.GetValue(2), CultureInfo.InvariantCulture),
        IsMsShipped: !reader.IsDBNull(3) && Convert.ToBoolean(reader.GetValue(3), CultureInfo.InvariantCulture),
        CreateDate: reader.IsDBNull(4) ? default : Convert.ToDateTime(reader.GetValue(4), CultureInfo.InvariantCulture),
        TemporalType: reader.IsDBNull(5) ? (byte)0 : Convert.ToByte(reader.GetValue(5), CultureInfo.InvariantCulture),
        IsExternal: !reader.IsDBNull(6) && Convert.ToBoolean(reader.GetValue(6), CultureInfo.InvariantCulture),
        IsNode: !reader.IsDBNull(7) && Convert.ToBoolean(reader.GetValue(7), CultureInfo.InvariantCulture),
        IsEdge: !reader.IsDBNull(8) && Convert.ToBoolean(reader.GetValue(8), CultureInfo.InvariantCulture),
        IsFileTable: !reader.IsDBNull(9) && Convert.ToBoolean(reader.GetValue(9), CultureInfo.InvariantCulture));

    private static ViewCatalogEntry ReadViewEntry(SqlDataReader reader) => new(
        SchemaName: ReadString(reader, 0),
        Name: ReadString(reader, 1),
        ObjectId: reader.IsDBNull(2) ? 0 : Convert.ToInt32(reader.GetValue(2), CultureInfo.InvariantCulture),
        IsMsShipped: !reader.IsDBNull(3) && Convert.ToBoolean(reader.GetValue(3), CultureInfo.InvariantCulture),
        CreateDate: reader.IsDBNull(4) ? default : Convert.ToDateTime(reader.GetValue(4), CultureInfo.InvariantCulture));

    private static StoredProcedureCatalogEntry ReadStoredProcedureEntry(SqlDataReader reader) => new(
        SchemaName: ReadString(reader, 0),
        Name: ReadString(reader, 1),
        ObjectId: reader.IsDBNull(2) ? 0 : Convert.ToInt32(reader.GetValue(2), CultureInfo.InvariantCulture),
        IsMsShipped: !reader.IsDBNull(3) && Convert.ToBoolean(reader.GetValue(3), CultureInfo.InvariantCulture),
        CreateDate: reader.IsDBNull(4) ? default : Convert.ToDateTime(reader.GetValue(4), CultureInfo.InvariantCulture));

    private static FunctionCatalogEntry ReadFunctionEntry(SqlDataReader reader) => new(
        SchemaName: ReadString(reader, 0),
        Name: ReadString(reader, 1),
        ObjectId: reader.IsDBNull(2) ? 0 : Convert.ToInt32(reader.GetValue(2), CultureInfo.InvariantCulture),
        Type: ReadString(reader, 3).Trim(),
        IsMsShipped: !reader.IsDBNull(4) && Convert.ToBoolean(reader.GetValue(4), CultureInfo.InvariantCulture),
        CreateDate: reader.IsDBNull(5) ? default : Convert.ToDateTime(reader.GetValue(5), CultureInfo.InvariantCulture));

    private static ParameterCatalogEntry ReadParameterEntry(SqlDataReader reader) => new(
        Name: ReadString(reader, 0),
        ParameterId: reader.IsDBNull(1) ? 0 : Convert.ToInt32(reader.GetValue(1), CultureInfo.InvariantCulture),
        TypeName: ReadString(reader, 2),
        QualifiedUserType: reader.IsDBNull(3) ? null : reader.GetString(3),
        MaxLength: reader.IsDBNull(4) ? (short)0 : Convert.ToInt16(reader.GetValue(4), CultureInfo.InvariantCulture),
        Precision: reader.IsDBNull(5) ? (byte)0 : Convert.ToByte(reader.GetValue(5), CultureInfo.InvariantCulture),
        Scale: reader.IsDBNull(6) ? (byte)0 : Convert.ToByte(reader.GetValue(6), CultureInfo.InvariantCulture),
        IsTypedXml: !reader.IsDBNull(7) && Convert.ToBoolean(reader.GetValue(7), CultureInfo.InvariantCulture),
        IsOutput: !reader.IsDBNull(8) && Convert.ToBoolean(reader.GetValue(8), CultureInfo.InvariantCulture),
        HasDefaultValue: !reader.IsDBNull(9) && Convert.ToBoolean(reader.GetValue(9), CultureInfo.InvariantCulture));

    private static DatabaseTriggerCatalogEntry ReadDatabaseTriggerEntry(SqlDataReader reader) => new(
        reader.GetString(0),
        reader.GetInt32(1),
        reader.GetBoolean(2));

    private static UserDefinedTypeCatalogEntry ReadUserDefinedTypeEntry(SqlDataReader reader) => new(
        reader.GetString(0),
        reader.GetString(1),
        reader.GetInt32(2));

    private static SequenceCatalogEntry ReadSequenceEntry(SqlDataReader reader) => new(
        reader.GetString(0),
        reader.GetString(1),
        reader.GetInt32(2),
        reader.GetDateTime(3));

    private static SynonymCatalogEntry ReadSynonymEntry(SqlDataReader reader) => new(
        SchemaName: ReadString(reader, 0),
        Name: ReadString(reader, 1),
        ObjectId: reader.IsDBNull(2) ? 0 : Convert.ToInt32(reader.GetValue(2), CultureInfo.InvariantCulture),
        CreateDate: reader.IsDBNull(3) ? default : Convert.ToDateTime(reader.GetValue(3), CultureInfo.InvariantCulture));

    private static FilegroupCatalogEntry ReadFilegroupEntry(SqlDataReader reader) => new(
        Name: ReadString(reader, 0),
        DataSpaceId: reader.IsDBNull(1) ? 0 : Convert.ToInt32(reader.GetValue(1), CultureInfo.InvariantCulture));

    private static PartitionSchemeCatalogEntry ReadPartitionSchemeEntry(SqlDataReader reader) => new(
        Name: ReadString(reader, 0),
        DataSpaceId: reader.IsDBNull(1) ? 0 : Convert.ToInt32(reader.GetValue(1), CultureInfo.InvariantCulture));

    private static PartitionFunctionCatalogEntry ReadPartitionFunctionEntry(SqlDataReader reader) => new(
        Name: ReadString(reader, 0),
        FunctionId: reader.IsDBNull(1) ? 0 : Convert.ToInt32(reader.GetValue(1), CultureInfo.InvariantCulture));

    private static DatabaseUserCatalogEntry ReadDatabaseUserEntry(SqlDataReader reader) => new(
        Name: ReadString(reader, 0),
        PrincipalId: reader.IsDBNull(1) ? 0 : Convert.ToInt32(reader.GetValue(1), CultureInfo.InvariantCulture),
        Type: ReadString(reader, 2).Trim(),
        HasConnect: !reader.IsDBNull(3) && Convert.ToBoolean(reader.GetValue(3), CultureInfo.InvariantCulture));

    private static DatabaseRoleCatalogEntry ReadDatabaseRoleEntry(SqlDataReader reader) => new(
        Name: ReadString(reader, 0),
        PrincipalId: reader.IsDBNull(1) ? 0 : Convert.ToInt32(reader.GetValue(1), CultureInfo.InvariantCulture),
        IsFixedRole: !reader.IsDBNull(2) && Convert.ToBoolean(reader.GetValue(2), CultureInfo.InvariantCulture));

    private static ApplicationRoleCatalogEntry ReadApplicationRoleEntry(SqlDataReader reader) => new(
        Name: ReadString(reader, 0),
        PrincipalId: reader.IsDBNull(1) ? 0 : Convert.ToInt32(reader.GetValue(1), CultureInfo.InvariantCulture));

    private static SchemaCatalogEntry ReadSchemaEntry(SqlDataReader reader) => new(
        Name: ReadString(reader, 0),
        SchemaId: reader.IsDBNull(1) ? 0 : Convert.ToInt32(reader.GetValue(1), CultureInfo.InvariantCulture),
        PrincipalId: reader.IsDBNull(2) ? 0 : Convert.ToInt32(reader.GetValue(2), CultureInfo.InvariantCulture));

    private static Task EmitDatabaseStaticFoldersAsync(
        ObjectExplorerNode node,
        Func<string, IReadOnlyList<ObjectExplorerNodeDescriptor>> buildFolders,
        Action<ObjectExplorerNodeDescriptor> onChild,
        CancellationToken cancellationToken)
    {
        var databaseName = node.DatabaseName;
        if (string.IsNullOrWhiteSpace(databaseName))
            return Task.CompletedTask;

        return EmitStaticDescriptorsAsync(buildFolders(databaseName), onChild, cancellationToken);
    }

    private async Task LoadParametersAsync(
        ObjectExplorerNode node,
        Action<ObjectExplorerNodeDescriptor> onChild,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(node.DatabaseName) || node.ObjectId is not { } objectId)
            return;

        var nodePath = GetQueryPath(node);
        await using var connection = await _openPooled(cancellationToken).ConfigureAwait(false);
        var initialDatabase = connection.Database;
        var entries = new List<ParameterCatalogEntry>();
        string? routineDefinition;
        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = BuildDatabaseScopedSql(node.DatabaseName, initialDatabase, ParametersSql);
            command.Parameters.Add("@id", SqlDbType.Int).Value = objectId;
            using var cancelCommand = cancellationToken.Register(() =>
            {
                try
                {
                    command.Cancel();
                }
                catch (Exception)
                {
                    // Best-effort server cancel when Stop or Refresh invalidates the query.
                }
            });

            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                routineDefinition = await ObjectExplorerQueryLog.RunAsync(
                    _outputLog, nodePath, command, ReadAsync, cancellationToken).ConfigureAwait(false);
            }
            catch (SqlException) when (cancellationToken.IsCancellationRequested)
            {
                throw new OperationCanceledException(cancellationToken);
            }

            async Task<string?> ReadAsync()
            {
                await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    entries.Add(ReadParameterEntry(reader));
                }

                if (await reader.NextResultAsync(cancellationToken).ConfigureAwait(false) &&
                    await reader.ReadAsync(cancellationToken).ConfigureAwait(false) &&
                    !reader.IsDBNull(0))
                {
                    return reader.GetString(0);
                }
                return null;
            }
        }
        finally
        {
            await RestoreDatabaseContextAsync(connection, initialDatabase).ConfigureAwait(false);
        }

        var parentKind = node.Parent?.FolderKind ?? ObjectExplorerFolderKind.None;
        foreach (var descriptor in ObjectExplorerProgrammability.CreateParameters(entries, parentKind, routineDefinition))
        {
            cancellationToken.ThrowIfCancellationRequested();
            onChild(descriptor);
        }
    }

    private static Task EmitStaticDescriptorsAsync(
        IReadOnlyList<ObjectExplorerNodeDescriptor> descriptors,
        Action<ObjectExplorerNodeDescriptor> onChild,
        CancellationToken cancellationToken)
    {
        foreach (var descriptor in descriptors)
        {
            cancellationToken.ThrowIfCancellationRequested();
            onChild(descriptor);
        }
        return Task.CompletedTask;
    }

    public async Task<IReadOnlyList<ErrorLogEntry>> ReadErrorLogAsync(
        int archiveNumber,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(archiveNumber);
        var sql = string.Format(CultureInfo.InvariantCulture, ReadErrorLogSqlFormat, archiveNumber);
        return await ReadServerScopedEntriesAsync(sql, ReadErrorLogEntry, cancellationToken).ConfigureAwait(false);
    }

    private static ErrorLogEntry ReadErrorLogEntry(SqlDataReader reader) => new(
        reader.IsDBNull(0) ? default : reader.GetDateTime(0),
        reader.IsDBNull(1) ? string.Empty : reader.GetString(1),
        reader.IsDBNull(2) ? string.Empty : reader.GetString(2));

    private static ObjectExplorerNodeDescriptor ReadEventSessionNode(SqlDataReader reader)
    {
        var kind = reader.IsDBNull(2) ? ObjectExplorerNodeKind.EventSession
            : reader.GetBoolean(2) ? ObjectExplorerNodeKind.RunningEventSession
            : ObjectExplorerNodeKind.StoppedEventSession;
        return ObjectExplorerServerCatalog.CreateObject(reader.GetString(0), kind, reader.GetInt32(1));
    }

    private Task LoadDatabaseGroupAsync(
        ObjectExplorerNode node,
        string sql,
        Func<IEnumerable<DatabaseCatalogEntry>, IReadOnlyList<ObjectExplorerNodeDescriptor>> buildDescriptors,
        Action<ObjectExplorerNodeDescriptor> onChild,
        CancellationToken cancellationToken,
        ObjectExplorerFolderFilter? filter = null,
        ObjectExplorerFilterColumns? filterColumns = null) =>
        LoadServerScopedGroupAsync(node, sql, ReadDatabaseEntry, buildDescriptors, onChild, cancellationToken, filter, filterColumns);

    private async Task LoadServerScopedGroupAsync<TEntry>(
        ObjectExplorerNode node,
        string sql,
        Func<SqlDataReader, TEntry> readEntry,
        Func<IEnumerable<TEntry>, IReadOnlyList<ObjectExplorerNodeDescriptor>> buildDescriptors,
        Action<ObjectExplorerNodeDescriptor> onChild,
        CancellationToken cancellationToken,
        ObjectExplorerFolderFilter? filter = null,
        ObjectExplorerFilterColumns? filterColumns = null)
    {
        var (filteredSql, filterParameters) = ApplyFilterToSql(sql, filter, filterColumns);
        var entries = await ReadServerScopedEntriesAsync(filteredSql, readEntry, cancellationToken, filterParameters, GetQueryPath(node))
            .ConfigureAwait(false);
        foreach (var descriptor in buildDescriptors(entries))
        {
            cancellationToken.ThrowIfCancellationRequested();
            onChild(descriptor);
        }
    }

    private async Task<List<TEntry>> ReadServerScopedEntriesAsync<TEntry>(
        string sql,
        Func<SqlDataReader, TEntry> readEntry,
        CancellationToken cancellationToken,
        IReadOnlyList<ObjectExplorerFilterParameter>? filterParameters = null,
        string? nodePath = null)
    {
        await using var connection = await _openPooled(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        if (filterParameters != null)
        {
            foreach (var parameter in filterParameters)
                command.Parameters.Add(parameter.ToSqlParameter());
        }
        return await ReadCatalogEntriesAsync(command, readEntry, nodePath, cancellationToken).ConfigureAwait(false);
    }

    private static ServerLoginCatalogEntry ReadServerLoginEntry(SqlDataReader reader) => new(
        Name: ReadString(reader, 0),
        PrincipalId: reader.IsDBNull(1) ? 0 : Convert.ToInt32(reader.GetValue(1), CultureInfo.InvariantCulture),
        Type: ReadString(reader, 2).Trim(),
        IsDisabled: !reader.IsDBNull(3) && Convert.ToBoolean(reader.GetValue(3), CultureInfo.InvariantCulture));

    private static ServerRoleCatalogEntry ReadServerRoleEntry(SqlDataReader reader) => new(
        Name: ReadString(reader, 0),
        PrincipalId: reader.IsDBNull(1) ? 0 : Convert.ToInt32(reader.GetValue(1), CultureInfo.InvariantCulture),
        IsFixedRole: !reader.IsDBNull(2) && Convert.ToBoolean(reader.GetValue(2), CultureInfo.InvariantCulture));

    private static CredentialCatalogEntry ReadCredentialEntry(SqlDataReader reader) => new(
        Name: ReadString(reader, 0),
        CredentialId: reader.IsDBNull(1) ? 0 : Convert.ToInt32(reader.GetValue(1), CultureInfo.InvariantCulture));

    private async Task LoadDatabaseChildrenAsync(
        ObjectExplorerNode node,
        Action<ObjectExplorerNodeDescriptor> onChild,
        CancellationToken cancellationToken)
    {
        var databaseName = node.DatabaseName;
        if (string.IsNullOrWhiteSpace(databaseName))
            return;

        var nodePath = GetQueryPath(node);
        await using var connection = await _openPooled(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = DatabaseAccessSql;
        command.Parameters.Add(new SqlParameter("@name", SqlDbType.NVarChar, 128) { Value = databaseName });
        using var cancelCommand = cancellationToken.Register(() =>
        {
            try
            {
                command.Cancel();
            }
            catch (Exception)
            {
                // Best-effort server cancel when Stop or Refresh invalidates the query.
            }
        });

        object? accessResult;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            accessResult = await ObjectExplorerQueryLog.RunAsync(_outputLog, nodePath, command,
                () => command.ExecuteScalarAsync(cancellationToken), cancellationToken).ConfigureAwait(false);
        }
        catch (SqlException) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }

        var hasAccess = accessResult is not null and not DBNull &&
            Convert.ToInt32(accessResult, CultureInfo.InvariantCulture) == 1;
        if (!hasAccess)
            throw new InvalidOperationException(Localizer.CoreText("ObjectExplorerDatabaseNotAccessible", databaseName));

        var hasQueryStore = await HasQueryStoreAsync(databaseName, nodePath, cancellationToken).ConfigureAwait(false);
        foreach (var folder in ObjectExplorerDatabases.CreateDatabaseChildFolders(databaseName, hasQueryStore))
        {
            cancellationToken.ThrowIfCancellationRequested();
            onChild(folder);
        }
    }

    // OE-002 §7.4, P2-015 §7.1: the Query Store folder shows only while the store is not OFF. A login that cannot
    // read sys.database_query_store_options (VIEW DATABASE STATE) sees no folder rather than a failed expand.
    private async Task<bool> HasQueryStoreAsync(string databaseName, string? nodePath, CancellationToken cancellationToken)
    {
        try
        {
            var state = await ReadDatabaseScopedEntriesAsync(databaseName, QueryStore.StateSql,
                reader => Convert.ToInt32(reader.GetValue(0), CultureInfo.InvariantCulture), cancellationToken,
                nodePath: nodePath).ConfigureAwait(false);
            return state.FirstOrDefault() == 1;
        }
        catch (SqlException) when (!cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    public IQueryStoreReportSource OpenQueryStoreReportSource(string databaseName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ObjectDisposedException.ThrowIf(_disposed, this);
        return new SqlQueryStoreReportSource(token => OpenScriptingConnectionAsync(databaseName, token), databaseName);
    }

    private static DatabaseCatalogEntry ReadDatabaseEntry(SqlDataReader reader) => new(
        Name: ReadString(reader, 0),
        DatabaseId: reader.IsDBNull(1) ? 0 : Convert.ToInt32(reader.GetValue(1), CultureInfo.InvariantCulture),
        StateDescription: ReadString(reader, 2),
        IsReadOnly: !reader.IsDBNull(3) && Convert.ToBoolean(reader.GetValue(3), CultureInfo.InvariantCulture),
        UserAccessDescription: ReadString(reader, 4),
        SourceDatabaseId: reader.IsDBNull(5) ? null : Convert.ToInt32(reader.GetValue(5), CultureInfo.InvariantCulture));

    /// <summary>Executes one metadata query on a pooled connection and streams each row to
    /// <paramref name="onChild"/> as it arrives, cancelling the server command if the token triggers.</summary>
    public async Task StreamQueryAsync(
        string sql,
        Func<SqlDataReader, ObjectExplorerNodeDescriptor> mapRow,
        Action<ObjectExplorerNodeDescriptor> onChild,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sql);
        ArgumentNullException.ThrowIfNull(mapRow);
        ArgumentNullException.ThrowIfNull(onChild);
        ObjectDisposedException.ThrowIf(_disposed, this);

        await using var connection = await _openPooled(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        using var cancelCommand = cancellationToken.Register(() =>
        {
            try
            {
                command.Cancel();
            }
            catch (Exception)
            {
                // Best-effort server cancel when Stop or Refresh invalidates the query.
            }
        });

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            do
            {
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    onChild(mapRow(reader));
                }
            }
            while (await reader.NextResultAsync(cancellationToken).ConfigureAwait(false));
        }
        catch (SqlException) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }
    }

    public async Task<IQuerySession> OpenQuerySessionAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return await QuerySession.OpenAsync(Profile.Server, _openQuery, cancellationToken, Profile, _openScripting)
            .ConfigureAwait(false);
    }

    public async Task<IQuerySession> OpenQuerySessionAsync(string database, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(database);
        ObjectDisposedException.ThrowIf(_disposed, this);
        var profile = Profile with { Database = database };
        return await QuerySession.OpenAsync(Profile.Server, async token =>
        {
            var connection = await _openQuery(token).ConfigureAwait(false);
            try
            {
                await connection.ChangeDatabaseAsync(database, token).ConfigureAwait(false);
                return connection;
            }
            catch
            {
                await connection.DisposeAsync().ConfigureAwait(false);
                throw;
            }
        }, cancellationToken, profile, _openScripting).ConfigureAwait(false);
    }

    public Task<SqlConnection> OpenScriptingConnectionAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _openQuery(cancellationToken);
    }

    public Task<SqlConnection> OpenScriptingConnectionAsync(string database, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(database);
        ObjectDisposedException.ThrowIf(_disposed, this);
        // SMO copies connections for data reads in another initial catalog. Use the original
        // authentication opener for that catalog before SqlClient hides the login credentials.
        return _openScripting?.Invoke(database, cancellationToken) ?? _openQuery(cancellationToken);
    }

    public IFlatFileCatalog CreateFlatFileCatalog(string database) =>
        new SqlFlatFileCatalog(database, token =>
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _openScripting?.Invoke(database, token) ?? _openPooled(token);
        });

    public async Task<TaskDialogSession<INewDatabaseSession>> OpenNewDatabaseSessionAsync(CancellationToken cancellationToken = default)
    {
        // DLG-005 §7.1: New Database stays interactive and lets SQL Server report permission errors on OK.
        var raw = await OpenTaskSessionAsync((_, _) => Task.FromResult(true), cancellationToken).ConfigureAwait(false);
        return new TaskDialogSession<INewDatabaseSession>(
            new SqlNewDatabaseSession(raw.Connection),
            raw.Facts,
            raw.CanAlter);
    }

    public async Task<TaskDialogSession<IServerPropertiesSession>> OpenServerPropertiesSessionAsync(CancellationToken cancellationToken = default)
    {
        // DLG-003 §7.1: Only logins with ALTER SETTINGS may edit server properties; others see all pages read-only with OK disabled.
        var raw = await OpenTaskSessionAsync(SqlServerPropertiesSession.CanAlterServerAsync, cancellationToken).ConfigureAwait(false);
        return new TaskDialogSession<IServerPropertiesSession>(
            new SqlServerPropertiesSession(raw.Connection),
            raw.Facts,
            raw.CanAlter);
    }

    public async Task<TaskDialogSession<IDatabasePropertiesSession>> OpenDatabasePropertiesSessionAsync(
        string databaseName,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        var raw = await OpenTaskSessionAsync(
            (connection, token) => SqlDatabasePropertiesSession.CanAlterDatabaseAsync(connection, databaseName, token),
            cancellationToken).ConfigureAwait(false);
        return new TaskDialogSession<IDatabasePropertiesSession>(
            new SqlDatabasePropertiesSession(raw.Connection, databaseName),
            raw.Facts,
            raw.CanAlter);
    }

    public async Task<TaskDialogSession<ITablePropertiesSession>> OpenTablePropertiesSessionAsync(
        string databaseName,
        string schemaName,
        string tableName,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentException.ThrowIfNullOrWhiteSpace(schemaName);
        ArgumentException.ThrowIfNullOrWhiteSpace(tableName);
        var raw = await OpenTaskSessionAsync(
            (connection, token) => SqlTablePropertiesSession.CanAlterTableAsync(connection, databaseName, schemaName, tableName, token),
            cancellationToken).ConfigureAwait(false);
        return new TaskDialogSession<ITablePropertiesSession>(
            new SqlTablePropertiesSession(raw.Connection, databaseName, schemaName, tableName),
            raw.Facts,
            raw.CanAlter);
    }

    public async Task<TaskDialogSession<ILoginSession>> OpenLoginSessionAsync(
        string? loginName,
        CancellationToken cancellationToken = default)
    {
        var raw = await OpenTaskSessionAsync(
            (connection, token) => loginName is null
                // DLG-007 §7.1: Login - New stays interactive and lets the server report missing permissions on OK.
                ? Task.FromResult(true)
                : SqlLoginSession.CanAlterLoginAsync(connection, loginName, token),
            cancellationToken).ConfigureAwait(false);
        return new TaskDialogSession<ILoginSession>(
            new SqlLoginSession(raw.Connection),
            raw.Facts,
            raw.CanAlter);
    }

    public async Task RenameObjectAsync(
        ObjectExplorerRenameTarget target,
        string newName,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentException.ThrowIfNullOrWhiteSpace(newName);
        ObjectDisposedException.ThrowIf(_disposed, this);

        var executionDatabase = ObjectExplorerRenameSql.ResolveExecutionDatabase(target);
        var statement = ObjectExplorerRenameSql.BuildRenameStatement(target, newName);

        // ALTER DATABASE ... MODIFY NAME requires an exclusive database lock; release idle
        // pooled metadata connections that earlier tree expansions may have left in that database.
        if (target.Kind == ObjectExplorerRenameKind.Database)
            await ClearPooledConnectionsAsync(cancellationToken).ConfigureAwait(false);

        await using var connection = await _openQuery(cancellationToken).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(executionDatabase) &&
            !string.Equals(connection.Database, executionDatabase, StringComparison.OrdinalIgnoreCase))
        {
            await connection.ChangeDatabaseAsync(executionDatabase, cancellationToken).ConfigureAwait(false);
        }

        await using var command = connection.CreateCommand();
        command.CommandText = statement;
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task MaintainObjectAsync(
        ObjectExplorerMaintenanceTarget target,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(target);
        ObjectDisposedException.ThrowIf(_disposed, this);

        await using var connection = await _openQuery(cancellationToken).ConfigureAwait(false);
        await connection.ChangeDatabaseAsync(target.Database, cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = BuildMaintenanceStatement(target);
        command.CommandTimeout = 0; // Long-running maintenance can be canceled from the task dialog.
        try
        {
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (SqlException) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }
    }

    internal static string BuildMaintenanceStatement(ObjectExplorerMaintenanceTarget target)
    {
        var table = $"{QuoteIdentifier(target.Schema)}.{QuoteIdentifier(target.Table)}";
        if (target.Action is ObjectExplorerMaintenanceAction.EnableTrigger or ObjectExplorerMaintenanceAction.DisableTrigger)
        {
            var action = target.Action == ObjectExplorerMaintenanceAction.EnableTrigger ? "ENABLE" : "DISABLE";
            var trigger = $"{QuoteIdentifier(target.TriggerSchema!)}.{QuoteIdentifier(target.Name!)}";
            return $"{action} TRIGGER {trigger} ON {table};";
        }

        var operation = target.Action switch
        {
            ObjectExplorerMaintenanceAction.RebuildIndex => "REBUILD",
            ObjectExplorerMaintenanceAction.ReorganizeIndex => "REORGANIZE",
            ObjectExplorerMaintenanceAction.DisableIndex => "DISABLE",
            _ => throw new ArgumentOutOfRangeException(nameof(target))
        };
        var index = target.Name is null ? "ALL" : QuoteIdentifier(target.Name);
        return $"ALTER INDEX {index} ON {table} {operation};";
    }

    public async Task TakeDatabaseOfflineAsync(
        string databaseName,
        bool dropActiveConnections,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ObjectDisposedException.ThrowIf(_disposed, this);

        var statement = ObjectExplorerDatabaseAvailability.BuildTakeOfflineStatement(
            databaseName,
            dropActiveConnections);

        // Release idle pooled metadata connections that earlier tree expansions may have left in
        // the target database so SET OFFLINE neither blocks on our own pool nor poisons it after
        // WITH ROLLBACK IMMEDIATE.
        await ClearPooledConnectionsAsync(cancellationToken).ConfigureAwait(false);

        await using var connection = await _openQuery(cancellationToken).ConfigureAwait(false);
        if (!string.Equals(connection.Database, "master", StringComparison.OrdinalIgnoreCase))
            await connection.ChangeDatabaseAsync("master", cancellationToken).ConfigureAwait(false);

        await using var command = connection.CreateCommand();
        command.CommandText = statement;
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task BringDatabaseOnlineAsync(
        string databaseName,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ObjectDisposedException.ThrowIf(_disposed, this);

        var statement = ObjectExplorerDatabaseAvailability.BuildBringOnlineStatement(databaseName);

        await using var connection = await _openQuery(cancellationToken).ConfigureAwait(false);
        if (!string.Equals(connection.Database, "master", StringComparison.OrdinalIgnoreCase))
            await connection.ChangeDatabaseAsync("master", cancellationToken).ConfigureAwait(false);

        await using var command = connection.CreateCommand();
        command.CommandText = statement;
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<TaskDialogSession<IDeleteObjectSession>> OpenDeleteObjectSessionAsync(
        CancellationToken cancellationToken = default)
    {
        // DLG-011 §7.4 / OE-004 §7.1: Delete Object stays interactive and reports per-row server errors if permission is lacking.
        var raw = await OpenTaskSessionAsync((_, _) => Task.FromResult(true), cancellationToken).ConfigureAwait(false);
        return new TaskDialogSession<IDeleteObjectSession>(
            new SqlDeleteObjectSession(raw.Connection),
            raw.Facts,
            raw.CanAlter);
    }

    public async Task<ITableDesignerSession> OpenTableDesignerSessionAsync(
        string databaseName,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ObjectDisposedException.ThrowIf(_disposed, this);
        var connection = await _openQuery(cancellationToken).ConfigureAwait(false);
        try
        {
            await connection.ChangeDatabaseAsync(databaseName, cancellationToken).ConfigureAwait(false);
            return new SqlTableDesignerSession(connection);
        }
        catch
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    public async Task<IEditRowsSession?> OpenEditRowsSessionAsync(
        string databaseName,
        string schemaName,
        string tableName,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentException.ThrowIfNullOrWhiteSpace(schemaName);
        ArgumentException.ThrowIfNullOrWhiteSpace(tableName);
        ObjectDisposedException.ThrowIf(_disposed, this);
        var connection = await _openQuery(cancellationToken).ConfigureAwait(false);
        try
        {
            await connection.ChangeDatabaseAsync(databaseName, cancellationToken).ConfigureAwait(false);
            return new SqlEditRowsSession(connection, schemaName, tableName);
        }
        catch
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Opens a dedicated connection for one task dialog using the server's connection parameters.
    /// The task supplies its object-specific permission check and owns the returned connection.</summary>
    public async Task<TaskDialogSession<SqlConnection>> OpenTaskSessionAsync(
        Func<SqlConnection, CancellationToken, Task<bool>> canAlter,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(canAlter);
        ObjectDisposedException.ThrowIf(_disposed, this);
        var connection = await _openQuery(cancellationToken).ConfigureAwait(false);
        try
        {
            var permitted = await canAlter(connection, cancellationToken).ConfigureAwait(false);
            var facts = await TaskDialogSessionFacts.ReadAsync(connection, Profile.Server, cancellationToken)
                .ConfigureAwait(false);
            return new TaskDialogSession<SqlConnection>(connection, facts, permitted);
        }
        catch
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    public ValueTask DisposeAsync()
    {
        if (_disposed)
            return ValueTask.CompletedTask;
        _disposed = true;
        if (!string.IsNullOrEmpty(_pooledConnectionString))
        {
            using var poolKey = new SqlConnection(_pooledConnectionString);
            SqlConnection.ClearPool(poolKey);
        }
        return ValueTask.CompletedTask;
    }

    private async Task ClearPooledConnectionsAsync(CancellationToken cancellationToken)
    {
        await using var pooled = await _openPooled(cancellationToken).ConfigureAwait(false);
        SqlConnection.ClearPool(pooled);
    }

    private static async Task<(ServerFacts Facts, string ConnectionString)> ReadFactsAsync(
        ConnectionProfile profile,
        Func<CancellationToken, Task<SqlConnection>> openPooled,
        OutputLogStore? outputLog,
        CancellationToken cancellationToken)
    {
        await using var connection = await openPooled(cancellationToken).ConfigureAwait(false);
        var connectionString = connection.ConnectionString;
        await using var command = connection.CreateCommand();
        command.CommandText = SessionFactsSql;
        var facts = await ObjectExplorerQueryLog.RunAsync(outputLog, profile.Server, command, ReadAsync, cancellationToken)
            .ConfigureAwait(false);
        return (facts, connectionString);

        async Task<ServerFacts> ReadAsync()
        {
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await reader.ReadAsync(cancellationToken).ConfigureAwait(false);

            var spid = reader.IsDBNull(0) ? 0 : Convert.ToInt32(reader.GetValue(0), CultureInfo.InvariantCulture);
            var login = ReadString(reader, 1);
            if (string.IsNullOrEmpty(login))
                login = profile.Login;
            var database = ReadString(reader, 2);
            var serverName = ReadString(reader, 3);
            var productVersion = ReadString(reader, 4);
            if (string.IsNullOrEmpty(productVersion))
                productVersion = connection.ServerVersion;
            var productLevel = ReadString(reader, 5);
            var edition = ReadString(reader, 6);
            var engineEdition = reader.IsDBNull(7) ? 0 : Convert.ToInt32(reader.GetValue(7), CultureInfo.InvariantCulture);
            var isSysAdmin = !reader.IsDBNull(8) && Convert.ToInt32(reader.GetValue(8), CultureInfo.InvariantCulture) == 1;
            bool? agentXpsEnabled = reader.FieldCount > 9 && !reader.IsDBNull(9)
                ? Convert.ToInt32(reader.GetValue(9), CultureInfo.InvariantCulture) == 1
                : null;
            bool? defaultTraceEnabled = reader.FieldCount > 10 && !reader.IsDBNull(10)
                ? Convert.ToInt32(reader.GetValue(10), CultureInfo.InvariantCulture) == 1
                : null;

            return new ServerFacts(
                Server: profile.Server,
                ProductVersion: productVersion,
                Login: login,
                Database: database,
                ServerName: serverName,
                ProductLevel: productLevel,
                Edition: edition,
                EngineEdition: engineEdition,
                IsSysAdmin: isSysAdmin,
                Spid: spid,
                AgentXpsEnabled: agentXpsEnabled,
                DefaultTraceEnabled: defaultTraceEnabled);
        }
    }

    private string? GetQueryPath(ObjectExplorerNode node)
    {
        if (_outputLog == null)
            return null;

        var segments = new Stack<string>();
        for (ObjectExplorerNode? current = node; current != null; current = current.Parent)
            segments.Push(current.BaseText);
        return string.Join(" / ", segments);
    }

    private static string ReadString(SqlDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? string.Empty : Convert.ToString(reader.GetValue(ordinal), CultureInfo.InvariantCulture) ?? string.Empty;
}
