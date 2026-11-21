using System.Globalization;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

public partial class QueryDocumentTests
{
    [AvaloniaFact]
    public async Task RS004_CountsPrintSilentBatchCompletionAndRunReset()
    {
        using var paths = new TemporaryMessageSettings();
        var session = new FakeQuerySession
        {
            OnExecute = receive =>
            {
                receive(new BatchEvent.Diagnostic(0, 0, 1, 1, null, "hello"));
                receive(new BatchEvent.RowCount(0, 3));
                receive(new BatchEvent.RowCount(1, 1));
                return Task.CompletedTask;
            }
        };
        var window = new MainWindow(null, paths.Store) { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            var query = State(tab);
            await query.ExecuteAsync();
            Update(window);

            var messages = Pane(tab).Messages;
            const string prefix = "hello\n\n(3 rows affected)\n\n(1 row affected)\n\nCompletion time: ";
            Assert.StartsWith(prefix, messages.Text, StringComparison.Ordinal);
            Assert.Null(messages.ErrorForeground(1));
            Assert.True(DateTimeOffset.TryParseExact(messages.Text[prefix.Length..].TrimEnd(), "O",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var time));
            Assert.Equal(TimeZoneInfo.Local.GetUtcOffset(time), time.Offset);

            paths.Store.Set(SettingsStore.ShowCompletionTime, false);
            session.OnExecute = null;
            await query.ExecuteAsync();
            Update(window);
            Assert.Equal("Commands completed successfully.\n", messages.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task RS004_UpdateOnlyWithoutCompletionHasBlankLinesAroundCount()
    {
        using var paths = new TemporaryMessageSettings();
        paths.Store.Set(SettingsStore.ShowCompletionTime, false);
        var session = new FakeQuerySession
        {
            OnExecute = receive =>
            {
                receive(new BatchEvent.RowCount(0, 3));
                return Task.CompletedTask;
            }
        };
        var window = new MainWindow(null, paths.Store) { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            Assert.IsType<QueryDocumentView>(tab.Content).Editor.Text = "UPDATE t SET a = 1;";
            await State(tab).ExecuteAsync();
            Update(window);

            Assert.Equal("\n(3 rows affected)\n\n", Pane(tab).Messages.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(2)]
    [InlineData(3)]
    public async Task RS004_ErrorInSecondBatchColorsBothLinesAndDoubleClickSelectsEditorLine(int messageLine)
    {
        const string missing = "SELECT * FROM dbo.NoSuchTable;";
        var session = new FakeQuerySession();
        session.OnExecute = receive =>
        {
            if (session.Sent.Count == 1)
            {
                receive(new BatchEvent.Diagnostic(0, 0, 1, 1, null, "first"));
            }
            else
            {
                receive(new BatchEvent.Columns(0, CustomerColumns));
                receive(new BatchEvent.Row(0, ["1", null]));
                receive(new BatchEvent.SetEnd(0));
                receive(new BatchEvent.Diagnostic(208, 16, 1, 4, null, "Invalid object name 'dbo.NoSuchTable'."));
                receive(new BatchEvent.Diagnostic(50000, 16, 1, 2, "dbo.Bad", "Bad procedure."));
            }
            return Task.CompletedTask;
        };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            var editor = Assert.IsType<QueryDocumentView>(tab.Content).Editor;
            editor.Text = "PRINT 'first';\n\nGO\nSELECT 1;\n\n\n" + missing;
            await State(tab).ExecuteAsync();
            Update(window);
            var pane = Pane(tab);
            Assert.Same(pane.MessagesTab, pane.Tabs.SelectedItem);
            Assert.True(pane.ResultsTab.IsVisible);
            Assert.Equal(["1", null], Assert.Single(pane.Grids).Store.Read(0));
            Assert.Equal("Query completed with errors.", State(tab).Status);
            Assert.StartsWith("first\nMsg 208, Level 16, State 1, Line 7\nInvalid object name 'dbo.NoSuchTable'.\n" +
                "Msg 50000, Level 16, State 1, Procedure dbo.Bad, Line 2\nBad procedure.\n", pane.Messages.Text, StringComparison.Ordinal);
            foreach (var (theme, brush) in new[] { (ThemeVariant.Light, Brushes.DarkRed), (ThemeVariant.Dark, Brushes.LightCoral) })
            {
                window.RequestedThemeVariant = theme;
                Update(window);
                Assert.Equal(brush.Color, Assert.IsAssignableFrom<ISolidColorBrush>(pane.Messages.ErrorForeground(2)).Color);
                Assert.Equal(brush.Color, Assert.IsAssignableFrom<ISolidColorBrush>(pane.Messages.ErrorForeground(3)).Color);
            }

            var textView = pane.Messages.TextArea.TextView;
            var line = textView.VisualLines[messageLine - 1];
            var point = textView.TranslatePoint(new Point(6, line.VisualTop + line.Height / 2), window);
            Assert.NotNull(point);
            for (int click = 0; click < 2; click++)
            {
                window.MouseDown(point.Value, MouseButton.Left);
                window.MouseUp(point.Value, MouseButton.Left);
            }
            Update(window);
            Assert.Equal(missing, editor.SelectedText);
            Assert.Equal(7, editor.TextArea.Caret.Line);
            Assert.True(editor.TextArea.IsFocused);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task RS004_CancelPreservesDisplayedRowsAndAppendsNoticeWithoutCompletion()
    {
        var batch = 0;
        var session = new FakeQuerySession
        {
            RunBatch = async (receive, token) =>
            {
                if (++batch == 1)
                {
                    receive(new BatchEvent.Columns(0, [CustomerColumns[0]]));
                    receive(new BatchEvent.Row(0, ["1"]));
                    receive(new BatchEvent.SetEnd(0));
                    receive(new BatchEvent.RowCount(0, 1));
                    return new BatchResult(BatchOutcome.Succeeded, true);
                }
                await Task.Delay(Timeout.InfiniteTimeSpan, token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                receive(new BatchEvent.Row(0, ["2"]));
                receive(new BatchEvent.Diagnostic(0, 0, 1, 1, null, "late message"));
                return new BatchResult(BatchOutcome.Canceled, true);
            }
        };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            var query = State(tab);
            Assert.IsType<QueryDocumentView>(tab.Content).Editor.Text =
                "SELECT 1 AS BeforeCancel;\nGO\nWAITFOR DELAY '00:01:00';";
            var execution = query.ExecuteAsync();
            Update(window);
            var pane = Pane(tab);
            var grid = Assert.Single(pane.Grids);
            Assert.True(pane.ResultsTab.IsVisible);
            Assert.Equal(1, grid.RowCount);
            Assert.Equal(["1"], grid.Store.Read(0));
            Assert.Equal("\n(1 row affected)\n\n", query.Output);
            Assert.True(window.Commands["CancelQuery"].CanExecute(null));
            window.Commands["CancelQuery"].Execute(null);
            await execution.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            Update(window);

            Assert.Equal("\n(1 row affected)\n\nQuery was canceled by user.\n", query.Output);
            Assert.Equal("Query canceled.", query.Status);
            Assert.True(pane.ResultsTab.IsVisible);
            Assert.Same(grid, Assert.Single(pane.Grids));
            Assert.Equal(1, grid.RowCount);
            Assert.Equal(["1"], grid.Store.Read(0));
            Assert.Same(pane.MessagesTab, pane.Tabs.SelectedItem);
        }
        finally { window.Close(); }
    }

    private sealed class TemporaryMessageSettings : IDisposable
    {
        private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory();

        public SettingsStore Store => field ??= new SettingsStore(new AppPaths(_directory.FullName, _directory.FullName,
            _directory.FullName, _directory.FullName), _ => { });

        public void Dispose() => _directory.Delete(recursive: true);
    }
}
