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

    [Theory]
    [InlineData(false, null, SqlConnectionColumnEncryptionSetting.Disabled, SqlConnectionAttestationProtocol.NotSpecified, "")]
    [InlineData(false, EnclaveAttestationProtocol.HostGuardianService, SqlConnectionColumnEncryptionSetting.Disabled, SqlConnectionAttestationProtocol.NotSpecified, "")]
    [InlineData(true, null, SqlConnectionColumnEncryptionSetting.Enabled, SqlConnectionAttestationProtocol.NotSpecified, "")]
    [InlineData(true, EnclaveAttestationProtocol.HostGuardianService, SqlConnectionColumnEncryptionSetting.Enabled, SqlConnectionAttestationProtocol.HGS, "https://attestation.example")]
    [InlineData(true, EnclaveAttestationProtocol.AzureAttestation, SqlConnectionColumnEncryptionSetting.Enabled, SqlConnectionAttestationProtocol.AAS, "https://attestation.example")]
    [InlineData(true, EnclaveAttestationProtocol.None, SqlConnectionColumnEncryptionSetting.Enabled, SqlConnectionAttestationProtocol.None, "")]
    public void C12_BuildOptionsMapsColumnEncryptionAndOnlyActiveEnclaveOptions(bool alwaysEncrypted,
        EnclaveAttestationProtocol? protocol, SqlConnectionColumnEncryptionSetting expectedEncryption,
        SqlConnectionAttestationProtocol expectedProtocol, string expectedUrl)
    {
        var profile = new ConnectionProfile("server", "user")
        {
            AlwaysEncrypted = alwaysEncrypted,
            AttestationProtocol = protocol,
            AttestationUrl = "https://attestation.example"
        };

        var options = SqlConnections.BuildOptions(profile, "secret");

        Assert.Equal(expectedEncryption, options.ColumnEncryptionSetting);
        Assert.Equal(expectedProtocol, options.AttestationProtocol);
        Assert.Equal(expectedUrl, options.EnclaveAttestationUrl);
        Assert.Equal(expectedProtocol != SqlConnectionAttestationProtocol.NotSpecified, options.ShouldSerialize("Attestation Protocol"));
        Assert.Equal(expectedUrl.Length > 0, options.ShouldSerialize("Enclave Attestation Url"));
    }

    [Fact]
    public void C12_AdditionalParametersCanOverrideGraphicalAttestation()
    {
        var profile = new ConnectionProfile("server", "user")
        {
            AlwaysEncrypted = true,
            AttestationProtocol = EnclaveAttestationProtocol.HostGuardianService,
            AttestationUrl = "https://hgs.example",
            AdditionalParameters = "Attestation Protocol=AAS;Enclave Attestation Url=https://aas.example"
        };

        var options = SqlConnections.BuildOptions(profile, "secret");

        Assert.Equal(SqlConnectionColumnEncryptionSetting.Enabled, options.ColumnEncryptionSetting);
        Assert.Equal(SqlConnectionAttestationProtocol.AAS, options.AttestationProtocol);
        Assert.Equal("https://aas.example", options.EnclaveAttestationUrl);
    }

    [Fact]
    public void C12_EditingTheConnectionStringCanRemoveRecalledEncryptionOptions()
    {
        var profile = new ConnectionProfile("server", "user")
        {
            AlwaysEncrypted = true,
            AttestationProtocol = EnclaveAttestationProtocol.None
        };
        var text = SqlConnections.FormatMaskedConnectionString(profile, "secret");
        Assert.True(SqlConnections.TryParseConnectionString(text, profile, "secret", out var parsed, out var password, out _));
        Assert.Equal(SqlConnectionAttestationProtocol.None, SqlConnections.BuildOptions(parsed, password).AttestationProtocol);

        Assert.True(SqlConnections.TryParseConnectionString("Data Source=server;User ID=user", profile, "secret",
            out parsed, out password, out _));
        var options = SqlConnections.BuildOptions(parsed, password);
        Assert.Equal(SqlConnectionColumnEncryptionSetting.Disabled, options.ColumnEncryptionSetting);
        Assert.Equal(SqlConnectionAttestationProtocol.NotSpecified, options.AttestationProtocol);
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

    [Fact]
    public void C09_KerberosConnectionStringEnablesIntegratedSecurityWithoutSqlCredentials()
    {
        var profile = new ConnectionProfile("sql2022.f01.test,1433", "probe@F01.TEST")
        {
            Authentication = ConnectionAuthentication.Kerberos,
            Database = "reporting",
            NetworkProtocol = ConnectionNetworkProtocol.TcpIp,
            PacketSize = 8192,
            ConnectionTimeoutSeconds = 15,
            ExecutionTimeoutSeconds = 45
        };

        var options = SqlConnections.BuildOptions(profile, "ignored-password");
        Assert.True(options.IntegratedSecurity);
        Assert.Equal(SqlAuthenticationMethod.NotSpecified, options.Authentication);
        Assert.False(options.ShouldSerialize("User ID"));
        Assert.False(options.ShouldSerialize("Password"));
        Assert.Equal("tcp:sql2022.f01.test,1433", options.DataSource);
        Assert.Equal("reporting", options.InitialCatalog);
        Assert.Equal(8192, options.PacketSize);
        Assert.Equal(15, options.ConnectTimeout);
        Assert.Equal(45, options.CommandTimeout);
    }

    [Fact]
    public async Task C09_OpenAsyncWithoutKerberosTicketFailsFastWithKinitGuidance()
    {
        var profile = new ConnectionProfile("sql2022.f01.test", "")
        {
            Authentication = ConnectionAuthentication.Kerberos
        };

        var error = await Assert.ThrowsAsync<KerberosAuthenticationException>(() =>
            SqlConnections.OpenAsync(profile, "", new StaticKerberosCache(KerberosTicketStatus.None),
                TestContext.Current.CancellationToken));

        Assert.Equal(KerberosAuthenticationFailure.NoTicket, error.Failure);
        Assert.Contains("No Kerberos ticket found.", error.Message, StringComparison.Ordinal);
        Assert.Contains("kinit user@REALM", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("The target principal name is incorrect.  Cannot generate SSPI context.", KerberosAuthenticationFailure.SpnLookup)]
    [InlineData("Server not found in Kerberos database", KerberosAuthenticationFailure.SpnLookup)]
    [InlineData("Cannot determine realm for numeric host address", KerberosAuthenticationFailure.SpnLookup)]
    [InlineData("Could not compose Service Principal Name (SPN) for Windows Integrated Authentication.", KerberosAuthenticationFailure.SpnLookup)]
    [InlineData("No Kerberos credentials available (default cache: FILE:/tmp/krb5cc_1000)", KerberosAuthenticationFailure.NoTicket)]
    [InlineData("Ticket expired", KerberosAuthenticationFailure.NoTicket)]
    public void C09_ClassifyKerberosErrorMapsSpnAndTicketFailures(string providerMessage,
        KerberosAuthenticationFailure expectedFailure)
    {
        var cause = new InvalidOperationException("Outer SSPI error", new InvalidOperationException(providerMessage));
        var classified = SqlConnections.ClassifyKerberosError(cause, "tcp:sql2022.f01.test,1433");

        Assert.NotNull(classified);
        Assert.Equal(expectedFailure, classified.Failure);
        Assert.Same(cause, classified.InnerException);
        if (expectedFailure == KerberosAuthenticationFailure.SpnLookup)
            Assert.Contains("MSSQLSvc/sql2022.f01.test:1433", classified.Message, StringComparison.Ordinal);
        else
            Assert.Contains("kinit user@REALM", classified.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void C09_ClassifyKerberosErrorIgnoresNonKerberosFailures()
    {
        var error = new InvalidOperationException("Login failed for user 'F01\\probe'.");
        Assert.Null(SqlConnections.ClassifyKerberosError(error, "sql2022.f01.test"));
    }

    private sealed class StaticKerberosCache(KerberosTicketStatus status) : IKerberosTicketCache
    {
        public Task<KerberosTicketStatus> ReadAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(status);
    }

    [Fact]
    public void DLG001_13_AdditionalParametersApplyLastAndOverrideOtherTabs()
    {
        var profile = new ConnectionProfile("server", "user")
        {
            Database = "sales",
            PacketSize = 8192,
            AdditionalParameters = "ApplicationIntent=ReadOnly;\nInitial Catalog=archive\r\nPacket Size=1024;;"
        };

        var options = SqlConnections.BuildOptions(profile, "test");

        Assert.Equal(ApplicationIntent.ReadOnly, options.ApplicationIntent);
        Assert.Equal("archive", options.InitialCatalog);
        Assert.Equal(1024, options.PacketSize);
        Assert.Equal("test", options.Password);
        Assert.Null(SqlConnections.ValidateAdditionalParameters(profile.AdditionalParameters));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("Application Intent=ReadOnly")]
    [InlineData("MultiSubnetFailover=True;Workstation ID=desk")]
    public void C08_ValidAdditionalParametersPassValidation(string text) =>
        Assert.Null(SqlConnections.ValidateAdditionalParameters(text));

    [Theory]
    [InlineData("Password=secret")]
    [InlineData("pwd=secret")]
    public void C08_PasswordKeysAreRejectedAndNeverApplied(string text)
    {
        Assert.Equal("Enter the password on the Login tab.", SqlConnections.ValidateAdditionalParameters(text));
        var profile = new ConnectionProfile("server", "user") { AdditionalParameters = text };
        Assert.Throws<ArgumentException>(() => SqlConnections.BuildOptions(profile, "test"));
    }

    [Theory]
    [InlineData("NotAKeyword=1")]
    [InlineData("ApplicationIntent")]
    [InlineData("ApplicationIntent=Sideways")]
    public void C08_InvalidAdditionalParametersReportProviderMessage(string text) =>
        Assert.StartsWith("The additional connection parameters are not valid: ",
            SqlConnections.ValidateAdditionalParameters(text), StringComparison.Ordinal);

    [Fact]
    public void P2017_05_FormatMaskedConnectionStringMasksPasswordAndUsesTsdmApplicationName()
    {
        var profile = new ConnectionProfile("prod.example,1433", "sa")
        {
            Database = "Orders",
            Encryption = ConnectionEncryption.Mandatory,
            TrustServerCertificate = true
        };

        var formatted = SqlConnections.FormatMaskedConnectionString(profile, "TopSecret!99");
        Assert.DoesNotContain("TopSecret!99", formatted, StringComparison.Ordinal);
        Assert.Contains(SqlConnections.MaskedPasswordPlaceholder, formatted, StringComparison.Ordinal);
        Assert.Contains("Application Name=TSDM", formatted, StringComparison.Ordinal);
        Assert.Contains("Data Source=prod.example,1433", formatted, StringComparison.Ordinal);
        Assert.Contains("Initial Catalog=Orders", formatted, StringComparison.Ordinal);
    }

    [Fact]
    public void P2017_05_TryParseConnectionStringAppliesChangesAndPreservesMaskedPassword()
    {
        var current = new ConnectionProfile("prod.example,1433", "sa")
        {
            Database = "Orders",
            CustomName = "ProdOrders",
            CustomColor = "#D13438"
        };
        var masked = SqlConnections.FormatMaskedConnectionString(current, "TopSecret!99");
        var edited = masked.Replace("Initial Catalog=Orders", "Initial Catalog=Reporting;ApplicationIntent=ReadOnly",
            StringComparison.Ordinal);

        Assert.True(SqlConnections.TryParseConnectionString(edited, current, "TopSecret!99",
            out var updated, out var updatedPassword, out var error));
        Assert.Null(error);
        Assert.Equal("TopSecret!99", updatedPassword);
        Assert.Equal("Reporting", updated.Database);
        Assert.Equal("", updated.CustomName);
        Assert.Equal("#D13438", updated.CustomColor);
        Assert.Equal(ApplicationIntent.ReadOnly, SqlConnections.BuildOptions(updated, updatedPassword).ApplicationIntent);

        Assert.False(SqlConnections.TryParseConnectionString("Data Source=np:local", current, "TopSecret!99",
            out _, out _, out var protocolError));
        Assert.Contains("Named pipes", protocolError, StringComparison.Ordinal);
    }
}
