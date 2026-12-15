using System.Data;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Microsoft.Data.SqlClient;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.IntegrationTests;

public class ConnectionTests
{
    [Fact]
    public async Task DLG001_UnreachableSqlServer_RespectsFiveSecondConnectionTimeout()
    {
        // Reserve the port without listening. TCP connections are refused for the entire test.
        using var endpoint = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        endpoint.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        int port = ((IPEndPoint)endpoint.LocalEndPoint!).Port;
        var profile = new ConnectionProfile($"127.0.0.1,{port}", "test") { ConnectionTimeoutSeconds = 5 };
        var timer = Stopwatch.StartNew();
        await Assert.ThrowsAsync<SqlException>(() => SqlConnections.OpenAsync(profile, "test", TestContext.Current.CancellationToken)
            .WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        Assert.InRange(timer.Elapsed.TotalSeconds, 4, 8);
    }

    [Fact]
    public async Task DLG001_11_CancelAbortsStalledSqlHandshakeWithinOneSecond()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var endpoint = (IPEndPoint)listener.LocalEndpoint;
        var profile = new ConnectionProfile(FormattableString.Invariant($"127.0.0.1,{endpoint.Port}"), "test");
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        cancellation.CancelAfter(TimeSpan.FromSeconds(10));
        var opening = SqlConnections.OpenAsync(profile, "test", cancellation.Token);
        using var client = await listener.AcceptTcpClientAsync(cancellation.Token);
        await VerifyCancellation().WaitAsync(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);

        async Task VerifyCancellation()
        {
            await cancellation.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => opening);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task DLG001_13_AdditionalParametersApplyApplicationIntentReadOnly(int port)
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the Compose SQL fixtures and export MSSQL_SA_PASSWORD.");
        var cancellation = TestContext.Current.CancellationToken;
        var applicationName = $"TSDM C-08 {Guid.NewGuid():N}";
        var profile = new ConnectionProfile(FormattableString.Invariant($"127.0.0.1,{port}"), "sa")
        {
            TrustServerCertificate = true,
            AdditionalParameters = $"ApplicationIntent=ReadOnly\nApplication Name={applicationName}"
        };
        await using var connection = await SqlConnections.OpenAsync(profile, password!, cancellation);

        Assert.Equal(ApplicationIntent.ReadOnly, new SqlConnectionStringBuilder(connection.ConnectionString).ApplicationIntent);
        await using var command = new SqlCommand("SELECT APP_NAME();", connection);
        Assert.Equal(applicationName, await command.ExecuteScalarAsync(cancellation));
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task SH002_CloseIdleConnections_RemovesIdlePoolAndPreservesOpenSessions(int port)
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the Compose SQL fixtures and export MSSQL_SA_PASSWORD.");
        var cancellation = TestContext.Current.CancellationToken;
        var profile = new ConnectionProfile(FormattableString.Invariant($"127.0.0.1,{port}"), "sa")
        {
            TrustServerCertificate = true
        };
        await using var first = await SqlConnections.OpenAsync(profile, password!, cancellation);
        await using var second = await SqlConnections.OpenAsync(profile, password!, cancellation);
        var firstId = first.ClientConnectionId;
        var secondId = second.ClientConnectionId;

        var options = new SqlConnectionStringBuilder(first.ConnectionString)
        {
            ApplicationName = $"TSDM pool test {Guid.NewGuid():N}",
            Password = password!,
            Pooling = true
        };
        await using var pooled = new SqlConnection(options.ConnectionString);
        await pooled.OpenAsync(cancellation);
        var idleId = pooled.ClientConnectionId;
        await pooled.CloseAsync();
        await pooled.OpenAsync(cancellation);
        Assert.Equal(idleId, pooled.ClientConnectionId);
        await pooled.CloseAsync();

        SqlConnections.ClearIdlePools();

        await pooled.OpenAsync(cancellation);
        Assert.NotEqual(idleId, pooled.ClientConnectionId);
        await pooled.CloseAsync();
        foreach (var (session, id) in new[] { (first, firstId), (second, secondId) })
        {
            await using var command = session.CreateCommand();
            command.CommandText = "SELECT 1";
            Assert.Equal(1, await command.ExecuteScalarAsync(cancellation));
            Assert.Equal(id, session.ClientConnectionId);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task SqlLogin_RequiresExplicitTrustForFixtureCertificate_AndDisposesSession(int port)
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the Compose SQL fixtures and export MSSQL_SA_PASSWORD.");
        var profile = new ConnectionProfile($"127.0.0.1,{port}", "sa") { ExecutionTimeoutSeconds = 9 };
        var cancellation = TestContext.Current.CancellationToken;
        var error = await Assert.ThrowsAsync<CertificateValidationException>(() =>
            SqlConnections.OpenAsync(profile, password!, cancellation));
        Assert.IsType<SqlException>(error.InnerException);

        var trusted = profile with { TrustServerCertificate = true };
        var rejected = await Assert.ThrowsAsync<SqlException>(() =>
            SqlConnections.OpenAsync(trusted with { Login = "tsdm_nonexistent_fixture_user" }, password!, cancellation));
        Assert.Equal(18456, rejected.Number);

        await using var session = await SqlConnections.OpenAsync(trusted, password!, cancellation);
        await using (var command = session.CreateCommand())
        {
            Assert.Equal(9, command.CommandTimeout);
            command.CommandText = "SELECT encrypt_option FROM sys.dm_exec_connections WHERE session_id = @@SPID";
            Assert.Equal("TRUE", await command.ExecuteScalarAsync(cancellation));
        }
        await session.DisposeAsync();
        Assert.Equal(ConnectionState.Closed, session.State);
    }

    [Fact]
    public async Task C06_ConnectionPropertiesApplyDatabaseTcpProtocolPacketSizeAndExecutionTimeout()
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL Server 2017 fixture and export MSSQL_SA_PASSWORD.");
        var cancellation = TestContext.Current.CancellationToken;
        // Use a non-default size distinct from both ConnectionProfile.DefaultPacketSize (4096) and
        // SqlClient's default (8000), and <= 8000 so SQL Server over TLS negotiates it verbatim
        // (requests just above 8000 such as 8192 are negotiated down to 8000 to fit an 8 KB page
        // with TLS framing overhead).
        var profile = new ConnectionProfile("127.0.0.1,15417", "sa")
        {
            TrustServerCertificate = true,
            Database = "tempdb",
            NetworkProtocol = ConnectionNetworkProtocol.TcpIp,
            PacketSize = 5120,
            ConnectionTimeoutSeconds = 15,
            ExecutionTimeoutSeconds = 11
        };

        await using var session = await SqlConnections.OpenAsync(profile, password!, cancellation);
        Assert.Equal("tempdb", session.Database);
        Assert.Equal(5120, session.PacketSize);
        await using var command = session.CreateCommand();
        Assert.Equal(11, command.CommandTimeout);
        command.CommandText = "SELECT DB_NAME()";
        Assert.Equal("tempdb", await command.ExecuteScalarAsync(cancellation));
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task C10_MustChangeLoginRaisesPasswordChangeAndConnectsWithChangedPassword(int port)
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the Compose SQL fixtures and export MSSQL_SA_PASSWORD.");
        var cancellation = TestContext.Current.CancellationToken;
        var admin = new ConnectionProfile(FormattableString.Invariant($"127.0.0.1,{port}"), "sa")
        {
            TrustServerCertificate = true
        };
        var loginName = $"tsdm_c10_{Guid.NewGuid():N}"[..24];
        const string oldPassword = "C10-Old!Passw0rd";
        const string newPassword = "C10-New!Passw0rd";
        await using var setup = await SqlConnections.OpenAsync(admin, password!, cancellation);
        await Execute(setup, $"CREATE LOGIN [{loginName}] WITH PASSWORD = N'{oldPassword}' MUST_CHANGE, " +
            "CHECK_POLICY = ON, CHECK_EXPIRATION = ON;");
        try
        {
            var profile = admin with { Login = loginName };
            var error = await Assert.ThrowsAsync<PasswordChangeRequiredException>(() =>
                SqlConnections.OpenAsync(profile, oldPassword, cancellation));
            Assert.Equal(18488, error.ErrorCode);
            Assert.IsType<SqlException>(error.InnerException);
            Assert.Equal(18488, OperationErrors.Capture(error)[0].Server?.Number);

            // Parallel integration tests concurrently run master catalog DDL (CREATE/DROP LOGIN,
            // CREATE/DROP DATABASE, RECONFIGURE) against this shared SQL Server fixture, which can
            // deadlock SQL Server's internal ChangePassword login transaction (error 1205) and roll it back.
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    await SqlConnections.ChangePasswordAsync(profile, oldPassword, newPassword, cancellation);
                    break;
                }
                catch (SqlException deadlock) when (deadlock.Number == 1205 && attempt < 5)
                {
                    await Task.Delay(200 * attempt, cancellation);
                }
            }

            await using var session = await SqlConnections.OpenAsync(profile, newPassword, cancellation);
            await using var command = session.CreateCommand();
            command.CommandText = "SELECT SUSER_SNAME();";
            Assert.Equal(loginName, await command.ExecuteScalarAsync(cancellation));
            await Assert.ThrowsAsync<SqlException>(() => SqlConnections.OpenAsync(profile, oldPassword, cancellation));
        }
        finally
        {
            // Don't clear all pools or KILL sessions: parallel tests (SH002, OE002, QE005) share this
            // server and a KILL can hit a reused SPID. The login's sessions are unpooled, but the server
            // finishes their logout asynchronously, so retry while DROP LOGIN reports 15434 (still logged in)
            // or 1205 (deadlock victim against concurrent master catalog DDL).
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    await Execute(setup, $"IF SUSER_ID(N'{loginName}') IS NOT NULL DROP LOGIN [{loginName}];");
                    break;
                }
                catch (SqlException error) when ((error.Number == 15434 || error.Number == 1205) && attempt < 40)
                {
                    await Task.Delay(250, CancellationToken.None);
                }
            }
        }

        async Task Execute(SqlConnection connection, string sql)
        {
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            await command.ExecuteNonQueryAsync(CancellationToken.None);
        }
    }
}
