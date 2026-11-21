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

            // Outside TextEditor scope (focus in Object Explorer), Ctrl+K is not bound to CommentSelection.
            var tree = Assert.Single(window.GetVisualDescendants().OfType<TreeView>(),
                control => control.Name == "ObjectExplorerTree");
            Assert.True(tree.Focus());
            Update(window);

            Press(window, Key.K, RawInputModifiers.Control, PhysicalKey.K, null);
            Assert.Equal("Ready", status.Text);
            Press(window, Key.C, RawInputModifiers.Control, PhysicalKey.C, null);
            Assert.Equal("SELECT 1", editor.Text);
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

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
