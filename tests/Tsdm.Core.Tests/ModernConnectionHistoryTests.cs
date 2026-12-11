using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class ModernConnectionHistoryTests
{
    [Fact]
    public void P2017_02_FormatEntryTextUsesDocumentedFormatWithAndWithoutCustomName()
    {
        var withCustomName = new ConnectionProfile(".", "sa")
        {
            CustomName = "ToyStore",
            Database = "MaksToyStore"
        };
        Assert.Equal("ToyStore - ., MaksToyStore (sa)", ModernConnectionListModel.FormatEntryText(withCustomName));

        var withoutCustomName = new ConnectionProfile("DESKTOP-9OIGKR1", "DESKTOP-9OIGKR1\\VMUser")
        {
            Database = ""
        };
        Assert.Equal("DESKTOP-9OIGKR1, <default> (DESKTOP-9OIGKR1\\VMUser)",
            ModernConnectionListModel.FormatEntryText(withoutCustomName));

        var kerberos = new ConnectionProfile("sql.corp.example", "")
        {
            Authentication = ConnectionAuthentication.Kerberos,
            Database = "Sales"
        };
        Assert.Equal("sql.corp.example, Sales (alice@CORP.EXAMPLE)",
            ModernConnectionListModel.FormatEntryText(kerberos, kerberosPrincipal: "alice@CORP.EXAMPLE"));
        Assert.Equal("sql.corp.example, Sales",
            ModernConnectionListModel.FormatEntryText(kerberos));
    }

    [Fact]
    public void P2017_02_PinningMovesEntryFromRecentToFavoritesAndPersistsAcrossReload()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var paths = new AppPaths(dir.FullName, "", "", "");
            var history = new ConnectionHistory(paths, _ => { });
            var first = new ConnectionProfile("srv-alpha", "sa") { Database = "Orders" };
            var second = new ConnectionProfile("srv-beta", "analyst") { Database = "Reporting" };

            history.Record(first);
            history.Record(second);

            Assert.Empty(history.Favorites);
            Assert.Equal(["srv-beta", "srv-alpha"], history.RecentConnections.Select(e => e.Server));
            Assert.Equal(["srv-beta", "srv-alpha"], history.Entries.Select(e => e.Server));

            // Pinning moves srv-alpha from Recent Connections to Favorites while keeping it in shared Entries.
            history.Pin(first);
            Assert.Equal(["srv-alpha"], history.Favorites.Select(e => e.Server));
            Assert.Equal(["srv-beta"], history.RecentConnections.Select(e => e.Server));
            Assert.True(history.IsFavorite(first));
            Assert.True(history.Contains("srv-alpha"));

            // Reconnecting the same profile updates its favorite settings.
            var updatedFirst = first with { CustomName = "Order management" };
            history.Record(updatedFirst);
            Assert.Equal(updatedFirst, Assert.Single(history.Favorites));
            Assert.Equal(["srv-beta"], history.RecentConnections.Select(e => e.Server));

            // Reload from disk preserves both groups.
            var reloaded = new ConnectionHistory(paths, _ => { });
            reloaded.Reload();
            Assert.Equal(["srv-alpha"], reloaded.Favorites.Select(e => e.Server));
            Assert.Equal(updatedFirst, Assert.Single(reloaded.Favorites));
            Assert.Equal(["srv-beta"], reloaded.RecentConnections.Select(e => e.Server));

            // Unpinning moves the entry back to Recent Connections.
            reloaded.Unpin(first);
            Assert.Empty(reloaded.Favorites);
            Assert.Equal(["srv-alpha", "srv-beta"], reloaded.RecentConnections.Select(e => e.Server));

            // ClearRecent and ClearFavorites operate independently.
            reloaded.Pin(second);
            reloaded.ClearRecent();
            Assert.Empty(reloaded.RecentConnections);
            Assert.Equal(["srv-beta"], reloaded.Favorites.Select(e => e.Server));

            reloaded.ClearFavorites();
            Assert.Empty(reloaded.Favorites);
            Assert.Empty(reloaded.Entries);
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData("other.example", "Orders", "analyst", ConnectionAuthentication.SqlLogin)]
    [InlineData("server.example", "Reporting", "analyst", ConnectionAuthentication.SqlLogin)]
    [InlineData("server.example", "Orders", "developer", ConnectionAuthentication.SqlLogin)]
    [InlineData("server.example", "Orders", "analyst", ConnectionAuthentication.EntraPassword)]
    public void P2017_DifferentConnectionsKeepIndependentHistoryAndFavorites(
        string server, string database, string login, ConnectionAuthentication authentication)
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var paths = new AppPaths(dir.FullName, "", "", "");
            var history = new ConnectionHistory(paths, _ => { });
            var favorite = new ConnectionProfile("server.example", "analyst") { Database = "Orders" };
            var other = new ConnectionProfile(server, login) { Database = database, Authentication = authentication };
            history.Pin(favorite);

            history.Record(other);
            Assert.Equal([favorite], history.Favorites);
            Assert.Equal([other], history.RecentConnections);
            Assert.Equal([other, favorite], history.Entries);

            history.Pin(other);
            var reloaded = new ConnectionHistory(paths, _ => { });
            reloaded.Reload();
            Assert.Equal([other, favorite], reloaded.Favorites);
            Assert.Empty(reloaded.RecentConnections);

            reloaded.Unpin(other);
            Assert.Equal([favorite], reloaded.Favorites);
            Assert.Equal([other], reloaded.RecentConnections);
            reloaded.Remove(other);
            Assert.Equal([favorite], reloaded.Entries);

            reloaded.Record(other);
            reloaded.ClearRecent();
            Assert.Equal([favorite], reloaded.Entries);
            reloaded.Record(other);
            reloaded.ClearFavorites();
            Assert.Equal([other], reloaded.Entries);
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    [Fact]
    public void P2017_02_HistoryStoresUpToSixtyEntries()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var paths = new AppPaths(dir.FullName, "", "", "");
            var history = new ConnectionHistory(paths, _ => { });
            for (var i = 1; i <= 65; i++)
                history.Record(new ConnectionProfile($"srv-{i:D2}", "sa"));

            Assert.Equal(ConnectionHistory.MaximumEntries, history.RecentConnections.Count);
            Assert.Equal("srv-65", history.RecentConnections[0].Server);
            Assert.Equal("srv-06", history.RecentConnections[^1].Server);
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    [Fact]
    public void P2017_03_FilterNarrowsBothFavoritesAndRecentGroupsAndSupportsSortOrder()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var paths = new AppPaths(dir.FullName, "", "", "");
            var history = new ConnectionHistory(paths, _ => { });
            var favB = new ConnectionProfile("prod-orders", "sa") { Database = "Sales" };
            var favA = new ConnectionProfile("alpha-db", "sa") { Database = "Billing" };
            var recB = new ConnectionProfile("staging-orders", "dev") { Database = "Sales" };
            var recA = new ConnectionProfile("beta-db", "dev") { Database = "Inventory" };

            history.Record(favA);
            history.Record(favB);
            history.Pin(favA);
            history.Pin(favB);
            history.Record(recA);
            history.Record(recB);

            var filtered = ModernConnectionListModel.BuildGroups(history, "ORDERS", ConnectionHistorySortOrder.DateAdded);
            Assert.Equal(["prod-orders"], filtered.Favorites.Select(i => i.Profile.Server));
            Assert.Equal(["staging-orders"], filtered.Recent.Select(i => i.Profile.Server));

            var byDate = ModernConnectionListModel.BuildGroups(history, "", ConnectionHistorySortOrder.DateAdded);
            Assert.Equal(["prod-orders", "alpha-db"], byDate.Favorites.Select(i => i.Profile.Server));
            Assert.Equal(["staging-orders", "beta-db"], byDate.Recent.Select(i => i.Profile.Server));

            var byName = ModernConnectionListModel.BuildGroups(history, "", ConnectionHistorySortOrder.Name);
            Assert.Equal(["alpha-db", "prod-orders"], byName.Favorites.Select(i => i.Profile.Server));
            Assert.Equal(["beta-db", "staging-orders"], byName.Recent.Select(i => i.Profile.Server));
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    }

    [Fact]
    public void P2017_BrowseRootsMatchLinuxAdaptation()
    {
        Assert.Equal(
            [ModernConnectionBrowseRoot.Local, ModernConnectionBrowseRoot.Network, ModernConnectionBrowseRoot.RegisteredServers],
            ModernConnectionListModel.BrowseRoots);
    }

    [Fact]
    public void P2017_06_ColorCatalogListsCapturedPresetsAndMatchesHexCaseInsensitively()
    {
        Assert.Equal(["Default", "Red", "Green", "Blue", "Yellow", "Orange"],
            ModernConnectionColorCatalog.Presets.Select(p => p.Id));
        Assert.Equal("Default", ModernConnectionColorCatalog.FindPresetByHex(null)?.Id);
        Assert.Equal("Red", ModernConnectionColorCatalog.FindPresetByHex("d13438")?.Id);
        Assert.Null(ModernConnectionColorCatalog.FindPresetByHex("#123456"));
    }

    [Fact]
    public void P2017_AdvancedPropertiesRoundTripThroughConnectionProfile()
    {
        var original = new ConnectionProfile("srv.example", "sa")
        {
            AdditionalParameters = "Column Encryption Setting=Enabled"
        };
        var advanced = new ModernConnectionAdvancedProperties
        {
            CommandTimeout = 90,
            ConnectTimeout = 45,
            MultipleActiveResultSets = true,
            NetworkProtocol = ConnectionNetworkProtocol.TcpIp,
            PacketSize = 8192,
            ConnectRetryCount = 2,
            ConnectRetryInterval = 15,
            ApplicationName = "TSDM-Custom",
            WorkstationId = "WORKSTATION-1",
            ApplicationIntent = "ReadOnly",
            CurrentLanguage = "English",
            Replication = true,
            IpAddressPreference = "IPv6First",
            MultiSubnetFailover = true
        };

        var applied = advanced.ApplyTo(original);
        Assert.Equal(90, applied.ExecutionTimeoutSeconds);
        Assert.Equal(45, applied.ConnectionTimeoutSeconds);
        Assert.Equal(ConnectionNetworkProtocol.TcpIp, applied.NetworkProtocol);
        Assert.Equal(8192, applied.PacketSize);
        Assert.Contains("Column Encryption Setting=Enabled", applied.AdditionalParameters, StringComparison.OrdinalIgnoreCase);

        var roundTripped = ModernConnectionAdvancedProperties.FromProfile(applied);
        Assert.Equal(advanced, roundTripped);
    }

    [Fact]
    public void P2017_ImportExportRoundTripsFavoritesAndRecentWithoutPasswords()
    {
        var sourceDir = Directory.CreateTempSubdirectory();
        var targetDir = Directory.CreateTempSubdirectory();
        try
        {
            var source = new ConnectionHistory(new AppPaths(sourceDir.FullName, "", "", ""), _ => { });
            var fav = new ConnectionProfile("prod.example,1433", "sa")
            {
                CustomName = "ToyStore",
                CustomColor = ModernConnectionColorCatalog.RedHex,
                Database = "ToyStore",
                AdditionalParameters = "ApplicationIntent=ReadOnly;Password=ShouldBeStripped"
            };
            var recent = new ConnectionProfile("prod.example,1433", "dev")
            {
                Database = "Orders",
                AdditionalParameters = "PWD=AlsoStripped;MultiSubnetFailover=True"
            };
            source.Record(fav);
            source.Pin(fav);
            source.Record(recent);

            var exported = source.ExportJson();
            Assert.DoesNotContain("ShouldBeStripped", exported, StringComparison.Ordinal);
            Assert.DoesNotContain("AlsoStripped", exported, StringComparison.Ordinal);
            Assert.Contains("prod.example,1433", exported, StringComparison.Ordinal);

            var target = new ConnectionHistory(new AppPaths(targetDir.FullName, "", "", ""), _ => { });
            target.Record(new ConnectionProfile("existing.example", "sa"));
            var importedCount = target.ImportJson(exported);

            Assert.Equal(2, importedCount);
            Assert.Equal(["prod.example,1433"], target.Favorites.Select(e => e.Server));
            Assert.Equal("ToyStore", target.Favorites[0].CustomName);
            Assert.Equal(ModernConnectionColorCatalog.RedHex, target.Favorites[0].CustomColor);
            Assert.Equal(["Orders", ""], target.RecentConnections.Select(e => e.Database));
            Assert.Equal("dev", target.RecentConnections[0].Login);

            Assert.ThrowsAny<System.Text.Json.JsonException>(() => target.ImportJson("{ \"unrelated\": 1 }"));
            Assert.ThrowsAny<System.Text.Json.JsonException>(() => target.ImportJson("not json"));
        }
        finally
        {
            sourceDir.Delete(recursive: true);
            targetDir.Delete(recursive: true);
        }
    }
}
