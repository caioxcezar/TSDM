using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.IntegrationTests;

public class SelectTopRowsIntegrationTests
{
    private static async Task<ObjectExplorerSession> OpenExplorerAsync(int port)
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var profile = new ConnectionProfile(FormattableString.Invariant($"127.0.0.1,{port}"), "sa")
        {
            TrustServerCertificate = true
        };
        return await ObjectExplorerSession.OpenAsync(
            profile,
            token => SqlConnections.OpenAsync(profile, password!, token, pooled: true),
            token => SqlConnections.OpenAsync(profile, password!, token, pooled: false),
            TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task OE007_03_EditTopQueryReturnsOnlyConfiguredRowsFromSelectedObject(int port)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var explorer = await OpenExplorerAsync(port);
        await using var session = await explorer.OpenQuerySessionAsync("tempdb", ct);
        var tableName = $"tsdm_edit_{Guid.NewGuid():N}]rows";
        var table = ObjectExplorerCommands.EscapeBracketIdentifier(tableName);
        try
        {
            var seed = await session.ExecuteAsync($"""
                CREATE TABLE dbo.{table} (Id int NOT NULL PRIMARY KEY, Name nvarchar(20) NULL);
                WITH numbers AS (
                    SELECT 1 AS n
                    UNION ALL SELECT n + 1 FROM numbers WHERE n < 205
                )
                INSERT INTO dbo.{table} (Id) SELECT n FROM numbers OPTION (MAXRECURSION 0);
                """, _ => { }, ct);
            Assert.Equal(BatchOutcome.Succeeded, seed.Outcome);

            foreach (var (limit, expected) in new[] { (200, 200), (17, 17), (0, 205) })
            {
                var columns = new List<string>();
                int rows = 0;
                var result = await session.ExecuteAsync(ObjectExplorerCommands.BuildEditTopQuery("dbo", tableName, limit),
                    item =>
                    {
                        if (item is BatchEvent.Columns metadata)
                            columns.AddRange(metadata.Items.Select(column => column.Name));
                        else if (item is BatchEvent.Row)
                            rows++;
                    }, ct);
                Assert.Equal(BatchOutcome.Succeeded, result.Outcome);
                Assert.Equal(["Id", "Name"], columns);
                Assert.Equal(expected, rows);
            }
        }
        finally
        {
            await session.ExecuteAsync($"DROP TABLE IF EXISTS dbo.{table};", _ => { }, ct);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task OE007_01_02_SelectTopLoadsColumnsInOrdinalOrderAndExecutesWithTop1000AndZero(int port)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var explorerSession = await OpenExplorerAsync(port);
        var dbName = $"tsdm_oe007_{Guid.NewGuid():N}";

        await using (var setup = await explorerSession.OpenQuerySessionAsync("master", ct))
        {
            await setup.ExecuteAsync($"CREATE DATABASE [{dbName}];", _ => { }, ct);
        }

        try
        {
            await using (var seed = await explorerSession.OpenQuerySessionAsync(dbName, ct))
            {
                await seed.ExecuteAsync("""
                    CREATE TABLE dbo.Customers (
                        ZetaId int NOT NULL PRIMARY KEY,
                        AlphaName nvarchar(50) NOT NULL,
                        Location nvarchar(50) NULL,
                        Email nvarchar(100) NULL
                    );
                    INSERT INTO dbo.Customers (ZetaId, AlphaName, Location, Email)
                    VALUES (1, N'Orlando', N'Australia', NULL),
                           (2, N'Keith', N'India', N'keith0@example.com');
                    """, _ => { }, ct);
                await seed.ExecuteAsync("""
                    CREATE VIEW dbo.vCustomers AS
                    SELECT ZetaId, Email FROM dbo.Customers;
                    """, _ => { }, ct);
            }

            var model = new ObjectExplorerModel();
            var (serverRoot, _) = model.ConnectServer(explorerSession);
            var databases = serverRoot.Children[0];
            await model.RefreshNodeAsync(databases);
            var dbNode = Assert.Single(databases.Children, c => c.DatabaseName == dbName);
            await model.RefreshNodeAsync(dbNode);

            // Unexpanded table: LoadColumnNamesAsync returns columns in ordinal (column_id) order.
            var tables = Assert.Single(dbNode.Children, c => c.FolderKind == ObjectExplorerFolderKind.Tables);
            await model.RefreshNodeAsync(tables);
            var tableNode = Assert.Single(tables.Children, c => c.ObjectName == "Customers");
            Assert.False(tableNode.IsExpanded);

            var tableColumns = await explorerSession.LoadColumnNamesAsync(tableNode, ct);
            Assert.Equal(["ZetaId", "AlphaName", "Location", "Email"], tableColumns);

            // OE-007 #1: default 1000 script executes and returns all columns and rows.
            var top1000Sql = ObjectExplorerCommands.BuildSelectTopScript(
                tableNode.DatabaseName, tableNode.SchemaName, tableNode.ObjectName!, tableColumns, 1000);
            Assert.Contains("SELECT TOP (1000) [ZetaId]", top1000Sql, StringComparison.Ordinal);
            Assert.Contains($"FROM [{dbName}].[dbo].[Customers]", top1000Sql, StringComparison.Ordinal);

            await using var querySession = await explorerSession.OpenQuerySessionAsync(dbName, ct);
            var top1000Cols = new List<string>();
            var top1000Rows = new List<IReadOnlyList<string?>>();
            var top1000Result = await querySession.ExecuteAsync(top1000Sql, ev =>
            {
                if (ev is BatchEvent.Columns cols)
                    top1000Cols.AddRange(cols.Items.Select(c => c.Name));
                else if (ev is BatchEvent.Row row)
                    top1000Rows.Add(row.Cells);
            }, ct);
            Assert.Equal(BatchOutcome.Succeeded, top1000Result.Outcome);
            Assert.Equal(["ZetaId", "AlphaName", "Location", "Email"], top1000Cols);
            Assert.Equal(2, top1000Rows.Count);

            // OE-007 #2: option 0 omits TOP clause and executes cleanly.
            var allRowsSql = ObjectExplorerCommands.BuildSelectTopScript(
                tableNode.DatabaseName, tableNode.SchemaName, tableNode.ObjectName!, tableColumns, 0);
            Assert.DoesNotContain("TOP (", allRowsSql, StringComparison.Ordinal);

            var allRowsCount = 0;
            var allRowsResult = await querySession.ExecuteAsync(allRowsSql, ev =>
            {
                if (ev is BatchEvent.Row)
                    allRowsCount++;
            }, ct);
            Assert.Equal(BatchOutcome.Succeeded, allRowsResult.Outcome);
            Assert.Equal(2, allRowsCount);

            // Unexpanded view: LoadColumnNamesAsync returns view columns in ordinal order and executes cleanly.
            var views = Assert.Single(dbNode.Children, c => c.FolderKind == ObjectExplorerFolderKind.Views);
            await model.RefreshNodeAsync(views);
            var viewNode = Assert.Single(views.Children, c => c.ObjectName == "vCustomers");
            var viewColumns = await explorerSession.LoadColumnNamesAsync(viewNode, ct);
            Assert.Equal(["ZetaId", "Email"], viewColumns);

            var viewSql = ObjectExplorerCommands.BuildSelectTopScript(
                viewNode.DatabaseName, viewNode.SchemaName, viewNode.ObjectName!, viewColumns, 1000);
            var viewRows = 0;
            var viewResult = await querySession.ExecuteAsync(viewSql, ev =>
            {
                if (ev is BatchEvent.Row)
                    viewRows++;
            }, ct);
            Assert.Equal(BatchOutcome.Succeeded, viewResult.Outcome);
            Assert.Equal(2, viewRows);
        }
        finally
        {
            await using var cleanup = await explorerSession.OpenQuerySessionAsync("master", ct);
            SqlPools.ClearBeforeRollbackImmediate();
            await cleanup.ExecuteAsync($"""
                IF DB_ID(N'{dbName}') IS NOT NULL
                BEGIN
                    ALTER DATABASE [{dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                    DROP DATABASE [{dbName}];
                END
                """, _ => { }, ct);
        }
    }
}
