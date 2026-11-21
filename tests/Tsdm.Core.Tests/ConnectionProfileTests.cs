using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class ConnectionProfileTests
{
    [Fact]
    public void C06_DefaultsMatchDlg001Specification()
    {
        var profile = new ConnectionProfile("db.example", "sa");
        Assert.Equal("", profile.Database);
        Assert.Equal(ConnectionNetworkProtocol.Default, profile.NetworkProtocol);
        Assert.Equal(4096, profile.PacketSize);
        Assert.Equal(30, profile.ConnectionTimeoutSeconds);
        Assert.Equal(0, profile.ExecutionTimeoutSeconds);
    }

    [Theory]
    [InlineData(null, null, "")]
    [InlineData("", null, "")]
    [InlineData("   ", null, "")]
    [InlineData("<default>", null, "")]
    [InlineData(" <DEFAULT> ", null, "")]
    [InlineData("<padrão>", "<padrão>", "")]
    [InlineData(" sales ", "<default>", "sales")]
    public void C06_NormalizeDatabaseMapsDefaultTokensToEmpty(string? input, string? localizedDefault, string expected)
    {
        Assert.Equal(expected, ConnectionProfile.NormalizeDatabase(input, localizedDefault));
    }

    [Theory]
    [InlineData(0, 4096)]
    [InlineData(100, 512)]
    [InlineData(512, 512)]
    [InlineData(8192, 8192)]
    [InlineData(32767, 32767)]
    [InlineData(65536, 32767)]
    public void C06_NormalizePacketSizeClampsToSupportedRange(int input, int expected)
    {
        Assert.Equal(expected, ConnectionProfile.NormalizePacketSize(input));
    }

    [Theory]
    [InlineData(-10, 0)]
    [InlineData(0, 0)]
    [InlineData(45, 45)]
    [InlineData(int.MaxValue, int.MaxValue)]
    public void C06_NormalizeTimeoutClampsNegativeValuesToZero(int input, int expected)
    {
        Assert.Equal(expected, ConnectionProfile.NormalizeTimeout(input));
    }

    [Theory]
    [InlineData("db.example,1433", ConnectionNetworkProtocol.Default, "db.example,1433")]
    [InlineData("db.example,1433", ConnectionNetworkProtocol.TcpIp, "tcp:db.example,1433")]
    [InlineData("tcp:db.example,1433", ConnectionNetworkProtocol.TcpIp, "tcp:db.example,1433")]
    [InlineData("TCP:db.example,1433", ConnectionNetworkProtocol.TcpIp, "TCP:db.example,1433")]
    public void C06_FormatDataSourceAppliesTcpPrefixOnlyWhenNeeded(string server, ConnectionNetworkProtocol protocol, string expected)
    {
        Assert.Equal(expected, ConnectionProfile.FormatDataSource(server, protocol));
    }

    [Theory]
    [InlineData("np:db.example", true)]
    [InlineData("LPC:localhost", true)]
    [InlineData("tcp:db.example,1433", false)]
    [InlineData("db.example", false)]
    public void C06_DetectsUnsupportedNamedPipeAndSharedMemoryProtocols(string server, bool expected)
    {
        Assert.Equal(expected, ConnectionProfile.UsesUnsupportedPlatformProtocol(server));
    }

    [Fact]
    public void C06_ConnectionHistoryPersistsConnectionPropertiesAndRecentDatabases()
    {
        var temp = Directory.CreateTempSubdirectory();
        try
        {
            var paths = new AppPaths(temp.FullName, "", "", "");
            var history = new ConnectionHistory(paths, _ => { });
            history.Record(new ConnectionProfile("srv1", "sa")
            {
                Database = "inventory",
                NetworkProtocol = ConnectionNetworkProtocol.TcpIp,
                PacketSize = 8192,
                ConnectionTimeoutSeconds = 15,
                ExecutionTimeoutSeconds = 45
            });
            history.Record(new ConnectionProfile("srv2", "sa") { Database = "" });
            history.Record(new ConnectionProfile("srv3", "sa") { Database = "analytics" });
            history.Record(new ConnectionProfile("srv4", "sa") { Database = "INVENTORY" });

            var reloaded = new ConnectionHistory(paths, _ => { });
            reloaded.Reload();
            Assert.Equal(new[] { "INVENTORY", "analytics" }, reloaded.RecentDatabases);
            var srv1 = Assert.Single(reloaded.Entries, entry => entry.Server == "srv1");
            Assert.Equal("inventory", srv1.Database);
            Assert.Equal(ConnectionNetworkProtocol.TcpIp, srv1.NetworkProtocol);
            Assert.Equal(8192, srv1.PacketSize);
            Assert.Equal(15, srv1.ConnectionTimeoutSeconds);
            Assert.Equal(45, srv1.ExecutionTimeoutSeconds);
        }
        finally
        {
            temp.Delete(recursive: true);
        }
    }
}
