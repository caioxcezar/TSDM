using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.IntegrationTests;

public class ObjectExplorerSessionTests
{
    private static async Task<ObjectExplorerSession> Open(int port, string? serverLabel = null)
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var profile = new ConnectionProfile(serverLabel ?? FormattableString.Invariant($"127.0.0.1,{port}"), "sa")
        {
            TrustServerCertificate = true
        };
        var connectProfile = profile with { Server = FormattableString.Invariant($"127.0.0.1,{port}") };
        return await ObjectExplorerSession.OpenAsync(
            profile,
            token => SqlConnections.OpenAsync(connectProfile, password!, token, pooled: true),
            token => SqlConnections.OpenAsync(connectProfile, password!, token, pooled: false),
            TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData(15417, 14)]
    [InlineData(15422, 16)]
    [InlineData(15425, 17)]
    public async Task OE001_3_SessionReadsServerFactsAndFormatsRootLabel(int port, int expectedMajorVersion)
    {
        await using var session = await Open(port);
        var expectedServer = FormattableString.Invariant($"127.0.0.1,{port}");
        Assert.Equal(expectedServer, session.Facts.Server);
        Assert.Equal("sa", session.Facts.Login);
        Assert.Equal("master", session.Facts.Database);
        Assert.Equal(expectedMajorVersion, session.Facts.EngineMajorVersion);
        Assert.StartsWith(FormattableString.Invariant($"{expectedMajorVersion}."), session.Facts.ProductVersion, StringComparison.Ordinal);
        Assert.Equal(
            FormattableString.Invariant($"{expectedServer} (SQL Server {session.Facts.ProductVersion} - sa)"),
            session.Facts.FormatRootLabel());

        var refreshed = await session.RefreshFactsAsync(TestContext.Current.CancellationToken);
        Assert.Equal(session.Facts.ProductVersion, refreshed.ProductVersion);
    }

    [Fact]
    public async Task OE001_4_TwoServerSessionsStayIndependentlyUsable()
    {
        await using var first = await Open(15417);
        await using var second = await Open(15422);

        Assert.Equal(14, first.Facts.EngineMajorVersion);
        Assert.Equal(16, second.Facts.EngineMajorVersion);

        await using var firstQuery = await first.OpenQuerySessionAsync(TestContext.Current.CancellationToken);
        await using var secondQuery = await second.OpenQuerySessionAsync(TestContext.Current.CancellationToken);

        Assert.Equal(14, firstQuery.EngineMajorVersion);
        Assert.Equal(16, secondQuery.EngineMajorVersion);

        var firstResult = await firstQuery.ExecuteAsync("SELECT 1;", _ => { }, TestContext.Current.CancellationToken);
        var secondResult = await secondQuery.ExecuteAsync("SELECT 2;", _ => { }, TestContext.Current.CancellationToken);
        Assert.Equal(BatchOutcome.Succeeded, firstResult.Outcome);
        Assert.Equal(BatchOutcome.Succeeded, secondResult.Outcome);
    }

    [Fact]
    public async Task OE001_9_DisconnectingObjectExplorerLeavesOpenQuerySessionsConnected()
    {
        var explorerSession = await Open(15417);
        await using var querySession = await explorerSession.OpenQuerySessionAsync(TestContext.Current.CancellationToken);

        await explorerSession.DisposeAsync();

        await Assert.ThrowsAsync<ObjectDisposedException>(() =>
            explorerSession.RefreshFactsAsync(TestContext.Current.CancellationToken));

        var result = await querySession.ExecuteAsync("SELECT @@SPID;", _ => { }, TestContext.Current.CancellationToken);
        Assert.Equal(BatchOutcome.Succeeded, result.Outcome);
    }
}
