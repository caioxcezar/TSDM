using Xunit;

namespace Tsdm.Data.Tests;

/// <summary>DLG-001 §10 (C-18): on Windows, integrated sign-in uses the signed-in account through SSPI.</summary>
public sealed class WindowsLogonTicketCacheTests
{
    [Fact]
    public void C18_PlatformChoosesWindowsLogonOnWindowsAndGssApiElsewhere()
    {
        Assert.Same(WindowsLogonTicketCache.Default, KerberosTicketCaches.Create(windows: true));
        Assert.Same(GssApiKerberosTicketCache.Default, KerberosTicketCaches.Create(windows: false));
        Assert.True(KerberosTicketCaches.Create(windows: true).UsesWindowsLogon);
        Assert.False(KerberosTicketCaches.Create(windows: false).UsesWindowsLogon);
        Assert.Equal(OperatingSystem.IsWindows(), KerberosTicketCaches.Default.UsesWindowsLogon);
    }

    [Theory]
    [InlineData("CONTOSO", "alice", "CONTOSO\\alice")]
    [InlineData("", "alice", "alice")]
    [InlineData(null, "alice", "alice")]
    public void C18_AccountNameIsDomainBackslashUser(string? domain, string user, string expected) =>
        Assert.Equal(expected, WindowsLogonTicketCache.AccountName(domain, user));

    [Fact]
    public async Task C18_WindowsLogonReportsTheSignedInAccountOnlyOnWindows()
    {
        var status = await WindowsLogonTicketCache.Default.ReadAsync(TestContext.Current.CancellationToken);

        if (OperatingSystem.IsWindows())
        {
            Assert.True(status.HasValidTicket);
            Assert.Equal(WindowsLogonTicketCache.AccountName(Environment.UserDomainName, Environment.UserName), status.Principal);
        }
        else
        {
            Assert.Same(KerberosTicketStatus.None, status);
        }
    }

    [Theory]
    [InlineData("No Kerberos credentials available")]
    [InlineData("Credentials have expired")]
    public void C18_WindowsLogonKeepsSqlClientsCredentialMessageInsteadOfTheKinitHint(string providerMessage)
    {
        var error = new InvalidOperationException(providerMessage);

        Assert.Equal(KerberosAuthenticationFailure.NoTicket,
            SqlConnections.ClassifyKerberosError(error, "sql01.contoso.test")?.Failure);
        Assert.Null(SqlConnections.ClassifyKerberosError(error, "sql01.contoso.test", windowsLogon: true));
    }

    [Fact]
    public void C18_WindowsLogonStillExplainsSpnFailures()
    {
        var error = new InvalidOperationException("Cannot generate SSPI context.");

        var classified = SqlConnections.ClassifyKerberosError(error, "sql01.contoso.test", windowsLogon: true);

        Assert.Equal(KerberosAuthenticationFailure.SpnLookup, classified?.Failure);
        Assert.Same(error, classified?.InnerException);
    }
}
