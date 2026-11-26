using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Dock.Model.Avalonia.Controls;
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
    public async Task SH001_10_ClosingWithMultipleUnsavedEditorsShowsOneCombinedSavePromptAndCancelKeepsAppOpen(bool dark)
    {
        var window = new MainWindow
        {
            RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light,
            OpenDisconnectedNewQuery = true
        };
        var closed = false;
        window.Closed += (_, _) => closed = true;
        window.Show();
        try
        {
            var dock = FindDock(window);
            var tab1 = OpenQuery(window, dock);
            var tab2 = OpenQuery(window, dock);
            var tab3 = OpenQuery(window, dock);
            Assert.IsType<QueryDocumentView>(tab1.Content).Editor.Text = "SELECT 1;";
            // tab2 stays unmodified and must not appear in the combined prompt.
            Assert.IsType<QueryDocumentView>(tab3.Content).Editor.Text = "SELECT 3;";
            Update(window);

            window.Commands["Exit"].Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<SaveChangesDialog>().Any());

            var dialog = Assert.Single(window.OwnedWindows.OfType<SaveChangesDialog>());
            var list = Find<ListBox>(dialog, "ModifiedDocumentsList");
            var items = Assert.IsAssignableFrom<IEnumerable<string>>(list.ItemsSource).ToArray();
            Assert.Equal(2, items.Length);
            Assert.Contains("SQLQuery1.sql*", items);
            Assert.Contains("SQLQuery3.sql*", items);
            Assert.DoesNotContain("SQLQuery2.sql*", items);

            dialog.RequestedThemeVariant = window.ActualThemeVariant;
            CaptureS29(dialog, dark, "combined-save");

            ClickDialogButton(dialog, "Cancel");
            await WaitUntilAsync(window, () => !window.IsClosingInProgress);

            Assert.False(closed);
            Assert.True(window.IsVisible);
            Assert.Equal(3, dock.VisibleDockables!.Count);
            Assert.True(tab1.IsModified);
            Assert.False(tab2.IsModified);
            Assert.True(tab3.IsModified);

            // Second exit choosing Don't Save closes the window without saving.
            window.Commands["Exit"].Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<SaveChangesDialog>().Any());
            ClickDialogButton(Assert.Single(window.OwnedWindows.OfType<SaveChangesDialog>()), "DontSave");
            await WaitUntilAsync(window, () => closed);
            Assert.True(closed);
        }
        finally
        {
            if (!closed)
                window.Close();
        }
    }

    [AvaloniaFact]
    public async Task SH001_10_CombinedSavePromptSavePersistsModifiedDocumentsAndAbortsOnPickerCancel()
    {
        var tempDir = Directory.CreateTempSubdirectory("tsdm-s29-save-");
        var path1 = Path.Combine(tempDir.FullName, "first.sql");
        var path2 = Path.Combine(tempDir.FullName, "second.sql");
        File.WriteAllBytes(path1, []);
        File.WriteAllBytes(path2, []);

        var window = new MainWindow { OpenDisconnectedNewQuery = true };
        var closed = false;
        window.Closed += (_, _) => closed = true;

        var pickAttempt = 0;
        window.PickSaveFile = async options =>
        {
            pickAttempt++;
            if (pickAttempt == 1)
                return await window.StorageProvider.TryGetFileFromPathAsync(path1);
            if (pickAttempt == 2)
                return null; // Cancel saving the second file -> aborts close.
            return await window.StorageProvider.TryGetFileFromPathAsync(path2);
        };
        window.Show();
        try
        {
            var dock = FindDock(window);
            var tab1 = OpenQuery(window, dock);
            var tab2 = OpenQuery(window, dock);
            Assert.IsType<QueryDocumentView>(tab1.Content).Editor.Text = "SELECT 'one';";
            Assert.IsType<QueryDocumentView>(tab2.Content).Editor.Text = "SELECT 'two';";
            Update(window);

            // First attempt: Save picks path1, cancels on path2 -> window stays open.
            window.Commands["Exit"].Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<SaveChangesDialog>().Any());
            ClickDialogButton(Assert.Single(window.OwnedWindows.OfType<SaveChangesDialog>()), "Save");
            await WaitUntilAsync(window, () => !window.IsClosingInProgress);

            // New tabs insert to the left by default (SH-006), so dock order is [tab2, tab1].
            Assert.False(closed);
            Assert.False(tab2.IsModified);
            Assert.True(tab1.IsModified);
            Assert.Contains("SELECT 'two';", await File.ReadAllTextAsync(path1), StringComparison.Ordinal);

            // Second attempt: only the remaining modified document is listed, Save writes path2 and closes.
            window.Commands["Exit"].Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<SaveChangesDialog>().Any());
            var dialog = Assert.Single(window.OwnedWindows.OfType<SaveChangesDialog>());
            var items = Assert.IsAssignableFrom<IEnumerable<string>>(Find<ListBox>(dialog, "ModifiedDocumentsList").ItemsSource).ToArray();
            Assert.Single(items);
            ClickDialogButton(dialog, "Save");
            await WaitUntilAsync(window, () => closed);

            Assert.True(closed);
            Assert.Contains("SELECT 'one';", await File.ReadAllTextAsync(path2), StringComparison.Ordinal);
        }
        finally
        {
            if (!closed)
                window.Close();
            tempDir.Delete(recursive: true);
        }
    }

    [AvaloniaTheory]
    [InlineData("Yes", true)]
    [InlineData("No", false)]
    [InlineData("Cancel", false)]
    public async Task SH001_ExitChecksOpenTransactionsAfterCombinedSavePrompt(string choice, bool expectCommit)
    {
        var session1 = new FakeQuerySession { OpenTransactions = 0 };
        var window = new MainWindow
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(session1)
        };
        var closed = false;
        window.Closed += (_, _) => closed = true;
        window.Show();
        try
        {
            var dock = FindDock(window);
            var tab1 = OpenQuery(window, dock);
            var tab2 = OpenQuery(window, dock);
            var session2 = Assert.IsType<FakeQuerySession>(State(tab2).Session);
            session2.OpenTransactions = 1;
            Assert.IsType<QueryDocumentView>(tab1.Content).Editor.Text = "SELECT 1;";
            Assert.IsType<QueryDocumentView>(tab2.Content).Editor.Text = "BEGIN TRAN;";
            Update(window);

            window.Commands["Exit"].Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<SaveChangesDialog>().Any());
            Assert.Equal(0, session1.TransactionChecks);
            Assert.Equal(0, session2.TransactionChecks);
            ClickDialogButton(Assert.Single(window.OwnedWindows.OfType<SaveChangesDialog>()), "DontSave");

            await WaitUntilAsync(window, () => window.OwnedWindows.Any(child => child.Name == "UncommittedTransactionsDialog"));
            var prompt = Assert.Single(window.OwnedWindows, child => child.Name == "UncommittedTransactionsDialog");
            Assert.Equal(1, session2.TransactionChecks);
            Assert.False(closed);

            Click(Find<Button>(prompt, choice));
            if (choice == "Cancel")
            {
                await WaitUntilAsync(window, () => !window.IsClosingInProgress);
                Assert.False(closed);
                Assert.False(session1.Disposed);
                Assert.False(session2.Disposed);
                Assert.False(session2.Committed);
            }
            else
            {
                await WaitUntilAsync(window, () => closed);
                Assert.True(closed);
                Assert.Equal(1, session1.TransactionChecks);
                Assert.Equal(expectCommit, session2.Committed);
                Assert.True(session1.Disposed);
                Assert.True(session2.Disposed);
            }
        }
        finally
        {
            if (!closed)
                window.Close();
        }
    }

    [AvaloniaFact]
    public async Task SH001_ExitWithExecutingQueryPromptsBeforeCancelingAndNoKeepsAppOpen()
    {
        var started = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        var canceled = false;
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
                    canceled = true;
                    return new BatchResult(BatchOutcome.Canceled, true);
                }
            }
        };
        var window = new MainWindow
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(session)
        };
        var closed = false;
        window.Closed += (_, _) => closed = true;
        window.Show();
        try
        {
            var dock = FindDock(window);
            var tab = OpenQuery(window, dock);
            var query = State(tab);
            Assert.IsType<QueryDocumentView>(tab.Content).Editor.Text = "WAITFOR DELAY '00:01:00';";
            tab.IsModified = false;
            window.Commands["ExecuteQuery"].Execute(null);
            await started.Task;
            Assert.True(query.IsExecuting);

            window.Commands["Exit"].Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.Any(child => child.Name == "CancelExecutingQueryDialog"));
            var prompt = Assert.Single(window.OwnedWindows, child => child.Name == "CancelExecutingQueryDialog");
            Assert.False(canceled);

            Click(Find<Button>(prompt, "No"));
            await WaitUntilAsync(window, () => !window.IsClosingInProgress);

            Assert.False(closed);
            Assert.False(canceled);
            Assert.True(query.IsExecuting);
            Assert.False(session.Disposed);
        }
        finally
        {
            release.TrySetResult();
            if (!closed)
                window.Close();
        }
    }

    [AvaloniaFact]
    public async Task SH001_ExitRespectsPromptToSaveUnsavedQueriesDisabledAndIncludesPlainText()
    {
        using var paths = new TemporaryMessageSettings();
        paths.Store.Set(SettingsStore.PromptToSaveUnsavedQueries, false);
        var window = new MainWindow(null, paths.Store) { OpenDisconnectedNewQuery = true };
        var closed = false;
        window.Closed += (_, _) => closed = true;
        window.Show();
        try
        {
            var dock = FindDock(window);
            var queryTab = OpenQuery(window, dock);
            Assert.IsType<QueryDocumentView>(queryTab.Content).Editor.Text = "SELECT 1;";

            // Open a plain-text file and modify it so only the plain-text doc should be listed.
            var tempDir = Directory.CreateTempSubdirectory("tsdm-s29-txt-");
            try
            {
                var txtPath = Path.Combine(tempDir.FullName, "notes.txt");
                await File.WriteAllTextAsync(txtPath, "hello\n");
                window.PickOpenFiles = async _ =>
                    [Assert.IsAssignableFrom<IStorageFile>(await window.StorageProvider.TryGetFileFromPathAsync(txtPath))];
                window.Commands["OpenFile"].Execute(null);
                await WaitUntilAsync(window, () => dock.VisibleDockables?.Count == 2);
                var txtTab = dock.VisibleDockables!.OfType<Document>()
                    .Single(d => d.GetValue(PlainTextDocument.StateProperty) != null);
                Assert.IsType<SqlEditor>(txtTab.Content).Text = "hello world\n";
                Update(window);

                window.Commands["Exit"].Execute(null);
                await WaitUntilAsync(window, () => window.OwnedWindows.OfType<SaveChangesDialog>().Any());
                var dialog = Assert.Single(window.OwnedWindows.OfType<SaveChangesDialog>());
                var items = Assert.IsAssignableFrom<IEnumerable<string>>(Find<ListBox>(dialog, "ModifiedDocumentsList").ItemsSource).ToArray();
                Assert.Equal(["notes.txt*"], items);

                ClickDialogButton(dialog, "DontSave");
                await WaitUntilAsync(window, () => closed);
                Assert.True(closed);
            }
            finally
            {
                tempDir.Delete(recursive: true);
            }
        }
        finally
        {
            if (!closed)
                window.Close();
        }
    }

    [AvaloniaFact]
    public async Task SH001_10_WindowManagerCloseCancelsInitialClosingAndShowsCombinedSavePrompt()
    {
        var window = new MainWindow { OpenDisconnectedNewQuery = true };
        var closed = false;
        window.Closed += (_, _) => closed = true;
        window.Show();
        try
        {
            var dock = FindDock(window);
            var tab1 = OpenQuery(window, dock);
            var tab2 = OpenQuery(window, dock);
            Assert.IsType<QueryDocumentView>(tab1.Content).Editor.Text = "SELECT 1;";
            Assert.IsType<QueryDocumentView>(tab2.Content).Editor.Text = "SELECT 2;";
            Update(window);

            Assert.True(window.SimulateUserCloseRequest());
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<SaveChangesDialog>().Any());
            var dialog = Assert.Single(window.OwnedWindows.OfType<SaveChangesDialog>());
            var items = Assert.IsAssignableFrom<IEnumerable<string>>(Find<ListBox>(dialog, "ModifiedDocumentsList").ItemsSource).ToArray();
            Assert.Equal(2, items.Length);

            ClickDialogButton(dialog, "Cancel");
            await WaitUntilAsync(window, () => !window.IsClosingInProgress);
            Assert.False(closed);
            Assert.True(window.IsVisible);
        }
        finally
        {
            if (!closed)
                window.Close();
        }
    }

    private static void CaptureS29(Window window, bool dark, string scenario)
    {
        var directory = Environment.GetEnvironmentVariable("TSDM_S29_CAPTURE_DIR");
        if (string.IsNullOrWhiteSpace(directory))
            return;
        Directory.CreateDirectory(directory);
        window.UpdateLayout();
        using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
        bitmap.Render(window);
        bitmap.Save(Path.Combine(directory, $"S-29-{scenario}-{(dark ? "dark" : "light")}.png"),
            new PngBitmapEncoderOptions());
    }
}
