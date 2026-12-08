using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Data.SqlClient;
using Tsdm.App;
using Tsdm.Core;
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
            Assert.True(lost.SiblingOpenedWithInteractionSuppressed);
            Assert.False(EntraSignIn.IsInteractionSuppressed);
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

            // The Available Databases selector follows the reconnected session once the run ends.
            var selector = Assert.Single(window.GetVisualDescendants().OfType<AvailableDatabasesSelector>());
            Assert.True(selector.IsEnabled);
            Assert.Equal("Sales", selector.SelectedItem);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE003_FailedSilentReconnect_FallsBackToPrefilledConnectDialog()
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
            await AssertPrefilledWithLostConnectionAsync(dialog);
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
    public async Task QE003_FailedDatabaseRestore_DisposesReopenedSessionAndFallsBackToPrefilledConnectDialog()
    {
        using var paths = new TemporaryMessageSettings();
        var sibling = new FakeQuerySession
        {
            Spid = 58,
            Database = "master",
            ChangeDatabaseError = new InvalidOperationException("database offline")
        };
        var lost = LosingSession(sibling);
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
            Assert.True(sibling.Disposed);
            Assert.Empty(sibling.Sent);
            Assert.Empty(sibling.AppliedOptionsSql);
            var dialog = Assert.IsType<ConnectDialog>(Assert.Single(window.OwnedWindows));
            await AssertPrefilledWithLostConnectionAsync(dialog);
            Click(Find<Button>(dialog, "Cancel"));
            await running;
            Update(window);

            Assert.Null(query.Session);
            Assert.Empty(sibling.Sent);
            Assert.Equal("Disconnected.", view.Status.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE003_Reconnect_RestoresDatabaseThatDiffersOnlyByCase()
    {
        using var paths = new TemporaryMessageSettings();
        var sibling = new FakeQuerySession { Spid = 58, Database = "sales" };
        var lost = LosingSession(sibling);
        var window = new MainWindow(null, paths.Store) { ServerConnection = _ => Task.FromResult<IQuerySession>(lost) };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            var query = State(tab);
            await query.ExecuteAsync();
            Update(window);

            await query.ExecuteAsync();
            Update(window);

            Assert.Same(sibling, query.Session);
            Assert.Equal(["Sales"], sibling.DatabaseChanges);
            Assert.Equal("Sales", sibling.Database);
            Assert.Equal([view.Editor.Text], sibling.Sent);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE003_CanceledSaveResultsChooser_LeavesLostEditorUnchangedUntilNextRun()
    {
        using var paths = new TemporaryMessageSettings();
        var sibling = new FakeQuerySession { Spid = 58, Database = "master" };
        var lost = LosingSession(sibling);
        var window = new MainWindow(null, paths.Store) { ServerConnection = _ => Task.FromResult<IQuerySession>(lost) };
        window.Show();
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var tab = OpenSelect(window);
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            var query = State(tab);
            await query.ExecuteAsync();
            Update(window);
            Assert.True(query.HasLostConnection);

            string?[] StatusFields() =>
            [
                view.Status.Text, view.ServerStatus.Text, view.LoginStatus.Text, view.DatabaseStatus.Text,
                view.ElapsedStatus.Text, view.RowsStatus.Text
            ];
            var before = StatusFields();
            Assert.Equal("Disconnected.", before[0]);
            var previousMessages = Pane(tab).Messages.Text;

            query.Destination = ResultDestination.File;
            query.PickFile = _ => Task.FromResult<IStorageFile?>(null);
            var canceled = query.ExecuteAsync();
            ChooseResultsFile(await WaitForResultsFileDialogAsync(window));
            await canceled;
            Update(window);

            // RS-003 §7: the canceled chooser runs nothing and changes neither the status bar nor
            // the previous results; no replacement session is opened yet.
            Assert.Null(lost.SiblingOpenedWithInteractionSuppressed);
            Assert.Null(query.Session);
            Assert.True(query.HasLostConnection);
            Assert.Empty(sibling.Sent);
            Assert.Equal(before, StatusFields());
            Assert.Equal(previousMessages, Pane(tab).Messages.Text);

            var path = Path.Combine(directory.FullName, "out.rpt");
            query.PickFile = async _ => await window.StorageProvider.TryGetFileFromPathAsync(path);
            File.WriteAllText(path, string.Empty);
            var reconnectedRun = query.ExecuteAsync();
            ChooseResultsFile(await WaitForResultsFileDialogAsync(window));
            await reconnectedRun;
            Update(window);

            Assert.Same(sibling, query.Session);
            Assert.Equal("sa (58)", view.LoginStatus.Text);
            Assert.Equal([view.Editor.Text], sibling.Sent);
            var messages = Pane(tab).Messages.Text;
            Assert.StartsWith("Connection was re-established.\n", messages, StringComparison.Ordinal);
            Assert.True(messages.IndexOf("Connection was re-established.", StringComparison.Ordinal) <
                messages.IndexOf("Completion time: ", StringComparison.Ordinal));
            Assert.EndsWith($"Results saved to: {path}\n", messages, StringComparison.Ordinal);

            // The notice belongs to the first run on the reopened session only.
            var secondRun = query.ExecuteAsync();
            ChooseResultsFile(await WaitForResultsFileDialogAsync(window));
            await secondRun;
            Update(window);
            Assert.DoesNotContain("Connection was re-established.", Pane(tab).Messages.Text, StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task QE003_ConnectionLostAfterDatabaseChange_ReconnectRestoresLastLiveDatabase()
    {
        using var paths = new TemporaryMessageSettings();
        var sibling = new FakeQuerySession { Spid = 58, Database = "master" };
        var runs = 0;
        FakeQuerySession? session = null;
        session = new FakeQuerySession
        {
            Database = "master",
            Sibling = sibling,
            RunBatch = (receive, _) =>
            {
                if (++runs == 1)
                {
                    // USE tempdb succeeds on the live connection.
                    session!.Database = "tempdb";
                    receive(new BatchEvent.DatabaseChanged("tempdb"));
                    receive(new BatchEvent.BatchEnd(true));
                    return Task.FromResult(new BatchResult(BatchOutcome.Succeeded, true));
                }
                // The driver closes the lost connection before BatchEnd; a closed connection
                // reports its initial catalog.
                receive(new BatchEvent.Diagnostic(10054, 20, 0, 1, null, TransportError));
                session!.IsOpen = false;
                session.Database = "master";
                receive(new BatchEvent.BatchEnd(false));
                return Task.FromResult(new BatchResult(BatchOutcome.ConnectionLost, false));
            }
        };
        var window = new MainWindow(null, paths.Store) { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            var query = State(tab);
            await query.ExecuteAsync();
            Update(window);
            Assert.Equal("tempdb", query.SelectedDatabase);

            await query.ExecuteAsync();
            Update(window);
            Assert.True(query.HasLostConnection);

            await query.ExecuteAsync();
            Update(window);

            Assert.Empty(window.OwnedWindows);
            Assert.Same(sibling, query.Session);
            Assert.Equal(["tempdb"], sibling.DatabaseChanges);
            Assert.Equal("tempdb", query.SelectedDatabase);
            Assert.Equal([view.Editor.Text], sibling.Sent);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task QE003_SessionClosedByDatabaseRefresh_ReconnectRestoresLastObservedDatabase(bool separatorOnlyRunFirst)
    {
        using var paths = new TemporaryMessageSettings();
        var sibling = new FakeQuerySession { Spid = 58, Database = "master" };
        // A connection that is closed and reports its initial catalog, master.
        using var closed = new SqlConnection("Data Source=127.0.0.1,1;Initial Catalog=master");
        var runs = 0;
        FakeQuerySession? session = null;
        session = new FakeQuerySession
        {
            Database = "master",
            Sibling = sibling,
            RunBatch = (receive, token) =>
            {
                if (++runs == 1)
                {
                    // USE tempdb succeeds on the live connection.
                    session!.Database = "tempdb";
                    receive(new BatchEvent.DatabaseChanged("tempdb"));
                    receive(new BatchEvent.BatchEnd(true));
                    return Task.FromResult(new BatchResult(BatchOutcome.Succeeded, true));
                }
                // The refresh already closed the connection; the real driver runs the batch on it.
                return SqlBatchExecutor.ExecuteAsync(closed, "SELECT DB_NAME();", receive, token);
            },
            OnListDatabases = lost =>
            {
                lost.IsOpen = false;
                lost.Database = "master";
                throw new InvalidOperationException(TransportError);
            }
        };
        var window = new MainWindow(null, paths.Store) { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            var query = State(tab);
            view.Editor.Text = "USE tempdb;";
            await query.ExecuteAsync();
            Update(window);
            Assert.Equal("tempdb", query.SelectedDatabase);

            // The Available Databases refresh fails, reports it and leaves the closed session attached.
            var refresh = query.RefreshAvailableDatabasesAsync(force: true);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<ErrorDialog>().Any());
            Assert.Single(window.OwnedWindows.OfType<ErrorDialog>()).Close();
            await refresh.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            Assert.Same(session, query.Session);

            if (separatorOnlyRunFirst)
            {
                // A run with no batches sends nothing, but it still finds the connection closed.
                view.Editor.Text = "GO";
                await query.ExecuteAsync();
                Update(window);
                Assert.Equal(1, runs);
                Assert.True(query.HasLostConnection);
                Assert.Null(query.Session);
                view.Editor.Text = "SELECT DB_NAME();";
            }
            else
            {
                view.Editor.Text = "SELECT DB_NAME();";
                await query.ExecuteAsync();
                Update(window);
                Assert.True(query.HasLostConnection);
            }

            await query.ExecuteAsync();
            Update(window);

            // The reconnect restores tempdb before sending, never the closed connection's master.
            Assert.Empty(window.OwnedWindows);
            Assert.Same(sibling, query.Session);
            Assert.Equal(["tempdb"], sibling.DatabaseChanges);
            Assert.Equal("tempdb", query.SelectedDatabase);
            Assert.Equal(["SELECT DB_NAME();"], sibling.Sent);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE003_ConnectionLostInSameBatchAsUse_FallsBackToPrefilledConnectDialogWithoutRunning()
    {
        using var paths = new TemporaryMessageSettings();
        var sibling = new FakeQuerySession { Spid = 58, Database = "Sales" };
        FakeQuerySession? session = null;
        session = new FakeQuerySession
        {
            Sibling = sibling,
            RunBatch = (receive, _) =>
            {
                // USE tempdb succeeds, then the connection drops in the same batch. The server's
                // "Changed database context" message only arrives with the transport error, after
                // the connection closed, so the driver cannot tell which database the session used.
                receive(new BatchEvent.Diagnostic(5701, 0, 2, 1, null, "Changed database context to 'tempdb'."));
                receive(new BatchEvent.Diagnostic(10054, 20, 0, 1, null, TransportError));
                session!.IsOpen = false;
                receive(new BatchEvent.DatabaseUnknown());
                receive(new BatchEvent.BatchEnd(false));
                return Task.FromResult(new BatchResult(BatchOutcome.ConnectionLost, false));
            }
        };
        var window = new MainWindow(null, paths.Store) { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            var query = State(tab);
            await query.ExecuteAsync();
            Update(window);
            Assert.True(query.HasLostConnection);
            Assert.Equal("Disconnected.", view.Status.Text);

            var running = query.ExecuteAsync();
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<ConnectDialog>().Any());
            // No silent reconnect: the old database (Sales) is never assumed.
            Assert.Null(session.SiblingOpenedWithInteractionSuppressed);
            Assert.Empty(sibling.Sent);
            var dialog = Assert.IsType<ConnectDialog>(Assert.Single(window.OwnedWindows));
            await AssertPrefilledWithLostConnectionAsync(dialog);
            Click(Find<Button>(dialog, "Cancel"));
            await running;
            Update(window);

            Assert.Null(query.Session);
            Assert.False(query.HasLostConnection);
            Assert.Single(session.Sent);
            Assert.Empty(sibling.Sent);
            Assert.Equal("Disconnected.", view.Status.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE003_CanceledRunFailingReuseCheckAfterUse_ReconnectRestoresConfirmedDatabase()
    {
        using var paths = new TemporaryMessageSettings();
        var sibling = new FakeQuerySession { Spid = 58, Database = "master" };
        var acknowledge = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Action<BatchEvent>? post = null;
        FakeQuerySession? session = null;
        session = new FakeQuerySession
        {
            Database = "master",
            Sibling = sibling,
            RunBatch = async (receive, token) =>
            {
                post = receive;
                await acknowledge.Task;
                Assert.True(token.IsCancellationRequested);
                // USE tempdb was confirmed live, then the session failed the reuse check after
                // Cancel. Cancel drops this queued event; only the result carries the database.
                receive(new BatchEvent.DatabaseChanged("tempdb"));
                session!.IsOpen = false;
                session.Database = "master";
                receive(new BatchEvent.BatchEnd(false));
                return new BatchResult(BatchOutcome.Canceled, false, "tempdb");
            }
        };
        var window = new MainWindow(null, paths.Store) { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            var query = State(tab);
            view.Editor.Text = "USE tempdb; WAITFOR DELAY '00:01:00';";
            var execution = query.ExecuteAsync();
            await WaitUntilAsync(window, () => post != null);
            var (_, cancel) = QueryExecutionMenu(window);
            cancel.Command!.Execute(null);
            acknowledge.SetResult();
            await execution.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            Update(window);
            Assert.True(query.HasLostConnection);
            Assert.Equal("Query canceled.", query.Status);

            view.Editor.Text = "SELECT DB_NAME();";
            await query.ExecuteAsync();
            Update(window);

            // The reconnect restores tempdb before the query is sent, never the old master.
            Assert.Empty(window.OwnedWindows);
            Assert.Same(sibling, query.Session);
            Assert.Equal(["tempdb"], sibling.DatabaseChanges);
            Assert.Equal("tempdb", query.SelectedDatabase);
            Assert.Equal(["SELECT DB_NAME();"], sibling.Sent);
        }
        finally
        {
            acknowledge.TrySetResult();
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task QE003_CanceledRunAfterEarlierBatchUse_ReconnectRestoresConfirmedDatabase()
    {
        using var paths = new TemporaryMessageSettings();
        var sibling = new FakeQuerySession { Spid = 58, Database = "master" };
        // A connection that is closed and reports its initial catalog, master.
        using var closed = new SqlConnection("Data Source=127.0.0.1,1;Initial Catalog=master");
        var runs = 0;
        Action? cancel = null;
        FakeQuerySession? session = null;
        session = new FakeQuerySession
        {
            Database = "master",
            Sibling = sibling,
            RunBatch = (receive, token) =>
            {
                if (++runs == 1)
                {
                    // USE tempdb is confirmed on a reusable session; only a queued event carries it.
                    receive(new BatchEvent.DatabaseChanged("tempdb"));
                    receive(new BatchEvent.BatchEnd(true));
                    // The connection then closes before the next batch and reports its initial catalog.
                    session!.IsOpen = false;
                    session.Database = "master";
                    return Task.FromResult(new BatchResult(BatchOutcome.Succeeded, true));
                }
                // Cancel before the first batch's queued DatabaseChanged reaches the editor, so it is
                // discarded; the real driver then runs the second batch on the closed connection.
                cancel!();
                return SqlBatchExecutor.ExecuteAsync(closed, "SELECT 1;", receive, token);
            }
        };
        var window = new MainWindow(null, paths.Store) { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            var query = State(tab);
            cancel = () => QueryExecutionMenu(window).Cancel.Command!.Execute(null);
            view.Editor.Text = "USE tempdb;\nGO\nSELECT 1;";
            await query.ExecuteAsync().WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            Update(window);
            Assert.Equal(2, runs);
            Assert.True(query.HasLostConnection);
            Assert.Equal("Query canceled.", query.Status);

            view.Editor.Text = "SELECT DB_NAME();";
            await query.ExecuteAsync();
            Update(window);

            // The reconnect restores tempdb before the query is sent, never the stale master.
            Assert.Empty(window.OwnedWindows);
            Assert.Same(sibling, query.Session);
            Assert.Equal(["tempdb"], sibling.DatabaseChanges);
            Assert.Equal("tempdb", query.SelectedDatabase);
            Assert.Equal(["SELECT DB_NAME();"], sibling.Sent);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE003_CanceledAtSessionLockAfterEarlierBatchUse_ReconnectRestoresConfirmedDatabase()
    {
        using var paths = new TemporaryMessageSettings();
        var sibling = new FakeQuerySession { Spid = 58, Database = "master" };
        // QuerySession's command lock, held elsewhere (for example by an Available Databases refresh).
        using var sessionLock = new SemaphoreSlim(0, 1);
        var runs = 0;
        Action? cancel = null;
        FakeQuerySession? session = null;
        session = new FakeQuerySession
        {
            Database = "master",
            Sibling = sibling,
            RunBatch = async (receive, token) =>
            {
                if (++runs == 1)
                {
                    // USE tempdb is confirmed on a reusable session; only a queued event carries it.
                    receive(new BatchEvent.DatabaseChanged("tempdb"));
                    receive(new BatchEvent.BatchEnd(true));
                    // The connection then closes before the next batch and reports its initial catalog.
                    session!.IsOpen = false;
                    session.Database = "master";
                    return new BatchResult(BatchOutcome.Succeeded, true);
                }
                // Cancel after the script runner's check and before the session acquires its lock:
                // the wait throws, as QuerySession's does, and the queued DatabaseChanged is discarded.
                cancel!();
                await sessionLock.WaitAsync(token);
                throw new InvalidOperationException("The session lock must not be acquired.");
            }
        };
        var window = new MainWindow(null, paths.Store) { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            var query = State(tab);
            cancel = () => QueryExecutionMenu(window).Cancel.Command!.Execute(null);
            view.Editor.Text = "USE tempdb;\nGO\nSELECT 1;";
            await query.ExecuteAsync().WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            Update(window);
            Assert.Equal(2, runs);
            Assert.True(query.HasLostConnection);
            Assert.Equal("Query canceled.", query.Status);

            view.Editor.Text = "SELECT DB_NAME();";
            await query.ExecuteAsync();
            Update(window);

            // The reconnect restores tempdb before the query is sent, never the stale master.
            Assert.Empty(window.OwnedWindows);
            Assert.Same(sibling, query.Session);
            Assert.Equal(["tempdb"], sibling.DatabaseChanges);
            Assert.Equal("tempdb", query.SelectedDatabase);
            Assert.Equal(["SELECT DB_NAME();"], sibling.Sent);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(BatchOutcome.Canceled)]
    [InlineData(BatchOutcome.ConnectionLost)]
    public async Task QE003_LostRunWithUnconfirmedUse_FallsBackToPrefilledConnectDialogWithoutRunning(BatchOutcome outcome)
    {
        using var paths = new TemporaryMessageSettings();
        var sibling = new FakeQuerySession { Spid = 58, Database = "Sales" };
        var acknowledge = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Action<BatchEvent>? post = null;
        FakeQuerySession? session = null;
        session = new FakeQuerySession
        {
            Sibling = sibling,
            RunBatch = async (receive, _) =>
            {
                post = receive;
                await acknowledge.Task;
                // The transport broke before the USE response reached the client: no 5701,
                // no DatabaseChanged and no DatabaseUnknown event, only the result's state.
                if (outcome == BatchOutcome.ConnectionLost)
                    receive(new BatchEvent.Diagnostic(10054, 20, 0, 1, null, TransportError));
                session!.IsOpen = false;
                receive(new BatchEvent.BatchEnd(false));
                return new BatchResult(outcome, false, null, DatabaseUnknown: true);
            }
        };
        var window = new MainWindow(null, paths.Store) { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            var query = State(tab);
            view.Editor.Text = "USE tempdb; WAITFOR DELAY '00:01:00';";
            var execution = query.ExecuteAsync();
            await WaitUntilAsync(window, () => post != null);
            if (outcome == BatchOutcome.Canceled)
                QueryExecutionMenu(window).Cancel.Command!.Execute(null);
            acknowledge.SetResult();
            await execution.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            Update(window);
            Assert.True(query.HasLostConnection);

            var running = query.ExecuteAsync();
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<ConnectDialog>().Any());
            Assert.Null(session.SiblingOpenedWithInteractionSuppressed);
            Assert.Empty(sibling.Sent);
            var dialog = Assert.IsType<ConnectDialog>(Assert.Single(window.OwnedWindows));
            await AssertPrefilledWithLostConnectionAsync(dialog);
            Click(Find<Button>(dialog, "Cancel"));
            await running;
            Update(window);

            Assert.Null(query.Session);
            Assert.Single(session.Sent);
            Assert.Empty(sibling.Sent);
            Assert.Equal("Disconnected.", view.Status.Text);
        }
        finally
        {
            acknowledge.TrySetResult();
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task QE003_SuppressedOptionErrorHidingDrop_FallsBackToPrefilledConnectDialog()
    {
        using var paths = new TemporaryMessageSettings();
        var sibling = new FakeQuerySession
        {
            Spid = 58,
            Database = "master",
            OnApplyOptions = (session, sql) =>
            {
                // The per-statement retry loses the connection; suppression swallows the error.
                if (!sql.Contains('\n', StringComparison.Ordinal))
                    session.IsOpen = false;
                throw new FakeProviderException(TransportError);
            }
        };
        var lost = LosingSession(sibling);
        var window = new MainWindow(null, paths.Store) { ServerConnection = _ => Task.FromResult<IQuerySession>(lost) };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            var query = State(tab);
            await query.ApplyQueryOptionsAsync(query.QueryOptions with { SuppressUnsupportedSettingErrors = true });
            await query.ExecuteAsync();
            Update(window);
            Assert.True(query.HasLostConnection);

            var running = query.ExecuteAsync();
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<ConnectDialog>().Any());
            Assert.False(sibling.IsOpen);
            Assert.True(sibling.Disposed);
            Assert.Empty(sibling.Sent);
            Assert.Null(query.Session);
            var dialog = Assert.IsType<ConnectDialog>(Assert.Single(window.OwnedWindows));
            await AssertPrefilledWithLostConnectionAsync(dialog);
            Click(Find<Button>(dialog, "Cancel"));
            await running;
            Update(window);

            Assert.Null(query.Session);
            Assert.Empty(sibling.Sent);
            Assert.Equal("Disconnected.", view.Status.Text);
        }
        finally { window.Close(); }
    }

    private sealed class FakeProviderException(string message) : System.Data.Common.DbException(message);

    [AvaloniaFact]
    public async Task QE003_ConnectionLostDuringOptionsRestore_FallsBackToPrefilledConnectDialog()
    {
        using var paths = new TemporaryMessageSettings();
        var sibling = new FakeQuerySession
        {
            Spid = 58,
            Database = "master",
            OnApplyOptions = (session, _) =>
            {
                session.IsOpen = false;
                throw new InvalidOperationException(TransportError);
            }
        };
        var lost = LosingSession(sibling);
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
            Assert.True(sibling.Disposed);
            Assert.Empty(sibling.Sent);
            Assert.Null(query.Session);
            var dialog = Assert.IsType<ConnectDialog>(Assert.Single(window.OwnedWindows));
            await AssertPrefilledWithLostConnectionAsync(dialog);
            Click(Find<Button>(dialog, "Cancel"));
            await running;
            Update(window);

            Assert.Null(query.Session);
            Assert.Empty(sibling.Sent);
            Assert.Equal("Disconnected.", view.Status.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE003_OptionRejectedDuringReconnect_RunsAndReportsItOnTheReopenedSession()
    {
        using var paths = new TemporaryMessageSettings();
        var reject = true;
        var sibling = new FakeQuerySession
        {
            Spid = 58,
            Database = "master",
            OnApplyOptions = (_, _) =>
            {
                if (reject)
                    throw new InvalidOperationException("option rejected");
            }
        };
        var lost = LosingSession(sibling);
        var window = new MainWindow(null, paths.Store) { ServerConnection = _ => Task.FromResult<IQuerySession>(lost) };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            var query = State(tab);
            await query.ExecuteAsync();
            Update(window);

            await query.ExecuteAsync();
            Update(window);

            // Still connected: the reconnect succeeds, the retried options report the error and the
            // session stays attached for the next run.
            Assert.Empty(window.OwnedWindows);
            Assert.Same(sibling, query.Session);
            Assert.False(query.HasLostConnection);
            Assert.Empty(sibling.Sent);
            var messages = Pane(tab).Messages.Text;
            Assert.StartsWith("Connection was re-established.\n", messages, StringComparison.Ordinal);
            Assert.Contains("option rejected", messages, StringComparison.Ordinal);

            reject = false;
            await query.ExecuteAsync();
            Update(window);
            Assert.NotEmpty(sibling.AppliedOptionsSql);
            Assert.Single(sibling.Sent);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE003_SessionClosedWhileApplyingPendingOptions_IsTreatedAsConnectionLoss()
    {
        using var paths = new TemporaryMessageSettings();
        var sibling = new FakeQuerySession { Spid = 58, Database = "master" };
        var session = new FakeQuerySession
        {
            Sibling = sibling,
            OnApplyOptions = (current, _) =>
            {
                current.IsOpen = false;
                throw new InvalidOperationException("ExecuteNonQuery requires an open and available Connection.");
            }
        };
        var window = new MainWindow(null, paths.Store) { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            var query = State(tab);
            await query.ExecuteAsync();
            Update(window);

            Assert.Null(query.Session);
            Assert.True(session.Disposed);
            Assert.True(query.HasLostConnection);
            Assert.Equal("Disconnected.", view.Status.Text);

            await query.ExecuteAsync();
            Update(window);
            Assert.Same(sibling, query.Session);
            Assert.Equal([view.Editor.Text], sibling.Sent);
        }
        finally { window.Close(); }
    }

    private static async Task AssertPrefilledWithLostConnectionAsync(ConnectDialog dialog)
    {
        Assert.Equal("srv01", Find<TextBox>(dialog, "ServerName").Text);
        Assert.Equal("sa", Find<TextBox>(dialog, "Login").Text);
        Click(Find<Button>(dialog, "Options"));
        Find<TabControl>(dialog, "ConnectionOptionsTabs").SelectedIndex = 1;
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
        var database = Assert.Single(dialog.GetLogicalDescendants().OfType<TextBox>().Distinct(),
            box => box.Name == "ConnectToDatabase");
        Assert.Equal("Sales", database.Text);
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
    public async Task QE003_DisconnectAll_ForgetsLostConnectionOfOnlyEditor()
    {
        using var paths = new TemporaryMessageSettings();
        var sibling = new FakeQuerySession { Spid = 58 };
        var lost = LosingSession(sibling);
        var window = new MainWindow(null, paths.Store) { ServerConnection = _ => Task.FromResult<IQuerySession>(lost) };
        window.Show();
        try
        {
            var query = State(OpenSelect(window));
            await query.ExecuteAsync();
            Update(window);
            Assert.True(query.HasLostConnection);

            var disconnectAll = window.Commands["DisconnectAllQueries"];
            Assert.True(disconnectAll.CanExecute(null));
            disconnectAll.Execute(null);
            await WaitUntilAsync(window, () => !query.HasLostConnection);
            Update(window);
            Assert.False(disconnectAll.CanExecute(null));

            var running = query.ExecuteAsync();
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<ConnectDialog>().Any());
            Click(Find<Button>(Assert.IsType<ConnectDialog>(Assert.Single(window.OwnedWindows)), "Cancel"));
            await running;

            Assert.Null(sibling.SiblingOpenedWithInteractionSuppressed);
            Assert.Null(lost.SiblingOpenedWithInteractionSuppressed);
            Assert.Empty(sibling.Sent);
        }
        finally { window.Close(); }
    }
}
