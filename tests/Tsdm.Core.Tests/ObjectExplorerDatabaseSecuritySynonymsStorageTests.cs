using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class ObjectExplorerDatabaseSecuritySynonymsStorageTests
{
    [Fact]
    public void OE002_StorageChildFoldersFollowSpecOrderAndOmitOutOfScope()
    {
        var folders = ObjectExplorerDatabaseSecuritySynonymsStorage.CreateStorageChildFolders("Sales");

        Assert.Equal(["Filegroups", "Partition Schemes", "Partition Functions"],
            folders.Select(folder => folder.Text));
        Assert.Equal(
            [
                ObjectExplorerFolderKind.Filegroups,
                ObjectExplorerFolderKind.PartitionSchemes,
                ObjectExplorerFolderKind.PartitionFunctions
            ],
            folders.Select(folder => folder.FolderKind));
        Assert.All(folders, folder =>
        {
            Assert.Equal(ObjectExplorerNodeKind.Folder, folder.Kind);
            Assert.True(folder.HasLazyChildren);
            Assert.False(folder.SupportsFiltering);
            Assert.Equal("Sales", folder.DatabaseName);
        });
    }

    [Fact]
    public void OE002_DatabaseSecurityChildFoldersFollowSpecOrderAndFilterability()
    {
        var folders = ObjectExplorerDatabaseSecuritySynonymsStorage.CreateDatabaseSecurityChildFolders("Sales");

        Assert.Equal(["Users", "Roles", "Schemas"], folders.Select(folder => folder.Text));
        Assert.Equal(
            [
                ObjectExplorerFolderKind.Users,
                ObjectExplorerFolderKind.Roles,
                ObjectExplorerFolderKind.Schemas
            ],
            folders.Select(folder => folder.FolderKind));
        Assert.Equal([true, false, true], folders.Select(folder => folder.SupportsFiltering));
        Assert.All(folders, folder =>
        {
            Assert.Equal(ObjectExplorerNodeKind.Folder, folder.Kind);
            Assert.True(folder.HasLazyChildren);
            Assert.Equal("Sales", folder.DatabaseName);
        });
    }

    [Fact]
    public void OE002_RolesChildFoldersFollowSpecOrderAndFilterability()
    {
        var folders = ObjectExplorerDatabaseSecuritySynonymsStorage.CreateRolesChildFolders("Sales");

        Assert.Equal(["Database Roles", "Application Roles"], folders.Select(folder => folder.Text));
        Assert.Equal(
            [ObjectExplorerFolderKind.DatabaseRoles, ObjectExplorerFolderKind.ApplicationRoles],
            folders.Select(folder => folder.FolderKind));
        Assert.All(folders, folder =>
        {
            Assert.Equal(ObjectExplorerNodeKind.Folder, folder.Kind);
            Assert.True(folder.HasLazyChildren);
            Assert.True(folder.SupportsFiltering);
            Assert.Equal("Sales", folder.DatabaseName);
        });
    }

    [Fact]
    public void OE002_SynonymsFormatSchemaQualifiedAndSortOrdinalIgnoreCase()
    {
        SynonymCatalogEntry[] entries =
        [
            new("Sales", "ZetaSyn", 10),
            new("dbo", "CustomerAlias", 11),
            new("sales", "AlphaSyn", 12)
        ];

        var nodes = ObjectExplorerDatabaseSecuritySynonymsStorage.CreateSynonymNodes("Sales", entries);

        Assert.Equal(["dbo.CustomerAlias", "sales.AlphaSyn", "Sales.ZetaSyn"],
            nodes.Select(node => node.Text));
        Assert.All(nodes, node =>
        {
            Assert.Equal(ObjectExplorerNodeKind.Synonym, node.Kind);
            Assert.Equal("synonym", ObjectExplorerIcons.KeyFor(node.Kind));
            Assert.False(node.HasLazyChildren);
            Assert.False(node.SupportsFiltering);
            Assert.Equal("Sales", node.DatabaseName);
        });
        Assert.Equal("dbo", nodes[0].SchemaName);
        Assert.Equal("CustomerAlias", nodes[0].ObjectName);
        Assert.Equal(11, nodes[0].ObjectId);
    }

    [Fact]
    public void OE002_StorageLeavesFormatBareNameSortAndMapIcons()
    {
        var filegroups = ObjectExplorerDatabaseSecuritySynonymsStorage.CreateFilegroupNodes("Sales",
        [
            new("PRIMARY", 1),
            new("FG_Archive", 2)
        ]);
        Assert.Equal(["FG_Archive", "PRIMARY"], filegroups.Select(node => node.Text));
        Assert.All(filegroups, node =>
        {
            Assert.Equal(ObjectExplorerNodeKind.Filegroup, node.Kind);
            Assert.Equal("filegroup", ObjectExplorerIcons.KeyFor(node.Kind));
            Assert.False(node.HasLazyChildren);
            Assert.Equal("Sales", node.DatabaseName);
        });

        var schemes = ObjectExplorerDatabaseSecuritySynonymsStorage.CreatePartitionSchemeNodes("Sales",
        [
            new("ps_Year", 20),
            new("ps_Archive", 21)
        ]);
        Assert.Equal(["ps_Archive", "ps_Year"], schemes.Select(node => node.Text));
        Assert.All(schemes, node =>
        {
            Assert.Equal(ObjectExplorerNodeKind.PartitionScheme, node.Kind);
            Assert.Equal("partition", ObjectExplorerIcons.KeyFor(node.Kind));
            Assert.False(node.HasLazyChildren);
        });

        var functions = ObjectExplorerDatabaseSecuritySynonymsStorage.CreatePartitionFunctionNodes("Sales",
        [
            new("pf_Year", 30),
            new("pf_Archive", 31)
        ]);
        Assert.Equal(["pf_Archive", "pf_Year"], functions.Select(node => node.Text));
        Assert.All(functions, node =>
        {
            Assert.Equal(ObjectExplorerNodeKind.PartitionFunction, node.Kind);
            Assert.Equal("partition", ObjectExplorerIcons.KeyFor(node.Kind));
            Assert.False(node.HasLazyChildren);
        });
    }

    [Fact]
    public void OE002_UsersFilterSupportedTypesResolveConnectBadgeAndSort()
    {
        DatabaseUserCatalogEntry[] entries =
        [
            new("tsdm_user", 5, "S", HasConnect: true),
            new("dbo", 1, "S", HasConnect: true),
            new("guest", 2, "S", HasConnect: false),
            new("INFORMATION_SCHEMA", 3, "S", HasConnect: false),
            new("sys", 4, "S", HasConnect: false),
            new("DOMAIN\\Alice", 6, "U", HasConnect: true),
            new("DOMAIN\\Devs", 7, "G", HasConnect: true),
            new("entra@contoso.com", 8, "E", HasConnect: true),
            new("entra-group", 9, "X", HasConnect: false),
            new("cert_user", 10, "C", HasConnect: false),
            new("key_user", 11, "K", HasConnect: false),
            new("db_owner", 16384, "R", HasConnect: false),
            new("app_role", 16385, "A", HasConnect: false)
        ];

        var nodes = ObjectExplorerDatabaseSecuritySynonymsStorage.CreateUserNodes("Sales", entries);

        Assert.Equal(
            [
                "cert_user",
                "dbo",
                "DOMAIN\\Alice",
                "DOMAIN\\Devs",
                "entra-group",
                "entra@contoso.com",
                "guest",
                "INFORMATION_SCHEMA",
                "key_user",
                "sys",
                "tsdm_user"
            ],
            nodes.Select(node => node.Text));

        var byName = nodes.ToDictionary(node => node.Text);
        Assert.Equal(ObjectExplorerNodeKind.User, byName["dbo"].Kind);
        Assert.Equal("user", ObjectExplorerIcons.KeyFor(byName["dbo"].Kind));
        Assert.Equal(ObjectExplorerNodeKind.User, byName["tsdm_user"].Kind);
        Assert.Equal(ObjectExplorerNodeKind.DisabledUser, byName["guest"].Kind);
        Assert.Equal("user.disabled", ObjectExplorerIcons.KeyFor(byName["guest"].Kind));
        Assert.Equal(ObjectExplorerNodeKind.DisabledUser, byName["INFORMATION_SCHEMA"].Kind);
        Assert.Equal(ObjectExplorerNodeKind.DisabledUser, byName["sys"].Kind);
        Assert.Equal(ObjectExplorerNodeKind.DisabledUser, byName["cert_user"].Kind);
        Assert.All(nodes, node =>
        {
            Assert.False(node.HasLazyChildren);
            Assert.Equal("Sales", node.DatabaseName);
        });
    }

    [Fact]
    public void OE002_DatabaseRolesApplicationRolesAndSchemasFormatAndSort()
    {
        var dbRoles = ObjectExplorerDatabaseSecuritySynonymsStorage.CreateDatabaseRoleNodes("Sales",
        [
            new("public", 0, IsFixedRole: false),
            new("db_datareader", 16390, IsFixedRole: true),
            new("AppReaders", 16395, IsFixedRole: false)
        ]);
        Assert.Equal(["AppReaders", "db_datareader", "public"], dbRoles.Select(node => node.Text));
        Assert.All(dbRoles, node =>
        {
            Assert.Equal(ObjectExplorerNodeKind.Role, node.Kind);
            Assert.Equal("role", ObjectExplorerIcons.KeyFor(node.Kind));
            Assert.False(node.HasLazyChildren);
        });

        var appRoles = ObjectExplorerDatabaseSecuritySynonymsStorage.CreateApplicationRoleNodes("Sales",
        [
            new("SalesApp", 20),
            new("AuditApp", 21)
        ]);
        Assert.Equal(["AuditApp", "SalesApp"], appRoles.Select(node => node.Text));
        Assert.All(appRoles, node =>
        {
            Assert.Equal(ObjectExplorerNodeKind.ApplicationRole, node.Kind);
            Assert.Equal("role.application", ObjectExplorerIcons.KeyFor(node.Kind));
            Assert.False(node.HasLazyChildren);
        });

        var schemas = ObjectExplorerDatabaseSecuritySynonymsStorage.CreateSchemaNodes("Sales",
        [
            new("Sales", 5, 1),
            new("dbo", 1, 1),
            new("INFORMATION_SCHEMA", 3, 3)
        ]);
        Assert.Equal(["dbo", "INFORMATION_SCHEMA", "Sales"], schemas.Select(node => node.Text));
        Assert.All(schemas, node =>
        {
            Assert.Equal(ObjectExplorerNodeKind.Schema, node.Kind);
            Assert.Equal("schema", ObjectExplorerIcons.KeyFor(node.Kind));
            Assert.False(node.HasLazyChildren);
        });
    }

    [Fact]
    public async Task OE002_ModelExpandsDatabaseSecuritySynonymsStorageAndResolvesScriptAsAndLocalization()
    {
        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(new FakeConnection());
        var databases = root.Children[0];
        await model.ExpandNodeAsync(databases);
        var sales = Assert.Single(databases.Children, child => child.DatabaseName == "Sales");
        await model.ExpandNodeAsync(sales);

        var synonyms = Assert.Single(sales.Children, child => child.FolderKind == ObjectExplorerFolderKind.Synonyms);
        var storage = Assert.Single(sales.Children, child => child.FolderKind == ObjectExplorerFolderKind.Storage);
        var security = Assert.Single(sales.Children, child => child.FolderKind == ObjectExplorerFolderKind.DatabaseSecurity);

        await model.ExpandNodeAsync(synonyms);
        var synNode = Assert.Single(synonyms.Children);
        Assert.Equal("dbo.CustomerAlias", synNode.Text);
        var synScript = ScriptAsMenuBuilder.TryCreateRequest(synNode);
        Assert.NotNull(synScript);
        Assert.Equal(ScriptAsObjectType.Synonym, synScript.ObjectType);
        Assert.Equal("Sales", synScript.DatabaseName);
        Assert.Equal("dbo", synScript.SchemaName);
        Assert.Equal("CustomerAlias", synScript.ObjectName);

        await model.ExpandNodeAsync(storage);
        Assert.Equal(["Filegroups", "Partition Schemes", "Partition Functions"],
            storage.Children.Select(child => child.Text));
        await model.ExpandNodeAsync(storage.Children[0]);
        Assert.Equal(["PRIMARY"], storage.Children[0].Children.Select(child => child.Text));
        await model.ExpandNodeAsync(storage.Children[1]);
        Assert.Empty(storage.Children[1].Children);
        Assert.False(storage.Children[1].ShowExpander);

        await model.ExpandNodeAsync(security);
        Assert.Equal(["Users", "Roles", "Schemas"], security.Children.Select(child => child.Text));
        await model.ExpandNodeAsync(security.Children[0]);
        var dboUser = Assert.Single(security.Children[0].Children, child => child.Text == "dbo");
        var userScript = ScriptAsMenuBuilder.TryCreateRequest(dboUser);
        Assert.NotNull(userScript);
        Assert.Equal(ScriptAsObjectType.User, userScript.ObjectType);
        Assert.Equal("Sales", userScript.DatabaseName);

        await model.ExpandNodeAsync(security.Children[1]);
        Assert.Equal(["Database Roles", "Application Roles"],
            security.Children[1].Children.Select(child => child.Text));
        await model.ExpandNodeAsync(security.Children[1].Children[0]);
        var roleNode = Assert.Single(security.Children[1].Children[0].Children);
        var roleScript = ScriptAsMenuBuilder.TryCreateRequest(roleNode);
        Assert.NotNull(roleScript);
        Assert.Equal(ScriptAsObjectType.DatabaseRole, roleScript.ObjectType);

        await model.ExpandNodeAsync(security.Children[2]);
        var schemaNode = Assert.Single(security.Children[2].Children);
        var schemaScript = ScriptAsMenuBuilder.TryCreateRequest(schemaNode);
        Assert.NotNull(schemaScript);
        Assert.Equal(ScriptAsObjectType.Schema, schemaScript.ObjectType);

        model.ApplyLocalization(key => key switch
        {
            "ObjectExplorerFilegroups" => "Grupos de Arquivos",
            "ObjectExplorerUsers" => "Usuários",
            "ObjectExplorerDatabaseRoles" => "Funções de Banco",
            "ObjectExplorerSchemas" => "Esquemas",
            _ => key
        }, serverNodeFormat: null);

        Assert.Equal("Grupos de Arquivos", storage.Children[0].Text);
        Assert.Equal("Usuários", security.Children[0].Text);
        Assert.Equal("Funções de Banco", security.Children[1].Children[0].Text);
        Assert.Equal("Esquemas", security.Children[2].Text);
    }

    private sealed class FakeConnection : IObjectExplorerConnection
    {
        public ConnectionProfile Profile { get; } = new("srv01", "sa");
        public ServerFacts Facts { get; } = new("srv01", "16.0.4135", "sa", Database: "master");
        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) => Task.FromResult(Facts);
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;

        public Task LoadChildrenAsync(
            ObjectExplorerNode node,
            Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default)
        {
            var db = node.DatabaseName ?? string.Empty;
            IReadOnlyList<ObjectExplorerNodeDescriptor> children = node.FolderKind switch
            {
                ObjectExplorerFolderKind.Databases => ObjectExplorerDatabases.CreateDatabasesFolderChildren(
                    [new("Sales", 5, "ONLINE", IsReadOnly: false, "MULTI_USER")]),
                ObjectExplorerFolderKind.Database => ObjectExplorerDatabases.CreateDatabaseChildFolders(db),
                ObjectExplorerFolderKind.Synonyms => ObjectExplorerDatabaseSecuritySynonymsStorage.CreateSynonymNodes(
                    db, [new("dbo", "CustomerAlias", 10)]),
                ObjectExplorerFolderKind.Storage => ObjectExplorerDatabaseSecuritySynonymsStorage.CreateStorageChildFolders(db),
                ObjectExplorerFolderKind.Filegroups => ObjectExplorerDatabaseSecuritySynonymsStorage.CreateFilegroupNodes(
                    db, [new("PRIMARY", 1)]),
                ObjectExplorerFolderKind.PartitionSchemes => [],
                ObjectExplorerFolderKind.PartitionFunctions => [],
                ObjectExplorerFolderKind.DatabaseSecurity => ObjectExplorerDatabaseSecuritySynonymsStorage.CreateDatabaseSecurityChildFolders(db),
                ObjectExplorerFolderKind.Users => ObjectExplorerDatabaseSecuritySynonymsStorage.CreateUserNodes(
                    db, [new("dbo", 1, "S", HasConnect: true), new("guest", 2, "S", HasConnect: false)]),
                ObjectExplorerFolderKind.Roles => ObjectExplorerDatabaseSecuritySynonymsStorage.CreateRolesChildFolders(db),
                ObjectExplorerFolderKind.DatabaseRoles => ObjectExplorerDatabaseSecuritySynonymsStorage.CreateDatabaseRoleNodes(
                    db, [new("db_datareader", 16390, IsFixedRole: true)]),
                ObjectExplorerFolderKind.ApplicationRoles => [],
                ObjectExplorerFolderKind.Schemas => ObjectExplorerDatabaseSecuritySynonymsStorage.CreateSchemaNodes(
                    db, [new("dbo", 1, 1)]),
                _ => []
            };

            foreach (var child in children)
                onChild(child);
            return Task.CompletedTask;
        }
    }
}
