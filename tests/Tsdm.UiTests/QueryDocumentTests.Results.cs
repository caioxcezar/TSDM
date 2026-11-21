using System.Text;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Dock.Model.Avalonia.Controls;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

/// <summary>Q-17: results pane container (QE-006 §7, §8, §11).</summary>
public partial class QueryDocumentTests
{
    private static readonly ResultColumn[] CustomerColumns =
        [new("CustomerId", "int", false), new("Day", "date", true)];

    private static Document OpenSelect(MainWindow window)
    {
        var tab = OpenQuery(window, FindDock(window));
        Assert.IsType<QueryDocumentView>(tab.Content).Editor.Text = "SELECT CustomerId, Day FROM Customers;";
        return tab;
    }

    private static Task SelectTwoCustomers(Action<BatchEvent> receive)
    {
        receive(new BatchEvent.Columns(0, CustomerColumns));
        receive(new BatchEvent.Row(0, ["1", "2026-11-15"]));
        receive(new BatchEvent.Row(0, ["2", null]));
        receive(new BatchEvent.SetEnd(0));
        receive(new BatchEvent.RowCount(0, 2));
        return Task.CompletedTask;
    }

    [AvaloniaFact]
    public async Task QE006_SelectByDefaultShowsResultsGridAndMessagesTabsAtTop()
    {
        var window = new MainWindow
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(new FakeQuerySession { OnExecute = SelectTwoCustomers })
        };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            Assert.Equal(ResultDestination.Grid, State(tab).Destination);
            await State(tab).ExecuteAsync();
            Update(window);

            var pane = Pane(tab);
            Assert.Equal(Avalonia.Controls.Dock.Top, pane.Tabs.TabStripPlacement);
            Assert.Equal([pane.ResultsTab, pane.MessagesTab], pane.Tabs.Items.Cast<TabItem>());
            Assert.True(pane.ResultsTab.IsVisible);
            Assert.True(pane.MessagesTab.IsVisible);
            Assert.Same(pane.ResultsTab, pane.Tabs.SelectedItem);
            Assert.Equal(18, pane.ResultsTab.Bounds.Height);
            var grid = Assert.Single(pane.Grids);
            Assert.Same(pane.ResultsTab.Content, grid.Parent);
            Assert.Equal(["CustomerId", "Day"], grid.Columns);
            Assert.Equal(["1|2026-11-15", "2|NULL"], Rows(grid));
            Assert.StartsWith("\n(2 rows affected)\n\nCompletion time: ", State(tab).Output, StringComparison.Ordinal);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE006_SelectWithNoRowsShowsGridWithHeadersOnly()
    {
        var session = new FakeQuerySession
        {
            OnExecute = receive =>
            {
                receive(new BatchEvent.Columns(0, CustomerColumns));
                receive(new BatchEvent.SetEnd(0));
                receive(new BatchEvent.RowCount(0, 0));
                return Task.CompletedTask;
            }
        };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            await State(tab).ExecuteAsync();
            Update(window);

            var pane = Pane(tab);
            Assert.True(pane.ResultsTab.IsVisible);
            Assert.Same(pane.ResultsTab, pane.Tabs.SelectedItem);
            var grid = Assert.Single(pane.Grids);
            Assert.Equal(0, grid.RowCount);
            Assert.Equal(["CustomerId", "Day"], grid.Surface.Headers);
            Assert.True(grid.IsEffectivelyVisible);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE006_UpdateAloneShowsOnlyMessagesTabActiveWithRowsAffected()
    {
        var session = new FakeQuerySession
        {
            OnExecute = receive =>
            {
                receive(new BatchEvent.RowCount(0, 3));
                return Task.CompletedTask;
            }
        };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            Assert.IsType<QueryDocumentView>(tab.Content).Editor.Text = "UPDATE t SET a = 1;";
            await State(tab).ExecuteAsync();
            Update(window);

            var pane = Pane(tab);
            Assert.False(pane.ResultsTab.IsVisible);
            Assert.True(pane.MessagesTab.IsVisible);
            Assert.Same(pane.MessagesTab, pane.Tabs.SelectedItem);
            Assert.Empty(pane.Grids);
            Assert.StartsWith("\n(3 rows affected)\n\nCompletion time: ", pane.Messages.Text, StringComparison.Ordinal);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE006_ResultsToTextShowsHeadersUnderlineRowsAndRowCountInOneView()
    {
        var session = new FakeQuerySession
        {
            OnExecute = receive =>
            {
                receive(new BatchEvent.Diagnostic(5703, 0, 1, 1, null, "Changed language setting to us_english."));
                return SelectTwoCustomers(receive);
            }
        };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            Press(window, Key.T, RawInputModifiers.Control, PhysicalKey.T, "t");
            Assert.Equal(ResultDestination.Text, State(tab).Destination);
            await State(tab).ExecuteAsync();
            Update(window);

            var pane = Pane(tab);
            Assert.True(pane.ResultsTab.IsVisible);
            Assert.False(pane.MessagesTab.IsVisible);
            Assert.Same(pane.ResultsTab, pane.Tabs.SelectedItem);
            Assert.Same(pane.TextView, pane.ResultsTab.Content);
            Assert.Empty(pane.Grids);
            Assert.StartsWith("""
                Changed language setting to us_english.
                CustomerId  Day
                ----------- ----------
                1           2026-11-15
                2           NULL

                (2 rows affected)


                """.ReplaceLineEndings("\n").TrimEnd() + "\n\n\nCompletion time: ", pane.TextView.Text, StringComparison.Ordinal);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE006_ResultsToTextViewShowsEveryLineThatFits()
    {
        var session = new FakeQuerySession
        {
            OnExecute = receive =>
            {
                receive(new BatchEvent.Columns(0, [new ResultColumn("n", "int", false)]));
                for (int row = 1; row <= 10; row++)
                    receive(new BatchEvent.Row(0, [row.ToString(System.Globalization.CultureInfo.InvariantCulture)]));
                receive(new BatchEvent.SetEnd(0));
                receive(new BatchEvent.RowCount(0, 10));
                return Task.CompletedTask;
            }
        };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            State(tab).Destination = ResultDestination.Text;
            await State(tab).ExecuteAsync();
            Update(window);
            await State(tab).ExecuteAsync();
            Update(window);

            var textView = Pane(tab).TextView.TextArea.TextView;
            Assert.True(textView.VisualLinesValid);
            var viewport = ((Avalonia.Controls.Primitives.IScrollable)textView).Viewport;
            Assert.InRange(viewport.Height, textView.Bounds.Height - 0.5, textView.Bounds.Height + 0.5);
            Assert.True(textView.DocumentHeight < viewport.Height);
            Assert.Equal(textView.Document.LineCount, textView.VisualLines[^1].LastDocumentLine.LineNumber);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE006_SwitchingDestinationDoesNotAlterResultsOnScreen()
    {
        var window = new MainWindow
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(new FakeQuerySession { OnExecute = SelectTwoCustomers })
        };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            await State(tab).ExecuteAsync();
            Update(window);
            var pane = Pane(tab);
            var grid = Assert.Single(pane.Grids);

            foreach (var (key, physical, symbol, destination) in new[]
            {
                (Key.T, PhysicalKey.T, "t", ResultDestination.Text),
                (Key.F, PhysicalKey.F, "F", ResultDestination.File),
                (Key.D, PhysicalKey.D, "d", ResultDestination.Grid)
            })
            {
                var modifiers = destination == ResultDestination.File
                    ? RawInputModifiers.Control | RawInputModifiers.Shift : RawInputModifiers.Control;
                Press(window, key, modifiers, physical, symbol);
                Assert.Equal(destination, State(tab).Destination);
                Assert.Same(grid, Assert.Single(pane.Grids));
                Assert.Same(pane.ResultsTab, pane.Tabs.SelectedItem);
                Assert.Equal(["1|2026-11-15", "2|NULL"], Rows(grid));
                Assert.StartsWith("\n(2 rows affected)\n\nCompletion time: ", State(tab).Output, StringComparison.Ordinal);
            }

            // The new destination applies on the next execution.
            Press(window, Key.T, RawInputModifiers.Control, PhysicalKey.T, "t");
            await State(tab).ExecuteAsync();
            Update(window);
            Assert.Empty(pane.Grids);
            Assert.StartsWith("CustomerId  Day\n", pane.TextView.Text, StringComparison.Ordinal);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE006_ResultsToFilePromptsAtExecutionAndWritesTextOutput()
    {
        var session = new FakeQuerySession { OnExecute = SelectTwoCustomers };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var tab = OpenSelect(window);
            var query = State(tab);
            var path = Path.Combine(directory.FullName, "out.rpt");
            File.WriteAllText(path, "old content that is longer than the report");
            FilePickerSaveOptions? asked = null;
            query.PickFile = async options =>
            {
                asked = options;
                Assert.Empty(session.Sent);
                return Assert.IsAssignableFrom<IStorageFile>(await window.StorageProvider.TryGetFileFromPathAsync(path));
            };
            Press(window, Key.F, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.F, "F");
            Assert.Equal(ResultDestination.File, query.Destination);
            await query.ExecuteAsync();
            Update(window);

            Assert.Equal("Save Results", asked?.Title);
            Assert.Equal("SQLQuery1.rpt", asked?.SuggestedFileName);
            Assert.Equal("*.rpt", asked?.FileTypeChoices?[0].Patterns?[0]);
            Assert.Single(session.Sent);
            Assert.StartsWith("""
                CustomerId  Day
                ----------- ----------
                1           2026-11-15
                2           NULL

                (2 rows affected)


                """.ReplaceLineEndings("\n").TrimEnd() + "\n\n\nCompletion time: ", File.ReadAllText(path, Encoding.UTF8), StringComparison.Ordinal);
            var pane = Pane(tab);
            Assert.False(pane.ResultsTab.IsVisible);
            Assert.True(pane.MessagesTab.IsVisible);
            Assert.Same(pane.MessagesTab, pane.Tabs.SelectedItem);
            Assert.Empty(pane.Grids);
            Assert.StartsWith("\n(2 rows affected)\n\nCompletion time: ", query.Output, StringComparison.Ordinal);

            // Canceling the chooser runs nothing and keeps the previous results.
            query.PickFile = _ => Task.FromResult<IStorageFile?>(null);
            await query.ExecuteAsync();
            Update(window);
            Assert.Single(session.Sent);
            Assert.StartsWith("\n(2 rows affected)\n\nCompletion time: ", query.Output, StringComparison.Ordinal);
            Assert.Equal("Query executed successfully.", query.Status);
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task RS003_ReportWriteFailureStopsExecutionAndShowsErrorStatus()
    {
        var directory = Directory.CreateTempSubdirectory();
        var reportPath = Path.Combine(directory.FullName, "out.rpt");
        File.WriteAllText(reportPath, string.Empty);
        var session = new FakeQuerySession
        {
            RunBatch = async (receive, token) =>
            {
                receive(new BatchEvent.Diagnostic(0, 0, 1, 1, null, new string('x', 4096)));
                await Task.Delay(Timeout.InfiniteTimeSpan, token)
                    .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                return new BatchResult(BatchOutcome.Canceled, true);
            }
        };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            var query = State(tab);
            query.PickFile = async _ => Assert.IsAssignableFrom<IStorageFile>(
                await window.StorageProvider.TryGetFileFromPathAsync(reportPath));
            query.OpenReportStream = _ => Task.FromResult<Stream>(new FailingReportStream());
            Press(window, Key.F, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.F, "F");

            var execution = query.ExecuteAsync();
            Update(window);
            await execution.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            Update(window);
            Assert.Equal("Query completed with errors.", query.Status);
            Assert.Contains(FailingReportStream.WriteError, query.Output, StringComparison.Ordinal);
            Assert.DoesNotContain("Query was canceled by user.", query.Output, StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    private sealed class FailingReportStream : MemoryStream
    {
        public const string WriteError = "The report destination is full.";

        public override void Write(byte[] buffer, int offset, int count) => throw new IOException(WriteError);
        public override void Write(ReadOnlySpan<byte> buffer) => throw new IOException(WriteError);
    }

    [AvaloniaFact]
    public async Task QE006_CtrlRHidesAndRestoresPaneAtPreviousHeight()
    {
        var window = new MainWindow
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(new FakeQuerySession { OnExecute = SelectTwoCustomers })
        };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            await State(tab).ExecuteAsync();
            Update(window);
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            // As left by dragging the splitter.
            view.RowDefinitions[0].Height = new GridLength(3, GridUnitType.Star);
            view.RowDefinitions[2].Height = new GridLength(7, GridUnitType.Star);
            Update(window);
            var height = view.ResultsPane.Bounds.Height;
            Assert.True(height > 0);

            Press(window, Key.R, RawInputModifiers.Control, PhysicalKey.R, "r");
            Assert.False(view.ResultsPane.IsVisible);
            Assert.Equal(0, view.RowDefinitions[2].Height.Value);

            Press(window, Key.R, RawInputModifiers.Control, PhysicalKey.R, "r");
            Assert.True(view.ResultsPane.IsVisible);
            Assert.Equal(new GridLength(3, GridUnitType.Star), view.RowDefinitions[0].Height);
            Assert.Equal(new GridLength(7, GridUnitType.Star), view.RowDefinitions[2].Height);
            Assert.Equal(height, view.ResultsPane.Bounds.Height);
            Assert.Single(view.ResultsPane.Grids);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE006_RowsAppearProgressivelyDuringLongRunningSelect()
    {
        var more = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        var session = new FakeQuerySession
        {
            OnExecute = async receive =>
            {
                receive(new BatchEvent.Columns(0, [new ResultColumn("n", "int", false)]));
                for (int row = 1; row <= 3; row++)
                    receive(new BatchEvent.Row(0, [row.ToString(System.Globalization.CultureInfo.InvariantCulture)]));
                await more.Task;
                for (int row = 4; row <= 3 + QueryDocument.GridRefreshRows; row++)
                    receive(new BatchEvent.Row(0, [row.ToString(System.Globalization.CultureInfo.InvariantCulture)]));
                await release.Task;
                receive(new BatchEvent.SetEnd(0));
            }
        };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            var running = State(tab).ExecuteAsync();
            Update(window);
            var grid = Assert.Single(Pane(tab).Grids);
            Assert.True(State(tab).IsExecuting);

            // The refresh interval shows the first rows while the query still runs.
            var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
            while (grid.RowCount < 3 && DateTime.UtcNow < deadline)
            {
                await Task.Delay(QueryDocument.GridRefreshInterval);
                Update(window);
            }
            Assert.Equal(3, grid.RowCount);
            Assert.True(State(tab).IsExecuting);

            // A full chunk of rows shows without waiting for the interval.
            more.SetResult();
            await Task.Run(() => Task.Delay(50));
            Dispatcher.UIThread.RunJobs();
            Assert.True(grid.RowCount >= QueryDocument.GridRefreshRows);
            Assert.True(State(tab).IsExecuting);

            release.SetResult();
            await running;
            Update(window);
            Assert.Equal(3 + QueryDocument.GridRefreshRows, grid.RowCount);
            // Only the visible rows are realized.
            ResultGridTests.Draw(grid);
            Assert.InRange(grid.Surface.RowsReadLastFrame, 1, 100);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void QE006_ResultsToMenuChecksActiveEditorDestination()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            State(tab).Destination = ResultDestination.Text;
            var menu = window.GetLogicalDescendants().OfType<MenuItem>().Single(item => item.Name == "ResultsToMenu");
            menu.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.SubmenuOpenedEvent, menu));
            var items = menu.Items.OfType<MenuItem>().ToDictionary(item => item.Name!, item => item.IsChecked);
            Assert.Equal(new Dictionary<string, bool>
            {
                ["ResultsText"] = true,
                ["ResultsGrid"] = false,
                ["ResultsFile"] = false
            }, items);
        }
        finally { window.Close(); }
    }
}
