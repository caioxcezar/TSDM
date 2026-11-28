using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

/// <summary>O-15: OE-004 §6.4–§6.7 context menus for tables, views and table child nodes.</summary>
public class ObjectExplorerTableContextMenuTests
{
    private static readonly string[] ForbiddenTerms = ["PowerShell", "Policies", "Facets", "Azure"];

    private static readonly string[] AllScriptAsRows =
    [
        "ScriptAsCreateTo",
        "ScriptAsAlterTo",
        "ScriptAsCreateOrAlterTo",
        "ScriptAsDropTo",
        "ScriptAsDropAndCreateTo",
        "ScriptAsSelectTo",
        "ScriptAsInsertTo",
        "ScriptAsUpdateTo",
        "ScriptAsDeleteTo",
        "ScriptAsExecuteTo"
    ];

    [Fact]
    public void OE004_1_TableMenuShowsSpecItemsInOrderWithoutBoldItem()
    {
        var (_, table) = CreateTable();

        var items = ObjectExplorerContextMenuBuilder.Build(table);

        Assert.Equal(
            [
                "New Table...",
                "Design",
                "Select Top 1000 Rows",
                "Edit Top 200 Rows",
                "Script Table as",
                "View Dependencies",
                "---",
                "Rename",
                "Delete",
                "---",
                "Refresh",
                "Properties"
            ],
            items.Select(i => i.DefaultLabel).ToArray());
        Assert.DoesNotContain(items, i => i.IsDefault);
        Assert.Null(ObjectExplorerContextMenuBuilder.GetDefaultAction(table));
        Assert.Equal(ObjectExplorerContextMenuBuilder.NewTableCommandName, FindByName(items, "ObjectExplorerNewTable").CommandName);
        Assert.Equal(ObjectExplorerContextMenuBuilder.DesignTableCommandName, FindByName(items, "ObjectExplorerDesign").CommandName);
        Assert.Equal("ViewDependencies", FindByName(items, "ObjectExplorerViewDependencies").CommandName);
        AssertNoForbiddenItems(items);
    }

    [Fact]
    public void OE004_1_SystemTableHasNoDesignRenameOrDelete()
    {
        var (tables, _) = CreateTable();
        var systemTables = AddChild(tables, ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.SystemTables, "System Tables", schema: null, supportsFiltering: true);
        var systemTable = AddChild(systemTables, ObjectExplorerNodeKind.SystemTable, ObjectExplorerFolderKind.Table, "spt_values", schema: "sys");

        var items = ObjectExplorerContextMenuBuilder.Build(systemTable);

        Assert.Equal(
            [
                "New Table...",
                "Select Top 1000 Rows",
                "Edit Top 200 Rows",
                "Script Table as",
                "View Dependencies",
                "---",
                "Refresh",
                "Properties"
            ],
            items.Select(i => i.DefaultLabel).ToArray());
        Assert.Equal(["Filter", "---", "Refresh"], ObjectExplorerContextMenuBuilder.Build(systemTables).Select(i => i.DefaultLabel).ToArray());
    }

    [Fact]
    public void OE004_2_TablesFolderShowsNewFilterRefreshAndRemoveFilterFollowsFilterState()
    {
        var (tables, _) = CreateTable();

        var items = ObjectExplorerContextMenuBuilder.Build(tables);

        Assert.Equal(["New", "---", "Filter", "---", "Refresh"], items.Select(i => i.DefaultLabel).ToArray());
        var newMenu = FindByName(items, "ObjectExplorerNew");
        Assert.Equal(["Table..."], newMenu.Children!.Select(c => c.DefaultLabel).ToArray());
        Assert.Equal(ObjectExplorerContextMenuBuilder.NewTableCommandName, newMenu.Children![0].CommandName);

        var filter = FindByName(items, "ObjectExplorerFilter");
        Assert.Equal(["Remove Filter", "Filter Settings"], filter.Children!.Select(c => c.DefaultLabel).ToArray());
        Assert.False(filter.Children![0].IsEnabled);
        Assert.True(filter.Children![1].IsEnabled);

        tables.IsFiltered = true;
        var filtered = FindByName(ObjectExplorerContextMenuBuilder.Build(tables), "ObjectExplorerFilter");
        Assert.True(filtered.Children![0].IsEnabled);
        Assert.DoesNotContain(items, i => i.IsDefault);
    }

    [Fact]
    public void OE004_9_ScriptAsAlwaysListsAllTenRowsWithInapplicableOnesDisabled()
    {
        var (_, table) = CreateTable();
        var view = CreateView();
        var keys = AddChild(table, ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.Keys, "Keys");
        var primaryKey = AddChild(keys, ObjectExplorerNodeKind.PrimaryKey, ObjectExplorerFolderKind.None, "PK_Customer");
        var uniqueKey = AddChild(keys, ObjectExplorerNodeKind.UniqueKey, ObjectExplorerFolderKind.None, "UQ_Customer_Email");
        var triggers = AddChild(table, ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.Triggers, "Triggers");
        var trigger = AddChild(triggers, ObjectExplorerNodeKind.Trigger, ObjectExplorerFolderKind.None, "TR_Customer");
        var indexes = AddChild(table, ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.Indexes, "Indexes");
        var index = AddChild(indexes, ObjectExplorerNodeKind.Index, ObjectExplorerFolderKind.None, "IX_Customer_Name");

        foreach (var node in new[] { table, view, primaryKey, uniqueKey, trigger, index })
        {
            var scriptAs = Assert.Single(ObjectExplorerContextMenuBuilder.Build(node), i => i.ScriptAsMenu != null);
            Assert.Equal(AllScriptAsRows, scriptAs.ScriptAsMenu!.Entries.Select(e => e.LabelKey).ToArray());
        }

        var tableEntries = ScriptEntries(table);
        Assert.Equal(
            [true, false, false, true, true, true, true, true, true, false],
            tableEntries.Select(e => e.IsEnabled).ToArray());
        Assert.Equal(
            [true, true, true, true, true, true, true, true, true, false],
            ScriptEntries(view).Select(e => e.IsEnabled).ToArray());
        Assert.Equal(
            [true, false, false, true, true, false, false, false, false, false],
            ScriptEntries(index).Select(e => e.IsEnabled).ToArray());

        // The reference labels the unique key's submenu "Script Constraint as" (sic) and the primary key's "Script Key as".
        Assert.Equal("Constraint", ScriptMenu(uniqueKey).DefaultTypeDisplayName);
        Assert.Equal("Key", ScriptMenu(primaryKey).DefaultTypeDisplayName);
        Assert.Equal("Table", ScriptMenu(table).DefaultTypeDisplayName);
    }

    [Fact]
    public void OE004_12_ChangingSelectTopOptionTo500ChangesTableAndViewMenuLabel()
    {
        var (_, table) = CreateTable();
        var view = CreateView();
        var options = new ObjectExplorerContextMenuOptions(SelectTopRows: 500, EditTopRows: 50);

        foreach (var node in new[] { table, view })
        {
            var items = ObjectExplorerContextMenuBuilder.Build(node, options);
            Assert.Equal("Select Top 500 Rows", FindByName(items, "ObjectExplorerSelectTopRows").DefaultLabel);
            Assert.Equal("Edit Top 50 Rows", FindByName(items, "ObjectExplorerEditTopRows").DefaultLabel);
        }
    }

    [Fact]
    public void OE004_ViewAndViewsFolderMenusMatchSpec()
    {
        var view = CreateView();

        Assert.Equal(
            [
                "New View...",
                "Select Top 1000 Rows",
                "Edit Top 200 Rows",
                "Script View as",
                "View Dependencies",
                "---",
                "Rename",
                "Delete",
                "---",
                "Refresh",
                "Properties"
            ],
            ObjectExplorerContextMenuBuilder.Build(view).Select(i => i.DefaultLabel).ToArray());
        Assert.Equal(
            ["New View...", "---", "Filter", "---", "Refresh"],
            ObjectExplorerContextMenuBuilder.Build(view.Parent!).Select(i => i.DefaultLabel).ToArray());

        var systemViews = AddChild(view.Parent!, ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.SystemViews, "System Views");
        var systemView = AddChild(systemViews, ObjectExplorerNodeKind.View, ObjectExplorerFolderKind.View, "objects", schema: "sys");
        var systemItems = ObjectExplorerContextMenuBuilder.Build(systemView);
        Assert.DoesNotContain(systemItems, i => i.Name is "ObjectExplorerRename" or "ObjectExplorerDelete");
    }

    [Fact]
    public void OE004_TableChildFolderMenusMatchSpec()
    {
        var (_, table) = CreateTable();

        Assert.Equal(["New Column...", "---", "Refresh"], Labels(AddChild(table, ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.Columns, "Columns")));
        Assert.Equal(["New Foreign Key...", "---", "Refresh"], Labels(AddChild(table, ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.Keys, "Keys")));
        Assert.Equal(["New Constraint...", "---", "Refresh"], Labels(AddChild(table, ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.Constraints, "Constraints")));
        Assert.Equal(["New Trigger...", "---", "Refresh"], Labels(AddChild(table, ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.Triggers, "Triggers")));
        Assert.Equal(["New Statistics...", "---", "Refresh"], Labels(AddChild(table, ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.Statistics, "Statistics")));
    }

    [Fact]
    public void OE004_5_IndexesFolderShowsNewIndexMaintenanceFilterRefresh()
    {
        var (_, table) = CreateTable();
        var indexes = AddChild(table, ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.Indexes, "Indexes");

        var items = ObjectExplorerContextMenuBuilder.Build(indexes);

        Assert.Equal(
            ["New Index", "Rebuild All", "Reorganize All", "Disable All", "---", "Filter", "---", "Refresh"],
            items.Select(i => i.DefaultLabel).ToArray());
        Assert.Equal(
            ["Clustered Index...", "Non-Clustered Index...", "Clustered Columnstore Index...", "Non-Clustered Columnstore Index..."],
            FindByName(items, "ObjectExplorerNewIndex").Children!.Select(c => c.DefaultLabel).ToArray());
        Assert.All(FindByName(items, "ObjectExplorerNewIndex").Children!, c => Assert.True(c.IsEnabled));
    }

    [Fact]
    public void OE004_NewIndexDisablesClusteredItemsWhenTableHasClusteredIndex()
    {
        var (_, table) = CreateTable();
        var indexes = AddChild(table, ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.Indexes, "Indexes");
        var clustered = AddChild(indexes, ObjectExplorerNodeKind.ClusteredIndex, ObjectExplorerFolderKind.None, "PK_Customer", labelKey: "ObjectExplorerIndexClustered");

        foreach (var node in new[] { indexes, clustered })
        {
            var newIndex = FindByName(ObjectExplorerContextMenuBuilder.Build(node), "ObjectExplorerNewIndex").Children!;
            Assert.Equal([false, true, false, true], newIndex.Select(c => c.IsEnabled).ToArray());
        }
    }

    [Fact]
    public void OE004_IndexMenuMatchesSpecAndDisabledIndexCannotBeReorganizedOrDisabled()
    {
        var (_, table) = CreateTable();
        var indexes = AddChild(table, ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.Indexes, "Indexes");
        var index = AddChild(indexes, ObjectExplorerNodeKind.Index, ObjectExplorerFolderKind.None, "IX_Customer_Name");

        var items = ObjectExplorerContextMenuBuilder.Build(index);

        Assert.Equal(
            ["New Index", "Script Index as", "Rebuild", "Reorganize", "Disable", "---", "Rename", "Delete", "---", "Refresh", "Properties"],
            items.Select(i => i.DefaultLabel).ToArray());
        Assert.Equal("Properties", Assert.Single(items, i => i.IsDefault).DefaultLabel);

        var disabled = AddChild(indexes, ObjectExplorerNodeKind.DisabledIndex, ObjectExplorerFolderKind.None, "IX_Disabled");
        var disabledItems = ObjectExplorerContextMenuBuilder.Build(disabled);
        Assert.True(FindByName(disabledItems, "ObjectExplorerRebuild").IsEnabled);
        Assert.False(FindByName(disabledItems, "ObjectExplorerReorganize").IsEnabled);
        Assert.False(FindByName(disabledItems, "ObjectExplorerDisable").IsEnabled);
    }

    [Fact]
    public void OE004_ColumnMenuMatchesSpecWithBoldProperties()
    {
        var (_, table) = CreateTable();
        var columns = AddChild(table, ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.Columns, "Columns");
        var column = AddChild(columns, ObjectExplorerNodeKind.PrimaryKeyColumn, ObjectExplorerFolderKind.None, "CustomerId");

        var items = ObjectExplorerContextMenuBuilder.Build(column);

        Assert.Equal(
            ["New Column...", "Modify", "---", "Rename", "Delete", "---", "Refresh", "Properties"],
            items.Select(i => i.DefaultLabel).ToArray());
        Assert.Equal("Properties", Assert.Single(items, i => i.IsDefault).DefaultLabel);
        Assert.Equal(ObjectExplorerContextMenuBuilder.DesignTableCommandName, FindByName(items, "ObjectExplorerModify").CommandName);

        var view = CreateView();
        var viewColumns = AddChild(view, ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.Columns, "Columns");
        var viewColumn = AddChild(viewColumns, ObjectExplorerNodeKind.Column, ObjectExplorerFolderKind.None, "Name");
        Assert.Equal(["Refresh"], Labels(viewColumns));
        Assert.Equal(["Refresh", "Properties"], Labels(viewColumn));
    }

    [Fact]
    public void OE004_KeyAndConstraintMenusMatchCapturedOrderAndBoldModify()
    {
        var (_, table) = CreateTable();
        var keys = AddChild(table, ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.Keys, "Keys");
        var constraints = AddChild(table, ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.Constraints, "Constraints");

        var pk = AddChild(keys, ObjectExplorerNodeKind.PrimaryKey, ObjectExplorerFolderKind.None, "PK_Customer");
        var uq = AddChild(keys, ObjectExplorerNodeKind.UniqueKey, ObjectExplorerFolderKind.None, "UQ_Customer_Email");
        var fk = AddChild(keys, ObjectExplorerNodeKind.ForeignKey, ObjectExplorerFolderKind.None, "FK_Order_Customer");
        var ck = AddChild(constraints, ObjectExplorerNodeKind.CheckConstraint, ObjectExplorerFolderKind.None, "CK_Customer_Balance");
        var df = AddChild(constraints, ObjectExplorerNodeKind.DefaultConstraint, ObjectExplorerFolderKind.None, "DF_Customer_Balance");

        Assert.Equal(["Script Key as", "Modify", "---", "Rename", "Delete", "---", "Refresh"], Labels(pk));
        Assert.Equal(["Script Constraint as", "Modify", "---", "Rename", "Delete", "---", "Refresh"], Labels(uq));
        Assert.Equal(["New Foreign Key...", "Script Key as", "Modify", "---", "Rename", "Delete", "---", "Refresh"], Labels(fk));
        Assert.Equal(["New Constraint...", "Script Constraint as", "Modify", "---", "Rename", "Delete", "---", "Refresh"], Labels(ck));
        Assert.Equal(["Script Constraint as", "---", "Rename", "Delete", "---", "Refresh"], Labels(df));

        foreach (var node in new[] { pk, uq, fk, ck })
        {
            var bold = Assert.Single(ObjectExplorerContextMenuBuilder.Build(node), i => i.IsDefault);
            Assert.Equal("Modify", bold.DefaultLabel);
            Assert.Equal(ObjectExplorerContextMenuBuilder.DesignTableCommandName, bold.CommandName);
            Assert.Equal(ObjectExplorerContextMenuBuilder.DesignTableCommandName, ObjectExplorerContextMenuBuilder.GetDefaultAction(node)!.CommandName);
        }
        Assert.DoesNotContain(ObjectExplorerContextMenuBuilder.Build(df), i => i.IsDefault);
    }

    [Fact]
    public void OE004_TriggerMenuDisablesTheActionMatchingItsState()
    {
        var (_, table) = CreateTable();
        var triggers = AddChild(table, ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.Triggers, "Triggers");
        var enabled = AddChild(triggers, ObjectExplorerNodeKind.Trigger, ObjectExplorerFolderKind.None, "TR_On");
        var disabled = AddChild(triggers, ObjectExplorerNodeKind.DisabledTrigger, ObjectExplorerFolderKind.None, "TR_Off");

        var items = ObjectExplorerContextMenuBuilder.Build(enabled);
        Assert.Equal(
            ["New Trigger...", "Modify", "Script Trigger as", "View Dependencies", "Enable", "Disable", "---", "Delete", "---", "Refresh"],
            items.Select(i => i.DefaultLabel).ToArray());
        Assert.Equal("ModifyObject", Assert.Single(items, i => i.IsDefault).CommandName);
        Assert.False(FindByName(items, "ObjectExplorerEnable").IsEnabled);
        Assert.True(FindByName(items, "ObjectExplorerDisable").IsEnabled);

        var disabledItems = ObjectExplorerContextMenuBuilder.Build(disabled);
        Assert.True(FindByName(disabledItems, "ObjectExplorerEnable").IsEnabled);
        Assert.False(FindByName(disabledItems, "ObjectExplorerDisable").IsEnabled);
    }

    [Fact]
    public void OE004_StatisticMenuDisablesScriptAndDeleteForIndexStatistics()
    {
        var (_, table) = CreateTable();
        var statistics = AddChild(table, ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.Statistics, "Statistics");
        var columnStat = AddChild(statistics, ObjectExplorerNodeKind.Statistics, ObjectExplorerFolderKind.None, "ST_Customer_Name");
        var indexStat = AddChild(statistics, ObjectExplorerNodeKind.Statistics, ObjectExplorerFolderKind.None, "PK_Customer", isIndexStatistic: true);

        var items = ObjectExplorerContextMenuBuilder.Build(columnStat);
        Assert.Equal(
            ["New Statistics...", "Script Statistic as", "---", "Delete", "---", "Refresh", "Properties"],
            items.Select(i => i.DefaultLabel).ToArray());
        Assert.Equal("Properties", Assert.Single(items, i => i.IsDefault).DefaultLabel);
        Assert.True(Assert.Single(items, i => i.ScriptAsMenu != null).IsEnabled);
        Assert.True(FindByName(items, "ObjectExplorerDelete").IsEnabled);

        var indexItems = ObjectExplorerContextMenuBuilder.Build(indexStat);
        var script = Assert.Single(indexItems, i => i.ScriptAsMenu != null);
        Assert.False(script.IsEnabled);
        Assert.Equal(10, script.ScriptAsMenu!.Entries.Count);
        Assert.False(FindByName(indexItems, "ObjectExplorerDelete").IsEnabled);
    }

    [Fact]
    public void OE004_14_TableViewAndChildMenusContainNoForbiddenItems()
    {
        var (tables, table) = CreateTable();
        var nodes = new List<ObjectExplorerNode> { tables, table, CreateView() };
        foreach (var kind in new[] { ObjectExplorerFolderKind.Columns, ObjectExplorerFolderKind.Keys, ObjectExplorerFolderKind.Constraints, ObjectExplorerFolderKind.Triggers, ObjectExplorerFolderKind.Indexes, ObjectExplorerFolderKind.Statistics })
            nodes.Add(AddChild(table, ObjectExplorerNodeKind.Folder, kind, kind.ToString()));

        foreach (var node in nodes)
            AssertNoForbiddenItems(ObjectExplorerContextMenuBuilder.Build(node));
    }

    [Fact]
    public void OE004_TableScopedTemplatesTargetTheOwningTable()
    {
        var (_, table) = CreateTable();
        var triggers = AddChild(table, ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.Triggers, "Triggers");
        var indexes = AddChild(table, ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.Indexes, "Indexes");
        var statistics = AddChild(table, ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.Statistics, "Statistics");

        var trigger = ObjectExplorerNewObjectTemplates.TryBuildTemplate("NewTrigger", triggers)!;
        Assert.StartsWith("USE [Sales]\nGO\n", trigger, StringComparison.Ordinal);
        Assert.Contains("ON [dbo].[Customer]", trigger, StringComparison.Ordinal);
        Assert.Contains("AFTER INSERT, UPDATE, DELETE", trigger, StringComparison.Ordinal);

        Assert.Contains("CREATE CLUSTERED INDEX [IndexName]\n    ON [dbo].[Customer]", ObjectExplorerNewObjectTemplates.TryBuildTemplate("NewClusteredIndex", indexes), StringComparison.Ordinal);
        Assert.Contains("CREATE NONCLUSTERED INDEX", ObjectExplorerNewObjectTemplates.TryBuildTemplate("NewNonClusteredIndex", indexes), StringComparison.Ordinal);
        Assert.Contains("CREATE CLUSTERED COLUMNSTORE INDEX", ObjectExplorerNewObjectTemplates.TryBuildTemplate("NewClusteredColumnstoreIndex", indexes), StringComparison.Ordinal);
        Assert.Contains("CREATE NONCLUSTERED COLUMNSTORE INDEX", ObjectExplorerNewObjectTemplates.TryBuildTemplate("NewNonClusteredColumnstoreIndex", indexes), StringComparison.Ordinal);
        Assert.Contains("CREATE STATISTICS [StatisticsName]\n    ON [dbo].[Customer]", ObjectExplorerNewObjectTemplates.TryBuildTemplate("NewStatistics", statistics), StringComparison.Ordinal);

        var view = CreateView();
        Assert.Contains("CREATE VIEW", ObjectExplorerNewObjectTemplates.TryBuildTemplate("NewView", view.Parent!), StringComparison.Ordinal);
        var viewTriggers = AddChild(view, ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.Triggers, "Triggers");
        Assert.Contains("INSTEAD OF INSERT", ObjectExplorerNewObjectTemplates.TryBuildTemplate("NewTrigger", viewTriggers), StringComparison.Ordinal);
    }

    private static ScriptAsMenu ScriptMenu(ObjectExplorerNode node) =>
        Assert.Single(ObjectExplorerContextMenuBuilder.Build(node), i => i.ScriptAsMenu != null).ScriptAsMenu!;

    private static IReadOnlyList<ScriptAsMenuEntry> ScriptEntries(ObjectExplorerNode node) => ScriptMenu(node).Entries;

    private static string[] Labels(ObjectExplorerNode node) =>
        ObjectExplorerContextMenuBuilder.Build(node).Select(i => i.DefaultLabel).ToArray();

    private static ObjectExplorerContextMenuItem FindByName(IReadOnlyList<ObjectExplorerContextMenuItem> items, string name) =>
        Assert.Single(items, i => i.Name == name);

    private static void AssertNoForbiddenItems(IReadOnlyList<ObjectExplorerContextMenuItem> items)
    {
        foreach (var item in items)
        {
            foreach (var forbidden in ForbiddenTerms)
                Assert.DoesNotContain(forbidden, item.DefaultLabel, StringComparison.OrdinalIgnoreCase);
            if (item.Children != null)
                AssertNoForbiddenItems(item.Children);
        }
    }

    private static ObjectExplorerNode CreateDatabase()
    {
        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(new StubConnection());
        var databases = root.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Databases);
        return AddChild(databases, ObjectExplorerNodeKind.Database, ObjectExplorerFolderKind.Database, "Sales", database: "Sales", schema: null);
    }

    private static (ObjectExplorerNode Tables, ObjectExplorerNode Table) CreateTable()
    {
        var database = CreateDatabase();
        var tables = AddChild(database, ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.Tables, "Tables", schema: null, supportsFiltering: true);
        var table = AddChild(tables, ObjectExplorerNodeKind.Table, ObjectExplorerFolderKind.Table, "Customer");
        return (tables, table);
    }

    private static ObjectExplorerNode CreateView()
    {
        var database = CreateDatabase();
        var views = AddChild(database, ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.Views, "Views", schema: null, supportsFiltering: true);
        return AddChild(views, ObjectExplorerNodeKind.View, ObjectExplorerFolderKind.View, "vCustomerOrders");
    }

    private static ObjectExplorerNode AddChild(
        ObjectExplorerNode parent,
        ObjectExplorerNodeKind kind,
        ObjectExplorerFolderKind folderKind,
        string name,
        string? database = "Sales",
        string? schema = "dbo",
        bool supportsFiltering = false,
        string? labelKey = null,
        bool isIndexStatistic = false)
    {
        var isFolder = kind == ObjectExplorerNodeKind.Folder;
        var node = new ObjectExplorerNode(
            owner: null,
            parent: parent,
            connection: parent.Connection,
            kind: kind,
            folderKind: folderKind,
            nodeKey: $"{folderKind}:{name}",
            text: name,
            labelKey: labelKey,
            hasLazyChildren: isFolder || folderKind is ObjectExplorerFolderKind.Table or ObjectExplorerFolderKind.View,
            supportsFiltering: supportsFiltering,
            databaseName: database,
            schemaName: isFolder ? parent.SchemaName : schema,
            objectName: isFolder ? parent.ObjectName : name,
            isIndexStatistic: isIndexStatistic);
        parent.Children.Add(node);
        return node;
    }

    private sealed class StubConnection : IObjectExplorerConnection
    {
        public ConnectionProfile Profile { get; } = new("srv01", "sa");
        public ServerFacts Facts { get; } = new("srv01", "16.0.4135", "sa");
        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) => Task.FromResult(Facts);
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
