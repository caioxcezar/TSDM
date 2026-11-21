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
        SELECT name
        FROM sys.databases
        ORDER BY name;
        """;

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

        // Minimal O-02 Databases loader so expanding Databases runs one pooled query;
        // O-03 replaces this with System Databases, Database Snapshots, state suffixes, and database folders.
        return node.FolderKind == ObjectExplorerFolderKind.Databases
            ? StreamQueryAsync(
                DatabasesSql,
                reader =>
                {
                    var name = ReadString(reader, 0);
                    return new ObjectExplorerNodeDescriptor(
                        Key: $"Database:{name}",
                        Text: name,
                        Kind: ObjectExplorerNodeKind.Database,
                        FolderKind: ObjectExplorerFolderKind.Database,
                        DatabaseName: name);
                },
                onChild,
                cancellationToken)
            : Task.CompletedTask;
    }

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
