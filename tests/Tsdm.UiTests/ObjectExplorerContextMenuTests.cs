using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

public class ObjectExplorerContextMenuTests
{
    private static readonly string[] ForbiddenTerms = ["PowerShell", "Policies", "Facets", "Azure"];

    [AvaloniaFact]
    public async Task OE004_3_RightClickUserDatabaseShowsOrderedMenuAndOpensQueryOnThatDatabase()
    {
        var session = new ContextMenuFakeSession();
        var window = CreateWindow(session);
        window.Show();
        try
        {
            var (explorerView, serverRoot, databasesFolder) = await ConnectAndExpandDatabasesAsync(window, session);
            var sales = Assert.Single(databasesFolder.Children, c => c.DatabaseName == "Sales");

            var salesItem = FindTreeItem(explorerView.Tree, sales);
            var pos = salesItem.TranslatePoint(new Point(20, 8), window)!.Value;
            window.MouseDown(pos, MouseButton.Right, RawInputModifiers.None);
            window.MouseUp(pos, MouseButton.Right, RawInputModifiers.None);
            Update(window);

            Assert.Same(sales, window.Explorer.SelectedNode);
            Assert.True(explorerView.NodeContextMenu.IsOpen);

            var controls = explorerView.NodeContextMenu.Items.Cast<Control>().ToArray();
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
                controls.Select(FormatMenuControl).ToArray());

            // No bold item on a database node.
            Assert.All(controls.OfType<MenuItem>(), m => Assert.NotEqual(FontWeight.Bold, m.FontWeight));

            // Clicking New Query opens a query session specifically on Sales.
            var newQuery = Assert.Single(controls.OfType<MenuItem>(), m => m.Name == "ObjectExplorerNewQuery");
            Assert.True(newQuery.Command!.CanExecute(null));
            newQuery.Command.Execute(null);
            await FlushAsync(window);

            Assert.Contains("Sales", session.OpenedQueryDatabases);
            explorerView.NodeContextMenu.Hide();

            // Verify server root menu too.
            var serverControls = explorerView.BuildNodeContextMenuItems(serverRoot);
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
                serverControls.Select(FormatMenuControl).ToArray());
            Assert.False(Assert.Single(serverControls.OfType<MenuItem>(), m => m.Name == "ObjectExplorerRegister").IsEnabled);
            Assert.False(Assert.Single(serverControls.OfType<MenuItem>(), m => m.Name == "ObjectExplorerActivityMonitor").IsEnabled);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE004_6_SystemDatabaseHasNoRenameOrDeleteAndOfflineDatabaseTogglesTasks()
    {
        var session = new ContextMenuFakeSession();
        var window = CreateWindow(session);
        window.Show();
        try
        {
            var (explorerView, _, databasesFolder) = await ConnectAndExpandDatabasesAsync(window, session);

            var sysFolder = Assert.Single(databasesFolder.Children, c => c.FolderKind == ObjectExplorerFolderKind.SystemDatabases);
            sysFolder.IsExpanded = true;
            await WaitUntilAsync(window, () => !sysFolder.IsLoading && sysFolder.Children.Count > 0);
            var master = Assert.Single(sysFolder.Children, c => c.DatabaseName == "master");

            var masterControls = explorerView.BuildNodeContextMenuItems(master);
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
                masterControls.Select(FormatMenuControl).ToArray());
            Assert.DoesNotContain(masterControls.OfType<MenuItem>(), m => m.Name is "ObjectExplorerRename" or "ObjectExplorerDelete");

            var masterTasks = Assert.Single(masterControls.OfType<MenuItem>(), m => m.Name == "ObjectExplorerTasks");
            Assert.Equal(
                ["Shrink", "---", "Back Up...", "---", "Generate Scripts..."],
                masterTasks.Items.Cast<Control>().Select(FormatMenuControl).ToArray());

            // Offline database disables Take Offline and enables Bring Online in the model (command still gates execution until O-21).
            var archive = Assert.Single(databasesFolder.Children, c => c.DatabaseName == "Archive");
            var archiveControls = explorerView.BuildNodeContextMenuItems(archive);
            var archiveTasks = Assert.Single(archiveControls.OfType<MenuItem>(), m => m.Name == "ObjectExplorerTasks")
                .Items.Cast<Control>().ToArray();
            var takeOffline = Assert.Single(archiveTasks.OfType<MenuItem>(), m => m.Name == "ObjectExplorerTakeOffline");
            Assert.False(takeOffline.IsEnabled);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE004_8_BoldDefaultItemsRenderBoldAndNoForbiddenItemsExistInUiMenus()
    {
        var session = new ContextMenuFakeSession();
        var window = CreateWindow(session);
        window.Show();
        try
        {
            var (explorerView, serverRoot, databasesFolder) = await ConnectAndExpandDatabasesAsync(window, session);
            var sales = Assert.Single(databasesFolder.Children, c => c.DatabaseName == "Sales");
            sales.IsExpanded = true;
            await WaitUntilAsync(window, () => !sales.IsLoading && sales.Children.Count >= 3);

            // Column -> bold Properties
            var column = Assert.Single(sales.Children, c => c.Kind == ObjectExplorerNodeKind.Column);
            var colItems = explorerView.BuildNodeContextMenuItems(column).OfType<MenuItem>().ToArray();
            var colBold = Assert.Single(colItems, m => m.FontWeight == FontWeight.Bold);
            Assert.Equal("Properties", colBold.Header?.ToString());

            // Trigger -> bold Modify
            var trigger = Assert.Single(sales.Children, c => c.Kind == ObjectExplorerNodeKind.Trigger);
            var trigItems = explorerView.BuildNodeContextMenuItems(trigger).OfType<MenuItem>().ToArray();
            var trigBold = Assert.Single(trigItems, m => m.FontWeight == FontWeight.Bold);
            Assert.Equal("Modify", trigBold.Header?.ToString());

            // Default constraint -> no bold item
            var defConstraint = Assert.Single(sales.Children, c => c.Kind == ObjectExplorerNodeKind.DefaultConstraint);
            Assert.DoesNotContain(
                explorerView.BuildNodeContextMenuItems(defConstraint).OfType<MenuItem>(),
                m => m.FontWeight == FontWeight.Bold);

            // Check no forbidden labels in server, Databases, System Databases, Snapshots, user DB, system DB menus.
            var sysFolder = Assert.Single(databasesFolder.Children, c => c.FolderKind == ObjectExplorerFolderKind.SystemDatabases);
            var snapFolder = Assert.Single(databasesFolder.Children, c => c.FolderKind == ObjectExplorerFolderKind.DatabaseSnapshots);
            foreach (var node in new[] { serverRoot, databasesFolder, sysFolder, snapFolder, sales, column, trigger, defConstraint })
            {
                AssertNoForbiddenMenuControls(explorerView.BuildNodeContextMenuItems(node));
            }
        }
        finally
        {
            window.Close();
        }
    }

    private static void AssertNoForbiddenMenuControls(IEnumerable<Control> controls)
    {
        foreach (var menuItem in controls.OfType<MenuItem>())
        {
            var header = menuItem.Header?.ToString() ?? string.Empty;
            foreach (var forbidden in ForbiddenTerms)
                Assert.DoesNotContain(forbidden, header, StringComparison.OrdinalIgnoreCase);

            if (menuItem.Items.Count > 0)
                AssertNoForbiddenMenuControls(menuItem.Items.Cast<Control>());
        }
    }

    [AvaloniaFact]
    public async Task O14_CaptureDatabaseContextMenuScreenshotsWhenRequested()
    {
        var outputDir = Environment.GetEnvironmentVariable("TSDM_CAPTURE_O14_DIR");
        if (string.IsNullOrWhiteSpace(outputDir))
            return;

        Directory.CreateDirectory(outputDir);
        await CaptureThemeAsync(ThemeVariant.Light, Path.Combine(outputDir, "O-14-light.png"));
        await CaptureThemeAsync(ThemeVariant.Dark, Path.Combine(outputDir, "O-14-dark.png"));

        static async Task CaptureThemeAsync(ThemeVariant theme, string outputPath)
        {
            var session = new ContextMenuFakeSession();
            var window = new MainWindow
            {
                Width = 960,
                Height = 640,
                RequestedThemeVariant = theme
            };
            window.Show();
            try
            {
                var (explorerView, _, databasesFolder) = await ConnectAndExpandDatabasesAsync(window, session);
                var sales = Assert.Single(databasesFolder.Children, c => c.DatabaseName == "Sales");
                window.Explorer.SelectedNode = sales;
                Update(window);

                var salesItem = FindTreeItem(explorerView.Tree, sales);
                explorerView.ShowContextMenuForNode(sales, salesItem);
                Update(window);

                using var bitmap = new RenderTargetBitmap(new PixelSize(960, 640), new Vector(96, 96));
                bitmap.Render(window);
                bitmap.Save(outputPath, new PngBitmapEncoderOptions());
                explorerView.NodeContextMenu.Hide();
            }
            finally
            {
                window.Close();
            }
        }
    }

    private static MainWindow CreateWindow(ContextMenuFakeSession session) =>
        new()
        {
            Width = 1120,
            Height = 720,
            OpenExplorerSession = (_, _, _, _) => Task.FromResult<IServerSession>(session)
        };

    private static async Task<(ObjectExplorerView View, ObjectExplorerNode Server, ObjectExplorerNode Databases)>
        ConnectAndExpandDatabasesAsync(MainWindow window, ContextMenuFakeSession? session = null)
    {
        Update(window);
        session ??= new ContextMenuFakeSession();
        var (serverRoot, _) = window.Explorer.ConnectServer(session);
        var databasesFolder = Assert.Single(serverRoot.Children, c => c.FolderKind == ObjectExplorerFolderKind.Databases);
        await window.Explorer.ExpandNodeAsync(databasesFolder);
        Update(window);

        var explorerView = Assert.Single(window.GetVisualDescendants().OfType<ObjectExplorerView>());
        return (explorerView, serverRoot, databasesFolder);
    }

    private static TreeViewItem FindTreeItem(TreeView tree, ObjectExplorerNode node) =>
        Assert.Single(
            tree.GetVisualDescendants().OfType<TreeViewItem>(),
            item => ReferenceEquals(item.DataContext, node));

    private static string FormatMenuControl(Control control) => control switch
    {
        Separator => "---",
        MenuItem item => item.Header?.ToString() ?? string.Empty,
        _ => control.GetType().Name
    };

    private static void Update(TopLevel window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static async Task FlushAsync(TopLevel window)
    {
        await Task.Yield();
        Update(window);
    }

    private static async Task WaitUntilAsync(TopLevel window, Func<bool> condition)
    {
        for (var i = 0; i < 60 && !condition(); i++)
        {
            await Task.Delay(10);
            Update(window);
        }
        Assert.True(condition());
    }

    private sealed class ContextMenuFakeSession : IServerSession
    {
        private static readonly DatabaseCatalogEntry[] Catalog =
        [
            new("master", 1, "ONLINE", false, "MULTI_USER"),
            new("model", 3, "ONLINE", false, "MULTI_USER"),
            new("msdb", 4, "ONLINE", false, "MULTI_USER"),
            new("tempdb", 2, "ONLINE", false, "MULTI_USER"),
            new("Sales", 5, "ONLINE", false, "MULTI_USER"),
            new("Archive", 6, "OFFLINE", false, "MULTI_USER")
        ];

        public List<string> OpenedQueryDatabases { get; } = [];

        public ConnectionProfile Profile { get; } = new("srv01", "sa");
        public ServerFacts Facts { get; } = new("srv01", "16.0.4135", "sa");
        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) => Task.FromResult(Facts);

        public Task LoadChildrenAsync(
            ObjectExplorerNode node,
            Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default)
        {
            if (node.FolderKind == ObjectExplorerFolderKind.Databases)
            {
                foreach (var child in ObjectExplorerDatabases.CreateDatabasesFolderChildren(Catalog))
                    onChild(child);
            }
            else if (node.FolderKind == ObjectExplorerFolderKind.SystemDatabases)
            {
                foreach (var child in ObjectExplorerDatabases.CreateSystemDatabaseNodes(Catalog))
                    onChild(child);
            }
            else if (node.FolderKind == ObjectExplorerFolderKind.Database && node.DatabaseName == "Sales")
            {
                onChild(new ObjectExplorerNodeDescriptor(
                    "Column:Id", "Id (int, not null)", ObjectExplorerNodeKind.Column, ObjectExplorerFolderKind.None,
                    DatabaseName: "Sales", SchemaName: "dbo", ObjectName: "Id"));
                onChild(new ObjectExplorerNodeDescriptor(
                    "Trigger:TR_Orders", "TR_Orders", ObjectExplorerNodeKind.Trigger, ObjectExplorerFolderKind.None,
                    DatabaseName: "Sales", SchemaName: "dbo", ObjectName: "TR_Orders"));
                onChild(new ObjectExplorerNodeDescriptor(
                    "Default:DF_Orders", "DF_Orders", ObjectExplorerNodeKind.DefaultConstraint, ObjectExplorerFolderKind.None,
                    DatabaseName: "Sales", SchemaName: "dbo", ObjectName: "DF_Orders"));
            }
            return Task.CompletedTask;
        }

        public Task<IQuerySession> OpenQuerySessionAsync(CancellationToken cancellationToken = default) =>
            OpenQuerySessionAsync("master", cancellationToken);

        public Task<IQuerySession> OpenQuerySessionAsync(string databaseName, CancellationToken cancellationToken = default)
        {
            OpenedQueryDatabases.Add(databaseName);
            return Task.FromResult<IQuerySession>(new StubQuerySession(Profile.Server, Profile.Login, databaseName));
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class StubQuerySession(string server, string login, string database) : IQuerySession
    {
        public string Server { get; } = server;
        public string Login { get; } = login;
        public string Database { get; } = database;
        public int Spid => 55;
        public ConnectionProfile? Profile => new(Server, Login) { Database = Database };

        public Task<BatchResult> ExecuteAsync(string sql, Action<BatchEvent> receive, CancellationToken cancellationToken = default) =>
            Task.FromResult(new BatchResult(BatchOutcome.Succeeded, CanReuseConnection: true));

        public Task<IQuerySession> OpenSiblingAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IQuerySession>(new StubQuerySession(Server, Login, Database));

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
