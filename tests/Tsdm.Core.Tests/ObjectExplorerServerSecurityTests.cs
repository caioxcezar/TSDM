using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class ObjectExplorerServerSecurityTests
{
    [Fact]
    public async Task OE002_2_ConnectedServerShowsDatabasesSecurityServerObjectsManagementAndSecuritySubfoldersInOrder()
    {
        var connection = new SecurityCatalogConnection(
            new ServerFacts("srv01", "16.0.4135", "sa"),
            logins: [],
            roles: [],
            credentials: []);

        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(connection);

        // OE-002 #2: A connected server shows Databases, Security, Server Objects, Management in that order.
        Assert.Equal(
            ["Databases", "Security", "Server Objects", "Management", "XEvent Profiler"],
            root.Children.Select(child => child.Text));
        Assert.Equal(
            [
                ObjectExplorerFolderKind.Databases,
                ObjectExplorerFolderKind.Security,
                ObjectExplorerFolderKind.ServerObjects,
                ObjectExplorerFolderKind.Management,
                ObjectExplorerFolderKind.XEventProfiler
            ],
            root.Children.Select(child => child.FolderKind));

        var security = root.Children[1];
        Assert.Null(security.DatabaseName);
        Assert.False(security.SupportsFiltering);
        Assert.True(security.ShowExpander);

        await model.ExpandNodeAsync(security);

        Assert.Equal(["Logins", "Server Roles", "Credentials"], security.Children.Select(child => child.Text));
        Assert.Equal(
            [ObjectExplorerFolderKind.Logins, ObjectExplorerFolderKind.ServerRoles, ObjectExplorerFolderKind.Credentials],
            security.Children.Select(child => child.FolderKind));
        Assert.Equal([true, true, false], security.Children.Select(child => child.SupportsFiltering));
        Assert.All(security.Children, child =>
        {
            Assert.Equal(ObjectExplorerNodeKind.Folder, child.Kind);
            Assert.True(child.ShowExpander);
            Assert.Null(child.DatabaseName);
            Assert.Same(root, child.ServerRoot);
        });
    }

    [Fact]
    public async Task OE002_ServerSecurity_LoginsSortedAZWithDisabledBadgeAndSupportedTypesOnly()
    {
        ServerLoginCatalogEntry[] logins =
        [
            new("zeta_login", 10, "S", IsDisabled: false),
            new("sa", 1, "S", IsDisabled: true),
            new("CORP\\alice", 11, "U", IsDisabled: false),
            new("CORP\\Analysts", 12, "G", IsDisabled: false),
            new("entra_user", 13, "E", IsDisabled: false),
            new("entra_group", 14, "X", IsDisabled: true),
            new("cert_login", 15, "C", IsDisabled: false),
            new("asym_login", 16, "K", IsDisabled: false),
            new("sysadmin", 3, "R", IsDisabled: false) // Server role type 'R' must not appear under Logins.
        ];

        var connection = new SecurityCatalogConnection(
            new ServerFacts("srv01", "16.0.4135", "sa"),
            logins: logins,
            roles: [],
            credentials: []);

        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(connection);
        var security = root.Children[1];
        await model.ExpandNodeAsync(security);

        var loginsFolder = security.Children[0];
        await model.ExpandNodeAsync(loginsFolder);

        Assert.Equal(
            ["asym_login", "cert_login", "CORP\\alice", "CORP\\Analysts", "entra_group", "entra_user", "sa", "zeta_login"],
            loginsFolder.Children.Select(child => child.Text));

        var sa = Assert.Single(loginsFolder.Children, child => child.Text == "sa");
        Assert.Equal(ObjectExplorerNodeKind.DisabledLogin, sa.Kind);
        Assert.Equal("login.disabled", ObjectExplorerIcons.KeyFor(sa.Kind));

        var entraGroup = Assert.Single(loginsFolder.Children, child => child.Text == "entra_group");
        Assert.Equal(ObjectExplorerNodeKind.DisabledLogin, entraGroup.Kind);

        var zeta = Assert.Single(loginsFolder.Children, child => child.Text == "zeta_login");
        Assert.Equal(ObjectExplorerNodeKind.Login, zeta.Kind);
        Assert.Equal("login", ObjectExplorerIcons.KeyFor(zeta.Kind));

        Assert.All(loginsFolder.Children, child =>
        {
            Assert.False(child.ShowExpander);
            Assert.Null(child.DatabaseName);
            Assert.Equal(child.Text, child.ObjectName);
            Assert.Same(root, child.ServerRoot);
        });
    }

    [Fact]
    public async Task OE002_ServerSecurity_ServerRolesAndCredentialsSortedAZAndEmptyFolderHidesExpander()
    {
        ServerRoleCatalogEntry[] roles =
        [
            new("sysadmin", 3, IsFixedRole: true),
            new("bulkadmin", 10, IsFixedRole: true),
            new("AppAuditor", 20, IsFixedRole: false),
            new("public", 2, IsFixedRole: true)
        ];
        CredentialCatalogEntry[] credentials =
        [
            new("StorageCred_Z", 2),
            new("app_cred_a", 1)
        ];

        var connection = new SecurityCatalogConnection(
            new ServerFacts("srv01", "16.0.4135", "sa"),
            logins: [],
            roles: roles,
            credentials: credentials);

        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(connection);
        var security = root.Children[1];
        await model.ExpandNodeAsync(security);

        var rolesFolder = security.Children[1];
        await model.ExpandNodeAsync(rolesFolder);
        Assert.Equal(["AppAuditor", "bulkadmin", "public", "sysadmin"],
            rolesFolder.Children.Select(child => child.Text));
        Assert.All(rolesFolder.Children, child =>
        {
            Assert.Equal(ObjectExplorerNodeKind.Role, child.Kind);
            Assert.Equal("role", ObjectExplorerIcons.KeyFor(child.Kind));
            Assert.False(child.ShowExpander);
            Assert.Null(child.DatabaseName);
        });

        var credentialsFolder = security.Children[2];
        await model.ExpandNodeAsync(credentialsFolder);
        Assert.Equal(["app_cred_a", "StorageCred_Z"],
            credentialsFolder.Children.Select(child => child.Text));
        Assert.All(credentialsFolder.Children, child =>
        {
            Assert.Equal(ObjectExplorerNodeKind.Credential, child.Kind);
            Assert.Equal("credential", ObjectExplorerIcons.KeyFor(child.Kind));
            Assert.False(child.ShowExpander);
            Assert.Null(child.DatabaseName);
        });

        // Empty Logins folder completes cleanly and hides its expander (OE-002 §5).
        var loginsFolder = security.Children[0];
        await model.ExpandNodeAsync(loginsFolder);
        Assert.Empty(loginsFolder.Children);
        Assert.False(loginsFolder.ShowExpander);
    }

    [Fact]
    public async Task OE002_ServerSecurity_CollectionsRemainScopedToActiveServerRoot()
    {
        var serverA = new SecurityCatalogConnection(
            new ServerFacts("srvA", "16.0.4135", "sa"),
            logins: [new("login_a", 10, "S")],
            roles: [new("role_a", 20)],
            credentials: [new("cred_a", 30)]);

        var serverB = new SecurityCatalogConnection(
            new ServerFacts("srvB", "17.0.1000", "sa"),
            logins: [new("login_b", 11, "S", IsDisabled: true)],
            roles: [new("role_b", 21)],
            credentials: [new("cred_b", 31)]);

        var model = new ObjectExplorerModel();
        var (rootA, _) = model.ConnectServer(serverA);
        var (rootB, _) = model.ConnectServer(serverB);

        var securityA = rootA.Children[1];
        var securityB = rootB.Children[1];
        await model.ExpandNodeAsync(securityA);
        await model.ExpandNodeAsync(securityB);

        await model.ExpandNodeAsync(securityA.Children[0]);
        await model.ExpandNodeAsync(securityA.Children[1]);
        await model.ExpandNodeAsync(securityA.Children[2]);

        await model.ExpandNodeAsync(securityB.Children[0]);
        await model.ExpandNodeAsync(securityB.Children[1]);
        await model.ExpandNodeAsync(securityB.Children[2]);

        Assert.Equal(["login_a"], securityA.Children[0].Children.Select(c => c.Text));
        Assert.Equal(["role_a"], securityA.Children[1].Children.Select(c => c.Text));
        Assert.Equal(["cred_a"], securityA.Children[2].Children.Select(c => c.Text));
        Assert.All(securityA.Children.SelectMany(f => f.Children), c => Assert.Same(rootA, c.ServerRoot));

        Assert.Equal(["login_b"], securityB.Children[0].Children.Select(c => c.Text));
        Assert.Equal(ObjectExplorerNodeKind.DisabledLogin, securityB.Children[0].Children[0].Kind);
        Assert.Equal(["role_b"], securityB.Children[1].Children.Select(c => c.Text));
        Assert.Equal(["cred_b"], securityB.Children[2].Children.Select(c => c.Text));
        Assert.All(securityB.Children.SelectMany(f => f.Children), c => Assert.Same(rootB, c.ServerRoot));
    }

    private sealed class SecurityCatalogConnection(
        ServerFacts facts,
        ServerLoginCatalogEntry[] logins,
        ServerRoleCatalogEntry[] roles,
        CredentialCatalogEntry[] credentials) : IObjectExplorerConnection
    {
        public ConnectionProfile Profile { get; } = new(facts.Server, facts.Login);
        public ServerFacts Facts { get; } = facts;

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Facts);

        public Task LoadChildrenAsync(
            ObjectExplorerNode node,
            Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default)
        {
            IReadOnlyList<ObjectExplorerNodeDescriptor> descriptors = node.FolderKind switch
            {
                ObjectExplorerFolderKind.Security => ObjectExplorerServerSecurity.CreateSecurityChildFolders(),
                ObjectExplorerFolderKind.Logins => ObjectExplorerServerSecurity.CreateLoginNodes(logins),
                ObjectExplorerFolderKind.ServerRoles => ObjectExplorerServerSecurity.CreateServerRoleNodes(roles),
                ObjectExplorerFolderKind.Credentials => ObjectExplorerServerSecurity.CreateCredentialNodes(credentials),
                _ => []
            };

            foreach (var descriptor in descriptors)
                onChild(descriptor);

            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
