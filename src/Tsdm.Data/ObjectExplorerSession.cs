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
}

public sealed class ObjectExplorerSession : IServerSession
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
               IS_SRVROLEMEMBER('sysadmin') AS is_sysadmin;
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

    private readonly Func<CancellationToken, Task<SqlConnection>> _openPooled;
    private readonly Func<CancellationToken, Task<SqlConnection>> _openQuery;
    private string? _pooledConnectionString;
    private bool _disposed;

    private ObjectExplorerSession(
        ConnectionProfile profile,
        ServerFacts facts,
        string? pooledConnectionString,
        Func<CancellationToken, Task<SqlConnection>> openPooled,
        Func<CancellationToken, Task<SqlConnection>> openQuery)
    {
        Profile = profile;
        Facts = facts;
        _pooledConnectionString = pooledConnectionString;
        _openPooled = openPooled;
        _openQuery = openQuery;
    }

    public ConnectionProfile Profile { get; }

    public ServerFacts Facts { get; private set; }

    /// <summary>Opens a pooled metadata connection, runs the DLG-001 §9 session facts batch,
    /// and returns the session handle.</summary>
    public static async Task<ObjectExplorerSession> OpenAsync(
        ConnectionProfile profile,
        Func<CancellationToken, Task<SqlConnection>> openPooled,
        Func<CancellationToken, Task<SqlConnection>> openQuery,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(openPooled);
        ArgumentNullException.ThrowIfNull(openQuery);

        var (facts, connectionString) = await ReadFactsAsync(profile, openPooled, cancellationToken)
            .ConfigureAwait(false);
        return new ObjectExplorerSession(profile, facts, connectionString, openPooled, openQuery);
    }

    public async Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var (facts, connectionString) = await ReadFactsAsync(Profile, _openPooled, cancellationToken)
            .ConfigureAwait(false);
        Facts = facts;
        if (!string.IsNullOrEmpty(connectionString))
            _pooledConnectionString = connectionString;
        return facts;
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
                DatabasesSql,
                ObjectExplorerDatabases.CreateDatabasesFolderChildren,
                onChild,
                cancellationToken),
            ObjectExplorerFolderKind.SystemDatabases => LoadDatabaseGroupAsync(
                SystemDatabasesSql,
                ObjectExplorerDatabases.CreateSystemDatabaseNodes,
                onChild,
                cancellationToken),
            ObjectExplorerFolderKind.DatabaseSnapshots => LoadDatabaseGroupAsync(
                DatabaseSnapshotsSql,
                ObjectExplorerDatabases.CreateSnapshotNodes,
                onChild,
                cancellationToken),
            ObjectExplorerFolderKind.Database => LoadDatabaseChildrenAsync(node, onChild, cancellationToken),
            _ => Task.CompletedTask
        };
    }

    private async Task LoadDatabaseGroupAsync(
        string sql,
        Func<IEnumerable<DatabaseCatalogEntry>, IReadOnlyList<ObjectExplorerNodeDescriptor>> buildDescriptors,
        Action<ObjectExplorerNodeDescriptor> onChild,
        CancellationToken cancellationToken)
    {
        var entries = await ReadDatabaseEntriesAsync(sql, cancellationToken).ConfigureAwait(false);
        foreach (var descriptor in buildDescriptors(entries))
        {
            cancellationToken.ThrowIfCancellationRequested();
            onChild(descriptor);
        }
    }

    private async Task<List<DatabaseCatalogEntry>> ReadDatabaseEntriesAsync(
        string sql,
        CancellationToken cancellationToken)
    {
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
            var entries = new List<DatabaseCatalogEntry>();
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                cancellationToken.ThrowIfCancellationRequested();
                entries.Add(ReadDatabaseEntry(reader));
            }
            return entries;
        }
        catch (SqlException) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }
    }

    private async Task LoadDatabaseChildrenAsync(
        ObjectExplorerNode node,
        Action<ObjectExplorerNodeDescriptor> onChild,
        CancellationToken cancellationToken)
    {
        var databaseName = node.DatabaseName;
        if (string.IsNullOrWhiteSpace(databaseName))
            return;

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
            accessResult = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (SqlException) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }

        var hasAccess = accessResult is not null and not DBNull &&
            Convert.ToInt32(accessResult, CultureInfo.InvariantCulture) == 1;
        if (!hasAccess)
            throw new InvalidOperationException(Localizer.CoreText("ObjectExplorerDatabaseNotAccessible", databaseName));

        foreach (var folder in ObjectExplorerDatabases.CreateDatabaseChildFolders(databaseName))
        {
            cancellationToken.ThrowIfCancellationRequested();
            onChild(folder);
        }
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
        return await QuerySession.OpenAsync(Profile.Server, _openQuery, cancellationToken).ConfigureAwait(false);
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

    private static async Task<(ServerFacts Facts, string ConnectionString)> ReadFactsAsync(
        ConnectionProfile profile,
        Func<CancellationToken, Task<SqlConnection>> openPooled,
        CancellationToken cancellationToken)
    {
        await using var connection = await openPooled(cancellationToken).ConfigureAwait(false);
        var connectionString = connection.ConnectionString;
        await using var command = connection.CreateCommand();
        command.CommandText = SessionFactsSql;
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

        var facts = new ServerFacts(
            Server: profile.Server,
            ProductVersion: productVersion,
            Login: login,
            Database: database,
            ServerName: serverName,
            ProductLevel: productLevel,
            Edition: edition,
            EngineEdition: engineEdition,
            IsSysAdmin: isSysAdmin,
            Spid: spid);
        return (facts, connectionString);
    }

    private static string ReadString(SqlDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? string.Empty : Convert.ToString(reader.GetValue(ordinal), CultureInfo.InvariantCulture) ?? string.Empty;
}
