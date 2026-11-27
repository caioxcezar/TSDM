using System.Diagnostics;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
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

            await query.ApplyQueryOptionsAsync(query.QueryOptions with { ShowCompletionTime = false });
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

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task QE003_CancelDropsQueuedEventsAndPreservesDisplayedRows(bool dark)
    {
        var batch = 0;
        using var paths = new TemporaryMessageSettings();
        var acknowledge = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Action<BatchEvent>? post = null;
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
                post = receive;
                await acknowledge.Task;
                Assert.True(token.IsCancellationRequested);
                return new BatchResult(BatchOutcome.Canceled, true);
            }
        };
        var window = new MainWindow(null, paths.Store)
        {
            Width = 1120,
            Height = 730,
            RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light,
            ServerConnection = _ => Task.FromResult<IQuerySession>(session)
        };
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
            var (execute, cancel) = QueryExecutionMenu(window);
            Assert.False(execute.Command!.CanExecute(null));
            Assert.True(cancel.Command!.CanExecute(null));
            Assert.NotNull(post);
            post(new BatchEvent.Row(0, ["2"]));
            post(new BatchEvent.Diagnostic(0, 0, 1, 1, null, "queued message"));
            cancel.Command.Execute(null);
            Update(window);
            Assert.Equal("Canceling query...", query.Status);
            Assert.False(cancel.Command.CanExecute(null));
            Assert.False(execute.Command.CanExecute(null));
            Assert.Equal(1, grid.Store.Count);
            Assert.DoesNotContain("queued message", query.Output, StringComparison.Ordinal);
            CaptureCancellationScreenshot(window, dark, "Q-11-canceling");
            acknowledge.SetResult();
            await execution.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            Update(window);

            Assert.Equal("\n(1 row affected)\n\nQuery was canceled by user.\n", query.Output);
            Assert.Equal("Query canceled.", query.Status);
            Assert.True(pane.ResultsTab.IsVisible);
            Assert.Same(grid, Assert.Single(pane.Grids));
            Assert.Equal(1, grid.RowCount);
            Assert.Equal(["1"], grid.Store.Read(0));
            Assert.Same(pane.MessagesTab, pane.Tabs.SelectedItem);
            Assert.True(execute.Command.CanExecute(null));
            CaptureCancellationScreenshot(window, dark, "Q-11");
        }
        finally
        {
            acknowledge.TrySetResult();
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(ResultDestination.Grid)]
    [InlineData(ResultDestination.Text)]
    public async Task QE003_CancelDropsBufferedDisplayUpdates(ResultDestination destination)
    {
        using var paths = new TemporaryMessageSettings();
        var acknowledge = new TaskCompletionSource<BatchResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        Action<BatchEvent>? post = null;
        var session = new FakeQuerySession
        {
            RunBatch = (receive, _) =>
            {
                post = receive;
                receive(new BatchEvent.Columns(0, [CustomerColumns[0]]));
                receive(new BatchEvent.Row(0, ["visible row"]));
                receive(new BatchEvent.Diagnostic(0, 0, 1, 1, null, "visible message"));
                return acknowledge.Task;
            }
        };
        var window = new MainWindow(null, paths.Store) { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        var canceled = new BatchResult(BatchOutcome.Canceled, true);
        try
        {
            var tab = OpenSelect(window);
            var query = State(tab);
            var pane = Pane(tab);
            query.Destination = destination;
            var execution = query.ExecuteAsync();
            Update(window);
            pane.RefreshGrids();
            var output = destination == ResultDestination.Grid ? pane.Messages : pane.TextView;
            string displayed = output.Text;
            Assert.Contains("visible message", displayed, StringComparison.Ordinal);

            Assert.NotNull(post);
            post(new BatchEvent.Row(0, ["pending row"]));
            post(new BatchEvent.Diagnostic(50000, 16, 1, 1, null, "pending error"));
            // Cancel after the events reach the pane, ahead of its background flush and grid timer.
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                Assert.Equal(displayed, output.Text);
                if (destination == ResultDestination.Grid)
                {
                    var grid = Assert.Single(pane.Grids);
                    Assert.Equal(2, grid.Store.Count);
                    Assert.Equal(1, grid.RowCount);
                }
                else
                    Assert.Contains("pending row", pane.ResultsText, StringComparison.Ordinal);
                window.Commands["CancelQuery"].Execute(null);
            });

            Update(window);
            Assert.Equal(displayed, output.Text);
            acknowledge.SetResult(canceled);
            await execution.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            Update(window);

            Assert.Equal(displayed + "Query was canceled by user.\n", output.Text);
            Assert.Equal("Query canceled.", query.Status);
            if (destination == ResultDestination.Grid)
            {
                var grid = Assert.Single(pane.Grids);
                Assert.Equal(1, grid.RowCount);
                Assert.Equal(["visible row"], grid.Store.Read(0));
                Assert.Null(pane.Messages.ErrorForeground(2));
            }
        }
        finally
        {
            acknowledge.TrySetResult(canceled);
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task QE003_QueuedCompletionCannotOverwriteCancellationOrClosedTab(bool close)
    {
        using var paths = new TemporaryMessageSettings();
        var runs = 0;
        var session = new FakeQuerySession
        {
            OnExecute = post =>
            {
                string value = ++runs == 1 ? "old" : "new";
                post(new BatchEvent.Columns(0, CustomerColumns));
                post(new BatchEvent.Row(0, [value, value]));
                post(new BatchEvent.Diagnostic(0, 0, 1, 1, null, value));
                return Task.CompletedTask;
            }
        };
        var window = new MainWindow(null, paths.Store) { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            var query = State(tab);
            tab.IsModified = false;
            // The synchronous fake lets the provider finish before the dispatcher delivers any event.
            var execution = query.ExecuteAsync();
            Assert.True(execution.IsCompletedSuccessfully);
            Assert.True(query.IsExecuting);
            if (close)
                await query.CloseAsync();
            else
                window.Commands["CancelQuery"].Execute(null);
            Update(window);

            Assert.Empty(Pane(tab).Grids);
            if (close)
            {
                Assert.True(query.IsClosed);
                Assert.True(session.Disposed);
                Assert.Empty(query.Output);
                Assert.NotEqual("Query executed successfully.", query.Status);
                return;
            }

            Assert.Equal("Query canceled.", query.Status);
            Assert.Equal("Query was canceled by user.\n", query.Output);
            await query.ExecuteAsync();
            Update(window);
            Assert.Equal("Query executed successfully.", query.Status);
            Assert.StartsWith("new\n", query.Output, StringComparison.Ordinal);
            var grid = Assert.Single(Pane(tab).Grids);
            Assert.Equal(1, grid.RowCount);
            Assert.Equal(["new", "new"], grid.Store.Read(0));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE003_ReplacementDropsUncanceledRunEvents()
    {
        using var paths = new TemporaryMessageSettings();
        paths.Store.Set(SettingsStore.ShowCompletionTime, false);
        Action<BatchEvent>? oldPost = null;
        CancellationToken oldToken = default;
        var succeeded = new BatchResult(BatchOutcome.Succeeded, true);
        var finishReplacement = new TaskCompletionSource<BatchResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var session = new FakeQuerySession
        {
            RunBatch = (post, token) =>
            {
                if (oldPost == null)
                {
                    oldPost = post;
                    oldToken = token;
                    post(new BatchEvent.Diagnostic(0, 0, 1, 1, null, "old message"));
                    return Task.FromResult(succeeded);
                }
                post(new BatchEvent.Columns(0, CustomerColumns));
                post(new BatchEvent.Row(0, ["new", "new"]));
                oldPost(new BatchEvent.Row(0, ["stale", "stale"]));
                oldPost(new BatchEvent.Diagnostic(50000, 16, 1, 1, null, "stale error"));
                post(new BatchEvent.Diagnostic(0, 0, 1, 1, null, "new message"));
                return finishReplacement.Task;
            }
        };
        var window = new MainWindow(null, paths.Store) { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            var query = State(tab);
            Func<Task>? oldCompletion = null;
            var postCompletion = query.PostRunCompletion;
            query.PostRunCompletion = complete =>
            {
                oldCompletion ??= complete;
                postCompletion(complete);
            };
            await query.ExecuteAsync();
            Update(window);
            Assert.Equal("Query executed successfully.", query.Status);
            Assert.Equal("old message\n", query.Output);

            Assert.NotNull(oldPost);
            Assert.NotNull(oldCompletion);
            oldPost(new BatchEvent.BatchEnd(true));
            var replacement = query.ExecuteAsync();
            Assert.Equal("Executing query...", query.Status);
            // Replay the old run's actual status callback while the replacement is still running.
            await Dispatcher.UIThread.InvokeAsync(oldCompletion);

            Assert.True(oldToken.CanBeCanceled);
            Assert.False(oldToken.IsCancellationRequested);
            Assert.True(query.IsExecuting);
            Assert.Equal("Executing query...", query.Status);
            Assert.False(replacement.IsCompleted);

            finishReplacement.SetResult(succeeded);
            await replacement.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            Update(window);
            Assert.False(query.IsExecuting);
            Assert.Equal("Query executed successfully.", query.Status);
            Assert.Equal("new message\n", query.Output);
            var grid = Assert.Single(Pane(tab).Grids);
            Assert.Equal(1, grid.RowCount);
            Assert.Equal(["new", "new"], grid.Store.Read(0));
        }
        finally
        {
            finishReplacement.TrySetResult(succeeded);
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task QE003_CancelMenuStopsSqlServerWaitAndSkipsRemainingBatches()
    {
        var password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL Server 2017 fixture and export MSSQL_SA_PASSWORD.");
        var profile = new ConnectionProfile("127.0.0.1,15417", "sa") { TrustServerCertificate = true };
        var token = TestContext.Current.CancellationToken;
        await using var session = await QuerySession.OpenAsync(profile.Server,
            ct => SqlConnections.OpenAsync(profile, password!, ct), token, profile);
        using var paths = new TemporaryMessageSettings();
        var window = new MainWindow(null, paths.Store)
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(session)
        };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            var query = State(tab);
            Assert.IsType<QueryDocumentView>(tab.Content).Editor.Text = """
                RAISERROR ('waiting', 0, 1) WITH NOWAIT;
                WAITFOR DELAY '00:01:00';
                GO
                PRINT 'should not execute';
                """;
            var (execute, cancel) = QueryExecutionMenu(window);
            var execution = query.ExecuteAsync();
            try
            {
                using var waiting = CancellationTokenSource.CreateLinkedTokenSource(token);
                waiting.CancelAfter(TimeSpan.FromSeconds(5));
                while (!Pane(tab).Messages.Text.Contains("waiting", StringComparison.Ordinal))
                    await Task.Delay(20, waiting.Token);
                Assert.False(execute.Command!.CanExecute(null));
                Assert.True(cancel.Command!.CanExecute(null));
                var timer = Stopwatch.StartNew();
                cancel.Command.Execute(null);
                await execution.WaitAsync(TimeSpan.FromSeconds(5), token);
                Update(window);
                Assert.True(timer.Elapsed < TimeSpan.FromSeconds(5));
                Assert.Equal("Query canceled.", query.Status);
                Assert.Equal("waiting\nQuery was canceled by user.\n", query.Output);
                Assert.Same(session, query.Session);
            }
            finally { await query.CloseAsync(); }
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task QE003_TimeoutShowsDiagnosticAndDropsUnusableSession(bool reusable)
    {
        using var paths = new TemporaryMessageSettings();
        var session = new FakeQuerySession
        {
            RunBatch = (post, _) =>
            {
                post(new BatchEvent.Diagnostic(-2, 11, 0, 0, null, "Execution Timeout Expired."));
                return Task.FromResult(new BatchResult(BatchOutcome.TimedOut, reusable));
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
            Assert.Contains("Execution Timeout Expired.", query.Output, StringComparison.Ordinal);
            Assert.DoesNotContain("Query was canceled by user.", query.Output, StringComparison.Ordinal);
            Assert.Equal(reusable ? "Query completed with errors." : "Disconnected.", query.Status);
            Assert.Same(reusable ? session : null, query.Session);
            Assert.Equal(!reusable, session.Disposed);
        }
        finally { window.Close(); }
    }

    private static void CaptureCancellationScreenshot(MainWindow window, bool dark, string fileName)
    {
        var captureDir = Environment.GetEnvironmentVariable("TSDM_Q11_CAPTURE_DIR");
        if (string.IsNullOrWhiteSpace(captureDir))
            return;
        Directory.CreateDirectory(captureDir);
        using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
        bitmap.Render(window);
        var theme = dark ? "dark" : "light";
        bitmap.Save(Path.Combine(captureDir, $"{fileName}-{theme}.png"), new PngBitmapEncoderOptions());
    }

    private static (MenuItem Execute, MenuItem Cancel) QueryExecutionMenu(MainWindow window)
    {
        var menu = Assert.Single(window.GetVisualDescendants().OfType<Menu>());
        var query = Assert.Single(menu.Items.OfType<MenuItem>(), item => item.Name == "QueryMenu");
        return (Assert.Single(query.Items.OfType<MenuItem>(), item => item.Name == "ExecuteQuery"),
            Assert.Single(query.Items.OfType<MenuItem>(), item => item.Name == "CancelQuery"));
    }

    private sealed class TemporaryMessageSettings : IDisposable
    {
        private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory();

        public AppPaths Paths => new(_directory.FullName, _directory.FullName, _directory.FullName, _directory.FullName);

        public SettingsStore Store => field ??= new SettingsStore(Paths, _ => { });

        public void Dispose() => _directory.Delete(recursive: true);
    }
}
