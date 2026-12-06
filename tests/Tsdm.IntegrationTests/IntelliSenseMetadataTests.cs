using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.IntegrationTests;

[Collection(nameof(DatabaseAccessScanCollection))]
public class IntelliSenseMetadataTests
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
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task QE004_13_MetadataLoadsOnSeparateBackgroundConnectionWhileMainSessionExecutes(int port)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var session = await Open(port);
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var tableName = $"TsdmIntellisense_{suffix}";
        var procName = $"usp_TsdmIntellisense_{suffix}";

        try
        {
            await session.ChangeDatabaseAsync("tempdb", ct);
            var setupBatches = BatchSplitter.Split($"""
                IF OBJECT_ID('dbo.[{tableName}]', 'U') IS NOT NULL DROP TABLE dbo.[{tableName}];
                CREATE TABLE dbo.[{tableName}] (
                    Id int NOT NULL,
                    Label nvarchar(50) NULL,
                    Amount decimal(10, 2) NOT NULL
                );
                GO
                IF OBJECT_ID('dbo.[{procName}]', 'P') IS NOT NULL DROP PROCEDURE dbo.[{procName}];
                GO
                CREATE PROCEDURE dbo.[{procName}]
                    @Id int,
                    @Label nvarchar(50) OUTPUT
                AS
                SELECT @Id;
                """);
            var setupResult = await BatchScriptRunner.RunAsync(session, setupBatches, _ => { }, cancellationToken: ct);
            Assert.Equal(BatchOutcome.Succeeded, setupResult.Outcome);

            var systemStore = new IntelliSenseSystemMetadataStore();
            await using var cache = new IntelliSenseMetadataCache(session.CreateMetadataSource(), systemStore);

            // Start a busy query on the main session and simultaneously load IntelliSense metadata
            // on its separate background connection.
            List<BatchEvent> mainEvents = [];
            var busyQuery = session.ExecuteAsync("WAITFOR DELAY '00:00:01'; SELECT 1;", mainEvents.Add, ct);

            cache.RequestDatabase("tempdb");
            await cache.WaitForIdleAsync(ct);

            var tempdb = cache.Snapshot.TryGetDatabase("tempdb");
            Assert.NotNull(tempdb);
            Assert.Contains("master", cache.Snapshot.Databases);
            Assert.Contains("tempdb", cache.Snapshot.Databases);

            var table = Assert.Single(tempdb.FindObjects(tableName, "dbo"));
            Assert.Equal(IntelliSenseObjectKind.UserTable, table.Kind);
            var columns = tempdb.GetColumns(tableName, "dbo");
            Assert.Equal(["Id", "Label", "Amount"], columns.Select(c => c.Name).ToArray());
            Assert.Equal(["int", "nvarchar(50)", "decimal(10, 2)"], columns.Select(c => c.FormatType()).ToArray());
            Assert.Equal([false, true, false], columns.Select(c => c.IsNullable).ToArray());

            var proc = Assert.Single(tempdb.FindObjects(procName, "dbo"));
            Assert.Equal(IntelliSenseObjectKind.StoredProcedure, proc.Kind);
            var parameters = tempdb.GetParameters(procName, "dbo");
            Assert.Equal(["@Id", "@Label"], parameters.Select(p => p.Name).ToArray());
            Assert.Equal(["int", "nvarchar(50)"], parameters.Select(p => p.FormatType()).ToArray());
            Assert.Equal([false, true], parameters.Select(p => p.IsOutput).ToArray());
            // sa's default schema resolves unqualified EXEC names after sys.
            Assert.Equal("dbo", tempdb.DefaultSchemaName);
            Assert.Same(proc, tempdb.FindProcedure(procName));

            // Shared system objects are present.
            Assert.Contains(tempdb.Objects, o => o.IsSystem &&
                string.Equals(o.SchemaName, "sys", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(o.Name, "objects", StringComparison.OrdinalIgnoreCase));

            // Main query finishes cleanly without interference from the background metadata load.
            var mainResult = await busyQuery;
            Assert.Equal(BatchOutcome.Succeeded, mainResult.Outcome);
            Assert.Equal("1", Assert.Single(Assert.Single(mainEvents.OfType<BatchEvent.Row>()).Cells));
        }
        finally
        {
            await session.ExecuteAsync($"""
                IF OBJECT_ID('dbo.[{procName}]', 'P') IS NOT NULL DROP PROCEDURE dbo.[{procName}];
                IF OBJECT_ID('dbo.[{tableName}]', 'U') IS NOT NULL DROP TABLE dbo.[{tableName}];
                """, _ => { }, CancellationToken.None);
        }
    }
}
