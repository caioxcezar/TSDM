using System.Net;
using System.Net.Sockets;
using Microsoft.Data.SqlClient;
using Tsdm.Core;
using Xunit;

namespace Tsdm.Data.Tests;

public class StrictEncryptionRefusalTests
{
    [Fact]
    public void C16_StrictRefusalMessageLivesInResX()
    {
        var message = Localizer.CoreText("ConnectionStrictRefused");
        Assert.Equal(
            "The server closed the connection when the Strict (TDS 8.0) encrypted session started. " +
            "The server may not support Strict encryption: SQL Server 2022 on Linux and versions before " +
            "SQL Server 2022 don't, and the server must have a certificate configured for TDS 8.0. " +
            "Choose Mandatory encryption, or ask the server administrator to enable Strict connections.",
            message);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task C16_StrictHandshakeCloseByServer_RaisesStrictEncryptionRefusedException(bool reset)
    {
        var cancellation = TestContext.Current.CancellationToken;
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var serverTask = CloseAfterClientHelloAsync(listener, reset, cancellation);

        var profile = new ConnectionProfile(FormattableString.Invariant($"127.0.0.1,{port}"), "sa")
        {
            Encryption = ConnectionEncryption.Strict,
            ConnectionTimeoutSeconds = 5
        };

        var error = await Assert.ThrowsAsync<StrictEncryptionRefusedException>(() =>
            SqlConnections.OpenAsync(profile, "secret", cancellation));
        await serverTask;

        Assert.Equal(Localizer.CoreText("ConnectionStrictRefused"), error.Message);
        Assert.IsType<SqlException>(error.InnerException);
    }

    [Fact]
    public async Task C16_MandatoryHandshakeCloseByServer_DoesNotRaiseStrictEncryptionRefusedException()
    {
        var cancellation = TestContext.Current.CancellationToken;
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var serverTask = CloseAfterClientHelloAsync(listener, reset: false, cancellation);

        var profile = new ConnectionProfile(FormattableString.Invariant($"127.0.0.1,{port}"), "sa")
        {
            Encryption = ConnectionEncryption.Mandatory,
            ConnectionTimeoutSeconds = 5
        };

        var error = await Assert.ThrowsAsync<SqlException>(() =>
            SqlConnections.OpenAsync(profile, "secret", cancellation));
        await serverTask;

        Assert.IsNotType<StrictEncryptionRefusedException>(error);
    }

    [Fact]
    public async Task C16_StrictAgainstUnreachablePort_KeepsNetworkFailure()
    {
        var cancellation = TestContext.Current.CancellationToken;
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        var profile = new ConnectionProfile(FormattableString.Invariant($"127.0.0.1,{port}"), "sa")
        {
            Encryption = ConnectionEncryption.Strict,
            ConnectionTimeoutSeconds = 5
        };

        var error = await Assert.ThrowsAsync<SqlException>(() =>
            SqlConnections.OpenAsync(profile, "secret", cancellation));
        Assert.IsNotType<StrictEncryptionRefusedException>(error);
    }

    private static async Task CloseAfterClientHelloAsync(TcpListener listener, bool reset, CancellationToken cancellation)
    {
        using var client = await listener.AcceptTcpClientAsync(cancellation);
        var buffer = new byte[512];
        _ = await client.GetStream().ReadAsync(buffer, cancellation);
        if (reset)
            client.LingerState = new LingerOption(true, 0);
        client.Close();
    }
}
