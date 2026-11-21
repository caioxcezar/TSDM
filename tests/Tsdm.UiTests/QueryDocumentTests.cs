using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Avalonia.Controls;
using Tsdm.App;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

public class QueryDocumentTests
{
    [AvaloniaFact]
    public async Task QE001_ClosedRunningTabDropsLateOutputAndNewTabKeepsItsOwn()
    {
        var release = new TaskCompletionSource();
        var old = new FakeQuerySession
        {
            OnExecute = async receive =>
            {
                // Queued for display before the tab closes.
                receive(new BatchEvent.Columns(0, [new ResultColumn("old", "int", false)]));
                await release.Task;
                // Delivered after the tab closed, ignoring cancellation.
                receive(new BatchEvent.Row(0, ["old row"]));
                receive(new BatchEvent.Diagnostic(50000, 16, 1, 1, null, "old message"));
            }
        };
        var current = new FakeQuerySession
        {
            OnExecute = receive =>
            {
                receive(new BatchEvent.Columns(0, [new ResultColumn("new", "int", false)]));
                receive(new BatchEvent.Row(0, ["new row"]));
                return Task.CompletedTask;
            }
        };
        var sessions = new Queue<FakeQuerySession>([old, current]);
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(sessions.Dequeue()) };
        window.Show();
        try
        {
            var dock = FindDock(window);
            var closedTab = OpenQuery(window, dock);
            var closed = State(closedTab);
            Assert.IsType<QueryDocumentView>(closedTab.Content).Editor.Text = "SELECT old;";
            // Close without the save prompt; this test covers late output only.
            closedTab.IsModified = false;
            window.Commands["ExecuteQuery"].Execute(null);
            Assert.True(closed.IsExecuting);
            window.Commands["CloseDocument"].Execute(null);
            Update(window);
            Assert.Empty(dock.VisibleDockables!);

            var openTab = OpenQuery(window, dock);
            var open = State(openTab);
            Assert.IsType<QueryDocumentView>(openTab.Content).Editor.Text = "SELECT new;";
            await open.ExecuteAsync();
            Update(window);

            release.SetResult();
            await Task.Run(() => old.Executed);
            Update(window);

            Assert.Same(openTab, Assert.Single(dock.VisibleDockables!));
            Assert.True(closed.IsClosed);
            Assert.True(old.Disposed);
            Assert.Equal(string.Empty, closed.Output);
            Assert.Equal("new\nnew row\n", open.Output.ReplaceLineEndings("\n"));
            Assert.Equal("Query executed successfully.", open.Status);
            Assert.False(open.IsExecuting);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void QE001_CtrlNWithConnectedServerTitlesTabWithServerDatabaseLoginAndSpid()
    {
        var window = new MainWindow
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(new FakeQuerySession { Spid = 57 })
        };
        window.Show();
        try
        {
            var dock = FindDock(window);
            PressNewQuery(window);
            Assert.Equal("SQLQuery1.sql - srv01.Sales (sa (57))", dock.ActiveDockable!.Title);
            Assert.Equal("SQLQuery1.sql - srv01.Sales - TSDM", window.Title);

            // The active editor's connection parameters open the next editor's session.
            PressNewQuery(window);
            Assert.Equal("SQLQuery2.sql - srv01.Sales (sa (58))", dock.ActiveDockable!.Title);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void QE001_SecondNewQueryIsNumberTwoEvenIfFirstWasClosed()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var dock = FindDock(window);
            Assert.Equal("SQLQuery1.sql - not connected", OpenQuery(window, dock).Title);
            window.Commands["CloseDocument"].Execute(null);
            Update(window);
            Assert.Empty(dock.VisibleDockables!);
            Assert.Equal("SQLQuery2.sql - not connected", OpenQuery(window, dock).Title);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void QE001_ResultsPaneHiddenUntilFirstExecutionThenCtrlRToggles()
    {
        var window = new MainWindow
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(new FakeQuerySession())
        };
        window.Show();
        try
        {
            var tab = OpenQuery(window, FindDock(window));
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            Assert.True(view.Editor.TextArea.IsFocused);
            Assert.False(view.ResultsPane.IsVisible);

            Press(window, Key.R, RawInputModifiers.Control, PhysicalKey.R, "r");
            Assert.False(view.ResultsPane.IsVisible);

            Press(window, Key.F5, RawInputModifiers.None, PhysicalKey.F5, null);
            Assert.True(view.ResultsPane.IsVisible);
            Assert.Equal(45, view.RowDefinitions[0].Height.Value);
            Assert.Equal(55, view.RowDefinitions[2].Height.Value);

            Press(window, Key.R, RawInputModifiers.Control, PhysicalKey.R, "r");
            Assert.False(view.ResultsPane.IsVisible);
            Press(window, Key.R, RawInputModifiers.Control, PhysicalKey.R, "r");
            Assert.True(view.ResultsPane.IsVisible);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE001_UseOtherDbShowsNewDatabaseInTabTitle()
    {
        var release = new TaskCompletionSource();
        var session = new FakeQuerySession();
        session.OnExecute = async _ =>
        {
            await release.Task;
            session.Database = "otherdb";
        };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var tab = OpenQuery(window, FindDock(window));
            Assert.IsType<QueryDocumentView>(tab.Content).Editor.Text = "USE otherdb;";
            var running = State(tab).ExecuteAsync();
            Assert.Equal("SQLQuery1.sql - Executing...", tab.Title);
            release.SetResult();
            await running;
            Update(window);
            Assert.Equal("USE otherdb;", session.LastSql);
            Assert.Equal("SQLQuery1.sql - srv01.otherdb (sa (57))", tab.Title);
            Assert.Equal("SQLQuery1.sql - srv01.otherdb* - TSDM", window.Title);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE002_TextCanBeEditedWhileQueryIsExecuting()
    {
        var release = new TaskCompletionSource();
        var session = new FakeQuerySession { OnExecute = _ => release.Task };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var tab = OpenQuery(window, FindDock(window));
            var editor = Assert.IsType<QueryDocumentView>(tab.Content).Editor;
            editor.Text = "SELECT 1;";
            editor.CaretOffset = editor.Text.Length;
            var running = State(tab).ExecuteAsync();
            Update(window);
            Assert.True(State(tab).IsExecuting);
            Assert.False(editor.IsReadOnly);

            editor.TextArea.Focus();
            foreach (var character in "\nSELECT 2;")
                window.KeyTextInput(character.ToString());
            Update(window);
            Assert.Equal("SELECT 1;\nSELECT 2;", editor.Text.ReplaceLineEndings("\n"));
            Assert.True(editor.CanUndo);

            release.SetResult();
            await running;
            Update(window);
            Assert.Equal("SELECT 1;", session.LastSql);
            Assert.Equal("SELECT 1;\nSELECT 2;", editor.Text.ReplaceLineEndings("\n"));
            Assert.False(State(tab).IsExecuting);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE003_ExecuteSendsEachBatchAndShowsLoopMessages()
    {
        var session = new FakeQuerySession
        {
            OnExecute = receive =>
            {
                receive(new BatchEvent.Diagnostic(0, 0, 1, 1, null, "x"));
                return Task.CompletedTask;
            }
        };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var tab = OpenQuery(window, FindDock(window));
            Assert.IsType<QueryDocumentView>(tab.Content).Editor.Text = "PRINT 'a'\ngo -- first\nPRINT 'x'\nGO 2";
            await State(tab).ExecuteAsync();
            Update(window);
            Assert.Equal(["PRINT 'a'\n", "PRINT 'x'\n", "PRINT 'x'\n"],
                session.Sent.Select(sql => sql.ReplaceLineEndings("\n")));
            Assert.Equal("x\nBeginning execution loop\nx\nx\nBatch execution completed 2 times.\n",
                State(tab).Output.ReplaceLineEndings("\n"));
            Assert.Equal("Query executed successfully.", State(tab).Status);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE003_EmptyEditorSendsNoBatch()
    {
        var session = new FakeQuerySession();
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var tab = OpenQuery(window, FindDock(window));
            Assert.IsType<QueryDocumentView>(tab.Content).Editor.Text = "\n  \nGO\n";
            await State(tab).ExecuteAsync();
            Update(window);
            Assert.Empty(session.Sent);
            Assert.Equal("Query executed successfully.", State(tab).Status);
        }
        finally { window.Close(); }
    }

    private static QueryDocument State(Document tab) => tab.GetValue(QueryDocument.StateProperty)!;

    private static void PressNewQuery(MainWindow window) =>
        Press(window, Key.N, RawInputModifiers.Control, PhysicalKey.N, "n");

    private static void Press(MainWindow window, Key key, RawInputModifiers modifiers, PhysicalKey physical, string? symbol)
    {
        window.KeyPress(key, modifiers, physical, symbol);
        window.KeyRelease(key, modifiers, physical, symbol);
        Update(window);
    }

    private static Document OpenQuery(MainWindow window, DocumentDock dock)
    {
        window.Commands["NewQuery"].Execute(null);
        Update(window);
        return Assert.IsType<Document>(dock.ActiveDockable);
    }

    private static DocumentDock FindDock(MainWindow window)
    {
        var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
        return Assert.IsType<DocumentDock>(host.Factory!.FindDockable(host.Layout!, item => item.Id == "documents"));
    }

    private static void Update(MainWindow window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private sealed class FakeQuerySession : IQuerySession
    {
        private readonly TaskCompletionSource _executed = new();

        public string Server => "srv01";
        public string Login => "sa";
        public int Spid { get; init; } = 57;
        public string Database { get; set; } = "Sales";
        public Func<Action<BatchEvent>, Task>? OnExecute { get; set; }
        public string? LastSql { get; private set; }
        public List<string> Sent { get; } = [];
        public bool Disposed { get; private set; }
        public Task Executed => _executed.Task;

        public Task<IQuerySession> OpenSiblingAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IQuerySession>(new FakeQuerySession { Spid = Spid + 1, Database = Database });

        public async Task<BatchResult> ExecuteAsync(string sql, Action<BatchEvent> receive,
            CancellationToken cancellationToken = default)
        {
            LastSql = sql;
            Sent.Add(sql);
            if (OnExecute != null)
                await OnExecute(receive);
            receive(new BatchEvent.BatchEnd(true));
            _executed.TrySetResult();
            return new BatchResult(BatchOutcome.Succeeded, true);
        }

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            return ValueTask.CompletedTask;
        }
    }
}
