using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Model.Avalonia.Controls;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

public class SelectTopRowsUiTests
{
    [AvaloniaFact]
    public async Task OE007_01_SelectTop1000RowsOpensConnectedEditorExecutesImmediatelyAndShowsGridResults()
    {
        var directory = Directory.CreateTempSubdirectory();
        var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
        var settings = new SettingsStore(paths, _ => { });
        var window = new MainWindow(settings: settings) { OpenDisconnectedNewQuery = false };
        window.Show();
        try
        {
            var server = new SelectTopFakeServerSession();
            var (serverRoot, _) = window.Explorer.ConnectServer(server);
            var databases = serverRoot.Children[0];
            await window.Explorer.RefreshNodeAsync(databases);
            Update(window);
            var sales = Assert.Single(databases.Children, c => c.DatabaseName == "Sales");
            await window.Explorer.RefreshNodeAsync(sales);
            Update(window);
            var tables = Assert.Single(sales.Children, c => c.FolderKind == ObjectExplorerFolderKind.Tables);
            await window.Explorer.RefreshNodeAsync(tables);
            Update(window);
            var customers = Assert.Single(tables.Children, c => c.ObjectName == "Customers");

            // Keep an unrelated query tab open on master to confirm Select Top opens on the object's own database.
            var masterSession = new SelectTopFakeQuerySession("srv01", "sa", "master", 51, (_, _, _) =>
                Task.FromResult(new BatchResult(BatchOutcome.Succeeded, true)));
            await window.OpenScriptQueryAsync("SELECT 1;", masterSession);
            Update(window);

            // Do NOT expand the table node; Select Top must still load all columns in ordinal order.
            Assert.False(customers.IsExpanded);
            window.Explorer.SelectedNode = customers;
            Update(window);

            var explorerView = window.GetVisualDescendants().OfType<ObjectExplorerView>().Single();
            var menuItems = explorerView.BuildNodeContextMenuItems(customers).OfType<MenuItem>().ToArray();
            var selectItem = Assert.Single(menuItems, item => item.Name == "ObjectExplorerSelectTopRows");
            Assert.Equal("Select Top 1000 Rows", selectItem.Header);

            selectItem.Command!.Execute(null);
            await WaitUntilAsync(window, () => server.OpenedSessions.Count == 1 && server.OpenedSessions[0].Executed.IsCompleted);

            Assert.Equal(["Sales"], server.OpenedDatabases);
            Assert.False(customers.IsExpanded);

            var dock = FindDock(window);
            var queryTab = Assert.IsType<Document>(dock.ActiveDockable);
            var queryView = Assert.IsType<QueryDocumentView>(queryTab.Content);
            var queryDoc = queryTab.GetValue(QueryDocument.StateProperty)!;
            await WaitUntilAsync(window, () => !queryDoc.IsExecuting && queryView.ResultsPane.Grids.Count == 1);

            var normalized = queryView.Editor.Text.Replace("\r\n", "\n", StringComparison.Ordinal);
            Assert.Equal(
                "/****** Script for Select Top Rows command ******/\n" +
                "SELECT TOP (1000) [CustomerId]\n" +
                "      ,[Name]\n" +
                "      ,[Location]\n" +
                "      ,[Email]\n" +
                "  FROM [Sales].[dbo].[Customers]\n",
                normalized);

            // Executed immediately without pressing F5, unsaved and not marked modified, results shown in Grid.
            Assert.Equal(queryView.Editor.Text, server.OpenedSessions[0].LastSql);
            Assert.False(queryTab.IsModified);
            var grid = Assert.Single(queryView.ResultsPane.Grids);
            Assert.Equal(["CustomerId", "Name", "Location", "Email"], grid.Columns);
            Assert.Equal(2, grid.RowCount);
            Assert.Equal("Orlando", grid.Store.Read(0)[1]);
            Assert.Equal("Keith", grid.Store.Read(1)[1]);
            Assert.Same(queryView.ResultsPane.ResultsTab, queryView.ResultsPane.Tabs.SelectedItem);
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task OE007_01_SelectTop1000RowsOnUnexpandedViewLoadsColumnsAndExecutes()
    {
        var directory = Directory.CreateTempSubdirectory();
        var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
        var settings = new SettingsStore(paths, _ => { });
        var window = new MainWindow(settings: settings) { OpenDisconnectedNewQuery = false };
        window.Show();
        try
        {
            var server = new SelectTopFakeServerSession();
            var (serverRoot, _) = window.Explorer.ConnectServer(server);
            var databases = serverRoot.Children[0];
            await window.Explorer.RefreshNodeAsync(databases);
            Update(window);
            var sales = Assert.Single(databases.Children, c => c.DatabaseName == "Sales");
            await window.Explorer.RefreshNodeAsync(sales);
            Update(window);
            var views = Assert.Single(sales.Children, c => c.FolderKind == ObjectExplorerFolderKind.Views);
            await window.Explorer.RefreshNodeAsync(views);
            Update(window);
            var activeCustomers = Assert.Single(views.Children, c => c.ObjectName == "vActiveCustomers");

            Assert.False(activeCustomers.IsExpanded);
            window.Explorer.SelectedNode = activeCustomers;
            Update(window);

            window.Commands["SelectTopRows"].Execute(null);
            await WaitUntilAsync(window, () => server.OpenedSessions.Count == 1 && server.OpenedSessions[0].Executed.IsCompleted);

            var dock = FindDock(window);
            var queryTab = Assert.IsType<Document>(dock.ActiveDockable);
            var queryView = Assert.IsType<QueryDocumentView>(queryTab.Content);
            var queryDoc = queryTab.GetValue(QueryDocument.StateProperty)!;
            await WaitUntilAsync(window, () => !queryDoc.IsExecuting && queryView.ResultsPane.Grids.Count == 1);

            var normalized = queryView.Editor.Text.Replace("\r\n", "\n", StringComparison.Ordinal);
            Assert.Equal(
                "/****** Script for Select Top Rows command ******/\n" +
                "SELECT TOP (1000) [CustomerId]\n" +
                "      ,[Email]\n" +
                "  FROM [Sales].[dbo].[vActiveCustomers]\n",
                normalized);
            Assert.False(queryTab.IsModified);
            Assert.Single(queryView.ResultsPane.Grids);
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task OE007_02_SettingSelectTopOptionToZeroOmitsTopClauseAndShowsSelectAllRowsLabel()
    {
        var directory = Directory.CreateTempSubdirectory();
        var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
        var settings = new SettingsStore(paths, _ => { });
        settings.Set(SettingsStore.ObjectExplorerSelectTopRows, 0);
        var window = new MainWindow(settings: settings) { OpenDisconnectedNewQuery = false };
        window.Show();
        try
        {
            var server = new SelectTopFakeServerSession();
            var (serverRoot, _) = window.Explorer.ConnectServer(server);
            var databases = serverRoot.Children[0];
            await window.Explorer.RefreshNodeAsync(databases);
            Update(window);
            var sales = Assert.Single(databases.Children, c => c.DatabaseName == "Sales");
            await window.Explorer.RefreshNodeAsync(sales);
            Update(window);
            var tables = Assert.Single(sales.Children, c => c.FolderKind == ObjectExplorerFolderKind.Tables);
            await window.Explorer.RefreshNodeAsync(tables);
            Update(window);
            var customers = Assert.Single(tables.Children, c => c.ObjectName == "Customers");

            window.Explorer.SelectedNode = customers;
            Update(window);

            var explorerView = window.GetVisualDescendants().OfType<ObjectExplorerView>().Single();
            var menuItems = explorerView.BuildNodeContextMenuItems(customers).OfType<MenuItem>().ToArray();
            var selectItem = Assert.Single(menuItems, item => item.Name == "ObjectExplorerSelectTopRows");
            Assert.Equal("Select All Rows", selectItem.Header);

            selectItem.Command!.Execute(null);
            await WaitUntilAsync(window, () => server.OpenedSessions.Count == 1 && server.OpenedSessions[0].Executed.IsCompleted);

            var dock = FindDock(window);
            var queryTab = Assert.IsType<Document>(dock.ActiveDockable);
            var queryView = Assert.IsType<QueryDocumentView>(queryTab.Content);
            var queryDoc = queryTab.GetValue(QueryDocument.StateProperty)!;
            await WaitUntilAsync(window, () => !queryDoc.IsExecuting && queryView.ResultsPane.Grids.Count == 1);

            var normalized = queryView.Editor.Text.Replace("\r\n", "\n", StringComparison.Ordinal);
            Assert.Equal(
                "/****** Script for Select Top Rows command ******/\n" +
                "SELECT [CustomerId]\n" +
                "      ,[Name]\n" +
                "      ,[Location]\n" +
                "      ,[Email]\n" +
                "  FROM [Sales].[dbo].[Customers]\n",
                normalized);
            Assert.DoesNotContain("TOP (", normalized, StringComparison.Ordinal);
            Assert.False(queryTab.IsModified);
            Assert.Equal(2, Assert.Single(queryView.ResultsPane.Grids).RowCount);
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task OE007_01_SelectTopRowsErrorsAppearInMessagesTab()
    {
        var directory = Directory.CreateTempSubdirectory();
        var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
        var settings = new SettingsStore(paths, _ => { });
        var window = new MainWindow(settings: settings) { OpenDisconnectedNewQuery = false };
        window.Show();
        try
        {
            var server = new SelectTopFakeServerSession { FailExecutionWithPermissionError = true };
            var (serverRoot, _) = window.Explorer.ConnectServer(server);
            var databases = serverRoot.Children[0];
            await window.Explorer.RefreshNodeAsync(databases);
            Update(window);
            var sales = Assert.Single(databases.Children, c => c.DatabaseName == "Sales");
            await window.Explorer.RefreshNodeAsync(sales);
            Update(window);
            var tables = Assert.Single(sales.Children, c => c.FolderKind == ObjectExplorerFolderKind.Tables);
            await window.Explorer.RefreshNodeAsync(tables);
            Update(window);
            var customers = Assert.Single(tables.Children, c => c.ObjectName == "Customers");

            window.Explorer.SelectedNode = customers;
            Update(window);

            window.Commands["SelectTopRows"].Execute(null);
            await WaitUntilAsync(window, () => server.OpenedSessions.Count == 1 && server.OpenedSessions[0].Executed.IsCompleted);

            var dock = FindDock(window);
            var queryTab = Assert.IsType<Document>(dock.ActiveDockable);
            var queryView = Assert.IsType<QueryDocumentView>(queryTab.Content);
            var queryDoc = queryTab.GetValue(QueryDocument.StateProperty)!;
            await WaitUntilAsync(window, () => !queryDoc.IsExecuting && queryView.ResultsPane.MessagesText.Contains("SELECT permission was denied", StringComparison.Ordinal));

            Assert.Contains("SELECT permission was denied", queryView.ResultsPane.MessagesText, StringComparison.Ordinal);
            Assert.Same(queryView.ResultsPane.MessagesTab, queryView.ResultsPane.Tabs.SelectedItem);
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task OE007_03_EditTop200OpensReadOnlyGridNavigatesAndRendersPlaceholder()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var server = new SelectTopFakeServerSession
            {
                Execute = (sql, receive, _) =>
                {
                    Assert.Equal("SELECT TOP (200) * FROM [dbo].[Customers]", sql);
                    WriteEditRows(receive, 200);
                    return Task.FromResult(new BatchResult(BatchOutcome.Succeeded, true));
                }
            };
            var tab = await OpenEditRowsAsync(window, server, "Edit Top 200 Rows");
            var view = Assert.IsType<EditRowsDocumentView>(tab.Content);
            Assert.Equal("srv01.Sales - dbo.Customers", tab.Title);
            await WaitUntilAsync(window, () => view.Rows?.Surface.PlaceholderRow == 200);
            Assert.Equal(["Sales"], server.OpenedDatabases);
            Assert.True(Assert.Single(server.OpenedSessions).IsDisposed);
            var grid = Assert.IsType<ResultGrid>(view.Rows);
            Assert.Equal(["CustomerId", "Name", "Location", "Email"], grid.Columns);
            Assert.Equal(200, grid.RowCount);
            Assert.Equal(200, grid.Store.Count);
            Assert.Equal("Orlando", grid.Store.Read(0)[1]);
            var position = FindEditRowsControl<TextBox>(view, "EditRowsPosition");

            Click("EditRowsLast");
            Assert.Equal(199, grid.Surface.CurrentCell?.Row);
            Assert.Equal("200", position.Text);
            Click("EditRowsPrevious");
            Assert.Equal(198, grid.Surface.CurrentCell?.Row);
            Click("EditRowsFirst");
            Click("EditRowsNext");
            Assert.Equal(1, grid.Surface.CurrentCell?.Row);
            position.Text = "200";
            position.RaiseEvent(new KeyEventArgs { Key = Key.Enter, RoutedEvent = InputElement.KeyDownEvent });
            Assert.Equal(199, grid.Surface.CurrentCell?.Row);

            grid.Surface.FirstRow = grid.Surface.MaxFirstRow;
            Update(window);
            using (var bitmap = Render(window))
                Assert.Contains(grid.Surface.LastFrameTexts, entry => entry.Cell == new GridCell(200, -1) && entry.Text == "*");

            if (Environment.GetEnvironmentVariable("TSDM_CAPTURE_O35_SCREENSHOTS") is { Length: > 0 } screenshots)
            {
                foreach (var (theme, name) in new[] { (ThemeVariant.Light, "light"), (ThemeVariant.Dark, "dark") })
                {
                    window.RequestedThemeVariant = theme;
                    Update(window);
                    using var bitmap = Render(window);
                    bitmap.Save(Path.Combine(screenshots, $"O-35-edit-rows-{name}.png"), new PngBitmapEncoderOptions());
                }
            }

            grid.Surface.SelectAll();
            Assert.True(await grid.CopySelectionAsync(includeHeaders: false));
            var copied = Assert.IsType<string>(await window.Clipboard!.TryGetTextAsync());
            var lines = copied.Split("\r\n", StringSplitOptions.None);
            Assert.Equal(200, lines.Length);
            Assert.Equal("1\tOrlando\tAustralia\tNULL", lines[0]);
            Assert.Equal("200\tKeith\tBrazil\tkeith@example.com", lines[^1]);

            void Click(string name) => FindEditRowsControl<Button>(view, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OE007_EditAllRowsStopOrCloseCancelsDedicatedSession(bool close)
    {
        var directory = Directory.CreateTempSubdirectory();
        var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
        var settings = new SettingsStore(paths, _ => { });
        settings.Set(SettingsStore.ObjectExplorerEditTopRows, 0);
        var window = new MainWindow(settings: settings);
        using var testTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        window.Show();
        try
        {
            var server = new SelectTopFakeServerSession
            {
                Execute = async (sql, receive, token) =>
                {
                    Assert.Equal("SELECT * FROM [dbo].[Customers]", sql);
                    WriteEditRows(receive, 2);
                    using var wait = CancellationTokenSource.CreateLinkedTokenSource(token, testTimeout.Token);
                    await Task.Delay(Timeout.InfiniteTimeSpan, wait.Token);
                    return new BatchResult(BatchOutcome.Succeeded, true);
                }
            };
            var tab = await OpenEditRowsAsync(window, server, "Edit All Rows");
            var view = Assert.IsType<EditRowsDocumentView>(tab.Content);
            var stop = FindEditRowsControl<Button>(view, "EditRowsStop");
            Assert.True(stop.IsEnabled);
            await WaitUntilAsync(window, () => view.Rows?.RowCount == 2);
            Assert.Null(view.Rows!.Surface.PlaceholderRow);
            if (close)
                tab.Factory!.CloseDockable(tab);
            else
                stop.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            await WaitUntilAsync(window, () => server.OpenedSessions[0].IsDisposed);
            if (close)
            {
                Assert.DoesNotContain(tab, FindDock(window).VisibleDockables!);
                await WaitUntilAsync(window, () => !File.Exists(view.Rows.Store.FilePath));
            }
            else
            {
                await WaitUntilAsync(window, () => view.Rows.Surface.PlaceholderRow == 2);
                Assert.Equal("Row loading stopped.", FindEditRowsControl<TextBlock>(view, "EditRowsStatus").Text);
                Assert.False(stop.IsEnabled);
            }
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task OE007_03_EmptyTableKeepsPlaceholderOutsideNavigationCount()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var server = new SelectTopFakeServerSession
            {
                Execute = (_, receive, _) =>
                {
                    WriteEditRows(receive, 0);
                    return Task.FromResult(new BatchResult(BatchOutcome.Succeeded, true));
                }
            };
            var tab = await OpenEditRowsAsync(window, server, "Edit Top 200 Rows");
            var view = Assert.IsType<EditRowsDocumentView>(tab.Content);
            await WaitUntilAsync(window, () => view.Rows?.Surface.PlaceholderRow == 0);
            var grid = Assert.IsType<ResultGrid>(view.Rows);
            Assert.Equal(0, grid.RowCount);
            Assert.Equal(0, grid.Store.Count);
            Assert.False(FindEditRowsControl<TextBox>(view, "EditRowsPosition").IsEnabled);
            Assert.False(FindEditRowsControl<Button>(view, "EditRowsNext").IsEnabled);
            Update(window);
            using (var bitmap = Render(window))
            {
                Assert.Contains(grid.Surface.LastFrameTexts, entry => entry.Cell == new GridCell(0, -1) && entry.Text == "*");
                Assert.Contains(grid.Surface.LastFrameTexts, entry => entry.Cell == new GridCell(0, 0) && entry.IsNull);
            }

            var clipboard = window.Clipboard!;
            await clipboard.SetTextAsync("Existing clipboard text");
            grid.Surface.SelectAll();
            Assert.False(await grid.CopySelectionAsync(includeHeaders: false));
            Assert.Equal("Existing clipboard text", await clipboard.TryGetTextAsync());
        }
        finally
        {
            window.Close();
        }
    }

    private static async Task<Document> OpenEditRowsAsync(MainWindow window, SelectTopFakeServerSession server, string label)
    {
        var (root, _) = window.Explorer.ConnectServer(server);
        var databases = root.Children[0];
        await window.Explorer.RefreshNodeAsync(databases);
        var database = Assert.Single(databases.Children, node => node.DatabaseName == "Sales");
        await window.Explorer.RefreshNodeAsync(database);
        var tables = Assert.Single(database.Children, node => node.FolderKind == ObjectExplorerFolderKind.Tables);
        await window.Explorer.RefreshNodeAsync(tables);
        var table = Assert.Single(tables.Children);
        window.Explorer.SelectedNode = table;
        Update(window);
        var explorer = Assert.Single(window.GetVisualDescendants().OfType<ObjectExplorerView>());
        var command = Assert.Single(explorer.BuildNodeContextMenuItems(table).OfType<MenuItem>(),
            item => item.Name == "ObjectExplorerEditTopRows");
        Assert.Equal(label, command.Header);
        Assert.True(command.Command!.CanExecute(null));
        command.Command.Execute(null);
        Update(window);
        return Assert.IsType<Document>(FindDock(window).ActiveDockable);
    }

    private static T FindEditRowsControl<T>(EditRowsDocumentView view, string name) where T : Control =>
        Assert.Single(view.GetVisualDescendants().OfType<T>(), control => control.Name == name);

    private static RenderTargetBitmap Render(Window window)
    {
        var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
        bitmap.Render(window);
        return bitmap;
    }

    private static void WriteEditRows(Action<BatchEvent> receive, int count)
    {
        receive(new BatchEvent.Columns(0,
        [
            new ResultColumn("CustomerId", "int", false),
            new ResultColumn("Name", "nvarchar", false),
            new ResultColumn("Location", "nvarchar", true),
            new ResultColumn("Email", "nvarchar", true)
        ]));
        string[] names = ["Orlando", "Keith", "Donna", "Janet", "Ana", "Bruno"];
        string[] locations = ["Australia", "India", "Germany", "United States", "Brazil"];
        for (int i = 0; i < count; i++)
        {
            var name = names[i % names.Length];
            receive(new BatchEvent.Row(0,
                [(i + 1).ToString(CultureInfo.InvariantCulture), name, locations[i % locations.Length],
                    i % 3 == 0 ? null : $"{name.ToLowerInvariant()}@example.com"]));
        }
    }

    private static DocumentDock FindDock(MainWindow window) =>
        Assert.IsType<DocumentDock>(window.GetVisualDescendants().OfType<Avalonia.Controls.Control>()
            .Select(c => c.DataContext).OfType<DocumentDock>().First());

    private static void Update(MainWindow window)
    {
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static async Task WaitUntilAsync(MainWindow window, Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++)
        {
            Update(window);
            await Task.Delay(10);
        }
        Update(window);
        Assert.True(condition());
    }

    private sealed class SelectTopFakeServerSession : IServerSession
    {
        private int _nextSpid = 60;

        public ConnectionProfile Profile { get; } = new("srv01", "sa");
        public ServerFacts Facts { get; } = new("srv01", "16.0.4135", "sa");
        public bool FailExecutionWithPermissionError { get; init; }
        public Func<string, Action<BatchEvent>, CancellationToken, Task<BatchResult>>? Execute { get; init; }
        public List<string> OpenedDatabases { get; } = [];
        public List<SelectTopFakeQuerySession> OpenedSessions { get; } = [];

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Facts);

        public Task LoadChildrenAsync(
            ObjectExplorerNode node,
            Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default)
        {
            switch (node.FolderKind)
            {
                case ObjectExplorerFolderKind.Databases:
                    onChild(new ObjectExplorerNodeDescriptor(
                        "Db:Sales", "Sales", ObjectExplorerNodeKind.Database, ObjectExplorerFolderKind.Database,
                        HasLazyChildren: true, DatabaseName: "Sales"));
                    break;
                case ObjectExplorerFolderKind.Database:
                    onChild(new ObjectExplorerNodeDescriptor(
                        "Folder:Tables", "Tables", ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.Tables,
                        HasLazyChildren: true, DatabaseName: node.DatabaseName));
                    onChild(new ObjectExplorerNodeDescriptor(
                        "Folder:Views", "Views", ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.Views,
                        HasLazyChildren: true, DatabaseName: node.DatabaseName));
                    break;
                case ObjectExplorerFolderKind.Tables:
                    onChild(ObjectExplorerTablesAndViews.CreateTableNode(
                        node.DatabaseName!,
                        new TableCatalogEntry("dbo", "Customers", 101, IsMsShipped: false)));
                    break;
                case ObjectExplorerFolderKind.Views:
                    onChild(ObjectExplorerTablesAndViews.CreateViewNode(
                        node.DatabaseName!,
                        new ViewCatalogEntry("dbo", "vActiveCustomers", 202, IsMsShipped: false)));
                    break;
                case ObjectExplorerFolderKind.Columns when node.Parent?.ObjectName == "Customers":
                    foreach (var descriptor in ObjectExplorerTableChildren.CreateColumns(
                    [
                        new ColumnCatalogEntry("CustomerId", 1, "int", null, 4, 10, 0, false, false, true, false, false),
                        new ColumnCatalogEntry("Name", 2, "nvarchar", null, 100, 0, 0, false, false, false, false, false),
                        new ColumnCatalogEntry("Location", 3, "nvarchar", null, 100, 0, 0, false, true, false, false, false),
                        new ColumnCatalogEntry("Email", 4, "nvarchar", null, 200, 0, 0, false, true, false, false, false)
                    ]))
                    {
                        onChild(descriptor);
                    }
                    break;
                case ObjectExplorerFolderKind.Columns when node.Parent?.ObjectName == "vActiveCustomers":
                    foreach (var descriptor in ObjectExplorerTableChildren.CreateColumns(
                    [
                        new ColumnCatalogEntry("CustomerId", 1, "int", null, 4, 10, 0, false, false, false, false, false),
                        new ColumnCatalogEntry("Email", 2, "nvarchar", null, 200, 0, 0, false, true, false, false, false)
                    ]))
                    {
                        onChild(descriptor);
                    }
                    break;
            }

            return Task.CompletedTask;
        }

        public Task<IQuerySession> OpenQuerySessionAsync(CancellationToken cancellationToken = default) =>
            OpenQuerySessionAsync("master", cancellationToken);

        public Task<IQuerySession> OpenQuerySessionAsync(string database, CancellationToken cancellationToken = default)
        {
            OpenedDatabases.Add(database);
            var session = new SelectTopFakeQuerySession("srv01", "sa", database, _nextSpid++, Execute ?? ((sql, receive, _) =>
            {
                if (FailExecutionWithPermissionError)
                {
                    receive(new BatchEvent.Diagnostic(229, 14, 5, 1, null,
                        "The SELECT permission was denied on the object 'Customers', database 'Sales', schema 'dbo'."));
                    receive(new BatchEvent.BatchEnd(false));
                    return Task.FromResult(new BatchResult(BatchOutcome.Failed, false));
                }

                if (sql.Contains("[vActiveCustomers]", StringComparison.Ordinal))
                {
                    receive(new BatchEvent.Columns(0,
                    [
                        new ResultColumn("CustomerId", "int", false),
                        new ResultColumn("Email", "nvarchar", true)
                    ]));
                    receive(new BatchEvent.Row(0, ["1", "orlando@example.com"]));
                }
                else
                {
                    receive(new BatchEvent.Columns(0,
                    [
                        new ResultColumn("CustomerId", "int", false),
                        new ResultColumn("Name", "nvarchar", false),
                        new ResultColumn("Location", "nvarchar", true),
                        new ResultColumn("Email", "nvarchar", true)
                    ]));
                    receive(new BatchEvent.Row(0, ["1", "Orlando", "Australia", null]));
                    receive(new BatchEvent.Row(0, ["2", "Keith", "India", "keith0@example.com"]));
                }
                receive(new BatchEvent.BatchEnd(true));
                return Task.FromResult(new BatchResult(BatchOutcome.Succeeded, true));
            }));
            OpenedSessions.Add(session);
            return Task.FromResult<IQuerySession>(session);
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class SelectTopFakeQuerySession(
        string server,
        string login,
        string database,
        int spid,
        Func<string, Action<BatchEvent>, CancellationToken, Task<BatchResult>> execute) : IQuerySession
    {
        private readonly TaskCompletionSource _executed = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public string Server => server;
        public string Login => login;
        public int Spid => spid;
        public string Database { get; private set; } = database;
        public int? CommandTimeoutSeconds { get; set; }
        public string? LastSql { get; private set; }
        public Task Executed => _executed.Task;
        public bool IsDisposed => _disposed.Task.IsCompleted;
        private readonly TaskCompletionSource _disposed = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<IQuerySession> OpenSiblingAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IQuerySession>(new SelectTopFakeQuerySession(server, login, Database, spid + 1, execute));

        public Task ChangeDatabaseAsync(string newDatabase, CancellationToken cancellationToken = default)
        {
            Database = newDatabase;
            return Task.CompletedTask;
        }

        public Task ApplyOptionsAsync(string sql, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public async Task<BatchResult> ExecuteAsync(string sql, Action<BatchEvent> receive,
            CancellationToken cancellationToken = default)
        {
            LastSql = sql;
            var result = await execute(sql, receive, cancellationToken);
            _executed.TrySetResult();
            return result;
        }

        public Task<BatchResult> ParseAsync(IReadOnlyList<ScriptBatch> batches, Action<BatchEvent> receive,
            int firstLine = 1, CancellationToken cancellationToken = default) =>
            Task.FromResult(new BatchResult(BatchOutcome.Succeeded, true));

        public Task<int?> GetOpenTransactionCountAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<int?>(0);

        public Task CommitOpenTransactionsAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<IReadOnlyList<string>> ListDatabasesAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<string>>(["master", "Sales"]);

        public IIntelliSenseMetadataSource? CreateMetadataSource() => null;

        public ValueTask DisposeAsync()
        {
            _disposed.TrySetResult();
            return ValueTask.CompletedTask;
        }
    }
}
