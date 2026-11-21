using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class ObjectExplorerModelTests
{
    [Fact]
    public void OE001_3_ConnectServerFormatsRootLabelAndExpandsOneLevel()
    {
        var model = new ObjectExplorerModel();
        var server = new StubServerConnection(new ServerFacts("srv01", "16.0.4135", "sa"));

        var (root, added) = model.ConnectServer(server);

        Assert.True(added);
        Assert.Same(root, Assert.Single(model.Roots));
        Assert.Equal("srv01 (SQL Server 16.0.4135 - sa)", root.Text);
        Assert.Equal(ObjectExplorerNodeKind.Server, root.Kind);
        Assert.True(root.IsExpanded);
        Assert.Same(root, model.SelectedNode);
        Assert.Same(server, model.SelectedServer);
        Assert.Equal(["Databases", "Security", "Server Objects", "Management"],
            root.Children.Select(child => child.Text));
        Assert.All(root.Children, child =>
        {
            Assert.False(child.IsExpanded);
            Assert.Equal(ObjectExplorerNodeKind.Folder, child.Kind);
            Assert.Same(root, child.ServerRoot);
        });
    }

    [Fact]
    public void OE001_4_SecondServerAddsSecondRootAtBottomAndBothStayUsable()
    {
        var model = new ObjectExplorerModel();
        var first = new StubServerConnection(new ServerFacts("srv01", "16.0.4135", "sa"));
        var second = new StubServerConnection(new ServerFacts("srv02,1444", "15.0.2000", "app"));

        var (firstRoot, firstAdded) = model.ConnectServer(first);
        var (secondRoot, secondAdded) = model.ConnectServer(second);

        Assert.True(firstAdded);
        Assert.True(secondAdded);
        Assert.Equal([firstRoot, secondRoot], model.Roots);
        Assert.Equal("srv02,1444 (SQL Server 15.0.2000 - app)", secondRoot.Text);
        Assert.Same(secondRoot, model.SelectedNode);
        Assert.Same(second, model.SelectedServer);

        model.SelectedNode = firstRoot.Children[0];
        Assert.Same(first, model.SelectedServer);
        Assert.True(model.CanDisconnect);
        Assert.True(model.CanRefresh);
        Assert.True(model.CanFilter);
    }

    [Fact]
    public void OE001_DuplicateServerAndLoginSelectsExistingRootWhenReuseEnabled()
    {
        var model = new ObjectExplorerModel();
        var first = new StubServerConnection(new ServerFacts("srv01", "16.0.4135", "sa"));
        var duplicate = new StubServerConnection(new ServerFacts("SRV01", "16.0.4135", "SA"));
        var differentLogin = new StubServerConnection(new ServerFacts("srv01", "16.0.4135", "reader"));

        var (firstRoot, firstAdded) = model.ConnectServer(first);
        firstRoot.IsExpanded = false;
        model.SelectedNode = null;

        var (reused, reusedAdded) = model.ConnectServer(duplicate);
        Assert.True(firstAdded);
        Assert.False(reusedAdded);
        Assert.Same(firstRoot, reused);
        Assert.True(firstRoot.IsExpanded);
        Assert.Same(firstRoot, model.SelectedNode);
        Assert.Single(model.Roots);

        var (secondRoot, secondAdded) = model.ConnectServer(differentLogin);
        Assert.True(secondAdded);
        Assert.Equal([firstRoot, secondRoot], model.Roots);
    }

    [Fact]
    public void OE001_9_DisconnectRemovesOwningServerFromRootOrChildSelectionAndKeepsOtherRoots()
    {
        var model = new ObjectExplorerModel();
        var first = new StubServerConnection(new ServerFacts("srv01", "16.0.4135", "sa"));
        var second = new StubServerConnection(new ServerFacts("srv02", "17.0.1000", "sa"));

        var (firstRoot, _) = model.ConnectServer(first);
        var (secondRoot, _) = model.ConnectServer(second);

        // Select a child folder under the first server and disconnect.
        model.SelectedNode = firstRoot.Children[1];
        Assert.Same(first, model.SelectedServer);

        var removed = model.DisconnectSelected();
        Assert.Same(first, removed);
        Assert.Equal([secondRoot], model.Roots);
        Assert.Null(model.SelectedNode);
        Assert.False(model.CanDisconnect);
        Assert.False(model.CanRefresh);

        // Second server remains usable.
        model.SelectedNode = secondRoot;
        Assert.Same(second, model.SelectedServer);
        Assert.True(model.CanDisconnect);
        Assert.True(model.CanRefresh);
    }

    [Fact]
    public void OE001_10_SingleSelectionAndToolbarStatesTrackSelectedNode()
    {
        var model = new ObjectExplorerModel();
        Assert.False(model.CanDisconnect);
        Assert.False(model.CanStop);
        Assert.False(model.CanFilter);
        Assert.False(model.CanRefresh);

        var (root, _) = model.ConnectServer(new StubServerConnection(new ServerFacts("srv01", "16.0", "sa")));
        Assert.Same(root, model.SelectedNode);
        Assert.True(model.CanDisconnect);
        Assert.True(model.CanRefresh);
        Assert.False(model.CanFilter);

        var databases = root.Children[0];
        var security = root.Children[1];
        model.SelectedNode = databases;
        Assert.Same(databases, model.SelectedNode);
        Assert.True(model.CanFilter);

        model.SelectedNode = security;
        Assert.Same(security, model.SelectedNode);
        Assert.False(model.CanFilter);

        // Detached nodes cannot be selected.
        var orphan = new ObjectExplorerModel();
        var (otherRoot, _) = orphan.ConnectServer(new StubServerConnection(new ServerFacts("other", "16.0", "sa")));
        model.SelectedNode = otherRoot;
        Assert.Null(model.SelectedNode);
    }

    [Fact]
    public void OE001_ApplyLocalizationUpdatesBuiltInFoldersAndServerNode()
    {
        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(new StubServerConnection(new ServerFacts("srv01", "16.0", "sa")));

        model.ApplyLocalization(key => key switch
        {
            "ObjectExplorerDatabases" => "Bancos de Dados",
            "ObjectExplorerSecurity" => "Seguranca",
            "ObjectExplorerServerObjects" => "Objetos do Servidor",
            "ObjectExplorerManagement" => "Gerenciamento",
            _ => key
        }, "{0} [SQL Server {1} | {2}]");

        Assert.Equal("srv01 [SQL Server 16.0 | sa]", root.Text);
        Assert.Equal(["Bancos de Dados", "Seguranca", "Objetos do Servidor", "Gerenciamento"],
            root.Children.Select(child => child.Text));
    }

    private sealed class StubServerConnection(ServerFacts facts) : IObjectExplorerConnection
    {
        public ConnectionProfile Profile { get; } = new(facts.Server, facts.Login);
        public ServerFacts Facts { get; private set; } = facts;

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Facts);

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
