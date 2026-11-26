using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class ObjectExplorerIconsTests
{
    [Fact]
    public void OE003_3_OfflineDatabaseShowsOfflineBadgeAndReadOnlyShowsPadlockBadge()
    {
        var offline = ObjectExplorerDatabases.CreateDatabaseNode(
            new DatabaseCatalogEntry("Legacy", 5, "OFFLINE", IsReadOnly: false, "MULTI_USER"));
        var readOnly = ObjectExplorerDatabases.CreateDatabaseNode(
            new DatabaseCatalogEntry("Archive", 6, "ONLINE", IsReadOnly: true, "MULTI_USER"));
        var online = ObjectExplorerDatabases.CreateDatabaseNode(
            new DatabaseCatalogEntry("Sales", 7, "ONLINE", IsReadOnly: false, "MULTI_USER"));

        Assert.Equal(ObjectExplorerNodeKind.OfflineDatabase, offline.Kind);
        Assert.Equal("database.offline", ObjectExplorerIcons.ResolveKey(offline.Kind));

        Assert.Equal(ObjectExplorerNodeKind.ReadOnlyDatabase, readOnly.Kind);
        Assert.Equal("database.readonly", ObjectExplorerIcons.ResolveKey(readOnly.Kind));

        Assert.Equal(ObjectExplorerNodeKind.Database, online.Kind);
        Assert.Equal("database", ObjectExplorerIcons.ResolveKey(online.Kind));
    }

    [Fact]
    public void OE003_4_PrimaryKeyColumnShowsKeyIconAndPlainColumnShowsColumnIcon()
    {
        ColumnCatalogEntry[] catalog =
        [
            new("Id", 1, "int", null, 4, 10, 0, false, false, IsPrimaryKey: true, IsForeignKey: false, IsComputed: false),
            new("CustomerId", 2, "int", null, 4, 10, 0, false, false, IsPrimaryKey: false, IsForeignKey: true, IsComputed: false),
            new("FullName", 3, "nvarchar", null, 200, 0, 0, false, true, IsPrimaryKey: false, IsForeignKey: false, IsComputed: true),
            new("Notes", 4, "nvarchar", null, 200, 0, 0, false, true, IsPrimaryKey: false, IsForeignKey: false, IsComputed: false)
        ];

        var nodes = ObjectExplorerTableChildren.CreateColumns(catalog).ToArray();

        Assert.Equal("column.pk", ObjectExplorerIcons.ResolveKey(nodes[0].Kind));
        Assert.Equal("column.fk", ObjectExplorerIcons.ResolveKey(nodes[1].Kind));
        Assert.Equal("column.computed", ObjectExplorerIcons.ResolveKey(nodes[2].Kind));
        Assert.Equal("column", ObjectExplorerIcons.ResolveKey(nodes[3].Kind));
    }

    [Fact]
    public void OE003_5_DisabledLoginShowsDownArrowBadge()
    {
        var disabled = ObjectExplorerServerSecurity.CreateLoginNode(
            new ServerLoginCatalogEntry("old_app", 10, "S", IsDisabled: true));
        var enabled = ObjectExplorerServerSecurity.CreateLoginNode(
            new ServerLoginCatalogEntry("app", 11, "S", IsDisabled: false));

        Assert.Equal(ObjectExplorerNodeKind.DisabledLogin, disabled.Kind);
        Assert.Equal("login.disabled", ObjectExplorerIcons.ResolveKey(disabled.Kind));

        Assert.Equal(ObjectExplorerNodeKind.Login, enabled.Kind);
        Assert.Equal("login", ObjectExplorerIcons.ResolveKey(enabled.Kind));
    }

    [Fact]
    public void OE003_7_FilteredFolderShowsFunnelBadgeAndClearsWhenUnfiltered()
    {
        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(new EmptyServerConnection(new ServerFacts("srv01", "16.0.4135", "sa")));
        var databasesFolder = root.Children[0];

        var changedProperties = new List<string?>();
        databasesFolder.PropertyChanged += (_, args) => changedProperties.Add(args.PropertyName);

        Assert.Equal(ObjectExplorerNodeKind.Folder, databasesFolder.IconKind);
        Assert.Equal("folder", databasesFolder.IconKey);

        databasesFolder.IsFiltered = true;

        Assert.Equal(ObjectExplorerNodeKind.FilteredFolder, databasesFolder.IconKind);
        Assert.Equal("folder.filtered", databasesFolder.IconKey);
        Assert.Equal("Databases (filtered)", databasesFolder.Text);
        Assert.Contains(nameof(ObjectExplorerNode.IconKind), changedProperties);
        Assert.Contains(nameof(ObjectExplorerNode.IconKey), changedProperties);

        changedProperties.Clear();
        databasesFolder.IsFiltered = false;

        Assert.Equal(ObjectExplorerNodeKind.Folder, databasesFolder.IconKind);
        Assert.Equal("folder", databasesFolder.IconKey);
        Assert.Equal("Databases", databasesFolder.Text);
        Assert.Contains(nameof(ObjectExplorerNode.IconKind), changedProperties);
        Assert.Contains(nameof(ObjectExplorerNode.IconKey), changedProperties);
    }

    [Fact]
    public void OE003_BadgePriorityOrderResolvesHighestPriorityState()
    {
        // Server: disconnected > connected
        Assert.Equal("server.disconnected", ObjectExplorerIcons.ResolveKey(
            ObjectExplorerNodeKind.Server,
            ObjectExplorerIconState.Disconnected | ObjectExplorerIconState.Offline));

        // Database: offline > warning > restoring > snapshot > read-only > single-user > system
        Assert.Equal("database.offline", ObjectExplorerIcons.ResolveKey(
            ObjectExplorerNodeKind.Database,
            ObjectExplorerIconState.Offline | ObjectExplorerIconState.Warning | ObjectExplorerIconState.Restoring |
            ObjectExplorerIconState.Snapshot | ObjectExplorerIconState.ReadOnly | ObjectExplorerIconState.SingleUser |
            ObjectExplorerIconState.System));

        Assert.Equal("database.warning", ObjectExplorerIcons.ResolveKey(
            ObjectExplorerNodeKind.Database,
            ObjectExplorerIconState.Warning | ObjectExplorerIconState.Restoring | ObjectExplorerIconState.Snapshot |
            ObjectExplorerIconState.ReadOnly | ObjectExplorerIconState.SingleUser | ObjectExplorerIconState.System));

        Assert.Equal("database.restoring", ObjectExplorerIcons.ResolveKey(
            ObjectExplorerNodeKind.Database,
            ObjectExplorerIconState.Restoring | ObjectExplorerIconState.Snapshot | ObjectExplorerIconState.ReadOnly |
            ObjectExplorerIconState.SingleUser | ObjectExplorerIconState.System));

        Assert.Equal("database.snapshot", ObjectExplorerIcons.ResolveKey(
            ObjectExplorerNodeKind.Database,
            ObjectExplorerIconState.Snapshot | ObjectExplorerIconState.ReadOnly | ObjectExplorerIconState.SingleUser |
            ObjectExplorerIconState.System));

        Assert.Equal("database.readonly", ObjectExplorerIcons.ResolveKey(
            ObjectExplorerNodeKind.Database,
            ObjectExplorerIconState.ReadOnly | ObjectExplorerIconState.SingleUser | ObjectExplorerIconState.System));

        Assert.Equal("database.singleuser", ObjectExplorerIcons.ResolveKey(
            ObjectExplorerNodeKind.Database,
            ObjectExplorerIconState.SingleUser | ObjectExplorerIconState.System));

        Assert.Equal("database.system", ObjectExplorerIcons.ResolveKey(
            ObjectExplorerNodeKind.Database,
            ObjectExplorerIconState.System));

        // Table: system > filetable > external > graph > temporal > table
        Assert.Equal("table.system", ObjectExplorerIcons.ResolveKey(
            ObjectExplorerNodeKind.Table,
            ObjectExplorerIconState.System | ObjectExplorerIconState.Temporal | ObjectExplorerIconState.Graph));
        Assert.Equal("table.external", ObjectExplorerIcons.ResolveKey(
            ObjectExplorerNodeKind.Table,
            ObjectExplorerIconState.External | ObjectExplorerIconState.Temporal));
        Assert.Equal("table.graph", ObjectExplorerIcons.ResolveKey(
            ObjectExplorerNodeKind.Table,
            ObjectExplorerIconState.Graph | ObjectExplorerIconState.Temporal));
        Assert.Equal("table.temporal", ObjectExplorerIcons.ResolveKey(
            ObjectExplorerNodeKind.Table,
            ObjectExplorerIconState.Temporal));

        // Column: PK > FK > computed > plain
        Assert.Equal("column.pk", ObjectExplorerIcons.ResolveKey(
            ObjectExplorerNodeKind.Column,
            ObjectExplorerIconState.PrimaryKey | ObjectExplorerIconState.ForeignKey | ObjectExplorerIconState.Computed));
        Assert.Equal("column.fk", ObjectExplorerIcons.ResolveKey(
            ObjectExplorerNodeKind.Column,
            ObjectExplorerIconState.ForeignKey | ObjectExplorerIconState.Computed));

        // Index: disabled > columnstore > clustered > plain
        Assert.Equal("index.disabled", ObjectExplorerIcons.ResolveKey(
            ObjectExplorerNodeKind.Index,
            ObjectExplorerIconState.Disabled | ObjectExplorerIconState.Clustered | ObjectExplorerIconState.ColumnStore));
        Assert.Equal("index.columnstore", ObjectExplorerIcons.ResolveKey(
            ObjectExplorerNodeKind.Index,
            ObjectExplorerIconState.ColumnStore | ObjectExplorerIconState.Clustered));
        Assert.Equal("index.clustered", ObjectExplorerIcons.ResolveKey(
            ObjectExplorerNodeKind.Index,
            ObjectExplorerIconState.Clustered));

        // Disabled states for trigger and user
        Assert.Equal("trigger.disabled", ObjectExplorerIcons.ResolveKey(
            ObjectExplorerNodeKind.Trigger, ObjectExplorerIconState.Disabled));
        Assert.Equal("user.disabled", ObjectExplorerIcons.ResolveKey(
            ObjectExplorerNodeKind.User, ObjectExplorerIconState.Disabled));
    }

    [Fact]
    public void OE003_UnknownNodeKindFallsBackToObjectGlyphAndLogsWarning()
    {
        var warnings = new List<string>();
        var key = ObjectExplorerIcons.ResolveKey((ObjectExplorerNodeKind)9999, ObjectExplorerIconState.None, warnings.Add);

        Assert.Equal(ObjectExplorerIcons.FallbackKey, key);
        var warning = Assert.Single(warnings);
        Assert.Contains("9999", warning, StringComparison.Ordinal);
        Assert.Contains("object", warning, StringComparison.Ordinal);

        var model = new ObjectExplorerModel();
        var modelWarnings = new List<string>();
        model.WarningLogged += modelWarnings.Add;
        var (root, _) = model.ConnectServer(new EmptyServerConnection(new ServerFacts("srv01", "16.0.4135", "sa")));
        root.Kind = ObjectExplorerNodeKind.Unknown;

        Assert.Equal("object", root.IconKey);
        Assert.Single(modelWarnings);
    }

    private sealed class EmptyServerConnection(ServerFacts facts) : IObjectExplorerConnection
    {
        public ConnectionProfile Profile { get; } = new(facts.Server, facts.Login);
        public ServerFacts Facts { get; } = facts;

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Facts);

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
