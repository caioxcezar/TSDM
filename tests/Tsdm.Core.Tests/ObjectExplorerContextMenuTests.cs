using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class ObjectExplorerContextMenuTests
{
    private static readonly string[] ForbiddenTerms = ["PowerShell", "Policies", "Facets", "Azure"];

    [Fact]
    public void OE004_1_ServerMenuMatchesCapturedOrderAndDisabledPhase2Items()
    {
        var server = CreateServerRoot();
        var items = ObjectExplorerContextMenuBuilder.Build(server);

        Assert.Equal(
            [
                "Connect...",
                "Disconnect",
                "Register...",
                "---",
                "New Query",
                "---",
                "Activity Monitor",
                "---",
                "Refresh",
                "Properties"
            ],
            items.Select(i => i.DefaultLabel).ToArray());

        Assert.All(items, item => Assert.False(item.IsDefault));
        Assert.True(FindByName(items, "ObjectExplorerConnect").IsEnabled);
        Assert.True(FindByName(items, "ObjectExplorerDisconnect").IsEnabled);
        Assert.False(FindByName(items, "ObjectExplorerRegister").IsEnabled);
        Assert.True(FindByName(items, "ObjectExplorerNewQuery").IsEnabled);
        Assert.Equal(ObjectExplorerContextMenuBuilder.NewQueryCommandName, FindByName(items, "ObjectExplorerNewQuery").CommandName);
        Assert.False(FindByName(items, "ObjectExplorerActivityMonitor").IsEnabled);
        Assert.True(FindByName(items, "Refresh").IsEnabled);
        Assert.True(FindByName(items, "ObjectExplorerProperties").IsEnabled);
    }

    [Fact]
    public void OE004_2_DatabasesSystemDatabasesAndSnapshotsFolderMenusMatchSpec()
    {
        var server = CreateServerRoot();
        var databases = server.Children[0];
        Assert.Equal(ObjectExplorerFolderKind.Databases, databases.FolderKind);

        var dbFolderMenu = ObjectExplorerContextMenuBuilder.Build(databases);
        Assert.Equal(
            [
                "New Database...",
                "---",
                "Restore Database...",
                "Restore Files and Filegroups...",
                "---",
                "Filter",
                "---",
                "Refresh"
            ],
            dbFolderMenu.Select(i => i.DefaultLabel).ToArray());

        Assert.False(FindByName(dbFolderMenu, "ObjectExplorerRestoreDatabase").IsEnabled);
        Assert.False(FindByName(dbFolderMenu, "ObjectExplorerRestoreFilesAndFilegroups").IsEnabled);
        Assert.All(dbFolderMenu, item => Assert.False(item.IsDefault));

        var filterSubmenu = FindByName(dbFolderMenu, "ObjectExplorerFilter");
        Assert.NotNull(filterSubmenu.Children);
        Assert.Equal(["Remove Filter", "Filter Settings"], filterSubmenu.Children!.Select(c => c.DefaultLabel).ToArray());
        Assert.False(filterSubmenu.Children![0].IsEnabled);
        Assert.True(filterSubmenu.Children![1].IsEnabled);

        databases.IsFiltered = true;
        var filteredMenu = ObjectExplorerContextMenuBuilder.Build(databases);
        Assert.True(FindByName(filteredMenu, "ObjectExplorerFilter").Children![0].IsEnabled);

        var sysDbFolder = CreateNode(databases, ObjectExplorerDatabases.CreateSystemDatabasesFolder());
        var sysDbMenu = ObjectExplorerContextMenuBuilder.Build(sysDbFolder);
        Assert.Equal(
            ["Restore Database...", "Restore Files and Filegroups...", "---", "Refresh"],
            sysDbMenu.Select(i => i.DefaultLabel).ToArray());
        Assert.All(sysDbMenu, item => Assert.False(item.IsDefault));

        var snapshotsFolder = CreateNode(databases, ObjectExplorerDatabases.CreateDatabaseSnapshotsFolder());
        var snapshotsMenu = ObjectExplorerContextMenuBuilder.Build(snapshotsFolder);
        Assert.Equal(["Refresh"], snapshotsMenu.Select(i => i.DefaultLabel).ToArray());
        Assert.All(snapshotsMenu, item => Assert.False(item.IsDefault));
    }

    [Fact]
    public void OE004_3_UserDatabaseMenuShowsExpectedItemsInOrder()
    {
        var server = CreateServerRoot();
        var databases = server.Children[0];
        var sales = CreateNode(databases, ObjectExplorerDatabases.CreateDatabaseNode(
            new DatabaseCatalogEntry("Sales", 5, "ONLINE", false, "MULTI_USER")));

        var items = ObjectExplorerContextMenuBuilder.Build(sales);
        Assert.Equal(
            [
                "New Database...",
                "New Query",
                "Script Database as",
                "---",
                "Tasks",
                "---",
                "Rename",
                "Delete",
                "---",
                "Refresh",
                "Properties"
            ],
            items.Select(i => i.DefaultLabel).ToArray());

        Assert.All(items, item => Assert.False(item.IsDefault));
        Assert.NotNull(FindByName(items, "ObjectExplorerScriptAs").ScriptAsMenu);
        Assert.Equal(10, FindByName(items, "ObjectExplorerScriptAs").ScriptAsMenu!.Entries.Count);
    }

    [Fact]
    public void OE004_4_DatabaseTasksSubmenuReflectsOrderAndOnlineOfflineState()
    {
        var server = CreateServerRoot();
        var databases = server.Children[0];
        var onlineDb = CreateNode(databases, ObjectExplorerDatabases.CreateDatabaseNode(
            new DatabaseCatalogEntry("Sales", 5, "ONLINE", false, "MULTI_USER")));

        var onlineTasks = FindByName(ObjectExplorerContextMenuBuilder.Build(onlineDb), "ObjectExplorerTasks");
        Assert.NotNull(onlineTasks.Children);
        Assert.Equal(
            [
                "Take Offline",
                "Bring Online",
                "---",
                "Shrink",
                "---",
                "Back Up...",
                "Restore",
                "---",
                "Generate Scripts...",
                "---",
                "Import Flat File...",
                "Import Data...",
                "Export Data..."
            ],
            onlineTasks.Children!.Select(c => c.DefaultLabel).ToArray());

        Assert.True(FindByName(onlineTasks.Children!, "ObjectExplorerTakeOffline").IsEnabled);
        Assert.False(FindByName(onlineTasks.Children!, "ObjectExplorerBringOnline").IsEnabled);
        Assert.False(FindByName(onlineTasks.Children!, "ObjectExplorerShrink").IsEnabled);
        Assert.Equal(["Database", "Files"], FindByName(onlineTasks.Children!, "ObjectExplorerShrink").Children!.Select(c => c.DefaultLabel).ToArray());
        Assert.False(FindByName(onlineTasks.Children!, "ObjectExplorerBackUp").IsEnabled);
        Assert.False(FindByName(onlineTasks.Children!, "ObjectExplorerRestore").IsEnabled);
        Assert.Equal(["Database...", "Files and Filegroups...", "Transaction Log..."],
            FindByName(onlineTasks.Children!, "ObjectExplorerRestore").Children!.Select(c => c.DefaultLabel).ToArray());
        Assert.True(FindByName(onlineTasks.Children!, "ObjectExplorerGenerateScripts").IsEnabled);
        Assert.False(FindByName(onlineTasks.Children!, "ObjectExplorerImportFlatFile").IsEnabled);
        Assert.False(FindByName(onlineTasks.Children!, "ObjectExplorerImportData").IsEnabled);
        Assert.False(FindByName(onlineTasks.Children!, "ObjectExplorerExportData").IsEnabled);

        var offlineDb = CreateNode(databases, ObjectExplorerDatabases.CreateDatabaseNode(
            new DatabaseCatalogEntry("Archive", 6, "OFFLINE", false, "MULTI_USER")));
        var offlineTasks = FindByName(ObjectExplorerContextMenuBuilder.Build(offlineDb), "ObjectExplorerTasks").Children!;
        Assert.False(FindByName(offlineTasks, "ObjectExplorerTakeOffline").IsEnabled);
        Assert.True(FindByName(offlineTasks, "ObjectExplorerBringOnline").IsEnabled);
    }

    [Fact]
    public void OE004_6_SystemDatabaseHasNoRenameOrDeleteAndRestrictedTasks()
    {
        var server = CreateServerRoot();
        var databases = server.Children[0];
        var sysFolder = CreateNode(databases, ObjectExplorerDatabases.CreateSystemDatabasesFolder());
        var master = CreateNode(sysFolder, ObjectExplorerDatabases.CreateDatabaseNode(
            new DatabaseCatalogEntry("master", 1, "ONLINE", false, "MULTI_USER")));

        var items = ObjectExplorerContextMenuBuilder.Build(master);
        Assert.Equal(
            [
                "New Database...",
                "New Query",
                "Script Database as",
                "---",
                "Tasks",
                "---",
                "Refresh",
                "Properties"
            ],
            items.Select(i => i.DefaultLabel).ToArray());

        Assert.DoesNotContain(items, i => i.Name is "ObjectExplorerRename" or "ObjectExplorerDelete");
        Assert.All(items, item => Assert.False(item.IsDefault));

        var tasks = FindByName(items, "ObjectExplorerTasks").Children!;
        Assert.Equal(
            ["Shrink", "---", "Back Up...", "---", "Generate Scripts..."],
            tasks.Select(c => c.DefaultLabel).ToArray());
    }

    [Fact]
    public void OE004_8_BoldDefaultItemsAppearExactlyOnSection5NodeTypes()
    {
        var server = CreateServerRoot();

        // Expected bold = Properties
        ObjectExplorerNodeKind[] boldPropertiesKinds =
        [
            ObjectExplorerNodeKind.Column,
            ObjectExplorerNodeKind.PrimaryKeyColumn,
            ObjectExplorerNodeKind.ForeignKeyColumn,
            ObjectExplorerNodeKind.ComputedColumn,
            ObjectExplorerNodeKind.Index,
            ObjectExplorerNodeKind.ClusteredIndex,
            ObjectExplorerNodeKind.ColumnStoreIndex,
            ObjectExplorerNodeKind.DisabledIndex,
            ObjectExplorerNodeKind.Statistics,
            ObjectExplorerNodeKind.Login,
            ObjectExplorerNodeKind.DisabledLogin,
            ObjectExplorerNodeKind.User,
            ObjectExplorerNodeKind.DisabledUser,
            ObjectExplorerNodeKind.Role,
            ObjectExplorerNodeKind.ApplicationRole,
            ObjectExplorerNodeKind.Schema,
            ObjectExplorerNodeKind.AgentJob
        ];

        foreach (var kind in boldPropertiesKinds)
        {
            var node = CreateLeafNode(server, kind, ObjectExplorerFolderKind.None);
            var menu = ObjectExplorerContextMenuBuilder.Build(node);
            var bold = Assert.Single(menu, i => i.IsDefault);
            Assert.Equal("Properties", bold.DefaultLabel);
            Assert.Equal(ObjectExplorerDefaultActionKind.Properties, ObjectExplorerContextMenuBuilder.GetDefaultAction(node)?.Kind);
        }

        // Expected bold = Modify
        ObjectExplorerNodeKind[] boldModifyKinds =
        [
            ObjectExplorerNodeKind.PrimaryKey,
            ObjectExplorerNodeKind.UniqueKey,
            ObjectExplorerNodeKind.ForeignKey,
            ObjectExplorerNodeKind.CheckConstraint,
            ObjectExplorerNodeKind.Trigger,
            ObjectExplorerNodeKind.DisabledTrigger
        ];

        foreach (var kind in boldModifyKinds)
        {
            var node = CreateLeafNode(server, kind, ObjectExplorerFolderKind.None);
            var menu = ObjectExplorerContextMenuBuilder.Build(node);
            var bold = Assert.Single(menu, i => i.IsDefault);
            Assert.Equal("Modify", bold.DefaultLabel);
            Assert.Equal(ObjectExplorerDefaultActionKind.Modify, ObjectExplorerContextMenuBuilder.GetDefaultAction(node)?.Kind);
        }

        // Expected bold = View Log
        var errorLog = CreateLeafNode(server, ObjectExplorerNodeKind.ErrorLog, ObjectExplorerFolderKind.None);
        var errorLogBold = Assert.Single(ObjectExplorerContextMenuBuilder.Build(errorLog), i => i.IsDefault);
        Assert.Equal("View Log", errorLogBold.DefaultLabel);

        // Expected NO bold item
        (ObjectExplorerNodeKind Kind, ObjectExplorerFolderKind FolderKind)[] noBoldCases =
        [
            (ObjectExplorerNodeKind.Server, ObjectExplorerFolderKind.Server),
            (ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.Databases),
            (ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.SystemDatabases),
            (ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.DatabaseSnapshots),
            (ObjectExplorerNodeKind.Database, ObjectExplorerFolderKind.Database),
            (ObjectExplorerNodeKind.SystemDatabase, ObjectExplorerFolderKind.Database),
            (ObjectExplorerNodeKind.OfflineDatabase, ObjectExplorerFolderKind.Database),
            (ObjectExplorerNodeKind.Table, ObjectExplorerFolderKind.Table),
            (ObjectExplorerNodeKind.SystemTable, ObjectExplorerFolderKind.Table),
            (ObjectExplorerNodeKind.View, ObjectExplorerFolderKind.View),
            (ObjectExplorerNodeKind.StoredProcedure, ObjectExplorerFolderKind.StoredProcedure),
            (ObjectExplorerNodeKind.ScalarFunction, ObjectExplorerFolderKind.ScalarValuedFunction),
            (ObjectExplorerNodeKind.TableValuedFunction, ObjectExplorerFolderKind.TableValuedFunction),
            (ObjectExplorerNodeKind.AggregateFunction, ObjectExplorerFolderKind.AggregateFunction),
            (ObjectExplorerNodeKind.DefaultConstraint, ObjectExplorerFolderKind.None),
            (ObjectExplorerNodeKind.Parameter, ObjectExplorerFolderKind.None),
            (ObjectExplorerNodeKind.OutputParameter, ObjectExplorerFolderKind.None),
            (ObjectExplorerNodeKind.ReturnValue, ObjectExplorerFolderKind.None),
            (ObjectExplorerNodeKind.Synonym, ObjectExplorerFolderKind.None),
            (ObjectExplorerNodeKind.Sequence, ObjectExplorerFolderKind.None),
            (ObjectExplorerNodeKind.DataType, ObjectExplorerFolderKind.None),
            (ObjectExplorerNodeKind.TableType, ObjectExplorerFolderKind.None),
            (ObjectExplorerNodeKind.Credential, ObjectExplorerFolderKind.None)
        ];

        foreach (var (kind, folderKind) in noBoldCases)
        {
            var node = CreateLeafNode(server, kind, folderKind);
            var menu = ObjectExplorerContextMenuBuilder.Build(node);
            Assert.Null(ObjectExplorerContextMenuBuilder.GetDefaultAction(node));
            Assert.DoesNotContain(menu, i => i.IsDefault);
        }
    }

    [Fact]
    public void OE004_14_NoMenuContainsPowerShellPoliciesFacetsOrAzureItems()
    {
        var server = CreateServerRoot();

        foreach (var folderKind in Enum.GetValues<ObjectExplorerFolderKind>())
        {
            var node = CreateLeafNode(server, ObjectExplorerNodeKind.Folder, folderKind);
            AssertNoForbiddenItems(ObjectExplorerContextMenuBuilder.Build(node));
        }

        foreach (var nodeKind in Enum.GetValues<ObjectExplorerNodeKind>())
        {
            var folderKind = nodeKind is ObjectExplorerNodeKind.Database or ObjectExplorerNodeKind.SystemDatabase
                or ObjectExplorerNodeKind.OfflineDatabase or ObjectExplorerNodeKind.DatabaseSnapshot
                ? ObjectExplorerFolderKind.Database
                : ObjectExplorerFolderKind.None;
            var node = CreateLeafNode(server, nodeKind, folderKind);
            AssertNoForbiddenItems(ObjectExplorerContextMenuBuilder.Build(node));
        }
    }

    private static void AssertNoForbiddenItems(IReadOnlyList<ObjectExplorerContextMenuItem> items)
    {
        foreach (var item in items)
        {
            foreach (var forbidden in ForbiddenTerms)
            {
                Assert.DoesNotContain(forbidden, item.DefaultLabel, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain(forbidden, item.Name, StringComparison.OrdinalIgnoreCase);
            }

            if (item.Children != null)
                AssertNoForbiddenItems(item.Children);
        }
    }

    private static ObjectExplorerContextMenuItem FindByName(
        IReadOnlyList<ObjectExplorerContextMenuItem> items,
        string name) =>
        Assert.Single(items, i => i.Name == name);

    private static ObjectExplorerNode CreateServerRoot()
    {
        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(new StubConnection());
        return root;
    }

    private static ObjectExplorerNode CreateNode(ObjectExplorerNode parent, ObjectExplorerNodeDescriptor descriptor)
    {
        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(new StubConnection());
        var target = parent.FolderKind == ObjectExplorerFolderKind.Server ? root : parent;
        return new ObjectExplorerNode(
            owner: null,
            parent: target,
            connection: target.Connection,
            kind: descriptor.Kind,
            folderKind: descriptor.FolderKind,
            nodeKey: descriptor.Key,
            text: descriptor.Text,
            labelKey: descriptor.LabelKey,
            hasLazyChildren: descriptor.HasLazyChildren,
            supportsFiltering: descriptor.SupportsFiltering,
            databaseName: descriptor.DatabaseName,
            schemaName: descriptor.SchemaName,
            objectName: descriptor.ObjectName,
            objectId: descriptor.ObjectId,
            labelFormatArgument: descriptor.LabelFormatArgument,
            defaultLabelFormat: descriptor.DefaultLabelFormat);
    }

    private static ObjectExplorerNode CreateLeafNode(
        ObjectExplorerNode parent,
        ObjectExplorerNodeKind kind,
        ObjectExplorerFolderKind folderKind) =>
        new(
            owner: null,
            parent: parent,
            connection: parent.Connection,
            kind: kind,
            folderKind: folderKind,
            nodeKey: $"{folderKind}:{kind}",
            text: "SampleObject",
            hasLazyChildren: false,
            supportsFiltering: folderKind is ObjectExplorerFolderKind.Databases or ObjectExplorerFolderKind.Tables,
            databaseName: "Sales",
            schemaName: "dbo",
            objectName: "SampleObject");

    private sealed class StubConnection : IObjectExplorerConnection
    {
        public ConnectionProfile Profile { get; } = new("srv01", "sa");
        public ServerFacts Facts { get; } = new("srv01", "16.0.4135", "sa");
        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) => Task.FromResult(Facts);
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
