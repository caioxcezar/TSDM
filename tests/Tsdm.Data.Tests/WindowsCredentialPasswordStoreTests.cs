using Tsdm.Core;
using Xunit;

namespace Tsdm.Data.Tests;

/// <summary>DLG-001 §10 (C-17): remembered passwords use the Windows Credential Manager on Windows.</summary>
public sealed class WindowsCredentialPasswordStoreTests
{
    [Fact]
    public void C17_PlatformChoosesCredentialManagerOnWindowsAndLibsecretElsewhere()
    {
        Assert.IsType<WindowsCredentialPasswordStore>(ConnectionPasswordStores.Create(windows: true));
        Assert.IsType<SecretServicePasswordStore>(ConnectionPasswordStores.Create(windows: false));
        Assert.IsType(OperatingSystem.IsWindows() ? typeof(WindowsCredentialPasswordStore) : typeof(SecretServicePasswordStore),
            ConnectionPasswordStores.CreateDefault());
    }

    [Fact]
    public void C17_TargetNameKeysByServerAuthenticationAndLogin()
    {
        var key = ConnectionPasswordKey.Create(" sql01.example ", ConnectionAuthentication.SqlLogin, "alice");

        Assert.Equal("TSDM/ConnectionPassword/SqlLogin/SQL01.EXAMPLE/alice", WindowsCredentialPasswordStore.TargetName(key));
        Assert.NotEqual(WindowsCredentialPasswordStore.TargetName(key), WindowsCredentialPasswordStore.TargetName(
            ConnectionPasswordKey.Create("sql01.example", ConnectionAuthentication.EntraPassword, "alice")));
        Assert.NotEqual(WindowsCredentialPasswordStore.TargetName(key), WindowsCredentialPasswordStore.TargetName(
            ConnectionPasswordKey.Create("sql01.example", ConnectionAuthentication.SqlLogin, "bob")));
    }

    [Fact]
    public void C17_TargetNameEscapesSeparatorsSoIdentitiesCannotCollide()
    {
        var slashInServer = ConnectionPasswordKey.Create("a/b", ConnectionAuthentication.SqlLogin, "c");
        var slashInLogin = ConnectionPasswordKey.Create("a", ConnectionAuthentication.SqlLogin, "b/c");

        Assert.NotEqual(WindowsCredentialPasswordStore.TargetName(slashInServer),
            WindowsCredentialPasswordStore.TargetName(slashInLogin));
        Assert.Equal("TSDM/ConnectionPassword/SqlLogin/A%2FB/c", WindowsCredentialPasswordStore.TargetName(slashInServer));
    }

    [Fact]
    public async Task C17_UnavailableAndInertOutsideWindows()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Credential Manager is available on Windows.");

        var store = new WindowsCredentialPasswordStore();
        var key = ConnectionPasswordKey.Create("server", ConnectionAuthentication.SqlLogin, "alice");
        var token = TestContext.Current.CancellationToken;

        Assert.False(await store.IsAvailableAsync());
        Assert.False(await store.SaveAsync(key, "secret", "label", token));
        Assert.Null(await store.ReadAsync(key, token));
    }

    [Fact]
    public async Task C17_CredentialManagerStoresReadsAndClearsOnlyTheMatchingIdentity()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Credential Manager exists only on Windows.");

        var store = new WindowsCredentialPasswordStore();
        Assert.True(await store.IsAvailableAsync());
        var server = $"{Guid.NewGuid():N}.example";
        var sql = ConnectionPasswordKey.Create(server, ConnectionAuthentication.SqlLogin, "alice");
        var entra = ConnectionPasswordKey.Create(server, ConnectionAuthentication.EntraPassword, "alice");
        var otherLogin = ConnectionPasswordKey.Create(server, ConnectionAuthentication.SqlLogin, "bob");
        const string label = "TSDM integration test";
        const string password = "dummy–pässword";
        var token = TestContext.Current.CancellationToken;
        try
        {
            Assert.True(await store.SaveAsync(sql, password, label, token));
            Assert.True(await store.SaveAsync(entra, "entra-fixture", label, token));
            Assert.Equal(password, await store.ReadAsync(sql, token));
            Assert.Null(await store.ReadAsync(otherLogin, token));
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

    [Fact]
    public async Task C17_RejectsPasswordsLargerThanACredentialBlob()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Credential Manager exists only on Windows.");

        var store = new WindowsCredentialPasswordStore();
        var key = ConnectionPasswordKey.Create($"{Guid.NewGuid():N}.example", ConnectionAuthentication.SqlLogin, "alice");

        Assert.False(await store.SaveAsync(key, new string('x', WindowsCredentialPasswordStore.MaxBlobBytes / 2 + 1),
            "label", TestContext.Current.CancellationToken));
    }
}
