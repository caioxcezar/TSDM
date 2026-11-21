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
                receive(new BatchEvent.Columns(0, CustomerColumns));
                receive(new BatchEvent.SetEnd(0));
                receive(new BatchEvent.Diagnostic(0, 0, 1, 1, null, "first"));
            }
            else
            {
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
            editor.Text = "SELECT 1;\n\nGO\n\n\n\n" + missing;
            await State(tab).ExecuteAsync();
            Update(window);
            var pane = Pane(tab);
            Assert.Same(pane.MessagesTab, pane.Tabs.SelectedItem);
            Assert.True(pane.ResultsTab.IsVisible);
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
    public async Task RS004_CancelAppendsNoticeWithoutCompletionAndDiscardsGrids()
    {
        var session = new FakeQuerySession
        {
            RunBatch = async (receive, token) =>
            {
                receive(new BatchEvent.Diagnostic(0, 0, 1, 1, null, "waiting"));
                receive(new BatchEvent.Columns(0, CustomerColumns));
                await Task.Delay(Timeout.InfiniteTimeSpan, token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                return new BatchResult(BatchOutcome.Canceled, true);
            }
        };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            var query = State(tab);
            var execution = query.ExecuteAsync();
            Update(window);
            Assert.Equal("waiting\n", query.Output);
            Assert.Single(Pane(tab).Grids);
            Assert.True(window.Commands["CancelQuery"].CanExecute(null));
            window.Commands["CancelQuery"].Execute(null);
            await execution.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            Update(window);

            var pane = Pane(tab);
            Assert.Equal("waiting\nQuery was canceled by user.\n", query.Output);
            Assert.False(pane.ResultsTab.IsVisible);
            Assert.Empty(pane.Grids);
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
