using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

/// <summary>QE-005 §7 Open Server in Object Explorer (Alt+F8).</summary>
public partial class QueryDocumentTests
{
    [AvaloniaFact]
    public async Task QE005_9_AltF8_ConnectsObjectExplorerWithEditorSessionAndSelectsDatabase()
    {
        var session = new FakeQuerySession { Database = "Sales" };
        var requested = new List<IQuerySession>();
        var server = new ExplorerFakeServerSession("srv01", "sa");
        var window = new MainWindow
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(session),
            OpenExplorerSessionFromQuery = (source, _) =>
            {
                requested.Add(source);
                return Task.FromResult<IServerSession>(server);
            }
        };
        window.Show();
        try
        {
            var tab = OpenQuery(window, FindDock(window));
            Assert.Empty(window.Explorer.Roots);
            Assert.True(window.Commands["OpenServerInExplorer"].CanExecute(null));
            Assert.IsType<QueryDocumentView>(tab.Content).Editor.TextArea.Focus();

            Press(window, Key.F8, RawInputModifiers.Alt, PhysicalKey.F8, null);
            await WaitUntilAsync(window, () => window.Explorer.SelectedNode?.FolderKind == ObjectExplorerFolderKind.Database);

            Assert.Same(session, Assert.Single(requested));
            var root = Assert.Single(window.Explorer.Roots);
            Assert.Same(server, root.Connection);
            var selected = window.Explorer.SelectedNode!;
            Assert.Equal("Sales", selected.DatabaseName);
            Assert.Equal(ObjectExplorerFolderKind.Databases, selected.Parent!.FolderKind);
            Assert.True(selected.Parent.IsExpanded);
            var explorer = Assert.Single(window.GetVisualDescendants().OfType<ObjectExplorerView>());
            Assert.Same(selected, explorer.Tree.SelectedItem);
            Assert.True(explorer.IsKeyboardFocusWithin);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE005_9_AltF8_ReusesConnectedServerAndSelectsSystemDatabase()
    {
        var session = new FakeQuerySession { Database = "msdb" };
        var opened = 0;
        var window = new MainWindow
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(session),
            OpenExplorerSessionFromQuery = (_, _) =>
            {
                opened++;
                return Task.FromResult<IServerSession>(new ExplorerFakeServerSession("srv01", "sa"));
            }
        };
        window.Show();
        try
        {
            var tab = OpenQuery(window, FindDock(window));
            var existing = new ExplorerFakeServerSession("SRV01", "SA");
            var (root, _) = window.Explorer.ConnectServer(existing);
            Assert.IsType<QueryDocumentView>(tab.Content).Editor.TextArea.Focus();

            Press(window, Key.F8, RawInputModifiers.Alt, PhysicalKey.F8, null);
            await WaitUntilAsync(window, () => window.Explorer.SelectedNode?.FolderKind == ObjectExplorerFolderKind.Database);

            Assert.Equal(0, opened);
            Assert.Same(root, Assert.Single(window.Explorer.Roots));
            var selected = window.Explorer.SelectedNode!;
            Assert.Equal("msdb", selected.DatabaseName);
            Assert.Equal(ObjectExplorerFolderKind.SystemDatabases, selected.Parent!.FolderKind);
            Assert.True(selected.Parent.IsExpanded);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void QE005_5_OpenServerInExplorer_DisabledWhenEditorIsDisconnected()
    {
        var window = new MainWindow { OpenDisconnectedNewQuery = true };
        window.Show();
        try
        {
            var tab = OpenQuery(window, FindDock(window));
            Assert.Null(State(tab).Session);
            Assert.False(window.Commands["OpenServerInExplorer"].CanExecute(null));
        }
        finally { window.Close(); }
    }

    private sealed class ExplorerFakeServerSession(string server, string login) : IServerSession
    {
        public ConnectionProfile Profile { get; } = new(server, login);
        public ServerFacts Facts { get; } = new(server, "16.0.4135", login, Database: "master");

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) => Task.FromResult(Facts);

        public Task LoadChildrenAsync(ObjectExplorerNode node, Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default)
        {
            DatabaseCatalogEntry[] catalog =
            [
                new("master", 1, "ONLINE", false, "MULTI_USER"),
                new("msdb", 4, "ONLINE", false, "MULTI_USER"),
                new("Sales", 5, "ONLINE", false, "MULTI_USER")
            ];
            var children = node.FolderKind switch
            {
                ObjectExplorerFolderKind.Databases => ObjectExplorerDatabases.CreateDatabasesFolderChildren(catalog),
                ObjectExplorerFolderKind.SystemDatabases => ObjectExplorerDatabases.CreateSystemDatabaseNodes(catalog),
                _ => []
            };
            foreach (var child in children)
                onChild(child);
            return Task.CompletedTask;
        }

        public Task<IQuerySession> OpenQuerySessionAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IQuerySession> OpenQuerySessionAsync(string database, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
