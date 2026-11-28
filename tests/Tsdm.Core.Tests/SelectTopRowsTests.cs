using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class SelectTopRowsTests
{
    [Fact]
    public void OE007_01_BuildSelectTopScriptDefault1000ListsAllColumnsInOrdinalOrderWithThreePartName()
    {
        var script = ObjectExplorerCommands.BuildSelectTopScript(
            "Sales",
            "dbo",
            "Customers",
            ["ZetaId", "AlphaName", "Location", "Email"],
            SettingsStore.ObjectExplorerSelectTopRows.DefaultValue);

        var normalized = script.Replace("\r\n", "\n", StringComparison.Ordinal);
        Assert.Equal(
            "/****** Script for Select Top Rows command ******/\n" +
            "SELECT TOP (1000) [ZetaId]\n" +
            "      ,[AlphaName]\n" +
            "      ,[Location]\n" +
            "      ,[Email]\n" +
            "  FROM [Sales].[dbo].[Customers]\n",
            normalized);
    }

    [Fact]
    public void OE007_02_BuildSelectTopScriptWithZeroOmitsTopClause()
    {
        var script = ObjectExplorerCommands.BuildSelectTopScript(
            "Sales",
            "dbo",
            "Customers",
            ["CustomerId", "Name", "Email"],
            0);

        var normalized = script.Replace("\r\n", "\n", StringComparison.Ordinal);
        Assert.Equal(
            "/****** Script for Select Top Rows command ******/\n" +
            "SELECT [CustomerId]\n" +
            "      ,[Name]\n" +
            "      ,[Email]\n" +
            "  FROM [Sales].[dbo].[Customers]\n",
            normalized);
        Assert.DoesNotContain("TOP (", normalized, StringComparison.Ordinal);
    }

    [Fact]
    public void OE007_01_CreateColumnsPopulatesObjectNameInOrdinalOrder()
    {
        var descriptors = ObjectExplorerTableChildren.CreateColumns(
        [
            new ColumnCatalogEntry("Location", 3, "nvarchar", null, 100, 0, 0, false, true, false, false, false),
            new ColumnCatalogEntry("CustomerId", 1, "int", null, 4, 10, 0, false, false, true, false, false),
            new ColumnCatalogEntry("Name", 2, "nvarchar", null, 100, 0, 0, false, false, false, false, false)
        ]).ToArray();

        Assert.Equal(["CustomerId", "Name", "Location"], descriptors.Select(d => d.ObjectName));
    }

    [Fact]
    public async Task OE007_01_DefaultLoadColumnNamesAsyncProbesUnexpandedObjectWithoutMutatingTree()
    {
        var model = new ObjectExplorerModel();
        var connection = new ProbeExplorerConnection();
        var (serverRoot, _) = model.ConnectServer(connection);
        var databases = serverRoot.Children[0];
        await model.RefreshNodeAsync(databases);
        var sales = Assert.Single(databases.Children, c => c.DatabaseName == "Sales");
        await model.RefreshNodeAsync(sales);
        var tables = Assert.Single(sales.Children, c => c.FolderKind == ObjectExplorerFolderKind.Tables);
        await model.RefreshNodeAsync(tables);
        var table = Assert.Single(tables.Children, c => c.ObjectName == "Customers");

        Assert.False(table.IsExpanded);
        var initialChildCount = table.Children.Count;

        var columns = await ((IObjectExplorerConnection)connection).LoadColumnNamesAsync(table, TestContext.Current.CancellationToken);

        Assert.Equal(["CustomerId", "Name", "Location", "Email"], columns);
        Assert.False(table.IsExpanded);
        Assert.Equal(initialChildCount, table.Children.Count);
        Assert.Equal(ObjectExplorerFolderKind.Table, connection.LastProbeParentKind);
    }

    private sealed class ProbeExplorerConnection : IObjectExplorerConnection
    {
        public ConnectionProfile Profile { get; } = new("srv01", "sa");
        public ServerFacts Facts { get; } = new("srv01", "16.0.4135", "sa");
        public ObjectExplorerFolderKind? LastProbeParentKind { get; private set; }

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Facts);

        public Task LoadChildrenAsync(
            ObjectExplorerNode node,
            Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default)
        {
            switch (node.FolderKind)
            {
                case ObjectExplorerFolderKind.Databases:
                    onChild(new ObjectExplorerNodeDescriptor(
                        "Db:Sales", "Sales", ObjectExplorerNodeKind.Database, ObjectExplorerFolderKind.Database,
                        HasLazyChildren: true, DatabaseName: "Sales"));
                    break;
                case ObjectExplorerFolderKind.Database:
                    onChild(new ObjectExplorerNodeDescriptor(
                        "Folder:Tables", "Tables", ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.Tables,
                        HasLazyChildren: true, DatabaseName: node.DatabaseName));
                    break;
                case ObjectExplorerFolderKind.Tables:
                    onChild(ObjectExplorerTablesAndViews.CreateTableNode(
                        node.DatabaseName!,
                        new TableCatalogEntry("dbo", "Customers", 101, IsMsShipped: false)));
                    break;
                case ObjectExplorerFolderKind.Columns:
                    LastProbeParentKind = node.Parent?.FolderKind;
                    foreach (var descriptor in ObjectExplorerTableChildren.CreateColumns(
                    [
                        new ColumnCatalogEntry("Email", 4, "nvarchar", null, 200, 0, 0, false, true, false, false, false),
                        new ColumnCatalogEntry("CustomerId", 1, "int", null, 4, 10, 0, false, false, true, false, false),
                        new ColumnCatalogEntry("Location", 3, "nvarchar", null, 100, 0, 0, false, true, false, false, false),
                        new ColumnCatalogEntry("Name", 2, "nvarchar", null, 100, 0, 0, false, false, false, false, false)
                    ]))
                    {
                        onChild(descriptor);
                    }
                    break;
            }

            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
