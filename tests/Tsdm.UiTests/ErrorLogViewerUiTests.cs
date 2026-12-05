using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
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

public class ErrorLogViewerUiTests
{
    private static readonly ErrorLogEntry[] CurrentLog =
    [
        new(new DateTime(2026, 12, 5, 9, 30, 1, 250), "Server", "Database engine is starting at normal priority base."),
        new(new DateTime(2026, 12, 5, 9, 30, 2, 0), "spid12s", "Starting up database 'master'."),
        new(new DateTime(2026, 12, 5, 9, 31, 0, 0), "Logon", "Login failed for user 'app'.")
    ];

    [AvaloniaFact]
    public async Task OE004_ViewLog_OpensReadOnlyTabWithFilterBox()
    {
        var session = new ErrorLogServerSession();
        var window = new MainWindow();
        window.Show();
        try
        {
            var current = await ExpandErrorLogsAsync(window, session, 0);
            window.Explorer.SelectedNode = current;
            var viewLog = window.Commands["ViewErrorLog"];
            Assert.True(viewLog.CanExecute(null));

            viewLog.Execute(null);
            Update(window);

            var view = Assert.Single(window.GetVisualDescendants().OfType<ErrorLogView>());
            Assert.Equal([0], session.ReadRequests);
            Assert.Equal("srv01 - Error Log - Current", FindTab(window, view).Title);
            Assert.True(view.Editor.IsReadOnly);
            Assert.Equal(ErrorLogViewer.FormatText(CurrentLog), view.Editor.Text);
            Assert.Equal("3 of 3 entries", view.Status.Text);
            Assert.True(view.FilterBox.IsEnabled);
            Assert.Equal("Filter log entries", AutomationProperties.GetName(view.FilterBox));
            Assert.Equal("Error log text", AutomationProperties.GetName(view.Editor));

            view.FilterBox.Text = "starting";
            Update(window);
            Assert.Equal(2, view.Editor.Text.Split('\n').Length);
            Assert.DoesNotContain("Login failed", view.Editor.Text, StringComparison.Ordinal);
            Assert.Equal("2 of 3 entries", view.Status.Text);

            var captureDir = Environment.GetEnvironmentVariable("TSDM_CAPTURE_DIR");
            if (!string.IsNullOrWhiteSpace(captureDir))
            {
                view.FilterBox.Text = string.Empty;
                Capture(window, captureDir, "O-23");
                view.FilterBox.Text = "starting";
                Update(window);
            }

            // Reopening the same log activates the existing tab instead of reading it again.
            viewLog.Execute(null);
            Update(window);
            Assert.Single(window.GetVisualDescendants().OfType<ErrorLogView>());
            Assert.Equal([0], session.ReadRequests);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SH006_RestoreClosedErrorLogRequiresCurrentConnection(bool reconnect)
    {
        var session = new ErrorLogServerSession();
        var window = new MainWindow();
        window.Show();
        try
        {
            window.Explorer.SelectedNode = await ExpandErrorLogsAsync(window, session, 1);
            window.Commands["ViewErrorLog"].Execute(null);
            Update(window);
            var view = Assert.Single(window.GetVisualDescendants().OfType<ErrorLogView>());
            var title = FindTab(window, view).Title;

            window.Commands["CloseDocument"].Execute(null);
            window.Explorer.SelectedNode = view.ServerRoot;
            window.Commands["DisconnectObjectExplorer"].Execute(null);
            Assert.Empty(window.Explorer.Roots);

            var otherLogin = new ErrorLogServerSession("other");
            var (otherRoot, _) = window.Explorer.ConnectServer(otherLogin);
            var reconnected = new ErrorLogServerSession();
            var reconnectedRoot = reconnect ? window.Explorer.ConnectServer(reconnected).Node : null;
            window.Explorer.SelectedNode = otherRoot;
            var restore = window.Commands["RestoreClosedTab"];
            Assert.True(restore.CanExecute(null));
            restore.Execute(null);
            Update(window);

            Assert.Equal([1], session.ReadRequests);
            Assert.Empty(otherLogin.ReadRequests);
            if (!reconnect)
            {
                Assert.Empty(window.GetVisualDescendants().OfType<ErrorLogView>());
                var dialog = Assert.Single(window.OwnedWindows.OfType<ErrorDialog>());
                Assert.Equal("Restore Closed Tab", dialog.Title);
                Assert.Contains(dialog.GetVisualDescendants().OfType<TextBlock>(), text =>
                    text.Text == "Could not reopen this tab because the connection to srv01 is closed.");
                dialog.Close();
                Update(window);
                Assert.True(restore.CanExecute(null));
                reconnectedRoot = window.Explorer.ConnectServer(reconnected).Node;
                restore.Execute(null);
                Update(window);
            }

            var restored = Assert.Single(window.GetVisualDescendants().OfType<ErrorLogView>());
            Assert.NotSame(view, restored);
            Assert.Same(reconnectedRoot, restored.ServerRoot);
            Assert.Equal(title, FindTab(window, restored).Title);
            Assert.Equal([1], reconnected.ReadRequests);
            Assert.False(restore.CanExecute(null));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task OE004_ErrorLogEntry_DoubleClickOpensArchiveLog()
    {
        var session = new ErrorLogServerSession();
        var window = new MainWindow();
        window.Show();
        try
        {
            var archive = await ExpandErrorLogsAsync(window, session, 1);
            var tree = Assert.Single(window.GetVisualDescendants().OfType<TreeView>(), t => t.Name == "ObjectExplorerTree");
            Update(window);
            var item = Assert.Single(tree.GetVisualDescendants().OfType<TreeViewItem>(), i => i.DataContext == archive);
            window.Explorer.SelectedNode = archive;
            item.RaiseEvent(new TappedEventArgs(InputElement.DoubleTappedEvent, null!) { Source = item });
            Update(window);

            var view = Assert.Single(window.GetVisualDescendants().OfType<ErrorLogView>());
            Assert.Equal(1, view.ArchiveNumber);
            Assert.Equal([1], session.ReadRequests);
            Assert.Equal("srv01 - Error Log - Archive #1", FindTab(window, view).Title);
            Assert.Equal("1 of 1 entries", view.Status.Text);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE004_ErrorLogReadFailure_IsShownInTheTab()
    {
        var session = new ErrorLogServerSession { Failure = new InvalidOperationException("Access denied.") };
        var window = new MainWindow();
        window.Show();
        try
        {
            window.Explorer.SelectedNode = await ExpandErrorLogsAsync(window, session, 0);
            window.Commands["ViewErrorLog"].Execute(null);
            Update(window);

            var view = Assert.Single(window.GetVisualDescendants().OfType<ErrorLogView>());
            Assert.Equal("The log could not be read: Access denied.", view.Status.Text);
            Assert.False(view.FilterBox.IsEnabled);
            Assert.Equal(string.Empty, view.Editor.Text);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task OE004_ClosingErrorLogTab_CancelsTheRead()
    {
        var session = new ErrorLogServerSession { Pending = new TaskCompletionSource<IReadOnlyList<ErrorLogEntry>>() };
        var window = new MainWindow();
        window.Show();
        try
        {
            window.Explorer.SelectedNode = await ExpandErrorLogsAsync(window, session, 0);
            window.Commands["ViewErrorLog"].Execute(null);
            Update(window);

            var view = Assert.Single(window.GetVisualDescendants().OfType<ErrorLogView>());
            Assert.Equal("Reading log...", view.Status.Text);
            Assert.False(session.LastToken.IsCancellationRequested);

            var (factory, _) = GetDock(window);
            factory.CloseDockable(FindTab(window, view));
            Update(window);
            Assert.True(session.LastToken.IsCancellationRequested);
            Assert.Empty(window.GetVisualDescendants().OfType<ErrorLogView>());
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void OE004_ViewLog_IsUnavailableForOtherNodes()
    {
        var session = new ErrorLogServerSession();
        var window = new MainWindow();
        window.Show();
        try
        {
            var language = ((DesktopApp)Application.Current!).Language;
            var (root, _) = window.Explorer.ConnectServer(session, key => language[key], language["ObjectExplorerServerNode"]);
            window.Explorer.SelectedNode = root;
            Assert.False(window.Commands["ViewErrorLog"].CanExecute(null));
        }
        finally
        {
            window.Close();
        }
    }

    private static async Task<ObjectExplorerNode> ExpandErrorLogsAsync(MainWindow window, ErrorLogServerSession session, int archive)
    {
        var language = ((DesktopApp)Application.Current!).Language;
        var (root, _) = window.Explorer.ConnectServer(session, key => language[key], language["ObjectExplorerServerNode"]);
        Update(window);
        var management = root.Children.Single(node => node.FolderKind == ObjectExplorerFolderKind.Management);
        await window.Explorer.ExpandNodeAsync(management);
        var errorLogs = management.Children.Single(node => node.FolderKind == ObjectExplorerFolderKind.ErrorLogs);
        await window.Explorer.ExpandNodeAsync(errorLogs);
        Update(window);
        return errorLogs.Children.Single(node => node.ObjectId == archive);
    }

    private static (ShellDockFactory Factory, IRootDock Layout) GetDock(MainWindow window)
    {
        var host = window.GetVisualDescendants().OfType<DockControl>().First();
        return ((ShellDockFactory)host.Factory!, (IRootDock)host.Layout!);
    }

    private static Document FindTab(MainWindow window, ErrorLogView view)
    {
        var (factory, layout) = GetDock(window);
        return Assert.IsType<Document>(Assert.Single(factory.GetOpenDocuments(layout), doc => doc.Content == view));
    }

    private static void Capture(MainWindow window, string captureDir, string prefix)
    {
        Directory.CreateDirectory(captureDir);
        window.Width = 1100;
        window.Height = 640;
        foreach (var (variant, suffix) in new[] { (ThemeVariant.Light, "light"), (ThemeVariant.Dark, "dark") })
        {
            window.RequestedThemeVariant = variant;
            Update(window);
            Update(window);
            using var bitmap = new RenderTargetBitmap(new PixelSize(1100, 640), new Vector(96, 96));
            bitmap.Render(window);
            bitmap.Save(Path.Combine(captureDir, $"{prefix}-{suffix}.png"), new PngBitmapEncoderOptions());
        }
    }

    private static void Update(MainWindow window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private sealed class ErrorLogServerSession(string login = "sa") : IServerSession
    {
        public ConnectionProfile Profile { get; } = new("srv01", login);
        public ServerFacts Facts { get; } = new("srv01", "16.0.4135", login, Database: "master");
        public List<int> ReadRequests { get; } = [];
        public Exception? Failure { get; init; }
        public TaskCompletionSource<IReadOnlyList<ErrorLogEntry>>? Pending { get; init; }
        public CancellationToken LastToken { get; private set; }

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) => Task.FromResult(Facts);

        public Task LoadChildrenAsync(ObjectExplorerNode node, Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default)
        {
            var children = node.FolderKind switch
            {
                ObjectExplorerFolderKind.Management => ObjectExplorerServerCatalog.CreateManagementFolders(),
                ObjectExplorerFolderKind.ErrorLogs => ObjectExplorerServerCatalog.CreateErrorLogNodes([0, 1]),
                _ => []
            };
            foreach (var child in children)
                onChild(child);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<ErrorLogEntry>> ReadErrorLogAsync(int archiveNumber, CancellationToken cancellationToken = default)
        {
            ReadRequests.Add(archiveNumber);
            LastToken = cancellationToken;
            if (Failure != null)
                return Task.FromException<IReadOnlyList<ErrorLogEntry>>(Failure);
            if (Pending != null)
                return Pending.Task.WaitAsync(cancellationToken);
            return Task.FromResult<IReadOnlyList<ErrorLogEntry>>(archiveNumber == 0 ? CurrentLog : [CurrentLog[0]]);
        }

        public Task<IQuerySession> OpenQuerySessionAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IQuerySession> OpenQuerySessionAsync(string database, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
