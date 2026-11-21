using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class ObjectExplorerTablesAndViewsTests
{
    [Fact]
    public async Task OE002_8_SystemTablesAppearOnlyUnderSystemTables()
    {
        TableCatalogEntry[] tables =
        [
            new("dbo", "spt_monitor", 101, IsMsShipped: true),
            new("dbo", "MSreplication_options", 102, IsMsShipped: true),
            new("dbo", "SystemEdge", 103, IsMsShipped: true, IsEdge: true),
            new("dbo", "SystemFile", 104, IsMsShipped: true, IsFileTable: true),
            new("dbo", "SystemExternal", 105, IsMsShipped: true, IsExternal: true),
            new("dbo", "Customer", 201, IsMsShipped: false),
            new("Sales", "Order", 202, IsMsShipped: false)
        ];

        var connection = new TablesAndViewsConnection(new ServerFacts("srv01", "16.0.4135", "sa"), tables, []);
        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(connection);

        var sales = await ExpandToDatabaseAsync(model, root);
        var tablesFolder = sales.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Tables);
        await model.ExpandNodeAsync(tablesFolder);

        var directTableNames = tablesFolder.Children.Skip(4).Select(child => child.Text).ToArray();
        Assert.Equal(["dbo.Customer", "Sales.Order"], directTableNames);
        Assert.DoesNotContain(directTableNames, name => name.Contains("spt_monitor", StringComparison.Ordinal));
        Assert.DoesNotContain(directTableNames, name => name.Contains("MSreplication_options", StringComparison.Ordinal));
        Assert.DoesNotContain(directTableNames, name => name.Contains("System", StringComparison.Ordinal));

        var systemTables = tablesFolder.Children[0];
        var fileTables = tablesFolder.Children[1];
        var externalTables = tablesFolder.Children[2];
        var graphTables = tablesFolder.Children[3];

        await model.ExpandNodeAsync(systemTables);
        Assert.Equal(
            ["dbo.MSreplication_options", "dbo.spt_monitor", "dbo.SystemEdge", "dbo.SystemExternal", "dbo.SystemFile"],
            systemTables.Children.Select(child => child.Text));
        Assert.All(systemTables.Children, child => Assert.Equal(ObjectExplorerNodeKind.SystemTable, child.Kind));

        await model.ExpandNodeAsync(fileTables);
        Assert.Empty(fileTables.Children);
        await model.ExpandNodeAsync(externalTables);
        Assert.Empty(externalTables.Children);
        await model.ExpandNodeAsync(graphTables);
        Assert.Empty(graphTables.Children);
    }

    [Fact]
    public async Task OE002_12_TablesShowsSystemFileExternalGraphSubfoldersBeforeUserTables()
    {
        TableCatalogEntry[] tables =
        [
            new("dbo", "sysdiagrams", 100, IsMsShipped: true),
            new("dbo", "Documents", 101, IsMsShipped: false, IsFileTable: true),
            new("ext", "RemoteSales", 102, IsMsShipped: false, IsExternal: true),
            new("graph", "Person", 103, IsMsShipped: false, IsNode: true),
            new("graph", "Follows", 104, IsMsShipped: false, IsEdge: true),
            new("Sales", "Zeta", 201, IsMsShipped: false),
            new("dbo", "alpha", 202, IsMsShipped: false),
            new("dbo", "PriceHistory", 203, IsMsShipped: false, TemporalType: TableCatalogEntry.SystemVersionedTemporalType),
            new("Analytics", "Metrics", 204, IsMsShipped: false)
        ];

        var connection = new TablesAndViewsConnection(new ServerFacts("srv01", "16.0.4135", "sa"), tables, []);
        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(connection);

        var sales = await ExpandToDatabaseAsync(model, root);
        var tablesFolder = sales.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Tables);
        await model.ExpandNodeAsync(tablesFolder);

        Assert.Equal(
            [
                "System Tables",
                "FileTables",
                "External Tables",
                "Graph Tables",
                "Analytics.Metrics",
                "dbo.alpha",
                "dbo.PriceHistory",
                "Sales.Zeta"
            ],
            tablesFolder.Children.Select(child => child.Text));

        Assert.Equal(
            [
                ObjectExplorerFolderKind.SystemTables,
                ObjectExplorerFolderKind.FileTables,
                ObjectExplorerFolderKind.ExternalTables,
                ObjectExplorerFolderKind.GraphTables
            ],
            tablesFolder.Children.Take(4).Select(child => child.FolderKind));

        // OE-005 §5: System Tables supports filtering; FileTables/External/Graph do not.
        Assert.Equal([true, false, false, false],
            tablesFolder.Children.Take(4).Select(child => child.SupportsFiltering));

        // Icon mapping for regular vs system-versioned temporal user tables.
        Assert.Equal(ObjectExplorerNodeKind.Table, tablesFolder.Children[4].Kind);
        Assert.Equal(ObjectExplorerNodeKind.Table, tablesFolder.Children[5].Kind);
        Assert.Equal(ObjectExplorerNodeKind.TemporalTable, tablesFolder.Children[6].Kind);
        Assert.Equal(ObjectExplorerNodeKind.Table, tablesFolder.Children[7].Kind);

        // Special tables appear only in their designated subfolders.
        await model.ExpandNodeAsync(tablesFolder.Children[1]);
        var fileTable = Assert.Single(tablesFolder.Children[1].Children);
        Assert.Equal("dbo.Documents", fileTable.Text);
        Assert.Equal(ObjectExplorerNodeKind.FileTable, fileTable.Kind);

        await model.ExpandNodeAsync(tablesFolder.Children[2]);
        var externalTable = Assert.Single(tablesFolder.Children[2].Children);
        Assert.Equal("ext.RemoteSales", externalTable.Text);
        Assert.Equal(ObjectExplorerNodeKind.ExternalTable, externalTable.Kind);

        await model.ExpandNodeAsync(tablesFolder.Children[3]);
        Assert.Equal(["graph.Follows", "graph.Person"],
            tablesFolder.Children[3].Children.Select(child => child.Text));
        Assert.All(tablesFolder.Children[3].Children, child =>
            Assert.Equal(ObjectExplorerNodeKind.GraphTable, child.Kind));
    }

    [Fact]
    public async Task OE002_ViewsShowsSystemViewsFirstThenUserViewsAndSeparatesSystemViews()
    {
        ViewCatalogEntry[] views =
        [
            new("sys", "tables", 1, IsMsShipped: true),
            new("INFORMATION_SCHEMA", "TABLES", 2, IsMsShipped: true),
            new("dbo", "spt_values", 3, IsMsShipped: true),
            new("Sales", "vOrders", 10, IsMsShipped: false),
            new("dbo", "vCustomer", 11, IsMsShipped: false),
            new("Analytics", "vDaily", 12, IsMsShipped: false)
        ];

        var connection = new TablesAndViewsConnection(new ServerFacts("srv01", "16.0.4135", "sa"), [], views);
        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(connection);

        var sales = await ExpandToDatabaseAsync(model, root);
        var viewsFolder = sales.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Views);
        await model.ExpandNodeAsync(viewsFolder);

        Assert.Equal(
            ["System Views", "Analytics.vDaily", "dbo.vCustomer", "Sales.vOrders"],
            viewsFolder.Children.Select(child => child.Text));

        var systemViewsFolder = viewsFolder.Children[0];
        Assert.Equal(ObjectExplorerFolderKind.SystemViews, systemViewsFolder.FolderKind);
        Assert.True(systemViewsFolder.SupportsFiltering);

        Assert.All(viewsFolder.Children.Skip(1), child =>
        {
            Assert.Equal(ObjectExplorerNodeKind.View, child.Kind);
            Assert.Equal(ObjectExplorerFolderKind.View, child.FolderKind);
            Assert.True(child.ShowExpander);
            Assert.False(child.SupportsFiltering);
        });

        await model.ExpandNodeAsync(systemViewsFolder);
        Assert.Equal(
            ["dbo.spt_values", "INFORMATION_SCHEMA.TABLES", "sys.tables"],
            systemViewsFolder.Children.Select(child => child.Text));
        Assert.All(systemViewsFolder.Children, child =>
            Assert.Equal(ObjectExplorerNodeKind.View, child.Kind));
    }

    [Fact]
    public async Task OE002_TableAndViewChildFoldersFollowHierarchyOrderAndPropagateMetadata()
    {
        TableCatalogEntry[] tables = [new("Sales", "Customer", 42, IsMsShipped: false)];
        ViewCatalogEntry[] views = [new("Sales", "vCustomerOrders", 99, IsMsShipped: false)];

        var connection = new TablesAndViewsConnection(new ServerFacts("srv01", "16.0.4135", "sa"), tables, views);
        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(connection);

        var sales = await ExpandToDatabaseAsync(model, root);
        var tablesFolder = sales.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Tables);
        await model.ExpandNodeAsync(tablesFolder);
        var tableNode = tablesFolder.Children.Single(child => child.Text == "Sales.Customer");
        await model.ExpandNodeAsync(tableNode);

        Assert.Equal(
            ["Columns", "Keys", "Constraints", "Triggers", "Indexes", "Statistics"],
            tableNode.Children.Select(child => child.Text));
        Assert.All(tableNode.Children, child =>
        {
            Assert.Equal("Sales", child.DatabaseName);
            Assert.Equal("Sales", child.SchemaName);
            Assert.Equal("Customer", child.ObjectName);
            Assert.Equal(42, child.ObjectId);
            Assert.True(child.ShowExpander);
        });

        var viewsFolder = sales.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Views);
        await model.ExpandNodeAsync(viewsFolder);
        var viewNode = viewsFolder.Children.Single(child => child.Text == "Sales.vCustomerOrders");
        await model.ExpandNodeAsync(viewNode);

        Assert.Equal(
            ["Columns", "Triggers", "Indexes", "Statistics"],
            viewNode.Children.Select(child => child.Text));
        Assert.All(viewNode.Children, child =>
        {
            Assert.Equal("Sales", child.DatabaseName);
            Assert.Equal("Sales", child.SchemaName);
            Assert.Equal("vCustomerOrders", child.ObjectName);
            Assert.Equal(99, child.ObjectId);
            Assert.True(child.ShowExpander);
        });
    }

    [Fact]
    public async Task OE002_ApplyLocalizationUpdatesTablesAndViewsSubfoldersAndChildFolders()
    {
        TableCatalogEntry[] tables = [new("dbo", "Customer", 10, IsMsShipped: false)];
        ViewCatalogEntry[] views = [new("dbo", "vCustomer", 20, IsMsShipped: false)];

        var connection = new TablesAndViewsConnection(new ServerFacts("srv01", "16.0.4135", "sa"), tables, views);
        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(connection);

        var sales = await ExpandToDatabaseAsync(model, root);
        var tablesFolder = sales.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Tables);
        var viewsFolder = sales.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Views);
        await model.ExpandNodeAsync(tablesFolder);
        await model.ExpandNodeAsync(viewsFolder);
        var customer = tablesFolder.Children.Single(child => child.Text == "dbo.Customer");
        await model.ExpandNodeAsync(customer);

        model.ApplyLocalization(key => key switch
        {
            "ObjectExplorerSystemTables" => "Tabelas do Sistema",
            "ObjectExplorerFileTables" => "Tabelas de Arquivo",
            "ObjectExplorerExternalTables" => "Tabelas Externas",
            "ObjectExplorerGraphTables" => "Tabelas de Grafo",
            "ObjectExplorerSystemViews" => "Exibicoes do Sistema",
            "ObjectExplorerColumns" => "Colunas",
            "ObjectExplorerKeys" => "Chaves",
            "ObjectExplorerConstraints" => "Restricoes",
            "ObjectExplorerTriggers" => "Gatilhos",
            "ObjectExplorerIndexes" => "Indices",
            "ObjectExplorerStatistics" => "Estatisticas",
            _ => key
        }, ServerFacts.DefaultRootFormat);

        Assert.Equal(
            ["Tabelas do Sistema", "Tabelas de Arquivo", "Tabelas Externas", "Tabelas de Grafo", "dbo.Customer"],
            tablesFolder.Children.Select(child => child.Text));
        Assert.Equal(
            ["Exibicoes do Sistema", "dbo.vCustomer"],
            viewsFolder.Children.Select(child => child.Text));
        Assert.Equal(
            ["Colunas", "Chaves", "Restricoes", "Gatilhos", "Indices", "Estatisticas"],
            customer.Children.Select(child => child.Text));
    }

    private static async Task<ObjectExplorerNode> ExpandToDatabaseAsync(ObjectExplorerModel model, ObjectExplorerNode root)
    {
        var databases = root.Children[0];
        await model.ExpandNodeAsync(databases);
        var sales = databases.Children.Single(child => child.DatabaseName == "Sales");
        await model.ExpandNodeAsync(sales);
        return sales;
    }

    private sealed class TablesAndViewsConnection(
        ServerFacts facts,
        TableCatalogEntry[] tables,
        ViewCatalogEntry[] views) : IObjectExplorerConnection
    {
        private static readonly DatabaseCatalogEntry[] Databases =
        [
            new("Sales", 5, "ONLINE", false, "MULTI_USER")
        ];

        public ConnectionProfile Profile { get; } = new(facts.Server, facts.Login);
        public ServerFacts Facts { get; } = facts;

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Facts);

        public Task LoadChildrenAsync(
            ObjectExplorerNode node,
            Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default)
        {
            var db = node.DatabaseName ?? "Sales";
            IReadOnlyList<ObjectExplorerNodeDescriptor> children = node.FolderKind switch
            {
                ObjectExplorerFolderKind.Databases => ObjectExplorerDatabases.CreateDatabasesFolderChildren(Databases),
                ObjectExplorerFolderKind.Database => ObjectExplorerDatabases.CreateDatabaseChildFolders(db),
                ObjectExplorerFolderKind.Tables => ObjectExplorerTablesAndViews.CreateTablesFolderChildren(db, tables),
                ObjectExplorerFolderKind.SystemTables => ObjectExplorerTablesAndViews.CreateSystemTableNodes(db, tables),
                ObjectExplorerFolderKind.FileTables => ObjectExplorerTablesAndViews.CreateFileTableNodes(db, tables),
                ObjectExplorerFolderKind.ExternalTables => ObjectExplorerTablesAndViews.CreateExternalTableNodes(db, tables),
                ObjectExplorerFolderKind.GraphTables => ObjectExplorerTablesAndViews.CreateGraphTableNodes(db, tables),
                ObjectExplorerFolderKind.Views => ObjectExplorerTablesAndViews.CreateViewsFolderChildren(db, views),
                ObjectExplorerFolderKind.SystemViews => ObjectExplorerTablesAndViews.CreateSystemViewNodes(db, views),
                ObjectExplorerFolderKind.Table => ObjectExplorerTablesAndViews.CreateTableChildFolders(db, node.SchemaName, node.ObjectName, node.ObjectId),
                ObjectExplorerFolderKind.View => ObjectExplorerTablesAndViews.CreateViewChildFolders(db, node.SchemaName, node.ObjectName, node.ObjectId),
                _ => []
            };

            foreach (var child in children)
                onChild(child);
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
