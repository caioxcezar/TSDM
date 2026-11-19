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
}
