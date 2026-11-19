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
}
