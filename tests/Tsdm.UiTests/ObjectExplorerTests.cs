using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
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
                    "ObjectExplorerRefresh",
                    "ObjectExplorerGroupBySchema"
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

            var groupBySchema = Assert.IsType<ToggleButton>(buttons[6]);
            Assert.Equal("Group by schema", ToolTip.GetTip(groupBySchema));
            Assert.Equal("Group by schema", AutomationProperties.GetName(groupBySchema));
            Assert.False(groupBySchema.IsEffectivelyEnabled);
            Assert.False(groupBySchema.IsChecked);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task OE002_15_GroupBySchemaToggle_TablesShowsSchemaFoldersAndUnprefixedNames()
    {
        var tempDirectory = Path.Combine(Path.GetTempPath(), $"tsdm-o45-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDirectory);
        var paths = new AppPaths(tempDirectory, tempDirectory, tempDirectory, tempDirectory);

        try
        {
            var settings = new SettingsStore(paths, _ => { });
            DatabaseCatalogEntry[] catalog = [new("Sales", 5, "ONLINE", false, "MULTI_USER")];
            TableCatalogEntry[] tables =
            [
                new("dbo", "Orders", 101, IsMsShipped: false),
                new("HR", "Employee", 102, IsMsShipped: false),
                new("dbo", "Products", 103, IsMsShipped: false)
            ];

            var window = new MainWindow(settings: settings)
            {
                PasswordStore = new UnavailablePasswordStore(),
                OpenExplorerSession = (profile, _, _, _) => Task.FromResult<IServerSession>(
                    new DatabasesCatalogSession(profile, "16.0.4135.4", catalog, tables: tables))
            };
            window.Show();
            try
            {
                Update(window);
                var toggle = Assert.IsType<ToggleButton>(FindButton(window, "ObjectExplorerGroupBySchema"));
                Assert.False(toggle.IsEffectivelyEnabled);

                await ConnectViaButton(window, FindButton(window, "ObjectExplorerConnect"), "srv01", "sa", "secret");
                Update(window);
                Assert.True(toggle.IsEffectivelyEnabled);
                Assert.False(toggle.IsChecked);

                var root = Assert.Single(window.Explorer.Roots);
                var databases = root.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Databases);
                await window.Explorer.ExpandNodeAsync(databases);
                var sales = databases.Children.Single(child => child.DatabaseName == "Sales");
                await window.Explorer.ExpandNodeAsync(sales);
                var tablesFolder = sales.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Tables);
                await window.Explorer.ExpandNodeAsync(tablesFolder);
                Update(window);
                Assert.Contains(tablesFolder.Children, child => child.Text == "dbo.Orders");

                PressButton(window, toggle);
                await FlushAsync(window);
                Update(window);

                Assert.True(window.Explorer.GroupBySchema);
                Assert.True(toggle.IsChecked);
                var schemaFolders = tablesFolder.Children
                    .Where(child => child.FolderKind == ObjectExplorerFolderKind.SchemaGroup)
                    .ToArray();
                Assert.Equal(["dbo", "HR"], schemaFolders.Select(folder => folder.Text));
                Assert.Equal(["Orders", "Products"], schemaFolders[0].Children.Select(child => child.Text));
                Assert.Equal(["Employee"], schemaFolders[1].Children.Select(child => child.Text));
                Assert.DoesNotContain(tablesFolder.Children, child => child.Text.Contains('.', StringComparison.Ordinal));

                // The toggle is session state; the saved default is unchanged.
                Assert.False(settings.Get(SettingsStore.ObjectExplorerGroupBySchema));

                PressButton(window, toggle);
                await FlushAsync(window);
                Update(window);
                Assert.False(window.Explorer.GroupBySchema);
                Assert.False(toggle.IsChecked);
                Assert.Contains(tablesFolder.Children, child => child.Text == "HR.Employee");

                // Saving the Options default (DLG-010 > Object Explorer > General) sets the toggle.
                settings.Set(SettingsStore.ObjectExplorerGroupBySchema, true);
                Update(window);
                await FlushAsync(window);
                Update(window);
                Assert.True(toggle.IsChecked);
                Assert.Contains(tablesFolder.Children, child => child.FolderKind == ObjectExplorerFolderKind.SchemaGroup);
            }
            finally
            {
                window.Close();
            }

            // The saved default applies to a new Object Explorer view after restart.
            var reloadedSettings = new SettingsStore(paths, _ => { });
            reloadedSettings.Reload();
            var restartedWindow = new MainWindow(settings: reloadedSettings);
            restartedWindow.Show();
            try
            {
                Update(restartedWindow);
                Assert.True(restartedWindow.Explorer.GroupBySchema);
                var toggle = Assert.IsType<ToggleButton>(FindButton(restartedWindow, "ObjectExplorerGroupBySchema"));
                Assert.True(toggle.IsChecked);
            }
            finally
            {
                restartedWindow.Close();
            }
        }
        finally
        {
            if (Directory.Exists(tempDirectory))
                Directory.Delete(tempDirectory, recursive: true);
        }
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
            Assert.Equal(["Databases", "Security", "Server Objects", "Management", "XEvent Profiler"],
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

    [AvaloniaFact]
    public async Task OE001_1_StopBeforeFirstRow_KeepsChevronVisibleDiscardsLateCallbacksAndStartsFreshLoad()
    {
        ControlledServerSession? session = null;
        var window = new MainWindow
        {
            OpenExplorerSession = (profile, _, _, _) =>
            {
                session = new ControlledServerSession(profile, "16.0.4135");
                return Task.FromResult<IServerSession>(session);
            }
        };
        window.Show();
        try
        {
            Update(window);
            await ConnectViaButton(window, FindButton(window, "ObjectExplorerConnect"), "srv01", "sa", "secret");
            var tree = FindTree(window);
            var databases = window.Explorer.Roots[0].Children[0];
            var dbItem = FindTreeItem(tree, databases);
            var chevron = FindChevron(dbItem);
            var stopButton = FindButton(window, "ObjectExplorerStop");

            Assert.True(chevron.IsVisible);
            Assert.False(stopButton.IsEffectivelyEnabled);

            // Expand Databases via the chevron.
            PressButton(window, chevron);
            Update(window);

            var attempt1 = Assert.Single(session!.Requests);
            Assert.Equal("Databases (expanding...)", databases.Text);
            Assert.Empty(databases.Children);
            Assert.True(chevron.IsVisible);
            Assert.True(stopButton.IsEffectivelyEnabled);

            // Stop before any row arrives.
            PressButton(window, stopButton);
            Update(window);

            Assert.True(attempt1.CancellationToken.IsCancellationRequested);
            Assert.False(stopButton.IsEffectivelyEnabled);
            Assert.Equal("Databases", databases.Text);
            Assert.False(databases.IsExpanded);
            Assert.True(databases.ShowExpander);
            Assert.True(chevron.IsVisible);

            // Deliver old rows and completion after Stop: both are discarded.
            attempt1.Emit(new ObjectExplorerNodeDescriptor("Database:Stale", "Stale", ObjectExplorerNodeKind.Database));
            attempt1.Complete();
            await attempt1.Task;
            await FlushAsync(window);

            Assert.Empty(databases.Children);
            Assert.False(stopButton.IsEffectivelyEnabled);
            Assert.True(databases.ShowExpander);
            Assert.True(chevron.IsVisible);

            // Expanding again (via Right arrow) starts a fresh load.
            tree.SelectedItem = databases;
            Assert.True(tree.Focus());
            Update(window);
            window.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
            window.KeyRelease(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
            Update(window);

            Assert.Equal(2, session.Requests.Count);
            var attempt2 = session.Requests[1];
            Assert.True(stopButton.IsEffectivelyEnabled);
            Assert.Equal("Databases (expanding...)", databases.Text);

            attempt2.Emit(new ObjectExplorerNodeDescriptor("Database:Sales", "Sales", ObjectExplorerNodeKind.Database));
            attempt2.Complete();
            await attempt2.Task;
            await WaitUntilAsync(window, () => !databases.IsLoading);

            Assert.False(stopButton.IsEffectivelyEnabled);
            Assert.Equal("Databases", databases.Text);
            Assert.Equal(["Sales"], databases.Children.Select(child => child.Text));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task OE001_5_ExpandingDatabasesRunsOneQueryShowsExpandingSuffixWithoutPlaceholderChild()
    {
        ControlledServerSession? session = null;
        var window = new MainWindow
        {
            OpenExplorerSession = (profile, _, _, _) =>
            {
                session = new ControlledServerSession(profile, "16.0.4135");
                return Task.FromResult<IServerSession>(session);
            }
        };
        window.Show();
        try
        {
            Update(window);
            await ConnectViaButton(window, FindButton(window, "ObjectExplorerConnect"), "srv01", "sa", "secret");
            var tree = FindTree(window);
            var databases = window.Explorer.Roots[0].Children[0];
            var dbItem = FindTreeItem(tree, databases);
            var chevron = FindChevron(dbItem);

            PressButton(window, chevron);
            Update(window);

            var request = Assert.Single(session!.Requests);
            Assert.Equal("Databases (expanding...)", databases.Text);
            Assert.Equal("Databases (expanding...)", AutomationProperties.GetName(dbItem));
            Assert.Empty(databases.Children);
            Assert.True(FindButton(window, "ObjectExplorerStop").IsEffectivelyEnabled);

            request.Emit(new ObjectExplorerNodeDescriptor("Database:Sales", "Sales", ObjectExplorerNodeKind.Database));
            request.Complete();
            await request.Task;
            await WaitUntilAsync(window, () => !databases.IsLoading);

            Assert.Equal("Databases", databases.Text);
            Assert.Equal(["Sales"], databases.Children.Select(child => child.Text));
            Assert.False(FindButton(window, "ObjectExplorerStop").IsEffectivelyEnabled);

            // Collapse and re-expand does not query again.
            databases.IsExpanded = false;
            Update(window);
            databases.IsExpanded = true;
            Update(window);
            Assert.Single(session.Requests);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task OE001_6_StopDuringLongExpansionCancelsAndLeavesPartialList()
    {
        ControlledServerSession? session = null;
        var window = new MainWindow
        {
            OpenExplorerSession = (profile, _, _, _) =>
            {
                session = new ControlledServerSession(profile, "16.0.4135");
                return Task.FromResult<IServerSession>(session);
            }
        };
        window.Show();
        try
        {
            Update(window);
            await ConnectViaButton(window, FindButton(window, "ObjectExplorerConnect"), "srv01", "sa", "secret");
            var databases = window.Explorer.Roots[0].Children[0];
            var stopButton = FindButton(window, "ObjectExplorerStop");

            databases.IsExpanded = true;
            Update(window);

            var request = Assert.Single(session!.Requests);
            request.Emit(new ObjectExplorerNodeDescriptor("Database:Alpha", "Alpha", ObjectExplorerNodeKind.Database));
            request.Emit(new ObjectExplorerNodeDescriptor("Database:Beta", "Beta", ObjectExplorerNodeKind.Database));
            Update(window);

            PressButton(window, stopButton);
            Update(window);

            Assert.True(request.CancellationToken.IsCancellationRequested);
            Assert.False(stopButton.IsEffectivelyEnabled);
            Assert.True(databases.IsExpanded);
            Assert.Equal(["Alpha", "Beta"], databases.Children.Select(child => child.Text));

            // Rows arriving after Stop are ignored.
            request.Emit(new ObjectExplorerNodeDescriptor("Database:Gamma", "Gamma", ObjectExplorerNodeKind.Database));
            request.Cancel();
            try { await request.Task; } catch (OperationCanceledException) { }
            Update(window);

            Assert.Equal(["Alpha", "Beta"], databases.Children.Select(child => child.Text));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task OE001_7_CreatingTableInQueryEditorDoesNotChangeTreeUntilRefreshOnTables()
    {
        var tables = new List<string> { "dbo.Customer" };
        var window = new MainWindow
        {
            OpenExplorerSession = (profile, _, _, _) => Task.FromResult<IServerSession>(
                new CatalogBackedServerSession(profile, "16.0.4135", tables))
        };
        window.Show();
        try
        {
            Update(window);
            await ConnectViaButton(window, FindButton(window, "ObjectExplorerConnect"), "srv01", "sa", "secret");
            var tree = FindTree(window);
            var databases = window.Explorer.Roots[0].Children[0];
            databases.IsExpanded = true;
            Update(window);

            var sales = Assert.Single(databases.Children, child => child.Text == "Sales");
            sales.IsExpanded = true;
            Update(window);

            var tablesFolder = Assert.Single(sales.Children, child => child.Text == "Tables");
            tablesFolder.IsExpanded = true;
            Update(window);
            Assert.Equal(["dbo.Customer"], tablesFolder.Children.Select(child => child.Text));

            // Execute CREATE TABLE in a query editor connected to the same server.
            var dock = FindDock(window);
            window.Commands["NewQuery"].Execute(null);
            Update(window);
            var queryTab = Assert.IsType<Document>(dock.ActiveDockable);
            var queryState = queryTab.GetValue(QueryDocument.StateProperty)!;
            Assert.IsType<QueryDocumentView>(queryTab.Content).Editor.Text = "CREATE TABLE dbo.Orders (Id int);";
            await queryState.ExecuteAsync();
            Update(window);

            // Tree does not change automatically.
            Assert.Equal(["dbo.Customer"], tablesFolder.Children.Select(child => child.Text));

            // Refresh on Tables shows the newly created table.
            tree.SelectedItem = tablesFolder;
            Update(window);
            PressButton(window, FindButton(window, "ObjectExplorerRefresh"));
            Update(window);

            Assert.Equal(["dbo.Customer", "dbo.Orders"], tablesFolder.Children.Select(child => child.Text));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task OE001_8_F5OnFolderReloadsAndKeepsExpandedChildrenExpanded()
    {
        var tables = new List<string> { "dbo.Customer" };
        var window = new MainWindow
        {
            OpenExplorerSession = (profile, _, _, _) => Task.FromResult<IServerSession>(
                new CatalogBackedServerSession(profile, "16.0.4135", tables, includeArchive: true))
        };
        window.Show();
        try
        {
            Update(window);
            await ConnectViaButton(window, FindButton(window, "ObjectExplorerConnect"), "srv01", "sa", "secret");
            var tree = FindTree(window);
            var databases = window.Explorer.Roots[0].Children[0];
            databases.IsExpanded = true;
            Update(window);

            var sales = Assert.Single(databases.Children, child => child.Text == "Sales");
            var archive = Assert.Single(databases.Children, child => child.Text == "Archive");
            sales.IsExpanded = true;
            Update(window);
            var tablesFolder = Assert.Single(sales.Children, child => child.Text == "Tables");
            tablesFolder.IsExpanded = true;
            Update(window);
            Assert.False(archive.IsExpanded);

            tables.Add("dbo.Orders");
            tree.SelectedItem = databases;
            Assert.True(tree.Focus());
            Update(window);

            window.KeyPress(Key.F5, RawInputModifiers.None, PhysicalKey.F5, null);
            window.KeyRelease(Key.F5, RawInputModifiers.None, PhysicalKey.F5, null);
            Update(window);

            var refreshedSales = Assert.Single(databases.Children, child => child.Text == "Sales");
            var refreshedArchive = Assert.Single(databases.Children, child => child.Text == "Archive");
            Assert.True(refreshedSales.IsExpanded);
            Assert.False(refreshedArchive.IsExpanded);

            var refreshedTables = Assert.Single(refreshedSales.Children, child => child.Text == "Tables");
            Assert.True(refreshedTables.IsExpanded);
            Assert.Equal(["dbo.Customer", "dbo.Orders"], refreshedTables.Children.Select(child => child.Text));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task OE002_1_RefreshDuringDelayedFirstLoad_ShowsOnlyRefreshedChildrenAndOnlyEmptyCurrentLoadHidesChevron()
    {
        ControlledServerSession? session = null;
        var window = new MainWindow
        {
            OpenExplorerSession = (profile, _, _, _) =>
            {
                session = new ControlledServerSession(profile, "16.0.4135");
                return Task.FromResult<IServerSession>(session);
            }
        };
        window.Show();
        try
        {
            Update(window);
            await ConnectViaButton(window, FindButton(window, "ObjectExplorerConnect"), "srv01", "sa", "secret");
            var tree = FindTree(window);
            var databases = window.Explorer.Roots[0].Children[0];
            var dbItem = FindTreeItem(tree, databases);
            var dbChevron = FindChevron(dbItem);

            // Start delayed first load on Databases.
            databases.IsExpanded = true;
            tree.SelectedItem = databases;
            Update(window);
            var firstAttempt = Assert.Single(session!.Requests);

            // Trigger Refresh while the first load is still delayed.
            PressButton(window, FindButton(window, "ObjectExplorerRefresh"));
            Update(window);
            Assert.Equal(2, session.Requests.Count);
            var refreshedAttempt = session.Requests[1];

            // Deliver old children and completion after Refresh: ignored.
            firstAttempt.Emit(new ObjectExplorerNodeDescriptor("Database:OldDb", "OldDb", ObjectExplorerNodeKind.Database));
            firstAttempt.Complete();
            await firstAttempt.Task;
            await FlushAsync(window);

            Assert.Empty(databases.Children);
            Assert.True(dbChevron.IsVisible);
            Assert.True(FindButton(window, "ObjectExplorerStop").IsEffectivelyEnabled);

            // Deliver refreshed children and completion: only refreshed children appear.
            refreshedAttempt.Emit(new ObjectExplorerNodeDescriptor("Database:RefreshedDb", "RefreshedDb", ObjectExplorerNodeKind.Database));
            refreshedAttempt.Complete();
            await refreshedAttempt.Task;
            await WaitUntilAsync(window, () => !databases.IsLoading);

            Assert.Equal(["RefreshedDb"], databases.Children.Select(child => child.Text));
            Assert.True(dbChevron.IsVisible);

            // On an empty folder, an old empty completion must NOT hide the chevron; only the current empty load does.
            var security = window.Explorer.Roots[0].Children[1];
            var securityItem = FindTreeItem(tree, security);
            var securityChevron = FindChevron(securityItem);
            Assert.True(securityChevron.IsVisible);

            security.IsExpanded = true;
            tree.SelectedItem = security;
            Update(window);
            var emptyOld = session.Requests[^1];

            PressButton(window, FindButton(window, "ObjectExplorerRefresh"));
            Update(window);
            var emptyCurrent = session.Requests[^1];

            emptyOld.Complete();
            await emptyOld.Task;
            await FlushAsync(window);
            Assert.True(security.ShowExpander);
            Assert.True(securityChevron.IsVisible);

            emptyCurrent.Complete();
            await emptyCurrent.Task;
            await WaitUntilAsync(window, () => !security.IsLoading);
            Assert.False(security.ShowExpander);
            Assert.False(security.IsExpanded);
            Assert.False(securityChevron.IsVisible);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task OE002_3_4_9_10_DatabasesFolderShowsHierarchyStateSuffixesAndOfflineRestriction()
    {
        DatabaseCatalogEntry[] catalog =
        [
            new("master", 1, "ONLINE", false, "MULTI_USER"),
            new("tempdb", 2, "ONLINE", false, "MULTI_USER"),
            new("model", 3, "ONLINE", false, "MULTI_USER"),
            new("msdb", 4, "ONLINE", false, "MULTI_USER"),
            new("Sales_Snap", 10, "ONLINE", true, "MULTI_USER", SourceDatabaseId: 5),
            new("Sales", 5, "ONLINE", false, "MULTI_USER"),
            new("Archive", 6, "ONLINE", true, "MULTI_USER"),
            new("Legacy", 7, "OFFLINE", false, "MULTI_USER"),
            new("billing", 8, "ONLINE", false, "MULTI_USER"),
            new("Restricted", 9, "ONLINE", false, "MULTI_USER")
        ];

        var window = new MainWindow
        {
            OpenExplorerSession = (profile, _, _, _) => Task.FromResult<IServerSession>(
                new DatabasesCatalogSession(profile, "16.0.4135", catalog, inaccessibleDatabases: ["Restricted"]))
        };
        window.Show();
        try
        {
            Update(window);
            await ConnectViaButton(window, FindButton(window, "ObjectExplorerConnect"), "srv01", "sa", "secret");
            var tree = FindTree(window);
            var databases = window.Explorer.Roots[0].Children[0];

            // OE-002 #3: System Databases, Database Snapshots, then user databases A-Z.
            databases.IsExpanded = true;
            await WaitUntilAsync(window, () => !databases.IsLoading);
            Assert.Equal(
                [
                    "System Databases",
                    "Database Snapshots",
                    "Archive (Read-Only)",
                    "billing",
                    "Legacy (Offline)",
                    "Restricted",
                    "Sales"
                ],
                databases.Children.Select(child => child.Text));

            // System Databases shows master, model, msdb, tempdb.
            var systemFolder = databases.Children[0];
            systemFolder.IsExpanded = true;
            await WaitUntilAsync(window, () => !systemFolder.IsLoading);
            Assert.Equal(["master", "model", "msdb", "tempdb"],
                systemFolder.Children.Select(child => child.Text));

            // Database Snapshots shows snapshots without (Read-Only).
            var snapshotsFolder = databases.Children[1];
            snapshotsFolder.IsExpanded = true;
            await WaitUntilAsync(window, () => !snapshotsFolder.IsLoading);
            var snapshot = Assert.Single(snapshotsFolder.Children);
            Assert.Equal("Sales_Snap", snapshot.Text);
            Assert.Equal(ObjectExplorerNodeKind.DatabaseSnapshot, snapshot.Kind);

            // OE-002 #10: Read-only database shows (Read-Only) and expands to the 6 folders.
            var archive = databases.Children.Single(child => child.DatabaseName == "Archive");
            Assert.Equal("Archive (Read-Only)", archive.Text);
            Assert.Equal(ObjectExplorerNodeKind.ReadOnlyDatabase, archive.Kind);
            archive.IsExpanded = true;
            await WaitUntilAsync(window, () => !archive.IsLoading);
            Assert.Equal(
                ["Tables", "Views", "Synonyms", "Programmability", "Storage", "Security"],
                archive.Children.Select(child => child.Text));

            // OE-002 #4: User database shows Tables, Views, Synonyms, Programmability, Storage, Security in order.
            var sales = databases.Children.Single(child => child.DatabaseName == "Sales");
            sales.IsExpanded = true;
            await WaitUntilAsync(window, () => !sales.IsLoading);
            Assert.Equal(
                ["Tables", "Views", "Synonyms", "Programmability", "Storage", "Security"],
                sales.Children.Select(child => child.Text));

            tree.SelectedItem = sales.Children[0]; // Tables
            Update(window);
            Assert.True(window.Explorer.CanFilter);
            tree.SelectedItem = sales.Children[3]; // Programmability
            Update(window);
            Assert.False(window.Explorer.CanFilter);

            // OE-002 #9: Offline database shows (Offline), hides chevron, and cannot be expanded.
            var legacy = databases.Children.Single(child => child.DatabaseName == "Legacy");
            var legacyItem = FindTreeItem(tree, legacy);
            var legacyChevron = FindChevron(legacyItem);
            Assert.Equal("Legacy (Offline)", legacy.Text);
            Assert.Equal("Legacy (Offline)", AutomationProperties.GetName(legacyItem));
            Assert.Equal(ObjectExplorerNodeKind.OfflineDatabase, legacy.Kind);
            Assert.False(legacy.ShowExpander);
            Assert.False(legacyChevron.IsVisible);

            tree.SelectedItem = legacy;
            Assert.True(tree.Focus());
            Update(window);
            window.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
            window.KeyRelease(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
            window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            Update(window);
            Assert.False(legacy.IsExpanded);
            Assert.Empty(legacy.Children);

            // OE-002 §7 #3: Expanding an inaccessible database shows an error dialog and stays collapsed.
            var restricted = databases.Children.Single(child => child.DatabaseName == "Restricted");
            restricted.IsExpanded = true;
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<ErrorDialog>().Any());
            var errorDialog = Assert.Single(window.OwnedWindows.OfType<ErrorDialog>());
            Assert.Contains(
                errorDialog.GetVisualDescendants().OfType<TextBlock>(),
                block => block.Text?.Contains("The database Restricted is not accessible.", StringComparison.Ordinal) == true);
            errorDialog.Close();
            Update(window);
            Assert.False(restricted.IsExpanded);
            Assert.True(restricted.ShowExpander);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task OE002_8_12_TablesAndViewsFoldersShowSubfoldersUserObjectsIconsAndFilterStates()
    {
        DatabaseCatalogEntry[] databases =
        [
            new("Sales", 5, "ONLINE", false, "MULTI_USER")
        ];
        TableCatalogEntry[] tables =
        [
            new("dbo", "spt_monitor", 10, IsMsShipped: true),
            new("dbo", "Documents", 11, IsMsShipped: false, IsFileTable: true),
            new("ext", "RemoteOrders", 12, IsMsShipped: false, IsExternal: true),
            new("graph", "Person", 13, IsMsShipped: false, IsNode: true),
            new("graph", "Follows", 14, IsMsShipped: false, IsEdge: true),
            new("Sales", "Orders", 20, IsMsShipped: false),
            new("dbo", "Customer", 21, IsMsShipped: false),
            new("dbo", "PriceHistory", 22, IsMsShipped: false, TemporalType: TableCatalogEntry.SystemVersionedTemporalType)
        ];
        ViewCatalogEntry[] views =
        [
            new("sys", "tables", 30, IsMsShipped: true),
            new("INFORMATION_SCHEMA", "VIEWS", 31, IsMsShipped: true),
            new("Sales", "vOrderTotals", 40, IsMsShipped: false),
            new("dbo", "vActiveCustomers", 41, IsMsShipped: false)
        ];

        var window = new MainWindow
        {
            OpenExplorerSession = (profile, _, _, _) => Task.FromResult<IServerSession>(
                new DatabasesCatalogSession(profile, "16.0.4135", databases, tables: tables, views: views))
        };
        window.Show();
        try
        {
            Update(window);
            await ConnectViaButton(window, FindButton(window, "ObjectExplorerConnect"), "srv01", "sa", "secret");
            var tree = FindTree(window);
            var databasesFolder = window.Explorer.Roots[0].Children[0];
            databasesFolder.IsExpanded = true;
            await WaitUntilAsync(window, () => !databasesFolder.IsLoading);

            var sales = databasesFolder.Children.Single(child => child.DatabaseName == "Sales");
            sales.IsExpanded = true;
            await WaitUntilAsync(window, () => !sales.IsLoading);

            // OE-002 #8 & #12: Tables shows System Tables, FileTables, External Tables, Graph Tables before user tables.
            var tablesFolder = sales.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Tables);
            tablesFolder.IsExpanded = true;
            await WaitUntilAsync(window, () => !tablesFolder.IsLoading);

            Assert.Equal(
                [
                    "System Tables",
                    "FileTables",
                    "External Tables",
                    "Graph Tables",
                    "dbo.Customer",
                    "dbo.PriceHistory",
                    "Sales.Orders"
                ],
                tablesFolder.Children.Select(child => child.Text));

            var systemTables = tablesFolder.Children[0];
            var fileTables = tablesFolder.Children[1];
            var externalTables = tablesFolder.Children[2];
            var graphTables = tablesFolder.Children[3];

            // System tables appear only under System Tables with the SystemTable icon.
            Assert.DoesNotContain(tablesFolder.Children, child => child.Text == "dbo.spt_monitor");
            systemTables.IsExpanded = true;
            await WaitUntilAsync(window, () => !systemTables.IsLoading);
            var sysTable = Assert.Single(systemTables.Children);
            Assert.Equal("dbo.spt_monitor", sysTable.Text);
            Assert.Equal(ObjectExplorerNodeKind.SystemTable, sysTable.Kind);

            // Filter button enabled on System Tables, disabled on FileTables/External/Graph and table nodes.
            tree.SelectedItem = systemTables;
            Update(window);
            Assert.True(window.Explorer.CanFilter);

            tree.SelectedItem = graphTables;
            Update(window);
            Assert.False(window.Explorer.CanFilter);

            // Graph Tables lists node and edge tables with GraphTable icon.
            graphTables.IsExpanded = true;
            await WaitUntilAsync(window, () => !graphTables.IsLoading);
            Assert.Equal(["graph.Follows", "graph.Person"],
                graphTables.Children.Select(child => child.Text));
            Assert.All(graphTables.Children, child => Assert.Equal(ObjectExplorerNodeKind.GraphTable, child.Kind));

            // FileTables and External Tables show their respective objects.
            fileTables.IsExpanded = true;
            await WaitUntilAsync(window, () => !fileTables.IsLoading);
            Assert.Equal(["dbo.Documents"], fileTables.Children.Select(child => child.Text));

            externalTables.IsExpanded = true;
            await WaitUntilAsync(window, () => !externalTables.IsLoading);
            Assert.Equal(["ext.RemoteOrders"], externalTables.Children.Select(child => child.Text));

            // Temporal table uses TemporalTable icon and expands to its 6 child folders.
            var temporal = tablesFolder.Children.Single(child => child.Text == "dbo.PriceHistory");
            Assert.Equal(ObjectExplorerNodeKind.TemporalTable, temporal.Kind);
            temporal.IsExpanded = true;
            await WaitUntilAsync(window, () => !temporal.IsLoading);
            Assert.Equal(
                ["Columns", "Keys", "Constraints", "Triggers", "Indexes", "Statistics"],
                temporal.Children.Select(child => child.Text));

            // Views shows System Views first, then user views A-Z.
            var viewsFolder = sales.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Views);
            viewsFolder.IsExpanded = true;
            await WaitUntilAsync(window, () => !viewsFolder.IsLoading);
            Assert.Equal(
                ["System Views", "dbo.vActiveCustomers", "Sales.vOrderTotals"],
                viewsFolder.Children.Select(child => child.Text));

            var systemViews = viewsFolder.Children[0];
            tree.SelectedItem = systemViews;
            Update(window);
            Assert.True(window.Explorer.CanFilter);

            systemViews.IsExpanded = true;
            await WaitUntilAsync(window, () => !systemViews.IsLoading);
            Assert.Equal(
                ["INFORMATION_SCHEMA.VIEWS", "sys.tables"],
                systemViews.Children.Select(child => child.Text));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task OE002_13_ConnectingTo13xEngineShowsMinimumVersionBanner()
    {
        var app = Assert.IsType<DesktopApp>(Application.Current);
        var originalTheme = app.SelectedTheme;
        var window = new MainWindow
        {
            OpenExplorerSession = (profile, _, _, _) =>
            {
                var version = profile.Server.Contains("2016", StringComparison.Ordinal)
                    ? "13.0.6300.2"
                    : "14.0.3465.1";
                return Task.FromResult<IServerSession>(new FakeServerSession(profile, version));
            }
        };
        window.Show();
        try
        {
            app.SelectTheme(Avalonia.Styling.ThemeVariant.Light);
            Update(window);

            var banner = Assert.Single(window.GetVisualDescendants().OfType<Border>(),
                control => control.Name == "ObjectExplorerMinimumVersionBanner");
            var bannerText = Assert.Single(window.GetVisualDescendants().OfType<TextBlock>(),
                control => control.Name == "ObjectExplorerMinimumVersionBannerText");
            var tree = FindTree(window);
            const string expectedMessage =
                "This server version is older than the minimum supported (14.0); some features may not work.";

            Assert.False(banner.IsVisible);
            Assert.Equal(expectedMessage, bannerText.Text);
            Assert.Equal(expectedMessage, AutomationProperties.GetName(banner));

            // Supported 14.0 engine keeps the banner hidden.
            var connectButton = FindButton(window, "ObjectExplorerConnect");
            await ConnectViaButton(window, connectButton, "sql2017", "sa", "secret");
            Assert.False(banner.IsVisible);

            // Legacy 13.x engine succeeds without adapting folders and reveals the yellow banner above the tree.
            await ConnectViaButton(window, connectButton, "sql2016", "sa", "secret");
            Assert.True(banner.IsVisible);
            Assert.Equal(2, window.Explorer.Roots.Count);
            var legacyRoot = window.Explorer.Roots[1];
            Assert.Equal("sql2016 (SQL Server 13.0.6300.2 - sa)", legacyRoot.Text);
            Assert.Equal(["Databases", "Security", "Server Objects", "Management", "XEvent Profiler"],
                legacyRoot.Children.Select(child => child.Text));

            var bannerTop = banner.TranslatePoint(new Point(0, 0), window)!.Value.Y;
            var treeTop = tree.TranslatePoint(new Point(0, 0), window)!.Value.Y;
            Assert.True(bannerTop < treeTop, $"Expected banner ({bannerTop}) above tree ({treeTop}).");

            var lightBackground = Assert.IsAssignableFrom<Avalonia.Media.ISolidColorBrush>(banner.Background).Color;
            app.SelectTheme(Avalonia.Styling.ThemeVariant.Dark);
            Update(window);
            var darkBackground = Assert.IsAssignableFrom<Avalonia.Media.ISolidColorBrush>(banner.Background).Color;
            Assert.NotEqual(lightBackground, darkBackground);

            // Disconnecting the 13.x server hides the banner while the 14.0 server stays connected.
            tree.SelectedItem = legacyRoot;
            Update(window);
            PressButton(window, FindButton(window, "ObjectExplorerDisconnect"));
            Update(window);

            Assert.Single(window.Explorer.Roots);
            Assert.False(banner.IsVisible);
        }
        finally
        {
            window.Close();
            app.SelectTheme(originalTheme);
        }
    }

    [AvaloniaFact]
    public async Task OE002_2_ServerSecurityShowsLoginsServerRolesAndCredentialsPerServerRoot()
    {
        var window = new MainWindow
        {
            OpenExplorerSession = (profile, _, _, _) =>
            {
                if (string.Equals(profile.Server, "srv01", StringComparison.OrdinalIgnoreCase))
                {
                    return Task.FromResult<IServerSession>(new DatabasesCatalogSession(
                        profile,
                        "16.0.4135",
                        [],
                        logins:
                        [
                            new("sa", 1, "S", IsDisabled: true),
                            new("app_user", 10, "S", IsDisabled: false)
                        ],
                        serverRoles:
                        [
                            new("sysadmin", 3, IsFixedRole: true),
                            new("AppAuditor", 20, IsFixedRole: false)
                        ],
                        credentials:
                        [
                            new("BackupCred", 1)
                        ]));
                }

                return Task.FromResult<IServerSession>(new DatabasesCatalogSession(
                    profile,
                    "17.0.1000",
                    [],
                    logins: [new("srv02_login", 11, "S", IsDisabled: false)],
                    serverRoles: [new("public", 2, IsFixedRole: true)],
                    credentials: []));
            }
        };

        window.Show();
        Update(window);

        try
        {
            var connectButton = FindButton(window, "ObjectExplorerConnect");
            await ConnectViaButton(window, connectButton, "srv01", "sa", "secret");
            await ConnectViaButton(window, connectButton, "srv02", "sa", "secret");

            var root1 = window.Explorer.Roots[0];
            var root2 = window.Explorer.Roots[1];

            // OE-002 #2: Server root shows Databases, Security, Server Objects, Management in order.
            Assert.Equal(
                ["Databases", "Security", "Server Objects", "Management", "XEvent Profiler"],
                root1.Children.Select(child => child.Text));

            var security1 = root1.Children[1];
            await window.Explorer.ExpandNodeAsync(security1);
            Update(window);

            Assert.Equal(["Logins", "Server Roles", "Credentials"],
                security1.Children.Select(child => child.Text));

            var logins1 = security1.Children[0];
            var roles1 = security1.Children[1];
            var credentials1 = security1.Children[2];

            var tree = FindTree(window);
            tree.SelectedItem = security1;
            Update(window);
            Assert.False(window.Explorer.CanFilter);

            tree.SelectedItem = logins1;
            Update(window);
            Assert.True(window.Explorer.CanFilter);

            tree.SelectedItem = roles1;
            Update(window);
            Assert.True(window.Explorer.CanFilter);

            tree.SelectedItem = credentials1;
            Update(window);
            Assert.False(window.Explorer.CanFilter);

            await window.Explorer.ExpandNodeAsync(logins1);
            await window.Explorer.ExpandNodeAsync(roles1);
            await window.Explorer.ExpandNodeAsync(credentials1);
            Update(window);

            Assert.Equal(["app_user", "sa"], logins1.Children.Select(child => child.Text));
            Assert.Equal(ObjectExplorerNodeKind.Login, logins1.Children[0].Kind);
            Assert.Equal(ObjectExplorerNodeKind.DisabledLogin, logins1.Children[1].Kind);
            Assert.Equal(["AppAuditor", "sysadmin"], roles1.Children.Select(child => child.Text));
            Assert.Equal(["BackupCred"], credentials1.Children.Select(child => child.Text));

            Assert.NotNull(FindTreeItem(tree, logins1.Children[0]));
            Assert.NotNull(FindTreeItem(tree, roles1.Children[0]));
            Assert.NotNull(FindTreeItem(tree, credentials1.Children[0]));

            // Second server root keeps its own security collections independently.
            var security2 = root2.Children[1];
            await window.Explorer.ExpandNodeAsync(security2);
            await window.Explorer.ExpandNodeAsync(security2.Children[0]);
            await window.Explorer.ExpandNodeAsync(security2.Children[1]);
            await window.Explorer.ExpandNodeAsync(security2.Children[2]);
            Update(window);

            Assert.Equal(["srv02_login"], security2.Children[0].Children.Select(child => child.Text));
            Assert.Equal(["public"], security2.Children[1].Children.Select(child => child.Text));
            Assert.Empty(security2.Children[2].Children);
            Assert.False(security2.Children[2].ShowExpander);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE002_14_ProgrammabilityRendersProceduresFunctionsAndParametersInTree()
    {
        DatabaseCatalogEntry[] catalog =
        [
            new("Sales", 5, "ONLINE", IsReadOnly: false, "MULTI_USER")
        ];
        StoredProcedureCatalogEntry[] procedures =
        [
            new("dbo", "GetCustomerOrders", 100, IsMsShipped: false),
            new("sys", "sp_who", 101, IsMsShipped: true)
        ];
        FunctionCatalogEntry[] functions =
        [
            new("dbo", "CalcTotal", 200, "FN"),
            new("dbo", "GetItems", 201, "IF")
        ];
        var parameters = new Dictionary<int, (ParameterCatalogEntry[], string?)>
        {
            [100] = (
                [
                    new("@CustomerId", 1, "int", null, 4, 10, 0, IsTypedXml: false, IsOutput: false, HasDefaultValue: false),
                    new("@From", 2, "datetime", null, 8, 23, 3, IsTypedXml: false, IsOutput: false, HasDefaultValue: false),
                    new("@Count", 3, "int", null, 4, 10, 0, IsTypedXml: false, IsOutput: true, HasDefaultValue: false)
                ],
                "CREATE PROCEDURE dbo.GetCustomerOrders @CustomerId int, @From datetime = NULL, @Count int OUTPUT AS SET @Count = 0;"),
            [200] = (
                [
                    new("", 0, "decimal", null, 9, 18, 4, IsTypedXml: false, IsOutput: true, HasDefaultValue: false),
                    new("@Qty", 1, "int", null, 4, 10, 0, IsTypedXml: false, IsOutput: false, HasDefaultValue: false)
                ],
                "CREATE FUNCTION dbo.CalcTotal(@Qty int) RETURNS decimal(18,4) AS BEGIN RETURN @Qty; END;"),
            [201] = (
                [
                    new("@Prefix", 1, "nvarchar", null, 100, 0, 0, IsTypedXml: false, IsOutput: false, HasDefaultValue: false)
                ],
                null)
        };

        var window = new MainWindow
        {
            OpenExplorerSession = (profile, _, _, _) => Task.FromResult<IServerSession>(
                new DatabasesCatalogSession(
                    profile,
                    "16.0.4135",
                    catalog,
                    procedures: procedures,
                    functions: functions,
                    parameters: parameters))
        };
        window.Show();
        try
        {
            Update(window);
            var connectButton = FindButton(window, "ObjectExplorerConnect");
            await ConnectViaButton(window, connectButton, "srv01", "sa", "secret");

            var root = Assert.Single(window.Explorer.Roots);
            var databases = root.Children[0];
            await window.Explorer.ExpandNodeAsync(databases);
            var sales = Assert.Single(databases.Children, child => child.DatabaseName == "Sales");
            await window.Explorer.ExpandNodeAsync(sales);
            var programmability = Assert.Single(sales.Children, child => child.FolderKind == ObjectExplorerFolderKind.Programmability);
            await window.Explorer.ExpandNodeAsync(programmability);
            Update(window);

            Assert.Equal(
                ["Stored Procedures", "Functions", "Database Triggers", "Types", "Sequences"],
                programmability.Children.Select(child => child.Text));

            var tree = FindTree(window);
            tree.SelectedItem = programmability;
            Update(window);
            Assert.False(window.Explorer.CanFilter);

            var procsFolder = programmability.Children[0];
            tree.SelectedItem = procsFolder;
            Update(window);
            Assert.True(window.Explorer.CanFilter);

            await window.Explorer.ExpandNodeAsync(procsFolder);
            var procNode = Assert.Single(procsFolder.Children, child => child.Text == "dbo.GetCustomerOrders");
            await window.Explorer.ExpandNodeAsync(procNode);
            var procParams = Assert.Single(procNode.Children);
            await window.Explorer.ExpandNodeAsync(procParams);
            Update(window);

            Assert.Equal(
                [
                    "@CustomerId (int, Input, No default)",
                    "@From (datetime, Input, Default)",
                    "@Count (int, Input/Output, No default)",
                    "Returns integer"
                ],
                procParams.Children.Select(child => child.Text));
            Assert.NotNull(FindTreeItem(tree, procParams.Children[0]));
            Assert.NotNull(FindTreeItem(tree, procParams.Children[3]));

            var functionsFolder = programmability.Children[1];
            tree.SelectedItem = functionsFolder;
            Update(window);
            Assert.False(window.Explorer.CanFilter);

            await window.Explorer.ExpandNodeAsync(functionsFolder);
            var scalarFolder = functionsFolder.Children[1];
            tree.SelectedItem = scalarFolder;
            Update(window);
            Assert.True(window.Explorer.CanFilter);

            await window.Explorer.ExpandNodeAsync(scalarFolder);
            var calcTotal = Assert.Single(scalarFolder.Children);
            await window.Explorer.ExpandNodeAsync(calcTotal);
            var scalarParams = Assert.Single(calcTotal.Children);
            await window.Explorer.ExpandNodeAsync(scalarParams);
            Update(window);

            Assert.Equal(
                ["@Qty (int, Input, No default)", "Returns decimal(18,4)"],
                scalarParams.Children.Select(child => child.Text));
            Assert.NotNull(FindTreeItem(tree, scalarParams.Children[1]));

            var captureDir = Environment.GetEnvironmentVariable("TSDM_CAPTURE_DIR");
            if (!string.IsNullOrWhiteSpace(captureDir))
            {
                Directory.CreateDirectory(captureDir);
                window.Width = 960;
                window.Height = 680;
                var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
                if (host.Factory?.FindDockable(host.Layout!, item => item.Id == "explorerDock") is ToolDock explorerDock)
                    explorerDock.Proportion = 0.50;
                foreach (var (variant, fileName) in new[]
                         {
                             (ThemeVariant.Light, "O-07-light.png"),
                             (ThemeVariant.Dark, "O-07-dark.png")
                         })
                {
                    window.RequestedThemeVariant = variant;
                    Update(window);
                    Update(window);
                    using var bitmap = new RenderTargetBitmap(new PixelSize(960, 680), new Vector(96, 96));
                    bitmap.Render(window);
                    bitmap.Save(Path.Combine(captureDir, fileName), new PngBitmapEncoderOptions());
                }
            }
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE002_O08_DatabaseTriggersTypesAndSequencesRenderInTree()
    {
        DatabaseCatalogEntry[] catalog =
        [
            new("Sales", 5, "ONLINE", IsReadOnly: false, "MULTI_USER")
        ];

        var window = new MainWindow
        {
            OpenExplorerSession = (profile, _, _, _) => Task.FromResult<IServerSession>(
                new DatabasesCatalogSession(profile, "16.0.4135", catalog)
                {
                    DatabaseTriggers =
                    [
                        new("trg_audit_ddl", 400, IsDisabled: false),
                        new("trg_block_drop", 401, IsDisabled: true)
                    ],
                    UserDefinedDataTypes = [new("dbo", "Email", 257), new("Sales", "Phone", 258)],
                    UserDefinedTableTypes = [new("dbo", "IdList", 259)],
                    Sequences = [new("Sales", "OrderNumber", 300)]
                })
        };
        window.Show();
        try
        {
            Update(window);
            var connectButton = FindButton(window, "ObjectExplorerConnect");
            await ConnectViaButton(window, connectButton, "srv01", "sa", "secret");

            var root = Assert.Single(window.Explorer.Roots);
            var databases = root.Children[0];
            await window.Explorer.ExpandNodeAsync(databases);
            var sales = Assert.Single(databases.Children, child => child.DatabaseName == "Sales");
            await window.Explorer.ExpandNodeAsync(sales);
            var programmability = Assert.Single(sales.Children, child => child.FolderKind == ObjectExplorerFolderKind.Programmability);
            await window.Explorer.ExpandNodeAsync(programmability);

            var triggers = programmability.Children[2];
            await window.Explorer.ExpandNodeAsync(triggers);
            var types = programmability.Children[3];
            await window.Explorer.ExpandNodeAsync(types);
            var sequences = programmability.Children[4];
            await window.Explorer.ExpandNodeAsync(sequences);
            Update(window);

            Assert.Equal(["trg_audit_ddl", "trg_block_drop"], triggers.Children.Select(child => child.Text));
            Assert.Equal(ObjectExplorerNodeKind.DisabledTrigger, triggers.Children[1].Kind);
            Assert.Equal(
                ["System Data Types", "User-Defined Data Types", "User-Defined Table Types"],
                types.Children.Select(child => child.Text));
            Assert.Equal(["Sales.OrderNumber"], sequences.Children.Select(child => child.Text));

            var systemTypes = types.Children[0];
            await window.Explorer.ExpandNodeAsync(systemTypes);
            var exact = systemTypes.Children[0];
            await window.Explorer.ExpandNodeAsync(exact);
            var dataTypes = types.Children[1];
            await window.Explorer.ExpandNodeAsync(dataTypes);
            Update(window);

            Assert.Equal("Exact Numerics", exact.Text);
            Assert.Contains(exact.Children, child => child.Text == "int");
            Assert.Equal(["dbo.Email", "Sales.Phone"], dataTypes.Children.Select(child => child.Text));

            var tree = FindTree(window);
            Assert.NotNull(FindTreeItem(tree, triggers.Children[1]));
            Assert.NotNull(FindTreeItem(tree, exact.Children[0]));
            Assert.NotNull(FindTreeItem(tree, dataTypes.Children[1]));
            Assert.NotNull(FindTreeItem(tree, sequences.Children[0]));

            // OE-005: user-defined type and sequence folders filter; the static system list does not.
            tree.SelectedItem = dataTypes;
            Update(window);
            Assert.True(window.Explorer.CanFilter);
            tree.SelectedItem = sequences;
            Update(window);
            Assert.True(window.Explorer.CanFilter);
            tree.SelectedItem = systemTypes;
            Update(window);
            Assert.False(window.Explorer.CanFilter);
            tree.SelectedItem = exact.Children[0];
            Update(window);

            var captureDir = Environment.GetEnvironmentVariable("TSDM_CAPTURE_DIR");
            if (!string.IsNullOrWhiteSpace(captureDir))
            {
                Directory.CreateDirectory(captureDir);
                window.Width = 960;
                window.Height = 900;
                var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
                if (host.Factory?.FindDockable(host.Layout!, item => item.Id == "explorer-dock") is ToolDock explorerDock &&
                    host.Factory.FindDockable(host.Layout!, item => item.Id == "documents") is DocumentDock documents)
                {
                    explorerDock.Proportion = 0.45;
                    documents.Proportion = 0.55;
                }
                foreach (var (variant, fileName) in new[]
                         {
                             (ThemeVariant.Light, "O-08-light.png"),
                             (ThemeVariant.Dark, "O-08-dark.png")
                         })
                {
                    window.RequestedThemeVariant = variant;
                    Update(window);
                    Update(window);
                    using var bitmap = new RenderTargetBitmap(new PixelSize(960, 900), new Vector(96, 96));
                    bitmap.Render(window);
                    bitmap.Save(Path.Combine(captureDir, fileName), new PngBitmapEncoderOptions());
                }
            }
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE002_O09_DatabaseSecuritySynonymsAndStorageRenderInTree()
    {
        DatabaseCatalogEntry[] catalog =
        [
            new("Sales", 5, "ONLINE", IsReadOnly: false, "MULTI_USER")
        ];
        SynonymCatalogEntry[] synonyms =
        [
            new("Sales", "OrderAlias", 300),
            new("dbo", "CustomerAlias", 301)
        ];
        FilegroupCatalogEntry[] filegroups =
        [
            new("PRIMARY", 1),
            new("FG_Archive", 2)
        ];
        PartitionSchemeCatalogEntry[] partitionSchemes =
        [
            new("ps_OrderYear", 10)
        ];
        PartitionFunctionCatalogEntry[] partitionFunctions =
        [
            new("pf_OrderYear", 20)
        ];
        DatabaseUserCatalogEntry[] users =
        [
            new("dbo", 1, "S", HasConnect: true),
            new("guest", 2, "S", HasConnect: false),
            new("INFORMATION_SCHEMA", 3, "S", HasConnect: false),
            new("sys", 4, "S", HasConnect: false),
            new("sales_reader", 5, "S", HasConnect: true)
        ];
        DatabaseRoleCatalogEntry[] databaseRoles =
        [
            new("db_datareader", 16390, IsFixedRole: true),
            new("db_owner", 16384, IsFixedRole: true),
            new("SalesReporting", 16395, IsFixedRole: false)
        ];
        ApplicationRoleCatalogEntry[] applicationRoles =
        [
            new("SalesApp", 16400)
        ];
        SchemaCatalogEntry[] schemas =
        [
            new("dbo", 1, 1),
            new("Sales", 5, 1)
        ];

        var window = new MainWindow
        {
            OpenExplorerSession = (profile, _, _, _) => Task.FromResult<IServerSession>(
                new DatabasesCatalogSession(
                    profile,
                    "16.0.4135",
                    catalog,
                    synonyms: synonyms,
                    filegroups: filegroups,
                    partitionSchemes: partitionSchemes,
                    partitionFunctions: partitionFunctions,
                    users: users,
                    databaseRoles: databaseRoles,
                    applicationRoles: applicationRoles,
                    schemas: schemas))
        };
        window.Show();
        try
        {
            Update(window);
            var connectButton = FindButton(window, "ObjectExplorerConnect");
            await ConnectViaButton(window, connectButton, "srv01", "sa", "secret");

            var root = Assert.Single(window.Explorer.Roots);
            var databases = root.Children[0];
            await window.Explorer.ExpandNodeAsync(databases);
            var sales = Assert.Single(databases.Children, child => child.DatabaseName == "Sales");
            await window.Explorer.ExpandNodeAsync(sales);

            var tree = FindTree(window);

            // Synonyms: filterable folder with schema-qualified children A-Z.
            var synonymsFolder = Assert.Single(sales.Children, child => child.FolderKind == ObjectExplorerFolderKind.Synonyms);
            tree.SelectedItem = synonymsFolder;
            Update(window);
            Assert.True(window.Explorer.CanFilter);
            await window.Explorer.ExpandNodeAsync(synonymsFolder);
            Assert.Equal(["dbo.CustomerAlias", "Sales.OrderAlias"],
                synonymsFolder.Children.Select(child => child.Text));
            Assert.All(synonymsFolder.Children, child => Assert.Equal(ObjectExplorerNodeKind.Synonym, child.Kind));

            // Storage: non-filterable folder with Filegroups, Partition Schemes, Partition Functions.
            var storageFolder = Assert.Single(sales.Children, child => child.FolderKind == ObjectExplorerFolderKind.Storage);
            tree.SelectedItem = storageFolder;
            Update(window);
            Assert.False(window.Explorer.CanFilter);
            await window.Explorer.ExpandNodeAsync(storageFolder);
            Assert.Equal(["Filegroups", "Partition Schemes", "Partition Functions"],
                storageFolder.Children.Select(child => child.Text));
            await window.Explorer.ExpandNodeAsync(storageFolder.Children[0]);
            await window.Explorer.ExpandNodeAsync(storageFolder.Children[1]);
            await window.Explorer.ExpandNodeAsync(storageFolder.Children[2]);
            Assert.Equal(["FG_Archive", "PRIMARY"], storageFolder.Children[0].Children.Select(child => child.Text));
            Assert.Equal(["ps_OrderYear"], storageFolder.Children[1].Children.Select(child => child.Text));
            Assert.Equal(["pf_OrderYear"], storageFolder.Children[2].Children.Select(child => child.Text));

            // Database Security: Users, Roles (Database Roles, Application Roles), Schemas.
            var securityFolder = Assert.Single(sales.Children, child => child.FolderKind == ObjectExplorerFolderKind.DatabaseSecurity);
            tree.SelectedItem = securityFolder;
            Update(window);
            Assert.False(window.Explorer.CanFilter);
            await window.Explorer.ExpandNodeAsync(securityFolder);
            Assert.Equal(["Users", "Roles", "Schemas"],
                securityFolder.Children.Select(child => child.Text));

            var usersFolder = securityFolder.Children[0];
            tree.SelectedItem = usersFolder;
            Update(window);
            Assert.True(window.Explorer.CanFilter);
            await window.Explorer.ExpandNodeAsync(usersFolder);
            Assert.Equal(["dbo", "guest", "INFORMATION_SCHEMA", "sales_reader", "sys"],
                usersFolder.Children.Select(child => child.Text));
            Assert.Equal(ObjectExplorerNodeKind.User, usersFolder.Children[0].Kind);
            Assert.Equal(ObjectExplorerNodeKind.DisabledUser, usersFolder.Children[1].Kind);
            Assert.Equal(ObjectExplorerNodeKind.User, usersFolder.Children[3].Kind);

            var rolesFolder = securityFolder.Children[1];
            tree.SelectedItem = rolesFolder;
            Update(window);
            Assert.False(window.Explorer.CanFilter);
            await window.Explorer.ExpandNodeAsync(rolesFolder);
            Assert.Equal(["Database Roles", "Application Roles"],
                rolesFolder.Children.Select(child => child.Text));

            var dbRolesFolder = rolesFolder.Children[0];
            var appRolesFolder = rolesFolder.Children[1];
            tree.SelectedItem = dbRolesFolder;
            Update(window);
            Assert.True(window.Explorer.CanFilter);
            await window.Explorer.ExpandNodeAsync(dbRolesFolder);
            await window.Explorer.ExpandNodeAsync(appRolesFolder);
            Assert.Equal(["db_datareader", "db_owner", "SalesReporting"],
                dbRolesFolder.Children.Select(child => child.Text));
            Assert.Equal(["SalesApp"], appRolesFolder.Children.Select(child => child.Text));
            Assert.Equal(ObjectExplorerNodeKind.ApplicationRole, appRolesFolder.Children[0].Kind);

            var schemasFolder = securityFolder.Children[2];
            tree.SelectedItem = schemasFolder;
            Update(window);
            Assert.True(window.Explorer.CanFilter);
            await window.Explorer.ExpandNodeAsync(schemasFolder);
            Assert.Equal(["dbo", "Sales"], schemasFolder.Children.Select(child => child.Text));
            Update(window);

            Assert.NotNull(FindTreeItem(tree, synonymsFolder.Children[0]));
            Assert.NotNull(FindTreeItem(tree, usersFolder.Children[1]));
            Assert.NotNull(FindTreeItem(tree, schemasFolder.Children[1]));

            var captureDir = Environment.GetEnvironmentVariable("TSDM_CAPTURE_DIR");
            if (!string.IsNullOrWhiteSpace(captureDir))
            {
                Directory.CreateDirectory(captureDir);
                window.Width = 960;
                window.Height = 920;
                var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
                if (host.Factory?.FindDockable(host.Layout!, item => item.Id == "explorerDock") is ToolDock explorerDock)
                    explorerDock.Proportion = 0.50;
                foreach (var (variant, fileName) in new[]
                         {
                             (ThemeVariant.Light, "O-09-light.png"),
                             (ThemeVariant.Dark, "O-09-dark.png")
                         })
                {
                    window.RequestedThemeVariant = variant;
                    Update(window);
                    Update(window);
                    using var bitmap = new RenderTargetBitmap(new PixelSize(960, 920), new Vector(96, 96));
                    bitmap.Render(window);
                    bitmap.Save(Path.Combine(captureDir, fileName), new PngBitmapEncoderOptions());
                }
            }
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE002_5_TableNodeShowsSixChildFoldersAndLoadsTriggersIndexesStatistics()
    {
        var databases = new[]
        {
            new DatabaseCatalogEntry("Sales", 5, "ONLINE", IsReadOnly: false, "MULTI_USER", null)
        };
        var tables = new[]
        {
            new TableCatalogEntry("dbo", "Customer", 101, IsMsShipped: false),
            new TableCatalogEntry("dbo", "Order", 102, IsMsShipped: false)
        };
        var triggers = new Dictionary<int, TriggerCatalogEntry[]>
        {
            [101] = [],
            [102] =
            [
                new TriggerCatalogEntry("TR_Order_Update", 202, IsDisabled: true),
                new TriggerCatalogEntry("TR_Order_Insert", 201, IsDisabled: false)
            ]
        };
        var indexes = new Dictionary<int, IndexCatalogEntry[]>
        {
            [102] =
            [
                new IndexCatalogEntry("UQ_Order_Number", 2, 2, "NONCLUSTERED", IsUnique: true, IsPrimaryKey: false, IsUniqueConstraint: true, IsDisabled: false),
                new IndexCatalogEntry("PK_Order", 1, 1, "CLUSTERED", IsUnique: true, IsPrimaryKey: true, IsUniqueConstraint: false, IsDisabled: false),
                new IndexCatalogEntry("IX_Order_CustomerId", 3, 2, "NONCLUSTERED", IsUnique: false, IsPrimaryKey: false, IsUniqueConstraint: false, IsDisabled: false),
                new IndexCatalogEntry("IX_Order_Legacy", 4, 2, "NONCLUSTERED", IsUnique: false, IsPrimaryKey: false, IsUniqueConstraint: false, IsDisabled: true),
                new IndexCatalogEntry("NCCI_Order", 5, 6, "NONCLUSTERED COLUMNSTORE", IsUnique: false, IsPrimaryKey: false, IsUniqueConstraint: false, IsDisabled: false)
            ]
        };
        var statistics = new Dictionary<int, StatisticsCatalogEntry[]>
        {
            [102] =
            [
                new StatisticsCatalogEntry("ST_Order_Total", 3),
                new StatisticsCatalogEntry("_WA_Sys_00000002_00000066", 2),
                new StatisticsCatalogEntry("PK_Order", 1)
            ]
        };

        var window = new MainWindow
        {
            OpenExplorerSession = (profile, _, _, _) => Task.FromResult<IServerSession>(
                new DatabasesCatalogSession(
                    profile,
                    "16.0.4135",
                    databases,
                    tables: tables,
                    triggers: triggers,
                    indexes: indexes,
                    statistics: statistics))
        };
        window.Show();
        try
        {
            Update(window);
            await ConnectViaButton(window, FindButton(window, "ObjectExplorerConnect"), "srv01", "sa", "secret");
            var tree = FindTree(window);
            var root = Assert.Single(window.Explorer.Roots);
            await window.Explorer.ExpandNodeAsync(root.Children[0]);
            var sales = Assert.Single(root.Children[0].Children, child => child.DatabaseName == "Sales");
            await window.Explorer.ExpandNodeAsync(sales);
            var tablesFolder = Assert.Single(sales.Children, child => child.FolderKind == ObjectExplorerFolderKind.Tables);
            await window.Explorer.ExpandNodeAsync(tablesFolder);

            var orderTable = Assert.Single(tablesFolder.Children, child => child.Text == "dbo.Order");
            await window.Explorer.ExpandNodeAsync(orderTable);
            Assert.Equal(
                ["Columns", "Keys", "Constraints", "Triggers", "Indexes", "Statistics"],
                orderTable.Children.Select(child => child.Text));

            var triggersFolder = orderTable.Children[3];
            var indexesFolder = orderTable.Children[4];
            var statisticsFolder = orderTable.Children[5];

            await window.Explorer.ExpandNodeAsync(triggersFolder);
            Assert.Equal(["TR_Order_Insert", "TR_Order_Update"], triggersFolder.Children.Select(child => child.Text));
            Assert.Equal(["trigger", "trigger.disabled"], triggersFolder.Children.Select(child => child.IconKey));

            await window.Explorer.ExpandNodeAsync(indexesFolder);
            Assert.Equal(
                [
                    "IX_Order_CustomerId (Non-Unique, Non-Clustered)",
                    "IX_Order_Legacy (Non-Unique, Non-Clustered)",
                    "NCCI_Order (Non-Clustered, Columnstore)",
                    "PK_Order (Clustered)",
                    "UQ_Order_Number (Unique, Non-Clustered)"
                ],
                indexesFolder.Children.Select(child => child.Text));
            Assert.Equal(
                ["index", "index.disabled", "index.columnstore", "index.clustered", "index"],
                indexesFolder.Children.Select(child => child.IconKey));

            await window.Explorer.ExpandNodeAsync(statisticsFolder);
            Assert.Equal(
                ["PK_Order", "ST_Order_Total", "_WA_Sys_00000002_00000066"],
                statisticsFolder.Children.Select(child => child.Text));
            Assert.All(statisticsFolder.Children, child => Assert.Equal("statistics", child.IconKey));

            // Empty Triggers folder removes its expander after first load (OE-002 §5).
            var customerTable = Assert.Single(tablesFolder.Children, child => child.Text == "dbo.Customer");
            await window.Explorer.ExpandNodeAsync(customerTable);
            var customerTriggers = customerTable.Children[3];
            Assert.True(customerTriggers.ShowExpander);
            await window.Explorer.ExpandNodeAsync(customerTriggers);
            Assert.Empty(customerTriggers.Children);
            Assert.False(customerTriggers.ShowExpander);

            Update(window);
            Assert.NotNull(FindTreeItem(tree, triggersFolder.Children[0]));
            Assert.NotNull(FindTreeItem(tree, indexesFolder.Children[3]));
            Assert.NotNull(FindTreeItem(tree, statisticsFolder.Children[2]));

            var captureDir = Environment.GetEnvironmentVariable("TSDM_CAPTURE_DIR");
            if (!string.IsNullOrWhiteSpace(captureDir))
            {
                Directory.CreateDirectory(captureDir);
                window.Width = 960;
                window.Height = 820;
                var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
                if (host.Factory?.FindDockable(host.Layout!, item => item.Id == "explorerDock") is ToolDock explorerDock)
                    explorerDock.Proportion = 0.52;
                foreach (var (variant, fileName) in new[]
                         {
                             (ThemeVariant.Light, "O-06-light.png"),
                             (ThemeVariant.Dark, "O-06-dark.png")
                         })
                {
                    window.RequestedThemeVariant = variant;
                    Update(window);
                    Update(window);
                    using var bitmap = new RenderTargetBitmap(new PixelSize(960, 820), new Vector(96, 96));
                    bitmap.Render(window);
                    bitmap.Save(Path.Combine(captureDir, fileName), new PngBitmapEncoderOptions());
                }
            }
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE002_11_ServerCatalogShowsOnlySupportedFolders()
    {
        var session = new ControlledServerSession(new ConnectionProfile("srv01", "sa"), "16.0.4135");
        var window = new MainWindow();
        window.Show();
        try
        {
            var language = ((DesktopApp)Application.Current!).Language;
            var (root, _) = window.Explorer.ConnectServer(session, key => language[key], language["ObjectExplorerServerNode"]);
            Update(window);
            var tree = FindTree(window);
            var serverObjects = root.Children[2];
            var management = root.Children[3];
            Assert.True(serverObjects.ShowExpander);
            Assert.True(management.ShowExpander);
            Assert.Empty(session.Requests);

            await ExpandAsync(serverObjects, ObjectExplorerServerCatalog.CreateServerObjectsFolders());
            Assert.Equal(["Backup Devices", "Linked Servers", "Triggers"], serverObjects.Children.Select(node => node.Text));

            await ExpandAsync(management, ObjectExplorerServerCatalog.CreateManagementFolders());
            Assert.Equal(["Extended Events", "Error Logs"], management.Children.Select(node => node.Text));

            var extendedEvents = management.Children[0];
            await ExpandAsync(extendedEvents, ObjectExplorerServerCatalog.CreateExtendedEventsFolders());
            var sessions = Assert.Single(extendedEvents.Children);
            Assert.Equal("Sessions", sessions.Text);
            await ExpandAsync(sessions,
            [
                ObjectExplorerServerCatalog.CreateObject("system_health", ObjectExplorerNodeKind.RunningEventSession),
                ObjectExplorerServerCatalog.CreateObject("TSDM diagnostics", ObjectExplorerNodeKind.StoppedEventSession)
            ]);

            var errorLogs = management.Children[1];
            await ExpandAsync(errorLogs, ObjectExplorerServerCatalog.CreateErrorLogNodes([10, 0, 2]));
            Assert.Equal(["Current", "Archive #2", "Archive #10"], errorLogs.Children.Select(node => node.Text));
            Update(window);
            Assert.Equal("xesession.running", sessions.Children[0].IconKey);
            Assert.NotNull(FindTreeItem(tree, sessions.Children[0]));
            Assert.NotNull(FindTreeItem(tree, errorLogs.Children[0]));

            var captureDir = Environment.GetEnvironmentVariable("TSDM_CAPTURE_DIR");
            if (!string.IsNullOrWhiteSpace(captureDir))
            {
                Directory.CreateDirectory(captureDir);
                window.Width = 960;
                window.Height = 680;
                var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
                if (host.Factory?.FindDockable(host.Layout!, item => item.Id == "explorerDock") is ToolDock explorerDock)
                    explorerDock.Proportion = 0.50;
                foreach (var (variant, fileName) in new[]
                         {
                             (ThemeVariant.Light, "O-11-light.png"),
                             (ThemeVariant.Dark, "O-11-dark.png")
                         })
                {
                    window.RequestedThemeVariant = variant;
                    Update(window);
                    Update(window);
                    using var bitmap = new RenderTargetBitmap(new PixelSize(960, 680), new Vector(96, 96));
                    bitmap.Render(window);
                    bitmap.Save(Path.Combine(captureDir, fileName), new PngBitmapEncoderOptions());
                }
            }

            var serverTriggers = serverObjects.Children[2];
            await ExpandAsync(serverTriggers,
            [
                ObjectExplorerServerCatalog.CreateObject("server_trigger", ObjectExplorerNodeKind.Trigger),
                ObjectExplorerServerCatalog.CreateObject("disabled_server_trigger", ObjectExplorerNodeKind.DisabledTrigger)
            ]);
            var deleteCommand = window.Commands["DeleteObject"];
            Assert.Equal(2, serverTriggers.Children.Count);
            Assert.Equal(2, sessions.Children.Count);
            foreach (var listOnlyNode in serverTriggers.Children.Concat(sessions.Children))
            {
                window.Explorer.SelectedNode = listOnlyNode;
                Assert.False(deleteCommand.CanExecute(null));
                Assert.Null(window.OpenDeleteObjectDialog([listOnlyNode]));
            }
        }
        finally
        {
            window.Close();
        }

        async Task ExpandAsync(ObjectExplorerNode node, IReadOnlyList<ObjectExplorerNodeDescriptor> descriptors)
        {
            var load = window.Explorer.ExpandNodeAsync(node);
            var request = session.Requests[^1];
            Assert.Same(node, request.Node);
            foreach (var descriptor in descriptors)
                request.Emit(descriptor);
            request.Complete();
            await load;
        }
    }

    [AvaloniaFact]
    public async Task OE001_12_HideSystemObjectsOption_HidesSystemDatabasesOnNewConnectionAndRootRefresh()
    {
        var tempDirectory = Path.Combine(Path.GetTempPath(), $"tsdm-o39-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDirectory);
        var paths = new AppPaths(tempDirectory, tempDirectory, tempDirectory, tempDirectory);

        try
        {
            var settings = new SettingsStore(paths, _ => { });
            DatabaseCatalogEntry[] catalog =
            [
                new("master", 1, "ONLINE", false, "MULTI_USER"),
                new("model", 3, "ONLINE", false, "MULTI_USER"),
                new("Sales", 5, "ONLINE", false, "MULTI_USER")
            ];
            TableCatalogEntry[] tables =
            [
                new("dbo", "Orders", 101, IsMsShipped: false, IsFileTable: false, IsExternal: false, IsNode: false, IsEdge: false),
                new("dbo", "spt_monitor", 102, IsMsShipped: true, IsFileTable: false, IsExternal: false, IsNode: false, IsEdge: false)
            ];
            ViewCatalogEntry[] views =
            [
                new("dbo", "ActiveOrders", 201, IsMsShipped: false),
                new("sys", "tables", 202, IsMsShipped: true)
            ];
            StoredProcedureCatalogEntry[] procedures =
            [
                new("dbo", "GetOrders", 301, IsMsShipped: false),
                new("sys", "sp_who", 302, IsMsShipped: true)
            ];

            var window = new MainWindow(settings: settings)
            {
                PasswordStore = new UnavailablePasswordStore(),
                OpenExplorerSession = (profile, _, _, _) => Task.FromResult<IServerSession>(
                    new DatabasesCatalogSession(profile, "16.0.4135.4", catalog, tables: tables, views: views, procedures: procedures))
            };
            window.Show();
            try
            {
                Update(window);
                var connectButton = FindButton(window, "ObjectExplorerConnect");

                // Connect srv01 with default (HideSystemObjects = false): System Databases is visible.
                await ConnectViaButton(window, connectButton, "srv01", "sa", "secret");
                var root1 = Assert.Single(window.Explorer.Roots);
                var databases1 = root1.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Databases);
                await window.Explorer.ExpandNodeAsync(databases1);
                Update(window);
                Assert.Contains(databases1.Children, child => child.FolderKind == ObjectExplorerFolderKind.SystemDatabases);

                // Enable "Hide system objects in Object Explorer" (DLG-010 -> Object Explorer -> General).
                settings.Set(SettingsStore.ObjectExplorerHideSystemObjects, true);
                Update(window);
                Assert.True(window.Explorer.HideSystemObjects);

                // Newly connected srv02 omits System Databases, System Tables, System Views, and System Stored Procedures.
                await ConnectViaButton(window, connectButton, "srv02", "sa", "secret");
                var root2 = window.Explorer.Roots[1];
                var databases2 = root2.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Databases);
                await window.Explorer.ExpandNodeAsync(databases2);
                Update(window);
                Assert.DoesNotContain(databases2.Children, child => child.FolderKind == ObjectExplorerFolderKind.SystemDatabases);
                Assert.Contains(databases2.Children, child => child.FolderKind == ObjectExplorerFolderKind.DatabaseSnapshots);
                var sales2 = Assert.Single(databases2.Children, child => child.DatabaseName == "Sales");

                await window.Explorer.ExpandNodeAsync(sales2);
                var tables2 = sales2.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Tables);
                await window.Explorer.ExpandNodeAsync(tables2);
                Assert.DoesNotContain(tables2.Children, child => child.FolderKind == ObjectExplorerFolderKind.SystemTables);
                Assert.Contains(tables2.Children, child => child.Text == "dbo.Orders");

                var views2 = sales2.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Views);
                await window.Explorer.ExpandNodeAsync(views2);
                Assert.DoesNotContain(views2.Children, child => child.FolderKind == ObjectExplorerFolderKind.SystemViews);
                Assert.Contains(views2.Children, child => child.Text == "dbo.ActiveOrders");

                var prog2 = sales2.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Programmability);
                await window.Explorer.ExpandNodeAsync(prog2);
                var procs2 = prog2.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.StoredProcedures);
                await window.Explorer.ExpandNodeAsync(procs2);
                Assert.DoesNotContain(procs2.Children, child => child.FolderKind == ObjectExplorerFolderKind.SystemStoredProcedures);
                Assert.Contains(procs2.Children, child => child.Text == "dbo.GetOrders");

                // srv01 still shows System Databases until root refresh.
                Assert.Contains(databases1.Children, child => child.FolderKind == ObjectExplorerFolderKind.SystemDatabases);
                await window.Explorer.RefreshNodeAsync(root1);
                Update(window);
                Assert.DoesNotContain(databases1.Children, child => child.FolderKind == ObjectExplorerFolderKind.SystemDatabases);
            }
            finally
            {
                window.Close();
            }

            // Saved setting persists across restarts and applies to new connections on startup.
            var reloadedSettings = new SettingsStore(paths, _ => { });
            reloadedSettings.Reload();
            var restartedWindow = new MainWindow(settings: reloadedSettings)
            {
                PasswordStore = new UnavailablePasswordStore(),
                OpenExplorerSession = (profile, _, _, _) => Task.FromResult<IServerSession>(
                    new DatabasesCatalogSession(profile, "16.0.4135.4", catalog))
            };
            restartedWindow.Show();
            try
            {
                Update(restartedWindow);
                Assert.True(restartedWindow.Explorer.HideSystemObjects);

                var connectButton = FindButton(restartedWindow, "ObjectExplorerConnect");
                await ConnectViaButton(restartedWindow, connectButton, "srv03", "sa", "secret");
                var root3 = Assert.Single(restartedWindow.Explorer.Roots);
                var databases3 = root3.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Databases);
                await restartedWindow.Explorer.ExpandNodeAsync(databases3);
                Update(restartedWindow);
                Assert.DoesNotContain(databases3.Children, child => child.FolderKind == ObjectExplorerFolderKind.SystemDatabases);
            }
            finally
            {
                restartedWindow.Close();
            }
        }
        finally
        {
            if (Directory.Exists(tempDirectory))
                Directory.Delete(tempDirectory, recursive: true);
        }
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

    private static TreeViewItem FindTreeItem(TreeView tree, ObjectExplorerNode node) =>
        Assert.Single(tree.GetVisualDescendants().OfType<TreeViewItem>(), item => ReferenceEquals(item.DataContext, node));

    private static ToggleButton FindChevron(TreeViewItem item) =>
        Assert.Single(item.GetVisualDescendants().OfType<ToggleButton>(), toggle => toggle.Name == "PART_ExpandCollapseChevron");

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

    private static async Task FlushAsync(MainWindow window)
    {
        await Task.Delay(10);
        Update(window);
    }

    private static async Task WaitUntilAsync(MainWindow window, Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (!condition())
        {
            Update(window);
            if (condition())
                return;
            await Task.Delay(5, timeout.Token);
        }
        Update(window);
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

        public Task<IQuerySession> OpenQuerySessionAsync(string database, CancellationToken cancellationToken = default) =>
            OpenQuerySessionAsync(cancellationToken);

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

    private sealed class ControlledLoadRequest(
        ObjectExplorerNode node,
        Action<ObjectExplorerNodeDescriptor> onChild,
        CancellationToken cancellationToken)
    {
        private readonly TaskCompletionSource _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public ObjectExplorerNode Node => node;
        public CancellationToken CancellationToken => cancellationToken;
        public Task Task => _completion.Task;

        public void Emit(ObjectExplorerNodeDescriptor descriptor) => onChild(descriptor);
        public void Complete() => _completion.TrySetResult();
        public void Cancel() => _completion.TrySetCanceled(cancellationToken);
    }

    private sealed class ControlledServerSession : IServerSession
    {
        private int _nextSpid = 61;

        public ControlledServerSession(ConnectionProfile profile, string version)
        {
            Profile = profile;
            Facts = new ServerFacts(profile.Server, version, profile.Login, Database: "master");
        }

        public ConnectionProfile Profile { get; }
        public ServerFacts Facts { get; }
        public List<ControlledLoadRequest> Requests { get; } = [];

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Facts);

        public Task LoadChildrenAsync(
            ObjectExplorerNode node,
            Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default)
        {
            var request = new ControlledLoadRequest(node, onChild, cancellationToken);
            Requests.Add(request);
            return request.Task;
        }

        public Task<IQuerySession> OpenQuerySessionAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IQuerySession>(new FakeQuerySession(Profile.Server, Profile.Login, _nextSpid++));

        public Task<IQuerySession> OpenQuerySessionAsync(string database, CancellationToken cancellationToken = default) =>
            OpenQuerySessionAsync(cancellationToken);

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class CatalogBackedServerSession : IServerSession
    {
        private readonly List<string> _tables;
        private readonly bool _includeArchive;
        private int _nextSpid = 71;

        public CatalogBackedServerSession(ConnectionProfile profile, string version, List<string> tables, bool includeArchive = false)
        {
            Profile = profile;
            Facts = new ServerFacts(profile.Server, version, profile.Login, Database: "master");
            _tables = tables;
            _includeArchive = includeArchive;
        }

        public ConnectionProfile Profile { get; }
        public ServerFacts Facts { get; }

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Facts);

        public Task LoadChildrenAsync(
            ObjectExplorerNode node,
            Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default)
        {
            if (node.FolderKind == ObjectExplorerFolderKind.Databases)
            {
                onChild(new ObjectExplorerNodeDescriptor(
                    Key: "Database:Sales",
                    Text: "Sales",
                    Kind: ObjectExplorerNodeKind.Database,
                    FolderKind: ObjectExplorerFolderKind.Database,
                    DatabaseName: "Sales",
                    StaticChildren:
                    [
                        new ObjectExplorerNodeDescriptor(
                            Key: "Folder:Tables",
                            Text: "Tables",
                            Kind: ObjectExplorerNodeKind.Folder,
                            FolderKind: ObjectExplorerFolderKind.Tables,
                            HasLazyChildren: true,
                            SupportsFiltering: true,
                            DatabaseName: "Sales")
                    ]));
                if (_includeArchive)
                {
                    onChild(new ObjectExplorerNodeDescriptor(
                        Key: "Database:Archive",
                        Text: "Archive",
                        Kind: ObjectExplorerNodeKind.Database,
                        FolderKind: ObjectExplorerFolderKind.Database,
                        DatabaseName: "Archive",
                        StaticChildren:
                        [
                            new ObjectExplorerNodeDescriptor(
                                Key: "Folder:Tables",
                                Text: "Tables",
                                Kind: ObjectExplorerNodeKind.Folder,
                                FolderKind: ObjectExplorerFolderKind.Tables,
                                HasLazyChildren: true,
                                SupportsFiltering: true,
                                DatabaseName: "Archive")
                        ]));
                }
            }
            else if (node.FolderKind == ObjectExplorerFolderKind.Tables)
            {
                foreach (var table in _tables)
                {
                    onChild(new ObjectExplorerNodeDescriptor(
                        Key: $"Table:{table}",
                        Text: table,
                        Kind: ObjectExplorerNodeKind.Table,
                        DatabaseName: node.DatabaseName));
                }
            }

            return Task.CompletedTask;
        }

        public Task<IQuerySession> OpenQuerySessionAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IQuerySession>(new CatalogQuerySession(Profile.Server, Profile.Login, _nextSpid++, _tables));

        public Task<IQuerySession> OpenQuerySessionAsync(string database, CancellationToken cancellationToken = default) =>
            OpenQuerySessionAsync(cancellationToken);

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class CatalogQuerySession(string server, string login, int spid, List<string> tables) : IQuerySession
    {
        public string Server => server;
        public string Login => login;
        public int Spid => spid;
        public string Database => "Sales";

        public Task<IQuerySession> OpenSiblingAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IQuerySession>(new CatalogQuerySession(server, login, spid + 1, tables));

        public Task<BatchResult> ExecuteAsync(string sql, Action<BatchEvent> receive,
            CancellationToken cancellationToken = default)
        {
            if (sql.Contains("CREATE TABLE dbo.Orders", StringComparison.OrdinalIgnoreCase) &&
                !tables.Contains("dbo.Orders"))
            {
                tables.Add("dbo.Orders");
            }
            receive(new BatchEvent.BatchEnd(true));
            return Task.FromResult(new BatchResult(BatchOutcome.Succeeded, true));
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    /// <summary>Keeps headless tests away from the desktop Secret Service when a real settings store is used.</summary>
    private sealed class UnavailablePasswordStore : IConnectionPasswordStore
    {
        public Task<bool> IsAvailableAsync() => Task.FromResult(false);

        public Task<string?> ReadAsync(ConnectionPasswordKey key, CancellationToken cancellationToken) =>
            Task.FromResult<string?>(null);

        public Task<bool> SaveAsync(ConnectionPasswordKey key, string? password, string label,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(false);
    }

    private sealed class DatabasesCatalogSession : IServerSession
    {
        private readonly DatabaseCatalogEntry[] _catalog;
        private readonly TableCatalogEntry[] _tables;
        private readonly ViewCatalogEntry[] _views;
        private readonly ServerLoginCatalogEntry[] _logins;
        private readonly ServerRoleCatalogEntry[] _serverRoles;
        private readonly CredentialCatalogEntry[] _credentials;
        private readonly StoredProcedureCatalogEntry[] _procedures;
        private readonly FunctionCatalogEntry[] _functions;
        private readonly Dictionary<int, (ParameterCatalogEntry[] Entries, string? Definition)> _parameters;
        private readonly SynonymCatalogEntry[] _synonyms;
        private readonly FilegroupCatalogEntry[] _filegroups;
        private readonly PartitionSchemeCatalogEntry[] _partitionSchemes;
        private readonly PartitionFunctionCatalogEntry[] _partitionFunctions;
        private readonly DatabaseUserCatalogEntry[] _users;
        private readonly DatabaseRoleCatalogEntry[] _databaseRoles;
        private readonly ApplicationRoleCatalogEntry[] _applicationRoles;
        private readonly SchemaCatalogEntry[] _schemas;
        private readonly Dictionary<int, TriggerCatalogEntry[]> _triggers;
        private readonly Dictionary<int, IndexCatalogEntry[]> _indexes;
        private readonly Dictionary<int, StatisticsCatalogEntry[]> _statistics;
        private readonly HashSet<string> _inaccessible;
        private int _nextSpid = 81;

        public DatabaseTriggerCatalogEntry[] DatabaseTriggers { get; init; } = [];
        public UserDefinedTypeCatalogEntry[] UserDefinedDataTypes { get; init; } = [];
        public UserDefinedTypeCatalogEntry[] UserDefinedTableTypes { get; init; } = [];
        public SequenceCatalogEntry[] Sequences { get; init; } = [];

        public DatabasesCatalogSession(
            ConnectionProfile profile,
            string version,
            DatabaseCatalogEntry[] catalog,
            IEnumerable<string>? inaccessibleDatabases = null,
            TableCatalogEntry[]? tables = null,
            ViewCatalogEntry[]? views = null,
            ServerLoginCatalogEntry[]? logins = null,
            ServerRoleCatalogEntry[]? serverRoles = null,
            CredentialCatalogEntry[]? credentials = null,
            StoredProcedureCatalogEntry[]? procedures = null,
            FunctionCatalogEntry[]? functions = null,
            Dictionary<int, (ParameterCatalogEntry[] Entries, string? Definition)>? parameters = null,
            SynonymCatalogEntry[]? synonyms = null,
            FilegroupCatalogEntry[]? filegroups = null,
            PartitionSchemeCatalogEntry[]? partitionSchemes = null,
            PartitionFunctionCatalogEntry[]? partitionFunctions = null,
            DatabaseUserCatalogEntry[]? users = null,
            DatabaseRoleCatalogEntry[]? databaseRoles = null,
            ApplicationRoleCatalogEntry[]? applicationRoles = null,
            SchemaCatalogEntry[]? schemas = null,
            Dictionary<int, TriggerCatalogEntry[]>? triggers = null,
            Dictionary<int, IndexCatalogEntry[]>? indexes = null,
            Dictionary<int, StatisticsCatalogEntry[]>? statistics = null)
        {
            Profile = profile;
            Facts = new ServerFacts(profile.Server, version, profile.Login, Database: "master");
            _catalog = catalog;
            _tables = tables ?? [];
            _views = views ?? [];
            _logins = logins ?? [];
            _serverRoles = serverRoles ?? [];
            _credentials = credentials ?? [];
            _procedures = procedures ?? [];
            _functions = functions ?? [];
            _parameters = parameters ?? [];
            _synonyms = synonyms ?? [];
            _filegroups = filegroups ?? [];
            _partitionSchemes = partitionSchemes ?? [];
            _partitionFunctions = partitionFunctions ?? [];
            _users = users ?? [];
            _databaseRoles = databaseRoles ?? [];
            _applicationRoles = applicationRoles ?? [];
            _schemas = schemas ?? [];
            _triggers = triggers ?? [];
            _indexes = indexes ?? [];
            _statistics = statistics ?? [];
            _inaccessible = new HashSet<string>(inaccessibleDatabases ?? [], StringComparer.OrdinalIgnoreCase);
        }

        public ConnectionProfile Profile { get; }
        public ServerFacts Facts { get; }

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Facts);

        public Task LoadChildrenAsync(
            ObjectExplorerNode node,
            Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default)
        {
            if (node.FolderKind == ObjectExplorerFolderKind.Database &&
                !string.IsNullOrEmpty(node.DatabaseName) &&
                _inaccessible.Contains(node.DatabaseName))
            {
                throw new InvalidOperationException(
                    Localizer.CoreText("ObjectExplorerDatabaseNotAccessible", node.DatabaseName));
            }

            var db = node.DatabaseName ?? string.Empty;
            IReadOnlyList<ObjectExplorerNodeDescriptor> children = node.FolderKind switch
            {
                ObjectExplorerFolderKind.Databases => ObjectExplorerDatabases.CreateDatabasesFolderChildren(_catalog),
                ObjectExplorerFolderKind.SystemDatabases => ObjectExplorerDatabases.CreateSystemDatabaseNodes(_catalog),
                ObjectExplorerFolderKind.DatabaseSnapshots => ObjectExplorerDatabases.CreateSnapshotNodes(_catalog),
                ObjectExplorerFolderKind.Database when !string.IsNullOrEmpty(db) =>
                    ObjectExplorerDatabases.CreateDatabaseChildFolders(db),
                ObjectExplorerFolderKind.Tables when !string.IsNullOrEmpty(db) =>
                    ObjectExplorerTablesAndViews.CreateTablesFolderChildren(db, _tables),
                ObjectExplorerFolderKind.SystemTables when !string.IsNullOrEmpty(db) =>
                    ObjectExplorerTablesAndViews.CreateSystemTableNodes(db, _tables),
                ObjectExplorerFolderKind.FileTables when !string.IsNullOrEmpty(db) =>
                    ObjectExplorerTablesAndViews.CreateFileTableNodes(db, _tables),
                ObjectExplorerFolderKind.ExternalTables when !string.IsNullOrEmpty(db) =>
                    ObjectExplorerTablesAndViews.CreateExternalTableNodes(db, _tables),
                ObjectExplorerFolderKind.GraphTables when !string.IsNullOrEmpty(db) =>
                    ObjectExplorerTablesAndViews.CreateGraphTableNodes(db, _tables),
                ObjectExplorerFolderKind.Views when !string.IsNullOrEmpty(db) =>
                    ObjectExplorerTablesAndViews.CreateViewsFolderChildren(db, _views),
                ObjectExplorerFolderKind.SystemViews when !string.IsNullOrEmpty(db) =>
                    ObjectExplorerTablesAndViews.CreateSystemViewNodes(db, _views),
                ObjectExplorerFolderKind.Table when !string.IsNullOrEmpty(db) =>
                    ObjectExplorerTablesAndViews.CreateTableChildFolders(db, node.SchemaName, node.ObjectName, node.ObjectId),
                ObjectExplorerFolderKind.View when !string.IsNullOrEmpty(db) =>
                    ObjectExplorerTablesAndViews.CreateViewChildFolders(db, node.SchemaName, node.ObjectName, node.ObjectId),
                ObjectExplorerFolderKind.Triggers when node.Parent?.FolderKind == ObjectExplorerFolderKind.Table
                    && node.ObjectId is { } triggerTableId && _triggers.TryGetValue(triggerTableId, out var tableTriggers) =>
                    ObjectExplorerTableChildren.CreateTriggers(tableTriggers, db, node.SchemaName).ToArray(),
                ObjectExplorerFolderKind.Indexes when node.Parent?.FolderKind == ObjectExplorerFolderKind.Table
                    && node.ObjectId is { } indexTableId && _indexes.TryGetValue(indexTableId, out var tableIndexes) =>
                    ObjectExplorerTableChildren.CreateIndexes(tableIndexes, db, node.SchemaName).ToArray(),
                ObjectExplorerFolderKind.Statistics when node.Parent?.FolderKind == ObjectExplorerFolderKind.Table
                    && node.ObjectId is { } statsTableId && _statistics.TryGetValue(statsTableId, out var tableStats) =>
                    ObjectExplorerTableChildren.CreateStatistics(tableStats, db, node.SchemaName).ToArray(),
                ObjectExplorerFolderKind.Security => ObjectExplorerServerSecurity.CreateSecurityChildFolders(),
                ObjectExplorerFolderKind.Logins => ObjectExplorerServerSecurity.CreateLoginNodes(_logins),
                ObjectExplorerFolderKind.ServerRoles => ObjectExplorerServerSecurity.CreateServerRoleNodes(_serverRoles),
                ObjectExplorerFolderKind.Credentials => ObjectExplorerServerSecurity.CreateCredentialNodes(_credentials),
                ObjectExplorerFolderKind.Programmability when !string.IsNullOrEmpty(db) =>
                    ObjectExplorerProgrammability.CreateProgrammabilityChildFolders(db),
                ObjectExplorerFolderKind.Functions when !string.IsNullOrEmpty(db) =>
                    ObjectExplorerProgrammability.CreateFunctionsChildFolders(db),
                ObjectExplorerFolderKind.StoredProcedures when !string.IsNullOrEmpty(db) =>
                    ObjectExplorerProgrammability.CreateStoredProceduresFolderChildren(db, _procedures),
                ObjectExplorerFolderKind.SystemStoredProcedures when !string.IsNullOrEmpty(db) =>
                    ObjectExplorerProgrammability.CreateSystemStoredProcedureNodes(db, _procedures),
                ObjectExplorerFolderKind.TableValuedFunctions when !string.IsNullOrEmpty(db) =>
                    ObjectExplorerProgrammability.CreateTableValuedFunctionNodes(db, _functions),
                ObjectExplorerFolderKind.ScalarValuedFunctions when !string.IsNullOrEmpty(db) =>
                    ObjectExplorerProgrammability.CreateScalarValuedFunctionNodes(db, _functions),
                ObjectExplorerFolderKind.AggregateFunctions when !string.IsNullOrEmpty(db) =>
                    ObjectExplorerProgrammability.CreateAggregateFunctionNodes(db, _functions),
                ObjectExplorerFolderKind.StoredProcedure
                    or ObjectExplorerFolderKind.TableValuedFunction
                    or ObjectExplorerFolderKind.ScalarValuedFunction
                    or ObjectExplorerFolderKind.AggregateFunction when !string.IsNullOrEmpty(db) =>
                    ObjectExplorerProgrammability.CreateRoutineChildFolders(db, node.SchemaName, node.ObjectName, node.ObjectId),
                ObjectExplorerFolderKind.Parameters when node.ObjectId is { } id && _parameters.TryGetValue(id, out var paramData) =>
                    ObjectExplorerProgrammability.CreateParameters(paramData.Entries, node.Parent?.FolderKind ?? ObjectExplorerFolderKind.None, paramData.Definition),
                ObjectExplorerFolderKind.SystemFunctions when !string.IsNullOrEmpty(db) =>
                    ObjectExplorerSystemCatalog.CreateFunctionCategoryFolders(db, Facts.EngineMajorVersion),
                ObjectExplorerFolderKind.DatabaseTriggers when !string.IsNullOrEmpty(db) =>
                    ObjectExplorerProgrammability.CreateDatabaseTriggerNodes(db, DatabaseTriggers),
                ObjectExplorerFolderKind.Types when !string.IsNullOrEmpty(db) =>
                    ObjectExplorerProgrammability.CreateTypesChildFolders(db),
                ObjectExplorerFolderKind.SystemDataTypes when !string.IsNullOrEmpty(db) =>
                    ObjectExplorerSystemCatalog.CreateDataTypeCategoryFolders(db, Facts.EngineMajorVersion),
                ObjectExplorerFolderKind.SystemDataTypeCategory or ObjectExplorerFolderKind.SystemFunctionCategory =>
                    ObjectExplorerSystemCatalog.CreateCategoryEntries(
                        node.FolderKind, ObjectExplorerSystemCatalog.GetCategoryId(node) ?? string.Empty, db, Facts.EngineMajorVersion),
                ObjectExplorerFolderKind.UserDefinedDataTypes when !string.IsNullOrEmpty(db) =>
                    ObjectExplorerProgrammability.CreateUserDefinedDataTypeNodes(db, UserDefinedDataTypes),
                ObjectExplorerFolderKind.UserDefinedTableTypes when !string.IsNullOrEmpty(db) =>
                    ObjectExplorerProgrammability.CreateUserDefinedTableTypeNodes(db, UserDefinedTableTypes),
                ObjectExplorerFolderKind.Sequences when !string.IsNullOrEmpty(db) =>
                    ObjectExplorerProgrammability.CreateSequenceNodes(db, Sequences),
                ObjectExplorerFolderKind.Synonyms when !string.IsNullOrEmpty(db) =>
                    ObjectExplorerDatabaseSecuritySynonymsStorage.CreateSynonymNodes(db, _synonyms),
                ObjectExplorerFolderKind.Storage when !string.IsNullOrEmpty(db) =>
                    ObjectExplorerDatabaseSecuritySynonymsStorage.CreateStorageChildFolders(db),
                ObjectExplorerFolderKind.Filegroups when !string.IsNullOrEmpty(db) =>
                    ObjectExplorerDatabaseSecuritySynonymsStorage.CreateFilegroupNodes(db, _filegroups),
                ObjectExplorerFolderKind.PartitionSchemes when !string.IsNullOrEmpty(db) =>
                    ObjectExplorerDatabaseSecuritySynonymsStorage.CreatePartitionSchemeNodes(db, _partitionSchemes),
                ObjectExplorerFolderKind.PartitionFunctions when !string.IsNullOrEmpty(db) =>
                    ObjectExplorerDatabaseSecuritySynonymsStorage.CreatePartitionFunctionNodes(db, _partitionFunctions),
                ObjectExplorerFolderKind.DatabaseSecurity when !string.IsNullOrEmpty(db) =>
                    ObjectExplorerDatabaseSecuritySynonymsStorage.CreateDatabaseSecurityChildFolders(db),
                ObjectExplorerFolderKind.Users when !string.IsNullOrEmpty(db) =>
                    ObjectExplorerDatabaseSecuritySynonymsStorage.CreateUserNodes(db, _users),
                ObjectExplorerFolderKind.Roles when !string.IsNullOrEmpty(db) =>
                    ObjectExplorerDatabaseSecuritySynonymsStorage.CreateRolesChildFolders(db),
                ObjectExplorerFolderKind.DatabaseRoles when !string.IsNullOrEmpty(db) =>
                    ObjectExplorerDatabaseSecuritySynonymsStorage.CreateDatabaseRoleNodes(db, _databaseRoles),
                ObjectExplorerFolderKind.ApplicationRoles when !string.IsNullOrEmpty(db) =>
                    ObjectExplorerDatabaseSecuritySynonymsStorage.CreateApplicationRoleNodes(db, _applicationRoles),
                ObjectExplorerFolderKind.Schemas when !string.IsNullOrEmpty(db) =>
                    ObjectExplorerDatabaseSecuritySynonymsStorage.CreateSchemaNodes(db, _schemas),
                _ => []
            };

            foreach (var child in children)
                onChild(child);

            return Task.CompletedTask;
        }

        public Task<IQuerySession> OpenQuerySessionAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IQuerySession>(new FakeQuerySession(Profile.Server, Profile.Login, _nextSpid++));

        public Task<IQuerySession> OpenQuerySessionAsync(string database, CancellationToken cancellationToken = default) =>
            OpenQuerySessionAsync(cancellationToken);

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
