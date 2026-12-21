using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Avalonia.Controls;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

public partial class QueryDocumentTests
{
    [AvaloniaFact]
    public async Task QE001_ClosedRunningTabDropsLateOutputAndNewTabKeepsItsOwn()
    {
        using var paths = new TemporaryMessageSettings();
        paths.Store.Set(SettingsStore.CheckOpenTransactionsOnClose, false);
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
        var window = new MainWindow(null, paths.Store)
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(sessions.Dequeue())
        };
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
            await WaitUntilAsync(window, () => window.OwnedWindows.Any(child => child.Name == "CancelExecutingQueryDialog"));
            var cancelPrompt = Assert.Single(window.OwnedWindows, child => child.Name == "CancelExecutingQueryDialog");
            Click(Find<Button>(cancelPrompt, "Yes"));
            await WaitUntilAsync(window, () => dock.VisibleDockables!.Count == 0);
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
            Assert.Empty(Pane(closedTab).Grids);
            var grid = Assert.Single(Pane(openTab).Grids);
            Assert.Equal(["new"], grid.Columns);
            Assert.Equal(["new row"], Rows(grid));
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
    public void QE001_ResultsPaneStartsHiddenAndCtrlRTogglesBeforeAndAfterExecution()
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
            Assert.True(view.ResultsPane.IsVisible);
            Assert.False(window.Commands["NextPane"].CanExecute(null));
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
            Assert.StartsWith("x\nBeginning execution loop\nx\nx\nBatch execution completed 2 times.\n\nCompletion time: ",
                State(tab).Output.ReplaceLineEndings("\n"), StringComparison.Ordinal);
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

    [AvaloniaFact]
    public void QE003_F5WithoutSelection_RunsWholeText()
    {
        var session = new FakeQuerySession();
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var tab = OpenQuery(window, FindDock(window));
            var editor = Assert.IsType<QueryDocumentView>(tab.Content).Editor;
            editor.Text = "SELECT 1;\nSELECT 2;";
            editor.CaretOffset = 3;
            Assert.True(editor.TextArea.Selection.IsEmpty);

            Press(window, Key.F5, RawInputModifiers.None, PhysicalKey.F5, null);
            Assert.Equal("SELECT 1;\nSELECT 2;", Assert.Single(session.Sent).ReplaceLineEndings("\n"));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void QE003_F5WithSelection_RunsOnlySelectedText()
    {
        var session = new FakeQuerySession
        {
            // The server reports line 2 of the batch it received.
            OnExecute = receive =>
            {
                receive(new BatchEvent.Diagnostic(102, 15, 1, 2, null, "Incorrect syntax."));
                return Task.CompletedTask;
            }
        };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var tab = OpenQuery(window, FindDock(window));
            var editor = Assert.IsType<QueryDocumentView>(tab.Content).Editor;
            editor.Text = "SELECT 1;\nSELECT 2;\nSELECT 3;\nSELEC 4;\nSELECT 5;";
            var start = editor.Text.IndexOf("SELECT 3", StringComparison.Ordinal);
            editor.Select(start, editor.Text.IndexOf("SELECT 5", StringComparison.Ordinal) - 1 - start);
            Assert.Equal("SELECT 3;\nSELEC 4;", editor.SelectedText.ReplaceLineEndings("\n"));

            Press(window, Key.F5, RawInputModifiers.None, PhysicalKey.F5, null);
            Assert.Equal("SELECT 3;\nSELEC 4;", Assert.Single(session.Sent).ReplaceLineEndings("\n"));
            // Server line 2 of a selection starting on editor line 3 is editor line 4 (QE-003 §7).
            Assert.StartsWith("Msg 102, Level 15, State 1, Line 4\n", State(tab).Output.ReplaceLineEndings("\n"),
                StringComparison.Ordinal);
            Assert.Equal("SELECT 3;\nSELEC 4;", editor.SelectedText.ReplaceLineEndings("\n"));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE003_ExecuteClearsPreviousResultsAndMessages()
    {
        var release = new TaskCompletionSource();
        var calls = 0;
        var session = new FakeQuerySession
        {
            OnExecute = async receive =>
            {
                if (++calls == 1)
                {
                    receive(new BatchEvent.Columns(0, [new ResultColumn("first", "int", false)]));
                    receive(new BatchEvent.Diagnostic(50000, 16, 1, 1, null, "first error"));
                    return;
                }
                await release.Task;
                receive(new BatchEvent.Diagnostic(0, 0, 1, 1, null, "second"));
            }
        };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var tab = OpenQuery(window, FindDock(window));
            Assert.IsType<QueryDocumentView>(tab.Content).Editor.Text = "SELECT 1;";
            await State(tab).ExecuteAsync();
            Update(window);
            Assert.Contains("first error", State(tab).Output, StringComparison.Ordinal);

            var running = State(tab).ExecuteAsync();
            Update(window);
            Assert.True(State(tab).IsExecuting);
            Assert.Equal(string.Empty, State(tab).Output);
            Assert.Equal("Executing query...", State(tab).Status);

            release.SetResult();
            await running;
            Update(window);
            Assert.StartsWith("second\n\nCompletion time: ", State(tab).Output.ReplaceLineEndings("\n"), StringComparison.Ordinal);
            Assert.Equal("Query executed successfully.", State(tab).Status);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE003_TwoEditorsExecuteAtTheSameTime()
    {
        var firstRelease = new TaskCompletionSource();
        var secondRelease = new TaskCompletionSource();
        var first = new FakeQuerySession
        {
            OnExecute = async receive =>
            {
                receive(new BatchEvent.Diagnostic(0, 0, 1, 1, null, "first started"));
                await firstRelease.Task;
                receive(new BatchEvent.Diagnostic(0, 0, 1, 1, null, "first done"));
            }
        };
        var second = new FakeQuerySession
        {
            Spid = 58,
            OnExecute = async receive =>
            {
                receive(new BatchEvent.Diagnostic(0, 0, 1, 1, null, "second started"));
                await secondRelease.Task;
                receive(new BatchEvent.Diagnostic(0, 0, 1, 1, null, "second done"));
            }
        };
        first.Sibling = second;
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(first) };
        window.Show();
        try
        {
            var dock = FindDock(window);
            var firstTab = OpenQuery(window, dock);
            Assert.IsType<QueryDocumentView>(firstTab.Content).Editor.Text = "SELECT 'first';";
            var secondTab = OpenQuery(window, dock);
            Assert.IsType<QueryDocumentView>(secondTab.Content).Editor.Text = "SELECT 'second';";
            Assert.NotSame(firstTab, secondTab);

            window.Commands["ExecuteQuery"].Execute(null);
            dock.ActiveDockable = firstTab;
            Update(window);
            // The other editor's execution does not disable Execute here.
            Assert.True(window.Commands["ExecuteQuery"].CanExecute(null));
            window.Commands["ExecuteQuery"].Execute(null);
            Update(window);
            // Both run on their own sessions while neither has finished.
            Assert.True(State(firstTab).IsExecuting);
            Assert.True(State(secondTab).IsExecuting);
            Assert.Equal(["SELECT 'first';"], first.Sent);
            Assert.Equal(["SELECT 'second';"], second.Sent);
            Assert.Equal("first started\n", State(firstTab).Output.ReplaceLineEndings("\n"));
            Assert.Equal("second started\n", State(secondTab).Output.ReplaceLineEndings("\n"));

            secondRelease.SetResult();
            await Task.Run(() => second.Executed);
            await WaitUntilAsync(window, () => !State(secondTab).IsExecuting);
            Assert.False(State(secondTab).IsExecuting);
            Assert.True(State(firstTab).IsExecuting);
            Assert.StartsWith("second started\nsecond done\n\nCompletion time: ", State(secondTab).Output.ReplaceLineEndings("\n"), StringComparison.Ordinal);

            firstRelease.SetResult();
            await Task.Run(() => first.Executed);
            await WaitUntilAsync(window, () => !State(firstTab).IsExecuting);
            Assert.False(State(firstTab).IsExecuting);
            Assert.StartsWith("first started\nfirst done\n\nCompletion time: ", State(firstTab).Output.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE003_ExecutingInDisconnectedEditorOpensConnectDialogFirst()
    {
        var session = new FakeQuerySession();
        ConnectionProfile? submitted = null;
        var window = new MainWindow
        {
            OpenQuerySession = (profile, _, _, _) =>
            {
                submitted = profile;
                return Task.FromResult<IQuerySession>(session);
            }
        };
        window.Show();
        try
        {
            var tab = OpenQuery(window, FindDock(window));
            Assert.Equal("SQLQuery1.sql - not connected", tab.Title);
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            view.Editor.Text = "SELECT 1;";
            Assert.True(window.Commands["ExecuteQuery"].CanExecute(null));

            // Cancel: nothing runs and the editor stays disconnected.
            Press(window, Key.F5, RawInputModifiers.None, PhysicalKey.F5, null);
            var dialog = Assert.IsType<ConnectDialog>(Assert.Single(window.OwnedWindows));
            Assert.False(window.Commands["ExecuteQuery"].CanExecute(null));
            Click(Find<Button>(dialog, "Cancel"));
            Update(window);
            Assert.Empty(window.OwnedWindows);
            Assert.Empty(session.Sent);
            Assert.False(view.ResultsVisible);
            Assert.Null(State(tab).Session);
            Assert.Equal("SQLQuery1.sql - not connected", tab.Title);
            Assert.True(window.Commands["ExecuteQuery"].CanExecute(null));

            // Connect: the editor attaches the session, then runs.
            Press(window, Key.F5, RawInputModifiers.None, PhysicalKey.F5, null);
            dialog = Assert.IsType<ConnectDialog>(Assert.Single(window.OwnedWindows));
            Find<TextBox>(dialog, "ServerName").Text = "srv01";
            Find<TextBox>(dialog, "Login").Text = "sa";
            Find<TextBox>(dialog, "Password").Text = "test-secret";
            Update(window);
            Assert.True(Find<Button>(dialog, "Connect").IsEnabled);
            Click(Find<Button>(dialog, "Connect"));
            await session.Executed.WaitAsync(TimeSpan.FromSeconds(10));
            Update(window);
            Assert.Empty(window.OwnedWindows);
            Assert.Equal("srv01", submitted?.Server);
            Assert.Same(session, State(tab).Session);
            Assert.Equal(["SELECT 1;"], session.Sent);
            Assert.Equal("Query executed successfully.", State(tab).Status);
            Assert.Equal("SQLQuery1.sql - srv01.Sales (sa (57))", tab.Title);
        }
        finally { window.Close(); }
    }

    private static QueryDocument State(Document tab) => tab.GetValue(QueryDocument.StateProperty)!;

    private static ResultsPane Pane(Document tab) => Assert.IsType<QueryDocumentView>(tab.Content).ResultsPane;

    private static string[] Rows(ResultGrid grid) =>
        [.. Enumerable.Range(0, grid.RowCount).Select(row => string.Join('|', grid.Store.Read(row).Select(cell => cell ?? "NULL")))];

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static T Find<T>(Window window, string name) where T : Control =>
        Assert.Single(window.GetLogicalDescendants().OfType<T>(), control => control.Name == name);

    private static void PressNewQuery(MainWindow window) =>
        Press(window, Key.N, RawInputModifiers.Control, PhysicalKey.N, "n");

    private static void Press(MainWindow window, Key key, RawInputModifiers modifiers, PhysicalKey physical, string? symbol)
    {
        window.KeyPress(key, modifiers, physical, symbol);
        window.KeyRelease(key, modifiers, physical, symbol);
        window.KeyEngine.CompletePendingFallback();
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
        public string? EngineVersion { get; init; }
        public string? EngineProductLevel { get; init; }
        public bool? IsEncrypted { get; init; }
        public ConnectionProfile? Profile { get; init; }
        public int? TdsProtocolVersion { get; init; }
        public Func<Action<BatchEvent>, Task>? OnExecute { get; set; }
        public Func<Action<BatchEvent>, CancellationToken, Task<BatchResult>>? RunBatch { get; init; }
        public Func<ClientStatistics>? CaptureStatistics { get; init; }
        public Func<IReadOnlyList<ScriptBatch>, Action<BatchEvent>, int, CancellationToken, Task<BatchResult>>? RunParse { get; init; }
        public string? LastSql { get; private set; }
        public List<string> Sent { get; } = [];
        public List<string> AppliedOptionsSql { get; } = [];
        public int? CommandTimeoutSeconds { get; set; }
        public IIntelliSenseMetadataSource? MetadataSource { get; init; }
        public bool Disposed { get; private set; }
        public int? OpenTransactions { get; set; } = 0;
        public int TransactionChecks { get; private set; }
        public bool Committed { get; private set; }
        public Task Executed => _executed.Task;

        public FakeQuerySession? Sibling { get; set; }

        public Func<OutputLogStore?, IServerSession>? OnOpenServerSession { get; init; }

        public Task<IServerSession> OpenServerSessionAsync(CancellationToken cancellationToken = default,
            OutputLogStore? outputLog = null) =>
            Task.FromResult(OnOpenServerSession?.Invoke(outputLog) ?? throw new NotSupportedException());

        public Exception? SiblingError { get; set; }
        public List<string> DatabaseChanges { get; } = [];

        public Exception? ChangeDatabaseError { get; set; }
        public bool? SiblingOpenedWithInteractionSuppressed { get; private set; }

        public Task<IQuerySession> OpenSiblingAsync(CancellationToken cancellationToken = default)
        {
            SiblingOpenedWithInteractionSuppressed = EntraSignIn.IsInteractionSuppressed;
            return SiblingError is { } error
                ? Task.FromException<IQuerySession>(error)
                : Task.FromResult<IQuerySession>(Sibling ?? new FakeQuerySession { Spid = Spid + 1, Database = Database });
        }

        public IIntelliSenseMetadataSource? CreateMetadataSource() => MetadataSource;

        /// <summary>The Live Query Statistics sampler each live run gets; null means live statistics are unsupported.</summary>
        public Func<ILiveQueryStatisticsSource>? LiveSource { get; init; }

        public ILiveQueryStatisticsSource? CreateLiveQueryStatisticsSource() => LiveSource?.Invoke();

        public Task ChangeDatabaseAsync(string database, CancellationToken cancellationToken = default)
        {
            if (ChangeDatabaseError is { } error)
                return Task.FromException(error);
            DatabaseChanges.Add(database);
            Database = database;
            return Task.CompletedTask;
        }

        public bool IsOpen { get; set; } = true;

        /// <summary>Replaces the Available Databases fetch; may close the session or throw.</summary>
        public Func<FakeQuerySession, IReadOnlyList<string>>? OnListDatabases { get; init; }

        public Task<IReadOnlyList<string>> ListDatabasesAsync(CancellationToken cancellationToken = default)
        {
            try
            {
                return Task.FromResult(OnListDatabases?.Invoke(this) ?? [Database]);
            }
            catch (Exception error)
            {
                return Task.FromException<IReadOnlyList<string>>(error);
            }
        }

        /// <summary>Runs before an options batch is recorded; may close the session or throw.</summary>
        public Action<FakeQuerySession, string>? OnApplyOptions { get; set; }

        public Task ApplyOptionsAsync(string sql, CancellationToken cancellationToken = default)
        {
            try
            {
                OnApplyOptions?.Invoke(this, sql);
            }
            catch (Exception error)
            {
                return Task.FromException(error);
            }
            if (!string.IsNullOrWhiteSpace(sql))
                AppliedOptionsSql.Add(sql);
            return Task.CompletedTask;
        }

        public async Task<BatchResult> ExecuteAsync(string sql, Action<BatchEvent> receive,
            CancellationToken cancellationToken = default)
        {
            LastSql = sql;
            Sent.Add(sql);
            if (RunBatch != null)
                return await RunBatch(receive, cancellationToken);
            if (OnExecute != null)
                await OnExecute(receive);
            receive(new BatchEvent.BatchEnd(true));
            _executed.TrySetResult();
            return new BatchResult(BatchOutcome.Succeeded, true);
        }

        public Task<BatchResult> ParseAsync(IReadOnlyList<ScriptBatch> batches, Action<BatchEvent> receive,
            int firstLine = 1, CancellationToken cancellationToken = default) =>
            RunParse!(batches, receive, firstLine, cancellationToken);

        public async Task<BatchResult> ExecuteWithStatisticsAsync(IReadOnlyList<ScriptBatch> batches,
            Action<BatchEvent> receive, int firstLine = 1, CancellationToken cancellationToken = default)
        {
            var result = await BatchScriptRunner.RunAsync(this, batches, receive, firstLine, cancellationToken);
            return result with { Statistics = CaptureStatistics?.Invoke() };
        }

        /// <summary>The showplan XML each plan request returns per batch; null means plans are unsupported.</summary>
        public Func<string, string>? PlanFor { get; init; }
        public List<string> EstimatedPlanRequests { get; } = [];
        public int ActualPlanRuns { get; private set; }

        public Task<BatchResult> DisplayEstimatedPlanAsync(IReadOnlyList<ScriptBatch> batches,
            Action<BatchEvent> receive, int firstLine = 1, CancellationToken cancellationToken = default)
        {
            foreach (var batch in batches)
            {
                EstimatedPlanRequests.Add(batch.Text);
                receive(new BatchEvent.Plan(PlanFor!(batch.Text)));
                receive(new BatchEvent.BatchEnd(true));
            }
            return Task.FromResult(new BatchResult(BatchOutcome.Succeeded, true));
        }

        public async Task<BatchResult> ExecuteWithActualPlanAsync(IReadOnlyList<ScriptBatch> batches,
            Action<BatchEvent> receive, bool collectStatistics, int firstLine = 1,
            CancellationToken cancellationToken = default)
        {
            ActualPlanRuns++;
            var result = await BatchScriptRunner.RunAsync(this, batches, item =>
            {
                if (item is BatchEvent.BatchEnd)
                    receive(new BatchEvent.Plan(PlanFor!(LastSql!)));
                receive(item);
            }, firstLine, cancellationToken);
            return collectStatistics ? result with { Statistics = CaptureStatistics?.Invoke() } : result;
        }

        public Task<int?> GetOpenTransactionCountAsync(CancellationToken cancellationToken = default)
        {
            TransactionChecks++;
            return Task.FromResult(OpenTransactions);
        }

        public Task CommitTransactionsAsync(CancellationToken cancellationToken = default)
        {
            Assert.False(Disposed);
            Committed = true;
            OpenTransactions = 0;
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            return ValueTask.CompletedTask;
        }
    }
}
