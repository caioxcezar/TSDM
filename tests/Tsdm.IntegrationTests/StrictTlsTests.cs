using System.Net;
using System.Net.Sockets;
using Microsoft.Data.SqlClient;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.IntegrationTests;

/// <summary>
/// DLG-001 §5 Strict encryption against the opt-in `tls` Compose services. sql2022-tls and
/// sql2025-tls load a certificate from the fixture CA, which the test process trusts through
/// SSL_CERT_FILE. sql2025-untrusted loads an otherwise identical certificate from a second CA.
/// </summary>
public class StrictTlsTests
{
    private const int Sql2022Tls = 15432;
    private const int Sql2025Tls = 15435;
    private const int Sql2025Untrusted = 15436;

    [Fact]
    public async Task DLG001_StrictOnSql2025_WithTrustedChain_OpensEncryptedSession()
    {
        string password = RequireFixture();
        var cancellation = TestContext.Current.CancellationToken;
        var profile = Profile(Sql2025Tls, ConnectionEncryption.Strict);

        await using var session = await SqlConnections.OpenAsync(profile, password, cancellation);
        await using var command = session.CreateCommand();
        command.CommandText = "SELECT encrypt_option FROM sys.dm_exec_connections WHERE session_id = @@SPID";
        Assert.Equal("TRUE", await command.ExecuteScalarAsync(cancellation));
    }

    [Fact]
    public async Task DLG001_StrictOnSql2025_WithUntrustedChain_RejectsCertificateEvenWhenTrustRequested()
    {
        string password = RequireFixture();
        var profile = Profile(Sql2025Untrusted, ConnectionEncryption.Strict);

        // Strict forces Trust server certificate off, so requesting it must not bypass validation.
        foreach (var attempt in new[] { profile, profile with { TrustServerCertificate = true } })
        {
            var error = await Assert.ThrowsAsync<CertificateValidationException>(() =>
                SqlConnections.OpenAsync(attempt, password, TestContext.Current.CancellationToken));
            Assert.IsType<SqlException>(error.InnerException);
        }
    }

    [Fact]
    public async Task F21_Sql2022OnLinux_AcceptsTrustedChainInMandatory_ButRefusesStrictBeforeValidation()
    {
        string password = RequireFixture();
        var cancellation = TestContext.Current.CancellationToken;

        await using (var session = await SqlConnections.OpenAsync(
            Profile(Sql2022Tls, ConnectionEncryption.Mandatory), password, cancellation))
        {
            await using var command = session.CreateCommand();
            command.CommandText = "SELECT encrypt_option FROM sys.dm_exec_connections WHERE session_id = @@SPID";
            Assert.Equal("TRUE", await command.ExecuteScalarAsync(cancellation));
        }

        // Known engine limitation (mssql-docker#878): SQL Server 2022 on Linux closes TDS 8
        // connections with error 17821 even with a valid certificate. If this assertion starts
        // failing, a 2022 update added Strict support. Move 2022 to the trusted Strict tests above.
        var strict = await Assert.ThrowsAsync<StrictEncryptionRefusedException>(() =>
            SqlConnections.OpenAsync(Profile(Sql2022Tls, ConnectionEncryption.Strict), password, cancellation));
        var provider = Assert.IsType<SqlException>(strict.InnerException);
        Assert.Equal(Localizer.CoreText("ConnectionStrictRefused"), strict.Message);
        Assert.Null(FindAuthenticationFailure(provider));

        await using var log = await SqlConnections.OpenAsync(
            Profile(Sql2022Tls, ConnectionEncryption.Mandatory), password, cancellation);
        await using var read = log.CreateCommand();
        read.CommandText = "EXEC sys.xp_readerrorlog 0, 1, N'17821';";
        await using var reader = await read.ExecuteReaderAsync(cancellation);
        Assert.True(await reader.ReadAsync(cancellation), "The 2022 error log has no error 17821 for the Strict attempt.");
    }

    [Fact]
    public async Task C16_StrictAgainstUnreachableEndpoint_KeepsNetworkOrTimeoutFailure()
    {
        var cancellation = TestContext.Current.CancellationToken;
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var unusedPort = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        var refused = await Assert.ThrowsAsync<SqlException>(() =>
            SqlConnections.OpenAsync(Profile(unusedPort, ConnectionEncryption.Strict), "unused", cancellation));
        Assert.IsNotType<StrictEncryptionRefusedException>(refused);

        var timedOutProfile = new ConnectionProfile("192.0.2.1,1433", "sa")
        {
            Encryption = ConnectionEncryption.Strict,
            ConnectionTimeoutSeconds = 1
        };
        var timedOut = await Assert.ThrowsAsync<SqlException>(() =>
            SqlConnections.OpenAsync(timedOutProfile, "unused", cancellation));
        Assert.IsNotType<StrictEncryptionRefusedException>(timedOut);
    }

    private static ConnectionProfile Profile(int port, ConnectionEncryption encryption) =>
        new(FormattableString.Invariant($"127.0.0.1,{port}"), "sa")
        {
            Encryption = encryption,
            ConnectionTimeoutSeconds = 15
        };

    private static Exception? FindAuthenticationFailure(Exception error)
    {
        for (Exception? cause = error.InnerException; cause != null; cause = cause.InnerException)
        {
            if (cause is System.Security.Authentication.AuthenticationException)
                return cause;
        }
        return null;
    }

    private static string RequireFixture()
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(Environment.GetEnvironmentVariable("TSDM_STRICT_TLS_FIXTURE") != "1" || string.IsNullOrEmpty(password),
            "Run spikes/f01/tls/certs.sh, start the tls Compose profile, then set TSDM_STRICT_TLS_FIXTURE=1 and SSL_CERT_FILE.");
        Assert.False(string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SSL_CERT_FILE")),
            "Set SSL_CERT_FILE to tls/pki/trust-bundle.pem so the client trusts the fixture CA.");
        return password!;
    }
}
