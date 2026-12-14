using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.IntegrationTests;

/// <summary>S-23: query shortcuts against SQL Server (SH-007 §7 rule 4, §9, §11).</summary>
public class QueryShortcutTests
{
    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task SH007_05_SpHelpWithSelectedTableNameReturnsTheTableResultSets(int port)
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var ct = TestContext.Current.CancellationToken;
        var profile = new ConnectionProfile($"127.0.0.1,{port}", "sa") { TrustServerCertificate = true };
        await using var session = await QuerySession.OpenAsync("fixture",
            token => SqlConnections.OpenAsync(profile, password!, token), ct);
        var table = $"S23_Orders_{Guid.NewGuid():N}";
        var proc = $"S23_GetOrders_{Guid.NewGuid():N}";
        Assert.Equal(BatchOutcome.Succeeded, (await session.ExecuteAsync(
            $"USE tempdb; CREATE TABLE dbo.{table} (OrderId int NOT NULL PRIMARY KEY, Total money NULL);",
            _ => { }, ct)).Outcome);
        Assert.Equal(BatchOutcome.Succeeded, (await session.ExecuteAsync(
            $"CREATE PROCEDURE dbo.{proc} @OrderId int AS SELECT OrderId, Total FROM dbo.{table} WHERE OrderId = @OrderId;",
            _ => { }, ct)).Outcome);
        try
        {
            var shortcut = QueryShortcutCatalog.Slots.Single(slot => slot.Shortcut == "Alt+F1");
            var spHelp = QueryShortcutCatalog.GetProcedure(null, shortcut);
            var batch = QueryShortcutCatalog.BuildBatch(spHelp, table);
            Assert.Equal($"sp_help {table}", batch);

            var events = new List<BatchEvent>();
            var result = await session.ExecuteAsync(batch, events.Add, ct);

            Assert.Equal(BatchOutcome.Succeeded, result.Outcome);
            var sets = events.OfType<BatchEvent.Columns>().ToList();
            Assert.True(sets.Count >= 3, $"sp_help returned {sets.Count} result sets.");
            Assert.Equal("Name", sets[0].Items[0].Name);
            Assert.Contains(events.OfType<BatchEvent.Row>(),
                row => row.Set == sets[0].Set && row.Cells[0] == table);
            var columnSet = Assert.Single(sets, set => set.Items[0].Name == "Column_name").Set;
            Assert.Equal(["OrderId", "Total"],
                events.OfType<BatchEvent.Row>().Where(row => row.Set == columnSet).Select(row => row.Cells[0]));

            // Schema-qualified table and procedure names (bare and bracketed) must succeed without Msg 102.
            foreach (var selection in new[] { $"dbo.{table}", $"[dbo].[{table}]" })
            {
                var qualifiedBatch = QueryShortcutCatalog.BuildBatch(spHelp, selection);
                var qualifiedEvents = new List<BatchEvent>();
                var qualifiedResult = await session.ExecuteAsync(qualifiedBatch, qualifiedEvents.Add, ct);
                Assert.Equal(BatchOutcome.Succeeded, qualifiedResult.Outcome);
                var qualifiedSets = qualifiedEvents.OfType<BatchEvent.Columns>().ToList();
                Assert.Contains(qualifiedEvents.OfType<BatchEvent.Row>(),
                    row => row.Set == qualifiedSets[0].Set && row.Cells[0] == table);
            }

            foreach (var selection in new[] { $"dbo.{proc}", $"[dbo].[{proc}]" })
            {
                var procBatch = QueryShortcutCatalog.BuildBatch(spHelp, selection);
                var procEvents = new List<BatchEvent>();
                var procResult = await session.ExecuteAsync(procBatch, procEvents.Add, ct);
                Assert.Equal(BatchOutcome.Succeeded, procResult.Outcome);
                var procSets = procEvents.OfType<BatchEvent.Columns>().ToList();
                Assert.Contains(procEvents.OfType<BatchEvent.Row>(),
                    row => row.Set == procSets[0].Set && row.Cells[0] == proc);
                var paramSet = Assert.Single(procSets, set => set.Items[0].Name == "Parameter_name").Set;
                Assert.Equal(["@OrderId"],
                    procEvents.OfType<BatchEvent.Row>().Where(row => row.Set == paramSet).Select(row => row.Cells[0]));
            }
        }
        finally
        {
            await session.ExecuteAsync($"DROP PROCEDURE dbo.{proc}; DROP TABLE dbo.{table};", _ => { }, CancellationToken.None);
        }
    }
}
