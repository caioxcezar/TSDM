using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class ObjectExplorerDatabaseAvailabilityTests
{
    [Fact]
    public void OE004_4_BuildTakeOfflineStatementQuotesIdentifiersAndOptionalRollbackImmediate()
    {
        Assert.Equal(
            "ALTER DATABASE [Sales] SET OFFLINE;",
            ObjectExplorerDatabaseAvailability.BuildTakeOfflineStatement("Sales", dropActiveConnections: false));

        Assert.Equal(
            "ALTER DATABASE [Sales] SET OFFLINE WITH ROLLBACK IMMEDIATE;",
            ObjectExplorerDatabaseAvailability.BuildTakeOfflineStatement("Sales", dropActiveConnections: true));

        Assert.Equal(
            "ALTER DATABASE [My]]Db] SET OFFLINE;",
            ObjectExplorerDatabaseAvailability.BuildTakeOfflineStatement("My]Db", dropActiveConnections: false));

        Assert.Equal(
            "ALTER DATABASE [My]]Db] SET OFFLINE WITH ROLLBACK IMMEDIATE;",
            ObjectExplorerDatabaseAvailability.BuildTakeOfflineStatement("My]Db", dropActiveConnections: true));

        Assert.Throws<ArgumentException>(() =>
            ObjectExplorerDatabaseAvailability.BuildTakeOfflineStatement(" ", dropActiveConnections: false));
    }

    [Fact]
    public void OE004_4_BuildBringOnlineStatementQuotesIdentifiers()
    {
        Assert.Equal(
            "ALTER DATABASE [Sales] SET ONLINE;",
            ObjectExplorerDatabaseAvailability.BuildBringOnlineStatement("Sales"));

        Assert.Equal(
            "ALTER DATABASE [My]]Db] SET ONLINE;",
            ObjectExplorerDatabaseAvailability.BuildBringOnlineStatement("My]Db"));

        Assert.Throws<ArgumentException>(() =>
            ObjectExplorerDatabaseAvailability.BuildBringOnlineStatement(""));
    }

    [Fact]
    public void OE004_4_CanTakeOfflineAndCanBringOnlineRespectNodeTypeAndState()
    {
        var model = new ObjectExplorerModel();
        var (server, _) = model.ConnectServer(new FakeAvailabilityConnection());
        var databases = server.Children[0];

        var online = CreateChild(model, databases, ObjectExplorerDatabases.CreateDatabaseNode(
            new DatabaseCatalogEntry("Sales", 5, "ONLINE", false, "MULTI_USER")));
        var readOnly = CreateChild(model, databases, ObjectExplorerDatabases.CreateDatabaseNode(
            new DatabaseCatalogEntry("Reporting", 6, "ONLINE", true, "MULTI_USER")));
        var offline = CreateChild(model, databases, ObjectExplorerDatabases.CreateDatabaseNode(
            new DatabaseCatalogEntry("Archive", 7, "OFFLINE", false, "MULTI_USER")));

        var sysFolder = CreateChild(model, databases, ObjectExplorerDatabases.CreateSystemDatabasesFolder());
        var master = CreateChild(model, sysFolder, ObjectExplorerDatabases.CreateDatabaseNode(
            new DatabaseCatalogEntry("master", 1, "ONLINE", false, "MULTI_USER")));

        var snapFolder = CreateChild(model, databases, ObjectExplorerDatabases.CreateDatabaseSnapshotsFolder());
        var snapshot = CreateChild(model, snapFolder, ObjectExplorerDatabases.CreateDatabaseNode(
            new DatabaseCatalogEntry("Sales_Snap", 8, "ONLINE", true, "MULTI_USER", SourceDatabaseId: 5)));

        Assert.True(ObjectExplorerDatabaseAvailability.CanTakeOffline(online));
        Assert.False(ObjectExplorerDatabaseAvailability.CanBringOnline(online));

        Assert.True(ObjectExplorerDatabaseAvailability.CanTakeOffline(readOnly));
        Assert.False(ObjectExplorerDatabaseAvailability.CanBringOnline(readOnly));

        Assert.False(ObjectExplorerDatabaseAvailability.CanTakeOffline(offline));
        Assert.True(ObjectExplorerDatabaseAvailability.CanBringOnline(offline));

        Assert.False(ObjectExplorerDatabaseAvailability.CanTakeOffline(master));
        Assert.False(ObjectExplorerDatabaseAvailability.CanBringOnline(master));

        Assert.False(ObjectExplorerDatabaseAvailability.CanTakeOffline(snapshot));
        Assert.False(ObjectExplorerDatabaseAvailability.CanBringOnline(snapshot));

        // Snapshot context menu disables both Take Offline and Bring Online.
        var snapshotTasks = ObjectExplorerContextMenuBuilder.Build(snapshot)
            .Single(i => i.Name == "ObjectExplorerTasks").Children!;
        Assert.False(snapshotTasks.Single(i => i.Name == "ObjectExplorerTakeOffline").IsEnabled);
        Assert.False(snapshotTasks.Single(i => i.Name == "ObjectExplorerBringOnline").IsEnabled);

        Assert.False(ObjectExplorerDatabaseAvailability.CanTakeOffline(server));
        Assert.False(ObjectExplorerDatabaseAvailability.CanBringOnline(server));
        Assert.False(ObjectExplorerDatabaseAvailability.CanTakeOffline(databases));
        Assert.False(ObjectExplorerDatabaseAvailability.CanBringOnline(databases));
        Assert.False(ObjectExplorerDatabaseAvailability.CanTakeOffline(null));
        Assert.False(ObjectExplorerDatabaseAvailability.CanBringOnline(null));
    }

    [Fact]
    public async Task OE004_4_ModelTakeOfflineAndBringOnlineRefreshDatabasesAndPreserveSelection()
    {
        var connection = new FakeAvailabilityConnection();
        var model = new ObjectExplorerModel();
        var (server, _) = model.ConnectServer(connection);
        var databases = server.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Databases);

        await model.ExpandNodeAsync(databases);
        var sales = databases.Children.Single(c => c.DatabaseName == "Sales");
        await model.ExpandNodeAsync(sales);
        Assert.True(sales.IsExpanded);
        Assert.NotEmpty(sales.Children);

        model.SelectedNode = sales;

        var token = TestContext.Current.CancellationToken;
        // Take Offline with DropActiveConnections = true.
        Assert.True(await model.TakeDatabaseOfflineAsync(sales, dropActiveConnections: true, token));
        Assert.Equal([("Sales", true)], connection.TakeOfflineCalls);

        var offlineSales = databases.Children.Single(c => c.DatabaseName == "Sales");
        Assert.Equal("Sales (Offline)", offlineSales.Text);
        Assert.Equal(ObjectExplorerNodeKind.OfflineDatabase, offlineSales.Kind);
        Assert.False(offlineSales.HasLazyChildren);
        Assert.False(offlineSales.ShowExpander);
        Assert.False(offlineSales.IsExpanded);
        Assert.Same(offlineSales, model.SelectedNode);

        // Repeated Take Offline on an already-offline node returns false and skips the server.
        Assert.False(await model.TakeDatabaseOfflineAsync(offlineSales, dropActiveConnections: false, token));
        Assert.Single(connection.TakeOfflineCalls);

        // Bring Online restores online state, expander, and selection.
        Assert.True(await model.BringDatabaseOnlineAsync(offlineSales, token));
        Assert.Equal(["Sales"], connection.BringOnlineCalls);

        var restoredSales = databases.Children.Single(c => c.DatabaseName == "Sales");
        Assert.Equal("Sales", restoredSales.Text);
        Assert.Equal(ObjectExplorerNodeKind.Database, restoredSales.Kind);
        Assert.True(restoredSales.HasLazyChildren);
        Assert.True(restoredSales.ShowExpander);
        Assert.Same(restoredSales, model.SelectedNode);

        // Repeated Bring Online on an online node returns false and skips the server.
        Assert.False(await model.BringDatabaseOnlineAsync(restoredSales, token));
        Assert.Single(connection.BringOnlineCalls);
    }

    [Fact]
    public async Task OE004_4_ServerFailureLeavesTreeNodeUnchanged()
    {
        var connection = new FakeAvailabilityConnection
        {
            FailTakeOffline = new InvalidOperationException("Database is in use.")
        };
        var model = new ObjectExplorerModel();
        var (server, _) = model.ConnectServer(connection);
        var databases = server.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Databases);

        await model.ExpandNodeAsync(databases);
        var sales = databases.Children.Single(c => c.DatabaseName == "Sales");
        model.SelectedNode = sales;

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            model.TakeDatabaseOfflineAsync(sales, dropActiveConnections: false, TestContext.Current.CancellationToken));
        Assert.Equal("Database is in use.", error.Message);

        Assert.Same(sales, model.SelectedNode);
        Assert.Equal(ObjectExplorerNodeKind.Database, sales.Kind);
        Assert.Equal("Sales", sales.Text);
    }

    private static ObjectExplorerNode CreateChild(
        ObjectExplorerModel model,
        ObjectExplorerNode parent,
        ObjectExplorerNodeDescriptor descriptor)
    {
        var child = new ObjectExplorerNode(
            owner: model,
            parent: parent,
            connection: null,
            kind: descriptor.Kind,
            folderKind: descriptor.FolderKind,
            nodeKey: descriptor.Key,
            text: descriptor.Text,
            labelKey: descriptor.LabelKey,
            hasLazyChildren: descriptor.HasLazyChildren,
            supportsFiltering: descriptor.SupportsFiltering,
            isExpanded: false,
            databaseName: descriptor.DatabaseName ?? parent.DatabaseName,
            schemaName: descriptor.SchemaName ?? parent.SchemaName,
            objectName: descriptor.ObjectName ?? parent.ObjectName,
            objectId: descriptor.ObjectId ?? parent.ObjectId);
        parent.Children.Add(child);
        return child;
    }

    private sealed class FakeAvailabilityConnection : IObjectExplorerConnection
    {
        private readonly Dictionary<string, string> _databaseStates = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Sales"] = "ONLINE",
            ["Archive"] = "OFFLINE"
        };

        public List<(string Database, bool DropActiveConnections)> TakeOfflineCalls { get; } = [];
        public List<string> BringOnlineCalls { get; } = [];
        public Exception? FailTakeOffline { get; set; }

        public ConnectionProfile Profile { get; } = new("srv01", "sa");
        public ServerFacts Facts { get; } = new("srv01", "16.0.4135", "sa");

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Facts);

        public Task LoadChildrenAsync(
            ObjectExplorerNode node,
            Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default)
        {
            if (node.FolderKind == ObjectExplorerFolderKind.Databases)
            {
                var entries = _databaseStates
                    .Select((kvp, index) => new DatabaseCatalogEntry(kvp.Key, 5 + index, kvp.Value, false, "MULTI_USER"));
                foreach (var child in ObjectExplorerDatabases.CreateDatabasesFolderChildren(entries))
                    onChild(child);
            }
            else if (node.FolderKind == ObjectExplorerFolderKind.Database && !string.IsNullOrEmpty(node.DatabaseName))
            {
                foreach (var folder in ObjectExplorerDatabases.CreateDatabaseChildFolders(node.DatabaseName))
                    onChild(folder);
            }

            return Task.CompletedTask;
        }

        public Task TakeDatabaseOfflineAsync(
            string databaseName,
            bool dropActiveConnections,
            CancellationToken cancellationToken = default)
        {
            if (FailTakeOffline != null)
                return Task.FromException(FailTakeOffline);

            TakeOfflineCalls.Add((databaseName, dropActiveConnections));
            _databaseStates[databaseName] = "OFFLINE";
            return Task.CompletedTask;
        }

        public Task BringDatabaseOnlineAsync(
            string databaseName,
            CancellationToken cancellationToken = default)
        {
            BringOnlineCalls.Add(databaseName);
            _databaseStates[databaseName] = "ONLINE";
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
