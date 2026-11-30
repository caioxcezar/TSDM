using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Model.Avalonia.Controls;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

public class BookmarksTests
{
    [AvaloniaFact]
    public void QE002_11_BookmarksGroupedIntoFoldersAndDisabledSkippedByNextPrevious()
    {
        var window = CreateWindow();
        try
        {
            var editor = OpenQueryEditor(window, "SELECT 1;\nSELECT 2;\nSELECT 3;\nSELECT 4;\nSELECT 5;\nSELECT 6;");

            // Toggle bookmarks on lines 1, 3, and 5
            ToggleBookmarkOnLine(window, editor, 1);
            ToggleBookmarkOnLine(window, editor, 3);
            ToggleBookmarkOnLine(window, editor, 5);
            Assert.Equal(3, window.Bookmarks.Bookmarks.Count);
            Assert.NotNull(editor.IndicatorMargin.GetBookmarkForLine(1));
            Assert.NotNull(editor.IndicatorMargin.GetBookmarkForLine(3));
            Assert.NotNull(editor.IndicatorMargin.GetBookmarkForLine(5));

            // Open Bookmarks tool window
            window.Commands["BookmarksWindow"].Execute(null);
            Flush(window);
            var view = window.GetVisualDescendants().OfType<BookmarksView>().Single();

            // Create a folder via the New folder button
            var newFolderButton = view.GetVisualDescendants().OfType<Button>()
                .Single(b => b.Name == "BookmarksToolbar_NewFolder");
            newFolderButton.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Flush(window);
            Assert.Single(window.Bookmarks.Folders);
            var folder = window.Bookmarks.Folders[0];

            // Group bookmarks 1, 2, 3 into the folder
            var b1 = window.Bookmarks.Bookmarks[0];
            var b2 = window.Bookmarks.Bookmarks[1];
            var b3 = window.Bookmarks.Bookmarks[2];
            Assert.True(window.Bookmarks.MoveBookmarkToFolder(b1.Id, folder.Id));
            Assert.True(window.Bookmarks.MoveBookmarkToFolder(b2.Id, folder.Id));
            Assert.True(window.Bookmarks.MoveBookmarkToFolder(b3.Id, folder.Id));
            Flush(window);

            var folderItem = view.Tree.Items.OfType<TreeViewItem>()
                .Single(i => ReferenceEquals(i.Tag, folder));
            Assert.Equal(3, folderItem.Items.Count);

            // Disable the middle bookmark (line 3) using its CheckBox in the Bookmarks window
            var middleRow = folderItem.Items.OfType<TreeViewItem>()
                .Single(i => ReferenceEquals(i.Tag, b2));
            var middleCheckBox = middleRow.GetVisualDescendants().OfType<CheckBox>()
                .Single(c => c.Name == "BookmarkEnabledCheckBox");
            Assert.True(middleCheckBox.IsChecked);
            middleCheckBox.IsChecked = false;
            Flush(window);

            Assert.False(b2.IsEnabled);
            Assert.False(editor.IndicatorMargin.GetBookmarkForLine(3)!.IsEnabled);

            // Next / Previous skip the disabled bookmark on line 3 and wrap around
            editor.GoToLine(1);
            Flush(window);

            window.Commands["NextBookmark"].Execute(null);
            Flush(window);
            Assert.Equal(5, editor.TextArea.Caret.Line);

            window.Commands["NextBookmark"].Execute(null);
            Flush(window);
            Assert.Equal(1, editor.TextArea.Caret.Line);

            window.Commands["PreviousBookmark"].Execute(null);
            Flush(window);
            Assert.Equal(5, editor.TextArea.Caret.Line);

            window.Commands["PreviousBookmark"].Execute(null);
            Flush(window);
            Assert.Equal(1, editor.TextArea.Caret.Line);

            // Selecting the folder enables in-folder Next / Previous buttons and skips disabled ones
            view.SelectFolder(folder.Id);
            Flush(window);
            Assert.True(window.Commands["NextBookmarkInFolder"].CanExecute(null));
            Assert.True(window.Commands["PreviousBookmarkInFolder"].CanExecute(null));

            window.Commands["NextBookmarkInFolder"].Execute(null);
            Flush(window);
            Assert.Equal(5, editor.TextArea.Caret.Line);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task QE002_Bookmarks_NavigateAcrossDocumentsAndReopenClosedFile()
    {
        var tempDir = Directory.CreateTempSubdirectory("tsdm-bookmarks-");
        var sqlPath = Path.Combine(tempDir.FullName, "bookmarked.sql");
        await File.WriteAllTextAsync(sqlPath, "SELECT 1;\nSELECT 2;\nSELECT 3;\nSELECT 4;");

        var window = CreateWindow();
        try
        {
            var storageFile = await window.StorageProvider.TryGetFileFromPathAsync(sqlPath);
            Assert.NotNull(storageFile);
            window.PickOpenFiles = _ => Task.FromResult<IReadOnlyList<IStorageFile>>([storageFile!]);
            window.Commands["OpenFileDisconnected"].Execute(null);
            await WaitUntilAsync(window, () => window.GetVisualDescendants().OfType<QueryDocumentView>().Any());

            var fileEditor = window.GetVisualDescendants().OfType<QueryDocumentView>().Single().Editor;
            ToggleBookmarkOnLine(window, fileEditor, 3);

            // Open a second unsaved query editor and add a bookmark on line 2
            var secondEditor = OpenQueryEditor(window, "SELECT 10;\nSELECT 20;\nSELECT 30;");
            ToggleBookmarkOnLine(window, secondEditor, 2);

            // Close the file-backed document tab
            var dockControl = window.GetVisualDescendants().OfType<Dock.Avalonia.Controls.DockControl>().Single();
            var factory = (ShellDockFactory)dockControl.Factory!;
            var fileTab = factory.GetOpenDocuments((Dock.Model.Controls.IRootDock)dockControl.Layout!)
                .Single(d => string.Equals(d.GetValue(MainWindow.CanonicalPathProperty), CanonicalFilePath.Resolve(sqlPath), StringComparison.Ordinal));
            factory.CloseDockable(fileTab);
            Flush(window);

            // NextBookmark from secondEditor line 2 should reopen bookmarked.sql and jump to line 3
            secondEditor.GoToLine(2);
            Flush(window);
            window.Commands["NextBookmark"].Execute(null);
            await WaitUntilAsync(window, () =>
                window.GetVisualDescendants().OfType<QueryDocumentView>().Any(v =>
                    v.Editor != secondEditor && v.Editor.TextArea.Caret.Line == 3));

            var reopened = window.GetVisualDescendants().OfType<QueryDocumentView>()
                .Single(v => v.Editor != secondEditor).Editor;
            Assert.Equal(3, reopened.TextArea.Caret.Line);
        }
        finally
        {
            window.Close();
            tempDir.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public void QE002_Bookmarks_ClosingUnsavedDocumentClearsBookmarksAndWrapsInRemainingDocument()
    {
        var window = CreateWindow();
        try
        {
            var dockControl = window.GetVisualDescendants().OfType<Dock.Avalonia.Controls.DockControl>().Single();
            var factory = (ShellDockFactory)dockControl.Factory!;
            var root = (Dock.Model.Controls.IRootDock)dockControl.Layout!;

            window.Commands["NewQuery"].Execute(null);
            Flush(window);
            var firstTab = factory.GetOpenDocuments(root).First();
            var firstQuery = firstTab.GetValue(QueryDocument.StateProperty)!;
            firstQuery.LoadScript("SELECT 1;\nSELECT 2;\nSELECT 3;");
            var firstEditor = ((QueryDocumentView)firstTab.Content!).Editor;
            Flush(window);

            Assert.True(firstEditor.IndicatorMargin.IsSubscribedToStore);
            ToggleBookmarkOnLine(window, firstEditor, 2);

            window.Commands["NewQuery"].Execute(null);
            Flush(window);
            var secondTab = factory.GetOpenDocuments(root).Single(d => d != firstTab);
            var secondQuery = secondTab.GetValue(QueryDocument.StateProperty)!;
            secondQuery.LoadScript("SELECT 10;\nSELECT 20;\nSELECT 30;\nSELECT 40;");
            var secondEditor = ((QueryDocumentView)secondTab.Content!).Editor;
            Flush(window);

            ToggleBookmarkOnLine(window, secondEditor, 1);
            ToggleBookmarkOnLine(window, secondEditor, 4);
            Assert.Equal(3, window.Bookmarks.Bookmarks.Count);

            // Close the first unsaved bookmarked document; its bookmarks are cleared and margin unsubscribes.
            factory.CloseDockable(firstTab);
            Flush(window);

            Assert.False(firstEditor.IndicatorMargin.IsSubscribedToStore);
            Assert.True(secondEditor.IndicatorMargin.IsSubscribedToStore);
            Assert.Equal(2, window.Bookmarks.Bookmarks.Count);

            // Wrap-around Next / Previous in the remaining open document does not stall.
            secondEditor.GoToLine(4);
            Flush(window);
            window.Commands["NextBookmark"].Execute(null);
            Flush(window);
            Assert.Equal(1, secondEditor.TextArea.Caret.Line);

            window.Commands["PreviousBookmark"].Execute(null);
            Flush(window);
            Assert.Equal(4, secondEditor.TextArea.Caret.Line);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task QE002_Bookmarks_SkipsDeletedClosedFileAndWrapsInOpenDocument()
    {
        var tempDir = Directory.CreateTempSubdirectory("tsdm-bookmarks-missing-");
        var sqlPath = Path.Combine(tempDir.FullName, "deleted.sql");
        await File.WriteAllTextAsync(sqlPath, "SELECT 1;\nSELECT 2;");

        var window = CreateWindow();
        try
        {
            var storageFile = await window.StorageProvider.TryGetFileFromPathAsync(sqlPath);
            Assert.NotNull(storageFile);
            window.PickOpenFiles = _ => Task.FromResult<IReadOnlyList<IStorageFile>>([storageFile!]);
            window.Commands["OpenFileDisconnected"].Execute(null);
            await WaitUntilAsync(window, () => window.GetVisualDescendants().OfType<QueryDocumentView>().Any());

            var fileEditor = window.GetVisualDescendants().OfType<QueryDocumentView>().Single().Editor;
            ToggleBookmarkOnLine(window, fileEditor, 2);

            var openEditor = OpenQueryEditor(window, "SELECT 10;\nSELECT 20;\nSELECT 30;");
            ToggleBookmarkOnLine(window, openEditor, 1);
            ToggleBookmarkOnLine(window, openEditor, 3);

            var dockControl = window.GetVisualDescendants().OfType<Dock.Avalonia.Controls.DockControl>().Single();
            var factory = (ShellDockFactory)dockControl.Factory!;
            var fileTab = factory.GetOpenDocuments((Dock.Model.Controls.IRootDock)dockControl.Layout!)
                .Single(d => string.Equals(d.GetValue(MainWindow.CanonicalPathProperty), CanonicalFilePath.Resolve(sqlPath), StringComparison.Ordinal));
            factory.CloseDockable(fileTab);
            Flush(window);

            // Delete the closed file on disk so its bookmark becomes unreachable.
            File.Delete(sqlPath);

            openEditor.GoToLine(3);
            Flush(window);
            window.Commands["NextBookmark"].Execute(null);
            Flush(window);
            Assert.Equal(1, openEditor.TextArea.Caret.Line);

            window.Commands["PreviousBookmark"].Execute(null);
            Flush(window);
            Assert.Equal(3, openEditor.TextArea.Caret.Line);
        }
        finally
        {
            window.Close();
            if (tempDir.Exists)
                tempDir.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public void QE002_Bookmarks_ClearRequiresConfirmationAndClearsActiveDocumentOnly()
    {
        var window = CreateWindow();
        try
        {
            var editor1 = OpenQueryEditor(window, "SELECT 1;\nSELECT 2;");
            ToggleBookmarkOnLine(window, editor1, 1);

            var editor2 = OpenQueryEditor(window, "SELECT 3;\nSELECT 4;");
            ToggleBookmarkOnLine(window, editor2, 2);
            Assert.Equal(2, window.Bookmarks.Bookmarks.Count);

            // Cancel confirmation: bookmarks remain
            window.ConfirmClearBookmarks = () => Task.FromResult(false);
            window.Commands["ClearBookmarks"].Execute(null);
            Flush(window);
            Assert.Equal(2, window.Bookmarks.Bookmarks.Count);

            // Confirm: only active document (editor2) bookmarks are cleared
            window.ConfirmClearBookmarks = () => Task.FromResult(true);
            window.Commands["ClearBookmarks"].Execute(null);
            Flush(window);
            Assert.Single(window.Bookmarks.Bookmarks);
            Assert.Equal(1, window.Bookmarks.Bookmarks[0].LineNumber);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void QE002_Bookmarks_TextEditorToolbarVisibilityAndButtons()
    {
        var window = CreateWindow();
        try
        {
            var toolbar = window.GetVisualDescendants().OfType<TextEditorToolbar>().Single();
            Assert.False(toolbar.IsVisible);

            window.Commands["TextEditorToolbar"].Execute(null);
            Flush(window);
            Assert.True(toolbar.IsVisible);

            var buttonNames = toolbar.GetVisualDescendants().OfType<Button>()
                .Select(b => b.Name ?? string.Empty)
                .ToArray();
            Assert.Equal<string>(
                ["TextEditor_ToggleBookmark", "TextEditor_PreviousBookmark", "TextEditor_NextBookmark", "TextEditor_ClearBookmarks", "TextEditor_CompleteWord"],
                buttonNames);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void QE002_Bookmarks_KeyboardChordsToggleNavigateAndOpenWindow()
    {
        var window = CreateWindow();
        try
        {
            var editor = OpenQueryEditor(window, "SELECT 1;\nSELECT 2;\nSELECT 3;\nSELECT 4;");
            editor.GoToLine(2);
            Flush(window);

            // Ctrl+K, Ctrl+K toggles bookmark on line 2
            SendChord(window, Key.K, Key.K);
            Assert.Single(window.Bookmarks.Bookmarks);
            Assert.Equal(2, window.Bookmarks.Bookmarks[0].LineNumber);

            editor.GoToLine(4);
            Flush(window);
            SendChord(window, Key.K, Key.K);
            Assert.Equal(2, window.Bookmarks.Bookmarks.Count);

            // Ctrl+K, Ctrl+P moves to line 2
            SendChord(window, Key.K, Key.P);
            Assert.Equal(2, editor.TextArea.Caret.Line);

            // Ctrl+K, Ctrl+N moves to line 4
            SendChord(window, Key.K, Key.N);
            Assert.Equal(4, editor.TextArea.Caret.Line);

            // Ctrl+K, Ctrl+W opens Bookmarks window
            SendChord(window, Key.K, Key.W);
            Assert.NotNull(window.GetVisualDescendants().OfType<BookmarksView>().FirstOrDefault());
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void QE002_Bookmarks_InsertingLineAboveShiftsBookmarkLineNumber()
    {
        var window = CreateWindow();
        try
        {
            var editor = OpenQueryEditor(window, "SELECT 1;\nSELECT 2;\nSELECT 3;");
            ToggleBookmarkOnLine(window, editor, 2);

            editor.Document.Insert(0, "-- header\n");
            Flush(window);

            Assert.Single(window.Bookmarks.Bookmarks);
            Assert.Equal(3, window.Bookmarks.Bookmarks[0].LineNumber);
            Assert.NotNull(editor.IndicatorMargin.GetBookmarkForLine(3));
            Assert.Null(editor.IndicatorMargin.GetBookmarkForLine(2));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void CaptureBookmarksScreenshots(bool dark)
    {
        var directory = Environment.GetEnvironmentVariable("TSDM_CAPTURE_Q24_SCREENSHOTS");
        if (string.IsNullOrWhiteSpace(directory))
            return;

        var app = Application.Current!;
        var previousTheme = app.RequestedThemeVariant;
        app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        var window = new MainWindow { Width = 1280, Height = 800, OpenDisconnectedNewQuery = true };
        window.Show();
        try
        {
            var editor = OpenQueryEditor(window,
                "-- Sales reporting query\n" +
                "SELECT TOP (100) c.CustomerId, c.Name, o.OrderDate\n" +
                "FROM dbo.Customers AS c\n" +
                "INNER JOIN dbo.Orders AS o ON o.CustomerId = c.CustomerId\n" +
                "WHERE o.OrderDate >= '2026-01-01'\n" +
                "ORDER BY o.OrderDate DESC;");

            ToggleBookmarkOnLine(window, editor, 2);
            ToggleBookmarkOnLine(window, editor, 4);
            ToggleBookmarkOnLine(window, editor, 6);

            var folder = window.Bookmarks.CreateFolder("Reporting");
            var b1 = window.Bookmarks.Bookmarks[0];
            var b2 = window.Bookmarks.Bookmarks[1];
            window.Bookmarks.RenameBookmark(b1.Id, "Select columns");
            window.Bookmarks.RenameBookmark(b2.Id, "Join orders");
            window.Bookmarks.MoveBookmarkToFolder(b1.Id, folder.Id);
            window.Bookmarks.MoveBookmarkToFolder(b2.Id, folder.Id);
            window.Bookmarks.SetEnabled(b2.Id, false);

            window.Commands["TextEditorToolbar"].Execute(null);
            window.Commands["BookmarksWindow"].Execute(null);
            Flush(window);

            Directory.CreateDirectory(directory);
            using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
            bitmap.Render(window);
            bitmap.Save(Path.Combine(directory, $"Q-24-{(dark ? "dark" : "light")}.png"),
                new PngBitmapEncoderOptions());
        }
        finally
        {
            window.Close();
            app.RequestedThemeVariant = previousTheme;
        }
    }

    private static MainWindow CreateWindow()
    {
        var window = new MainWindow { OpenDisconnectedNewQuery = true };
        window.Show();
        Flush(window);
        return window;
    }

    private static SqlEditor OpenQueryEditor(MainWindow window, string text)
    {
        window.Commands["NewQuery"].Execute(null);
        Flush(window);
        var editor = window.GetVisualDescendants().OfType<QueryDocumentView>().Last().Editor;
        editor.Text = text;
        editor.TextArea.Focus();
        Flush(window);
        return editor;
    }

    private static void ToggleBookmarkOnLine(MainWindow window, SqlEditor editor, int line)
    {
        editor.GoToLine(line);
        Flush(window);
        window.Commands["ToggleBookmark"].Execute(null);
        Flush(window);
    }

    private static void SendChord(MainWindow window, Key first, Key second)
    {
        window.KeyPress(first, RawInputModifiers.Control, PhysicalKey.None, null);
        Flush(window);
        window.KeyPress(second, RawInputModifiers.Control, PhysicalKey.None, null);
        Flush(window);
    }

    private static void Flush(MainWindow window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static async Task WaitUntilAsync(MainWindow window, Func<bool> condition)
    {
        for (var i = 0; i < 60 && !condition(); i++)
        {
            Flush(window);
            await Task.Delay(25);
        }
        Flush(window);
        Assert.True(condition());
    }
}
