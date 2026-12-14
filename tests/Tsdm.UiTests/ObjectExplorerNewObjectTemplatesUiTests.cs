using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Avalonia.Controls;
using Dock.Model.Controls;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

public class ObjectExplorerNewObjectTemplatesUiTests
{
    [AvaloniaFact]
    public async Task O18_NewObjectTemplatesOpenConnectedUnmodifiedEditorsOnSelectedNodesDatabase()
    {
        var session = new TemplateFakeSession();
        var window = CreateWindow(session);
        window.Show();
        try
        {
            var (explorerView, _, databases) = await ConnectAndExpandDatabasesAsync(window, session);
            var sales = Assert.Single(databases.Children, c => c.DatabaseName == "Sales");
            var reporting = Assert.Single(databases.Children, c => c.DatabaseName == "Reporting");
            await window.Explorer.ExpandNodeAsync(sales);
            await window.Explorer.ExpandNodeAsync(reporting);
            Update(window);

            var synonyms = Assert.Single(sales.Children, c => c.FolderKind == ObjectExplorerFolderKind.Synonyms);
            var programmability = Assert.Single(sales.Children, c => c.FolderKind == ObjectExplorerFolderKind.Programmability);
            await window.Explorer.ExpandNodeAsync(programmability);
            var dbTriggers = Assert.Single(programmability.Children, c => c.FolderKind == ObjectExplorerFolderKind.DatabaseTriggers);
            var sequences = Assert.Single(programmability.Children, c => c.FolderKind == ObjectExplorerFolderKind.Sequences);
            var types = Assert.Single(programmability.Children, c => c.FolderKind == ObjectExplorerFolderKind.Types);
            await window.Explorer.ExpandNodeAsync(types);
            var uddts = Assert.Single(types.Children, c => c.FolderKind == ObjectExplorerFolderKind.UserDefinedDataTypes);
            var udtts = Assert.Single(types.Children, c => c.FolderKind == ObjectExplorerFolderKind.UserDefinedTableTypes);
            var reportingViews = Assert.Single(reporting.Children, c => c.FolderKind == ObjectExplorerFolderKind.Views);
            Update(window);

            // 1. Synonyms folder -> New Synonym... opens connected to Sales, unsaved, unmodified.
            var (synonymDoc, synonymView) = await ExecuteTemplateFromContextMenuAsync(
                window, explorerView, synonyms, "ObjectExplorerNewSynonym", "New Synonym...");
            Assert.Equal("Sales", session.OpenedQueryDatabases[^1]);
            Assert.False(synonymDoc.IsModified);
            Assert.DoesNotContain("*", synonymDoc.Title ?? string.Empty, StringComparison.Ordinal);
            Assert.StartsWith("USE [Sales]\nGO\n", synonymView.Editor.Text, StringComparison.Ordinal);
            Assert.Contains("CREATE SYNONYM [dbo].[SynonymName]", synonymView.Editor.Text, StringComparison.Ordinal);

            // 2. Database Triggers folder -> New Database Trigger... opens connected to Sales.
            var (dbTriggerDoc, dbTriggerView) = await ExecuteTemplateFromContextMenuAsync(
                window, explorerView, dbTriggers, "ObjectExplorerNewDatabaseTrigger", "New Database Trigger...");
            Assert.Equal("Sales", session.OpenedQueryDatabases[^1]);
            Assert.False(dbTriggerDoc.IsModified);
            Assert.Contains("ON DATABASE", dbTriggerView.Editor.Text, StringComparison.Ordinal);

            // 3. Sequences folder -> New Sequence... opens connected to Sales.
            var (sequenceDoc, sequenceView) = await ExecuteTemplateFromContextMenuAsync(
                window, explorerView, sequences, "ObjectExplorerNewSequence", "New Sequence...");
            Assert.Equal("Sales", session.OpenedQueryDatabases[^1]);
            Assert.False(sequenceDoc.IsModified);
            Assert.Contains("CREATE SEQUENCE [dbo].[SequenceName]", sequenceView.Editor.Text, StringComparison.Ordinal);

            // 4. User-Defined Data Types & Table Types folders -> connected to Sales.
            var (_, uddtView) = await ExecuteTemplateFromContextMenuAsync(
                window, explorerView, uddts, "ObjectExplorerNewUserDefinedDataType", "New User-Defined Data Type...");
            Assert.Contains("CREATE TYPE [dbo].[UserDefinedDataTypeName]", uddtView.Editor.Text, StringComparison.Ordinal);

            var (_, udttView) = await ExecuteTemplateFromContextMenuAsync(
                window, explorerView, udtts, "ObjectExplorerNewUserDefinedTableType", "New User-Defined Table Type...");
            Assert.Contains("CREATE TYPE [dbo].[UserDefinedTableTypeName] AS TABLE", udttView.Editor.Text, StringComparison.Ordinal);

            // 5. Views folder under Reporting -> opens connected specifically to Reporting (not Sales).
            var (viewDoc, viewEditorView) = await ExecuteTemplateFromContextMenuAsync(
                window, explorerView, reportingViews, "ObjectExplorerNewView", "New View...");
            Assert.Equal("Reporting", session.OpenedQueryDatabases[^1]);
            Assert.False(viewDoc.IsModified);
            Assert.StartsWith("USE [Reporting]\nGO\n", viewEditorView.Editor.Text, StringComparison.Ordinal);
            Assert.Contains("CREATE VIEW [dbo].[ViewName]", viewEditorView.Editor.Text, StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task O18_ServerRoleTemplateConnectsToDefaultDatabaseWithoutUseBatch()
    {
        var session = new TemplateFakeSession();
        var window = CreateWindow(session);
        window.Show();
        try
        {
            var (explorerView, serverRoot, _) = await ConnectAndExpandDatabasesAsync(window, session);
            var security = Assert.Single(serverRoot.Children, c => c.FolderKind == ObjectExplorerFolderKind.Security);
            await window.Explorer.ExpandNodeAsync(security);
            var serverRoles = Assert.Single(security.Children, c => c.FolderKind == ObjectExplorerFolderKind.ServerRoles);
            Update(window);

            var (doc, view) = await ExecuteTemplateFromContextMenuAsync(
                window, explorerView, serverRoles, "ObjectExplorerNewServerRole", "New Server Role...");

            Assert.Equal("master", session.OpenedQueryDatabases[^1]);
            Assert.False(doc.IsModified);
            Assert.DoesNotContain("USE [", view.Editor.Text, StringComparison.Ordinal);
            Assert.Contains("CREATE SERVER ROLE [ServerRoleName];", view.Editor.Text, StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task O18_NewObjectTemplateHonorsScriptingOptionsAndBatchSeparator()
    {
        var dir = Directory.CreateTempSubdirectory();
        var settings = new SettingsStore(new AppPaths(dir.FullName, dir.FullName, dir.FullName, dir.FullName), _ => { });
        settings.Set(ScriptingSettings.SettingFor("scriptUseDatabase"), false);
        settings.Set(SettingsStore.QueryExecutionBatchSeparator, "RUN");

        var session = new TemplateFakeSession();
        var window = new MainWindow(settings: settings)
        {
            Width = 1120,
            Height = 720,
            OpenExplorerSession = (_, _, _, _) => Task.FromResult<IServerSession>(session)
        };
        window.Show();
        try
        {
            var (explorerView, _, databases) = await ConnectAndExpandDatabasesAsync(window, session);
            var sales = Assert.Single(databases.Children, c => c.DatabaseName == "Sales");
            await window.Explorer.ExpandNodeAsync(sales);
            var programmability = Assert.Single(sales.Children, c => c.FolderKind == ObjectExplorerFolderKind.Programmability);
            await window.Explorer.ExpandNodeAsync(programmability);
            var procs = Assert.Single(programmability.Children, c => c.FolderKind == ObjectExplorerFolderKind.StoredProcedures);
            Update(window);

            window.Explorer.SelectedNode = procs;
            Update(window);
            var controls = explorerView.BuildNodeContextMenuItems(procs);
            var newMenu = Assert.Single(controls.OfType<MenuItem>(), m => m.Name == "ObjectExplorerNew");
            var spItem = Assert.Single(newMenu.Items.OfType<MenuItem>(), m => m.Name == "ObjectExplorerNewStoredProcedureSubitem");
            Assert.True(spItem.Command!.CanExecute(null));
            spItem.Command.Execute(null);
            await WaitUntilAsync(window, () => GetOpenQueryDocuments(window).Length == 1);

            var doc = Assert.Single(GetOpenQueryDocuments(window));
            var view = Assert.IsType<QueryDocumentView>(doc.Content);
            Assert.Equal("Sales", session.OpenedQueryDatabases[^1]);
            Assert.DoesNotContain("USE [Sales]", view.Editor.Text, StringComparison.Ordinal);
            Assert.Contains("\nRUN\n", view.Editor.Text, StringComparison.Ordinal);
            Assert.Contains("CREATE PROCEDURE [dbo].[ProcedureName]", view.Editor.Text, StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
            dir.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task O18_ConnectionFailureShowsErrorDialogAndOpensNoEditor()
    {
        var session = new TemplateFakeSession { FailOpenQuery = true };
        var window = CreateWindow(session);
        window.Show();
        try
        {
            var (explorerView, _, databases) = await ConnectAndExpandDatabasesAsync(window, session);
            var sales = Assert.Single(databases.Children, c => c.DatabaseName == "Sales");
            await window.Explorer.ExpandNodeAsync(sales);
            var views = Assert.Single(sales.Children, c => c.FolderKind == ObjectExplorerFolderKind.Views);
            Update(window);

            window.Explorer.SelectedNode = views;
            Update(window);
            var controls = explorerView.BuildNodeContextMenuItems(views);
            var newView = Assert.Single(controls.OfType<MenuItem>(), m => m.Name == "ObjectExplorerNewView");
            Assert.True(newView.Command!.CanExecute(null));
            newView.Command.Execute(null);

            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<ErrorDialog>().Any());
            var dialog = Assert.Single(window.OwnedWindows.OfType<ErrorDialog>());
            Assert.Empty(GetOpenQueryDocuments(window));
            dialog.Close();
            Update(window);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task O18_CaptureNewObjectTemplateScreenshotsWhenRequested()
    {
        var outputDir = Environment.GetEnvironmentVariable("TSDM_CAPTURE_O18_DIR");
        if (string.IsNullOrWhiteSpace(outputDir))
            return;

        Directory.CreateDirectory(outputDir);
        await CaptureThemeAsync(ThemeVariant.Light, Path.Combine(outputDir, "O-18-light.png"));
        await CaptureThemeAsync(ThemeVariant.Dark, Path.Combine(outputDir, "O-18-dark.png"));

        static async Task CaptureThemeAsync(ThemeVariant theme, string outputPath)
        {
            var session = new TemplateFakeSession();
            var window = new MainWindow
            {
                Width = 1120,
                Height = 700,
                RequestedThemeVariant = theme
            };
            window.Show();
            try
            {
                var (explorerView, _, databases) = await ConnectAndExpandDatabasesAsync(window, session);
                var sales = Assert.Single(databases.Children, c => c.DatabaseName == "Sales");
                await window.Explorer.ExpandNodeAsync(sales);
                var programmability = Assert.Single(sales.Children, c => c.FolderKind == ObjectExplorerFolderKind.Programmability);
                await window.Explorer.ExpandNodeAsync(programmability);
                var sequences = Assert.Single(programmability.Children, c => c.FolderKind == ObjectExplorerFolderKind.Sequences);
                Update(window);

                await ExecuteTemplateFromContextMenuAsync(
                    window, explorerView, sequences, "ObjectExplorerNewSequence", "New Sequence...");
                Update(window);

                var seqItem = Assert.Single(
                    explorerView.Tree.GetVisualDescendants().OfType<TreeViewItem>(),
                    item => ReferenceEquals(item.DataContext, sequences));
                explorerView.ShowContextMenuForNode(sequences, seqItem);
                Update(window);

                using var bitmap = new RenderTargetBitmap(new PixelSize(1120, 700), new Vector(96, 96));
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

    private static async Task<(Document Doc, QueryDocumentView View)> ExecuteTemplateFromContextMenuAsync(
        MainWindow window,
        ObjectExplorerView explorerView,
        ObjectExplorerNode node,
        string menuItemName,
        string expectedHeader)
    {
        var previous = GetOpenQueryDocuments(window).ToHashSet();
        window.Explorer.SelectedNode = node;
        Update(window);

        var controls = explorerView.BuildNodeContextMenuItems(node);
        var item = Assert.Single(controls.OfType<MenuItem>(), m => m.Name == menuItemName);
        Assert.Equal(expectedHeader, item.Header?.ToString());
        Assert.NotNull(item.Command);
        Assert.True(item.Command!.CanExecute(null));
        item.Command.Execute(null);

        await WaitUntilAsync(window, () => GetOpenQueryDocuments(window).Length == previous.Count + 1);
        var doc = Assert.Single(GetOpenQueryDocuments(window), candidate => !previous.Contains(candidate));
        return (doc, Assert.IsType<QueryDocumentView>(doc.Content));
    }

    private static Document[] GetOpenQueryDocuments(MainWindow window)
    {
        var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
        var factory = Assert.IsType<ShellDockFactory>(host.Factory);
        return factory.GetOpenDocuments(Assert.IsAssignableFrom<IRootDock>(host.Layout))
            .Where(doc => doc.GetValue(QueryDocument.StateProperty) != null)
            .ToArray();
    }

    private static MainWindow CreateWindow(TemplateFakeSession session) =>
        new()
        {
            Width = 1120,
            Height = 720,
            OpenExplorerSession = (_, _, _, _) => Task.FromResult<IServerSession>(session)
        };

    private static async Task<(ObjectExplorerView View, ObjectExplorerNode Server, ObjectExplorerNode Databases)>
        ConnectAndExpandDatabasesAsync(MainWindow window, TemplateFakeSession session)
    {
        Update(window);
        var (serverRoot, _) = window.Explorer.ConnectServer(session);
        var databasesFolder = Assert.Single(serverRoot.Children, c => c.FolderKind == ObjectExplorerFolderKind.Databases);
        await window.Explorer.ExpandNodeAsync(databasesFolder);
        Update(window);

        var explorerView = Assert.Single(window.GetVisualDescendants().OfType<ObjectExplorerView>());
        return (explorerView, serverRoot, databasesFolder);
    }

    private static void Update(TopLevel window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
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

    private sealed class TemplateFakeSession : IServerSession
    {
        private static readonly DatabaseCatalogEntry[] Catalog =
        [
            new("master", 1, "ONLINE", false, "MULTI_USER"),
            new("Sales", 5, "ONLINE", false, "MULTI_USER"),
            new("Reporting", 6, "ONLINE", false, "MULTI_USER")
        ];

        public bool FailOpenQuery { get; init; }
        public List<string> OpenedQueryDatabases { get; } = [];
        public ConnectionProfile Profile { get; } = new("srv01", "sa");
        public ServerFacts Facts { get; } = new("srv01", "16.0.4135", "sa", Database: "master", Spid: 51);

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) => Task.FromResult(Facts);

        public Task LoadChildrenAsync(
            ObjectExplorerNode node,
            Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default)
        {
            var db = node.DatabaseName;
            IReadOnlyList<ObjectExplorerNodeDescriptor> children = node.FolderKind switch
            {
                ObjectExplorerFolderKind.Databases => ObjectExplorerDatabases.CreateDatabasesFolderChildren(Catalog),
                ObjectExplorerFolderKind.Database when !string.IsNullOrEmpty(db) => ObjectExplorerDatabases.CreateDatabaseChildFolders(db),
                ObjectExplorerFolderKind.Programmability when !string.IsNullOrEmpty(db) => ObjectExplorerProgrammability.CreateProgrammabilityChildFolders(db),
                ObjectExplorerFolderKind.Types when !string.IsNullOrEmpty(db) => ObjectExplorerProgrammability.CreateTypesChildFolders(db),
                ObjectExplorerFolderKind.Security => ObjectExplorerServerSecurity.CreateSecurityChildFolders(),
                _ => []
            };
            foreach (var child in children)
                onChild(child);
            return Task.CompletedTask;
        }

        public Task<IQuerySession> OpenQuerySessionAsync(CancellationToken cancellationToken = default) =>
            OpenQuerySessionAsync("master", cancellationToken);

        public Task<IQuerySession> OpenQuerySessionAsync(string databaseName, CancellationToken cancellationToken = default)
        {
            if (FailOpenQuery)
                throw new InvalidOperationException("Simulated connection error.");

            OpenedQueryDatabases.Add(databaseName);
            return Task.FromResult<IQuerySession>(new TemplateFakeQuerySession(Profile.Server, Profile.Login, databaseName));
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class TemplateFakeQuerySession(string server, string login, string database) : IQuerySession
    {
        public string Server { get; } = server;
        public string Login { get; } = login;
        public string Database { get; } = database;
        public int Spid => 51;
        public ConnectionProfile? Profile => new(Server, Login) { Database = Database };

        public Task<BatchResult> ExecuteAsync(string sql, Action<BatchEvent> receive, CancellationToken cancellationToken = default) =>
            Task.FromResult(new BatchResult(BatchOutcome.Succeeded, CanReuseConnection: true));

        public Task<IQuerySession> OpenSiblingAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IQuerySession>(new TemplateFakeQuerySession(Server, Login, Database));

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
