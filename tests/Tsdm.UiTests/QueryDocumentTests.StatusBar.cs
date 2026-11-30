using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

public partial class QueryDocumentTests
{
    [AvaloniaFact]
    public void QE007_ConnectedIdleShowsServerVersionLoginDatabaseAndZeroMetrics()
    {
        var session = new FakeQuerySession { EngineVersion = "16.0.4175.1", EngineProductLevel = "RTM" };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var view = Assert.IsType<QueryDocumentView>(OpenQuery(window, FindDock(window)).Content);
            Assert.Equal("Connected. (1/1)", view.Status.Text);
            Assert.Equal("srv01 (16.0 RTM)", view.ServerStatus.Text);
            Assert.Equal("16.0.4175.1 RTM", ToolTip.GetTip(view.ServerStatus));
            Assert.Equal("sa (57)", view.LoginStatus.Text);
            Assert.Equal("Sales", view.DatabaseStatus.Text);
            Assert.Equal("00:00:00", view.ElapsedStatus.Text);
            Assert.Equal("0 rows", view.RowsStatus.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE007_ExecutingElapsedTimeAndRowsUpdateBeforeCompletion()
    {
        var complete = new TaskCompletionSource();
        var session = new FakeQuerySession
        {
            OnExecute = receive =>
            {
                receive(new BatchEvent.Columns(0, [CustomerColumns[0]]));
                receive(new BatchEvent.Row(0, ["1"]));
                return complete.Task;
            }
        };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            var running = State(tab).ExecuteAsync();
            Assert.Equal("Executing query...", view.Status.Text);
            Assert.Equal("00:00:00", view.ElapsedStatus.Text);
            Assert.Equal("0 rows", view.RowsStatus.Text);

            await WaitUntilAsync(window, () => view.ElapsedStatus.Text != "00:00:00" && view.RowsStatus.Text == "1 rows");
            Assert.Equal("Executing query...", view.Status.Text);
            Assert.NotEqual("00:00:00", view.ElapsedStatus.Text);
            Assert.Equal("1 rows", view.RowsStatus.Text);
            complete.SetResult();
            await running;
            Update(window);
            Assert.NotEqual("00:00:00", view.ElapsedStatus.Text);
            Assert.Equal("1 rows", view.RowsStatus.Text);
        }
        finally
        {
            complete.TrySetResult();
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task QE007_SelectFourRowsShowsSuccessAndFourRows(bool dark)
    {
        var session = new FakeQuerySession
        {
            EngineVersion = "16.0.4175.1",
            EngineProductLevel = "RTM",
            OnExecute = receive =>
            {
                PostStatusRows(receive, 0, 4);
                return Task.CompletedTask;
            }
        };
        using var settings = new TemporaryMessageSettings();
        var app = Assert.IsType<DesktopApp>(Application.Current);
        var originalTheme = app.RequestedThemeVariant;
        app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        var window = new MainWindow(null, settings.Store)
        {
            Width = 1200,
            Height = 700,
            ServerConnection = _ => Task.FromResult<IQuerySession>(session)
        };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            view.Editor.Text = "SELECT CustomerId, Day FROM dbo.Customers;";
            await State(tab).ExecuteAsync();
            Update(window);
            Assert.Equal("Query executed successfully.", view.Status.Text);
            Assert.Equal("4 rows", view.RowsStatus.Text);
            Assert.Equal(4, Assert.Single(view.ResultsPane.Grids).RowCount);

            if (Environment.GetEnvironmentVariable("TSDM_Q16_CAPTURE_DIR") is { Length: > 0 } directory)
            {
                using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
                bitmap.Render(window);
                bitmap.Save(Path.Combine(directory, $"Q-16-{(dark ? "dark" : "light")}.png"), new PngBitmapEncoderOptions());
            }
        }
        finally
        {
            window.Close();
            app.RequestedThemeVariant = originalTheme;
        }
    }

    [AvaloniaFact]
    public async Task QE007_FailedBatchShowsErrorAndAffectedRowsDoNotCount()
    {
        var session = new FakeQuerySession
        {
            RunBatch = (receive, _) =>
            {
                receive(new BatchEvent.RowCount(0, 5));
                receive(new BatchEvent.Diagnostic(8134, 16, 1, 1, null, "Divide by zero error encountered."));
                return Task.FromResult(new BatchResult(BatchOutcome.Failed, true));
            }
        };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            view.Editor.Text = "UPDATE dbo.Customers SET Day = NULL; SELECT 1 / 0;";
            await State(tab).ExecuteAsync();
            Update(window);
            Assert.Equal("Query completed with errors.", view.Status.Text);
            Assert.Equal("0 rows", view.RowsStatus.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE007_CancelShowsPendingThenCanceledAndIgnoresLateRows()
    {
        var complete = new TaskCompletionSource<BatchResult>();
        var canceled = new BatchResult(BatchOutcome.Canceled, true);
        Action<BatchEvent>? publish = null;
        var session = new FakeQuerySession
        {
            RunBatch = (receive, _) =>
            {
                publish = receive;
                PostStatusRows(receive, 0, 3);
                return complete.Task;
            }
        };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            var query = State(tab);
            var running = query.ExecuteAsync();
            Update(window);
            Assert.Equal("3 rows", view.RowsStatus.Text);
            window.Commands["CancelQuery"].Execute(null);
            Assert.Equal("Canceling query...", view.Status.Text);
            var elapsed = view.ElapsedStatus.Text;

            Assert.NotNull(publish);
            PostStatusRows(publish, 1, 5);
            complete.SetResult(canceled);
            await running;
            Update(window);
            Assert.Equal("Query canceled.", view.Status.Text);
            Assert.Contains("Query was canceled by user.", query.Output, StringComparison.Ordinal);
            Assert.Equal(elapsed, view.ElapsedStatus.Text);
            Assert.Equal("3 rows", view.RowsStatus.Text);
        }
        finally
        {
            complete.TrySetResult(canceled);
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task QE007_UseMsdbUpdatesDatabasePanelDuringExecution()
    {
        var complete = new TaskCompletionSource();
        var session = new FakeQuerySession();
        session.OnExecute = async receive =>
        {
            receive(new BatchEvent.DatabaseChanged("msdb"));
            await complete.Task;
            session.Database = "msdb";
        };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            view.Editor.Text = "USE msdb;";
            var running = State(tab).ExecuteAsync();
            Update(window);
            Assert.Equal("Executing query...", view.Status.Text);
            Assert.Equal("msdb", view.DatabaseStatus.Text);
            complete.SetResult();
            await running;
            Update(window);
            Assert.Equal("msdb", view.DatabaseStatus.Text);
        }
        finally
        {
            complete.TrySetResult();
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task QE007_DisconnectClearsAndHidesConnectionAndRunPanels()
    {
        var session = new FakeQuerySession { EngineVersion = "16.0.4175.1", EngineProductLevel = "RTM" };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            Assert.True(await State(tab).DisconnectAsync());
            Update(window);
            Assert.Equal("Disconnected.", view.Status.Text);
            Assert.All(new[] { view.ServerStatus, view.LoginStatus, view.DatabaseStatus, view.ElapsedStatus, view.RowsStatus },
                panel =>
                {
                    Assert.Equal(string.Empty, panel.Text);
                    Assert.False(panel.IsVisible);
                });
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(BatchOutcome.Succeeded, "Query executed successfully.")]
    [InlineData(BatchOutcome.Failed, "Query completed with errors.")]
    [InlineData(BatchOutcome.ConnectionLost, "Disconnected.")]
    public async Task QE007_DisconnectAfterExecutionShowsRunStatusAndClearsPanels(
        BatchOutcome outcome, string expectedStatus)
    {
        var session = new FakeQuerySession
        {
            RunBatch = (receive, _) =>
            {
                if (outcome == BatchOutcome.Failed)
                    receive(new BatchEvent.Diagnostic(8134, 16, 1, 1, null, "Divide by zero error encountered."));
                return Task.FromResult(new BatchResult(outcome, outcome != BatchOutcome.ConnectionLost));
            }
        };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            var query = State(tab);
            await query.ApplyQueryOptionsAsync(query.QueryOptions with { DisconnectAfterExecution = true });

            await query.ExecuteAsync();
            Update(window);

            Assert.Null(query.Session);
            Assert.True(session.Disposed);
            Assert.Equal(expectedStatus, view.Status.Text);
            Assert.All(new[] { view.ServerStatus, view.LoginStatus, view.DatabaseStatus, view.ElapsedStatus, view.RowsStatus },
                panel =>
                {
                    Assert.Equal(string.Empty, panel.Text);
                    Assert.False(panel.IsVisible);
                });
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(ResultDestination.Grid)]
    [InlineData(ResultDestination.Text)]
    public async Task QE007_MultipleResultSetsSumRowsAndEachRunResetsCount(ResultDestination destination)
    {
        var session = new FakeQuerySession
        {
            OnExecute = receive =>
            {
                PostStatusRows(receive, 0, 3);
                PostStatusRows(receive, 1, 5);
                return Task.CompletedTask;
            }
        };
        var originalCulture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("pt-BR");
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            var query = State(tab);
            query.Destination = destination;
            await query.ExecuteAsync();
            Update(window);
            Assert.Equal("8 rows", view.RowsStatus.Text);

            session.OnExecute = receive =>
            {
                PostStatusRows(receive, 0, 1500);
                return Task.CompletedTask;
            };
            await query.ExecuteAsync();
            Update(window);
            Assert.Equal("1.500 rows", view.RowsStatus.Text);
        }
        finally
        {
            window.Close();
            CultureInfo.CurrentCulture = originalCulture;
        }
    }

    private static void PostStatusRows(Action<BatchEvent> receive, int set, int count)
    {
        receive(new BatchEvent.Columns(set, CustomerColumns));
        for (int index = 0; index < count; index++)
            receive(new BatchEvent.Row(set, [(index + 1).ToString(CultureInfo.InvariantCulture), "2026-11-30"]));
        receive(new BatchEvent.SetEnd(set));
        receive(new BatchEvent.RowCount(set, count));
    }
}
