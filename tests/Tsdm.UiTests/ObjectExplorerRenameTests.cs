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

public class ObjectExplorerRenameTests
{
    [AvaloniaFact]
    public async Task OE004_11_F2RenameTablePromptsWhenOptionOnRunsSpRenameAndUpdatesNode()
    {
        var session = new RenameUiFakeSession();
        var window = CreateWindow(session);
        window.Show();
        try
        {
            var (explorerView, tablesFolder, orders) = await ConnectAndExpandOrdersTableAsync(window, session);
            window.Explorer.SelectedNode = orders;
            explorerView.Tree.Focus();
            Update(window);

            // Press F2 to start in-place editing of the name part only.
            window.KeyPressQwerty(PhysicalKey.F2, RawInputModifiers.None);
            Update(window);

            Assert.True(explorerView.IsRenaming);
            var renameBox = Assert.IsType<TextBox>(explorerView.ActiveRenameBox);
            Assert.Equal("Orders", renameBox.Text);

            var prefix = explorerView.GetVisualDescendants().OfType<TextBlock>()
                .Single(tb => tb.Name == "ObjectExplorerRenamePrefix");
            Assert.Equal("dbo.", prefix.Text);

            // Edit the name and press Enter to commit -> confirmation dialog appears (option defaults to true).
            renameBox.Text = "CustomerOrders";
            renameBox.Focus();
            Update(window);
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);

            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<RenameConfirmDialog>().Any());
            Assert.False(explorerView.IsRenaming);

            var confirmDialog = Assert.Single(window.OwnedWindows.OfType<RenameConfirmDialog>());
            var message = confirmDialog.GetVisualDescendants().OfType<TextBlock>()
                .Single(tb => tb.Name == "RenameConfirmMessage");
            Assert.Equal("Are you sure you want to rename 'dbo.Orders' to 'dbo.CustomerOrders'?", message.Text);

            // Confirm with Yes -> server runs sp_rename and node shows the new name.
            var yesButton = confirmDialog.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "Yes");
            yesButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            await WaitUntilAsync(window, () =>
                window.OwnedWindows.Count == 0 &&
                !explorerView.IsCommittingRename &&
                !tablesFolder.IsLoading &&
                tablesFolder.Children.Any(c => c.ObjectName == "CustomerOrders"));

            var executed = Assert.Single(session.ExecutedRenames);
            Assert.Equal(ObjectExplorerRenameKind.Table, executed.Target.Kind);
            Assert.Equal("dbo", executed.Target.SchemaName);
            Assert.Equal("Orders", executed.Target.CurrentName);
            Assert.Equal("CustomerOrders", executed.NewName);
            Assert.Equal(
                "EXEC sys.sp_rename N'[dbo].[Orders]', N'CustomerOrders', N'OBJECT';",
                ObjectExplorerRenameSql.BuildRenameStatement(executed.Target, executed.NewName));

            Assert.NotNull(window.Explorer.SelectedNode);
            Assert.Equal("dbo.CustomerOrders", window.Explorer.SelectedNode!.Text);
            Assert.DoesNotContain(tablesFolder.Children, c => c.ObjectName == "Orders");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE004_11_F2RenameConfirmationNoCancelsWithoutCallingServer()
    {
        var session = new RenameUiFakeSession();
        var window = CreateWindow(session);
        window.Show();
        try
        {
            var (explorerView, _, orders) = await ConnectAndExpandOrdersTableAsync(window, session);
            window.Explorer.SelectedNode = orders;
            explorerView.Tree.Focus();
            Update(window);

            window.KeyPressQwerty(PhysicalKey.F2, RawInputModifiers.None);
            Update(window);

            var renameBox = Assert.IsType<TextBox>(explorerView.ActiveRenameBox);
            renameBox.Text = "OrdersCancelled";
            renameBox.Focus();
            Update(window);
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);

            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<RenameConfirmDialog>().Any());
            var confirmDialog = Assert.Single(window.OwnedWindows.OfType<RenameConfirmDialog>());
            var noButton = confirmDialog.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "No");
            noButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            await WaitUntilAsync(window, () => window.OwnedWindows.Count == 0);

            Assert.Empty(session.ExecutedRenames);
            Assert.Equal("dbo.Orders", orders.Text);
            Assert.Equal("Orders", orders.ObjectName);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE004_11_ContextMenuRenameSkipsConfirmationEvenWhenOptionIsEnabled()
    {
        var session = new RenameUiFakeSession();
        var (window, settings, tempDir) = CreateWindowWithSettings();
        window.Show();
        try
        {
            Assert.True(settings.Get(SettingsStore.ObjectExplorerPromptRenameSchemaObjects));

            var (explorerView, tablesFolder, orders) = await ConnectAndExpandOrdersTableAsync(window, session);
            window.Explorer.SelectedNode = orders;
            Update(window);

            var ordersItem = FindTreeItem(explorerView.Tree, orders);
            explorerView.ShowContextMenuForNode(orders, ordersItem);
            Update(window);

            var renameMenuItem = explorerView.NodeContextMenu.Items
                .OfType<MenuItem>()
                .Single(m => m.Name == "ObjectExplorerRename");
            Assert.True(renameMenuItem.Command!.CanExecute(null));
            renameMenuItem.Command.Execute(null);
            Update(window);

            Assert.True(explorerView.IsRenaming);
            var renameBox = Assert.IsType<TextBox>(explorerView.ActiveRenameBox);
            renameBox.Text = "OrdersViaMenu";
            renameBox.Focus();
            Update(window);
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);

            await WaitUntilAsync(window, () =>
                !explorerView.IsCommittingRename &&
                !tablesFolder.IsLoading &&
                tablesFolder.Children.Any(c => c.ObjectName == "OrdersViaMenu"));

            Assert.Empty(window.OwnedWindows);
            var executed = Assert.Single(session.ExecutedRenames);
            Assert.Equal("OrdersViaMenu", executed.NewName);
            Assert.Equal("dbo.OrdersViaMenu", window.Explorer.SelectedNode!.Text);
        }
        finally
        {
            window.Close();
            tempDir.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task OE004_11_OptionDisabledSkipsConfirmationOnF2()
    {
        var session = new RenameUiFakeSession();
        var (window, settings, tempDir) = CreateWindowWithSettings();
        settings.Set(SettingsStore.ObjectExplorerPromptRenameSchemaObjects, false);
        window.Show();
        try
        {
            var (explorerView, tablesFolder, orders) = await ConnectAndExpandOrdersTableAsync(window, session);
            window.Explorer.SelectedNode = orders;
            explorerView.Tree.Focus();
            Update(window);

            window.KeyPressQwerty(PhysicalKey.F2, RawInputModifiers.None);
            Update(window);

            var renameBox = Assert.IsType<TextBox>(explorerView.ActiveRenameBox);
            renameBox.Text = "OrdersNoPrompt";
            renameBox.Focus();
            Update(window);
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);

            await WaitUntilAsync(window, () =>
                !explorerView.IsCommittingRename &&
                !tablesFolder.IsLoading &&
                tablesFolder.Children.Any(c => c.ObjectName == "OrdersNoPrompt"));

            Assert.Empty(window.OwnedWindows);
            var executed = Assert.Single(session.ExecutedRenames);
            Assert.Equal("OrdersNoPrompt", executed.NewName);
            Assert.Equal("dbo.OrdersNoPrompt", window.Explorer.SelectedNode!.Text);
        }
        finally
        {
            window.Close();
            tempDir.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task OE004_11_ServerErrorRestoresOldNameAndShowsErrorMessage()
    {
        var session = new RenameUiFakeSession
        {
            NextError = new InvalidOperationException("There is already an object named 'Customers' in the database.")
        };
        var (window, settings, tempDir) = CreateWindowWithSettings();
        settings.Set(SettingsStore.ObjectExplorerPromptRenameSchemaObjects, false);
        window.Show();
        try
        {
            var (explorerView, _, orders) = await ConnectAndExpandOrdersTableAsync(window, session);
            window.Explorer.SelectedNode = orders;
            explorerView.Tree.Focus();
            Update(window);

            window.KeyPressQwerty(PhysicalKey.F2, RawInputModifiers.None);
            Update(window);

            var renameBox = Assert.IsType<TextBox>(explorerView.ActiveRenameBox);
            renameBox.Text = "Customers";
            renameBox.Focus();
            Update(window);
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);

            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<ErrorDialog>().Any());
            var errorDialog = Assert.Single(window.OwnedWindows.OfType<ErrorDialog>());
            var allTexts = string.Join(" ", errorDialog.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text));
            Assert.Contains("Customers", allTexts, StringComparison.Ordinal);

            // Node keeps its original name after the server error.
            Assert.Equal("dbo.Orders", orders.Text);
            Assert.Equal("Orders", orders.ObjectName);

            errorDialog.Close();
            await WaitUntilAsync(window, () => window.OwnedWindows.Count == 0);
        }
        finally
        {
            window.Close();
            tempDir.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task OE004_11_EscapeEmptyAndUnchangedCancelSilentlyWithoutPromptOrServerCall()
    {
        var session = new RenameUiFakeSession();
        var window = CreateWindow(session);
        window.Show();
        try
        {
            var (explorerView, _, orders) = await ConnectAndExpandOrdersTableAsync(window, session);
            window.Explorer.SelectedNode = orders;
            explorerView.Tree.Focus();
            Update(window);

            // 1. Escape cancels.
            window.KeyPressQwerty(PhysicalKey.F2, RawInputModifiers.None);
            Update(window);
            var renameBox = Assert.IsType<TextBox>(explorerView.ActiveRenameBox);
            renameBox.Text = "WillCancel";
            renameBox.Focus();
            Update(window);
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Update(window);
            Assert.False(explorerView.IsRenaming);
            Assert.Empty(window.OwnedWindows);
            Assert.Empty(session.ExecutedRenames);
            Assert.Equal("dbo.Orders", orders.Text);

            // 2. Empty string cancels silently.
            window.KeyPressQwerty(PhysicalKey.F2, RawInputModifiers.None);
            Update(window);
            renameBox = Assert.IsType<TextBox>(explorerView.ActiveRenameBox);
            renameBox.Text = "   ";
            renameBox.Focus();
            Update(window);
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Update(window);
            Assert.False(explorerView.IsRenaming);
            Assert.Empty(window.OwnedWindows);
            Assert.Empty(session.ExecutedRenames);
            Assert.Equal("dbo.Orders", orders.Text);

            // 3. Unchanged name cancels silently.
            window.KeyPressQwerty(PhysicalKey.F2, RawInputModifiers.None);
            Update(window);
            renameBox = Assert.IsType<TextBox>(explorerView.ActiveRenameBox);
            renameBox.Focus();
            Update(window);
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Update(window);
            Assert.False(explorerView.IsRenaming);
            Assert.Empty(window.OwnedWindows);
            Assert.Empty(session.ExecutedRenames);
            Assert.Equal("dbo.Orders", orders.Text);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE004_11_SlowDoubleClickStartsRenameWithConfirmationWhileFastDoubleClickExpands()
    {
        var session = new RenameUiFakeSession();
        var window = CreateWindow(session);
        window.Show();
        try
        {
            var (explorerView, _, orders) = await ConnectAndExpandOrdersTableAsync(window, session);
            var now = new DateTimeOffset(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);
            explorerView.Clock = () => now;
            explorerView.SlowClickMinSelectionAge = TimeSpan.FromMilliseconds(400);
            explorerView.SlowClickDelay = TimeSpan.FromMilliseconds(30);

            window.Explorer.SelectedNode = orders;
            Update(window);

            // Advance clock past selection age, then single-click the already-selected node.
            now = now.AddSeconds(1);
            var ordersItem = FindTreeItem(explorerView.Tree, orders);
            var pos = ordersItem.TranslatePoint(new Point(40, 8), window)!.Value;
            window.MouseDown(pos, MouseButton.Left, RawInputModifiers.None);
            window.MouseUp(pos, MouseButton.Left, RawInputModifiers.None);

            await WaitUntilAsync(window, () => explorerView.IsRenaming);
            var renameBox = Assert.IsType<TextBox>(explorerView.ActiveRenameBox);
            renameBox.Text = "OrdersSlowClick";
            renameBox.Focus();
            Update(window);
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);

            // Slow double-click honors the confirmation preference (prompts when default true).
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<RenameConfirmDialog>().Any());
            var confirm = Assert.Single(window.OwnedWindows.OfType<RenameConfirmDialog>());
            confirm.Close(false);
            await WaitUntilAsync(window, () => window.OwnedWindows.Count == 0);

            // Fast double-click expands the table and does NOT enter rename mode.
            Assert.False(orders.IsExpanded);
            ordersItem.RaiseEvent(new TappedEventArgs(InputElement.DoubleTappedEvent, null!) { Source = ordersItem });
            await WaitUntilAsync(window, () => orders.IsExpanded && !orders.IsLoading);
            Assert.False(explorerView.IsRenaming);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE004_11_NonRenamableNodesIgnoreF2AndDeleteKeyEditsRenameBoxInsteadOfOpeningDeleteDialog()
    {
        var session = new RenameUiFakeSession();
        var window = CreateWindow(session);
        window.Show();
        try
        {
            var (explorerView, tablesFolder, orders) = await ConnectAndExpandOrdersTableAsync(window, session);

            // Tables folder is not renamable -> F2 does nothing.
            window.Explorer.SelectedNode = tablesFolder;
            explorerView.Tree.Focus();
            Update(window);
            window.KeyPressQwerty(PhysicalKey.F2, RawInputModifiers.None);
            Update(window);
            Assert.False(explorerView.IsRenaming);

            // While renaming a table, pressing Delete edits text and does NOT trigger DeleteObject.
            window.Explorer.SelectedNode = orders;
            explorerView.Tree.Focus();
            Update(window);
            window.KeyPressQwerty(PhysicalKey.F2, RawInputModifiers.None);
            Update(window);

            Assert.True(explorerView.IsRenaming);
            var renameBox = Assert.IsType<TextBox>(explorerView.ActiveRenameBox);
            renameBox.Focus();
            Update(window);
            window.KeyPressQwerty(PhysicalKey.Delete, RawInputModifiers.None);
            Update(window);

            Assert.True(explorerView.IsRenaming);
            Assert.Empty(window.OwnedWindows);

            explorerView.CancelRename();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task O17_CaptureInPlaceRenameScreenshotsWhenRequested()
    {
        var outputDir = Environment.GetEnvironmentVariable("TSDM_CAPTURE_O17_DIR");
        if (string.IsNullOrWhiteSpace(outputDir))
            return;

        Directory.CreateDirectory(outputDir);
        await CaptureThemeAsync(ThemeVariant.Light, Path.Combine(outputDir, "O-17-light.png"),
            Path.Combine(outputDir, "O-17-confirm-light.png"));
        await CaptureThemeAsync(ThemeVariant.Dark, Path.Combine(outputDir, "O-17-dark.png"),
            Path.Combine(outputDir, "O-17-confirm-dark.png"));

        static async Task CaptureThemeAsync(ThemeVariant theme, string inlinePath, string confirmPath)
        {
            var session = new RenameUiFakeSession();
            var window = new MainWindow
            {
                Width = 960,
                Height = 640,
                RequestedThemeVariant = theme
            };
            window.Show();
            try
            {
                var (explorerView, _, orders) = await ConnectAndExpandOrdersTableAsync(window, session);
                window.Explorer.SelectedNode = orders;
                explorerView.Tree.Focus();
                Update(window);

                explorerView.BeginRename(orders, ObjectExplorerRenameTrigger.Keyboard);
                Update(window);
                if (explorerView.ActiveRenameBox is { } box)
                {
                    box.Text = "OrderList";
                    box.Focus();
                    box.SelectAll();
                }
                Update(window);

                using (var bitmap = new RenderTargetBitmap(new PixelSize(960, 640), new Vector(96, 96)))
                {
                    bitmap.Render(window);
                    bitmap.Save(inlinePath, new PngBitmapEncoderOptions());
                }

                window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
                await WaitUntilAsync(window, () => window.OwnedWindows.OfType<RenameConfirmDialog>().Any());
                var confirm = Assert.Single(window.OwnedWindows.OfType<RenameConfirmDialog>());
                Update(confirm);
                var width = Math.Max(1, (int)Math.Ceiling(confirm.Bounds.Width));
                var height = Math.Max(1, (int)Math.Ceiling(confirm.Bounds.Height));
                using (var confirmBitmap = new RenderTargetBitmap(new PixelSize(width, height), new Vector(96, 96)))
                {
                    confirmBitmap.Render(confirm);
                    confirmBitmap.Save(confirmPath, new PngBitmapEncoderOptions());
                }
                confirm.Close(false);
                await WaitUntilAsync(window, () => window.OwnedWindows.Count == 0);
            }
            finally
            {
                window.Close();
            }
        }
    }

    private static MainWindow CreateWindow(RenameUiFakeSession session) =>
        new() { Width = 960, Height = 640 };

    private static (MainWindow Window, SettingsStore Settings, DirectoryInfo TempDir) CreateWindowWithSettings()
    {
        var tempDir = Directory.CreateTempSubdirectory();
        var settings = new SettingsStore(
            new AppPaths(tempDir.FullName, tempDir.FullName, tempDir.FullName, tempDir.FullName),
            _ => { });
        var window = new MainWindow(settings: settings) { Width = 960, Height = 640 };
        return (window, settings, tempDir);
    }

    private static async Task<(ObjectExplorerView View, ObjectExplorerNode TablesFolder, ObjectExplorerNode Orders)>
        ConnectAndExpandOrdersTableAsync(MainWindow window, RenameUiFakeSession session)
    {
        var (serverRoot, _) = window.Explorer.ConnectServer(session);
        var databases = Assert.Single(serverRoot.Children, c => c.FolderKind == ObjectExplorerFolderKind.Databases);
        await window.Explorer.ExpandNodeAsync(databases);
        var sales = Assert.Single(databases.Children, c => c.DatabaseName == "Sales");
        await window.Explorer.ExpandNodeAsync(sales);
        var tables = Assert.Single(sales.Children, c => c.FolderKind == ObjectExplorerFolderKind.Tables);
        await window.Explorer.ExpandNodeAsync(tables);
        var orders = Assert.Single(tables.Children, c => c.ObjectName == "Orders");
        Update(window);

        var explorerView = window.GetVisualDescendants().OfType<ObjectExplorerView>().Single();
        return (explorerView, tables, orders);
    }

    private static TreeViewItem FindTreeItem(TreeView tree, ObjectExplorerNode node) =>
        tree.GetVisualDescendants().OfType<TreeViewItem>()
            .First(item => ReferenceEquals(item.DataContext, node));

    private static void Update(Window window)
    {
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }

    private static async Task WaitUntilAsync(Window window, Func<bool> condition, int timeoutMs = 4000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (!condition())
        {
            if (DateTime.UtcNow >= deadline)
                throw new TimeoutException("Condition was not met within timeout.");
            Update(window);
            await Task.Delay(15);
        }
        Update(window);
    }

    private sealed class RenameUiFakeSession : IServerSession
    {
        private readonly List<(string Schema, string Name, int ObjectId)> _tables =
        [
            ("dbo", "Customers", 200),
            ("dbo", "Orders", 201)
        ];

        public ConnectionProfile Profile { get; } = new("srv", "sa");
        public ServerFacts Facts { get; } = new("srv", "16.0.1000.6", "sa");
        public Exception? NextError { get; set; }
        public List<(ObjectExplorerRenameTarget Target, string NewName)> ExecutedRenames { get; } = [];

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Facts);

        public Task RenameObjectAsync(
            ObjectExplorerRenameTarget target,
            string newName,
            CancellationToken cancellationToken = default)
        {
            if (NextError != null)
                throw NextError;

            ExecutedRenames.Add((target, newName));
            if (target.Kind == ObjectExplorerRenameKind.Table)
            {
                var idx = _tables.FindIndex(t => t.Schema == target.SchemaName && t.Name == target.CurrentName);
                if (idx >= 0)
                    _tables[idx] = (_tables[idx].Schema, newName, _tables[idx].ObjectId);
            }
            return Task.CompletedTask;
        }

        public Task LoadChildrenAsync(
            ObjectExplorerNode node,
            Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default)
        {
            switch (node.FolderKind)
            {
                case ObjectExplorerFolderKind.Databases:
                    foreach (var child in ObjectExplorerDatabases.CreateDatabasesFolderChildren(
                        [new DatabaseCatalogEntry("Sales", 5, "ONLINE", false, "MULTI_USER")]))
                        onChild(child);
                    break;

                case ObjectExplorerFolderKind.Database:
                    foreach (var child in ObjectExplorerDatabases.CreateDatabaseChildFolders(node.DatabaseName!))
                        onChild(child);
                    break;

                case ObjectExplorerFolderKind.Tables:
                    foreach (var child in ObjectExplorerTablesAndViews.CreateTablesFolderChildren(
                        node.DatabaseName!,
                        _tables.Select(t => new TableCatalogEntry(t.Schema, t.Name, t.ObjectId, IsMsShipped: false))))
                        onChild(child);
                    break;

                case ObjectExplorerFolderKind.Table:
                    foreach (var child in ObjectExplorerTablesAndViews.CreateTableChildFolders(
                        node.DatabaseName!, node.SchemaName!, node.ObjectName!, node.ObjectId ?? 1))
                        onChild(child);
                    break;
            }
            return Task.CompletedTask;
        }

        public Task<IQuerySession> OpenQuerySessionAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IQuerySession> OpenQuerySessionAsync(string database, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
