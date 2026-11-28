using Avalonia.Controls;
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
            var session = new SelectTopFakeQuerySession("srv01", "sa", database, _nextSpid++, (sql, receive, _) =>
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
            });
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

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
