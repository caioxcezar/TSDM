using System.Globalization;
using System.Net;
using System.Net.Sockets;
using Microsoft.Data.SqlClient;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.IntegrationTests;

/// <summary>QE-003 §7: a batch that runs <c>USE</c> and then loses its session must report the
/// database it switched to, or that it is unknown, never the database it started in.</summary>
public class LostUseBatchTests
{
    private const string UseThenWait = "USE tempdb; WAITFOR DELAY '00:00:10';";
    private const string UseFlushThenWait =
        "USE tempdb; RAISERROR ('waiting', 0, 1) WITH NOWAIT; WAITFOR DELAY '00:00:10';";

    [Theory]
    [InlineData(15417, "tempdb")]
    [InlineData(15422, "tempdb")]
    [InlineData(15425, "tempdb")]
    // "hint" is a valid unquoted database name, so USE hint is a database change, not a query hint.
    [InlineData(15417, "hint")]
    [InlineData(15422, "hint")]
    [InlineData(15425, "hint")]
    public async Task QE003_TransportBreakBeforeUseResponse_ReportsDatabaseUnknown(int port, string database)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var proxy = CuttableProxy.Start(port);
        using var controller = await Open(port);
        if (database != "tempdb")
        {
            using var create = controller.CreateCommand();
            create.CommandText = $"IF DB_ID(N'{database}') IS NULL CREATE DATABASE [{database}];";
            await create.ExecuteNonQueryAsync(ct);
        }
        using var connection = await Open(proxy.Port);
        Assert.Equal("master", connection.Database);

        List<BatchEvent> events = [];
        var execution = SqlBatchExecutor.ExecuteAsync(connection,
            $"USE {database}; WAITFOR DELAY '00:00:10';", Collect(events), ct);
        await WaitForWaitforAsync(controller, connection.ServerProcessId);
        // The USE response is still in the server's output buffer when the transport breaks.
        proxy.Cut();
        var result = await execution.WaitAsync(TimeSpan.FromSeconds(30), ct);

        Assert.Equal(new BatchResult(BatchOutcome.ConnectionLost, false, null, DatabaseUnknown: true), result);
        Assert.DoesNotContain(Snapshot(events), e => e is BatchEvent.DatabaseChanged);
    }

    // Repeated changes send more notifications than the batch has USE statements, so they must
    // not mask a final change whose response never arrives.
    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task QE003_RepeatedUseThenTransportBreakBeforeLastUseResponse_ReportsDatabaseUnknown(int port)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var proxy = CuttableProxy.Start(port);
        using var controller = await Open(port);
        using var connection = await Open(proxy.Port);

        List<BatchEvent> events = [];
        var execution = SqlBatchExecutor.ExecuteAsync(connection,
            """
            DECLARE @i int = 0;
            WHILE @i < 2 BEGIN USE tempdb; USE master; SET @i += 1; END;
            RAISERROR ('waiting', 0, 1) WITH NOWAIT;
            USE msdb;
            WAITFOR DELAY '00:00:10';
            """, Collect(events), ct);
        await WaitForWaitforAsync(controller, connection.ServerProcessId);
        for (var attempt = 0; !Snapshot(events).Any(e => e is BatchEvent.Diagnostic { Text: "waiting" }); attempt++)
        {
            Assert.True(attempt < 100, "The flushed message did not arrive.");
            await Task.Delay(50, ct);
        }
        Assert.Equal(4, Snapshot(events).Count(e => e is BatchEvent.Diagnostic { Number: 5701 }));
        using (var probe = controller.CreateCommand())
        {
            probe.CommandText = string.Create(CultureInfo.InvariantCulture,
                $"SELECT DB_NAME(database_id) FROM sys.dm_exec_requests WHERE session_id = {connection.ServerProcessId};");
            Assert.Equal("msdb", await probe.ExecuteScalarAsync(ct));
        }
        // The msdb response is still in the server's output buffer when the transport breaks.
        proxy.Cut();
        var result = await execution.WaitAsync(TimeSpan.FromSeconds(30), ct);

        Assert.Equal(new BatchResult(BatchOutcome.ConnectionLost, false, null, DatabaseUnknown: true), result);
        Assert.DoesNotContain(Snapshot(events), e => e is BatchEvent.DatabaseChanged);
    }

    [Theory]
    [InlineData(15417, false)]
    [InlineData(15417, true)]
    [InlineData(15422, false)]
    [InlineData(15422, true)]
    [InlineData(15425, false)]
    [InlineData(15425, true)]
    public async Task QE003_CancelWithFailedReuseCheckAfterUse_ReturnsConfirmedOrUnknownDatabase(int port, bool flushBeforeWait)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var proxy = CuttableProxy.Start(port);
        using var connection = await Open(proxy.Port);
        using var controller = await Open(port);

        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(ct);
        List<BatchEvent> events = [];
        var execution = SqlBatchExecutor.ExecuteAsync(connection,
            flushBeforeWait ? UseFlushThenWait : UseThenWait, Collect(events), cancel.Token);
        await WaitForWaitforAsync(controller, connection.ServerProcessId);
        if (flushBeforeWait)
        {
            for (var attempt = 0; !Snapshot(events).Any(e => e is BatchEvent.Diagnostic { Text: "waiting" }); attempt++)
            {
                Assert.True(attempt < 100, "The flushed message did not arrive.");
                await Task.Delay(50, ct);
            }
        }
        // Hold the attention acknowledgment so the reuse check after Cancel fails.
        proxy.Pause();
        await cancel.CancelAsync();
        await Task.Delay(200, ct);
        proxy.Cut();
        var result = await execution.WaitAsync(TimeSpan.FromSeconds(30), ct);

        Assert.Equal(BatchOutcome.Canceled, result.Outcome);
        Assert.False(result.CanReuseConnection);
        if (flushBeforeWait)
            Assert.Equal(new BatchResult(BatchOutcome.Canceled, false, "tempdb"), result);
        else
            Assert.Equal(new BatchResult(BatchOutcome.Canceled, false, null, DatabaseUnknown: true), result);
    }

    private static Action<BatchEvent> Collect(List<BatchEvent> events) => item =>
    {
        lock (events)
            events.Add(item);
    };

    private static BatchEvent[] Snapshot(List<BatchEvent> events)
    {
        lock (events)
            return [.. events];
    }

    private static Task<SqlConnection> Open(int port)
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        return SqlConnections.OpenAsync(new ConnectionProfile(
            string.Create(CultureInfo.InvariantCulture, $"127.0.0.1,{port}"), "sa")
        { TrustServerCertificate = true }, password!, TestContext.Current.CancellationToken);
    }

    private static async Task WaitForWaitforAsync(SqlConnection controller, int spid)
    {
        var ct = TestContext.Current.CancellationToken;
        using var probe = controller.CreateCommand();
        probe.CommandText = string.Create(CultureInfo.InvariantCulture,
            $"SELECT COUNT(*) FROM sys.dm_exec_requests WHERE session_id = {spid} AND command = 'WAITFOR';");
        for (var attempt = 1; (int)(await probe.ExecuteScalarAsync(ct))! == 0; attempt++)
        {
            Assert.True(attempt < 100, "The batch did not reach WAITFOR.");
            await Task.Delay(50, ct);
        }
    }

    /// <summary>A loopback TCP relay to a fixture that can hold traffic and then break the
    /// transport, as a network failure would, without the server sending anything more.</summary>
    private sealed class CuttableProxy : IAsyncDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly int _target;
        private readonly CancellationTokenSource _cut = new();
        private readonly List<Socket> _sockets = [];
        private readonly Task _accept;
        private volatile bool _paused;

        private CuttableProxy(int target)
        {
            _target = target;
            _listener.Start();
            _accept = AcceptAsync();
        }

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

        public static CuttableProxy Start(int target) => new(target);

        /// <summary>Stops relaying in both directions; held data is never delivered.</summary>
        public void Pause() => _paused = true;

        /// <summary>Closes every relayed connection.</summary>
        public void Cut()
        {
            _paused = true;
            _cut.Cancel();
            lock (_sockets)
            {
                foreach (var socket in _sockets)
                {
                    try { socket.LingerState = new LingerOption(true, 0); }
                    catch (Exception ex) when (ex is SocketException or ObjectDisposedException) { }
                    socket.Dispose();
                }
                _sockets.Clear();
            }
        }

        private async Task AcceptAsync()
        {
            try
            {
                while (!_cut.IsCancellationRequested)
                {
                    var client = await _listener.AcceptSocketAsync(_cut.Token);
                    var server = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                    lock (_sockets)
                    {
                        _sockets.Add(client);
                        _sockets.Add(server);
                    }
                    await server.ConnectAsync(IPAddress.Loopback, _target, _cut.Token);
                    _ = RelayAsync(client, server);
                    _ = RelayAsync(server, client);
                }
            }
            catch (Exception ex) when (ex is OperationCanceledException or SocketException or ObjectDisposedException)
            {
            }
        }

        private async Task RelayAsync(Socket from, Socket to)
        {
            var buffer = new byte[16384];
            try
            {
                while (true)
                {
                    var read = await from.ReceiveAsync(buffer, _cut.Token);
                    if (read == 0)
                        break;
                    while (_paused)
                        await Task.Delay(10, _cut.Token);
                    await to.SendAsync(buffer.AsMemory(0, read), _cut.Token);
                }
                to.Shutdown(SocketShutdown.Send);
            }
            catch (Exception ex) when (ex is OperationCanceledException or SocketException or ObjectDisposedException)
            {
            }
        }

        public async ValueTask DisposeAsync()
        {
            Cut();
            _listener.Stop();
            await _accept;
            _cut.Dispose();
        }
    }
}
