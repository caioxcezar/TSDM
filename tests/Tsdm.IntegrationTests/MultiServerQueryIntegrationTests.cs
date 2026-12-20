using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.IntegrationTests;

/// <summary>P2-004 §7.7 multi-server query against sql2017 and sql2022 (P-15, #169).</summary>
public class MultiServerQueryIntegrationTests
{
    private static async Task<IQuerySession> OpenAsync(int port, string password, CancellationToken token)
    {
        var profile = new ConnectionProfile(FormattableString.Invariant($"127.0.0.1,{port}"), "sa") { TrustServerCertificate = true };
        return await QuerySession.OpenAsync(profile.Server, ct => SqlConnections.OpenAsync(profile, password, ct), token, profile);
    }

    [Fact]
    public async Task P2004_7_7_BatchRunsOnEveryServerAndMergesRowsWithServerName()
    {
        var token = TestContext.Current.CancellationToken;
        var password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        await using var session = new MultiServerQuerySession("Fixtures",
        [
            new("2017", await OpenAsync(15417, password!, token)),
            new("2022", await OpenAsync(15422, password!, token))
        ]);
        var events = new List<BatchEvent>();

        var result = await session.ExecuteAsync(
            "SELECT CAST(SERVERPROPERTY('ProductMajorVersion') AS int) AS major; SELECT 1/0 AS boom;", events.Add, token);

        Assert.Equal(BatchOutcome.Failed, result.Outcome);
        var sets = events.OfType<BatchEvent.Columns>().ToList();
        Assert.Equal(["Server Name", "major"], sets[0].Items.Select(column => column.Name));
        Assert.Equal(["2017|14", "2022|16"],
            events.OfType<BatchEvent.Row>().Where(row => row.Set == 0).Select(row => string.Join('|', row.Cells)));
        Assert.Equal(2, events.OfType<BatchEvent.Diagnostic>().Count(message => message.Number == 8134));
        Assert.Contains(events.OfType<BatchEvent.Diagnostic>(), message => message.Text.StartsWith("2022: Divide by zero", StringComparison.Ordinal));
        Assert.Equal(new BatchEvent.BatchEnd(false), events[^1]);
    }
}
