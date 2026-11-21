using System.Globalization;
using Microsoft.Data.SqlClient;

namespace Tsdm.Data;

/// <summary>One query editor's connection. Run one batch at a time.</summary>
public interface IQuerySession : IAsyncDisposable
{
    /// <summary>Server name as the user entered it.</summary>
    string Server { get; }
    string Login { get; }
    int Spid { get; }
    /// <summary>Current database, updated after each batch (for example after <c>USE</c>).</summary>
    string Database { get; }
    /// <summary>Connected engine major version (for example 14 for SQL Server 2017, 17 for 2025),
    /// or null when unknown.</summary>
    int? EngineMajorVersion => null;

    /// <summary>Opens another session with the same connection parameters.</summary>
    Task<IQuerySession> OpenSiblingAsync(CancellationToken cancellationToken = default);

    Task<BatchResult> ExecuteAsync(string sql, Action<BatchEvent> receive,
        CancellationToken cancellationToken = default);
}

public sealed class QuerySession : IQuerySession
{
    private readonly Func<CancellationToken, Task<SqlConnection>> _open;
    private readonly SqlConnection _connection;

    private QuerySession(string server, Func<CancellationToken, Task<SqlConnection>> open,
        SqlConnection connection, string login, int spid)
    {
        Server = server;
        _open = open;
        _connection = connection;
        Login = login;
        Spid = spid;
        EngineMajorVersion = ParseEngineMajorVersion(connection.ServerVersion);
    }

    public string Server { get; }
    public string Login { get; }
    public int Spid { get; }
    public string Database => _connection.Database;
    public int? EngineMajorVersion { get; }

    internal static int? ParseEngineMajorVersion(string? serverVersion)
    {
        if (string.IsNullOrWhiteSpace(serverVersion))
            return null;
        var dot = serverVersion.IndexOf('.', StringComparison.Ordinal);
        var majorText = dot >= 0 ? serverVersion.AsSpan(0, dot) : serverVersion.AsSpan();
        return int.TryParse(majorText, NumberStyles.None, CultureInfo.InvariantCulture, out var major) && major > 0
            ? major
            : null;
    }

    /// <summary>Opens a session with <paramref name="open"/> and reads the DLG-001 §9 session facts.</summary>
    public static async Task<QuerySession> OpenAsync(string server,
        Func<CancellationToken, Task<SqlConnection>> open, CancellationToken cancellationToken = default)
    {
        var connection = await open(cancellationToken).ConfigureAwait(false);
        try
        {
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT @@SPID, SUSER_SNAME();";
            using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await reader.ReadAsync(cancellationToken).ConfigureAwait(false);
            var spid = Convert.ToInt32(reader.GetValue(0), CultureInfo.InvariantCulture);
            var login = reader.IsDBNull(1) ? string.Empty : reader.GetString(1);
            return new QuerySession(server, open, connection, login, spid);
        }
        catch
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    public async Task<IQuerySession> OpenSiblingAsync(CancellationToken cancellationToken = default) =>
        await OpenAsync(Server, _open, cancellationToken).ConfigureAwait(false);

    public Task<BatchResult> ExecuteAsync(string sql, Action<BatchEvent> receive,
        CancellationToken cancellationToken = default) =>
        SqlBatchExecutor.ExecuteAsync(_connection, sql, receive, cancellationToken);

    public ValueTask DisposeAsync() => _connection.DisposeAsync();
}
