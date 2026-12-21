using Avalonia;
using Avalonia.Controls;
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

public class QueryEditorContextMenuTests
{
    [AvaloniaFact]
    public void QE001_6_EditorContextMenuShowsItemsInOrderWithoutDroppedItems()
    {
        var window = new MainWindow { OpenDisconnectedNewQuery = true };
        window.Show();
        try
        {
            var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
            var dock = Assert.IsType<DocumentDock>(host.Factory!.FindDockable(host.Layout!, item => item.Id == "documents"));

            window.Commands["NewQuery"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            var queryTab = Assert.IsType<Document>(dock.ActiveDockable);
            var editor = Assert.IsType<QueryDocumentView>(queryTab.Content).Editor;
            var contextMenu = Assert.IsType<QueryEditorContextMenu>(editor.ContextMenu);

            var topItems = VisibleMenuNames(contextMenu);
            Assert.Equal([
                "Cut", "Copy", "Paste", "---",
                "Format SQL", "---",
                "Insert Snippet...", "Surround With...", "---",
                "Connection", "Open Server in Object Explorer", "---",
                "Execute", "Display Estimated Execution Plan", "IntelliSense Enabled", "---",
                "Include Actual Execution Plan", "Include Live Query Statistics", "Include Client Statistics", "---",
                "Results To", "---",
                "Properties Window", "---",
                "Query Options..."
            ], topItems);

            // Dropped reference-only and AI items are absent.
            string[] dropped =
            [
                "Trace Query in Profiler",
                "Trace Query in SQL Server Profiler",
                "Analyze Query in Tuning Advisor",
                "Analyze Query in Database Engine Tuning Advisor",
                "Design Query in Editor...",
                "Document",
                "Explain",
                "Fix",
                "Optimize"
            ];
            foreach (var absent in dropped)
                Assert.DoesNotContain(absent, topItems);

            var connection = Find(contextMenu, "QueryConnectionMenu");
            Assert.Equal(["Connect...", "Disconnect", "Disconnect All Queries", "Change Connection..."],
                VisibleMenuNames(connection));

            var resultsTo = Find(contextMenu, "ResultsToMenu");
            Assert.Equal(["Results to Text", "Results to Grid", "Results to File"],
                VisibleMenuNames(resultsTo));

            Assert.Equal(new KeyGesture(Key.X, KeyModifiers.Control), Find(contextMenu, "Cut").InputGesture);
            Assert.Equal(new KeyGesture(Key.C, KeyModifiers.Control), Find(contextMenu, "Copy").InputGesture);
            Assert.Equal(new KeyGesture(Key.V, KeyModifiers.Control), Find(contextMenu, "Paste").InputGesture);
            Assert.Equal(new KeyGesture(Key.F8, KeyModifiers.Alt), Find(contextMenu, "OpenServerInExplorer").InputGesture);
            Assert.Equal(new KeyGesture(Key.F5), Find(contextMenu, "ExecuteQuery").InputGesture);
            Assert.Equal(new KeyGesture(Key.L, KeyModifiers.Control), Find(contextMenu, "EstimatedPlan").InputGesture);
            Assert.Equal(new KeyGesture(Key.M, KeyModifiers.Control), Find(contextMenu, "ActualPlan").InputGesture);
            Assert.Equal(new KeyGesture(Key.S, KeyModifiers.Shift | KeyModifiers.Alt), Find(contextMenu, "ClientStatistics").InputGesture);
            Assert.Equal(new KeyGesture(Key.F4), Find(contextMenu, "PropertiesWindow").InputGesture);
            Assert.Equal(new KeyGesture(Key.T, KeyModifiers.Control), Find(resultsTo, "ResultsText").InputGesture);
            Assert.Equal(new KeyGesture(Key.D, KeyModifiers.Control), Find(resultsTo, "ResultsGrid").InputGesture);
            Assert.Equal(new KeyGesture(Key.F, KeyModifiers.Control | KeyModifiers.Shift), Find(resultsTo, "ResultsFile").InputGesture);

            string[] toggles = ["IntelliSenseEnabled", "ActualPlan", "LiveStatistics", "ClientStatistics"];
            foreach (var key in toggles)
            {
                var item = Find(contextMenu, key);
                Assert.Equal(MenuItemToggleType.CheckBox, item.ToggleType);
                var frame = Assert.IsType<Border>(item.Icon);
                Assert.Contains("menuIconFrame", frame.Classes);
            }

            Assert.All(resultsTo.Items.OfType<MenuItem>(), item =>
            {
                Assert.Equal(MenuItemToggleType.Radio, item.ToggleType);
                var frame = Assert.IsType<Border>(item.Icon);
                Assert.Contains("menuIconFrame", frame.Classes);
            });

            // P-63 (#65) implements Format SQL.
            Assert.True(Find(contextMenu, "FormatSql").Command!.CanExecute(null));
            // P-21 (#64) implements Insert Snippet.
            Assert.True(Find(contextMenu, "InsertSnippet").Command!.CanExecute(null));

            // P-22 (#94) implements Surround With.
            Assert.True(Find(contextMenu, "SurroundWith").Command!.CanExecute(null));

            // Phase 2 placeholders remain disabled until implemented.
            // P-01 (#201) implements the estimated plan and the actual plan toggle.
            Assert.True(Find(contextMenu, "EstimatedPlan").Command!.CanExecute(null));
            Assert.True(Find(contextMenu, "ActualPlan").Command!.CanExecute(null));
            // P-07 (#265) implements the live query statistics toggle.
            Assert.True(Find(contextMenu, "LiveStatistics").Command!.CanExecute(null));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task QE001_6_EditorContextMenuTracksSelectionExecutionDestinationAndConnectionState()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var session = new StubQuerySession
        {
            OnExecute = async (_, ct) =>
            {
                started.TrySetResult();
                await release.Task.WaitAsync(ct);
            }
        };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
            var dock = Assert.IsType<DocumentDock>(host.Factory!.FindDockable(host.Layout!, item => item.Id == "documents"));

            window.Commands["NewQuery"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            var queryTab = Assert.IsType<Document>(dock.ActiveDockable);
            var queryDoc = queryTab.GetValue(QueryDocument.StateProperty)!;
            var editor = Assert.IsType<QueryDocumentView>(queryTab.Content).Editor;
            var contextMenu = Assert.IsType<QueryEditorContextMenu>(editor.ContextMenu);
            editor.Text = "SELECT 1;";
            editor.ApplyOptions(editor.EditorOptions with { CutCopyWholeLine = false });
            editor.TextArea.Focus();
            Dispatcher.UIThread.RunJobs();

            var cut = Find(contextMenu, "Cut");
            var copy = Find(contextMenu, "Copy");
            var paste = Find(contextMenu, "Paste");
            var execute = Find(contextMenu, "ExecuteQuery");
            var resultsTo = Find(contextMenu, "ResultsToMenu");

            // Selection controls Cut and Copy when CutCopyWholeLine is off.
            editor.TextArea.ClearSelection();
            Dispatcher.UIThread.RunJobs();
            Assert.False(cut.Command!.CanExecute(null));
            Assert.False(copy.Command!.CanExecute(null));
            Assert.True(paste.Command!.CanExecute(null));

            editor.Select(0, 6);
            Dispatcher.UIThread.RunJobs();
            Assert.True(cut.Command.CanExecute(null));
            Assert.True(copy.Command.CanExecute(null));

            // Read-only disables Cut and Paste while keeping Copy enabled.
            editor.IsReadOnly = true;
            window.Commands.Refresh();
            Assert.False(cut.Command.CanExecute(null));
            Assert.True(copy.Command.CanExecute(null));
            Assert.False(paste.Command.CanExecute(null));
            editor.IsReadOnly = false;
            window.Commands.Refresh();

            // Results To marks Grid by default, updates on menu invocation and external command.
            AssertMarkedDestination(resultsTo, "ResultsGrid");
            Find(resultsTo, "ResultsText").Command!.Execute(null);
            Assert.Equal(ResultDestination.Text, queryDoc.Destination);
            AssertMarkedDestination(resultsTo, "ResultsText");
            window.Commands["ResultsFile"].Execute(null);
            Assert.Equal(ResultDestination.File, queryDoc.Destination);
            AssertMarkedDestination(resultsTo, "ResultsFile");
            window.Commands["ResultsGrid"].Execute(null);

            // Connection-state predicates drive Connection items.
            var connection = Find(contextMenu, "QueryConnectionMenu");
            Assert.False(Find(connection, "ConnectQuery").Command!.CanExecute(null));
            Assert.True(Find(connection, "DisconnectQuery").Command!.CanExecute(null));
            Assert.True(Find(connection, "DisconnectAllQueries").Command!.CanExecute(null));
            Assert.True(Find(connection, "ChangeConnection").Command!.CanExecute(null));

            // QE-005 §5: Open Server in Object Explorer is enabled while the editor is connected.
            Assert.True(Find(contextMenu, "OpenServerInExplorer").Command!.CanExecute(null));

            // Execute disables while running and re-enables on completion.
            Assert.True(execute.Command!.CanExecute(null));
            execute.Command.Execute(null);
            await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Dispatcher.UIThread.RunJobs();
            Assert.False(execute.Command.CanExecute(null));
            Assert.False(Find(connection, "DisconnectQuery").Command!.CanExecute(null));
            Assert.False(Find(connection, "ChangeConnection").Command!.CanExecute(null));
            Assert.False(Find(resultsTo, "ResultsText").Command!.CanExecute(null));

            release.TrySetResult();
            await WaitUntilAsync(() => !queryDoc.IsExecuting);
            Assert.True(execute.Command.CanExecute(null));
            Assert.True(Find(connection, "DisconnectQuery").Command!.CanExecute(null));
            Assert.True(Find(connection, "ChangeConnection").Command!.CanExecute(null));
            Assert.True(Find(resultsTo, "ResultsText").Command!.CanExecute(null));
        }
        finally
        {
            release.TrySetResult();
            window.Close();
        }
    }

    [AvaloniaFact]
    public void QE001_6_ContextMenuCommandOpensEditorMenuAndFocusesEditor()
    {
        var window = new MainWindow { OpenDisconnectedNewQuery = true };
        window.Show();
        try
        {
            var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
            var dock = Assert.IsType<DocumentDock>(host.Factory!.FindDockable(host.Layout!, item => item.Id == "documents"));

            window.Commands["NewQuery"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            var queryTab = Assert.IsType<Document>(dock.ActiveDockable);
            var editor = Assert.IsType<QueryDocumentView>(queryTab.Content).Editor;
            var contextMenu = Assert.IsType<QueryEditorContextMenu>(editor.ContextMenu);

            editor.TextArea.Focus();
            Dispatcher.UIThread.RunJobs();

            window.Commands["ContextMenu"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.True(contextMenu.IsOpen);
            Assert.True(contextMenu.Bounds.Width > 0 && contextMenu.Bounds.Height > 0);

            contextMenu.Close();
            Dispatcher.UIThread.RunJobs();
            Assert.False(contextMenu.IsOpen);

            // Opening the context menu while focus is elsewhere activates the editor's command scope
            // and preserves it while the menu popup holds focus.
            var tree = Assert.Single(window.GetVisualDescendants().OfType<ObjectExplorerView>()).Tree;
            tree.Focus();
            Dispatcher.UIThread.RunJobs();
            Assert.False(Find(contextMenu, "Paste").Command!.CanExecute(null));

            contextMenu.Open(editor);
            Dispatcher.UIThread.RunJobs();
            Assert.True(contextMenu.IsOpen);
            Assert.True(Find(contextMenu, "Paste").Command!.CanExecute(null));

            contextMenu.Close();
            Dispatcher.UIThread.RunJobs();
        }
        finally
        {
            window.Close();
        }
    }

    private static string[] VisibleMenuNames(ItemsControl parent) =>
        [.. parent.Items.OfType<Control>().Where(item => item.IsVisible).Select(item => item switch
        {
            Separator => "---",
            MenuItem menuItem => menuItem.Header?.ToString()?.Replace("_", string.Empty, StringComparison.Ordinal) ?? string.Empty,
            _ => string.Empty
        })];

    private static MenuItem Find(ItemsControl parent, string name) =>
        Assert.Single(parent.Items.OfType<MenuItem>(), item => item.Name == name);

    private static void AssertMarkedDestination(MenuItem resultsTo, string expectedName)
    {
        var items = resultsTo.Items.OfType<MenuItem>().ToArray();
        Assert.Equal(3, items.Length);
        var checkedItems = items.Where(item => item.IsChecked).ToArray();
        Assert.Equal(expectedName, Assert.Single(checkedItems).Name);
        foreach (var item in items)
        {
            var frame = Assert.IsType<Border>(item.Icon);
            Assert.Contains("menuIconFrame", frame.Classes);
            Assert.Equal(item.Name == expectedName, frame.Classes.Contains("selected"));
        }
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition())
        {
            Dispatcher.UIThread.RunJobs();
            if (DateTime.UtcNow > deadline)
                throw new TimeoutException("Timed out waiting for condition.");
            await Task.Delay(10);
        }
        Dispatcher.UIThread.RunJobs();
    }

    private sealed class StubQuerySession : IQuerySession
    {
        public string Server => "stub-server";
        public string Database => "master";
        public string Login => "sa";
        public int Spid => 52;
        public Func<Action<BatchEvent>, CancellationToken, Task>? OnExecute { get; init; }

        public async Task<BatchResult> ExecuteAsync(string sql, Action<BatchEvent> receive,
            CancellationToken cancellationToken = default)
        {
            if (OnExecute != null)
                await OnExecute(receive, cancellationToken);
            receive(new BatchEvent.BatchEnd(true));
            return new BatchResult(BatchOutcome.Succeeded, true);
        }

        public Task<IQuerySession> OpenSiblingAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IQuerySession>(this);

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
