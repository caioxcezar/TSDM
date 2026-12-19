using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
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
                    "Reports",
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
                    "Reports",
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
                    "Reports",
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

            // Offline database disables Take Offline and enables Bring Online; online database does the inverse.
            var archive = Assert.Single(databasesFolder.Children, c => c.DatabaseName == "Archive");
            window.Explorer.SelectedNode = archive;
            Update(window);
            var archiveControls = explorerView.BuildNodeContextMenuItems(archive);
            var archiveTasks = Assert.Single(archiveControls.OfType<MenuItem>(), m => m.Name == "ObjectExplorerTasks")
                .Items.Cast<Control>().ToArray();
            var takeOffline = Assert.Single(archiveTasks.OfType<MenuItem>(), m => m.Name == "ObjectExplorerTakeOffline");
            var bringOnline = Assert.Single(archiveTasks.OfType<MenuItem>(), m => m.Name == "ObjectExplorerBringOnline");
            Assert.False(takeOffline.IsEnabled);
            Assert.True(bringOnline.IsEnabled);
            Assert.True(bringOnline.Command!.CanExecute(null));

            var sales = Assert.Single(databasesFolder.Children, c => c.DatabaseName == "Sales");
            window.Explorer.SelectedNode = sales;
            Update(window);
            var salesControls = explorerView.BuildNodeContextMenuItems(sales);
            var salesTasks = Assert.Single(salesControls.OfType<MenuItem>(), m => m.Name == "ObjectExplorerTasks")
                .Items.Cast<Control>().ToArray();
            var salesTakeOffline = Assert.Single(salesTasks.OfType<MenuItem>(), m => m.Name == "ObjectExplorerTakeOffline");
            var salesBringOnline = Assert.Single(salesTasks.OfType<MenuItem>(), m => m.Name == "ObjectExplorerBringOnline");
            Assert.True(salesTakeOffline.IsEnabled);
            Assert.True(salesTakeOffline.Command!.CanExecute(null));
            Assert.False(salesBringOnline.IsEnabled);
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
    public async Task OE004_7_DoubleClickStoredProcedureExpandsToParametersAndModifyOpensAlterScript()
    {
        var session = new ContextMenuFakeSession();
        var window = CreateWindow(session);
        ScriptAsAction? capturedAction = null;
        ScriptAsRequest? capturedRequest = null;
        window.GenerateObjectScript = (_, request, action, _, _) =>
        {
            capturedRequest = request;
            capturedAction = action;
            return Task.FromResult("USE [Sales]\nGO\nALTER PROCEDURE [dbo].[GetCustomerOrders]\nAS\nBEGIN\n    SELECT 1;\nEND\nGO\n");
        };
        window.Show();
        try
        {
            var (explorerView, _, databasesFolder) = await ConnectAndExpandDatabasesAsync(window, session);
            var sales = Assert.Single(databasesFolder.Children, c => c.DatabaseName == "Sales");
            await window.Explorer.ExpandNodeAsync(sales);
            Update(window);

            var programmability = Assert.Single(sales.Children, c => c.FolderKind == ObjectExplorerFolderKind.Programmability);
            await window.Explorer.ExpandNodeAsync(programmability);
            Update(window);

            var procsFolder = Assert.Single(programmability.Children, c => c.FolderKind == ObjectExplorerFolderKind.StoredProcedures);
            await window.Explorer.ExpandNodeAsync(procsFolder);
            Update(window);

            var proc = Assert.Single(procsFolder.Children, c => c.FolderKind == ObjectExplorerFolderKind.StoredProcedure);
            Assert.False(proc.IsExpanded);

            // Double-click stored procedure -> expands to its Parameters folder (OE-004 #7).
            var procItem = FindTreeItem(explorerView.Tree, proc);
            procItem.RaiseEvent(new TappedEventArgs(InputElement.DoubleTappedEvent, null!) { Source = procItem });
            await WaitUntilAsync(window, () => proc.IsExpanded && !proc.IsLoading && proc.Children.Count > 0);
            Assert.Contains(proc.Children, c => c.FolderKind == ObjectExplorerFolderKind.Parameters);

            // Right-click stored procedure -> verify C-PROC order, no bold item, and Modify opens ALTER PROCEDURE.
            window.Explorer.SelectedNode = proc;
            Update(window);
            explorerView.ShowContextMenuForNode(proc, procItem);
            Update(window);

            var controls = explorerView.NodeContextMenu.Items.Cast<Control>().ToArray();
            Assert.Equal(
                [
                    "New Stored Procedure...",
                    "Modify",
                    "Execute Stored Procedure...",
                    "Script Stored Procedure as",
                    "View Dependencies",
                    "---",
                    "Rename",
                    "Delete",
                    "---",
                    "Refresh",
                    "Properties"
                ],
                controls.Select(FormatMenuControl).ToArray());
            Assert.All(controls.OfType<MenuItem>(), m => Assert.NotEqual(FontWeight.Bold, m.FontWeight));

            var modifyItem = Assert.Single(controls.OfType<MenuItem>(), m => m.Name == "ObjectExplorerModify");
            Assert.NotNull(modifyItem.Command);
            Assert.True(modifyItem.Command!.CanExecute(null));
            modifyItem.Command.Execute(null);
            await WaitUntilAsync(window, () => window.GetVisualDescendants().OfType<SqlEditor>().Any());

            Assert.Equal(ScriptAsAction.Alter, capturedAction);
            Assert.Equal(ScriptAsObjectType.StoredProcedure, capturedRequest?.ObjectType);
            Assert.Equal("GetCustomerOrders", capturedRequest?.ObjectName);
            var editor = Assert.Single(window.GetVisualDescendants().OfType<SqlEditor>());
            Assert.Contains("ALTER PROCEDURE [dbo].[GetCustomerOrders]", editor.Text, StringComparison.Ordinal);
            explorerView.NodeContextMenu.Hide();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE004_10_DoubleClickLoginOpensPropertiesDialog()
    {
        var session = new ContextMenuFakeSession();
        var window = CreateWindow(session);
        window.OpenLoginSession = (_, _, _) => Task.FromResult(new TaskDialogSession<ILoginSession>(
            new StubLoginSession(),
            new TaskDialogConnection("srv01", "sa", "16.0.1000.6", "Developer", 55, "SQL", "TRUE", "SQL_Latin1_General_CP1_CI_AS"),
            CanAlter: true));
        window.Show();
        try
        {
            var (explorerView, serverRoot, _) = await ConnectAndExpandDatabasesAsync(window, session);
            var security = Assert.Single(serverRoot.Children, c => c.FolderKind == ObjectExplorerFolderKind.Security);
            await window.Explorer.ExpandNodeAsync(security);
            Update(window);

            var logins = Assert.Single(security.Children, c => c.FolderKind == ObjectExplorerFolderKind.Logins);
            await window.Explorer.ExpandNodeAsync(logins);
            Update(window);

            var login = Assert.Single(logins.Children, c => c.Kind == ObjectExplorerNodeKind.Login && c.ObjectName == "app_login");
            window.Explorer.SelectedNode = login;
            Update(window);

            // Context menu shows bold Properties.
            var loginControls = explorerView.BuildNodeContextMenuItems(login);
            Assert.Equal(
                ["New Login...", "Script Login as", "---", "Rename", "Delete", "---", "Refresh", "Properties"],
                loginControls.Select(FormatMenuControl).ToArray());
            var bold = Assert.Single(loginControls.OfType<MenuItem>(), m => m.FontWeight == FontWeight.Bold);
            Assert.Equal("Properties", bold.Header?.ToString());

            // Double-click login -> opens Login Properties dialog (OE-004 #10).
            var loginItem = FindTreeItem(explorerView.Tree, login);
            loginItem.RaiseEvent(new TappedEventArgs(InputElement.DoubleTappedEvent, null!) { Source = loginItem });
            await WaitUntilAsync(window, () => window.OwnedWindows.Count > 0);

            var propertiesDialog = Assert.Single(window.OwnedWindows);
            Assert.Equal("Login Properties - app_login", propertiesDialog.Title);
            Assert.Single(propertiesDialog.GetVisualDescendants().OfType<LoginGeneralPage>());
            propertiesDialog.Close();
            Update(window);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE004_1_12_RightClickTableShowsSpecMenuWithConfiguredTopRowsAndTenScriptRows()
    {
        var directory = Directory.CreateTempSubdirectory();
        var settings = new SettingsStore(
            new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName),
            _ => { });
        settings.Set(SettingsStore.ObjectExplorerSelectTopRows, 500);
        var session = new ContextMenuFakeSession();
        var window = new MainWindow(settings: settings)
        {
            Width = 1120,
            Height = 720,
            OpenExplorerSession = (_, _, _, _) => Task.FromResult<IServerSession>(session)
        };
        window.Show();
        try
        {
            var (explorerView, _, databasesFolder) = await ConnectAndExpandDatabasesAsync(window, session);
            var (_, customer) = await ExpandToCustomerAsync(window, databasesFolder);

            var customerItem = FindTreeItem(explorerView.Tree, customer);
            var pos = customerItem.TranslatePoint(new Point(20, 8), window)!.Value;
            window.MouseDown(pos, MouseButton.Right, RawInputModifiers.None);
            window.MouseUp(pos, MouseButton.Right, RawInputModifiers.None);
            Update(window);

            Assert.Same(customer, window.Explorer.SelectedNode);
            Assert.True(explorerView.NodeContextMenu.IsOpen);
            var controls = explorerView.NodeContextMenu.Items.Cast<Control>().ToArray();
            Assert.Equal(
                [
                    "New Table...",
                    "Design",
                    "Select Top 500 Rows",
                    "Edit Top 200 Rows",
                    "Script Table as",
                    "View Dependencies",
                    "---",
                    "Rename",
                    "Delete",
                    "---",
                    "Refresh",
                    "Properties"
                ],
                controls.Select(FormatMenuControl).ToArray());
            Assert.All(controls.OfType<MenuItem>(), m => Assert.NotEqual(FontWeight.Bold, m.FontWeight));

            var menuItems = controls.OfType<MenuItem>().ToArray();
            Assert.True(Assert.Single(menuItems, m => m.Name == "ObjectExplorerNewTable").Command!.CanExecute(null));
            Assert.True(Assert.Single(menuItems, m => m.Name == "ObjectExplorerDesign").Command!.CanExecute(null));
            Assert.True(Assert.Single(menuItems, m => m.Name == "ObjectExplorerSelectTopRows").Command!.CanExecute(null));

            var scriptAs = Assert.Single(menuItems, m => m.Name == "ObjectExplorerScriptAs");
            var scriptRows = scriptAs.Items.OfType<MenuItem>().ToArray();
            Assert.Equal(
                [
                    "CREATE To", "ALTER To", "CREATE OR ALTER To", "DROP To", "DROP And CREATE To",
                    "SELECT To", "INSERT To", "UPDATE To", "DELETE To", "EXECUTE To"
                ],
                scriptRows.Select(m => FormatMenuControl(m)).ToArray());
            Assert.Equal(
                [true, false, false, true, true, true, true, true, true, false],
                scriptRows.Select(m => m.IsEnabled).ToArray());
            AssertNoForbiddenMenuControls(controls);
            explorerView.NodeContextMenu.Hide();
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task OE004_2_5_TablesFolderAndIndexesFolderMenusMatchSpec()
    {
        var session = new ContextMenuFakeSession();
        var window = CreateWindow(session);
        window.Show();
        try
        {
            var (explorerView, _, databasesFolder) = await ConnectAndExpandDatabasesAsync(window, session);
            var (tables, customer) = await ExpandToCustomerAsync(window, databasesFolder);

            var tablesControls = explorerView.BuildNodeContextMenuItems(tables);
            Assert.Equal(["New", "---", "Filter", "---", "Refresh"], tablesControls.Select(FormatMenuControl).ToArray());
            var filter = Assert.Single(tablesControls.OfType<MenuItem>(), m => m.Name == "ObjectExplorerFilter");
            var filterItems = filter.Items.OfType<MenuItem>().ToArray();
            Assert.Equal(["Remove Filter", "Filter Settings"], filterItems.Select(m => FormatMenuControl(m)).ToArray());
            Assert.False(filterItems[0].IsEnabled);
            var newMenu = Assert.Single(tablesControls.OfType<MenuItem>(), m => m.Name == "ObjectExplorerNew");
            Assert.Equal(["Table..."], newMenu.Items.OfType<MenuItem>().Select(m => FormatMenuControl(m)).ToArray());

            await window.Explorer.ExpandNodeAsync(customer);
            var indexes = Assert.Single(customer.Children, c => c.FolderKind == ObjectExplorerFolderKind.Indexes);
            await window.Explorer.ExpandNodeAsync(indexes);
            Update(window);

            var indexesControls = explorerView.BuildNodeContextMenuItems(indexes);
            Assert.Equal(
                ["New Index", "Rebuild All", "Reorganize All", "Disable All", "---", "Filter", "---", "Refresh"],
                indexesControls.Select(FormatMenuControl).ToArray());
            var newIndex = Assert.Single(indexesControls.OfType<MenuItem>(), m => m.Name == "ObjectExplorerNewIndex");
            var newIndexItems = newIndex.Items.OfType<MenuItem>().ToArray();
            Assert.Equal(
                ["Clustered Index...", "Non-Clustered Index...", "Clustered Columnstore Index...", "Non-Clustered Columnstore Index..."],
                newIndexItems.Select(m => FormatMenuControl(m)).ToArray());
            // PK_Customer is clustered, so the clustered rows are disabled.
            Assert.False(newIndexItems[0].IsEnabled);
            Assert.False(newIndexItems[2].IsEnabled);

            // Non-Clustered Index... opens a CREATE INDEX template on dbo.Customer in Sales.
            window.Explorer.SelectedNode = indexes;
            Update(window);
            Assert.True(newIndexItems[1].Command!.CanExecute(null));
            newIndexItems[1].Command!.Execute(null);
            await WaitUntilAsync(window, () => session.OpenedQueryDatabases.Contains("Sales"));
            await WaitUntilAsync(window, () => window.GetVisualDescendants().OfType<SqlEditor>().Any());
            var editor = Assert.Single(window.GetVisualDescendants().OfType<SqlEditor>());
            Assert.Contains("CREATE NONCLUSTERED INDEX [IndexName]", editor.Text, StringComparison.Ordinal);
            Assert.Contains("ON [dbo].[Customer]", editor.Text, StringComparison.Ordinal);

            var pk = Assert.Single(indexes.Children);
            var pkBold = Assert.Single(explorerView.BuildNodeContextMenuItems(pk).OfType<MenuItem>(), m => m.FontWeight == FontWeight.Bold);
            Assert.Equal("Properties", pkBold.Header?.ToString());
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OE004_5_RightClickIndexesRunsMaintenanceAfterConfirmationAndRefreshes(bool dark)
    {
        var session = new ContextMenuFakeSession();
        var window = CreateWindow(session);
        window.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        window.Show();
        try
        {
            var (view, _, databases) = await ConnectAndExpandDatabasesAsync(window, session);
            var (_, customer) = await ExpandToCustomerAsync(window, databases);
            await window.Explorer.ExpandNodeAsync(customer);
            var indexes = Assert.Single(customer.Children, child => child.FolderKind == ObjectExplorerFolderKind.Indexes);
            await window.Explorer.ExpandNodeAsync(indexes);

            var confirmation = await OpenConfirmationAsync("ObjectExplorerDisableAll");
            var captureDir = Environment.GetEnvironmentVariable("TSDM_CAPTURE_O20_DIR");
            if (!string.IsNullOrEmpty(captureDir))
            {
                Directory.CreateDirectory(captureDir);
                var bounds = confirmation.Bounds;
                var size = new PixelSize((int)Math.Ceiling(bounds.Width), (int)Math.Ceiling(bounds.Height));
                using var bitmap = new RenderTargetBitmap(size, new Vector(96, 96));
                bitmap.Render(confirmation);
                bitmap.Save(Path.Combine(captureDir, dark ? "O-20-dark.png" : "O-20-light.png"),
                    new PngBitmapEncoderOptions());
            }

            ClickButton(confirmation, "Cancel");
            await WaitUntilAsync(window, () => window.OwnedWindows.Count == 0);
            Assert.Empty(session.MaintenanceOperations);
            Assert.Equal(ObjectExplorerNodeKind.ClusteredIndex, Assert.Single(indexes.Children).Kind);

            confirmation = await OpenConfirmationAsync("ObjectExplorerDisableAll");
            session.MaintenanceCompletion = new(TaskCreationOptions.RunContinuationsAsynchronously);
            ClickButton(confirmation, "Ok");
            await WaitUntilAsync(window, () => session.MaintenanceOperations.Count == 1);
            Assert.True(Assert.Single(confirmation.GetVisualDescendants().OfType<ProgressBar>()).IsVisible);
            Assert.Equal(new ObjectExplorerMaintenanceTarget(
                ObjectExplorerMaintenanceAction.DisableIndex, "Sales", "dbo", "Customer", null, null),
                Assert.Single(session.MaintenanceOperations));
            session.MaintenanceCompletion.SetResult();
            await WaitUntilAsync(window, () => window.OwnedWindows.Count == 0);
            Assert.Equal(ObjectExplorerNodeKind.DisabledIndex, Assert.Single(indexes.Children).Kind);

            var triggers = Assert.Single(customer.Children, child => child.FolderKind == ObjectExplorerFolderKind.Triggers);
            await window.Explorer.ExpandNodeAsync(triggers);
            var trigger = Assert.Single(triggers.Children);
            window.Explorer.SelectedNode = trigger;
            var triggerItems = view.BuildNodeContextMenuItems(trigger).OfType<MenuItem>().ToArray();
            Assert.False(Assert.Single(triggerItems, item => item.Name == "ObjectExplorerEnable").IsEnabled);
            Assert.Single(triggerItems, item => item.Name == "ObjectExplorerDisable").Command!.Execute(null);
            await WaitUntilAsync(window, () => triggers.Children.Count == 1 &&
                triggers.Children[0].Kind == ObjectExplorerNodeKind.DisabledTrigger && window.OwnedWindows.Count == 0);
            Assert.Equal(ObjectExplorerMaintenanceAction.DisableTrigger, session.MaintenanceOperations[1].Action);

            async Task<ObjectExplorerMaintenanceDialog> OpenConfirmationAsync(string command)
            {
                Update(window);
                var item = FindTreeItem(view.Tree, indexes);
                var position = item.TranslatePoint(new Point(20, 8), window)!.Value;
                window.MouseDown(position, MouseButton.Right, RawInputModifiers.None);
                window.MouseUp(position, MouseButton.Right, RawInputModifiers.None);
                Update(window);

                Assert.Same(indexes, window.Explorer.SelectedNode);
                Assert.True(view.NodeContextMenu.IsOpen);
                var controls = view.NodeContextMenu.Items.Cast<Control>().ToArray();
                Assert.Equal(["New Index", "Rebuild All", "Reorganize All", "Disable All", "---", "Filter", "---", "Refresh"],
                    controls.Select(FormatMenuControl));
                var actions = controls.OfType<MenuItem>().ToArray();
                Assert.All(actions.Skip(1).Take(3), action => Assert.True(action.IsEnabled));
                Assert.Single(actions, action => action.Name == command).Command!.Execute(null);
                view.NodeContextMenu.Hide();
                await WaitUntilAsync(window, () => window.OwnedWindows.OfType<ObjectExplorerMaintenanceDialog>().Any());
                var dialog = Assert.Single(window.OwnedWindows.OfType<ObjectExplorerMaintenanceDialog>());
                Update(dialog);
                return dialog;
            }
        }
        finally
        {
            session.MaintenanceCompletion?.TrySetResult();
            window.Close();
        }

        static void ClickButton(Window dialog, string name) =>
            Assert.Single(dialog.GetVisualDescendants().OfType<Button>(), button => button.Name == name)
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    [AvaloniaFact]
    public async Task O15_CaptureTableContextMenuScreenshotsWhenRequested()
    {
        var outputDir = Environment.GetEnvironmentVariable("TSDM_CAPTURE_O15_DIR");
        if (string.IsNullOrWhiteSpace(outputDir))
            return;

        Directory.CreateDirectory(outputDir);
        await CaptureThemeAsync(ThemeVariant.Light, Path.Combine(outputDir, "O-15-light.png"));
        await CaptureThemeAsync(ThemeVariant.Dark, Path.Combine(outputDir, "O-15-dark.png"));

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
                var (_, customer) = await ExpandToCustomerAsync(window, databasesFolder);
                window.Explorer.SelectedNode = customer;
                Update(window);

                var customerItem = FindTreeItem(explorerView.Tree, customer);
                explorerView.ShowContextMenuForNode(customer, customerItem);
                Update(window);
                var scriptAs = explorerView.NodeContextMenu.Items.OfType<MenuItem>().Single(m => m.Name == "ObjectExplorerScriptAs");
                scriptAs.IsSubMenuOpen = true;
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

    private static async Task<(ObjectExplorerNode Tables, ObjectExplorerNode Customer)> ExpandToCustomerAsync(
        MainWindow window,
        ObjectExplorerNode databasesFolder)
    {
        var sales = Assert.Single(databasesFolder.Children, c => c.DatabaseName == "Sales");
        await window.Explorer.ExpandNodeAsync(sales);
        var tables = Assert.Single(sales.Children, c => c.FolderKind == ObjectExplorerFolderKind.Tables);
        await window.Explorer.ExpandNodeAsync(tables);
        Update(window);
        var customer = Assert.Single(tables.Children, c => c.FolderKind == ObjectExplorerFolderKind.Table);
        return (tables, customer);
    }

    [AvaloniaFact]
    public async Task O16_CaptureProgrammabilityAndSecurityContextMenuScreenshotsWhenRequested()
    {
        var outputDir = Environment.GetEnvironmentVariable("TSDM_CAPTURE_O16_DIR");
        if (string.IsNullOrWhiteSpace(outputDir))
            return;

        Directory.CreateDirectory(outputDir);
        await CaptureThemeAsync(ThemeVariant.Light, Path.Combine(outputDir, "O-16-light.png"));
        await CaptureThemeAsync(ThemeVariant.Dark, Path.Combine(outputDir, "O-16-dark.png"));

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
                var (explorerView, serverRoot, databasesFolder) = await ConnectAndExpandDatabasesAsync(window, session);
                var sales = Assert.Single(databasesFolder.Children, c => c.DatabaseName == "Sales");
                await window.Explorer.ExpandNodeAsync(sales);
                var programmability = Assert.Single(sales.Children, c => c.FolderKind == ObjectExplorerFolderKind.Programmability);
                await window.Explorer.ExpandNodeAsync(programmability);
                var procsFolder = Assert.Single(programmability.Children, c => c.FolderKind == ObjectExplorerFolderKind.StoredProcedures);
                await window.Explorer.ExpandNodeAsync(procsFolder);
                var proc = Assert.Single(procsFolder.Children, c => c.FolderKind == ObjectExplorerFolderKind.StoredProcedure);
                await window.Explorer.ExpandNodeAsync(proc);

                var security = Assert.Single(serverRoot.Children, c => c.FolderKind == ObjectExplorerFolderKind.Security);
                await window.Explorer.ExpandNodeAsync(security);
                var logins = Assert.Single(security.Children, c => c.FolderKind == ObjectExplorerFolderKind.Logins);
                await window.Explorer.ExpandNodeAsync(logins);
                Update(window);

                window.Explorer.SelectedNode = proc;
                Update(window);

                var procItem = FindTreeItem(explorerView.Tree, proc);
                explorerView.ShowContextMenuForNode(proc, procItem);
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

        private bool _indexDisabled;
        private bool _triggerDisabled;
        public List<ObjectExplorerMaintenanceTarget> MaintenanceOperations { get; } = [];
        public TaskCompletionSource? MaintenanceCompletion { get; set; }

        public async Task MaintainObjectAsync(ObjectExplorerMaintenanceTarget target, CancellationToken cancellationToken = default)
        {
            MaintenanceOperations.Add(target);
            if (MaintenanceCompletion is { } completion)
                await completion.Task.WaitAsync(cancellationToken);
            if (target.Action == ObjectExplorerMaintenanceAction.DisableIndex)
                _indexDisabled = true;
            if (target.Action == ObjectExplorerMaintenanceAction.DisableTrigger)
                _triggerDisabled = true;
        }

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
                onChild(ObjectExplorerDatabases.CreateDatabaseChildFolders("Sales")
                    .Single(f => f.FolderKind == ObjectExplorerFolderKind.Programmability));
                onChild(ObjectExplorerDatabases.CreateDatabaseChildFolders("Sales")
                    .Single(f => f.FolderKind == ObjectExplorerFolderKind.Tables));
            }
            else if (node.FolderKind == ObjectExplorerFolderKind.Tables && node.DatabaseName == "Sales")
            {
                foreach (var child in ObjectExplorerTablesAndViews.CreateTablesFolderChildren(
                    "Sales",
                    [new TableCatalogEntry("dbo", "Customer", 201, IsMsShipped: false)]))
                {
                    onChild(child);
                }
            }
            else if (node.FolderKind == ObjectExplorerFolderKind.Table && node.DatabaseName == "Sales")
            {
                foreach (var child in ObjectExplorerTablesAndViews.CreateTableChildFolders(
                    "Sales", node.SchemaName, node.ObjectName, node.ObjectId))
                {
                    onChild(child);
                }
            }
            else if (node.FolderKind == ObjectExplorerFolderKind.Triggers && node.DatabaseName == "Sales")
            {
                foreach (var child in ObjectExplorerTableChildren.CreateTriggers(
                    [new TriggerCatalogEntry("TR_Customer", 202, _triggerDisabled)], "Sales", node.SchemaName))
                {
                    onChild(child);
                }
            }
            else if (node.FolderKind == ObjectExplorerFolderKind.Indexes && node.DatabaseName == "Sales")
            {
                foreach (var child in ObjectExplorerTableChildren.CreateIndexes(
                    [new IndexCatalogEntry("PK_Customer", 1, 1, "CLUSTERED", IsUnique: true, IsPrimaryKey: true, IsUniqueConstraint: false, IsDisabled: _indexDisabled)],
                    "Sales",
                    node.SchemaName))
                {
                    onChild(child);
                }
            }
            else if (node.FolderKind == ObjectExplorerFolderKind.Programmability && node.DatabaseName == "Sales")
            {
                foreach (var child in ObjectExplorerProgrammability.CreateProgrammabilityChildFolders("Sales"))
                    onChild(child);
            }
            else if (node.FolderKind == ObjectExplorerFolderKind.StoredProcedures && node.DatabaseName == "Sales")
            {
                foreach (var child in ObjectExplorerProgrammability.CreateStoredProceduresFolderChildren(
                    "Sales",
                    [new StoredProcedureCatalogEntry("dbo", "GetCustomerOrders", 101, IsMsShipped: false)]))
                {
                    onChild(child);
                }
            }
            else if (node.FolderKind == ObjectExplorerFolderKind.StoredProcedure && node.DatabaseName == "Sales")
            {
                foreach (var child in ObjectExplorerProgrammability.CreateRoutineChildFolders(
                    "Sales", node.SchemaName, node.ObjectName, node.ObjectId))
                {
                    onChild(child);
                }
            }
            else if (node.FolderKind == ObjectExplorerFolderKind.Security)
            {
                foreach (var child in ObjectExplorerServerSecurity.CreateSecurityChildFolders())
                    onChild(child);
            }
            else if (node.FolderKind == ObjectExplorerFolderKind.Logins)
            {
                foreach (var child in ObjectExplorerServerSecurity.CreateLoginNodes(
                    [new ServerLoginCatalogEntry("app_login", 10, "S", IsDisabled: false)]))
                {
                    onChild(child);
                }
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

    private sealed class StubLoginSession : ILoginSession
    {
        public Task<IReadOnlyList<LoginSecurablePermissions>> LoadSecurablesAsync(string? loginName, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<LoginSecurablePermissions>>([]);

        public Task<IReadOnlyList<string>> LoadEffectivePermissionsAsync(string loginName, LoginSecurable securable, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<string>>([]);

        public Task<LoginDialogCatalog> LoadCatalogAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new LoginDialogCatalog(["master"], ["English"], ["public"]));

        public Task<LoginDatabaseMetadata> LoadDatabaseMetadataAsync(string database, CancellationToken cancellationToken = default) =>
            Task.FromResult(new LoginDatabaseMetadata([], [], false));

        public Task<LoginSnapshot?> LoadLoginAsync(string loginName, CancellationToken cancellationToken = default) =>
            Task.FromResult<LoginSnapshot?>(new LoginSnapshot(loginName, LoginAuthentication.SqlServer, true, false, false,
                "master", null, [], [], false, false, false));

        public Task ApplyAsync(IReadOnlyList<string> statements, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
