using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.IntegrationTests;

public class QuerySessionTests
{
    private static async Task<QuerySession> Open(int port)
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var profile = new ConnectionProfile($"127.0.0.1,{port}", "sa") { TrustServerCertificate = true };
        return await QuerySession.OpenAsync("fixture", token => SqlConnections.OpenAsync(profile, password!, token),
            TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData(15417, 14)]
    [InlineData(15422, 16)]
    [InlineData(15425, 17)]
    public async Task QE001_SessionReportsTitleFactsAndTracksUseDatabase(int port, int expectedMajorVersion)
    {
        await using var session = await Open(port);
        Assert.Equal("fixture", session.Server);
        Assert.Equal("sa", session.Login);
        Assert.Equal("master", session.Database);
        Assert.InRange(session.Spid, 1, short.MaxValue);
        Assert.Equal(expectedMajorVersion, session.EngineMajorVersion);

        var result = await session.ExecuteAsync("USE tempdb;", _ => { }, TestContext.Current.CancellationToken);
        Assert.Equal(BatchOutcome.Succeeded, result.Outcome);
        Assert.Equal("tempdb", session.Database);

        await using var sibling = await session.OpenSiblingAsync(TestContext.Current.CancellationToken);
        Assert.Equal("fixture", sibling.Server);
        Assert.Equal("sa", sibling.Login);
        Assert.NotEqual(session.Spid, sibling.Spid);
    }
}
