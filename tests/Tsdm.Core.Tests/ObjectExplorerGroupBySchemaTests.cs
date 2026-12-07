using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

/// <summary>O-45: Group by schema toggle (OE-001 control 7, OE-002 §7.5).</summary>
public class ObjectExplorerGroupBySchemaTests
{
    [Fact]
    public async Task OE002_15_GroupBySchemaOn_TablesShowsOneFolderPerSchemaAndNamesWithoutPrefix()
    {
        var model = new ObjectExplorerModel { GroupBySchema = true };
        var (root, _) = model.ConnectServer(new MultiSchemaConnection());
        var tables = await ExpandToFolderAsync(model, root, ObjectExplorerFolderKind.Tables);

        // System/special subfolders stay first and flat; user tables move under schema folders A–Z.
        Assert.Equal(
            ["System Tables", "FileTables", "External Tables", "Graph Tables", "dbo", "HR", "Sales"],
            tables.Children.Select(child => child.Text));

        var schemaFolders = tables.Children.Where(child => child.FolderKind == ObjectExplorerFolderKind.SchemaGroup).ToArray();
        Assert.All(schemaFolders, folder => Assert.Equal(ObjectExplorerNodeKind.Folder, folder.Kind));

        var dbo = schemaFolders.Single(folder => folder.Text == "dbo");
        Assert.Equal(["Orders", "Products"], dbo.Children.Select(child => child.Text));
        var sales = schemaFolders.Single(folder => folder.Text == "Sales");
        var customer = Assert.Single(sales.Children);
        Assert.Equal("Customer", customer.Text);
        Assert.Equal(ObjectExplorerFolderKind.Table, customer.FolderKind);
        Assert.Equal("Sales", customer.SchemaName);
        Assert.Equal("Customer", customer.ObjectName);
        Assert.Equal("Shop", customer.DatabaseName);
        Assert.Equal(103, customer.ObjectId);

        // Table children still load under a grouped table.
        await model.ExpandNodeAsync(sales);
        await model.ExpandNodeAsync(customer);
        Assert.Contains(customer.Children, child => child.FolderKind == ObjectExplorerFolderKind.Columns);

        // System tables keep their schema-qualified flat list.
        var systemTables = tables.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.SystemTables);
        await model.ExpandNodeAsync(systemTables);
        Assert.Equal(["sys.spt_monitor"], systemTables.Children.Select(child => child.Text));
    }

    [Fact]
    public async Task OE002_15_GroupBySchemaOff_TablesKeepSchemaQualifiedNames()
    {
        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(new MultiSchemaConnection());
        var tables = await ExpandToFolderAsync(model, root, ObjectExplorerFolderKind.Tables);

        Assert.DoesNotContain(tables.Children, child => child.FolderKind == ObjectExplorerFolderKind.SchemaGroup);
        Assert.Contains(tables.Children, child => child.Text == "Sales.Customer");
        Assert.Contains(tables.Children, child => child.Text == "dbo.Orders");
    }

    [Fact]
    public async Task OE002_7_5_GroupBySchema_GroupsViewsSynonymsProceduresAndFunctions()
    {
        var model = new ObjectExplorerModel { GroupBySchema = true };
        var (root, _) = model.ConnectServer(new MultiSchemaConnection());

        var views = await ExpandToFolderAsync(model, root, ObjectExplorerFolderKind.Views);
        Assert.Equal(["System Views", "HR"], views.Children.Select(child => child.Text));
        Assert.Equal(["Staff"], views.Children[1].Children.Select(child => child.Text));

        var synonyms = await ExpandToFolderAsync(model, root, ObjectExplorerFolderKind.Synonyms);
        Assert.Equal(["Sales"], synonyms.Children.Select(child => child.Text));
        Assert.Equal(["Buyer"], synonyms.Children[0].Children.Select(child => child.Text));

        var procedures = await ExpandToFolderAsync(model, root, ObjectExplorerFolderKind.StoredProcedures);
        Assert.Equal(["System Stored Procedures", "dbo", "Sales"], procedures.Children.Select(child => child.Text));

        var scalar = await ExpandToFolderAsync(model, root, ObjectExplorerFolderKind.ScalarValuedFunctions);
        var scalarSchema = Assert.Single(scalar.Children);
        Assert.Equal("dbo", scalarSchema.Text);
        Assert.Equal(["TaxRate"], scalarSchema.Children.Select(child => child.Text));
    }

    [Fact]
    public async Task OE001_7_ToggleOn_RegroupsExpandedFolderAndResetsCollapsedFolders()
    {
        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(new MultiSchemaConnection());
        var tables = await ExpandToFolderAsync(model, root, ObjectExplorerFolderKind.Tables);
        var views = await ExpandToFolderAsync(model, root, ObjectExplorerFolderKind.Views);
        views.IsExpanded = false;
        Assert.Contains(tables.Children, child => child.Text == "dbo.Orders");

        await model.SetGroupBySchemaAsync(true);

        Assert.True(model.GroupBySchema);
        Assert.True(tables.IsExpanded);
        Assert.Contains(tables.Children, child => child.FolderKind == ObjectExplorerFolderKind.SchemaGroup && child.Text == "dbo");
        Assert.DoesNotContain(tables.Children, child => child.Text == "dbo.Orders");

        // The collapsed Views folder reloads grouped on next expand.
        Assert.Empty(views.Children);
        await model.ExpandNodeAsync(views);
        Assert.Contains(views.Children, child => child.FolderKind == ObjectExplorerFolderKind.SchemaGroup && child.Text == "HR");

        await model.SetGroupBySchemaAsync(false);
        Assert.Contains(tables.Children, child => child.Text == "dbo.Orders");
        Assert.DoesNotContain(tables.Children, child => child.FolderKind == ObjectExplorerFolderKind.SchemaGroup);
    }

    [Fact]
    public async Task OE001_7_ToggleOff_SelectionInsideCollapsedFolderMovesToFolder()
    {
        var model = new ObjectExplorerModel { GroupBySchema = true };
        var (root, _) = model.ConnectServer(new MultiSchemaConnection());
        var tables = await ExpandToFolderAsync(model, root, ObjectExplorerFolderKind.Tables);
        var dbo = tables.Children.Single(child => child.Text == "dbo");
        await model.ExpandNodeAsync(dbo);
        model.SelectedNode = dbo.Children[0];
        tables.IsExpanded = false;

        await model.SetGroupBySchemaAsync(false);

        Assert.Same(tables, model.SelectedNode);
        Assert.Empty(tables.Children);
    }

    [Fact]
    public async Task OE002_7_5_RefreshOnSchemaFolder_ReloadsGroupedFolderAndKeepsSchemaExpanded()
    {
        var connection = new MultiSchemaConnection();
        var model = new ObjectExplorerModel { GroupBySchema = true };
        var (root, _) = model.ConnectServer(connection);
        var tables = await ExpandToFolderAsync(model, root, ObjectExplorerFolderKind.Tables);
        var dbo = tables.Children.Single(child => child.Text == "dbo");
        await model.ExpandNodeAsync(dbo);
        model.SelectedNode = dbo;

        connection.ExtraTables.Add(new TableCatalogEntry("dbo", "Invoices", 150, IsMsShipped: false));
        await model.RefreshNodeAsync(dbo);

        var refreshedDbo = tables.Children.Single(child => child.Text == "dbo");
        Assert.True(refreshedDbo.IsExpanded);
        Assert.Same(refreshedDbo, model.SelectedNode);
        Assert.Equal(["Invoices", "Orders", "Products"], refreshedDbo.Children.Select(child => child.Text));
        Assert.Contains(
            ObjectExplorerContextMenuBuilder.Build(refreshedDbo),
            item => item.CommandName == "RefreshObjectExplorer");
    }

    [Fact]
    public void OE001_7_CanGroupBySchema_RequiresConnectedServer()
    {
        var model = new ObjectExplorerModel();
        Assert.False(model.CanGroupBySchema);

        var changed = new List<string?>();
        model.PropertyChanged += (_, args) => changed.Add(args.PropertyName);
        model.ConnectServer(new MultiSchemaConnection());

        Assert.True(model.CanGroupBySchema);
        Assert.Contains(nameof(ObjectExplorerModel.CanGroupBySchema), changed);
    }

    [Fact]
    public async Task OE001_7_GroupBySchema_OverflowCountsGroupedObjects()
    {
        var model = new ObjectExplorerModel { GroupBySchema = true, MaxChildrenPerFolder = 6 };
        var (root, _) = model.ConnectServer(new MultiSchemaConnection());
        var tables = await ExpandToFolderAsync(model, root, ObjectExplorerFolderKind.Tables);

        // Four system folders plus two tables reach the cap; the third table yields the overflow node.
        Assert.Equal("__more_items__", tables.Children[^1].NodeKey);
        Assert.Equal(2, tables.Children
            .Where(child => child.FolderKind == ObjectExplorerFolderKind.SchemaGroup)
            .Sum(child => child.Children.Count));
    }

    private static async Task<ObjectExplorerNode> ExpandToFolderAsync(
        ObjectExplorerModel model,
        ObjectExplorerNode root,
        ObjectExplorerFolderKind target)
    {
        var databases = root.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Databases);
        await model.ExpandNodeAsync(databases);
        var database = databases.Children.Single(child => child.DatabaseName == "Shop");
        await model.ExpandNodeAsync(database);

        var node = FindLoaded(database, target);
        if (node == null)
        {
            var programmability = database.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Programmability);
            await model.ExpandNodeAsync(programmability);
            node = FindLoaded(programmability, target);
            if (node == null)
            {
                var functions = programmability.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Functions);
                await model.ExpandNodeAsync(functions);
                node = FindLoaded(functions, target);
            }
        }

        Assert.NotNull(node);
        await model.ExpandNodeAsync(node);
        return node;
    }

    private static ObjectExplorerNode? FindLoaded(ObjectExplorerNode parent, ObjectExplorerFolderKind kind) =>
        parent.Children.FirstOrDefault(child => child.FolderKind == kind);

    private sealed class MultiSchemaConnection : IObjectExplorerConnection
    {
        private static readonly DatabaseCatalogEntry[] Databases =
        [
            new("master", 1, "ONLINE", false, "MULTI_USER"),
            new("Shop", 5, "ONLINE", false, "MULTI_USER")
        ];

        private static readonly TableCatalogEntry[] Tables =
        [
            new("Sales", "Customer", 103, IsMsShipped: false),
            new("dbo", "Products", 102, IsMsShipped: false),
            new("HR", "Employee", 104, IsMsShipped: false),
            new("dbo", "Orders", 101, IsMsShipped: false),
            new("sys", "spt_monitor", 105, IsMsShipped: true)
        ];

        private static readonly ViewCatalogEntry[] Views =
        [
            new("HR", "Staff", 201, IsMsShipped: false),
            new("sys", "tables", 202, IsMsShipped: true)
        ];

        private static readonly StoredProcedureCatalogEntry[] Procedures =
        [
            new("Sales", "GetCustomers", 301, IsMsShipped: false),
            new("dbo", "GetOrders", 302, IsMsShipped: false),
            new("sys", "sp_who", 303, IsMsShipped: true)
        ];

        private static readonly FunctionCatalogEntry[] Functions =
        [
            new("dbo", "TaxRate", 401, "FN")
        ];

        public List<TableCatalogEntry> ExtraTables { get; } = [];

        public ConnectionProfile Profile { get; } = new("srv01", "sa");

        public ServerFacts Facts { get; } = new("srv01", "16.0.4135.4", "sa");

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Facts);

        public Task LoadChildrenAsync(
            ObjectExplorerNode node,
            Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default)
        {
            var db = node.DatabaseName ?? string.Empty;
            IReadOnlyList<ObjectExplorerNodeDescriptor> children = node.FolderKind switch
            {
                ObjectExplorerFolderKind.Databases => ObjectExplorerDatabases.CreateDatabasesFolderChildren(Databases),
                ObjectExplorerFolderKind.Database => ObjectExplorerDatabases.CreateDatabaseChildFolders(db),
                ObjectExplorerFolderKind.Tables =>
                    ObjectExplorerTablesAndViews.CreateTablesFolderChildren(db, Tables.Concat(ExtraTables)),
                ObjectExplorerFolderKind.SystemTables => ObjectExplorerTablesAndViews.CreateSystemTableNodes(db, Tables),
                ObjectExplorerFolderKind.Table =>
                    ObjectExplorerTablesAndViews.CreateTableChildFolders(db, node.SchemaName, node.ObjectName, node.ObjectId),
                ObjectExplorerFolderKind.Views => ObjectExplorerTablesAndViews.CreateViewsFolderChildren(db, Views),
                ObjectExplorerFolderKind.Synonyms =>
                [
                    new ObjectExplorerNodeDescriptor(
                        Key: "Synonym:Sales.Buyer",
                        Text: "Sales.Buyer",
                        Kind: ObjectExplorerNodeKind.Synonym,
                        DatabaseName: db,
                        SchemaName: "Sales",
                        ObjectName: "Buyer",
                        ObjectId: 501)
                ],
                ObjectExplorerFolderKind.Programmability => ObjectExplorerProgrammability.CreateProgrammabilityChildFolders(db),
                ObjectExplorerFolderKind.StoredProcedures =>
                    ObjectExplorerProgrammability.CreateStoredProceduresFolderChildren(db, Procedures),
                ObjectExplorerFolderKind.Functions => ObjectExplorerProgrammability.CreateFunctionsChildFolders(db),
                ObjectExplorerFolderKind.ScalarValuedFunctions =>
                    ObjectExplorerProgrammability.CreateScalarValuedFunctionNodes(db, Functions),
                _ => []
            };

            foreach (var child in children)
                onChild(child);
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
