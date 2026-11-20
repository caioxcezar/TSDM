using Microsoft.Data.SqlClient;
using Xunit;

namespace Tsdm.IntegrationTests;

public class KerberosTests
{
    [Fact]
    public async Task F11_ExistingLinuxKerberosTicket_AuthenticatesAsDomainLogin()
    {
        string? server = Environment.GetEnvironmentVariable("TSDM_KERBEROS_SERVER");
        Assert.SkipWhen(string.IsNullOrWhiteSpace(server), "Set TSDM_KERBEROS_SERVER to run the domain fixture check.");
        string? expectedLogin = Environment.GetEnvironmentVariable("TSDM_KERBEROS_LOGIN");
        Assert.False(string.IsNullOrWhiteSpace(expectedLogin), "Set TSDM_KERBEROS_LOGIN to the expected DOMAIN\\user.");
        Assert.True(OperatingSystem.IsLinux(), "F-11 verifies the Linux SqlClient driver.");

        var options = new SqlConnectionStringBuilder
        {
            DataSource = server,
            IntegratedSecurity = true,
            Encrypt = SqlConnectionEncryptOption.Mandatory,
            TrustServerCertificate = Environment.GetEnvironmentVariable("TSDM_KERBEROS_TRUST_FIXTURE_CERTIFICATE") == "1",
            Pooling = false,
            ConnectTimeout = 15,
            ConnectRetryCount = 0
        };
        var cancellation = TestContext.Current.CancellationToken;
        await using var connection = new SqlConnection(options.ConnectionString);
        await connection.OpenAsync(cancellation);

        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT ORIGINAL_LOGIN(), CONVERT(nvarchar(40), CONNECTIONPROPERTY('auth_scheme'));";
        await using var reader = await command.ExecuteReaderAsync(cancellation);
        Assert.True(await reader.ReadAsync(cancellation));
        Assert.Equal(expectedLogin, reader.GetString(0), ignoreCase: true);
        Assert.Equal("KERBEROS", reader.GetString(1));
    }
}
