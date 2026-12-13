using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

public class DeleteObjectDialogTests
{
    [AvaloniaFact]
    public async Task DLG011_1_And_2_DeleteOnTableOpensDialogAndCancelDropsNothing()
    {
        using var harness = new MainWindowHarness();
        await harness.ExpandToTablesAsync();
        var customers = harness.FindTableNode("Customers");
        harness.Window.Explorer.SelectedNode = customers;
        await IdleAsync();

        var explorerView = harness.Window.GetVisualDescendants().OfType<ObjectExplorerView>().Single();
        explorerView.Tree.Focus();
        await IdleAsync();

        var items = explorerView.BuildNodeContextMenuItems(customers);
        var deleteItem = items.OfType<MenuItem>().First(item => item.Name == "ObjectExplorerDelete");
        Assert.True(deleteItem.Command!.CanExecute(null));

        deleteItem.Command.Execute(null);
        await IdleAsync();

        var dialog = Assert.Single(harness.Window.OwnedWindows);
        Assert.Equal("Delete Object", dialog.Title);

        var rows = Find<ListBox>(dialog, "DeleteObjectList");
        Assert.Equal(1, rows.ItemCount);

        var rowNames = dialog.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Name == "DeleteObjectRowName").Select(t => t.Text ?? string.Empty).ToArray();
        var rowTypes = dialog.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Name == "DeleteObjectRowType").Select(t => t.Text ?? string.Empty).ToArray();
        var rowOwners = dialog.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Name == "DeleteObjectRowOwner").Select(t => t.Text ?? string.Empty).ToArray();

        Assert.Equal(["Customers"], rowNames);
        Assert.Equal(["Table"], rowTypes);
        Assert.Equal(["dbo"], rowOwners);

        // DLG-011 #6: For a table, the two database-only checkboxes are not visible.
        Assert.False(Find<CheckBox>(dialog, "DeleteObjectDeleteBackupHistoryCheck").IsVisible);
        Assert.False(Find<CheckBox>(dialog, "DeleteObjectCloseConnectionsCheck").IsVisible);
        Assert.True(Find<Button>(dialog, "DeleteObjectShowDependencies").IsVisible);

        // DLG-011 #2: Cancel drops nothing.
        Click(Find<Button>(dialog, "TaskCancel"));
        await IdleAsync();

        Assert.Empty(harness.Window.OwnedWindows);
        Assert.Empty(harness.DroppedTargets);
        Assert.Contains(harness.TablesFolder.Children, n => n.ObjectName == "Customers");
    }

    [AvaloniaFact]
    public async Task DLG011_3_OkDropsTableClosesDialogAndRefreshesTablesFolder()
    {
        using var harness = new MainWindowHarness();
        await harness.ExpandToTablesAsync();
        var customers = harness.FindTableNode("Customers");
        harness.Window.Explorer.SelectedNode = customers;
        await IdleAsync();

        var dialog = harness.Window.OpenDeleteObjectDialog([customers]);
        Assert.NotNull(dialog);
        await IdleAsync();

        var ok = Find<Button>(dialog, "TaskOK");
        Assert.True(ok.IsEnabled);
        Click(ok);
        await IdleAsync();

        Assert.Empty(harness.Window.OwnedWindows);
        Assert.Equal(["Customers"], harness.DroppedTargets.Select(t => t.Name).ToArray());
        Assert.DoesNotContain(harness.TablesFolder.Children, n => n.ObjectName == "Customers");
    }

    [AvaloniaFact]
    public async Task DLG011_4_DeletingThreeTablesListsThreeRowsAndDropsAllThree()
    {
        using var harness = new MainWindowHarness();
        await harness.ExpandToTablesAsync();
        var tables = new[]
        {
            harness.FindTableNode("Customers"),
            harness.FindTableNode("Orders"),
            harness.FindTableNode("AuditLog")
        };

        var dialog = harness.Window.OpenDeleteObjectDialog(tables);
        Assert.NotNull(dialog);
        await IdleAsync();

        var list = Find<ListBox>(dialog, "DeleteObjectList");
        Assert.Equal(3, list.ItemCount);

        Click(Find<Button>(dialog, "TaskOK"));
        await IdleAsync();

        Assert.Empty(harness.Window.OwnedWindows);
        Assert.Equal(["Customers", "Orders", "AuditLog"], harness.DroppedTargets.Select(t => t.Name).ToArray());
        Assert.Empty(harness.TablesFolder.Children);
    }

    [AvaloniaFact]
    public async Task DLG011_5_PartialFailureShowsErrorAndSuccessAndKeepsDialogOpen()
    {
        using var harness = new MainWindowHarness();
        harness.FailObjectNames.Add("Customers");
        await harness.ExpandToTablesAsync();
        var tables = new[]
        {
            harness.FindTableNode("Customers"),
            harness.FindTableNode("Orders"),
            harness.FindTableNode("AuditLog")
        };

        var dialog = harness.Window.OpenDeleteObjectDialog(tables);
        Assert.NotNull(dialog);
        await IdleAsync();

        Click(Find<Button>(dialog, "TaskOK"));
        await IdleAsync();

        // Dialog stays open on partial failure
        Assert.Single(harness.Window.OwnedWindows);

        var statuses = dialog.GetVisualDescendants()
            .OfType<TextBlock>()
            .Where(t => t.Name == "DeleteObjectRowStatus")
            .Select(t => t.Text ?? string.Empty)
            .ToArray();
        Assert.Equal(["Error", "Success", "Success"], statuses);

        var errorLinks = dialog.GetVisualDescendants()
            .OfType<HyperlinkButton>()
            .Where(b => b.Name == "DeleteObjectRowMessageLink" && b.IsVisible)
            .ToArray();
        var errorLink = Assert.Single(errorLinks);
        var linkText = Assert.IsType<TextBlock>(errorLink.Content);
        Assert.Contains("FOREIGN KEY", linkText.Text, StringComparison.Ordinal);

        // Succeeded tables were removed when parent folder refreshed
        Assert.DoesNotContain(harness.TablesFolder.Children, n => n.ObjectName == "Orders");
        Assert.DoesNotContain(harness.TablesFolder.Children, n => n.ObjectName == "AuditLog");
        Assert.Contains(harness.TablesFolder.Children, n => n.ObjectName == "Customers");

        // Retrying after clearing the FK error drops only the failed row and closes the dialog
        harness.FailObjectNames.Clear();
        Click(Find<Button>(dialog, "TaskOK"));
        await IdleAsync();

        Assert.Empty(harness.Window.OwnedWindows);
        Assert.Empty(harness.TablesFolder.Children);
    }

    [AvaloniaFact]
    public async Task DLG011_6_And_7_DatabaseShowsBothDatabaseCheckboxesAndPassesOptions()
    {
        using var harness = new MainWindowHarness();
        await harness.ExpandToDatabasesAsync();

        var dialog = harness.Window.OpenDeleteObjectDialog([harness.DatabaseNode]);
        Assert.NotNull(dialog);
        await IdleAsync();

        var backupCheck = Find<CheckBox>(dialog, "DeleteObjectDeleteBackupHistoryCheck");
        var closeConnectionsCheck = Find<CheckBox>(dialog, "DeleteObjectCloseConnectionsCheck");
        var showDepsButton = Find<Button>(dialog, "DeleteObjectShowDependencies");

        Assert.True(backupCheck.IsVisible);
        Assert.True(backupCheck.IsChecked);
        Assert.True(closeConnectionsCheck.IsVisible);
        Assert.False(closeConnectionsCheck.IsChecked);
        Assert.False(showDepsButton.IsVisible);

        closeConnectionsCheck.IsChecked = true;
        await IdleAsync();

        Click(Find<Button>(dialog, "TaskOK"));
        await IdleAsync();

        Assert.Empty(harness.Window.OwnedWindows);
        var drop = Assert.Single(harness.DropCalls);
        Assert.Equal("Sales", drop.Target.Name);
        Assert.True(drop.DeleteBackupHistory);
        Assert.True(drop.CloseExistingConnections);
    }

    [AvaloniaFact]
    public async Task DLG011_8_ShowDependenciesOpensDependenciesViewAndSwitchesDirection()
    {
        using var harness = new MainWindowHarness();
        await harness.ExpandToTablesAsync();
        var customers = harness.FindTableNode("Customers");

        var dialog = harness.Window.OpenDeleteObjectDialog([customers]);
        Assert.NotNull(dialog);
        await IdleAsync();

        var showDeps = Find<Button>(dialog, "DeleteObjectShowDependencies");
        Assert.True(showDeps.IsVisible);
        Assert.True(showDeps.IsEnabled);

        Click(showDeps);
        await IdleAsync();

        var depsWindow = Assert.IsType<ObjectDependenciesDialog>(Assert.Single(dialog.OwnedWindows));
        Assert.Equal("Object Dependencies - dbo.Customers", depsWindow.Title);
        Assert.Equal(ObjectDependencyDirection.Dependents, depsWindow.CurrentDirection);
        Assert.NotNull(depsWindow.RootItem);
        Assert.Single(depsWindow.RootItem.ChildItems);
        Assert.Equal("vCustomers", depsWindow.RootItem.ChildItems[0].Name);

        var tree = Find<TreeView>(depsWindow, "ObjectDependenciesTree");
        tree.SelectedItem = depsWindow.RootItem.ChildItems[0];
        await IdleAsync();

        Assert.Equal("[dbo].[vCustomers]", Find<TextBlock>(depsWindow, "ObjectDependenciesSelectedName").Text);
        Assert.Equal("View", Find<TextBlock>(depsWindow, "ObjectDependenciesSelectedType").Text);
        Assert.Equal("Schema-bound dependency", Find<TextBlock>(depsWindow, "ObjectDependenciesSelectedDependencyType").Text);

        var dependenciesRadio = Find<RadioButton>(depsWindow, "ObjectDependenciesDependenciesRadio");
        dependenciesRadio.IsChecked = true;
        await IdleAsync();

        Assert.Equal(ObjectDependencyDirection.Dependencies, depsWindow.CurrentDirection);
        Assert.NotNull(depsWindow.RootItem);
        Assert.Single(depsWindow.RootItem.ChildItems);
        Assert.Equal("Regions", depsWindow.RootItem.ChildItems[0].Name);

        depsWindow.Close();
        dialog.Close();
        await IdleAsync();
    }

    [AvaloniaFact]
    public async Task DLG011_9_ScriptToNewQueryWindowYieldsDropStatementsWithoutExecuting()
    {
        using var harness = new MainWindowHarness();
        await harness.ExpandToTablesAsync();
        var tables = new[]
        {
            harness.FindTableNode("Customers"),
            harness.FindTableNode("Orders")
        };

        var dialog = harness.Window.OpenDeleteObjectDialog(tables);
        Assert.NotNull(dialog);
        await IdleAsync();

        string? scriptedSql = null;
        dialog.OpenScriptInQueryWindow = (sql, _) =>
        {
            scriptedSql = sql;
            return Task.CompletedTask;
        };

        var scriptButton = Find<SplitButton>(dialog, "TaskScript");
        Assert.True(scriptButton.IsEnabled);
        scriptButton.RaiseEvent(new RoutedEventArgs(SplitButton.ClickEvent));
        await IdleAsync();

        Assert.NotNull(scriptedSql);
        Assert.Contains("USE [Sales]", scriptedSql, StringComparison.Ordinal);
        Assert.Contains("DROP TABLE [dbo].[Customers];", scriptedSql, StringComparison.Ordinal);
        Assert.Contains("DROP TABLE [dbo].[Orders];", scriptedSql, StringComparison.Ordinal);
        Assert.Empty(harness.DroppedTargets);
        Assert.Single(harness.Window.OwnedWindows);

        dialog.Close();
        await IdleAsync();
    }

    [AvaloniaFact]
    public async Task OE004_13_ContextMenuShowsDependentsAndSecondRadioShowsDependencies()
    {
        using var harness = new MainWindowHarness();
        var dialog = await OpenDependenciesFromContextMenuAsync(harness);

        Assert.Equal("Object Dependencies - dbo.Customers", dialog.Title);
        var tree = Find<TreeView>(dialog, "ObjectDependenciesTree");
        var dependentsRadio = Find<RadioButton>(dialog, "ObjectDependenciesDependentsRadio");
        var dependenciesRadio = Find<RadioButton>(dialog, "ObjectDependenciesDependenciesRadio");
        Assert.True(dependentsRadio.IsChecked);
        Assert.False(dependenciesRadio.IsChecked);
        Assert.True(Assert.IsType<TreeViewItem>(tree.ContainerFromIndex(0)).IsExpanded);
        var dependent = Assert.Single(Assert.IsType<ObjectDependencyItem>(tree.SelectedItem).ChildItems);
        Assert.Equal("vCustomers", dependent.Name);
        tree.SelectedItem = dependent;
        await IdleAsync();
        Assert.Equal("[dbo].[vCustomers]", Find<TextBlock>(dialog, "ObjectDependenciesSelectedName").Text);
        Assert.Equal("View", Find<TextBlock>(dialog, "ObjectDependenciesSelectedType").Text);
        Assert.Equal("Schema-bound dependency", Find<TextBlock>(dialog, "ObjectDependenciesSelectedDependencyType").Text);

        dependenciesRadio.IsChecked = true;
        await IdleAsync();

        Assert.False(dependentsRadio.IsChecked);
        Assert.True(Assert.IsType<TreeViewItem>(tree.ContainerFromIndex(0)).IsExpanded);
        var dependency = Assert.Single(Assert.IsType<ObjectDependencyItem>(tree.SelectedItem).ChildItems);
        Assert.Equal("Regions", dependency.Name);
        Assert.Equal(
            [ObjectDependencyDirection.Dependents, ObjectDependencyDirection.Dependencies],
            harness.DependencyCalls.Select(call => call.Direction));
        Assert.All(harness.DependencyCalls, call =>
        {
            Assert.Equal("Sales", call.Target.DatabaseName);
            Assert.Equal("dbo.Customers", call.Target.DisplayQualifiedName);
        });
        Assert.Empty(harness.DropCalls);
    }

    [AvaloniaFact]
    public async Task OE004_13_SwitchingDirectionIgnoresFailureFromCancelledLoad()
    {
        using var harness = new MainWindowHarness();
        var stale = new TaskCompletionSource<ObjectDependencyItem>(TaskCreationOptions.RunContinuationsAsynchronously);
        var current = new TaskCompletionSource<ObjectDependencyItem>(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken staleToken = default;
        var target = new DeleteObjectTarget("Customers", DeleteObjectKind.Table, "DeleteObjectTypeTable", "Table", SchemaName: "dbo");
        var root = new ObjectDependencyItem("dbo", "Customers", "Table", string.Empty, ObjectExplorerNodeKind.Table);
        var language = Assert.IsType<DesktopApp>(Application.Current).Language;
        var dialog = new ObjectDependenciesDialog(language, target, (direction, token) =>
        {
            if (direction == ObjectDependencyDirection.Dependents)
            {
                staleToken = token;
                return stale.Task;
            }
            return current.Task;
        });
        dialog.Show(harness.Window);
        await IdleAsync();

        Find<RadioButton>(dialog, "ObjectDependenciesDependenciesRadio").IsChecked = true;
        Assert.True(staleToken.IsCancellationRequested);
        stale.SetException(new InvalidOperationException("Stale read failed."));
        await IdleAsync();
        Assert.Empty(dialog.OwnedWindows);
        Assert.True(Find<TextBlock>(dialog, "ObjectDependenciesStatus").IsVisible);

        current.SetResult(root);
        await IdleAsync();
        Assert.Same(root, dialog.RootItem);
        Assert.False(Find<TextBlock>(dialog, "ObjectDependenciesStatus").IsVisible);
    }

    private static async Task<ObjectDependenciesDialog> OpenDependenciesFromContextMenuAsync(MainWindowHarness harness)
    {
        await harness.ExpandToTablesAsync();
        var customers = harness.FindTableNode("Customers");
        var explorer = harness.Window.GetVisualDescendants().OfType<ObjectExplorerView>().Single();
        harness.Window.Explorer.SelectedNode = customers;
        explorer.ShowContextMenuForNode(customers, explorer.Tree);
        await IdleAsync();
        var menuItem = Assert.Single(explorer.NodeContextMenu.Items.OfType<MenuItem>(),
            item => item.Name == "ObjectExplorerViewDependencies");
        Assert.True(menuItem.IsEnabled);
        menuItem.Command!.Execute(null);
        explorer.NodeContextMenu.Hide();
        await IdleAsync();
        return Assert.IsType<ObjectDependenciesDialog>(Assert.Single(harness.Window.OwnedWindows));
    }

    [AvaloniaFact]
    public async Task OE004_CaptureDependenciesScreenshotsWhenRequested()
    {
        var outputDir = Environment.GetEnvironmentVariable("TSDM_CAPTURE_O19_SCREENSHOTS");
        if (string.IsNullOrWhiteSpace(outputDir))
            return;

        Directory.CreateDirectory(outputDir);
        using var harness = new MainWindowHarness();
        var dialog = await OpenDependenciesFromContextMenuAsync(harness);
        var tree = Find<TreeView>(dialog, "ObjectDependenciesTree");
        dialog.RequestedThemeVariant = ThemeVariant.Light;
        tree.SelectedItem = Assert.Single(Assert.IsType<ObjectDependencyItem>(dialog.RootItem).ChildItems);
        await IdleAsync();
        RenderWindow(dialog, Path.Combine(outputDir, "O-19-dependents-light.png"));

        dialog.RequestedThemeVariant = ThemeVariant.Dark;
        Find<RadioButton>(dialog, "ObjectDependenciesDependenciesRadio").IsChecked = true;
        await IdleAsync();
        tree.SelectedItem = Assert.Single(Assert.IsType<ObjectDependencyItem>(dialog.RootItem).ChildItems);
        await IdleAsync();
        RenderWindow(dialog, Path.Combine(outputDir, "O-19-dependencies-dark.png"));
    }

    [AvaloniaFact]
    public async Task DLG011_CaptureScreenshotsWhenRequested()
    {
        var outputDir = Environment.GetEnvironmentVariable("TSDM_SCREENSHOT_DIR");
        if (string.IsNullOrWhiteSpace(outputDir))
            return;

        Directory.CreateDirectory(outputDir);
        var app = (DesktopApp)Application.Current!;
        var originalTheme = app.RequestedThemeVariant;

        try
        {
            foreach (var (variant, suffix) in new[] { (ThemeVariant.Light, "light"), (ThemeVariant.Dark, "dark") })
            {
                app.RequestedThemeVariant = variant;
                using var harness = new MainWindowHarness();
                await harness.ExpandToDatabasesAsync();

                var dialog = harness.Window.OpenDeleteObjectDialog([harness.DatabaseNode]);
                Assert.NotNull(dialog);
                await IdleAsync();

                RenderWindow(dialog, Path.Combine(outputDir, $"D-22-delete-object-{suffix}.png"));
                dialog.Close();
                await IdleAsync();
            }
        }
        finally
        {
            app.RequestedThemeVariant = originalTheme;
        }
    }

    private static void RenderWindow(Window window, string filePath)
    {
        var width = Math.Max(1, (int)Math.Ceiling(window.Bounds.Width > 0 ? window.Bounds.Width : window.Width));
        var height = Math.Max(1, (int)Math.Ceiling(window.Bounds.Height > 0 ? window.Bounds.Height : window.Height));
        window.Measure(new Size(width, height));
        window.Arrange(new Rect(0, 0, width, height));
        using var bitmap = new RenderTargetBitmap(new PixelSize(width, height), new Vector(96, 96));
        bitmap.Render(window);
        bitmap.Save(filePath, new PngBitmapEncoderOptions());
    }

    private static T Find<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().First(c => c.Name == name);

    private static void Click(Button button) =>
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static async Task IdleAsync()
    {
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        await Task.Delay(30);
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
    }

    private sealed class MainWindowHarness : IDisposable
    {
        private readonly FakeExplorerConnection _connection;

        public MainWindowHarness()
        {
            Window = new MainWindow { Width = 1000, Height = 700 };
            _connection = new FakeExplorerConnection(this);
            var (root, _) = Window.Explorer.ConnectServer(_connection);
            ServerRoot = root;
            Window.OpenDeleteObjectSession = (_, _) => Task.FromResult(
                new TaskDialogSession<IDeleteObjectSession>(
                    new FakeDeleteSession(this),
                    new TaskDialogConnection("srv01", "sa", "16.0.1000.6", "Developer", 55, "SQL Server Authentication", "False", "SQL_Latin1_General_CP1_CI_AS"),
                    CanAlter: true));
            Window.Show();
        }

        public MainWindow Window { get; }
        public ObjectExplorerNode ServerRoot { get; }
        public ObjectExplorerNode DatabasesFolder { get; private set; } = null!;
        public ObjectExplorerNode DatabaseNode { get; private set; } = null!;
        public ObjectExplorerNode TablesFolder { get; private set; } = null!;
        public List<string> ExistingTables { get; } = ["Customers", "Orders", "AuditLog"];
        public List<string> ExistingDatabases { get; } = ["Sales"];
        public HashSet<string> FailObjectNames { get; } = new(StringComparer.OrdinalIgnoreCase);
        public List<DeleteObjectTarget> DroppedTargets { get; } = [];
        public List<(DeleteObjectTarget Target, bool DeleteBackupHistory, bool CloseExistingConnections)> DropCalls { get; } = [];
        public List<(DeleteObjectTarget Target, ObjectDependencyDirection Direction)> DependencyCalls { get; } = [];

        public async Task ExpandToDatabasesAsync()
        {
            DatabasesFolder = ServerRoot.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Databases);
            await Window.Explorer.ExpandNodeAsync(DatabasesFolder);
            await IdleAsync();
            DatabaseNode = DatabasesFolder.Children.Single(c => c.ObjectName == "Sales");
        }

        public async Task ExpandToTablesAsync()
        {
            await ExpandToDatabasesAsync();
            await Window.Explorer.ExpandNodeAsync(DatabaseNode);
            await IdleAsync();
            TablesFolder = DatabaseNode.Children.Single(c => c.FolderKind == ObjectExplorerFolderKind.Tables);
            await Window.Explorer.ExpandNodeAsync(TablesFolder);
            await IdleAsync();
        }

        public ObjectExplorerNode FindTableNode(string name) =>
            TablesFolder.Children.Single(c => c.ObjectName == name);

        public void Dispose()
        {
            foreach (var owned in Window.OwnedWindows.ToArray())
                owned.Close();
            Window.Close();
        }

        private sealed class FakeDeleteSession(MainWindowHarness harness) : IDeleteObjectSession
        {
            public Task DropObjectAsync(DeleteObjectTarget target, DeleteObjectOptions options, CancellationToken cancellationToken = default)
            {
                if (harness.FailObjectNames.Contains(target.Name))
                    throw new InvalidOperationException($"Could not drop object '{target.DisplayQualifiedName}' because it is referenced by a FOREIGN KEY constraint.");

                harness.DroppedTargets.Add(target);
                harness.DropCalls.Add((target, options.DeleteBackupHistory, options.CloseExistingConnections));

                if (target.Kind == DeleteObjectKind.Table)
                    harness.ExistingTables.Remove(target.Name);
                else if (target.Kind == DeleteObjectKind.Database)
                    harness.ExistingDatabases.Remove(target.Name);

                return Task.CompletedTask;
            }

            public Task<ObjectDependencyItem> LoadDependenciesAsync(
                DeleteObjectTarget target,
                ObjectDependencyDirection direction,
                CancellationToken cancellationToken = default)
            {
                harness.DependencyCalls.Add((target, direction));
                var child = direction == ObjectDependencyDirection.Dependents
                    ? new ObjectDependencyItem("dbo", "vCustomers", "View", "Schema-bound dependency", ObjectExplorerNodeKind.View)
                    : new ObjectDependencyItem("dbo", "Regions", "Table", "Schema-bound dependency", ObjectExplorerNodeKind.Table);

                return Task.FromResult(new ObjectDependencyItem(
                    target.SchemaName,
                    target.Name,
                    target.DefaultObjectTypeLabel,
                    string.Empty,
                    ObjectExplorerNodeKind.Table,
                    Children: [child]));
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }

        private sealed class FakeExplorerConnection(MainWindowHarness harness) : IObjectExplorerConnection
        {
            public ConnectionProfile Profile { get; } = new("srv01", "sa");
            public ServerFacts Facts { get; } = new("srv01", "16.0.1000.6", "sa");

            public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) =>
                Task.FromResult(Facts);

            public Task LoadChildrenAsync(ObjectExplorerNode node, Action<ObjectExplorerNodeDescriptor> onChild, CancellationToken cancellationToken = default)
            {
                if (node.FolderKind == ObjectExplorerFolderKind.Databases)
                {
                    foreach (var db in harness.ExistingDatabases.ToArray())
                    {
                        onChild(new ObjectExplorerNodeDescriptor(
                            $"db:{db}", db, ObjectExplorerNodeKind.Database, ObjectExplorerFolderKind.Database,
                            HasLazyChildren: true, DatabaseName: db, ObjectName: db));
                    }
                }
                else if (node.FolderKind == ObjectExplorerFolderKind.Database)
                {
                    onChild(new ObjectExplorerNodeDescriptor(
                        "folder:tables", "Tables", ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.Tables,
                        HasLazyChildren: true, SupportsFiltering: true, DatabaseName: node.DatabaseName));
                }
                else if (node.FolderKind == ObjectExplorerFolderKind.Tables)
                {
                    foreach (var table in harness.ExistingTables.ToArray())
                    {
                        onChild(new ObjectExplorerNodeDescriptor(
                            $"table:dbo.{table}", $"dbo.{table}", ObjectExplorerNodeKind.Table, ObjectExplorerFolderKind.Table,
                            HasLazyChildren: true, DatabaseName: node.DatabaseName, SchemaName: "dbo", ObjectName: table));
                    }
                }
                return Task.CompletedTask;
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }
}
