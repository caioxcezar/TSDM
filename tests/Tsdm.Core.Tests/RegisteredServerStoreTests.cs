using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

/// <summary>P2-004 Registered Servers storage (issue #100).</summary>
public sealed class RegisteredServerStoreTests : IDisposable
{
    private readonly DirectoryInfo _temp = Directory.CreateTempSubdirectory("tsdm-registered-");

    public void Dispose() => _temp.Delete(recursive: true);

    private AppPaths Paths => new(_temp.FullName, "", "", "");

    [Fact]
    public void P2004_02_RegistrationSavesFriendlyNameProfileAndNoPassword()
    {
        var store = new RegisteredServerStore(Paths, _ => { });
        var profile = new ConnectionProfile("srv02,1444", "sa")
        {
            Database = "ap",
            CustomColor = "#FF8800",
            AdditionalParameters = "Application Name=ap;Password=secret"
        };

        store.AddServer(store.Root, "Accounts Payable", "AP ledger", profile);

        Assert.Equal(Path.Combine(_temp.FullName, "registered-servers.json"), store.FilePath);
        Assert.DoesNotContain("secret", File.ReadAllText(store.FilePath), StringComparison.Ordinal);
        var reloaded = new RegisteredServerStore(Paths, _ => { });
        var server = Assert.Single(reloaded.Root.Servers);
        Assert.Equal("Accounts Payable", server.Name);
        Assert.Equal("AP ledger", server.Description);
        Assert.Equal("srv02,1444", server.Profile.Server);
        Assert.Equal("ap", server.Profile.Database);
        Assert.Equal("#FF8800", server.Profile.CustomColor);
        Assert.DoesNotContain("Password", server.Profile.AdditionalParameters, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void P2004_04_GroupsNestRenameAndDeleteWithTheirContent()
    {
        var store = new RegisteredServerStore(Paths, _ => { });
        var production = store.AddGroup(store.Root, "Production", "prod");
        var finance = store.AddGroup(production, "Finance");
        store.AddServer(finance, "ledger", "", new ConnectionProfile("ledger01", "sa"));
        store.UpdateGroup(production, "Prod", "renamed");
        store.Rename(finance.Id, "Money");

        var reloaded = new RegisteredServerStore(Paths, _ => { });
        var prod = Assert.Single(reloaded.Root.Groups);
        Assert.Equal(("Prod", "renamed"), (prod.Name, prod.Description));
        var money = Assert.Single(prod.Groups);
        Assert.Equal("Money", money.Name);
        Assert.Equal("ledger", Assert.Single(money.Servers).Name);
        Assert.Single(prod.ServersIn(recursive: true));
        Assert.Empty(prod.ServersIn(recursive: false));

        Assert.True(reloaded.Delete(prod.Id));
        Assert.True(reloaded.Root.IsEmpty);
        Assert.True(new RegisteredServerStore(Paths, _ => { }).Root.IsEmpty);
    }

    [Fact]
    public void P2004_04_ServersAndGroupsMoveBetweenGroups()
    {
        var store = new RegisteredServerStore(Paths, _ => { });
        var production = store.AddGroup(store.Root, "Production");
        var test = store.AddGroup(store.Root, "Test");
        var nested = store.AddGroup(production, "Nested");
        var server = store.AddServer(store.Root, "dev-local", "", new ConnectionProfile("localhost", "sa"));

        store.Move(server.Id, production);
        Assert.Empty(store.Root.Servers);
        Assert.Same(production, store.ParentOf(server.Id));

        store.Move(production.Id, test);
        Assert.Same(test, store.ParentOf(production.Id));
        Assert.False(store.CanMove(production.Id, nested));
        Assert.Throws<InvalidOperationException>(() => store.Move(production.Id, nested));
        Assert.Throws<InvalidOperationException>(() => store.Move(production.Id, production));

        var reloaded = new RegisteredServerStore(Paths, _ => { });
        var moved = Assert.Single(Assert.Single(reloaded.Root.Groups, group => group.Name == "Test").Groups);
        Assert.Equal("Production", moved.Name);
        Assert.Equal("dev-local", Assert.Single(moved.Servers).Name);
    }

    [Fact]
    public void P2004_04_SiblingNamesAreUniqueAndRequired()
    {
        var store = new RegisteredServerStore(Paths, _ => { });
        var group = store.AddGroup(store.Root, "Production");
        store.AddServer(store.Root, "srv", "", new ConnectionProfile("srv", "sa"));
        var other = store.AddServer(group, "srv", "", new ConnectionProfile("srv", "sa"));

        Assert.Throws<InvalidOperationException>(() => store.AddGroup(store.Root, "production"));
        Assert.Throws<InvalidOperationException>(() => store.AddServer(store.Root, " SRV ", "", new ConnectionProfile("x", "")));
        Assert.Throws<InvalidOperationException>(() => store.AddGroup(store.Root, "  "));
        Assert.False(store.CanMove(other.Id, store.Root));
        Assert.Throws<InvalidOperationException>(() => store.Move(other.Id, store.Root));
        Assert.False(RegisteredServerStore.IsServerNameAvailable(store.Root, "srv"));
        Assert.True(RegisteredServerStore.IsServerNameAvailable(group, "srv", other.Id));
    }

    [Fact]
    public void P2004_CorruptFileIsSetAsideAndReported()
    {
        File.WriteAllText(Path.Combine(_temp.FullName, RegisteredServerStore.FileName), "{ not json");
        var reports = new List<string>();
        var store = new RegisteredServerStore(Paths, reports.Add);

        Assert.True(store.Root.IsEmpty);
        Assert.NotEmpty(reports);
        store.AddGroup(store.Root, "Recovered");
        Assert.Equal("Recovered", Assert.Single(new RegisteredServerStore(Paths, _ => { }).Root.Groups).Name);
    }
}
