using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Model.Avalonia.Controls;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Tsdm.Scripting;
using Xunit;

namespace Tsdm.UiTests;

public class ObjectExplorerScriptAsTests
{
    private const string SampleCreateTableSql = """
        USE [Sales]
        GO
        CREATE TABLE [dbo].[Customer](
            [CustomerId] [int] IDENTITY(1,1) NOT NULL,
            [Name] [nvarchar](100) NOT NULL
        ) ON [PRIMARY]
        GO
        """;

    [AvaloniaFact]
    public async Task OE006_1_TableScriptAsMenuListsTenRowsWithSeparatorsAndDisabledInapplicableItems()
    {
        var (window, explorerView, tableNode, _) = await CreateWindowWithTableAsync();
        try
        {
            var items = explorerView.BuildNodeContextMenuItems(tableNode);
            var scriptMenu = Assert.Single(items.OfType<MenuItem>(), item => item.Name == "ObjectExplorerScriptAs");

            Assert.Equal("Script Table as", scriptMenu.Header);
            Assert.True(scriptMenu.IsEnabled);

            var children = scriptMenu.Items.Cast<Control>().ToArray();
            Assert.Equal(12, children.Length); // 10 action rows + 2 separators
            Assert.IsType<Separator>(children[5]);
            Assert.IsType<Separator>(children[10]);

            var actions = children.OfType<MenuItem>().ToArray();
            Assert.Equal(
                [
                    ("CREATE To", true),
                    ("ALTER To", false),
                    ("CREATE OR ALTER To", false),
                    ("DROP To", true),
                    ("DROP And CREATE To", true),
                    ("SELECT To", true),
                    ("INSERT To", true),
                    ("UPDATE To", true),
                    ("DELETE To", true),
                    ("EXECUTE To", false)
                ],
                actions.Select(a => (a.Header?.ToString(), a.IsEnabled)).ToArray());

            // Disabled actions have no target submenus.
            Assert.Empty(actions[1].Items);
            Assert.Empty(actions[2].Items);
            Assert.Empty(actions[9].Items);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE006_2_EachEnabledEntryOffersNewQueryEditorWindowFileAndClipboardWithIcons()
    {
        var (window, explorerView, tableNode, _) = await CreateWindowWithTableAsync();
        try
        {
            var items = explorerView.BuildNodeContextMenuItems(tableNode);
            var scriptMenu = Assert.Single(items.OfType<MenuItem>(), item => item.Name == "ObjectExplorerScriptAs");
            var enabledActions = scriptMenu.Items.OfType<MenuItem>().Where(item => item.IsEnabled).ToArray();

            Assert.Equal(7, enabledActions.Length);
            foreach (var action in enabledActions)
            {
                var targetControls = action.Items.Cast<Control>().ToArray();
                Assert.Equal(4, targetControls.Length);
                Assert.IsType<Separator>(targetControls[1]);

                var targets = targetControls.OfType<MenuItem>().ToArray();
                Assert.Equal(
                    ["New Query Editor Window", "File ...", "Clipboard"],
                    targets.Select(t => t.Header?.ToString() ?? string.Empty).ToArray());
                Assert.All(targets, t => Assert.IsType<PathIcon>(t.Icon));
            }
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE006_6_NewQueryEditorWindowOpensConnectedUnsavedUnmodifiedEditorInObjectDatabase()
    {
        var (window, explorerView, tableNode, session) = await CreateWindowWithTableAsync();
        try
        {
            ScriptAsRequest? capturedRequest = null;
            ScriptAsAction? capturedAction = null;
            window.GenerateObjectScript = (_, request, action, _, _) =>
            {
                capturedRequest = request;
                capturedAction = action;
                return Task.FromResult(SampleCreateTableSql);
            };

            var target = FindTargetItem(explorerView, tableNode, ScriptAsAction.Create, ScriptAsTarget.NewQueryEditorWindow);
            target.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await IdleAsync();

            Assert.Equal(ScriptAsAction.Create, capturedAction);
            Assert.Equal("Sales", capturedRequest?.DatabaseName);
            Assert.Equal("dbo", capturedRequest?.SchemaName);
            Assert.Equal("Customer", capturedRequest?.ObjectName);
            Assert.Contains("Sales", session.OpenedDatabases);

            var dock = FindDock(window);
            var doc = Assert.IsType<Document>(dock.ActiveDockable);
            Assert.False(doc.IsModified);
            var view = Assert.IsType<QueryDocumentView>(doc.Content);
            Assert.Equal(SampleCreateTableSql, view.Editor.Text);
            Assert.Equal("Ready", window.StatusText);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE006_10_ClipboardTargetCopiesScriptAndOpensNoWindow()
    {
        var (window, explorerView, tableNode, _) = await CreateWindowWithTableAsync();
        try
        {
            string? copied = null;
            window.GenerateObjectScript = (_, _, _, _, _) => Task.FromResult(SampleCreateTableSql);
            window.CopyToClipboard = text =>
            {
                copied = text;
                return Task.CompletedTask;
            };

            var dock = FindDock(window);
            var initialDocCount = dock.VisibleDockables?.OfType<Document>().Count() ?? 0;

            var target = FindTargetItem(explorerView, tableNode, ScriptAsAction.Select, ScriptAsTarget.Clipboard);
            target.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await IdleAsync();

            Assert.Equal(SampleCreateTableSql, copied);
            Assert.Equal(initialDocCount, dock.VisibleDockables?.OfType<Document>().Count() ?? 0);
            Assert.Equal("Script copied to clipboard", window.StatusText);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE006_11_FileTargetWritesUtf8BomSqlFileWithSameContent()
    {
        var tempDir = Directory.CreateTempSubdirectory("tsdm-oe006-file-");
        var targetPath = Path.Combine(tempDir.FullName, "dbo.Customer.Table.sql");
        File.WriteAllBytes(targetPath, []);
        var (window, explorerView, tableNode, _) = await CreateWindowWithTableAsync();
        try
        {
            FilePickerSaveOptions? capturedOptions = null;
            window.GenerateObjectScript = (_, _, _, _, _) => Task.FromResult(SampleCreateTableSql);
            window.PickSaveFile = async options =>
            {
                capturedOptions = options;
                return await window.StorageProvider.TryGetFileFromPathAsync(targetPath);
            };

            var dock = FindDock(window);
            var initialDocCount = dock.VisibleDockables?.OfType<Document>().Count() ?? 0;

            var target = FindTargetItem(explorerView, tableNode, ScriptAsAction.Create, ScriptAsTarget.File);
            target.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            var expected = SampleCreateTableSql.ReplaceLineEndings("\n");
            var bytes = await WaitForFileBytesAsync(window, targetPath, 3 + Encoding.UTF8.GetByteCount(expected));

            Assert.NotNull(capturedOptions);
            Assert.Equal("dbo.Customer.Table.sql", capturedOptions.SuggestedFileName);
            Assert.Equal("sql", capturedOptions.DefaultExtension);
            Assert.Equal(initialDocCount, dock.VisibleDockables?.OfType<Document>().Count() ?? 0);

            Assert.True(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF);
            var written = Encoding.UTF8.GetString(bytes[3..]);
            Assert.Equal(expected, written);
        }
        finally
        {
            window.Close();
            tempDir.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task OE006_AllThreeDestinationsPreserveIdenticalGeneratedSql()
    {
        var tempDir = Directory.CreateTempSubdirectory("tsdm-oe006-same-");
        var targetPath = Path.Combine(tempDir.FullName, "preserved.sql");
        File.WriteAllBytes(targetPath, []);
        var (window, explorerView, tableNode, _) = await CreateWindowWithTableAsync();
        try
        {
            var generated = "USE [Sales]\nGO\nSELECT [CustomerId]\n  FROM [dbo].[Customer]\nGO";
            string? clipboardSql = null;
            window.GenerateObjectScript = (_, _, _, _, _) => Task.FromResult(generated);
            window.CopyToClipboard = text =>
            {
                clipboardSql = text;
                return Task.CompletedTask;
            };
            window.PickSaveFile = async _ => await window.StorageProvider.TryGetFileFromPathAsync(targetPath);

            FindTargetItem(explorerView, tableNode, ScriptAsAction.Select, ScriptAsTarget.NewQueryEditorWindow)
                .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await IdleAsync();

            FindTargetItem(explorerView, tableNode, ScriptAsAction.Select, ScriptAsTarget.Clipboard)
                .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await IdleAsync();

            FindTargetItem(explorerView, tableNode, ScriptAsAction.Select, ScriptAsTarget.File)
                .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            var fileBytes = await WaitForFileBytesAsync(window, targetPath, 3 + Encoding.UTF8.GetByteCount(generated));

            var dock = FindDock(window);
            var editorSql = Assert.IsType<QueryDocumentView>(Assert.IsType<Document>(dock.ActiveDockable).Content).Editor.Text;
            var fileSql = Encoding.UTF8.GetString(fileBytes[3..]);

            Assert.Equal(generated, editorSql);
            Assert.Equal(generated, clipboardSql);
            Assert.Equal(generated, fileSql);
        }
        finally
        {
            window.Close();
            tempDir.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task OE006_7_ScriptingErrorShowsErrorDialogAndOpensNothing()
    {
        var (window, explorerView, tableNode, _) = await CreateWindowWithTableAsync();
        try
        {
            string? copied = null;
            window.GenerateObjectScript = (_, _, _, _, _) =>
                Task.FromException<string>(SmoScriptingException.Encrypted(SmoObjectFamily.StoredProcedure, "dbo.SecretProc"));
            window.CopyToClipboard = text =>
            {
                copied = text;
                return Task.CompletedTask;
            };

            var dock = FindDock(window);
            var initialDocCount = dock.VisibleDockables?.OfType<Document>().Count() ?? 0;

            var target = FindTargetItem(explorerView, tableNode, ScriptAsAction.Create, ScriptAsTarget.NewQueryEditorWindow);
            target.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await IdleAsync();

            var errorDialog = Assert.Single(window.OwnedWindows.OfType<ErrorDialog>());
            var texts = errorDialog.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToArray();
            Assert.Contains(texts, t => t?.Contains("Script failed for Stored Procedure 'dbo.SecretProc'.", StringComparison.Ordinal) == true);
            Assert.Contains(texts, t => t?.Contains("The text is encrypted.", StringComparison.Ordinal) == true);
            errorDialog.Close();
            await IdleAsync();

            Assert.Null(copied);
            Assert.Equal(initialDocCount, dock.VisibleDockables?.OfType<Document>().Count() ?? 0);
            Assert.Equal("Ready", window.StatusText);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE006_RendersScriptAsOutputInLightAndDarkThemes()
    {
        var captureDir = Environment.GetEnvironmentVariable("TSDM_O33_CAPTURE_DIR");
        foreach (var (variant, fileName) in new[]
                 {
                     (ThemeVariant.Light, "O-33-light.png"),
                     (ThemeVariant.Dark, "O-33-dark.png")
                 })
        {
            var (window, explorerView, tableNode, _) = await CreateWindowWithTableAsync(variant);
            try
            {
                window.GenerateObjectScript = (_, _, _, _, _) => Task.FromResult(SampleCreateTableSql);
                var target = FindTargetItem(explorerView, tableNode, ScriptAsAction.Create, ScriptAsTarget.NewQueryEditorWindow);
                target.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                await IdleAsync();
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                using var bitmap = new RenderTargetBitmap(new PixelSize(1120, 720), new Vector(96, 96));
                bitmap.Render(window);
                Assert.Equal(1120, bitmap.PixelSize.Width);
                Assert.Equal(720, bitmap.PixelSize.Height);

                if (!string.IsNullOrWhiteSpace(captureDir))
                {
                    Directory.CreateDirectory(captureDir);
                    bitmap.Save(Path.Combine(captureDir, fileName), new PngBitmapEncoderOptions());
                }
            }
            finally
            {
                window.Close();
            }
        }
    }

    private static MenuItem FindTargetItem(
        ObjectExplorerView explorerView,
        ObjectExplorerNode node,
        ScriptAsAction action,
        ScriptAsTarget target)
    {
        var items = explorerView.BuildNodeContextMenuItems(node);
        var scriptMenu = Assert.Single(items.OfType<MenuItem>(), item => item.Name == "ObjectExplorerScriptAs");
        var actionItem = Assert.Single(scriptMenu.Items.OfType<MenuItem>(), item => item.Name == $"ScriptAs_{action}");
        return Assert.Single(actionItem.Items.OfType<MenuItem>(), item => item.Name == $"ScriptAs_{action}_{target}");
    }

    private static async Task<(MainWindow Window, ObjectExplorerView View, ObjectExplorerNode TableNode, ScriptFakeServerSession Session)>
        CreateWindowWithTableAsync(ThemeVariant? themeVariant = null)
    {
        var profile = new ConnectionProfile("srv01", "sa") { Database = "master" };
        var session = new ScriptFakeServerSession(profile);
        var window = new MainWindow
        {
            Width = 1120,
            Height = 720,
            RequestedThemeVariant = themeVariant ?? ThemeVariant.Default
        };
        window.Show();
        await IdleAsync();

        var (root, _) = window.Explorer.ConnectServer(session);
        var databasesFolder = Assert.Single(root.Children, c => c.FolderKind == ObjectExplorerFolderKind.Databases);
        await window.Explorer.ExpandNodeAsync(databasesFolder);
        await IdleAsync();

        var salesDb = Assert.Single(databasesFolder.Children, c => c.DatabaseName == "Sales");
        await window.Explorer.ExpandNodeAsync(salesDb);
        await IdleAsync();

        var tablesFolder = Assert.Single(salesDb.Children, c => c.FolderKind == ObjectExplorerFolderKind.Tables);
        await window.Explorer.ExpandNodeAsync(tablesFolder);
        await IdleAsync();

        var tableNode = Assert.Single(tablesFolder.Children, c => c.FolderKind == ObjectExplorerFolderKind.Table && c.ObjectName == "Customer");
        window.Explorer.SelectedNode = tableNode;
        await IdleAsync();

        var explorerView = Assert.Single(window.GetVisualDescendants().OfType<ObjectExplorerView>());
        return (window, explorerView, tableNode, session);
    }

    private static DocumentDock FindDock(MainWindow window) =>
        Assert.Single(window.GetVisualDescendants().OfType<Dock.Avalonia.Controls.DockControl>())
            .Layout is Dock.Model.Core.IDock root
            ? FindDocumentDock(root)!
            : throw new InvalidOperationException("No dock layout.");

    private static DocumentDock? FindDocumentDock(Dock.Model.Core.IDock dock)
    {
        if (dock is DocumentDock documentDock && documentDock.Id == "documents")
            return documentDock;
        if (dock.VisibleDockables == null)
            return null;
        foreach (var child in dock.VisibleDockables)
        {
            if (child is Dock.Model.Core.IDock childDock && FindDocumentDock(childDock) is { } found)
                return found;
        }
        return null;
    }

    private static async Task IdleAsync()
    {
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Loaded);
    }

    private static async Task<byte[]> WaitForFileBytesAsync(MainWindow window, string path, int minBytes)
    {
        byte[] bytes = [];
        for (var i = 0; i < 200; i++)
        {
            await IdleAsync();
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            try
            {
                bytes = await File.ReadAllBytesAsync(path);
                if (bytes.Length >= minBytes)
                    return bytes;
            }
            catch (IOException)
            {
                // File stream may still be open for writing.
            }

            await Task.Delay(10);
        }

        return bytes;
    }

    private sealed class ScriptFakeServerSession(ConnectionProfile profile) : IServerSession
    {
        public ConnectionProfile Profile { get; } = profile;

        public ServerFacts Facts { get; } = new(profile.Server, "16.0.4135", profile.Login, profile.Database);

        public List<string> OpenedDatabases { get; } = [];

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
                        HasLazyChildren: true, DatabaseName: "Sales", ObjectName: "Sales"));
                    break;
                case ObjectExplorerFolderKind.Database:
                    onChild(new ObjectExplorerNodeDescriptor(
                        "Folder:Tables", "Tables", ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.Tables,
                        HasLazyChildren: true, SupportsFiltering: true, DatabaseName: node.DatabaseName));
                    break;
                case ObjectExplorerFolderKind.Tables:
                    onChild(new ObjectExplorerNodeDescriptor(
                        "Table:dbo.Customer", "dbo.Customer", ObjectExplorerNodeKind.Table, ObjectExplorerFolderKind.Table,
                        HasLazyChildren: false, DatabaseName: node.DatabaseName, SchemaName: "dbo", ObjectName: "Customer"));
                    break;
            }
            return Task.CompletedTask;
        }

        public Task<IQuerySession> OpenQuerySessionAsync(CancellationToken cancellationToken = default) =>
            OpenQuerySessionAsync(Profile.Database, cancellationToken);

        public Task<IQuerySession> OpenQuerySessionAsync(string database, CancellationToken cancellationToken = default)
        {
            OpenedDatabases.Add(database);
            return Task.FromResult<IQuerySession>(new ScriptFakeQuerySession(Profile.Server, Profile.Login, database));
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class ScriptFakeQuerySession(string server, string login, string database) : IQuerySession
    {
        public string Server { get; } = server;
        public string Login { get; } = login;
        public string Database { get; } = database;
        public int Spid => 55;
        public ConnectionProfile? Profile => new(Server, Login) { Database = Database };

        public Task<BatchResult> ExecuteAsync(string sql, Action<BatchEvent> receive, CancellationToken cancellationToken = default) =>
            Task.FromResult(new BatchResult(BatchOutcome.Succeeded, CanReuseConnection: true));

        public Task<IQuerySession> OpenSiblingAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IQuerySession>(new ScriptFakeQuerySession(Server, Login, Database));

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
