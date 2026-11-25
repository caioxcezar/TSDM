using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

public partial class QueryDocumentTests
{
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task QE003_CtrlF5ParsesSelectionOnEditorSessionAndShowsOnlyMessages(bool dark)
    {
        var release = new TaskCompletionSource();
        var parsed = new List<(string Sql, int Line)>();
        var session = new FakeQuerySession
        {
            RunParse = async (batches, receive, firstLine, token) =>
            {
                var batch = Assert.Single(batches);
                parsed.Add((batch.Text, firstLine));
                if (batch.Text.StartsWith("SELEC ", StringComparison.Ordinal))
                {
                    await release.Task.WaitAsync(token);
                    receive(new BatchEvent.Diagnostic(102, 15, 1, firstLine, null, "Incorrect syntax near 'SELEC'."));
                    return new BatchResult(BatchOutcome.Failed, true);
                }
                return new BatchResult(BatchOutcome.Succeeded, true);
            }
        };
        var window = new MainWindow
        {
            RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light,
            ServerConnection = _ => Task.FromResult<IQuerySession>(session)
        };
        window.Show();
        try
        {
            Assert.False(window.Commands["ParseQuery"].CanExecute(null));
            var tab = OpenQuery(window, FindDock(window));
            var query = State(tab);
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            query.Destination = ResultDestination.File;
            query.PickFile = _ => throw new InvalidOperationException("Parse opened a file picker.");
            view.Editor.Text = "-- Select the line below.\nSELEC 1;";
            view.Editor.Select(view.Editor.Document.GetLineByNumber(2).Offset, "SELEC 1;".Length);
            view.Editor.TextArea.Focus();

            Assert.True(window.Commands["ParseQuery"].CanExecute(null));
            Press(window, Key.F5, RawInputModifiers.Control, PhysicalKey.F5, null);
            Assert.Equal([("SELEC 1;", 2)], parsed);
            Assert.False(window.Commands["ParseQuery"].CanExecute(null));
            Assert.False(window.Commands["ExecuteQuery"].CanExecute(null));
            release.SetResult();
            await WaitUntilAsync(window, () => !query.IsExecuting);

            Assert.True(view.ResultsVisible);
            Assert.False(Pane(tab).ResultsTab.IsVisible);
            Assert.Same(Pane(tab).MessagesTab, Pane(tab).Tabs.SelectedItem);
            Assert.Equal("Msg 102, Level 15, State 1, Line 2\nIncorrect syntax near 'SELEC'.\n", query.Output);
            Assert.Equal("Query completed with errors.", query.Status);
            CaptureQ12(window, dark, "parse-error");

            view.Editor.Text = "SELECT * FROM missing_table;";
            view.Editor.Select(0, 0);
            Press(window, Key.F5, RawInputModifiers.Control, PhysicalKey.F5, null);
            await WaitUntilAsync(window, () => !query.IsExecuting);
            Assert.Equal([("SELEC 1;", 2), ("SELECT * FROM missing_table;", 1)], parsed);
            Assert.Equal("Commands completed successfully.\n", query.Output);
            Assert.Equal("Query executed successfully.", query.Status);
            Assert.Empty(session.Sent);
            Assert.Equal(ResultDestination.File, query.Destination);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData("Yes", true, false)]
    [InlineData("Yes", true, true)]
    [InlineData("No", false, false)]
    [InlineData("Cancel", false, false)]
    public async Task QE001_CloseAfterBeginTranPromptsAfterSaveDecisionAndYesCommits(string choice, bool commit, bool dark)
    {
        var session = new FakeQuerySession();
        session.OnExecute = _ =>
        {
            session.OpenTransactions = 1;
            return Task.CompletedTask;
        };
        var window = new MainWindow
        {
            RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light,
            ServerConnection = _ => Task.FromResult<IQuerySession>(session)
        };
        window.Show();
        try
        {
            var dock = FindDock(window);
            var tab = OpenQuery(window, dock);
            var query = State(tab);
            Assert.IsType<QueryDocumentView>(tab.Content).Editor.Text = "BEGIN TRAN;";
            await query.ExecuteAsync();
            Update(window);
            window.Commands["CloseDocument"].Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<SaveChangesDialog>().Any());
            var save = Assert.Single(window.OwnedWindows.OfType<SaveChangesDialog>());
            Assert.Equal(0, session.TransactionChecks);
            ClickDialogButton(save, "DontSave");

            await WaitUntilAsync(window, () => window.OwnedWindows.Any(child => child.Name == "UncommittedTransactionsDialog"));
            var prompt = Assert.Single(window.OwnedWindows, child => child.Name == "UncommittedTransactionsDialog");
            Assert.Same(tab, Assert.Single(dock.VisibleDockables!));
            Assert.Equal(1, session.TransactionChecks);
            Assert.False(session.Disposed);
            if (choice == "Yes")
            {
                prompt.RequestedThemeVariant = window.ActualThemeVariant;
                CaptureQ12(prompt, dark, "uncommitted-transactions");
            }
            Click(Find<Button>(prompt, choice));
            await WaitUntilAsync(window, () => !query.IsPreparing);

            Assert.Equal(commit, session.Committed);
            if (choice == "Cancel")
            {
                Assert.Same(tab, Assert.Single(dock.VisibleDockables!));
                Assert.Same(session, query.Session);
                Assert.Equal(1, session.OpenTransactions);
                Assert.True(tab.IsModified);
            }
            else
            {
                Assert.Empty(dock.VisibleDockables!);
                Assert.True(session.Disposed);
            }
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void QE001_CloseWithTransactionCheckDisabledDisposesWithoutPrompt()
    {
        using var paths = new TemporaryMessageSettings();
        paths.Store.Set(SettingsStore.CheckOpenTransactionsOnClose, false);
        var session = new FakeQuerySession { OpenTransactions = 1 };
        var window = new MainWindow(null, paths.Store) { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var dock = FindDock(window);
            OpenQuery(window, dock);
            window.Commands["CloseDocument"].Execute(null);
            Update(window);
            Assert.Empty(window.OwnedWindows);
            Assert.Empty(dock.VisibleDockables!);
            Assert.True(session.Disposed);
            Assert.Equal(0, session.TransactionChecks);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData("No")]
    [InlineData("Yes")]
    public async Task QE001_CloseWhileExecutingPromptsBeforeCancelingUnderDefaultSettings(string choice)
    {
        var started = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        var cancelRequested = false;
        var session = new FakeQuerySession
        {
            RunBatch = async (_, token) =>
            {
                started.TrySetResult();
                try
                {
                    await release.Task.WaitAsync(token);
                    return new BatchResult(BatchOutcome.Succeeded, true);
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    cancelRequested = true;
                    return new BatchResult(BatchOutcome.Canceled, true);
                }
            }
        };
        var window = new MainWindow
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(session)
        };
        window.Show();
        try
        {
            var dock = FindDock(window);
            var tab = OpenQuery(window, dock);
            var query = State(tab);
            Assert.IsType<QueryDocumentView>(tab.Content).Editor.Text = "WAITFOR DELAY '00:01:00';";
            window.Commands["ExecuteQuery"].Execute(null);
            await started.Task;
            Assert.True(query.IsExecuting);

            window.Commands["CloseDocument"].Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.Any(child => child.Name == "CancelExecutingQueryDialog"));
            var prompt = Assert.Single(window.OwnedWindows, child => child.Name == "CancelExecutingQueryDialog");
            Assert.False(cancelRequested);
            Assert.True(query.IsExecuting);
            Assert.Same(tab, Assert.Single(dock.VisibleDockables!));

            Click(Find<Button>(prompt, choice));
            if (choice == "No")
            {
                await WaitUntilAsync(window, () => !query.IsPreparing);
                Assert.False(cancelRequested);
                Assert.True(query.IsExecuting);
                Assert.Same(tab, Assert.Single(dock.VisibleDockables!));
                Assert.False(session.Disposed);
                Assert.Equal(0, session.TransactionChecks);
                release.SetResult();
                await WaitUntilAsync(window, () => !query.IsExecuting);
            }
            else
            {
                await WaitUntilAsync(window, () => window.OwnedWindows.OfType<SaveChangesDialog>().Any());
                ClickDialogButton(Assert.Single(window.OwnedWindows.OfType<SaveChangesDialog>()), "DontSave");
                await WaitUntilAsync(window, () => dock.VisibleDockables!.Count == 0);
                Assert.True(cancelRequested);
                Assert.Empty(dock.VisibleDockables!);
                Assert.True(session.Disposed);
                Assert.Equal(1, session.TransactionChecks);
            }
        }
        finally
        {
            release.TrySetResult();
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData("Cancel", false)]
    [InlineData("Yes", true)]
    public async Task QE001_CloseWithUnavailableTransactionCountPromptsInsteadOfSkipping(string choice, bool commit)
    {
        var session = new FakeQuerySession { OpenTransactions = null };
        var window = new MainWindow { ServerConnection = _ => Task.FromResult<IQuerySession>(session) };
        window.Show();
        try
        {
            var dock = FindDock(window);
            var tab = OpenQuery(window, dock);
            var query = State(tab);
            window.Commands["CloseDocument"].Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.Any(child => child.Name == "UncommittedTransactionsDialog"));
            var prompt = Assert.Single(window.OwnedWindows, child => child.Name == "UncommittedTransactionsDialog");
            Assert.Equal(1, session.TransactionChecks);
            Click(Find<Button>(prompt, choice));
            await WaitUntilAsync(window, () => !query.IsPreparing);

            Assert.Equal(commit, session.Committed);
            if (choice == "Cancel")
            {
                Assert.Same(tab, Assert.Single(dock.VisibleDockables!));
                Assert.False(session.Disposed);
            }
            else
            {
                Assert.Empty(dock.VisibleDockables!);
                Assert.True(session.Disposed);
            }
        }
        finally { window.Close(); }
    }

    private static void CaptureQ12(Window window, bool dark, string scenario)
    {
        var directory = Environment.GetEnvironmentVariable("TSDM_Q12_CAPTURE_DIR");
        if (string.IsNullOrWhiteSpace(directory))
            return;
        Directory.CreateDirectory(directory);
        window.UpdateLayout();
        using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
        bitmap.Render(window);
        bitmap.Save(Path.Combine(directory, $"Q-12-{scenario}-{(dark ? "dark" : "light")}.png"),
            new PngBitmapEncoderOptions());
    }
}
