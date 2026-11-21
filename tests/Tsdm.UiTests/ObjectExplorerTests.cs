using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Avalonia.Controls;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

public class ObjectExplorerTests
{
    [AvaloniaFact]
    public void OE001_2_ToolbarShowsConnectDropdownConnectDisconnectStopFilterRefreshInOrder()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            Update(window);
            var toolbar = Assert.Single(window.GetVisualDescendants().OfType<StackPanel>(),
                panel => panel.Name == "ObjectExplorerToolbar");
            var buttons = toolbar.Children.OfType<Control>().ToArray();

            Assert.Equal(
                [
                    "ObjectExplorerConnectMenu",
                    "ObjectExplorerConnect",
                    "ObjectExplorerDisconnect",
                    "ObjectExplorerStop",
                    "ObjectExplorerFilter",
                    "ObjectExplorerRefresh"
                ],
                buttons.Select(control => control.Name));

            var connectDropDown = Assert.IsType<DropDownButton>(buttons[0]);
            Assert.Equal("Connect", connectDropDown.Content);
            Assert.True(connectDropDown.IsEnabled);
            var flyout = Assert.IsType<MenuFlyout>(connectDropDown.Flyout);
            var dbEngine = Assert.IsType<MenuItem>(Assert.Single(flyout.Items));
            Assert.Equal("Database Engine...", dbEngine.Header);
            Assert.NotNull(dbEngine.Icon);
            Assert.True(dbEngine.Command!.CanExecute(null));

            var connect = Assert.IsType<Button>(buttons[1]);
            Assert.Equal("Connect Object Explorer", ToolTip.GetTip(connect));
            Assert.Equal("Connect Object Explorer", AutomationProperties.GetName(connect));
            Assert.True(connect.IsEffectivelyEnabled);

            var disconnect = Assert.IsType<Button>(buttons[2]);
            Assert.Equal("Disconnect", ToolTip.GetTip(disconnect));
            Assert.Equal("Disconnect", AutomationProperties.GetName(disconnect));
            Assert.False(disconnect.IsEffectivelyEnabled);

            var stop = Assert.IsType<Button>(buttons[3]);
            Assert.Equal("Stop", ToolTip.GetTip(stop));
            Assert.Equal("Stop", AutomationProperties.GetName(stop));
            Assert.False(stop.IsEffectivelyEnabled);

            var filter = Assert.IsType<Button>(buttons[4]);
            Assert.Equal("Filter", ToolTip.GetTip(filter));
            Assert.Equal("Filter", AutomationProperties.GetName(filter));
            Assert.False(filter.IsEffectivelyEnabled);

            var refresh = Assert.IsType<Button>(buttons[5]);
            Assert.Equal("Refresh (F5)", ToolTip.GetTip(refresh));
            Assert.Equal("Refresh (F5)", AutomationProperties.GetName(refresh));
            Assert.False(refresh.IsEffectivelyEnabled);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task OE001_3_AfterConnectingRootNodeShowsFormattedTextAndExpandsOneLevel()
    {
        var window = new MainWindow
        {
            OpenExplorerSession = (profile, _, _, _) => Task.FromResult<IServerSession>(
                new FakeServerSession(profile, "16.0.4135"))
        };
        window.Show();
        try
        {
            Update(window);
            var connectButton = FindButton(window, "ObjectExplorerConnect");
            await ConnectViaButton(window, connectButton, "srv01", "sa", "secret");

            var tree = FindTree(window);
            var root = Assert.Single(window.Explorer.Roots);
            Assert.Equal("srv01 (SQL Server 16.0.4135 - sa)", root.Text);
            Assert.True(root.IsExpanded);
            Assert.Same(root, tree.SelectedItem);
            Assert.Equal(["Databases", "Security", "Server Objects", "Management"],
                root.Children.Select(child => child.Text));
            Assert.All(root.Children, child => Assert.False(child.IsExpanded));

            var containers = tree.GetVisualDescendants().OfType<TreeViewItem>().ToArray();
            var rootItem = Assert.Single(containers, item => ReferenceEquals(item.DataContext, root));
            Assert.True(rootItem.IsExpanded);
            foreach (var child in root.Children)
                Assert.Contains(containers, item => ReferenceEquals(item.DataContext, child));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task OE001_4_SecondConnectionAddsSecondRootAndBothStayUsable()
    {
        var sessions = new Dictionary<string, FakeServerSession>(StringComparer.OrdinalIgnoreCase);
        var window = new MainWindow
        {
            OpenExplorerSession = (profile, _, _, _) =>
            {
                var version = profile.Server.Contains("1444", StringComparison.Ordinal) ? "15.0.2000" : "16.0.4135";
                var session = new FakeServerSession(profile, version);
                sessions[profile.Server] = session;
                return Task.FromResult<IServerSession>(session);
            }
        };
        window.Show();
        try
        {
            Update(window);
            var connectMenu = Assert.Single(window.GetVisualDescendants().OfType<DropDownButton>(),
                button => button.Name == "ObjectExplorerConnectMenu");
            var dbEngine = Assert.IsType<MenuItem>(Assert.Single(Assert.IsType<MenuFlyout>(connectMenu.Flyout).Items));

            await ConnectViaCommand(window, () => dbEngine.Command!.Execute(null), "srv01", "sa", "secret");
            await ConnectViaButton(window, FindButton(window, "ObjectExplorerConnect"), "srv02,1444", "app", "secret");

            Assert.Equal(2, window.Explorer.Roots.Count);
            Assert.Equal("srv01 (SQL Server 16.0.4135 - sa)", window.Explorer.Roots[0].Text);
            Assert.Equal("srv02,1444 (SQL Server 15.0.2000 - app)", window.Explorer.Roots[1].Text);
            Assert.True(window.Explorer.Roots[0].IsExpanded);
            Assert.True(window.Explorer.Roots[1].IsExpanded);

            // Second server is selected and usable for Refresh and New Query.
            var tree = FindTree(window);
            Assert.Same(window.Explorer.Roots[1], tree.SelectedItem);
            PressButton(window, FindButton(window, "ObjectExplorerRefresh"));
            Update(window);
            Assert.Equal(1, sessions["srv02,1444"].RefreshCount);

            var dock = FindDock(window);
            window.Commands["NewQuery"].Execute(null);
            Update(window);
            var secondQuery = Assert.IsType<Document>(dock.ActiveDockable);
            Assert.Contains("srv02,1444", secondQuery.Title, StringComparison.Ordinal);

            // Switch selection back to the first server and confirm it stays usable too.
            window.Commands["CloseDocument"].Execute(null);
            Update(window);
            tree.SelectedItem = window.Explorer.Roots[0];
            Update(window);
            PressButton(window, FindButton(window, "ObjectExplorerRefresh"));
            Update(window);
            Assert.Equal(1, sessions["srv01"].RefreshCount);

            window.Commands["NewQuery"].Execute(null);
            Update(window);
            var firstQuery = Assert.IsType<Document>(dock.ActiveDockable);
            Assert.Contains("srv01", firstQuery.Title, StringComparison.Ordinal);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task OE001_9_DisconnectRemovesRootWithoutConfirmationAndLeavesQueryEditorsConnected()
    {
        var serverSessions = new Dictionary<string, FakeServerSession>(StringComparer.OrdinalIgnoreCase);
        var window = new MainWindow
        {
            OpenExplorerSession = (profile, _, _, _) =>
            {
                var session = new FakeServerSession(profile, "16.0.4135");
                serverSessions[profile.Server] = session;
                return Task.FromResult<IServerSession>(session);
            }
        };
        window.Show();
        try
        {
            Update(window);
            var connectButton = FindButton(window, "ObjectExplorerConnect");
            await ConnectViaButton(window, connectButton, "srv01", "sa", "secret");
            await ConnectViaButton(window, connectButton, "srv02", "app", "secret");

            // Open a query editor against srv01.
            var tree = FindTree(window);
            var firstRoot = window.Explorer.Roots[0];
            var secondRoot = window.Explorer.Roots[1];
            tree.SelectedItem = firstRoot;
            Update(window);

            var dock = FindDock(window);
            window.Commands["NewQuery"].Execute(null);
            Update(window);
            var queryTab = Assert.IsType<Document>(dock.ActiveDockable);
            var queryState = queryTab.GetValue(QueryDocument.StateProperty)!;
            var querySession = Assert.IsType<FakeQuerySession>(queryState.Session);
            Assert.Equal("srv01", querySession.Server);
            Assert.False(querySession.Disposed);

            // Select a child folder of srv01 and disconnect via the toolbar button.
            tree.SelectedItem = firstRoot.Children[0];
            Update(window);
            var disconnectButton = FindButton(window, "ObjectExplorerDisconnect");
            Assert.True(disconnectButton.IsEffectivelyEnabled);
            PressButton(window, disconnectButton);
            Update(window);

            // No confirmation dialog opened; srv01 root removed and its OE session disposed.
            Assert.Empty(window.OwnedWindows);
            Assert.Equal([secondRoot], window.Explorer.Roots);
            Assert.True(serverSessions["srv01"].Disposed);
            Assert.False(serverSessions["srv02"].Disposed);

            // The open query editor for srv01 remains connected and can still execute.
            Assert.False(querySession.Disposed);
            Assert.Same(querySession, queryState.Session);
            Assert.IsType<QueryDocumentView>(queryTab.Content).Editor.Text = "SELECT 1;";
            await queryState.ExecuteAsync();
            Update(window);
            Assert.Equal(["SELECT 1;"], querySession.Sent);
            Assert.Equal("Query executed successfully.", queryState.Status);

            // srv02 stays usable in Object Explorer.
            tree.SelectedItem = secondRoot;
            Update(window);
            Assert.True(disconnectButton.IsEffectivelyEnabled);
            PressButton(window, FindButton(window, "ObjectExplorerRefresh"));
            Update(window);
            Assert.Equal(1, serverSessions["srv02"].RefreshCount);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task OE001_10_OnlyOneNodeCanBeSelectedAtATimeAndUpdatesCommandStates()
    {
        var window = new MainWindow
        {
            OpenExplorerSession = (profile, _, _, _) => Task.FromResult<IServerSession>(
                new FakeServerSession(profile, "16.0.4135"))
        };
        window.Show();
        try
        {
            Update(window);
            var tree = FindTree(window);
            Assert.Equal(SelectionMode.Single, tree.SelectionMode);

            var disconnectMenu = Assert.Single(window.GetVisualDescendants().OfType<Menu>()
                .SelectMany(Items), item => item.Name == "DisconnectObjectExplorer");
            var disconnectButton = FindButton(window, "ObjectExplorerDisconnect");
            var refreshButton = FindButton(window, "ObjectExplorerRefresh");
            Assert.False(disconnectMenu.Command!.CanExecute(null));
            Assert.False(disconnectButton.IsEffectivelyEnabled);
            Assert.False(refreshButton.IsEffectivelyEnabled);

            await ConnectViaButton(window, FindButton(window, "ObjectExplorerConnect"), "srv01", "sa", "secret");
            var root = Assert.Single(window.Explorer.Roots);
            Assert.True(disconnectMenu.Command.CanExecute(null));
            Assert.True(disconnectButton.IsEffectivelyEnabled);
            Assert.True(refreshButton.IsEffectivelyEnabled);
            Assert.Single(tree.SelectedItems);

            // Selecting another node replaces the previous selection; multiple selection is never allowed.
            tree.SelectedItem = root.Children[0];
            Update(window);
            Assert.Same(root.Children[0], tree.SelectedItem);
            Assert.Same(root.Children[0], window.Explorer.SelectedNode);
            Assert.Single(tree.SelectedItems);

            tree.SelectedItem = root.Children[1];
            Update(window);
            Assert.Same(root.Children[1], tree.SelectedItem);
            Assert.Same(root.Children[1], window.Explorer.SelectedNode);
            Assert.Single(tree.SelectedItems);

            // File -> Disconnect Object Explorer removes the server and disables Disconnect/Refresh again.
            disconnectMenu.Command.Execute(null);
            Update(window);
            Assert.Empty(window.Explorer.Roots);
            Assert.Empty(tree.SelectedItems);
            Assert.False(disconnectMenu.Command.CanExecute(null));
            Assert.False(disconnectButton.IsEffectivelyEnabled);
            Assert.False(refreshButton.IsEffectivelyEnabled);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task OE001_F5RefreshesSelectedServerWithoutCollapsingChildren()
    {
        FakeServerSession? session = null;
        var window = new MainWindow
        {
            OpenExplorerSession = (profile, _, _, _) =>
            {
                session = new FakeServerSession(profile, "16.0.4135");
                return Task.FromResult<IServerSession>(session);
            }
        };
        window.Show();
        try
        {
            Update(window);
            await ConnectViaButton(window, FindButton(window, "ObjectExplorerConnect"), "srv01", "sa", "secret");
            var root = Assert.Single(window.Explorer.Roots);
            var tree = FindTree(window);
            Assert.True(root.IsExpanded);

            session!.NextVersion = "16.0.4150";
            Assert.True(tree.Focus());
            window.KeyPress(Key.F5, RawInputModifiers.None, PhysicalKey.F5, null);
            window.KeyRelease(Key.F5, RawInputModifiers.None, PhysicalKey.F5, null);
            Update(window);

            Assert.Equal(1, session.RefreshCount);
            Assert.Equal("srv01 (SQL Server 16.0.4150 - sa)", root.Text);
            Assert.True(root.IsExpanded);
        }
        finally { window.Close(); }
    }

    private static Task ConnectViaButton(MainWindow window, Button button, string server, string login, string password) =>
        ConnectViaCommand(window, () => PressButton(window, button), server, login, password);

    private static async Task ConnectViaCommand(MainWindow window, Action trigger, string server, string login, string password)
    {
        trigger();
        Update(window);
        var dialog = Assert.IsType<ConnectDialog>(Assert.Single(window.OwnedWindows));
        Find<TextBox>(dialog, "ServerName").Text = server;
        Find<TextBox>(dialog, "Login").Text = login;
        Find<TextBox>(dialog, "Password").Text = password;
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        Click(Find<Button>(dialog, "Connect"));
        await WaitForDialogClose(window, dialog);
        Update(window);
    }

    private static async Task WaitForDialogClose(MainWindow window, Window dialog)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (dialog.IsVisible || window.OwnedWindows.Contains(dialog))
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, timeout.Token);
        }
    }

    private static TreeView FindTree(MainWindow window) =>
        Assert.Single(window.GetVisualDescendants().OfType<TreeView>(), tree => tree.Name == "ObjectExplorerTree");

    private static Button FindButton(MainWindow window, string name) =>
        Assert.Single(window.GetVisualDescendants().OfType<Button>(), button => button.Name == name);

    private static DocumentDock FindDock(MainWindow window)
    {
        var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
        return Assert.IsType<DocumentDock>(host.Factory!.FindDockable(host.Layout!, item => item.Id == "documents"));
    }

    private static T Find<T>(Window window, string name) where T : Control =>
        Assert.Single(window.GetLogicalDescendants().OfType<T>(), control => control.Name == name);

    private static IEnumerable<MenuItem> Items(ItemsControl menu)
    {
        foreach (var item in menu.Items.OfType<MenuItem>())
        {
            yield return item;
            foreach (var child in Items(item))
                yield return child;
        }
    }

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static void PressButton(Window window, Button button)
    {
        var center = button.TranslatePoint(new Avalonia.Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;
        window.MouseMove(center);
        window.MouseDown(center, MouseButton.Left);
        window.MouseUp(center, MouseButton.Left);
    }

    private static void Update(MainWindow window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private sealed class FakeServerSession : IServerSession
    {
        private int _nextSpid = 51;

        public FakeServerSession(ConnectionProfile profile, string version)
        {
            Profile = profile;
            Facts = new ServerFacts(profile.Server, version, profile.Login, Database: "master");
            NextVersion = version;
        }

        public ConnectionProfile Profile { get; }
        public ServerFacts Facts { get; private set; }
        public string NextVersion { get; set; }
        public int RefreshCount { get; private set; }
        public bool Disposed { get; private set; }

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(Disposed, this);
            RefreshCount++;
            Facts = Facts with { ProductVersion = NextVersion };
            return Task.FromResult(Facts);
        }

        public Task<IQuerySession> OpenQuerySessionAsync(CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(Disposed, this);
            return Task.FromResult<IQuerySession>(new FakeQuerySession(Profile.Server, Profile.Login, _nextSpid++));
        }

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class FakeQuerySession(string server, string login, int spid) : IQuerySession
    {
        public string Server => server;
        public string Login => login;
        public int Spid => spid;
        public string Database => "master";
        public bool Disposed { get; private set; }
        public List<string> Sent { get; } = [];

        public Task<IQuerySession> OpenSiblingAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IQuerySession>(new FakeQuerySession(server, login, spid + 1));

        public Task<BatchResult> ExecuteAsync(string sql, Action<BatchEvent> receive,
            CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(Disposed, this);
            Sent.Add(sql);
            receive(new BatchEvent.BatchEnd(true));
            return Task.FromResult(new BatchResult(BatchOutcome.Succeeded, true));
        }

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            return ValueTask.CompletedTask;
        }
    }
}
