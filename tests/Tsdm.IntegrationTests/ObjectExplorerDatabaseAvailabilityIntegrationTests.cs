using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.IntegrationTests;

public class ObjectExplorerDatabaseAvailabilityIntegrationTests
{
    private static async Task<ObjectExplorerSession> OpenAsync(int port)
    {
        var password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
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
    public async Task OE004_4_TakeOfflineAndBringOnlineUpdateServerStateAndTreeAvailability(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var session = await OpenAsync(port);
        await using var admin = await session.OpenQuerySessionAsync(token);

        var suffix = Guid.NewGuid().ToString("N")[..10];
        var dbName = $"tsdm_avail_{suffix}";
        var modelGate = new object();
        var loadFailures = new List<Exception>();
        ObjectExplorerModel? model = null;

        try
        {
            await ExecuteOkAsync(admin, $"CREATE DATABASE [{dbName}];");
            await using (var setup = await session.OpenQuerySessionAsync(dbName, token))
                await ExecuteOkAsync(setup, "CREATE TABLE [dbo].[Items] ([Id] int NOT NULL);");

            model = new ObjectExplorerModel
            {
                Dispatch = action =>
                {
                    lock (modelGate)
                        action();
                }
            };
            model.LoadFailed += (_, error) => loadFailures.Add(error);

            var (root, _) = model.ConnectServer(session);
            var databases = root.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Databases);
            await model.ExpandNodeAsync(databases);

            var dbNode = databases.Children.Single(c => c.DatabaseName == dbName);
            await model.ExpandNodeAsync(dbNode);
            var tables = dbNode.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Tables);
            await model.ExpandNodeAsync(tables);
            Assert.Contains(tables.Children, c => c.ObjectName == "Items");

            // 1. Take Offline without WITH ROLLBACK IMMEDIATE (even after pooled metadata reads visited the DB).
            model.SelectedNode = dbNode;
            Assert.True(await model.TakeDatabaseOfflineAsync(dbNode, dropActiveConnections: false, token));

            Assert.Equal("OFFLINE", await ReadDatabaseStateAsync(admin, dbName, token));
            var offlineNode = databases.Children.Single(c => c.DatabaseName == dbName);
            Assert.Equal($"{dbName} (Offline)", offlineNode.Text);
            Assert.Equal(ObjectExplorerNodeKind.OfflineDatabase, offlineNode.Kind);
            Assert.False(offlineNode.HasLazyChildren);
            Assert.False(offlineNode.ShowExpander);
            Assert.False(offlineNode.IsExpanded);
            Assert.Same(offlineNode, model.SelectedNode);

            // 2. Bring Online restores ONLINE state and tree expandability.
            Assert.True(await model.BringDatabaseOnlineAsync(offlineNode, token));

            Assert.Equal("ONLINE", await ReadDatabaseStateAsync(admin, dbName, token));
            var onlineNode = databases.Children.Single(c => c.DatabaseName == dbName);
            Assert.Equal(dbName, onlineNode.Text);
            Assert.Equal(ObjectExplorerNodeKind.Database, onlineNode.Kind);
            Assert.True(onlineNode.HasLazyChildren);
            Assert.True(onlineNode.ShowExpander);
            Assert.Same(onlineNode, model.SelectedNode);

            await model.ExpandNodeAsync(onlineNode);
            var restoredTables = onlineNode.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Tables);
            await model.ExpandNodeAsync(restoredTables);
            Assert.Contains(restoredTables.Children, c => c.ObjectName == "Items");

            // 3. Take Offline with "Drop all active connections" (WITH ROLLBACK IMMEDIATE) succeeds while another session is active in the DB.
            await using (var activeQuery = await session.OpenQuerySessionAsync(dbName, token))
            {
                await ExecuteOkAsync(activeQuery, "SELECT 1;");
                model.SelectedNode = onlineNode;
                SqlPools.ClearBeforeRollbackImmediate();
                Assert.True(await model.TakeDatabaseOfflineAsync(onlineNode, dropActiveConnections: true, token));
            }

            Assert.Equal("OFFLINE", await ReadDatabaseStateAsync(admin, dbName, token));
            var offlineAgain = databases.Children.Single(c => c.DatabaseName == dbName);
            Assert.Equal($"{dbName} (Offline)", offlineAgain.Text);
            Assert.Equal(ObjectExplorerNodeKind.OfflineDatabase, offlineAgain.Kind);
            Assert.Same(offlineAgain, model.SelectedNode);

            // 4. Bring Online once more before cleanup.
            Assert.True(await model.BringDatabaseOnlineAsync(offlineAgain, token));
            Assert.Equal("ONLINE", await ReadDatabaseStateAsync(admin, dbName, token));
            var onlineAgain = databases.Children.Single(c => c.DatabaseName == dbName);
            Assert.Equal(dbName, onlineAgain.Text);
            Assert.Equal(ObjectExplorerNodeKind.Database, onlineAgain.Kind);
            Assert.Empty(loadFailures);
        }
        finally
        {
            if (model != null)
            {
                lock (modelGate)
                    model.StopAll();
            }

            await DropDatabaseQuietlyAsync(admin, dbName);
        }
    }

    private static async Task<string?> ReadDatabaseStateAsync(
        IQuerySession admin,
        string databaseName,
        CancellationToken cancellationToken)
    {
        string? state = null;
        var result = await admin.ExecuteAsync(
            $"SELECT state_desc FROM sys.databases WHERE name = N'{databaseName}';",
            ev =>
            {
                if (ev is BatchEvent.Row row && row.Cells.Count > 0)
                    state = row.Cells[0];
            },
            cancellationToken);
        Assert.Equal(BatchOutcome.Succeeded, result.Outcome);
        return state;
    }

    private static async Task ExecuteOkAsync(IQuerySession session, string sql)
    {
        var result = await session.ExecuteAsync(sql, _ => { }, TestContext.Current.CancellationToken);
        Assert.Equal(BatchOutcome.Succeeded, result.Outcome);
    }

    private static async Task DropDatabaseQuietlyAsync(IQuerySession admin, string databaseName)
    {
        await admin.ExecuteAsync("USE [master];", _ => { }, CancellationToken.None);
        SqlPools.ClearBeforeRollbackImmediate();
        await admin.ExecuteAsync(
            $"""
            IF DB_ID(N'{databaseName}') IS NOT NULL
            BEGIN
                IF EXISTS (SELECT 1 FROM sys.databases WHERE name = N'{databaseName}' AND state_desc = N'OFFLINE')
                    ALTER DATABASE [{databaseName}] SET ONLINE;
                ALTER DATABASE [{databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                DROP DATABASE [{databaseName}];
            END
            """,
            _ => { },
            CancellationToken.None);
    }
}
