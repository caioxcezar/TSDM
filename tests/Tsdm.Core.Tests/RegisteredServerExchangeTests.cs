using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

/// <summary>P2-004 §7.5, §7.6 Registered Servers export and import (issue #128).</summary>
public sealed class RegisteredServerExchangeTests : IDisposable
{
    private readonly DirectoryInfo _first = Directory.CreateTempSubdirectory("tsdm-registered-a-");
    private readonly DirectoryInfo _second = Directory.CreateTempSubdirectory("tsdm-registered-b-");

    public void Dispose()
    {
        _first.Delete(recursive: true);
        _second.Delete(recursive: true);
    }

    private static RegisteredServerStore Store(DirectoryInfo directory) => new(new AppPaths(directory.FullName, "", "", ""), _ => { });

    private static RegisteredServerStore Seed(RegisteredServerStore store)
    {
        var production = store.AddGroup(store.Root, "Production", "Live servers");
        var finance = store.AddGroup(production, "Finance");
        store.AddServer(finance, "Accounts Payable", "AP ledger", new ConnectionProfile("srv02,1444", "ap_user")
        {
            Database = "ap",
            CustomColor = "#FF8800",
            AdditionalParameters = "Application Name=ap;Password=secret"
        });
        store.AddServer(production, "srv03", "", new ConnectionProfile("srv03", "sa"));
        store.AddServer(store.Root, "dev-local", "", new ConnectionProfile("localhost", "dev"));
        return store;
    }

    [Fact]
    public void P2004_05_ExportThenImportOnAnotherProfileRecreatesGroupsAndServersWithoutPasswords()
    {
        var source = Seed(Store(_first));
        var json = RegisteredServerExchange.Serialize(RegisteredServerExchange.Export(source, source.Root.Id, includeUserNames: true));
        Assert.DoesNotContain("secret", json, StringComparison.Ordinal);

        var target = Store(_second);
        var result = target.Import(target.Root, RegisteredServerExchange.Deserialize(json), (_, _) => false);
        Assert.Equal(new RegisteredServerImportResult(2, 3, 0, 0), result);

        var reloaded = Store(_second);
        var production = Assert.Single(reloaded.Root.Groups);
        Assert.Equal(("Production", "Live servers"), (production.Name, production.Description));
        var finance = Assert.Single(production.Groups);
        var payable = Assert.Single(finance.Servers);
        Assert.Equal(("Accounts Payable", "AP ledger", "srv02,1444", "ap_user", "ap", "#FF8800"),
            (payable.Name, payable.Description, payable.Profile.Server, payable.Profile.Login, payable.Profile.Database,
                payable.Profile.CustomColor));
        Assert.DoesNotContain("Password", payable.Profile.AdditionalParameters, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("srv03", Assert.Single(production.Servers).Name);
        Assert.Equal("dev-local", Assert.Single(reloaded.Root.Servers).Name);
        // Imported items get their own ids.
        Assert.NotEqual(source.Root.Groups[0].Id, production.Id);
    }

    [Fact]
    public void P2004_05_ExportWithoutUserNamesClearsLogins()
    {
        var source = Seed(Store(_first));
        var file = RegisteredServerExchange.Export(source, source.Root.Id, includeUserNames: false);
        Assert.All(file.Groups.SelectMany(group => group.SelfAndDescendants()).SelectMany(group => group.Servers).Concat(file.Servers),
            server => Assert.Equal("", server.Profile.Login));
    }

    [Fact]
    public void P2004_05_ExportingAGroupOrServerExportsJustThatItem()
    {
        var source = Seed(Store(_first));
        var production = source.Root.Groups[0];
        var group = RegisteredServerExchange.Export(source, production.Id, includeUserNames: true);
        Assert.Equal("Production", Assert.Single(group.Groups).Name);
        Assert.Empty(group.Servers);

        var server = RegisteredServerExchange.Export(source, source.Root.Servers[0].Id, includeUserNames: true);
        Assert.Empty(server.Groups);
        Assert.Equal("dev-local", Assert.Single(server.Servers).Name);
        Assert.Throws<InvalidOperationException>(() => RegisteredServerExchange.Export(source, Guid.NewGuid(), true));
    }

    [Fact]
    public void P2004_06_ImportMergesGroupsAndAsksBeforeOverwritingServers()
    {
        var source = Seed(Store(_first));
        var file = RegisteredServerExchange.Deserialize(RegisteredServerExchange.Serialize(
            RegisteredServerExchange.Export(source, source.Root.Id, includeUserNames: true)));
        var target = Store(_second);
        var existing = target.AddGroup(target.Root, "production"); // same name, other case
        target.AddServer(existing, "SRV03", "old", new ConnectionProfile("old-host", "x"));
        target.AddServer(target.Root, "dev-local", "", new ConnectionProfile("other", "y"));

        Assert.Equal([(target.Root, "dev-local"), (existing, "SRV03")],
            target.FindImportConflicts(target.Root, file).Select(conflict => (conflict.Group, conflict.Server.Name)));
        var asked = new List<string>();
        var result = target.Import(target.Root, file, (group, name) =>
        {
            asked.Add(name);
            return group == existing && name == "srv03";
        });

        Assert.Equal(["dev-local", "srv03"], asked.Order());
        Assert.Equal(new RegisteredServerImportResult(1, 1, 1, 1), result);
        Assert.Single(target.Root.Groups);
        var srv03 = Assert.Single(existing.Servers);
        Assert.Equal(("SRV03", "srv03"), (srv03.Name, srv03.Profile.Server)); // replaced in place
        Assert.Equal("other", Assert.Single(target.Root.Servers).Profile.Server); // skipped
        Assert.Equal("Finance", Assert.Single(existing.Groups).Name);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{\"Format\":\"something-else\",\"Version\":1}")]
    [InlineData("[]")]
    [InlineData("{\"hello\":1}")]
    public void P2004_06_ImportRejectsOtherFiles(string json)
    {
        var error = Assert.Throws<InvalidOperationException>(() => RegisteredServerExchange.Deserialize(json));
        Assert.Equal("The file is not a TSDM registered servers export.", error.Message);
        Assert.Throws<InvalidOperationException>(() =>
            RegisteredServerExchange.Deserialize("{\"Format\":\"tsdm-registered-servers\",\"Version\":99}"));
    }
}
