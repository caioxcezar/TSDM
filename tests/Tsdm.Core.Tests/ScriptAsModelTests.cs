using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class ScriptAsModelTests
{
    [Fact]
    public void OE006_1_TableMenuListsTenActionsWithExpectedAvailabilityAndSeparators()
    {
        var request = new ScriptAsRequest(ScriptAsObjectType.Table, "Sales", "Customer", "dbo");
        var menu = ScriptAsMenuBuilder.BuildMenu(request);

        Assert.True(menu.IsEnabled);
        Assert.Equal("Table", menu.DefaultTypeDisplayName);
        Assert.Equal("ScriptObjectTypeTable", menu.TypeLabelKey);
        Assert.Equal(10, menu.Entries.Count);

        Assert.Equal(
            [
                (ScriptAsAction.Create, true, false),
                (ScriptAsAction.Alter, false, false),
                (ScriptAsAction.CreateOrAlter, false, false),
                (ScriptAsAction.Drop, true, false),
                (ScriptAsAction.DropAndCreate, true, true),
                (ScriptAsAction.Select, true, false),
                (ScriptAsAction.Insert, true, false),
                (ScriptAsAction.Update, true, false),
                (ScriptAsAction.Delete, true, true),
                (ScriptAsAction.Execute, false, false)
            ],
            menu.Entries.Select(e => (e.Action, e.IsEnabled, e.SeparatorAfter)).ToArray());
    }

    [Theory]
    [InlineData(ScriptAsObjectType.Database, new[] { ScriptAsAction.Create, ScriptAsAction.Drop, ScriptAsAction.DropAndCreate })]
    [InlineData(ScriptAsObjectType.Table, new[] { ScriptAsAction.Create, ScriptAsAction.Drop, ScriptAsAction.DropAndCreate, ScriptAsAction.Select, ScriptAsAction.Insert, ScriptAsAction.Update, ScriptAsAction.Delete })]
    [InlineData(ScriptAsObjectType.View, new[] { ScriptAsAction.Create, ScriptAsAction.Alter, ScriptAsAction.CreateOrAlter, ScriptAsAction.Drop, ScriptAsAction.DropAndCreate, ScriptAsAction.Select, ScriptAsAction.Insert, ScriptAsAction.Update, ScriptAsAction.Delete })]
    [InlineData(ScriptAsObjectType.StoredProcedure, new[] { ScriptAsAction.Create, ScriptAsAction.Alter, ScriptAsAction.CreateOrAlter, ScriptAsAction.Drop, ScriptAsAction.DropAndCreate, ScriptAsAction.Execute })]
    [InlineData(ScriptAsObjectType.ScalarFunction, new[] { ScriptAsAction.Create, ScriptAsAction.Alter, ScriptAsAction.CreateOrAlter, ScriptAsAction.Drop, ScriptAsAction.DropAndCreate, ScriptAsAction.Select })]
    [InlineData(ScriptAsObjectType.TableValuedFunction, new[] { ScriptAsAction.Create, ScriptAsAction.Alter, ScriptAsAction.CreateOrAlter, ScriptAsAction.Drop, ScriptAsAction.DropAndCreate, ScriptAsAction.Select })]
    [InlineData(ScriptAsObjectType.Trigger, new[] { ScriptAsAction.Create, ScriptAsAction.Alter, ScriptAsAction.CreateOrAlter, ScriptAsAction.Drop, ScriptAsAction.DropAndCreate })]
    [InlineData(ScriptAsObjectType.Login, new[] { ScriptAsAction.Create, ScriptAsAction.Drop, ScriptAsAction.DropAndCreate })]
    [InlineData(ScriptAsObjectType.Index, new[] { ScriptAsAction.Create, ScriptAsAction.Drop, ScriptAsAction.DropAndCreate })]
    public void OE006_5_AvailabilityMatrixMatchesSpecAcrossObjectFamilies(
        ScriptAsObjectType objectType,
        ScriptAsAction[] expectedEnabled)
    {
        var menu = ScriptAsMenuBuilder.BuildMenu(new ScriptAsRequest(objectType, "Sales", "Obj", "dbo"));
        var actualEnabled = menu.Entries.Where(e => e.IsEnabled).Select(e => e.Action).ToArray();
        Assert.Equal(expectedEnabled, actualEnabled);
    }

    [Fact]
    public void OE006_5_SystemObjectsAndIndexStatisticsFollowDisablingRules()
    {
        var systemTable = ScriptAsMenuBuilder.BuildMenu(
            new ScriptAsRequest(ScriptAsObjectType.Table, "Sales", "sys_t", "sys", IsSystemObject: true));
        Assert.Equal([ScriptAsAction.Select], systemTable.Entries.Where(e => e.IsEnabled).Select(e => e.Action).ToArray());

        var systemProc = ScriptAsMenuBuilder.BuildMenu(
            new ScriptAsRequest(ScriptAsObjectType.StoredProcedure, "master", "sp_who", "sys", IsSystemObject: true));
        Assert.Equal([ScriptAsAction.Execute], systemProc.Entries.Where(e => e.IsEnabled).Select(e => e.Action).ToArray());

        var indexStat = ScriptAsMenuBuilder.BuildMenu(
            new ScriptAsRequest(ScriptAsObjectType.Statistics, "Sales", "PK_Orders", IsIndexStatistic: true));
        Assert.False(indexStat.IsEnabled);
        Assert.All(indexStat.Entries, e => Assert.False(e.IsEnabled));
    }

    [Fact]
    public void OE006_6_SuggestFileNameUsesSchemaObjectTypeAndSanitizesInvalidChars()
    {
        var table = new ScriptAsRequest(ScriptAsObjectType.Table, "Sales", "Customer", "dbo");
        Assert.Equal("dbo.Customer.Table.sql", ScriptAsMenuBuilder.SuggestFileName(table));

        var db = new ScriptAsRequest(ScriptAsObjectType.Database, "Sales", "Sales");
        Assert.Equal("Sales.Database.sql", ScriptAsMenuBuilder.SuggestFileName(db));

        var weird = new ScriptAsRequest(ScriptAsObjectType.Table, "Sales", "a/b\\c", "dbo");
        Assert.Equal("dbo.a_b_c.Table.sql", ScriptAsMenuBuilder.SuggestFileName(weird));
    }

    [Fact]
    public void OE006_ShellStatusSupportsScriptingAndCopiedStates()
    {
        using var status = new ShellStatus();

        status.ShowScriptingObject("dbo.Customer");
        Assert.Equal(ShellStatusKind.ScriptingObject, status.Message.Kind);
        Assert.Equal("dbo.Customer", status.Message.SearchText);

        status.ShowScriptCopied();
        Assert.Equal(ShellStatusKind.ScriptCopied, status.Message.Kind);

        status.Reset();
        Assert.Equal(ShellStatusKind.Ready, status.Message.Kind);
    }

    [Fact]
    public void OE008_6_MultiSelectScriptAsMenuCoversSameTypeNodesInSelectionOrder()
    {
        var explorer = new ObjectExplorerModel();
        var (root, _) = explorer.ConnectServer(new StaticConnection());
        var sales = new ObjectExplorerNode(
            explorer, root, null, ObjectExplorerNodeKind.Database, ObjectExplorerFolderKind.Database,
            "Db:Sales", "Sales", databaseName: "Sales", objectName: "Sales");
        var tables = new ObjectExplorerNode(
            explorer, sales, null, ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.Tables,
            "Folder:Tables", "Tables", databaseName: "Sales");
        var orders = new ObjectExplorerNode(
            explorer, tables, null, ObjectExplorerNodeKind.Table, ObjectExplorerFolderKind.Table,
            "Table:dbo.Orders", "dbo.Orders", databaseName: "Sales", schemaName: "dbo", objectName: "Orders");
        var customer = new ObjectExplorerNode(
            explorer, tables, null, ObjectExplorerNodeKind.Table, ObjectExplorerFolderKind.Table,
            "Table:dbo.Customer", "dbo.Customer", databaseName: "Sales", schemaName: "dbo", objectName: "Customer");
        var audit = new ObjectExplorerNode(
            explorer, tables, null, ObjectExplorerNodeKind.Table, ObjectExplorerFolderKind.Table,
            "Table:dbo.AuditLog", "dbo.AuditLog", databaseName: "Sales", schemaName: "dbo", objectName: "AuditLog");

        var menu = ScriptAsMenuBuilder.BuildMenu([orders, customer, audit]);
        Assert.NotNull(menu);
        Assert.True(menu.IsEnabled);
        Assert.Equal("Table", menu.DefaultTypeDisplayName);
        Assert.Equal(["Orders", "Customer", "AuditLog"], menu.AllRequests.Select(r => r.ObjectName).ToArray());
        Assert.Equal("Sales.Table.sql", ScriptAsMenuBuilder.SuggestFileName(menu.AllRequests));

        // Mixed folder + table or mixed object types cannot use a single Script <Type> as menu.
        Assert.Null(ScriptAsMenuBuilder.BuildMenu([tables, orders]));

        var view = new ObjectExplorerNode(
            explorer, sales, null, ObjectExplorerNodeKind.View, ObjectExplorerFolderKind.View,
            "View:dbo.vOrders", "dbo.vOrders", databaseName: "Sales", schemaName: "dbo", objectName: "vOrders");
        Assert.Null(ScriptAsMenuBuilder.BuildMenu([orders, view]));

        // Mixed user + system table intersects supported actions (SELECT To only).
        var sysTable = new ObjectExplorerNode(
            explorer, tables, null, ObjectExplorerNodeKind.SystemTable, ObjectExplorerFolderKind.Table,
            "Table:sys.objects", "sys.objects", databaseName: "Sales", schemaName: "sys", objectName: "objects");
        var mixedSystemMenu = ScriptAsMenuBuilder.BuildMenu([orders, sysTable]);
        Assert.NotNull(mixedSystemMenu);
        Assert.Equal([ScriptAsAction.Select], mixedSystemMenu.Entries.Where(e => e.IsEnabled).Select(e => e.Action).ToArray());
    }

    [Fact]
    public void OE006_7_3_SuggestFileNameForMultipleDatabasesUsesDatabaseType()
    {
        var requests = new[]
        {
            new ScriptAsRequest(ScriptAsObjectType.Database, "Sales", "Sales"),
            new ScriptAsRequest(ScriptAsObjectType.Database, "Archive", "Archive")
        };
        Assert.Equal("Database.sql", ScriptAsMenuBuilder.SuggestFileName(requests));
    }

    private sealed class StaticConnection : IObjectExplorerConnection
    {
        public ConnectionProfile Profile { get; } = new("srv01", "sa");
        public ServerFacts Facts { get; } = new("srv01", "16.0.4135", "sa");
        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) => Task.FromResult(Facts);
        public Task LoadChildrenAsync(ObjectExplorerNode node, Action<ObjectExplorerNodeDescriptor> onChild, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
