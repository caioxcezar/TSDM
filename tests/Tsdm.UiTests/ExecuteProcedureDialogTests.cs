using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Model.Avalonia.Controls;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

public class ExecuteProcedureDialogTests
{
    private static readonly ExecuteProcedureParameter[] Parameters =
    [
        new("@CustomerId", "int", "int", IsOutput: false),
        new("@From", "datetime", "datetime", IsOutput: false, HasDefault: true),
        new("@Count", "int", "int", IsOutput: true),
        new("@Note", "nvarchar(50)", "nvarchar", IsOutput: false)
    ];

    [AvaloniaFact]
    public async Task O22_ExecuteStoredProcedureShowsParameterGridThenOpensEditorAndRunsExecBatch()
    {
        var server = new ProcedureFakeServerSession(Parameters);
        var window = new MainWindow { OpenDisconnectedNewQuery = false, Width = 960, Height = 640 };
        window.Show();
        try
        {
            var procedure = await SelectProcedureAsync(window, server);
            var explorerView = window.GetVisualDescendants().OfType<ObjectExplorerView>().Single();
            var execute = Assert.Single(
                explorerView.BuildNodeContextMenuItems(procedure).OfType<MenuItem>(),
                item => item.Name == "ObjectExplorerExecuteStoredProcedure");
            Assert.Equal("Execute Stored Procedure...", execute.Header);
            Assert.True(execute.Command!.CanExecute(null));

            execute.Command.Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<ExecuteProcedureDialog>().Any());
            var dialog = Assert.Single(window.OwnedWindows.OfType<ExecuteProcedureDialog>());
            Assert.Equal("Execute Procedure - dbo.GetCustomerOrders", dialog.Title);
            Assert.Same(procedure, server.ParameterRequests.Single());

            var grid = dialog.GetVisualDescendants().OfType<Grid>().Single(g => g.Name == "ExecuteProcedureParameters");
            string[] Row(int row) => grid.Children.Where(c => Grid.GetRow(c) == row).OrderBy(Grid.GetColumn)
                .Select(c => c is TextBlock text ? text.Text ?? string.Empty : c.GetType().Name).ToArray();
            Assert.Equal(["Parameter", "Data Type", "Output Parameter", "Pass Null Value", "Value"], Row(0));
            Assert.Equal(["@CustomerId", "int", "No", "CheckBox", "TextBox"], Row(1));
            Assert.Equal(["@Count", "int", "Yes", "CheckBox", "TextBox"], Row(3));
            Assert.Equal(["@Note", "nvarchar(50)", "No", "CheckBox", "TextBox"], Row(4));

            TextBox Value(string name) => dialog.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "Value_" + name);
            CheckBox PassNull(string name) => dialog.GetVisualDescendants().OfType<CheckBox>().Single(c => c.Name == "PassNull_" + name);
            Assert.Equal("Value for @CustomerId", Avalonia.Automation.AutomationProperties.GetName(Value("@CustomerId")));
            Assert.Equal("Pass null value for @Note", Avalonia.Automation.AutomationProperties.GetName(PassNull("@Note")));

            Value("@CustomerId").Text = "42";
            Value("@Note").Text = "VIP";
            PassNull("@Note").IsChecked = true;
            Update(window);
            Assert.False(Value("@Note").IsEnabled);
            Value("@Count").Text = "3";

            dialog.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "Ok")
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await WaitUntilAsync(window, () => server.OpenedSessions.Count == 1 && server.OpenedSessions[0].Executed.IsCompleted);

            Assert.Equal(["Sales"], server.OpenedDatabases);
            var tab = Assert.IsType<Document>(FindDock(window).ActiveDockable);
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            var text = view.Editor.Text.Replace("\r\n", "\n", StringComparison.Ordinal);
            Assert.Equal(
                ExecuteProcedureScript.Build(
                    "Sales", "dbo", "GetCustomerOrders",
                    [
                        new(Parameters[0]) { Value = "42" },
                        new(Parameters[1]),
                        new(Parameters[2]) { Value = "3" },
                        new(Parameters[3]) { Value = "VIP", PassNull = true }
                    ]).Replace("\r\n", "\n", StringComparison.Ordinal),
                text);
            Assert.Contains("EXEC @return_value = [dbo].[GetCustomerOrders]\n        @CustomerId = 42,\n        @Count = @Count OUTPUT,\n        @Note = NULL\n",
                text, StringComparison.Ordinal);
            await WaitUntilAsync(window, () => server.OpenedSessions[0].Batches.Count == 2);
            Assert.Equal("USE [Sales]", server.OpenedSessions[0].Batches[0].Trim());
            Assert.StartsWith("DECLARE @return_value int,", server.OpenedSessions[0].Batches[1].TrimStart(), StringComparison.Ordinal);
            Assert.False(tab.IsModified);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task O22_CancelDoesNotOpenAnEditor()
    {
        var server = new ProcedureFakeServerSession(Parameters);
        var window = new MainWindow { OpenDisconnectedNewQuery = false, Width = 960, Height = 640 };
        window.Show();
        try
        {
            await SelectProcedureAsync(window, server);
            window.Commands["ExecuteStoredProcedure"].Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<ExecuteProcedureDialog>().Any());
            var dialog = Assert.Single(window.OwnedWindows.OfType<ExecuteProcedureDialog>());
            dialog.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "Cancel")
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await WaitUntilAsync(window, () => window.OwnedWindows.Count == 0);
            Update(window);

            Assert.Empty(server.OpenedSessions);
            Assert.Empty(window.GetVisualDescendants().OfType<SqlEditor>());
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task O22_ProcedureWithoutParametersShowsEmptyNotice()
    {
        var server = new ProcedureFakeServerSession([]);
        var window = new MainWindow { OpenDisconnectedNewQuery = false, Width = 960, Height = 640 };
        window.Show();
        try
        {
            await SelectProcedureAsync(window, server);
            window.Commands["ExecuteStoredProcedure"].Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<ExecuteProcedureDialog>().Any());
            var dialog = Assert.Single(window.OwnedWindows.OfType<ExecuteProcedureDialog>());
            var notice = dialog.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "ExecuteProcedureNoParameters");
            Assert.Equal("This procedure has no parameters.", notice.Text);

            dialog.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "Ok")
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await WaitUntilAsync(window, () => server.OpenedSessions.Count == 1 && server.OpenedSessions[0].Executed.IsCompleted);
            Assert.Contains("EXEC @return_value = [dbo].[GetCustomerOrders]\n", server.OpenedSessions[0].LastSql!.Replace("\r\n", "\n", StringComparison.Ordinal), StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task O22_ParameterReadFailureShowsErrorAndNoDialog()
    {
        var server = new ProcedureFakeServerSession(Parameters) { FailParameterRead = true };
        var window = new MainWindow { OpenDisconnectedNewQuery = false, Width = 960, Height = 640 };
        window.Show();
        try
        {
            await SelectProcedureAsync(window, server);
            window.Commands["ExecuteStoredProcedure"].Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<ErrorDialog>().Any());
            Assert.Empty(window.OwnedWindows.OfType<ExecuteProcedureDialog>());
            Assert.Single(window.OwnedWindows.OfType<ErrorDialog>()).Close();
            await WaitUntilAsync(window, () => window.OwnedWindows.Count == 0);
            Assert.Empty(server.OpenedSessions);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task O22_CaptureScreenshotsWhenRequested()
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
                var owner = new Window { Width = 200, Height = 200 };
                owner.Show();
                var dialog = new ExecuteProcedureDialog(app.Language, "dbo.GetCustomerOrders", Parameters);
                _ = dialog.ShowDialog(owner);
                Update(dialog);
                dialog.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "Value_@CustomerId").Text = "42";
                dialog.GetVisualDescendants().OfType<CheckBox>().Single(c => c.Name == "PassNull_@From").IsChecked = true;
                Update(dialog);
                RenderWindow(dialog, Path.Combine(outputDir, $"O-22-execute-procedure-{suffix}.png"));
                dialog.Close();
                owner.Close();
            }
        }
        finally
        {
            app.RequestedThemeVariant = originalTheme;
        }
    }

    private static async Task<ObjectExplorerNode> SelectProcedureAsync(MainWindow window, ProcedureFakeServerSession server)
    {
        var (serverRoot, _) = window.Explorer.ConnectServer(server);
        var databases = serverRoot.Children[0];
        await window.Explorer.RefreshNodeAsync(databases);
        var sales = Assert.Single(databases.Children, c => c.DatabaseName == "Sales");
        await window.Explorer.RefreshNodeAsync(sales);
        var procedures = Assert.Single(sales.Children, c => c.FolderKind == ObjectExplorerFolderKind.StoredProcedures);
        await window.Explorer.RefreshNodeAsync(procedures);
        var procedure = Assert.Single(procedures.Children, c => c.ObjectName == "GetCustomerOrders");
        window.Explorer.SelectedNode = procedure;
        Update(window);
        return procedure;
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

    private static DocumentDock FindDock(MainWindow window) =>
        Assert.IsType<DocumentDock>(window.GetVisualDescendants().OfType<Control>()
            .Select(c => c.DataContext).OfType<DocumentDock>().First());

    private static void Update(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }

    private static async Task WaitUntilAsync(Window window, Func<bool> condition)
    {
        for (var i = 0; i < 500 && !condition(); i++)
        {
            Update(window);
            await Task.Delay(10);
        }
        Update(window);
        Assert.True(condition());
    }

    private sealed class ProcedureFakeServerSession(IReadOnlyList<ExecuteProcedureParameter> parameters) : IServerSession
    {
        public ConnectionProfile Profile { get; } = new("srv01", "sa");
        public ServerFacts Facts { get; } = new("srv01", "16.0.4135", "sa");
        public bool FailParameterRead { get; init; }
        public List<ObjectExplorerNode> ParameterRequests { get; } = [];
        public List<string> OpenedDatabases { get; } = [];
        public List<ProcedureFakeQuerySession> OpenedSessions { get; } = [];

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) => Task.FromResult(Facts);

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
                        "Folder:StoredProcedures", "Stored Procedures", ObjectExplorerNodeKind.Folder,
                        ObjectExplorerFolderKind.StoredProcedures, HasLazyChildren: true, DatabaseName: node.DatabaseName));
                    break;
                case ObjectExplorerFolderKind.StoredProcedures:
                    onChild(ObjectExplorerProgrammability.CreateStoredProcedureNode(
                        node.DatabaseName!, new StoredProcedureCatalogEntry("dbo", "GetCustomerOrders", 303, IsMsShipped: false)));
                    break;
            }
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<ExecuteProcedureParameter>> LoadProcedureParametersAsync(
            ObjectExplorerNode procedure,
            CancellationToken cancellationToken = default)
        {
            ParameterRequests.Add(procedure);
            if (FailParameterRead)
                throw new InvalidOperationException("VIEW DEFINITION permission denied.");
            return Task.FromResult(parameters);
        }

        public Task<IQuerySession> OpenQuerySessionAsync(CancellationToken cancellationToken = default) =>
            OpenQuerySessionAsync("master", cancellationToken);

        public Task<IQuerySession> OpenQuerySessionAsync(string database, CancellationToken cancellationToken = default)
        {
            OpenedDatabases.Add(database);
            var session = new ProcedureFakeQuerySession(database);
            OpenedSessions.Add(session);
            return Task.FromResult<IQuerySession>(session);
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class ProcedureFakeQuerySession(string database) : IQuerySession
    {
        private readonly TaskCompletionSource _executed = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public string Server => "srv01";
        public string Login => "sa";
        public int Spid => 55;
        public string Database { get; private set; } = database;
        public int? CommandTimeoutSeconds { get; set; }
        public string? LastSql { get; private set; }
        public List<string> Batches { get; } = [];
        public Task Executed => _executed.Task;

        public Task<IQuerySession> OpenSiblingAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IQuerySession>(new ProcedureFakeQuerySession(Database));

        public Task ChangeDatabaseAsync(string newDatabase, CancellationToken cancellationToken = default)
        {
            Database = newDatabase;
            return Task.CompletedTask;
        }

        public Task ApplyOptionsAsync(string sql, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<BatchResult> ExecuteAsync(string sql, Action<BatchEvent> receive, CancellationToken cancellationToken = default)
        {
            LastSql = sql;
            Batches.Add(sql);
            _executed.TrySetResult();
            return Task.FromResult(new BatchResult(BatchOutcome.Succeeded, true));
        }

        public Task<BatchResult> ParseAsync(IReadOnlyList<ScriptBatch> batches, Action<BatchEvent> receive,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new BatchResult(BatchOutcome.Succeeded, true));

        public Task<int?> GetOpenTransactionCountAsync(CancellationToken cancellationToken = default) => Task.FromResult<int?>(0);

        public Task CommitOpenTransactionsAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<IReadOnlyList<string>> ListDatabasesAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<string>>(["master", "Sales"]);

        public IIntelliSenseMetadataSource? CreateMetadataSource() => null;

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
