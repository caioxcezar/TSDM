using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;
using Tsdm.Core;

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
    /// <summary>Full engine version reported at login (QE-007 §5).</summary>
    string? EngineVersion => null;
    /// <summary>Engine release level reported at login, for example RTM or SP3 (QE-007 §5).</summary>
    string? EngineProductLevel => null;
    /// <summary>Whether the connection is encrypted, or null when unknown (SH-008 §4).</summary>
    bool? IsEncrypted => null;
    /// <summary>TDS protocol version negotiated at login, or null when unknown (SH-008 §4).</summary>
    int? TdsProtocolVersion => null;
    /// <summary>Client connection ID used for tracing on Azure SQL Database, or null elsewhere (SH-008 §4).</summary>
    string? SessionTracingId => null;
    /// <summary>Connection parameters used to open this session, for pre-filling DLG-001 (QE-005 §7).</summary>
    ConnectionProfile? Profile => null;
    /// <summary>Optional custom status bar color (<c>#RRGGBB</c>) attached to this connection (QE-007 §7).</summary>
    string? CustomColor => Profile?.CustomColor;
    /// <summary>Whether the underlying connection is still open. False once the transport is lost
    /// or the session is disposed (QE-003 §7 Connection loss during execution).</summary>
    bool IsOpen => true;

    /// <summary>Opens another session with the same connection parameters and current database.</summary>
    Task<IQuerySession> OpenSiblingAsync(CancellationToken cancellationToken = default);

    /// <summary>Opens an Object Explorer session with this editor's connection parameters and
    /// credentials, so no dialog is shown (QE-005 §7 Open Server in Object Explorer).</summary>
    /// <exception cref="NotSupportedException">The session cannot reuse its credentials.</exception>
    Task<IServerSession> OpenServerSessionAsync(CancellationToken cancellationToken = default, OutputLogStore? outputLog = null) =>
        throw new NotSupportedException();

    /// <summary>Returns the session's current <c>@@TRANCOUNT</c>, or <see langword="null"/> when
    /// the server did not return a count (for example under <c>SET NOEXEC ON</c>) (QE-005 §9).</summary>
    Task<int?> GetOpenTransactionCountAsync(CancellationToken cancellationToken = default) => Task.FromResult<int?>(0);

    /// <summary>Commits all open transactions on this session until <c>@@TRANCOUNT</c> is zero (QE-001 §9).</summary>
    Task CommitTransactionsAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <summary>Lists accessible, online databases on this session's server (QE-005 §9, SH-004 §9).</summary>
    Task<IReadOnlyList<string>> ListDatabasesAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<string>>(string.IsNullOrEmpty(Database) ? [] : [Database]);

    /// <summary>Switches the session's current database via <c>USE [&lt;name&gt;];</c> (QE-005 §7, §9).</summary>
    Task ChangeDatabaseAsync(string database, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    /// <summary>Optional per-editor execution time-out in seconds (0 = unlimited wait; QE-008 §5).</summary>
    int? CommandTimeoutSeconds { get => null; set { } }

    /// <summary>Results ▸ Multiserver options of the editor; only a multi-server session uses them (QE-008 §5).</summary>
    QueryMultiserverResultOptions? MultiserverOptions { get => null; set { } }

    /// <summary>Applies session-scoped <c>SET</c> statements for this editor's Query Options (QE-008 §7, §9).</summary>
    Task ApplyOptionsAsync(string sql, CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <summary>Creates a background metadata source using a separate connection with the same parameters
    /// (QE-004 §7, §9), or <see langword="null"/> when unsupported.</summary>
    IIntelliSenseMetadataSource? CreateMetadataSource() => null;

    /// <summary>Creates a Live Query Statistics sampler on a separate connection with the same parameters
    /// (P2-001 §7.3, §9), or <see langword="null"/> when unsupported.</summary>
    ILiveQueryStatisticsSource? CreateLiveQueryStatisticsSource() => null;

    Task<BatchResult> ExecuteAsync(string sql, Action<BatchEvent> receive,
        CancellationToken cancellationToken = default);

    /// <summary>Runs the script and, if supported, collects one client statistics snapshot.</summary>
    Task<BatchResult> ExecuteWithStatisticsAsync(IReadOnlyList<ScriptBatch> batches, Action<BatchEvent> receive,
        int firstLine = 1, CancellationToken cancellationToken = default) =>
        BatchScriptRunner.RunAsync(this, batches, receive, firstLine, cancellationToken);

    /// <summary>Checks each batch's syntax on this session. Only diagnostics are published.</summary>
    Task<BatchResult> ParseAsync(IReadOnlyList<ScriptBatch> batches, Action<BatchEvent> receive,
        int firstLine = 1, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    /// <summary>Compiles each batch with <c>SET SHOWPLAN_XML ON</c>, so nothing executes, and publishes
    /// one <see cref="BatchEvent.Plan"/> per batch plus any diagnostics (P2-001 §7.1, §9).</summary>
    Task<BatchResult> DisplayEstimatedPlanAsync(IReadOnlyList<ScriptBatch> batches, Action<BatchEvent> receive,
        int firstLine = 1, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    /// <summary>Runs the script with <c>SET STATISTICS XML ON</c>, publishing results as usual plus one
    /// <see cref="BatchEvent.Plan"/> per statement, and optionally one client statistics snapshot
    /// (P2-001 §7.2, §9).</summary>
    Task<BatchResult> ExecuteWithActualPlanAsync(IReadOnlyList<ScriptBatch> batches, Action<BatchEvent> receive,
        bool collectStatistics, int firstLine = 1, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();
}

public sealed class QuerySession : IQuerySession
{
    internal const string OpenTransactionCountSql = "SELECT @@TRANCOUNT;";
    internal const string CommitOpenTransactionsSql = "SET PARSEONLY OFF; SET NOEXEC OFF; WHILE @@TRANCOUNT > 0 COMMIT TRANSACTION;";
    internal const string ListDatabasesSql =
        "SELECT name FROM sys.databases WHERE HAS_DBACCESS(name) = 1 AND state = 0 ORDER BY name;";

    internal static string BuildUseDatabaseSql(string database)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(database);
        return $"USE [{database.Replace("]", "]]", StringComparison.Ordinal)}];";
    }

    private readonly Func<CancellationToken, Task<SqlConnection>> _open;
    private readonly Func<string, CancellationToken, Task<SqlConnection>>? _openScripting;
    private readonly SqlConnection _connection;
    // The connection has no MARS. Run one command at a time so overlapping UI requests
    // (for example a database list refresh and a USE) wait instead of failing.
    private readonly SemaphoreSlim _gate = new(1, 1);

    private async Task<T> RunExclusiveAsync<T>(Func<Task<T>> action, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await action().ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    private Task RunExclusiveAsync(Func<Task> action, CancellationToken cancellationToken) =>
        RunExclusiveAsync(async () =>
        {
            await action().ConfigureAwait(false);
            return true;
        }, cancellationToken);

    private QuerySession(string server, Func<CancellationToken, Task<SqlConnection>> open,
        SqlConnection connection, string login, int spid, string version, string? productLevel, ConnectionProfile? profile,
        ConnectionFacts facts, Func<string, CancellationToken, Task<SqlConnection>>? openScripting)
    {
        IsEncrypted = facts.IsEncrypted;
        TdsProtocolVersion = facts.TdsProtocolVersion;
        SessionTracingId = facts.SessionTracingId;
        Server = server;
        _open = open;
        _openScripting = openScripting;
        _connection = connection;
        Login = login;
        Spid = spid;
        Profile = profile;
        EngineVersion = version;
        EngineMajorVersion = ParseEngineMajorVersion(EngineVersion);
        EngineProductLevel = productLevel;
    }

    public string Server { get; }
    public string Login { get; }
    public int Spid { get; }
    public string Database => _connection.Database;
    public bool IsOpen => _connection.State == ConnectionState.Open;
    public int? EngineMajorVersion { get; }
    public string EngineVersion { get; }
    public string? EngineProductLevel { get; }
    public ConnectionProfile? Profile { get; }
    public string? CustomColor => Profile?.CustomColor;
    public bool? IsEncrypted { get; }
    public int? TdsProtocolVersion { get; }
    public string? SessionTracingId { get; }

    /// <summary>Engine edition reported by <c>SERVERPROPERTY('EngineEdition')</c> for Azure SQL Database.</summary>
    internal const int AzureSqlDatabaseEdition = 5;

    private readonly record struct ConnectionFacts(bool? IsEncrypted, int? TdsProtocolVersion, string? SessionTracingId);

    internal static bool? ParseEncryptOption(string? value) => value?.Trim().ToUpperInvariant() switch
    {
        "TRUE" => true,
        "FALSE" => false,
        _ => null
    };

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
        Func<CancellationToken, Task<SqlConnection>> open, CancellationToken cancellationToken = default,
        ConnectionProfile? profile = null, Func<string, CancellationToken, Task<SqlConnection>>? openScripting = null)
    {
        var connection = await open(cancellationToken).ConfigureAwait(false);
        try
        {
            using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT @@SPID, SUSER_SNAME(),
                       CONVERT(nvarchar(128), SERVERPROPERTY('ProductVersion')),
                       CONVERT(nvarchar(128), SERVERPROPERTY('ProductLevel')),
                       CONVERT(int, SERVERPROPERTY('EngineEdition'));
                """;
            int spid;
            string login, version;
            string? productLevel, tracingId;
            using (var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
            {
                await reader.ReadAsync(cancellationToken).ConfigureAwait(false);
                spid = Convert.ToInt32(reader.GetValue(0), CultureInfo.InvariantCulture);
                login = reader.IsDBNull(1) ? string.Empty : reader.GetString(1);
                version = reader.IsDBNull(2) ? connection.ServerVersion : reader.GetString(2);
                productLevel = reader.IsDBNull(3) ? null : reader.GetString(3);
                tracingId = !reader.IsDBNull(4) && reader.GetInt32(4) == AzureSqlDatabaseEdition
                    ? connection.ClientConnectionId.ToString()
                    : null;
            }
            var (encrypted, tds) = await ReadTransportFactsAsync(connection, cancellationToken).ConfigureAwait(false);
            return new QuerySession(server, open, connection, login, spid, version, productLevel, profile,
                new ConnectionFacts(encrypted, tds, tracingId), openScripting);
        }
        catch
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>
    /// Reads encryption and the negotiated TDS version from <c>sys.dm_exec_connections</c> (SH-008 §4).
    /// <c>CONNECTIONPROPERTY</c> does not expose either value, and the DMV needs VIEW SERVER STATE
    /// (VIEW DATABASE STATE on Azure SQL Database), so a permission error leaves both unknown.
    /// </summary>
    private static async Task<(bool? Encrypted, int? TdsProtocolVersion)> ReadTransportFactsAsync(
        SqlConnection connection, CancellationToken cancellationToken)
    {
        try
        {
            using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT CONVERT(nvarchar(40), encrypt_option), CONVERT(bigint, protocol_version)
                FROM sys.dm_exec_connections WHERE session_id = @@SPID AND parent_connection_id IS NULL;
                """;
            using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                return (null, null);
            }
            var encrypted = ParseEncryptOption(reader.IsDBNull(0) ? null : reader.GetString(0));
            int? tds = reader.IsDBNull(1) ? null : unchecked((int)reader.GetInt64(1));
            return (encrypted, tds);
        }
        catch (SqlException) when (!cancellationToken.IsCancellationRequested)
        {
            return (null, null);
        }
    }

    public async Task<IQuerySession> OpenSiblingAsync(CancellationToken cancellationToken = default)
    {
        var currentDatabase = Database;
        var siblingProfile = Profile is { } existing && !string.IsNullOrEmpty(currentDatabase)
            ? existing with { Database = currentDatabase }
            : Profile;
        return await OpenAsync(Server, async token =>
        {
            var connection = await _open(token).ConfigureAwait(false);
            try
            {
                if (!string.IsNullOrEmpty(currentDatabase) &&
                    !string.Equals(connection.Database, currentDatabase, StringComparison.OrdinalIgnoreCase))
                    await connection.ChangeDatabaseAsync(currentDatabase, token).ConfigureAwait(false);
                return connection;
            }
            catch
            {
                await connection.DisposeAsync().ConfigureAwait(false);
                throw;
            }
        }, cancellationToken, siblingProfile, _openScripting).ConfigureAwait(false);
    }

    public async Task<IServerSession> OpenServerSessionAsync(CancellationToken cancellationToken = default,
        OutputLogStore? outputLog = null)
    {
        if (Profile is not { } profile)
            throw new NotSupportedException();
        // Object Explorer opens its own metadata connections; it never shares this editor's (QE-005 §7).
        return await ObjectExplorerSession.OpenAsync(profile, _open, _open, cancellationToken, _openScripting, outputLog)
            .ConfigureAwait(false);
    }

    public Task<int?> GetOpenTransactionCountAsync(CancellationToken cancellationToken = default) =>
        RunExclusiveAsync(() => GetOpenTransactionCountCoreAsync(cancellationToken), cancellationToken);

    private async Task<int?> GetOpenTransactionCountCoreAsync(CancellationToken cancellationToken)
    {
        await using var command = _connection.CreateCommand();
        command.CommandText = OpenTransactionCountSql;
        var result = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return result is null or DBNull ? null : Convert.ToInt32(result, CultureInfo.InvariantCulture);
    }

    public Task CommitTransactionsAsync(CancellationToken cancellationToken = default) =>
        RunExclusiveAsync(() => CommitTransactionsCoreAsync(cancellationToken), cancellationToken);

    private async Task CommitTransactionsCoreAsync(CancellationToken cancellationToken)
    {
        await using var command = _connection.CreateCommand();
        command.CommandText = CommitOpenTransactionsSql;
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task<IReadOnlyList<string>> ListDatabasesAsync(CancellationToken cancellationToken = default) =>
        RunExclusiveAsync(() => ListDatabasesCoreAsync(cancellationToken), cancellationToken);

    private async Task<IReadOnlyList<string>> ListDatabasesCoreAsync(CancellationToken cancellationToken)
    {
        await using var command = _connection.CreateCommand();
        command.CommandText = ListDatabasesSql;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        List<string> databases = [];
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            if (!reader.IsDBNull(0))
                databases.Add(reader.GetString(0));
        }
        return AvailableDatabaseList.Normalize(databases, Database);
    }

    public Task ChangeDatabaseAsync(string database, CancellationToken cancellationToken = default)
    {
        var sql = BuildUseDatabaseSql(database);
        return RunExclusiveAsync(() => ExecuteNonQueryCoreAsync(sql, cancellationToken), cancellationToken);
    }

    private async Task ExecuteNonQueryCoreAsync(string sql, CancellationToken cancellationToken)
    {
        await using var command = _connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public int? CommandTimeoutSeconds { get; set; }

    public Task ApplyOptionsAsync(string sql, CancellationToken cancellationToken = default) =>
        string.IsNullOrWhiteSpace(sql)
            ? Task.CompletedTask
            : RunExclusiveAsync(() => ExecuteNonQueryCoreAsync(sql, cancellationToken), cancellationToken);

    public IIntelliSenseMetadataSource CreateMetadataSource() =>
        new SqlIntelliSenseMetadataSource(_open, EngineMajorVersion);

    public ILiveQueryStatisticsSource CreateLiveQueryStatisticsSource() => new SqlLiveQueryStatisticsSource(_open);

    public Task<BatchResult> ExecuteAsync(string sql, Action<BatchEvent> receive,
        CancellationToken cancellationToken = default) =>
        RunExclusiveAsync(() => ExecuteCoreAsync(sql, receive, cancellationToken), cancellationToken);

    private Task<BatchResult> ExecuteCoreAsync(string sql, Action<BatchEvent> receive,
        CancellationToken cancellationToken) =>
        SqlBatchExecutor.ExecuteAsync(_connection, sql, receive, cancellationToken, CommandTimeoutSeconds);

    public Task<BatchResult> ExecuteWithStatisticsAsync(IReadOnlyList<ScriptBatch> batches, Action<BatchEvent> receive,
        int firstLine = 1, CancellationToken cancellationToken = default) =>
        RunExclusiveAsync(() => RunWithStatisticsCoreAsync(batches, () => BatchScriptRunner.RunAsync(ExecuteCoreAsync,
            batches, receive, firstLine, repeatBatches: true, cancellationToken), cancellationToken), cancellationToken);

    private async Task<BatchResult> RunWithStatisticsCoreAsync(IReadOnlyList<ScriptBatch> batches,
        Func<Task<BatchResult>> run, CancellationToken cancellationToken)
    {
        var wasEnabled = _connection.StatisticsEnabled;
        _connection.StatisticsEnabled = true;
        try
        {
            _connection.ResetStatistics();
            var result = await run().ConfigureAwait(false);
            if (batches.Count == 0 || cancellationToken.IsCancellationRequested)
                return result;

            var counters = _connection.RetrieveStatistics();
            long Read(string name) => counters[name] is long value ? value : 0;
            return result with
            {
                Statistics = new ClientStatistics
                {
                    IduStatements = Read("IduCount"),
                    IduRows = Read("IduRows"),
                    SelectStatements = Read("SelectCount"),
                    SelectRows = Read("SelectRows"),
                    Transactions = Read("Transactions"),
                    RoundTrips = Read("ServerRoundtrips"),
                    PacketsSent = Read("BuffersSent"),
                    PacketsReceived = Read("BuffersReceived"),
                    BytesSent = Read("BytesSent"),
                    BytesReceived = Read("BytesReceived"),
                    ExecutionMilliseconds = Read("ExecutionTime"),
                    ServerWaitMilliseconds = Read("NetworkServerTime")
                }
            };
        }
        finally
        {
            _connection.StatisticsEnabled = wasEnabled;
        }
    }

    internal const string ShowplanXmlOnSql = "SET SHOWPLAN_XML ON;";
    internal const string ShowplanXmlOffSql = "SET SHOWPLAN_XML OFF;";
    internal const string StatisticsXmlOnSql = "SET STATISTICS XML ON;";
    internal const string StatisticsXmlOffSql = "SET STATISTICS XML OFF;";

    public Task<BatchResult> DisplayEstimatedPlanAsync(IReadOnlyList<ScriptBatch> batches, Action<BatchEvent> receive,
        int firstLine = 1, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(batches);
        ArgumentNullException.ThrowIfNull(receive);
        // SHOWPLAN_XML must be the only statement in its batch, so it is sent on its own (P2-001 §9).
        return RunExclusiveAsync(() => RunPlanModeCoreAsync(ShowplanXmlOnSql, ShowplanXmlOffSql, receive,
            () => BatchScriptRunner.RunAsync(EstimateBatchAsync, batches, receive, firstLine,
                repeatBatches: false, cancellationToken), cancellationToken), cancellationToken);

        Task<BatchResult> EstimateBatchAsync(string sql, Action<BatchEvent> publish, CancellationToken token) =>
            SqlBatchExecutor.ExecuteCapturingPlansAsync(_connection, sql, publish, token, CommandTimeoutSeconds,
                planOnly: true);
    }

    public Task<BatchResult> ExecuteWithActualPlanAsync(IReadOnlyList<ScriptBatch> batches, Action<BatchEvent> receive,
        bool collectStatistics, int firstLine = 1, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(batches);
        ArgumentNullException.ThrowIfNull(receive);
        return RunExclusiveAsync(() => collectStatistics
            ? RunWithStatisticsCoreAsync(batches, RunAsync, cancellationToken)
            : RunAsync(), cancellationToken);

        Task<BatchResult> RunAsync() => RunPlanModeCoreAsync(StatisticsXmlOnSql, StatisticsXmlOffSql, receive,
            () => BatchScriptRunner.RunAsync(ExecuteBatchAsync, batches, receive, firstLine,
                repeatBatches: true, cancellationToken), cancellationToken);

        Task<BatchResult> ExecuteBatchAsync(string sql, Action<BatchEvent> publish, CancellationToken token) =>
            SqlBatchExecutor.ExecuteCapturingPlansAsync(_connection, sql, publish, token, CommandTimeoutSeconds,
                planOnly: false);
    }

    /// <summary>Turns a showplan option on, runs <paramref name="run"/> and turns it off again. The off
    /// statement runs even after cancellation; a session whose option cannot be reset is closed so the
    /// editor never reuses it with plans still on.</summary>
    private async Task<BatchResult> RunPlanModeCoreAsync(string onSql, string offSql, Action<BatchEvent> receive,
        Func<Task<BatchResult>> run, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
            return new BatchResult(BatchOutcome.Canceled, true);
        bool reset = false;
        BatchResult result;
        try
        {
            result = await RunSetupAsync(onSql, cancellationToken).ConfigureAwait(false);
            if (result is { Outcome: BatchOutcome.Succeeded, CanReuseConnection: true })
                result = await run().ConfigureAwait(false);
        }
        finally
        {
            try
            {
                if (_connection.State == ConnectionState.Open)
                {
                    var cleanup = await RunSetupAsync(offSql, CancellationToken.None).ConfigureAwait(false);
                    reset = cleanup is { Outcome: BatchOutcome.Succeeded, CanReuseConnection: true };
                }
            }
            finally
            {
                if (!reset)
                    await _connection.CloseAsync().ConfigureAwait(false);
            }
        }
        // A run that already lost its session keeps the state it reported; one lost only by the
        // failed reset is reported as a lost connection.
        if (reset || !result.CanReuseConnection)
            return result;
        return new BatchResult(BatchOutcome.ConnectionLost, false);

        // The SET statements are infrastructure, outside the user's measured script.
        async Task<BatchResult> RunSetupAsync(string sql, CancellationToken token)
        {
            var collecting = _connection.StatisticsEnabled;
            if (collecting)
                _connection.StatisticsEnabled = false;
            try
            {
                return await ExecuteCoreAsync(sql, item =>
                {
                    if (item is BatchEvent.Diagnostic diagnostic)
                        receive(diagnostic with { Line = 0 });
                }, token).ConfigureAwait(false);
            }
            finally
            {
                if (collecting)
                    _connection.StatisticsEnabled = true;
            }
        }
    }

    public Task<BatchResult> ParseAsync(IReadOnlyList<ScriptBatch> batches, Action<BatchEvent> receive,
        int firstLine = 1, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(batches);
        ArgumentNullException.ThrowIfNull(receive);
        return RunExclusiveAsync(() => ParseCoreAsync(batches, receive, firstLine, cancellationToken), cancellationToken);
    }

    private async Task<BatchResult> ParseCoreAsync(IReadOnlyList<ScriptBatch> batches, Action<BatchEvent> receive,
        int firstLine, CancellationToken cancellationToken)
    {
        if (batches.Count == 0 || cancellationToken.IsCancellationRequested)
            return new BatchResult(cancellationToken.IsCancellationRequested ? BatchOutcome.Canceled : BatchOutcome.Succeeded, true);

        var resetSql = "SET PARSEONLY OFF;";
        if (batches.Any(batch => batch.Text.Contains("QUOTED_IDENTIFIER", StringComparison.OrdinalIgnoreCase)))
        {
            // QUOTED_IDENTIFIER can change at parse time. Retain its effects across the
            // checked batches, then restore the editor's original value.
            using var command = _connection.CreateCommand();
            command.CommandText = "SELECT CONVERT(int, SESSIONPROPERTY('QUOTED_IDENTIFIER'));";
            if (await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is int quotedIdentifier)
                resetSql += quotedIdentifier == 1 ? " SET QUOTED_IDENTIFIER ON;" : " SET QUOTED_IDENTIFIER OFF;";
        }

        bool reset = false;
        BatchResult result;
        try
        {
            result = await SqlBatchExecutor.ParseAsync(_connection, "SET PARSEONLY ON;", ReceiveDiagnostic,
                cancellationToken).ConfigureAwait(false);
            if (result is { Outcome: BatchOutcome.Succeeded, CanReuseConnection: true })
                result = await BatchScriptRunner.RunAsync(ParseBatchAsync, batches, receive, firstLine,
                    repeatBatches: false, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            // Use a fresh command without the run's cancellation token. A connection whose
            // parse mode cannot be reset must never be handed back to the editor.
            try
            {
                if (_connection.State == ConnectionState.Open)
                {
                    var cleanup = await ExecuteCoreAsync(resetSql, ReceiveDiagnostic, CancellationToken.None)
                        .ConfigureAwait(false);
                    reset = cleanup is { Outcome: BatchOutcome.Succeeded, CanReuseConnection: true };
                }
            }
            finally
            {
                if (!reset)
                    await _connection.CloseAsync().ConfigureAwait(false);
            }
        }
        return reset ? result : new BatchResult(BatchOutcome.ConnectionLost, false);

        Task<BatchResult> ParseBatchAsync(string sql, Action<BatchEvent> publish, CancellationToken token) =>
            SqlBatchExecutor.ParseAsync(_connection, SqlParseBatch.Prepare(sql), item =>
            {
                if (item is BatchEvent.Diagnostic)
                    publish(item);
            }, token);

        void ReceiveDiagnostic(BatchEvent item)
        {
            if (item is BatchEvent.Diagnostic diagnostic)
                receive(diagnostic with { Line = 0 });
        }
    }

    // _gate is not disposed: SemaphoreSlim without AvailableWaitHandle holds no unmanaged
    // resources, and a command still finishing may release it after the session is disposed.
    public ValueTask DisposeAsync() => _connection.DisposeAsync();
}
