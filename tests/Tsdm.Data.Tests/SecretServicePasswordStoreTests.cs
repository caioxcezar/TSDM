using Tsdm.Core;
using Xunit;

namespace Tsdm.Data.Tests;

public sealed class SecretServicePasswordStoreTests
{
    [Fact]
    public async Task DLG001_08_LibsecretStoresReadsAndClearsOnlyTheMatchingIdentity()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("TSDM_TEST_SECRET_SERVICE") == "1",
            "Run with TSDM_TEST_SECRET_SERVICE=1 in a session with an unlocked default keyring.");

        var store = new SecretServicePasswordStore();
        Assert.True(await store.IsAvailableAsync());
        var server = $"{Guid.NewGuid():N}.example";
        var sql = ConnectionPasswordKey.Create(server, ConnectionAuthentication.SqlLogin, "alice");
        var entra = ConnectionPasswordKey.Create(server, ConnectionAuthentication.EntraPassword, "alice");
        var otherLogin = ConnectionPasswordKey.Create(server, ConnectionAuthentication.SqlLogin, "bob");
        var otherServer = ConnectionPasswordKey.Create($"other-{server}", ConnectionAuthentication.SqlLogin, "alice");
        const string label = "TSDM integration test";
        const string password = "dummy–pässword";

        var token = TestContext.Current.CancellationToken;
        try
        {
            Assert.True(await store.SaveAsync(sql, password, label, token));
            Assert.True(await store.SaveAsync(entra, "entra-fixture", label, token));
            Assert.Equal(password, await store.ReadAsync(sql, token));
            Assert.Null(await store.ReadAsync(otherLogin, token));
            Assert.Null(await store.ReadAsync(otherServer, token));
            Assert.True(await store.SaveAsync(sql, null, label, token));
            Assert.Null(await store.ReadAsync(sql, token));
            Assert.True(await store.SaveAsync(sql, null, label, token));
            Assert.Equal("entra-fixture", await store.ReadAsync(entra, token));
        }
        finally
        {
            await store.SaveAsync(sql, null, label, CancellationToken.None);
            await store.SaveAsync(entra, null, label, CancellationToken.None);
        }
    }
}
