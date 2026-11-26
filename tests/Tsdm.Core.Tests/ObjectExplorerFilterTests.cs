using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class ObjectExplorerFilterTests
{
    [Fact]
    public void OE005_FolderProperties_ReturnsExpectedRowsPerFolderKind()
    {
        var tableProps = ObjectExplorerFolderFilter.GetPropertiesForFolder(ObjectExplorerFolderKind.Tables);
        Assert.Equal([ObjectExplorerFilterProperty.Name, ObjectExplorerFilterProperty.Schema],
            tableProps.Select(p => p.Property));
        Assert.All(tableProps, p => Assert.Equal(ObjectExplorerFilterOperator.Contains, p.DefaultOperator));

        var dbProps = ObjectExplorerFolderFilter.GetPropertiesForFolder(ObjectExplorerFolderKind.Databases);
        Assert.Equal([ObjectExplorerFilterProperty.Name], dbProps.Select(p => p.Property));

        var tableNodeProps = ObjectExplorerFolderFilter.GetPropertiesForFolder(ObjectExplorerFolderKind.Table);
        Assert.Empty(tableNodeProps);
    }

    [Fact]
    public void OE005_2_MatchesNameContainsCaseInsensitive()
    {
        var filter = ObjectExplorerFolderFilter.Create([
            new ObjectExplorerFilterCriterion(
                ObjectExplorerFilterProperty.Name,
                ObjectExplorerFilterOperator.Contains,
                "Cust")
        ]);

        Assert.True(filter.Matches("Customer", "dbo"));
        Assert.True(filter.Matches("my_customer_orders", "Sales"));
        Assert.False(filter.Matches("Orders", "Sales"));
    }

    [Fact]
    public void OE005_3_MatchesNameAndSchemaCombinedWithAnd()
    {
        var filter = ObjectExplorerFolderFilter.Create([
            new ObjectExplorerFilterCriterion(
                ObjectExplorerFilterProperty.Name,
                ObjectExplorerFilterOperator.Contains,
                "Cust"),
            new ObjectExplorerFilterCriterion(
                ObjectExplorerFilterProperty.Schema,
                ObjectExplorerFilterOperator.Contains,
                "Sales")
        ]);

        Assert.True(filter.Matches("Customer", "Sales"));
        Assert.True(filter.Matches("CustomerArchive", "sales_eu"));
        Assert.False(filter.Matches("Customer", "dbo"));
        Assert.False(filter.Matches("Orders", "Sales"));
    }

    [Fact]
    public void OE005_EscapeLikeLiteral_EscapesSqlWildcardsAndBackslash()
    {
        Assert.Equal(@"50\%\_\[\\test", ObjectExplorerFolderFilter.EscapeLikeLiteral(@"50%_[\test"));
        Assert.Equal(@"50\%", ObjectExplorerFolderFilter.EscapeLikeLiteral("50%"));
    }

    [Fact]
    public async Task OE005_2_4_ApplyAndClearFilter_UpdatesLabelIconAndReloads()
    {
        var model = new ObjectExplorerModel();
        var loadGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var connection = new FilterFakeConnection(
            new ServerFacts("srv01", "16.0.4135", "sa"),
            () => loadGate.Task);

        var (root, _) = model.ConnectServer(connection);
        var databases = root.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Databases);
        await model.ExpandNodeAsync(databases);
        var sales = databases.Children.Single(c => c.DatabaseName == "Sales");
        await model.ExpandNodeAsync(sales);
        var tables = sales.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Tables);
        await model.ExpandNodeAsync(tables);

        model.SelectedNode = tables;
        Assert.True(model.CanFilter);
        Assert.False(model.CanRemoveFilter);
        Assert.Equal("Tables", tables.Text);
        Assert.Equal("folder", tables.IconKey);
        Assert.Equal(["System Tables", "FileTables", "External Tables", "Graph Tables", "dbo.AuditLog", "dbo.Customer", "Sales.CustomerOrder", "Sales.Invoice"],
            tables.Children.Select(c => c.Text));

        // Pause the filtered load to verify "Tables (filtered) (expanding...)" while loading.
        connection.HoldNextLoad = true;
        var filter = ObjectExplorerFolderFilter.Create([
            new ObjectExplorerFilterCriterion(ObjectExplorerFilterProperty.Name, ObjectExplorerFilterOperator.Contains, "Cust")
        ]);

        var applyTask = model.ApplyFilterAsync(tables, filter);
        Assert.True(tables.IsFiltered);
        Assert.True(tables.IsLoading);
        Assert.Equal("Tables (filtered) (expanding...)", tables.Text);
        Assert.Equal("folder.filtered", tables.IconKey);
        Assert.True(model.CanRemoveFilter);
        Assert.True(model.IsSelectedNodeFiltered);

        loadGate.SetResult();
        await applyTask;

        Assert.False(tables.IsLoading);
        Assert.Equal("Tables (filtered)", tables.Text);
        Assert.Equal(["System Tables", "FileTables", "External Tables", "Graph Tables", "dbo.Customer", "Sales.CustomerOrder"],
            tables.Children.Select(c => c.Text));

        // Remove filter restores full list and label/icon.
        connection.HoldNextLoad = false;
        await model.ClearFilterAsync(tables);

        Assert.False(tables.IsFiltered);
        Assert.Null(tables.Filter);
        Assert.False(model.CanRemoveFilter);
        Assert.Equal("Tables", tables.Text);
        Assert.Equal("folder", tables.IconKey);
        Assert.Equal(["System Tables", "FileTables", "External Tables", "Graph Tables", "dbo.AuditLog", "dbo.Customer", "Sales.CustomerOrder", "Sales.Invoice"],
            tables.Children.Select(c => c.Text));
    }

    [Fact]
    public async Task OE005_ApplyEmptyFilter_BehavesLikeRemoveFilter()
    {
        var model = new ObjectExplorerModel();
        var connection = new FilterFakeConnection(new ServerFacts("srv01", "16.0.4135", "sa"));
        var (root, _) = model.ConnectServer(connection);
        var databases = root.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Databases);
        await model.ExpandNodeAsync(databases);
        var sales = databases.Children.Single(c => c.DatabaseName == "Sales");
        await model.ExpandNodeAsync(sales);
        var tables = sales.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Tables);

        await model.ApplyFilterAsync(tables, ObjectExplorerFolderFilter.Create([
            new ObjectExplorerFilterCriterion(ObjectExplorerFilterProperty.Name, ObjectExplorerFilterOperator.Contains, "Cust")
        ]));
        Assert.True(tables.IsFiltered);

        await model.ApplyFilterAsync(tables, ObjectExplorerFolderFilter.Empty);
        Assert.False(tables.IsFiltered);
        Assert.Null(tables.Filter);
        Assert.Equal("Tables", tables.Text);
    }

    [Fact]
    public async Task OE005_10_DisconnectAndReconnect_DoesNotPreserveFilter()
    {
        var model = new ObjectExplorerModel();
        var connection = new FilterFakeConnection(new ServerFacts("srv01", "16.0.4135", "sa"));
        var (root, _) = model.ConnectServer(connection);
        var databases = root.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Databases);
        await model.ExpandNodeAsync(databases);
        var sales = databases.Children.Single(c => c.DatabaseName == "Sales");
        await model.ExpandNodeAsync(sales);
        var tables = sales.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Tables);

        await model.ApplyFilterAsync(tables, ObjectExplorerFolderFilter.Create([
            new ObjectExplorerFilterCriterion(ObjectExplorerFilterProperty.Name, ObjectExplorerFilterOperator.Contains, "Cust")
        ]));
        Assert.True(tables.IsFiltered);

        model.SelectedNode = root;
        model.DisconnectSelected();

        var (reconnectedRoot, _) = model.ConnectServer(new FilterFakeConnection(new ServerFacts("srv01", "16.0.4135", "sa")));
        var reconnectedDbs = reconnectedRoot.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Databases);
        await model.ExpandNodeAsync(reconnectedDbs);
        var reconnectedSales = reconnectedDbs.Children.Single(c => c.DatabaseName == "Sales");
        await model.ExpandNodeAsync(reconnectedSales);
        var reconnectedTables = reconnectedSales.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Tables);

        Assert.False(reconnectedTables.IsFiltered);
        Assert.Null(reconnectedTables.Filter);
        Assert.Equal("Tables", reconnectedTables.Text);
    }

    private sealed class FilterFakeConnection(ServerFacts facts, Func<Task>? gate = null) : IObjectExplorerConnection
    {
        private static readonly TableCatalogEntry[] AllTables =
        [
            new("dbo", "Customer", 1, false),
            new("Sales", "CustomerOrder", 2, false),
            new("Sales", "Invoice", 3, false),
            new("dbo", "AuditLog", 4, false)
        ];

        public bool HoldNextLoad { get; set; }
        public ConnectionProfile Profile { get; } = new(facts.Server, facts.Login);
        public ServerFacts Facts { get; } = facts;

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Facts);

        public async Task LoadChildrenAsync(
            ObjectExplorerNode node,
            Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default)
        {
            if (HoldNextLoad && gate != null)
                await gate().ConfigureAwait(false);

            switch (node.FolderKind)
            {
                case ObjectExplorerFolderKind.Databases:
                    foreach (var d in ObjectExplorerDatabases.CreateDatabasesFolderChildren([new DatabaseCatalogEntry("Sales", 5, "ONLINE", false, "MULTI_USER")]))
                        onChild(d);
                    break;
                case ObjectExplorerFolderKind.Database:
                    foreach (var d in ObjectExplorerDatabases.CreateDatabaseChildFolders(node.DatabaseName!))
                        onChild(d);
                    break;
                case ObjectExplorerFolderKind.Tables:
                    var filtered = node.Filter is { HasActiveCriteria: true } filter
                        ? AllTables.Where(t => filter.Matches(t.Name, t.SchemaName))
                        : AllTables;
                    foreach (var d in ObjectExplorerTablesAndViews.CreateTablesFolderChildren(node.DatabaseName!, filtered))
                        onChild(d);
                    break;
            }
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
