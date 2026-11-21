using Microsoft.Data.SqlClient;
using Tsdm.Core;
using Xunit;

namespace Tsdm.Data.Tests;

public class ConnectionOptionsTests
{
    [Theory]
    [InlineData(ConnectionEncryption.Mandatory, false, false, "alias")]
    [InlineData(ConnectionEncryption.Mandatory, true, true, "")]
    [InlineData(ConnectionEncryption.Optional, false, false, "")]
    [InlineData(ConnectionEncryption.Strict, true, false, "alias")]
    public void DLG001_MapsEncryptionAndActiveCertificateFields(ConnectionEncryption encryption,
        bool requestTrust, bool expectedTrust, string expectedHost)
    {
        var profile = new ConnectionProfile("server", "user")
        {
            Encryption = encryption,
            TrustServerCertificate = requestTrust,
            HostNameInCertificate = "alias"
        };
        var options = SqlConnections.BuildOptions(profile, "test");
        Assert.Equal(SqlConnectionEncryptOption.Parse(encryption.ToString()), options.Encrypt);
        Assert.Equal(expectedTrust, options.TrustServerCertificate);
        Assert.Equal(expectedHost, options.HostNameInCertificate);
        Assert.Equal(30, options.ConnectTimeout);
        Assert.Equal(0, options.CommandTimeout);
    }

    [Theory]
#pragma warning disable CS0618 // Verify the legacy provider mode required by P-62.
    [InlineData(ConnectionAuthentication.EntraPassword, SqlAuthenticationMethod.ActiveDirectoryPassword, "user@example.org", true)]
#pragma warning restore CS0618
    [InlineData(ConnectionAuthentication.EntraServicePrincipal, SqlAuthenticationMethod.ActiveDirectoryServicePrincipal, "client-id", true)]
    [InlineData(ConnectionAuthentication.EntraManagedIdentity, SqlAuthenticationMethod.ActiveDirectoryManagedIdentity, "client-id", false)]
    [InlineData(ConnectionAuthentication.EntraManagedIdentity, SqlAuthenticationMethod.ActiveDirectoryManagedIdentity, "", false)]
    [InlineData(ConnectionAuthentication.EntraDefault, SqlAuthenticationMethod.ActiveDirectoryDefault, "client-id", false)]
    [InlineData(ConnectionAuthentication.EntraDefault, SqlAuthenticationMethod.ActiveDirectoryDefault, "", false)]
    public void P62_EntraConnectionUsesOnlyTheSelectedCredentials(ConnectionAuthentication mode,
        SqlAuthenticationMethod providerMode, string login, bool usesPassword)
    {
        var profile = new ConnectionProfile("server", login) { Authentication = mode };
        var options = SqlConnections.BuildOptions(profile, "test-secret");
        Assert.Equal(providerMode, options.Authentication);
        Assert.Equal(login, options.UserID);
        Assert.Equal(login.Length > 0, options.ShouldSerialize("User ID"));
        Assert.Equal(usesPassword, options.ShouldSerialize("Password"));
        Assert.Equal(usesPassword ? "test-secret" : "", options.Password);

        using var connection = new SqlConnection(options.ConnectionString);
        Assert.NotNull(SqlAuthenticationProvider.GetProvider(providerMode));
    }

    [Fact]
    public void C13_EntraConnectionStringOmitsSqlCredentials()
    {
        var profile = new ConnectionProfile("server", "user@example.org")
        {
            Authentication = ConnectionAuthentication.EntraMfa
        };
        var options = SqlConnections.BuildOptions(profile, "sql-password");
        Assert.False(options.ShouldSerialize("User ID"));
        Assert.False(options.ShouldSerialize("Password"));
        using var connection = new SqlConnection(options.ConnectionString);
        connection.AccessToken = "test-token";
    }

    [Fact]
    public void OE001_PoolingIsOptInForObjectExplorerAndDisabledForQuerySessions()
    {
        var profile = new ConnectionProfile("server", "sa");
        Assert.False(SqlConnections.BuildOptions(profile, "secret").Pooling);
        Assert.True(SqlConnections.BuildOptions(profile, "secret", pooled: true).Pooling);
    }

    [Fact]
    public void C06_BuildOptionsAppliesDatabaseProtocolPacketSizeAndTimeouts()
    {
        var profile = new ConnectionProfile("db.example,1433", "sa")
        {
            Database = "reporting",
            NetworkProtocol = ConnectionNetworkProtocol.TcpIp,
            PacketSize = 8192,
            ConnectionTimeoutSeconds = 12,
            ExecutionTimeoutSeconds = 45
        };

        var options = SqlConnections.BuildOptions(profile, "secret");
        Assert.Equal("tcp:db.example,1433", options.DataSource);
        Assert.Equal("reporting", options.InitialCatalog);
        Assert.Equal(8192, options.PacketSize);
        Assert.Equal(12, options.ConnectTimeout);
        Assert.Equal(45, options.CommandTimeout);

        var alreadyPrefixed = SqlConnections.BuildOptions(profile with { Server = "tcp:db.example,1433" }, "secret");
        Assert.Equal("tcp:db.example,1433", alreadyPrefixed.DataSource);
    }

    [Theory]
    [InlineData("np:db.example")]
    [InlineData("lpc:localhost")]
    public void C06_BuildOptionsRejectsNamedPipesAndSharedMemoryOnLinux(string server)
    {
        var profile = new ConnectionProfile(server, "sa");
        var error = Assert.Throws<ArgumentException>(() => SqlConnections.BuildOptions(profile, "secret"));
        Assert.Contains("Named pipes and shared memory are not available on this platform.", error.Message,
            StringComparison.Ordinal);
    }
}
