using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

/// <summary>QE-005 §7 Open Server in Object Explorer: locating the editor's database node.</summary>
public class ObjectExplorerSelectDatabaseTests
{
    private static List<DatabaseCatalogEntry> CreateCatalog() =>
    [
        new("master", 1, "ONLINE", false, "MULTI_USER"),
        new("tempdb", 2, "ONLINE", false, "MULTI_USER"),
        new("model", 3, "ONLINE", false, "MULTI_USER"),
        new("msdb", 4, "ONLINE", false, "MULTI_USER"),
        new("Sales", 5, "ONLINE", false, "MULTI_USER"),
        new("Sales_Snap", 6, "ONLINE", true, "MULTI_USER", SourceDatabaseId: 5)
    ];

    [Fact]
    public async Task QE005_9_AltF8_SelectsUserDatabaseNodeUnderExpandedDatabases()
    {
        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(new CatalogServerConnection(CreateCatalog()));
        model.SelectedNode = null;

        var selected = await model.SelectDatabaseAsync(root, "sales");

        Assert.NotNull(selected);
        Assert.Same(selected, model.SelectedNode);
        Assert.Equal(ObjectExplorerFolderKind.Database, selected.FolderKind);
        Assert.Equal("Sales", selected.DatabaseName);
        var databases = selected.Parent!;
        Assert.Equal(ObjectExplorerFolderKind.Databases, databases.FolderKind);
        Assert.True(root.IsExpanded);
        Assert.True(databases.IsExpanded);
        Assert.All(databases.Children.Where(child => child.FolderKind != ObjectExplorerFolderKind.Database),
            group => Assert.False(group.IsExpanded));
    }

    [Fact]
    public async Task QE005_9_AltF8_SelectsSystemDatabaseInsideSystemDatabasesFolder()
    {
        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(new CatalogServerConnection(CreateCatalog()));

        var selected = await model.SelectDatabaseAsync(root, "msdb");

        Assert.NotNull(selected);
        Assert.Same(selected, model.SelectedNode);
        Assert.Equal("msdb", selected.DatabaseName);
        Assert.Equal(ObjectExplorerFolderKind.SystemDatabases, selected.Parent!.FolderKind);
        Assert.True(selected.Parent.IsExpanded);
        Assert.False(selected.Parent.Parent!.Children
            .Single(child => child.FolderKind == ObjectExplorerFolderKind.DatabaseSnapshots).IsExpanded);
    }

    [Fact]
    public async Task QE005_9_AltF8_SelectsSnapshotInsideDatabaseSnapshotsFolder()
    {
        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(new CatalogServerConnection(CreateCatalog()));

        var selected = await model.SelectDatabaseAsync(root, "Sales_Snap");

        Assert.NotNull(selected);
        Assert.Equal(ObjectExplorerFolderKind.DatabaseSnapshots, selected.Parent!.FolderKind);
        Assert.True(selected.Parent.IsExpanded);
    }

    [Fact]
    public async Task QE005_9_AltF8_RefreshesLoadedDatabasesOnceWhenDatabaseIsMissing()
    {
        var catalog = CreateCatalog();
        var connection = new CatalogServerConnection(catalog);
        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(connection);
        await model.SelectDatabaseAsync(root, "Sales");

        catalog.Add(new("Created_Later", 7, "ONLINE", false, "MULTI_USER"));
        var selected = await model.SelectDatabaseAsync(root, "Created_Later");

        Assert.NotNull(selected);
        Assert.Equal("Created_Later", selected.DatabaseName);
        Assert.Same(selected, model.SelectedNode);
    }

    [Fact]
    public async Task QE005_9_AltF8_UnknownDatabaseSelectsDatabasesFolderWithoutRepeatedLoads()
    {
        var connection = new CatalogServerConnection(CreateCatalog());
        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(connection);

        var selected = await model.SelectDatabaseAsync(root, "Missing");

        Assert.NotNull(selected);
        Assert.Equal(ObjectExplorerFolderKind.Databases, selected.FolderKind);
        Assert.Same(selected, model.SelectedNode);
        // Databases, System Databases and Database Snapshots each load once; a fresh tree is not refreshed.
        Assert.Equal(3, connection.LoadCalls);
    }

    [Fact]
    public void QE005_9_FindServerRoot_MatchesServerAndLoginIgnoringCase()
    {
        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(new CatalogServerConnection(CreateCatalog()));

        Assert.Same(root, model.FindServerRoot("SRV01", "SA"));
        Assert.Null(model.FindServerRoot("srv01", "other"));
        Assert.Null(model.FindServerRoot("srv02", "sa"));
    }

    private sealed class CatalogServerConnection(List<DatabaseCatalogEntry> catalog) : IObjectExplorerConnection
    {
        public ServerFacts Facts { get; } = new("srv01", "16.0.4135", "sa");
        public ConnectionProfile Profile { get; } = new("srv01", "sa");
        public int LoadCalls { get; private set; }

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Facts);

        public Task LoadChildrenAsync(
            ObjectExplorerNode node,
            Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default)
        {
            LoadCalls++;
            IReadOnlyList<ObjectExplorerNodeDescriptor> children = node.FolderKind switch
            {
                ObjectExplorerFolderKind.Databases => ObjectExplorerDatabases.CreateDatabasesFolderChildren(catalog),
                ObjectExplorerFolderKind.SystemDatabases => ObjectExplorerDatabases.CreateSystemDatabaseNodes(catalog),
                ObjectExplorerFolderKind.DatabaseSnapshots => ObjectExplorerDatabases.CreateSnapshotNodes(catalog),
                _ => []
            };
            foreach (var child in children)
                onChild(child);
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
