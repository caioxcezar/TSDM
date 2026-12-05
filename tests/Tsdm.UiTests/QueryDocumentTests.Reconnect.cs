using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Tsdm.App;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

public partial class QueryDocumentTests
{
    private const string TransportError =
        "A transport-level error has occurred when receiving results from the server.";

    private static FakeQuerySession LosingSession(FakeQuerySession? sibling = null) => new()
    {
        Sibling = sibling,
        RunBatch = (receive, _) =>
        {
            receive(new BatchEvent.Diagnostic(10054, 20, 0, 1, null, TransportError));
            return Task.FromResult(new BatchResult(BatchOutcome.ConnectionLost, false));
        }
    };

    [AvaloniaFact]
    public async Task QE003_ExecuteAfterConnectionLoss_ReconnectsSilentlyRestoresContextAndRuns()
    {
        using var paths = new TemporaryMessageSettings();
        var sibling = new FakeQuerySession { Spid = 58, Database = "master" };
        var lost = LosingSession(sibling);
        var window = new MainWindow(null, paths.Store) { ServerConnection = _ => Task.FromResult<IQuerySession>(lost) };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            var query = State(tab);
            await query.ApplyQueryOptionsAsync(query.QueryOptions with { ExecutionTimeoutSeconds = 30 });

            await query.ExecuteAsync();
            Update(window);
            Assert.Null(query.Session);
            Assert.True(lost.Disposed);
            Assert.True(query.HasLostConnection);
            Assert.Equal("Disconnected.", view.Status.Text);
            Assert.Contains(TransportError, Pane(tab).Messages.Text, StringComparison.Ordinal);

            await query.ExecuteAsync();
            Update(window);

            Assert.Empty(window.OwnedWindows);
            Assert.Same(sibling, query.Session);
            Assert.False(query.HasLostConnection);
            Assert.Equal(["Sales"], sibling.DatabaseChanges);
            Assert.Equal("Sales", query.SelectedDatabase);
            Assert.NotEmpty(sibling.AppliedOptionsSql);
            Assert.Equal(30, sibling.CommandTimeoutSeconds);
            Assert.Equal([view.Editor.Text], sibling.Sent);
            Assert.StartsWith("Connection was re-established.\n", Pane(tab).Messages.Text, StringComparison.Ordinal);
            Assert.DoesNotContain(TransportError, Pane(tab).Messages.Text, StringComparison.Ordinal);
            Assert.Equal("Query executed successfully.", view.Status.Text);
            Assert.Equal("sa (58)", view.LoginStatus.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE003_FailedSilentReconnect_FallsBackToConnectDialog()
    {
        using var paths = new TemporaryMessageSettings();
        var lost = LosingSession();
        lost.SiblingError = new InvalidOperationException("server unreachable");
        var window = new MainWindow(null, paths.Store) { ServerConnection = _ => Task.FromResult<IQuerySession>(lost) };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            var query = State(tab);
            await query.ExecuteAsync();
            Update(window);
            Assert.True(query.HasLostConnection);

            var running = query.ExecuteAsync();
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<ConnectDialog>().Any());
            var dialog = Assert.IsType<ConnectDialog>(Assert.Single(window.OwnedWindows));
            Click(Find<Button>(dialog, "Cancel"));
            await running;
            Update(window);

            Assert.Null(query.Session);
            Assert.False(query.HasLostConnection);
            Assert.Single(lost.Sent);
            Assert.Equal("Disconnected.", view.Status.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE003_DisconnectAfterExecution_DoesNotReconnectSilentlyAfterLoss()
    {
        using var paths = new TemporaryMessageSettings();
        var sibling = new FakeQuerySession { Spid = 58 };
        var lost = LosingSession(sibling);
        var window = new MainWindow(null, paths.Store) { ServerConnection = _ => Task.FromResult<IQuerySession>(lost) };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            var query = State(tab);
            await query.ApplyQueryOptionsAsync(query.QueryOptions with { DisconnectAfterExecution = true });
            await query.ExecuteAsync();
            Update(window);
            Assert.Null(query.Session);
            Assert.False(query.HasLostConnection);

            var running = query.ExecuteAsync();
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<ConnectDialog>().Any());
            Click(Find<Button>(Assert.IsType<ConnectDialog>(Assert.Single(window.OwnedWindows)), "Cancel"));
            await running;
            Assert.Empty(sibling.Sent);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE003_DisconnectAll_ForgetsLostConnection()
    {
        using var paths = new TemporaryMessageSettings();
        var lost = LosingSession(new FakeQuerySession { Spid = 58 });
        var connected = new FakeQuerySession { Spid = 60 };
        var sessions = new Queue<FakeQuerySession>([lost, connected]);
        var window = new MainWindow(null, paths.Store)
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(sessions.Dequeue())
        };
        window.Show();
        try
        {
            var dock = FindDock(window);
            var lostTab = OpenSelect(window);
            var query = State(lostTab);
            await query.ExecuteAsync();
            Update(window);
            Assert.True(query.HasLostConnection);
            var other = State(OpenQuery(window, dock));
            Assert.Same(connected, other.Session);

            window.Commands["DisconnectAllQueries"].Execute(null);
            await WaitUntilAsync(window, () => other.Session == null);

            Assert.False(query.HasLostConnection);
        }
        finally { window.Close(); }
    }
}
