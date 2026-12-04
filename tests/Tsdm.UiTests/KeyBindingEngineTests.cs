using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Avalonia.Controls;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

public class KeyBindingEngineTests
{
    [AvaloniaFact]
    public void SH007_2_F5ExecutesInFocusedQueryEditorAndRefreshesInFocusedObjectExplorer()
    {
        var querySession = new FakeQuerySession();
        var explorerSession = new FakeExplorerSession(querySession);
        var window = new MainWindow();
        window.Show();
        try
        {
            Update(window);
            var language = ((DesktopApp)Avalonia.Application.Current!).Language;
            window.Explorer.ConnectServer(explorerSession, key => language[key], language["ObjectExplorerServerNode"]);
            Update(window);

            // Open a query editor while Object Explorer also has a connected server selected.
            window.Commands["NewQuery"].Execute(null);
            Update(window);
            var dock = FindDock(window);
            var tab = Assert.IsType<Document>(dock.ActiveDockable);
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            view.Editor.Text = "SELECT 1;";
            Assert.True(view.Editor.TextArea.Focus());
            Update(window);

            // F5 in focused query editor executes the query and does not refresh Object Explorer.
            Press(window, Key.F5, RawInputModifiers.None, PhysicalKey.F5, null);
            Assert.Equal(["SELECT 1;"], querySession.Sent);
            Assert.Equal(0, explorerSession.RefreshCount);

            // Focus Object Explorer while the query tab remains active: F5 refreshes OE, not the query.
            var tree = Assert.Single(window.GetVisualDescendants().OfType<TreeView>(),
                control => control.Name == "ObjectExplorerTree");
            Assert.True(tree.Focus());
            Update(window);

            Press(window, Key.F5, RawInputModifiers.None, PhysicalKey.F5, null);
            Assert.Equal(1, explorerSession.RefreshCount);
            Assert.Single(querySession.Sent);

            // When no OE node is selected (Refresh disabled), F5 in OE must not fall through to ExecuteQuery.
            tree.SelectedItem = null;
            Update(window);
            Assert.False(window.Commands["Refresh"].CanExecute(null));
            Press(window, Key.F5, RawInputModifiers.None, PhysicalKey.F5, null);
            Assert.Equal(1, explorerSession.RefreshCount);
            Assert.Single(querySession.Sent);

            // Focus ResultsPane inside the query document: F5 executes the query again.
            view.ResultsPane.ShowTabs(new ResultTabLayout(ResultTab.Messages, ResultTab.Messages));
            Update(window);
            Assert.True(view.Output.TextArea.Focus());
            Update(window);
            Press(window, Key.F5, RawInputModifiers.None, PhysicalKey.F5, null);
            Assert.Equal(2, querySession.Sent.Count);
            Assert.Equal(1, explorerSession.RefreshCount);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SH007_3_CtrlKThenCtrlCCommentsSelectionAndCtrlKThenEscCancelsAndClearsStatus()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            Update(window);
            window.Commands["NewQuery"].Execute(null);
            Update(window);
            var editor = Assert.Single(window.GetVisualDescendants().OfType<SqlEditor>());
            var status = FindStatusText(window);
            Assert.Equal("Ready", status.Text);

            editor.Text = "SELECT 1\nSELECT 2";
            editor.SelectAll();
            Assert.True(editor.TextArea.Focus());
            Update(window);

            // Step 1: Ctrl+K enters waiting state and updates the shell status bar.
            Press(window, Key.K, RawInputModifiers.Control, PhysicalKey.K, null);
            Assert.Equal("(Ctrl+K) was pressed. Waiting for second key of chord...", status.Text);
            Assert.Equal("(Ctrl+K) was pressed. Waiting for second key of chord...", window.StatusText);

            // Modifier-only key press (LeftCtrl before C, as sent on X11) must not cancel the chord.
            window.KeyPress(Key.LeftCtrl, RawInputModifiers.Control, PhysicalKey.ControlLeft, null);
            Update(window);
            Assert.Equal("(Ctrl+K) was pressed. Waiting for second key of chord...", status.Text);

            // Step 2: Ctrl+C completes the chord, comments selection, and clears the status message.
            Press(window, Key.C, RawInputModifiers.Control, PhysicalKey.C, null);
            Assert.Equal("--SELECT 1\n--SELECT 2", editor.Text);
            Assert.Equal("Ready", status.Text);

            // Ctrl+K followed by Esc does nothing and clears the status message.
            Press(window, Key.K, RawInputModifiers.Control, PhysicalKey.K, null);
            Assert.Equal("(Ctrl+K) was pressed. Waiting for second key of chord...", status.Text);

            Press(window, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Assert.Equal("--SELECT 1\n--SELECT 2", editor.Text);
            Assert.Equal("Ready", status.Text);
            Assert.True(editor.TextArea.IsFocused);

            // Ctrl+K, Ctrl+U uncomments selection and clears the status message.
            Press(window, Key.K, RawInputModifiers.Control, PhysicalKey.K, null);
            Press(window, Key.U, RawInputModifiers.Control, PhysicalKey.U, null);
            Assert.Equal("SELECT 1\nSELECT 2", editor.Text);
            Assert.Equal("Ready", status.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SH007_4_CtrlKThenCWithoutCtrlCommentsSelectionWithoutInsertingCharacter()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            Update(window);
            window.Commands["NewQuery"].Execute(null);
            Update(window);
            var editor = Assert.Single(window.GetVisualDescendants().OfType<SqlEditor>());
            var status = FindStatusText(window);

            editor.Text = "SELECT 1\nSELECT 2";
            editor.SelectAll();
            Assert.True(editor.TextArea.Focus());
            Update(window);

            Press(window, Key.K, RawInputModifiers.Control, PhysicalKey.K, null);
            Assert.Equal("(Ctrl+K) was pressed. Waiting for second key of chord...", status.Text);

            // Press C without Ctrl and also emit TextInput("c") as a desktop input method can.
            window.KeyPress(Key.C, RawInputModifiers.None, PhysicalKey.C, "c");
            window.KeyTextInput("c");
            window.KeyRelease(Key.C, RawInputModifiers.None, PhysicalKey.C, "c");
            Update(window);

            Assert.Equal("--SELECT 1\n--SELECT 2", editor.Text);
            Assert.Equal("Ready", status.Text);

            // Ctrl+K, U (without Ctrl) uncomments without typing 'u'.
            Press(window, Key.K, RawInputModifiers.Control, PhysicalKey.K, null);
            window.KeyPress(Key.U, RawInputModifiers.None, PhysicalKey.U, "u");
            window.KeyTextInput("u");
            window.KeyRelease(Key.U, RawInputModifiers.None, PhysicalKey.U, "u");
            Update(window);

            Assert.Equal("SELECT 1\nSELECT 2", editor.Text);
            Assert.Equal("Ready", status.Text);

            // Normal typing after the chord works as expected.
            editor.TextArea.ClearSelection();
            editor.CaretOffset = editor.Text.Length;
            window.KeyTextInput(";");
            Update(window);
            Assert.Equal("SELECT 1\nSELECT 2;", editor.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SH007_UnboundChordReportsStatusMessageAndDoesNotRunEditorChordOutsideTextEditor()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            Update(window);
            window.Commands["NewQuery"].Execute(null);
            Update(window);
            var editor = Assert.Single(window.GetVisualDescendants().OfType<SqlEditor>());
            var status = FindStatusText(window);
            editor.Text = "SELECT 1";
            editor.SelectAll();
            Assert.True(editor.TextArea.Focus());
            Update(window);

            // Unbound second key shows the SH-005 message and leaves the document unchanged.
            Press(window, Key.K, RawInputModifiers.Control, PhysicalKey.K, null);
            Press(window, Key.J, RawInputModifiers.Control, PhysicalKey.J, null);
            Assert.Equal("The key combination (Ctrl+K, Ctrl+J) is not a command.", status.Text);
            Assert.Equal("SELECT 1", editor.Text);

            // Outside TextEditor scope (focus in Object Explorer), Ctrl+K, Ctrl+C is not bound to CommentSelection
            // (Global has Ctrl+K, Ctrl+Z / Ctrl+K, Ctrl+W, so Ctrl+K enters waiting state and Ctrl+C is unbound there).
            var tree = Assert.Single(window.GetVisualDescendants().OfType<TreeView>(),
                control => control.Name == "ObjectExplorerTree");
            Assert.True(tree.Focus());
            Update(window);

            Press(window, Key.K, RawInputModifiers.Control, PhysicalKey.K, null);
            Assert.Equal("(Ctrl+K) was pressed. Waiting for second key of chord...", status.Text);
            Press(window, Key.C, RawInputModifiers.Control, PhysicalKey.C, null);
            Assert.Equal("The key combination (Ctrl+K, Ctrl+C) is not a command.", status.Text);
            Assert.Equal("SELECT 1", editor.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task SH007_8_AltPauseAndAltEndBothCancelARunningQuery()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            Update(window);
            var dock = FindDock(window);

            foreach (var (key, physical) in new[] { (Key.Pause, PhysicalKey.Pause), (Key.End, PhysicalKey.End) })
            {
                var session = new BlockingQuerySession();
                window.ServerConnection = _ => Task.FromResult<IQuerySession>(session);
                window.Commands["NewQuery"].Execute(null);
                Update(window);

                var tab = Assert.IsType<Document>(dock.ActiveDockable);
                var query = tab.GetValue(QueryDocument.StateProperty)!;
                var view = Assert.IsType<QueryDocumentView>(tab.Content);
                view.Editor.Text = "WAITFOR DELAY '00:01:00';";
                Assert.True(view.Editor.TextArea.Focus());
                Update(window);

                var execution = query.ExecuteAsync();
                Update(window);
                Assert.True(query.IsExecuting);
                Assert.True(window.Commands["CancelQuery"].CanExecute(null));

                Press(window, key, RawInputModifiers.Alt, physical, null);
                await execution.WaitAsync(TimeSpan.FromSeconds(5));
                Update(window);

                Assert.True(session.Canceled);
                Assert.False(query.IsExecuting);
                Assert.Equal("Query canceled.", query.Status);
                Assert.Contains("Query was canceled by user.", query.Output, StringComparison.Ordinal);

                tab.IsModified = false;
                window.Commands["CloseDocument"].Execute(null);
                Update(window);
            }
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SH007_10_CtrlAltNOpensNewFileDialogAndCtrlShiftF5TogglesPresenterMode()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            Update(window);
            Assert.False(window.IsPresenterMode);

            // Ctrl+Shift+F5 toggles presenter mode on and off.
            Press(window, Key.F5, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.F5, null);
            Assert.True(window.IsPresenterMode);
            Assert.Contains("presenterMode", window.Classes);

            Press(window, Key.F5, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.F5, null);
            Assert.False(window.IsPresenterMode);
            Assert.DoesNotContain("presenterMode", window.Classes);

            // Ctrl+Alt+N opens the New File dialog with SQL Query and Text File options.
            Press(window, Key.N, RawInputModifiers.Control | RawInputModifiers.Alt, PhysicalKey.N, "n");
            var dialog = Assert.Single(window.OwnedWindows.OfType<NewFileDialog>());
            Assert.Equal("New File", dialog.Title);
            Assert.Equal(NewFileKind.SqlQuery, dialog.SelectedKind);

            var items = dialog.TemplateList.Items.OfType<ListBoxItem>().ToArray();
            Assert.Equal(["SQL Query", "Text File"], items.Select(item => item.Content));

            // Select Text File and confirm to open a TextFile1.txt tab.
            dialog.TemplateList.SelectedIndex = 1;
            Update(window);
            Assert.Equal(NewFileKind.TextFile, dialog.SelectedKind);
            dialog.OpenButton.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Update(window);

            Assert.Empty(window.OwnedWindows.OfType<NewFileDialog>());
            var dock = FindDock(window);
            var textTab = Assert.IsType<Document>(dock.ActiveDockable);
            Assert.Equal("TextFile1.txt", textTab.Title);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SH007_10_NewFileDialogDownEnterOpensFocusedTextFile()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            Update(window);
            Press(window, Key.N, RawInputModifiers.Control | RawInputModifiers.Alt, PhysicalKey.N, "n");
            var dialog = Assert.Single(window.OwnedWindows.OfType<NewFileDialog>());
            Dispatcher.UIThread.RunJobs();

            // Keyboard only, as the AppImage smoke drives it: Down selects Text File, Enter opens it.
            dialog.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
            dialog.KeyRelease(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(NewFileKind.TextFile, dialog.SelectedKind);
            dialog.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            Update(window);

            Assert.Empty(window.OwnedWindows.OfType<NewFileDialog>());
            var textTab = Assert.IsType<Document>(FindDock(window).ActiveDockable);
            Assert.Equal("TextFile1.txt", textTab.Title);
            var editor = Assert.IsType<SqlEditor>(textTab.Content);
            Assert.True(editor.TextArea.IsKeyboardFocusWithin);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SH007_11_MenuKeyOpensSameContextMenuAsRightClickOnFocusedTreeNode()
    {
        var querySession = new FakeQuerySession();
        var explorerSession = new FakeExplorerSession(querySession);
        var window = new MainWindow();
        window.Show();
        try
        {
            Update(window);
            var language = ((DesktopApp)Avalonia.Application.Current!).Language;
            var (root, _) = window.Explorer.ConnectServer(explorerSession, key => language[key], language["ObjectExplorerServerNode"]);
            Update(window);

            var explorerView = Assert.Single(window.GetVisualDescendants().OfType<ObjectExplorerView>());
            var tree = explorerView.Tree;
            var databasesNode = root.Children[0];
            var dbItem = Assert.Single(tree.GetVisualDescendants().OfType<TreeViewItem>(),
                item => ReferenceEquals(item.DataContext, databasesNode));

            // Right-click on the Databases node selects it and opens its context menu.
            var point = dbItem.TranslatePoint(new Avalonia.Point(10, 10), window)!.Value;
            window.MouseDown(point, MouseButton.Right);
            window.MouseUp(point, MouseButton.Right);
            Update(window);

            Assert.Same(databasesNode, window.Explorer.SelectedNode);
            Assert.True(explorerView.NodeContextMenu.IsOpen);
            Assert.Same(databasesNode, explorerView.ContextMenuNode);
            var rightClickHeaders = explorerView.NodeContextMenu.Items.Select(MenuItemHeader).ToArray();
            Assert.NotEmpty(rightClickHeaders);

            explorerView.NodeContextMenu.Hide();
            Update(window);
            Assert.False(explorerView.NodeContextMenu.IsOpen);

            // Pressing the Menu key (Key.Apps) on the focused tree node opens the exact same context menu.
            Assert.True(tree.Focus());
            Update(window);
            Press(window, Key.Apps, RawInputModifiers.None, PhysicalKey.ContextMenu, null);

            Assert.True(explorerView.NodeContextMenu.IsOpen);
            Assert.Same(databasesNode, explorerView.ContextMenuNode);
            var menuKeyHeaders = explorerView.NodeContextMenu.Items.Select(MenuItemHeader).ToArray();
            Assert.Equal(rightClickHeaders, menuKeyHeaders);

            explorerView.NodeContextMenu.Hide();
            Update(window);

            // Shift+F10 also opens the same context menu.
            Press(window, Key.F10, RawInputModifiers.Shift, PhysicalKey.F10, null);
            Assert.True(explorerView.NodeContextMenu.IsOpen);
            Assert.Equal(rightClickHeaders, explorerView.NodeContextMenu.Items.Select(MenuItemHeader).ToArray());
            explorerView.NodeContextMenu.Hide();
        }
        finally { window.Close(); }

        static string MenuItemHeader(object? item) => item switch
        {
            MenuItem menuItem => menuItem.Header?.ToString() ?? string.Empty,
            Separator => "---",
            _ => string.Empty
        };
    }

    [AvaloniaFact]
    public void SH007_1_SharedKeysInMainWindowResolveAcrossEditorDocumentGridAndObjectExplorer()
    {
        var querySession = new FakeQuerySession();
        var explorerSession = new FakeExplorerSession(querySession);
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(querySession) };
        window.Show();
        try
        {
            Update(window);
            var language = ((DesktopApp)Avalonia.Application.Current!).Language;
            var (root, _) = window.Explorer.ConnectServer(explorerSession, key => language[key], language["ObjectExplorerServerNode"]);
            Update(window);

            // Open a query editor and select current word with Ctrl+W.
            window.Commands["NewQuery"].Execute(null);
            Update(window);
            var dock = FindDock(window);
            var queryTab = Assert.IsType<Document>(dock.ActiveDockable);
            var view = Assert.IsType<QueryDocumentView>(queryTab.Content);
            view.Editor.Text = "SELECT CustomerId FROM Customers";
            view.Editor.CaretOffset = 9; // inside CustomerId
            Assert.True(view.Editor.TextArea.Focus());
            Update(window);

            Press(window, Key.W, RawInputModifiers.Control, PhysicalKey.W, "w");
            Assert.Equal("CustomerId", view.Editor.SelectedText);
            Assert.Single(dock.VisibleDockables!);

            // Alt+X and Ctrl+E both execute the query in QueryEditor scope (Ctrl+E is also a chord prefix for Ctrl+E, Ctrl+W, so CompletePendingFallback runs its single-key fallback).
            view.Editor.TextArea.ClearSelection();
            Press(window, Key.X, RawInputModifiers.Alt, PhysicalKey.X, "x");
            Assert.Single(querySession.Sent);
            Press(window, Key.E, RawInputModifiers.Control, PhysicalKey.E, "e");
            window.KeyEngine.CompletePendingFallback();
            Update(window);
            Assert.Equal(2, querySession.Sent.Count);

            // F6 toggles focus between the SQL editor and the results pane.
            Assert.True(view.ResultsVisible);
            Assert.True(view.Editor.TextArea.IsFocused);
            Press(window, Key.F6, RawInputModifiers.None, PhysicalKey.F6, null);
            Assert.False(view.Editor.TextArea.IsFocused);
            Press(window, Key.F6, RawInputModifiers.None, PhysicalKey.F6, null);
            Assert.True(view.Editor.TextArea.IsFocused);

            // Ctrl+W closes the active document when its non-text content has focus.
            var nonTextContent = new Button { Focusable = true };
            var nonTextTab = new Document { Id = "non-text", Title = "Non-text document", Content = nonTextContent };
            var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
            host.Factory!.AddDockable(dock, nonTextTab);
            host.Factory.SetActiveDockable(nonTextTab);
            Update(window);
            Assert.True(nonTextContent.Focus());
            Update(window);
            Assert.Equal(2, dock.VisibleDockables!.Count);
            Assert.Same(nonTextTab, dock.ActiveDockable);

            Press(window, Key.W, RawInputModifiers.Control, PhysicalKey.W, "w");
            Assert.Single(dock.VisibleDockables!);
            Assert.Same(queryTab, dock.ActiveDockable);

            // In Object Explorer, numeric Subtract (-) collapses the expanded server root and Add (+) expands it again.
            var tree = Assert.Single(window.GetVisualDescendants().OfType<TreeView>(),
                control => control.Name == "ObjectExplorerTree");
            tree.SelectedItem = root;
            Assert.True(tree.Focus());
            Update(window);
            Assert.True(root.IsExpanded);

            Press(window, Key.Subtract, RawInputModifiers.None, PhysicalKey.NumPadSubtract, "-");
            Assert.False(root.IsExpanded);

            Press(window, Key.Add, RawInputModifiers.None, PhysicalKey.NumPadAdd, "+");
            Assert.True(root.IsExpanded);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SH007_CtrlWClosesQueryWhenItsTabHasFocus()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            window.Commands["NewQuery"].Execute(null);
            Update(window);
            var dock = FindDock(window);
            var document = Assert.IsType<Document>(dock.ActiveDockable);
            var tab = Assert.Single(window.GetVisualDescendants().OfType<DocumentTabStripItem>(),
                item => ReferenceEquals(item.DataContext, document));
            Assert.True(tab.Focus());
            Assert.True(tab.IsFocused);

            Press(window, Key.W, RawInputModifiers.Control, PhysicalKey.W, "w");

            Assert.DoesNotContain(document, dock.VisibleDockables!);
        }
        finally { window.Close(); }
    }

    private static TextBlock FindStatusText(MainWindow window) =>
        Assert.Single(window.GetVisualDescendants().OfType<TextBlock>(), text => text.Name == "StatusBarText");

    private static DocumentDock FindDock(MainWindow window)
    {
        var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
        return Assert.IsType<DocumentDock>(host.Factory!.FindDockable(host.Layout!, item => item.Id == "documents"));
    }

    private static void Press(MainWindow window, Key key, RawInputModifiers modifiers, PhysicalKey physical, string? symbol)
    {
        window.KeyPress(key, modifiers, physical, symbol);
        window.KeyRelease(key, modifiers, physical, symbol);
        Update(window);
    }

    private static void Update(MainWindow window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private sealed class FakeQuerySession : IQuerySession
    {
        public string Server => "srv01";
        public string Login => "sa";
        public int Spid => 57;
        public string Database => "Sales";
        public List<string> Sent { get; } = [];

        public Task<IQuerySession> OpenSiblingAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IQuerySession>(new FakeQuerySession());

        public Task<BatchResult> ExecuteAsync(string sql, Action<BatchEvent> receive,
            CancellationToken cancellationToken = default)
        {
            Sent.Add(sql);
            receive(new BatchEvent.BatchEnd(true));
            return Task.FromResult(new BatchResult(BatchOutcome.Succeeded, true));
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class FakeExplorerSession(FakeQuerySession querySession) : IServerSession
    {
        public ConnectionProfile Profile { get; } = new("srv01", "sa") { TrustServerCertificate = true };

        public ServerFacts Facts { get; private set; } = new("srv01", "16.0.4135", "sa", Database: "master");

        public int RefreshCount { get; private set; }

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default)
        {
            RefreshCount++;
            return Task.FromResult(Facts);
        }

        public Task LoadChildrenAsync(ObjectExplorerNode node, Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<IQuerySession> OpenQuerySessionAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IQuerySession>(querySession);

        public Task<IQuerySession> OpenQuerySessionAsync(string database, CancellationToken cancellationToken = default) =>
            OpenQuerySessionAsync(cancellationToken);

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class BlockingQuerySession : IQuerySession
    {
        public string Server => "srv01";
        public string Login => "sa";
        public int Spid => 57;
        public string Database => "Sales";
        public bool Canceled { get; private set; }

        public Task<IQuerySession> OpenSiblingAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IQuerySession>(new BlockingQuerySession());

        public async Task<BatchResult> ExecuteAsync(string sql, Action<BatchEvent> receive,
            CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken)
                .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            Canceled = cancellationToken.IsCancellationRequested;
            return new BatchResult(BatchOutcome.Canceled, true);
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
