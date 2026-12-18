using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

public partial class ObjectExplorerDatabaseAvailabilityTests
{
    [AvaloniaFact]
    public async Task OE004_4_DatabaseTasksMenuShowsOrderedItemsAndGenerateScriptsOpensDialog()
    {
        var session = new AvailabilityFakeSession();
        var window = new MainWindow { Width = 960, Height = 640 };
        string? requestedGenerateScriptsDb = null;
        window.CreateGenerateScriptsCatalog = (_, databaseName) =>
        {
            requestedGenerateScriptsDb = databaseName;
            return new FakeCatalog();
        };
        window.Show();
        try
        {
            var (explorerView, databasesFolder) = await ConnectAndExpandDatabasesAsync(window, session);
            var sales = Assert.Single(databasesFolder.Children, c => c.DatabaseName == "Sales");

            var salesItem = FindTreeItem(explorerView.Tree, sales);
            var pos = salesItem.TranslatePoint(new Point(20, 8), window)!.Value;
            window.MouseDown(pos, MouseButton.Right, RawInputModifiers.None);
            window.MouseUp(pos, MouseButton.Right, RawInputModifiers.None);
            Update(window);

            Assert.Same(sales, window.Explorer.SelectedNode);
            var tasks = Assert.Single(
                explorerView.NodeContextMenu.Items.Cast<Control>().OfType<MenuItem>(),
                m => m.Name == "ObjectExplorerTasks");
            var taskControls = tasks.Items.Cast<Control>().ToArray();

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
                taskControls.Select(FormatMenuControl).ToArray());

            var takeOffline = Assert.Single(taskControls.OfType<MenuItem>(), m => m.Name == "ObjectExplorerTakeOffline");
            var bringOnline = Assert.Single(taskControls.OfType<MenuItem>(), m => m.Name == "ObjectExplorerBringOnline");
            var shrink = Assert.Single(taskControls.OfType<MenuItem>(), m => m.Name == "ObjectExplorerShrink");
            var backUp = Assert.Single(taskControls.OfType<MenuItem>(), m => m.Name == "ObjectExplorerBackUp");
            var restore = Assert.Single(taskControls.OfType<MenuItem>(), m => m.Name == "ObjectExplorerRestore");
            var generateScripts = Assert.Single(taskControls.OfType<MenuItem>(), m => m.Name == "ObjectExplorerGenerateScripts");
            var importFlatFile = Assert.Single(taskControls.OfType<MenuItem>(), m => m.Name == "ObjectExplorerImportFlatFile");
            var importData = Assert.Single(taskControls.OfType<MenuItem>(), m => m.Name == "ObjectExplorerImportData");
            var exportData = Assert.Single(taskControls.OfType<MenuItem>(), m => m.Name == "ObjectExplorerExportData");

            Assert.True(takeOffline.IsEnabled);
            Assert.True(takeOffline.Command!.CanExecute(null));
            Assert.False(bringOnline.IsEnabled);
            Assert.False(shrink.IsEnabled);
            Assert.False(backUp.IsEnabled);
            Assert.False(restore.IsEnabled);
            Assert.True(generateScripts.IsEnabled);
            Assert.True(generateScripts.Command!.CanExecute(null));
            Assert.True(importFlatFile.IsEnabled);
            Assert.False(importData.IsEnabled);
            Assert.False(exportData.IsEnabled);

            explorerView.NodeContextMenu.Hide();

            // OE-004 #4: Generate Scripts... opens DLG-009 for that database.
            generateScripts.Command.Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<WizardWindow>().Any());
            var wizard = Assert.Single(window.OwnedWindows.OfType<WizardWindow>());
            Assert.Equal("Generate Scripts", wizard.Title);
            Assert.Equal("Sales", requestedGenerateScriptsDb);
            wizard.Close();
            await WaitUntilAsync(window, () => window.OwnedWindows.Count == 0);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE004_4_TakeOfflineConfirmCancelDoesNotTakeDatabaseOffline()
    {
        var session = new AvailabilityFakeSession();
        var window = new MainWindow { Width = 960, Height = 640 };
        window.Show();
        try
        {
            var (explorerView, databasesFolder) = await ConnectAndExpandDatabasesAsync(window, session);
            var sales = Assert.Single(databasesFolder.Children, c => c.DatabaseName == "Sales");
            window.Explorer.SelectedNode = sales;
            Update(window);

            var tasks = GetTasksMenuItems(explorerView, sales);
            var takeOffline = Assert.Single(tasks, m => m.Name == "ObjectExplorerTakeOffline");
            Assert.True(takeOffline.Command!.CanExecute(null));
            takeOffline.Command.Execute(null);

            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<TakeOfflineConfirmDialog>().Any());
            var dialog = Assert.Single(window.OwnedWindows.OfType<TakeOfflineConfirmDialog>());

            var message = dialog.GetVisualDescendants().OfType<TextBlock>()
                .Single(tb => tb.Name == "TakeOfflineConfirmMessage");
            Assert.Contains("Sales", message.Text, StringComparison.Ordinal);

            var dropCheck = dialog.GetVisualDescendants().OfType<CheckBox>()
                .Single(cb => cb.Name == "DropActiveConnections");
            Assert.Equal("Drop all active connections", dropCheck.Content?.ToString());
            Assert.False(dropCheck.IsChecked);

            var cancelButton = dialog.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "Cancel");
            cancelButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await WaitUntilAsync(window, () => window.OwnedWindows.Count == 0);

            Assert.Empty(session.TakeOfflineCalls);
            Assert.Equal(ObjectExplorerNodeKind.Database, sales.Kind);
            Assert.Equal("Sales", sales.Text);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE004_4_TakeOfflineWithDropConnectionsAndBringOnlineUpdateTreeAndMenus()
    {
        var session = new AvailabilityFakeSession();
        var window = new MainWindow { Width = 960, Height = 640 };
        window.Show();
        try
        {
            var (explorerView, databasesFolder) = await ConnectAndExpandDatabasesAsync(window, session);
            var sales = Assert.Single(databasesFolder.Children, c => c.DatabaseName == "Sales");
            await window.Explorer.ExpandNodeAsync(sales);
            Update(window);
            Assert.True(sales.IsExpanded);

            window.Explorer.SelectedNode = sales;
            Update(window);

            // Take Offline with "Drop all active connections" checked.
            var onlineTasks = GetTasksMenuItems(explorerView, sales);
            var takeOffline = Assert.Single(onlineTasks, m => m.Name == "ObjectExplorerTakeOffline");
            takeOffline.Command!.Execute(null);

            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<TakeOfflineConfirmDialog>().Any());
            var dialog = Assert.Single(window.OwnedWindows.OfType<TakeOfflineConfirmDialog>());
            var dropCheck = dialog.GetVisualDescendants().OfType<CheckBox>()
                .Single(cb => cb.Name == "DropActiveConnections");
            dropCheck.IsChecked = true;

            var okButton = dialog.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "Ok");
            okButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            await WaitUntilAsync(window, () =>
                window.OwnedWindows.Count == 0 &&
                !window.IsChangingDatabaseAvailability &&
                !databasesFolder.IsLoading &&
                databasesFolder.Children.Any(c =>
                    c.DatabaseName == "Sales" && c.Kind == ObjectExplorerNodeKind.OfflineDatabase));

            Assert.Equal([("Sales", true)], session.TakeOfflineCalls);
            var offlineSales = Assert.Single(databasesFolder.Children, c => c.DatabaseName == "Sales");
            Assert.Equal("Sales (Offline)", offlineSales.Text);
            Assert.Equal(ObjectExplorerNodeKind.OfflineDatabase, offlineSales.Kind);
            Assert.False(offlineSales.ShowExpander);
            Assert.False(offlineSales.IsExpanded);
            Assert.Same(offlineSales, window.Explorer.SelectedNode);

            // Context menu on the now-offline database disables Take Offline and Generate Scripts and enables Bring Online.
            var offlineTasks = GetTasksMenuItems(explorerView, offlineSales);
            Assert.False(Assert.Single(offlineTasks, m => m.Name == "ObjectExplorerTakeOffline").IsEnabled);
            var bringOnline = Assert.Single(offlineTasks, m => m.Name == "ObjectExplorerBringOnline");
            Assert.True(bringOnline.IsEnabled);
            Assert.True(bringOnline.Command!.CanExecute(null));
            Assert.False(Assert.Single(offlineTasks, m => m.Name == "ObjectExplorerGenerateScripts").Command!.CanExecute(null));

            // Bring Online runs directly without a confirmation dialog and restores online availability.
            bringOnline.Command.Execute(null);
            await WaitUntilAsync(window, () =>
                !window.IsChangingDatabaseAvailability &&
                !databasesFolder.IsLoading &&
                databasesFolder.Children.Any(c =>
                    c.DatabaseName == "Sales" && c.Kind == ObjectExplorerNodeKind.Database));

            Assert.Empty(window.OwnedWindows);
            Assert.Equal(["Sales"], session.BringOnlineCalls);
            var onlineSales = Assert.Single(databasesFolder.Children, c => c.DatabaseName == "Sales");
            Assert.Equal("Sales", onlineSales.Text);
            Assert.Equal(ObjectExplorerNodeKind.Database, onlineSales.Kind);
            Assert.True(onlineSales.ShowExpander);
            Assert.Same(onlineSales, window.Explorer.SelectedNode);

            var restoredTasks = GetTasksMenuItems(explorerView, onlineSales);
            Assert.True(Assert.Single(restoredTasks, m => m.Name == "ObjectExplorerTakeOffline").IsEnabled);
            Assert.False(Assert.Single(restoredTasks, m => m.Name == "ObjectExplorerBringOnline").IsEnabled);
            Assert.True(Assert.Single(restoredTasks, m => m.Name == "ObjectExplorerGenerateScripts").Command!.CanExecute(null));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE004_4_TakeOfflineWithoutDropConnectionsPassesFalse()
    {
        var session = new AvailabilityFakeSession();
        var window = new MainWindow { Width = 960, Height = 640 };
        window.Show();
        try
        {
            var (explorerView, databasesFolder) = await ConnectAndExpandDatabasesAsync(window, session);
            var sales = Assert.Single(databasesFolder.Children, c => c.DatabaseName == "Sales");
            window.Explorer.SelectedNode = sales;
            Update(window);

            var takeOffline = Assert.Single(GetTasksMenuItems(explorerView, sales), m => m.Name == "ObjectExplorerTakeOffline");
            takeOffline.Command!.Execute(null);

            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<TakeOfflineConfirmDialog>().Any());
            var dialog = Assert.Single(window.OwnedWindows.OfType<TakeOfflineConfirmDialog>());
            var okButton = dialog.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "Ok");
            okButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            await WaitUntilAsync(window, () =>
                window.OwnedWindows.Count == 0 &&
                !window.IsChangingDatabaseAvailability &&
                !databasesFolder.IsLoading &&
                databasesFolder.Children.Any(c =>
                    c.DatabaseName == "Sales" && c.Kind == ObjectExplorerNodeKind.OfflineDatabase));

            Assert.Equal([("Sales", false)], session.TakeOfflineCalls);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE004_4_ServerErrorsShowErrorDialogAndKeepDatabaseStateUnchanged()
    {
        var session = new AvailabilityFakeSession
        {
            FailTakeOffline = new InvalidOperationException("User does not have permission to alter database 'Sales'."),
            FailBringOnline = new InvalidOperationException("Unable to open the physical file for 'Archive'.")
        };
        var window = new MainWindow { Width = 960, Height = 640 };
        window.Show();
        try
        {
            var (explorerView, databasesFolder) = await ConnectAndExpandDatabasesAsync(window, session);
            var sales = Assert.Single(databasesFolder.Children, c => c.DatabaseName == "Sales");
            window.Explorer.SelectedNode = sales;
            Update(window);

            // Take Offline failure opens ErrorDialog and keeps Sales online.
            var takeOffline = Assert.Single(GetTasksMenuItems(explorerView, sales), m => m.Name == "ObjectExplorerTakeOffline");
            takeOffline.Command!.Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<TakeOfflineConfirmDialog>().Any());
            var confirm = Assert.Single(window.OwnedWindows.OfType<TakeOfflineConfirmDialog>());
            confirm.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "Ok")
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<ErrorDialog>().Any());
            var offlineError = Assert.Single(window.OwnedWindows.OfType<ErrorDialog>());
            Assert.Equal("Take Offline", offlineError.Title);
            offlineError.Close();
            await WaitUntilAsync(window, () => window.OwnedWindows.Count == 0 && !window.IsChangingDatabaseAvailability);
            Assert.Equal(ObjectExplorerNodeKind.Database, sales.Kind);

            // Bring Online failure opens ErrorDialog and keeps Archive offline.
            var archive = Assert.Single(databasesFolder.Children, c => c.DatabaseName == "Archive");
            window.Explorer.SelectedNode = archive;
            Update(window);

            var bringOnline = Assert.Single(GetTasksMenuItems(explorerView, archive), m => m.Name == "ObjectExplorerBringOnline");
            bringOnline.Command!.Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<ErrorDialog>().Any());
            var onlineError = Assert.Single(window.OwnedWindows.OfType<ErrorDialog>());
            Assert.Equal("Bring Online", onlineError.Title);
            onlineError.Close();
            await WaitUntilAsync(window, () => window.OwnedWindows.Count == 0 && !window.IsChangingDatabaseAvailability);
            Assert.Equal(ObjectExplorerNodeKind.OfflineDatabase, archive.Kind);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task O21_CaptureTakeOfflineScreenshotsWhenRequested()
    {
        var outputDir = Environment.GetEnvironmentVariable("TSDM_CAPTURE_O21_DIR");
        if (string.IsNullOrWhiteSpace(outputDir))
            return;

        Directory.CreateDirectory(outputDir);
        await CaptureThemeAsync(ThemeVariant.Light,
            Path.Combine(outputDir, "O-21-light.png"),
            Path.Combine(outputDir, "O-21-confirm-light.png"));
        await CaptureThemeAsync(ThemeVariant.Dark,
            Path.Combine(outputDir, "O-21-dark.png"),
            Path.Combine(outputDir, "O-21-confirm-dark.png"));

        static async Task CaptureThemeAsync(ThemeVariant theme, string treePath, string confirmPath)
        {
            var session = new AvailabilityFakeSession();
            var window = new MainWindow
            {
                Width = 960,
                Height = 640,
                RequestedThemeVariant = theme
            };
            window.Show();
            try
            {
                var (explorerView, databasesFolder) = await ConnectAndExpandDatabasesAsync(window, session);
                var sales = Assert.Single(databasesFolder.Children, c => c.DatabaseName == "Sales");
                window.Explorer.SelectedNode = sales;
                Update(window);

                // Capture Take Offline confirmation dialog with "Drop all active connections" checked.
                var takeOffline = Assert.Single(GetTasksMenuItems(explorerView, sales), m => m.Name == "ObjectExplorerTakeOffline");
                takeOffline.Command!.Execute(null);
                await WaitUntilAsync(window, () => window.OwnedWindows.OfType<TakeOfflineConfirmDialog>().Any());
                var confirm = Assert.Single(window.OwnedWindows.OfType<TakeOfflineConfirmDialog>());
                confirm.GetVisualDescendants().OfType<CheckBox>().Single(cb => cb.Name == "DropActiveConnections").IsChecked = true;
                Update(confirm);

                var width = Math.Max(1, (int)Math.Ceiling(confirm.Bounds.Width));
                var height = Math.Max(1, (int)Math.Ceiling(confirm.Bounds.Height));
                using (var confirmBitmap = new RenderTargetBitmap(new PixelSize(width, height), new Vector(96, 96)))
                {
                    confirmBitmap.Render(confirm);
                    confirmBitmap.Save(confirmPath, new PngBitmapEncoderOptions());
                }

                // Accept taking Sales offline so the tree screenshot shows the resulting (Offline) state & badge.
                confirm.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "Ok")
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await WaitUntilAsync(window, () =>
                    window.OwnedWindows.Count == 0 &&
                    !window.IsChangingDatabaseAvailability &&
                    !databasesFolder.IsLoading &&
                    databasesFolder.Children.Any(c =>
                        c.DatabaseName == "Sales" && c.Kind == ObjectExplorerNodeKind.OfflineDatabase));
                Update(window);

                using (var bitmap = new RenderTargetBitmap(new PixelSize(960, 640), new Vector(96, 96)))
                {
                    bitmap.Render(window);
                    bitmap.Save(treePath, new PngBitmapEncoderOptions());
                }
            }
            finally
            {
                window.Close();
            }
        }
    }

    private static async Task<(ObjectExplorerView View, ObjectExplorerNode DatabasesFolder)> ConnectAndExpandDatabasesAsync(
        MainWindow window,
        AvailabilityFakeSession session)
    {
        var (serverRoot, _) = window.Explorer.ConnectServer(session);
        var databasesFolder = Assert.Single(serverRoot.Children, c => c.FolderKind == ObjectExplorerFolderKind.Databases);
        await window.Explorer.ExpandNodeAsync(databasesFolder);
        Update(window);

        var explorerView = Assert.Single(window.GetVisualDescendants().OfType<ObjectExplorerView>());
        return (explorerView, databasesFolder);
    }

    private static MenuItem[] GetTasksMenuItems(ObjectExplorerView view, ObjectExplorerNode databaseNode)
    {
        var controls = view.BuildNodeContextMenuItems(databaseNode);
        var tasks = Assert.Single(controls.OfType<MenuItem>(), m => m.Name == "ObjectExplorerTasks");
        return tasks.Items.Cast<Control>().OfType<MenuItem>().ToArray();
    }

    private static TreeViewItem FindTreeItem(TreeView tree, ObjectExplorerNode node) =>
        Assert.Single(tree.GetVisualDescendants().OfType<TreeViewItem>(), item => ReferenceEquals(item.DataContext, node));

    private static string FormatMenuControl(Control control) =>
        control is Separator ? "---" : ((MenuItem)control).Header?.ToString() ?? string.Empty;

    private static void Update(TopLevel topLevel)
    {
        Dispatcher.UIThread.RunJobs();
        topLevel.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static async Task WaitUntilAsync(TopLevel topLevel, Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
        while (!condition())
        {
            if (DateTime.UtcNow >= deadline)
                throw new TimeoutException("Timed out waiting for UI condition.");
            Update(topLevel);
            await Task.Delay(10);
        }
        Update(topLevel);
    }

    private sealed class FakeCatalog : IGenerateScriptsObjectCatalog
    {
        public Task<IReadOnlyList<GenerateScriptsObjectCategory>> GetAvailableCategoriesAsync(
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<GenerateScriptsObjectCategory>>([]);

        public Task<IReadOnlyList<GenerateScriptsObjectItem>> GetObjectsAsync(
            GenerateScriptsObjectCategory category,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<GenerateScriptsObjectItem>>([]);
    }

    private sealed class AvailabilityFakeSession : IServerSession
    {
        private readonly Dictionary<string, string> _databaseStates = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Archive"] = "OFFLINE",
            ["Sales"] = "ONLINE"
        };

        public Func<string, IFlatFileCatalog>? FlatFileCatalog { get; init; }
        public int TableLoads { get; private set; }

        public IFlatFileCatalog CreateFlatFileCatalog(string database) => FlatFileCatalog!(database);

        public List<(string Database, bool DropActiveConnections)> TakeOfflineCalls { get; } = [];
        public List<string> BringOnlineCalls { get; } = [];
        public Exception? FailTakeOffline { get; set; }
        public Exception? FailBringOnline { get; set; }

        public ConnectionProfile Profile { get; } = new("srv01", "sa");
        public ServerFacts Facts { get; } = new("srv01", "16.0.4135", "sa");

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Facts);

        public Task LoadChildrenAsync(
            ObjectExplorerNode node,
            Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default)
        {
            if (node.FolderKind == ObjectExplorerFolderKind.Databases)
            {
                var entries = _databaseStates
                    .Select((kvp, index) => new DatabaseCatalogEntry(kvp.Key, 5 + index, kvp.Value, false, "MULTI_USER"));
                foreach (var child in ObjectExplorerDatabases.CreateDatabasesFolderChildren(entries))
                    onChild(child);
            }
            else if (node.FolderKind == ObjectExplorerFolderKind.Database && !string.IsNullOrEmpty(node.DatabaseName))
            {
                foreach (var folder in ObjectExplorerDatabases.CreateDatabaseChildFolders(node.DatabaseName))
                    onChild(folder);
            }
            else if (node.FolderKind == ObjectExplorerFolderKind.Tables)
                TableLoads++;

            return Task.CompletedTask;
        }

        public Task TakeDatabaseOfflineAsync(
            string databaseName,
            bool dropActiveConnections,
            CancellationToken cancellationToken = default)
        {
            if (FailTakeOffline != null)
                return Task.FromException(FailTakeOffline);

            TakeOfflineCalls.Add((databaseName, dropActiveConnections));
            _databaseStates[databaseName] = "OFFLINE";
            return Task.CompletedTask;
        }

        public Task BringDatabaseOnlineAsync(
            string databaseName,
            CancellationToken cancellationToken = default)
        {
            if (FailBringOnline != null)
                return Task.FromException(FailBringOnline);

            BringOnlineCalls.Add(databaseName);
            _databaseStates[databaseName] = "ONLINE";
            return Task.CompletedTask;
        }

        public Task<IQuerySession> OpenQuerySessionAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IQuerySession> OpenQuerySessionAsync(string database, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
