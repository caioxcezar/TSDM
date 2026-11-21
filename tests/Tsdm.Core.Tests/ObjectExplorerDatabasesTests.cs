using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class ObjectExplorerDatabasesTests
{
    [Fact]
    public async Task OE002_3_DatabasesShowsSystemAndSnapshotsFirstThenUserDatabasesAZ()
    {
        DatabaseCatalogEntry[] catalog =
        [
            new("master", 1, "ONLINE", false, "MULTI_USER"),
            new("tempdb", 2, "ONLINE", false, "MULTI_USER"),
            new("model", 3, "ONLINE", false, "MULTI_USER"),
            new("msdb", 4, "ONLINE", false, "MULTI_USER"),
            new("Sales_Snap", 9, "ONLINE", true, "MULTI_USER", SourceDatabaseId: 5),
            new("zeta", 6, "ONLINE", false, "MULTI_USER"),
            new("Alpha", 5, "ONLINE", false, "MULTI_USER"),
            new("beta_2", 8, "ONLINE", false, "MULTI_USER"),
            new("Beta_1", 7, "ONLINE", false, "MULTI_USER")
        ];

        var connection = new CatalogServerConnection(new ServerFacts("srv01", "16.0.4135", "sa"), catalog);
        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(connection);
        var databases = root.Children[0];

        await model.ExpandNodeAsync(databases);

        Assert.Equal(
            ["System Databases", "Database Snapshots", "Alpha", "Beta_1", "beta_2", "zeta"],
            databases.Children.Select(child => child.Text));

        var systemFolder = databases.Children[0];
        var snapshotsFolder = databases.Children[1];
        Assert.Equal(ObjectExplorerFolderKind.SystemDatabases, systemFolder.FolderKind);
        Assert.Equal(ObjectExplorerFolderKind.DatabaseSnapshots, snapshotsFolder.FolderKind);
        Assert.False(systemFolder.SupportsFiltering);
        Assert.False(snapshotsFolder.SupportsFiltering);
        Assert.True(systemFolder.ShowExpander);
        Assert.True(snapshotsFolder.ShowExpander);

        await model.ExpandNodeAsync(systemFolder);
        Assert.Equal(["master", "model", "msdb", "tempdb"],
            systemFolder.Children.Select(child => child.Text));
        Assert.All(systemFolder.Children, child =>
        {
            Assert.Equal(ObjectExplorerNodeKind.SystemDatabase, child.Kind);
            Assert.True(child.ShowExpander);
        });

        await model.ExpandNodeAsync(snapshotsFolder);
        var snapshot = Assert.Single(snapshotsFolder.Children);
        Assert.Equal("Sales_Snap", snapshot.Text);
        Assert.Equal(ObjectExplorerNodeKind.DatabaseSnapshot, snapshot.Kind);
        Assert.True(snapshot.ShowExpander);
    }

    [Fact]
    public async Task OE002_4_UserDatabaseShowsTablesViewsSynonymsProgrammabilityStorageSecurityInOrder()
    {
        DatabaseCatalogEntry[] catalog =
        [
            new("Sales", 5, "ONLINE", false, "MULTI_USER")
        ];

        var connection = new CatalogServerConnection(new ServerFacts("srv01", "16.0.4135", "sa"), catalog);
        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(connection);
        var databases = root.Children[0];

        await model.ExpandNodeAsync(databases);
        var sales = Assert.Single(databases.Children, child => child.DatabaseName == "Sales");
        await model.ExpandNodeAsync(sales);

        Assert.Equal(
            ["Tables", "Views", "Synonyms", "Programmability", "Storage", "Security"],
            sales.Children.Select(child => child.Text));
        Assert.Equal(
            [
                ObjectExplorerFolderKind.Tables,
                ObjectExplorerFolderKind.Views,
                ObjectExplorerFolderKind.Synonyms,
                ObjectExplorerFolderKind.Programmability,
                ObjectExplorerFolderKind.Storage,
                ObjectExplorerFolderKind.DatabaseSecurity
            ],
            sales.Children.Select(child => child.FolderKind));
        Assert.Equal([true, true, true, false, false, false],
            sales.Children.Select(child => child.SupportsFiltering));
        Assert.All(sales.Children, child =>
        {
            Assert.Equal("Sales", child.DatabaseName);
            Assert.Equal(ObjectExplorerNodeKind.Folder, child.Kind);
            Assert.True(child.ShowExpander);
        });
    }

    [Theory]
    [InlineData("OFFLINE", "Legacy (Offline)", ObjectExplorerNodeKind.OfflineDatabase)]
    [InlineData("OFFLINE_SECONDARY", "Legacy (Offline)", ObjectExplorerNodeKind.OfflineDatabase)]
    [InlineData("RESTORING", "Legacy (Restoring...)", ObjectExplorerNodeKind.RestoringDatabase)]
    [InlineData("RECOVERING", "Legacy (Recovering...)", ObjectExplorerNodeKind.RestoringDatabase)]
    [InlineData("RECOVERY_PENDING", "Legacy (Recovery Pending)", ObjectExplorerNodeKind.DatabaseWarning)]
    [InlineData("SUSPECT", "Legacy (Suspect)", ObjectExplorerNodeKind.DatabaseWarning)]
    [InlineData("COPYING", "Legacy (Copying...)", ObjectExplorerNodeKind.RestoringDatabase)]
    public async Task OE002_9_OfflineAndUnavailableDatabasesShowSuffixAndCannotBeExpanded(
        string stateDesc,
        string expectedText,
        ObjectExplorerNodeKind expectedKind)
    {
        DatabaseCatalogEntry[] catalog =
        [
            new("Legacy", 5, stateDesc, IsReadOnly: false, "MULTI_USER")
        ];

        var connection = new CatalogServerConnection(new ServerFacts("srv01", "16.0.4135", "sa"), catalog);
        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(connection);
        var databases = root.Children[0];

        await model.ExpandNodeAsync(databases);
        var legacy = Assert.Single(databases.Children, child => child.DatabaseName == "Legacy");

        Assert.Equal(expectedText, legacy.Text);
        Assert.Equal(expectedKind, legacy.Kind);
        Assert.False(legacy.HasLazyChildren);
        Assert.False(legacy.ShowExpander);
        Assert.False(legacy.IsExpanded);

        legacy.IsExpanded = true;
        Assert.False(legacy.IsExpanded);
        await model.ExpandNodeAsync(legacy);
        Assert.False(legacy.IsExpanded);
        Assert.Empty(legacy.Children);
        Assert.Equal(1, connection.LoadCalls);
    }

    [Fact]
    public async Task OE002_10_ReadOnlyDatabaseShowsReadOnlySuffixAndCanBeExpanded()
    {
        DatabaseCatalogEntry[] catalog =
        [
            new("Archive", 5, "ONLINE", IsReadOnly: true, "MULTI_USER")
        ];

        var connection = new CatalogServerConnection(new ServerFacts("srv01", "16.0.4135", "sa"), catalog);
        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(connection);
        var databases = root.Children[0];

        await model.ExpandNodeAsync(databases);
        var archive = Assert.Single(databases.Children, child => child.DatabaseName == "Archive");

        Assert.Equal("Archive (Read-Only)", archive.Text);
        Assert.Equal(ObjectExplorerNodeKind.ReadOnlyDatabase, archive.Kind);
        Assert.True(archive.ShowExpander);

        await model.ExpandNodeAsync(archive);
        Assert.True(archive.IsExpanded);
        Assert.Equal(
            ["Tables", "Views", "Synonyms", "Programmability", "Storage", "Security"],
            archive.Children.Select(child => child.Text));
    }

    [Fact]
    public void OE002_DatabasePresentationAppliesBadgePriorityAndAccessModes()
    {
        // Offline takes priority over read-only and single-user.
        var offlineReadOnly = ObjectExplorerDatabases.ResolvePresentation(
            new("Db1", 5, "OFFLINE", IsReadOnly: true, "SINGLE_USER"));
        Assert.Equal(ObjectExplorerNodeKind.OfflineDatabase, offlineReadOnly.Kind);
        Assert.Equal(ObjectExplorerDatabases.DefaultOfflineFormat, offlineReadOnly.DefaultStateFormat);
        Assert.False(offlineReadOnly.CanExpand);

        // Read-only takes priority over single-user when online.
        var readOnlySingleUser = ObjectExplorerDatabases.ResolvePresentation(
            new("Db2", 6, "ONLINE", IsReadOnly: true, "SINGLE_USER"));
        Assert.Equal(ObjectExplorerNodeKind.ReadOnlyDatabase, readOnlySingleUser.Kind);
        Assert.Equal(ObjectExplorerDatabases.DefaultReadOnlyFormat, readOnlySingleUser.DefaultStateFormat);
        Assert.True(readOnlySingleUser.CanExpand);

        // Single-user and restricted-user when online and writable.
        var singleUser = ObjectExplorerDatabases.ResolvePresentation(
            new("Db3", 7, "ONLINE", IsReadOnly: false, "SINGLE_USER"));
        Assert.Equal(ObjectExplorerNodeKind.SingleUserDatabase, singleUser.Kind);
        Assert.Equal(ObjectExplorerDatabases.DefaultSingleUserFormat, singleUser.DefaultStateFormat);
        Assert.True(singleUser.CanExpand);

        var restrictedUser = ObjectExplorerDatabases.ResolvePresentation(
            new("Db4", 8, "ONLINE", IsReadOnly: false, "RESTRICTED_USER"));
        Assert.Equal(ObjectExplorerNodeKind.SingleUserDatabase, restrictedUser.Kind);
        Assert.Equal(ObjectExplorerDatabases.DefaultRestrictedUserFormat, restrictedUser.DefaultStateFormat);
        Assert.True(restrictedUser.CanExpand);

        // Emergency mode shows warning badge and stays expandable for sysadmin inspection.
        var emergency = ObjectExplorerDatabases.ResolvePresentation(
            new("Db5", 9, "EMERGENCY", IsReadOnly: true, "SINGLE_USER"));
        Assert.Equal(ObjectExplorerNodeKind.DatabaseWarning, emergency.Kind);
        Assert.Equal(ObjectExplorerDatabases.DefaultEmergencyFormat, emergency.DefaultStateFormat);
        Assert.True(emergency.CanExpand);

        // Offline snapshot shows offline badge and cannot expand.
        var offlineSnapshot = ObjectExplorerDatabases.ResolvePresentation(
            new("Snap1", 10, "OFFLINE", IsReadOnly: true, "MULTI_USER", SourceDatabaseId: 5));
        Assert.Equal(ObjectExplorerNodeKind.OfflineDatabase, offlineSnapshot.Kind);
        Assert.False(offlineSnapshot.CanExpand);
    }

    [Fact]
    public async Task OE002_ApplyLocalizationUpdatesDatabaseFoldersAndStateSuffixes()
    {
        DatabaseCatalogEntry[] catalog =
        [
            new("Archive", 5, "ONLINE", IsReadOnly: true, "MULTI_USER"),
            new("Legacy", 6, "OFFLINE", IsReadOnly: false, "MULTI_USER")
        ];

        var connection = new CatalogServerConnection(new ServerFacts("srv01", "16.0.4135", "sa"), catalog);
        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(connection);
        var databases = root.Children[0];

        await model.ExpandNodeAsync(databases);
        var archive = databases.Children.Single(child => child.DatabaseName == "Archive");
        await model.ExpandNodeAsync(archive);

        model.ApplyLocalization(key => key switch
        {
            "ObjectExplorerSystemDatabases" => "Bancos do Sistema",
            "ObjectExplorerDatabaseSnapshots" => "Instantaneos",
            "ObjectExplorerTables" => "Tabelas",
            "ObjectExplorerViews" => "Exibicoes",
            "ObjectExplorerSynonyms" => "Sinonimos",
            "ObjectExplorerProgrammability" => "Programacao",
            "ObjectExplorerStorage" => "Armazenamento",
            "ObjectExplorerSecurity" => "Seguranca",
            "ObjectExplorerDatabaseReadOnly" => "{0} (Somente Leitura)",
            "ObjectExplorerDatabaseOffline" => "{0} (Desconectado)",
            _ => key
        }, ServerFacts.DefaultRootFormat);

        Assert.Equal(
            ["Bancos do Sistema", "Instantaneos", "Archive (Somente Leitura)", "Legacy (Desconectado)"],
            databases.Children.Select(child => child.Text));
        Assert.Equal(
            ["Tabelas", "Exibicoes", "Sinonimos", "Programacao", "Armazenamento", "Seguranca"],
            archive.Children.Select(child => child.Text));
    }

    private sealed class CatalogServerConnection(ServerFacts facts, DatabaseCatalogEntry[] catalog) : IObjectExplorerConnection
    {
        public ConnectionProfile Profile { get; } = new(facts.Server, facts.Login);
        public ServerFacts Facts { get; } = facts;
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
                ObjectExplorerFolderKind.Database when !string.IsNullOrEmpty(node.DatabaseName) =>
                    ObjectExplorerDatabases.CreateDatabaseChildFolders(node.DatabaseName),
                _ => []
            };

            foreach (var child in children)
                onChild(child);
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
