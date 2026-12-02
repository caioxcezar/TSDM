using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Controls;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

/// <summary>P2-005 project items: add, remove, rename, move/copy and connection association (issue #129).</summary>
public sealed class ProjectItemsTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("tsdm-project-items-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [AvaloniaFact]
    public async Task P2005_02_AddNewItem_CreatesQueryInProjectAndOpensIt()
    {
        var solution = CreateSolution(out var billing, out _);
        var opened = new List<ConnectionProfile>();
        var window = CreateWindow(opened, rememberedPassword: "pw");
        window.Show();
        try
        {
            await window.Solutions!.OpenAsync(solution.FilePath!);
            View(window).Select(SolutionNodeKind.Project, "Billing");
            Flush(window);

            window.KeyPress(Key.A, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.A, "A");
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<AddNewItemDialog>().Any());
            var dialog = Assert.Single(window.OwnedWindows.OfType<AddNewItemDialog>());
            Assert.Equal("Add New Item", dialog.Title);
            Assert.Equal("SQLQuery1.sql", dialog.NameBox.Text);
            Assert.Equal("srv01:sa", dialog.ConnectionBox.SelectedItem);
            Click(dialog.OkButton);
            await WaitUntilAsync(window, () => OpenDocuments(window).Count == 1);

            var path = Path.Combine(billing.DirectoryPath, "SQLQuery1.sql");
            Assert.True(File.Exists(path));
            Assert.NotNull(View(window).FindItem(SolutionNodeKind.Query, path));
            var document = Assert.Single(OpenDocuments(window));
            Assert.Equal(CanonicalFilePath.Resolve(path), document.GetValue(MainWindow.CanonicalPathProperty));
            Assert.Equal("srv01", Assert.Single(opened).Server);
            Assert.Equal("srv01:sa", SqlSolutionFiles.LoadProject(billing.FilePath).Queries[0].Connection);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task P2005_03_ReopenAndDoubleClick_ConnectsWithRememberedPassword()
    {
        var solution = CreateSolution(out var billing, out _);
        var query = SqlSolutionItems.AddNewQuery(billing, "srv01:sa", "monthly_close.sql");
        var opened = new List<ConnectionProfile>();
        var window = CreateWindow(opened, rememberedPassword: "pw");
        window.Show();
        try
        {
            await window.Solutions!.OpenAsync(solution.FilePath!);
            Flush(window);
            var item = Assert.IsType<TreeViewItem>(View(window).FindItem(SolutionNodeKind.Query, query));
            Assert.True(item.IsAttachedToVisualTree());
            item.RaiseEvent(new TappedEventArgs(InputElement.DoubleTappedEvent, null!) { Source = item });
            await WaitUntilAsync(window, () => OpenDocuments(window).Count == 1);

            Assert.Empty(window.OwnedWindows.OfType<ConnectDialog>());
            var profile = Assert.Single(opened);
            Assert.Equal("srv01", profile.Server);
            Assert.Equal("Billing", profile.Database);
            var state = Assert.IsType<QueryDocument>(OpenDocuments(window)[0].GetValue(QueryDocument.StateProperty));
            Assert.Equal("srv01", state.Session?.Server);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task P2005_03_ReopenWithoutRememberedPassword_PromptsInConnectDialog()
    {
        var solution = CreateSolution(out var billing, out _);
        var query = SqlSolutionItems.AddNewQuery(billing, "srv01:sa", "monthly_close.sql");
        var opened = new List<ConnectionProfile>();
        var window = CreateWindow(opened, rememberedPassword: null);
        window.Show();
        try
        {
            await window.Solutions!.OpenAsync(solution.FilePath!);
            _ = window.Solutions.OpenItemAsync(billing, query);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<ConnectDialog>().Any());

            var dialog = Assert.Single(window.OwnedWindows.OfType<ConnectDialog>());
            Assert.Equal("srv01", Find<TextBox>(dialog, "ServerName").Text);
            Assert.Equal("sa", Find<TextBox>(dialog, "Login").Text);
            Assert.Empty(opened);
            dialog.Close(false);
            await WaitUntilAsync(window, () => OpenDocuments(window).Count == 1);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task P2005_04_RenameWithF2_RenamesFileAndTreeItem()
    {
        var solution = CreateSolution(out var billing, out _);
        var query = SqlSolutionItems.AddNewQuery(billing, null);
        var window = CreateWindow([], null);
        window.Show();
        try
        {
            await window.Solutions!.OpenAsync(solution.FilePath!);
            var view = View(window);
            Assert.True(view.Select(SolutionNodeKind.Query, query));
            view.Tree.Focus();
            Flush(window);
            view.Tree.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.F2, Source = view.Tree });
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<ChooseNameDialog>().Any());
            var prompt = Assert.Single(window.OwnedWindows.OfType<ChooseNameDialog>());
            Assert.Equal("Rename", prompt.Title);
            Assert.Equal("SQLQuery1.sql", prompt.NameInput.Text);
            prompt.NameInput.Text = "monthly_close";
            Click(prompt.OkButton);

            var renamed = Path.Combine(billing.DirectoryPath, "monthly_close.sql");
            await WaitUntilAsync(window, () => File.Exists(renamed));
            Assert.False(File.Exists(query));
            Assert.NotNull(view.FindItem(SolutionNodeKind.Query, renamed));
            Assert.Null(view.FindItem(SolutionNodeKind.Query, query));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task P2005_04_RemoveKeepsFileAndDeleteRemovesIt()
    {
        var solution = CreateSolution(out var billing, out _);
        var kept = SqlSolutionItems.AddNewQuery(billing, null);
        var deleted = SqlSolutionItems.AddNewQuery(billing, null);
        var window = CreateWindow([], null);
        window.Show();
        try
        {
            await window.Solutions!.OpenAsync(solution.FilePath!);
            var confirmed = new List<string>();
            window.Solutions.ConfirmDelete = name =>
            {
                confirmed.Add(name);
                return Task.FromResult(true);
            };
            var view = View(window);
            var keptItem = Assert.IsType<TreeViewItem>(view.FindItem(SolutionNodeKind.Query, kept));
            var menu = view.BuildContextMenu((SolutionNode)keptItem.Tag!);
            Assert.Equal(["SolutionExplorerOpen", "SolutionExplorerCut", "SolutionExplorerCopy", "SolutionExplorerPaste",
                    "SolutionExplorerRemove", "SolutionExplorerDelete", "SolutionExplorerRename"],
                menu.Items.OfType<MenuItem>().Select(item => item.Name));
            Click(menu.Items.OfType<MenuItem>().Single(item => item.Name == "SolutionExplorerRemove"));
            await WaitUntilAsync(window, () => view.FindItem(SolutionNodeKind.Query, kept) == null);
            Assert.True(File.Exists(kept));

            Assert.True(view.Select(SolutionNodeKind.Query, deleted));
            view.Tree.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Delete, Source = view.Tree });
            await WaitUntilAsync(window, () => !File.Exists(deleted));
            Assert.Equal(["SQLQuery2.sql"], confirmed);
            Assert.Empty(SqlSolutionFiles.LoadProject(billing.FilePath).Queries);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task P2005_04_CutAndCopyPasteMoveAndCopyBetweenProjects()
    {
        var solution = CreateSolution(out var billing, out var reports);
        var moved = SqlSolutionItems.AddNewQuery(billing, "srv01:sa", "moved.sql");
        var copied = SqlSolutionItems.AddNewQuery(billing, null, "copied.sql");
        var window = CreateWindow([], null);
        window.Show();
        try
        {
            await window.Solutions!.OpenAsync(solution.FilePath!);
            var view = View(window);

            Assert.True(view.Select(SolutionNodeKind.Query, moved));
            PressInTree(view, Key.X, KeyModifiers.Control);
            Assert.True(view.Select(SolutionNodeKind.Project, "Reports"));
            PressInTree(view, Key.V, KeyModifiers.Control);
            var movedTarget = Path.Combine(reports.DirectoryPath, "moved.sql");
            await WaitUntilAsync(window, () => File.Exists(movedTarget));
            Assert.False(File.Exists(moved));

            Assert.True(view.Select(SolutionNodeKind.Query, copied));
            PressInTree(view, Key.C, KeyModifiers.Control);
            Assert.True(view.Select(SolutionNodeKind.QueriesFolder, "Reports"));
            PressInTree(view, Key.V, KeyModifiers.Control);
            var copiedTarget = Path.Combine(reports.DirectoryPath, "copied.sql");
            await WaitUntilAsync(window, () => File.Exists(copiedTarget));
            Assert.True(File.Exists(copied));

            var target = SqlSolutionFiles.LoadProject(reports.FilePath);
            Assert.Equal(["moved.sql", "copied.sql"], target.Queries.Select(query => Path.GetFileName(query.Path)));
            Assert.Equal("srv01:sa", target.Queries[0].Connection);
            Assert.Equal("srv01:sa", Assert.Single(target.Connections).Name);
            Assert.NotNull(view.FindItem(SolutionNodeKind.Query, movedTarget));
            Assert.Equal(["copied.sql"], SqlSolutionFiles.LoadProject(billing.FilePath).Queries.Select(query => Path.GetFileName(query.Path)));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task P2005_04_OpenFile_IsNotRenamedOrMoved()
    {
        var solution = CreateSolution(out var billing, out var reports);
        var query = SqlSolutionItems.AddNewQuery(billing, null, "open.sql");
        var window = CreateWindow([], null);
        window.Show();
        try
        {
            await window.Solutions!.OpenAsync(solution.FilePath!);
            await window.Solutions.OpenItemAsync(billing, query);
            await WaitUntilAsync(window, () => OpenDocuments(window).Count == 1);

            _ = window.Solutions.TransferAsync(billing, query, reports, copy: false);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<ErrorDialog>().Any());
            Assert.True(File.Exists(query));
            window.OwnedWindows.OfType<ErrorDialog>().Single().Close();
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task P2005_ConnectionsFolder_NewConnectionAndNewQuery()
    {
        var solution = SqlSolutionFiles.CreateProject(new NewProjectRequest("Billing", _root, "Ops", true));
        var billing = solution.Projects[0];
        var opened = new List<ConnectionProfile>();
        var window = CreateWindow(opened, rememberedPassword: "pw");
        window.DefineConnection = () => Task.FromResult<ConnectionProfile?>(new ConnectionProfile("srv02", "app"));
        window.Show();
        try
        {
            await window.Solutions!.OpenAsync(solution.FilePath!);
            var view = View(window);
            var folder = Assert.IsType<TreeViewItem>(view.FindItem(SolutionNodeKind.ConnectionsFolder, "Billing"));
            var menu = view.BuildContextMenu((SolutionNode)folder.Tag!);
            Click(Assert.Single(menu.Items.OfType<MenuItem>(), item => item.Name == "SolutionExplorerNewConnection"));
            await WaitUntilAsync(window, () => view.FindItem(SolutionNodeKind.Connection, "srv02:app") != null);

            var connection = Assert.IsType<TreeViewItem>(view.FindItem(SolutionNodeKind.Connection, "srv02:app"));
            connection.RaiseEvent(new TappedEventArgs(InputElement.DoubleTappedEvent, null!) { Source = connection });
            await WaitUntilAsync(window, () => OpenDocuments(window).Count == 1);

            Assert.Equal("srv02", Assert.Single(opened).Server);
            var saved = SqlSolutionFiles.LoadProject(billing.FilePath);
            Assert.Equal("srv02:app", Assert.Single(saved.Connections).Name);
            Assert.Equal("srv02:app", Assert.Single(saved.Queries).Connection);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CaptureProjectItemsScreenshots(bool dark)
    {
        var directory = Environment.GetEnvironmentVariable("TSDM_CAPTURE_P17_SCREENSHOTS");
        if (string.IsNullOrWhiteSpace(directory))
            return;

        var solution = CreateSolution(out var billing, out var reports);
        SqlSolutionItems.AddNewQuery(billing, "srv01:sa", "monthly_close.sql");
        SqlSolutionItems.AddNewQuery(billing, "srv01:sa", "fix_rounding.sql");
        SqlSolutionItems.AddNewQuery(reports, null, "weekly.sql");

        var app = Application.Current!;
        var previous = app.RequestedThemeVariant;
        app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        var window = CreateWindow([], null);
        window.Width = 1280;
        window.Height = 800;
        window.Show();
        try
        {
            await window.Solutions!.OpenAsync(solution.FilePath!);
            var view = View(window);
            var item = Assert.IsType<TreeViewItem>(view.FindItem(SolutionNodeKind.Query, Path.Combine(billing.DirectoryPath, "monthly_close.sql")));
            view.Tree.SelectedItem = item;
            var menu = view.BuildContextMenu((SolutionNode)item.Tag!);
            menu.Open(item);
            Flush(window);
            Directory.CreateDirectory(directory);
            Save(window, Path.Combine(directory, dark ? "P-17-dark.png" : "P-17-light.png"));
            menu.Close();

            View(window).Select(SolutionNodeKind.Project, "Billing");
            window.Commands["AddNewItem"].Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<AddNewItemDialog>().Any());
            var dialog = Assert.Single(window.OwnedWindows.OfType<AddNewItemDialog>());
            dialog.RequestedThemeVariant = window.ActualThemeVariant;
            Flush(dialog);
            Save(dialog, Path.Combine(directory, dark ? "P-17-dialog-dark.png" : "P-17-dialog-light.png"));
            dialog.Close();
        }
        finally
        {
            window.Close();
            app.RequestedThemeVariant = previous;
        }
    }

    private SqlSolution CreateSolution(out SqlProject billing, out SqlProject reports)
    {
        var solution = SqlSolutionFiles.CreateProject(new NewProjectRequest("Billing", _root, "Ops", true));
        SqlSolutionFiles.CreateProject(new NewProjectRequest("Reports", _root, "", false), solution);
        billing = solution.Projects[0];
        reports = solution.Projects[1];
        SqlSolutionItems.AddConnection(billing, new ConnectionProfile("srv01", "sa") { Database = "Billing" }, DateTimeOffset.UnixEpoch);
        return solution;
    }

    private static MainWindow CreateWindow(List<ConnectionProfile> opened, string? rememberedPassword) =>
        new()
        {
            PasswordStore = new FixedPasswordStore(rememberedPassword),
            OpenQuerySession = (profile, _, _, _) =>
            {
                opened.Add(profile);
                return Task.FromResult<IQuerySession>(new StubSession(profile));
            }
        };

    private static SolutionExplorerView View(MainWindow window) =>
        Assert.IsType<SolutionExplorerView>(((ShellDockFactory)window.GetVisualDescendants().OfType<DockControl>().Single().Factory!)
            .SolutionExplorerView);

    private static IReadOnlyList<Dock.Model.Avalonia.Controls.Document> OpenDocuments(MainWindow window)
    {
        var host = window.GetVisualDescendants().OfType<DockControl>().Single();
        return ((ShellDockFactory)host.Factory!).GetOpenDocuments((IRootDock)host.Layout!);
    }

    private static void PressInTree(SolutionExplorerView view, Key key, KeyModifiers modifiers) =>
        view.Tree.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = modifiers, Source = view.Tree });

    private static T Find<T>(Window window, string name) where T : Control =>
        Assert.Single(window.GetVisualDescendants().OfType<T>(), control => control.Name == name);

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static void Click(MenuItem item) => item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));

    private static void Save(TopLevel target, string path)
    {
        Dispatcher.UIThread.RunJobs();
        target.UpdateLayout();
        using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(target.ClientSize, 1), new Vector(96, 96));
        bitmap.Render(target);
        bitmap.Save(path, new PngBitmapEncoderOptions());
    }

    private static void Flush(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static async Task WaitUntilAsync(Window window, Func<bool> condition)
    {
        for (var i = 0; i < 80 && !condition(); i++)
        {
            Flush(window);
            await Task.Delay(25);
        }
        Flush(window);
        Assert.True(condition());
    }

    private sealed class FixedPasswordStore(string? password) : IConnectionPasswordStore
    {
        public Task<bool> IsAvailableAsync() => Task.FromResult(password != null);

        public Task<string?> ReadAsync(ConnectionPasswordKey key, CancellationToken cancellationToken) =>
            Task.FromResult(password);

        public Task<bool> SaveAsync(ConnectionPasswordKey key, string? value, string label, CancellationToken cancellationToken = default) =>
            Task.FromResult(true);
    }

    private sealed class StubSession(ConnectionProfile profile) : IQuerySession
    {
        public string Server => profile.Server;
        public string Login => profile.Login;
        public int Spid => 60;
        public string Database => string.IsNullOrEmpty(profile.Database) ? "master" : profile.Database;
        public ConnectionProfile? Profile => profile;

        public Task<IQuerySession> OpenSiblingAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IQuerySession>(new StubSession(profile));

        public Task<BatchResult> ExecuteAsync(string sql, Action<BatchEvent> receive, CancellationToken cancellationToken = default) =>
            Task.FromResult(new BatchResult(BatchOutcome.Succeeded, true));

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
