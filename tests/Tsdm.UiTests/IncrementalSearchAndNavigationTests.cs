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
using Dock.Avalonia.Controls;
using Dock.Model.Avalonia.Controls;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

public class IncrementalSearchAndNavigationTests
{
    [AvaloniaFact]
    public void QE002_IncrementalSearch_CtrlISearchesDownwardHighlightsUpdatesStatusAndCursor()
    {
        var window = new MainWindow { Width = 1200, Height = 700, OpenDisconnectedNewQuery = true };
        window.Show();
        try
        {
            const string sql =
                "SELECT OrderId\n" +
                "FROM dbo.Orders\n" +
                "WHERE OrderDate > '2026-01-01'\n" +
                "ORDER BY OrderId;";
            var editor = OpenFocusedQueryEditor(window, sql);
            editor.CaretOffset = 0;
            var originalCursor = editor.Cursor;
            Update(window);

            // Ctrl+I starts incremental search, updates status bar, and sets the binocular-with-arrow pointer cursor.
            Press(window, Key.I, RawInputModifiers.Control, PhysicalKey.I);
            Assert.True(editor.IncrementalSearch.IsActive);
            Assert.Equal("Incremental Search: ", window.StatusText);
            Assert.NotNull(editor.IncrementalSearch.ActiveCursor);
            Assert.Same(editor.IncrementalSearch.ActiveCursor, editor.Cursor);
            Assert.Same(editor.IncrementalSearch.ActiveCursor, editor.TextArea.TextView.Cursor);

            // Typing characters searches downward without modifying the document text.
            TypeText(window, "ord");
            Assert.Equal(sql, editor.Text);
            Assert.Equal("Incremental Search: ord", window.StatusText);
            Assert.Equal("Ord", editor.SelectedText);
            Assert.Equal(sql.IndexOf("OrderId", StringComparison.Ordinal), editor.SelectionStart);

            // Pressing Ctrl+I again finds the next occurrence ("Orders").
            Press(window, Key.I, RawInputModifiers.Control, PhysicalKey.I);
            Assert.Equal("Ord", editor.SelectedText);
            Assert.Equal(sql.IndexOf("Orders", StringComparison.Ordinal), editor.SelectionStart);

            // Typing a mismatch appends (not found) without modifying text.
            TypeText(window, "z");
            Assert.Equal(sql, editor.Text);
            Assert.Equal("Incremental Search: ordz (not found)", window.StatusText);

            // Backspace shortens the query and clears (not found).
            Press(window, Key.Back, RawInputModifiers.None, PhysicalKey.Backspace);
            Assert.Equal("Incremental Search: ord", window.StatusText);
            Assert.True(editor.IncrementalSearch.IsFound);

            // Enter ends incremental search without inserting a newline and restores cursor and status.
            Press(window, Key.Enter, RawInputModifiers.None, PhysicalKey.Enter);
            Assert.False(editor.IncrementalSearch.IsActive);
            Assert.Equal(sql, editor.Text);
            Assert.Equal("Ready", window.StatusText);
            Assert.Null(editor.IncrementalSearch.ActiveCursor);
            Assert.Same(originalCursor, editor.Cursor);

            // Starting again and pressing Ctrl+I immediately recalls the previous query ("ord").
            Press(window, Key.I, RawInputModifiers.Control, PhysicalKey.I);
            Assert.True(editor.IncrementalSearch.IsActive);
            Press(window, Key.I, RawInputModifiers.Control, PhysicalKey.I);
            Assert.Equal("Incremental Search: ord", window.StatusText);
            Assert.Equal("Ord", editor.SelectedText);

            // Esc ends incremental search and restores Ready status.
            Press(window, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape);
            Assert.False(editor.IncrementalSearch.IsActive);
            Assert.Equal("Ready", window.StatusText);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void QE002_IncrementalSearch_EditAdvancedMenuCommandStartsSearch()
    {
        var window = new MainWindow { Width = 1200, Height = 700, OpenDisconnectedNewQuery = true };
        window.Show();
        try
        {
            var editor = OpenFocusedQueryEditor(window, "SELECT alpha, beta FROM dbo.Gamma;");
            editor.CaretOffset = 0;
            Update(window);

            Assert.True(window.Commands["IncrementalSearch"].CanExecute(null));
            window.Commands["IncrementalSearch"].Execute(null);
            Update(window);

            Assert.True(editor.IncrementalSearch.IsActive);
            Assert.Equal("Incremental Search: ", window.StatusText);

            TypeText(window, "gam");
            Assert.Equal("Gam", editor.SelectedText);
            Assert.Equal("Incremental Search: gam", window.StatusText);

            Press(window, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape);
            Assert.False(editor.IncrementalSearch.IsActive);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void QE002_IncrementalSearch_ReverseCtrlShiftISearchesUpward()
    {
        var window = new MainWindow { Width = 1200, Height = 700, OpenDisconnectedNewQuery = true };
        window.Show();
        try
        {
            const string sql = "SELECT first_item\nFROM second_item\nWHERE third_item = 1;";
            var editor = OpenFocusedQueryEditor(window, sql);
            editor.CaretOffset = sql.Length;
            Update(window);

            Press(window, Key.I, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.I);
            Assert.True(editor.IncrementalSearch.IsActive);
            Assert.Equal(IncrementalSearchDirection.Reverse, editor.IncrementalSearch.Direction);
            Assert.Equal("Reverse Incremental Search: ", window.StatusText);

            TypeText(window, "item");
            Assert.Equal("Reverse Incremental Search: item", window.StatusText);
            Assert.Equal(sql.LastIndexOf("item", StringComparison.Ordinal), editor.SelectionStart);

            // Ctrl+Shift+I again searches upward to the previous occurrence.
            Press(window, Key.I, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.I);
            Assert.Equal(sql.IndexOf("second_item", StringComparison.Ordinal) + "second_".Length, editor.SelectionStart);

            Press(window, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape);
            Assert.False(editor.IncrementalSearch.IsActive);
            Assert.Equal("Ready", window.StatusText);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void QE002_IncrementalSearch_SkipsHiddenTextAndUsesMatchCaseSetting()
    {
        var window = new MainWindow { Width = 1200, Height = 700, OpenDisconnectedNewQuery = true };
        window.Show();
        try
        {
            const string sql = "SELECT HiddenTarget;\nSELECT VisibleTarget;\nSELECT visibletarget;";
            var editor = OpenFocusedQueryEditor(window, sql);
            var hiddenStart = sql.IndexOf("HiddenTarget", StringComparison.Ordinal);
            editor.IncrementalSearch.HiddenRangesProvider = () => [new SearchTextRange(hiddenStart, "HiddenTarget".Length)];
            editor.CaretOffset = 0;
            Update(window);

            // Case-insensitive search skips HiddenTarget and lands on VisibleTarget.
            Press(window, Key.I, RawInputModifiers.Control, PhysicalKey.I);
            TypeText(window, "target");
            Assert.Equal(sql.IndexOf("VisibleTarget", StringComparison.Ordinal) + "Visible".Length, editor.SelectionStart);
            Press(window, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape);

            // Turning MatchCase on makes the next incremental search match exact casing ("visibletarget").
            window.SearchState.MatchCase = true;
            editor.CaretOffset = 0;
            Update(window);

            Press(window, Key.I, RawInputModifiers.Control, PhysicalKey.I);
            TypeText(window, "visibletarget");
            Assert.Equal(sql.IndexOf("visibletarget", StringComparison.Ordinal), editor.SelectionStart);
            Assert.Equal("Incremental Search: visibletarget", window.StatusText);

            Press(window, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SH005_5_ChordDuringIncrementalSearchRestoresSearchStatusAndSaveEndsSearch()
    {
        var window = new MainWindow { Width = 1200, Height = 700, OpenDisconnectedNewQuery = true };
        window.Show();
        try
        {
            var editor = OpenFocusedQueryEditor(window, "SELECT 1;\nSELECT 2;");
            editor.CaretOffset = 0;
            Update(window);

            Press(window, Key.I, RawInputModifiers.Control, PhysicalKey.I);
            TypeText(window, "sel");
            Assert.Equal("Incremental Search: sel", window.StatusText);

            // Starting a chord replaces the status bar temporarily; Esc cancels the chord and reveals incremental search.
            Press(window, Key.K, RawInputModifiers.Control, PhysicalKey.K);
            Assert.Equal("(Ctrl+K) was pressed. Waiting for second key of chord...", window.StatusText);
            Assert.True(editor.IncrementalSearch.IsActive);

            Press(window, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape);
            Assert.True(editor.IncrementalSearch.IsActive);
            Assert.Equal("Incremental Search: sel", window.StatusText);

            // Saving during an active search ends incremental search and displays "Item(s) Saved".
            window.Status.ShowItemsSaved();
            Update(window);
            Assert.False(editor.IncrementalSearch.IsActive);
            Assert.Equal("Item(s) Saved", window.StatusText);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void QE002_NavigateBackwardForward_TracksMovesOverTenLinesCrossDocumentsAndSelectToLastNavigation()
    {
        var window = new MainWindow { Width = 1200, Height = 700, OpenDisconnectedNewQuery = true };
        window.Show();
        try
        {
            var backCommand = window.Commands["NavigateBackward"];
            var forwardCommand = window.Commands["NavigateForward"];
            Assert.False(backCommand.CanExecute(null));
            Assert.False(forwardCommand.CanExecute(null));

            var lines = string.Join('\n', Enumerable.Range(1, 35).Select(n => $"SELECT {n} AS Row_{n};"));
            var editor1 = OpenFocusedQueryEditor(window, lines);
            editor1.GoToLine(1);
            Update(window);
            Assert.False(backCommand.CanExecute(null));

            // Moving <= 10 lines (line 1 -> line 11) does not push a navigation history entry.
            editor1.GoToLine(11);
            Update(window);
            Assert.False(backCommand.CanExecute(null));

            // Moving > 10 lines from line 1 (line 25) records a navigation entry and enables Navigate Backward.
            editor1.GoToLine(25);
            Update(window);
            Assert.True(backCommand.CanExecute(null));
            Assert.False(forwardCommand.CanExecute(null));

            // Ctrl+= selects from current caret (line 25) back to last navigate-back location (line 1).
            Press(window, Key.OemPlus, RawInputModifiers.Control, PhysicalKey.Equal);
            Assert.False(editor1.TextArea.Selection.IsEmpty);
            Assert.Equal(0, editor1.SelectionStart);
            Assert.True(editor1.SelectionLength > 0);
            editor1.GoToLine(25);
            Update(window);

            // Opening a second document records a cross-document switch.
            var editor2 = OpenFocusedQueryEditor(window, "SELECT 'second document';");
            Update(window);
            Assert.True(backCommand.CanExecute(null));

            // Ctrl+- navigates back to doc1 at line 25.
            Press(window, Key.OemMinus, RawInputModifiers.Control, PhysicalKey.Minus);
            var dock = FindDock(window);
            var activeDoc = Assert.IsType<Document>(dock.ActiveDockable);
            Assert.Same(editor1, Assert.IsType<QueryDocumentView>(activeDoc.Content).Editor);
            Assert.Equal(25, editor1.TextArea.Caret.Line);
            Assert.True(forwardCommand.CanExecute(null));

            // Ctrl+- again navigates back to line 1 of doc1.
            Press(window, Key.OemMinus, RawInputModifiers.Control, PhysicalKey.Minus);
            Assert.Equal(1, editor1.TextArea.Caret.Line);
            Assert.False(backCommand.CanExecute(null));

            // Ctrl+Shift+- navigates forward to line 25, then again to doc2.
            Press(window, Key.OemMinus, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.Minus);
            Assert.Equal(25, editor1.TextArea.Caret.Line);

            Press(window, Key.OemMinus, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.Minus);
            activeDoc = Assert.IsType<Document>(dock.ActiveDockable);
            Assert.Same(editor2, Assert.IsType<QueryDocumentView>(activeDoc.Content).Editor);
            Assert.False(forwardCommand.CanExecute(null));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void SH003_1_NavigateBackwardDropDownListsRecentLocationsAndJumpsMultiStep()
    {
        var window = new MainWindow { Width = 1200, Height = 700, OpenDisconnectedNewQuery = true };
        window.Show();
        try
        {
            var lines = string.Join('\n', Enumerable.Range(1, 50).Select(n => $"SELECT {n} AS Item_{n};"));
            var editor1 = OpenFocusedQueryEditor(window, lines);
            editor1.GoToLine(1);
            Update(window);
            editor1.GoToLine(20);
            Update(window);
            editor1.GoToLine(40);
            Update(window);

            var toolbar = Assert.Single(window.GetVisualDescendants().OfType<ShellToolbar>());
            var backButton = Assert.Single(toolbar.GetVisualDescendants().OfType<SplitButton>(),
                button => button.Name == "NavigateBackward");
            Assert.True(backButton.IsEffectivelyEnabled);

            var flyout = Assert.IsType<MenuFlyout>(backButton.Flyout);
            flyout.ShowAt(backButton);
            Update(window);

            var items = flyout.Items.OfType<MenuItem>().ToArray();
            Assert.Equal(2, items.Length);
            Assert.Contains("Line 20", items[0].Header?.ToString(), StringComparison.Ordinal);
            Assert.Equal(1, items[0].CommandParameter);
            Assert.Contains("Line 1", items[1].Header?.ToString(), StringComparison.Ordinal);
            Assert.Equal(2, items[1].CommandParameter);

            // Choosing the 2nd drop-down entry jumps directly to line 1.
            items[1].Command!.Execute(items[1].CommandParameter);
            flyout.Hide();
            Update(window);

            Assert.Equal(1, editor1.TextArea.Caret.Line);
            Assert.False(backButton.IsEffectivelyEnabled);
            Assert.True(window.Commands["NavigateForward"].CanExecute(null));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE002_NavigateBackward_ReopensClosedSavedFileAndPrunesClosedUnsavedTab()
    {
        var tempDir = Directory.CreateTempSubdirectory("tsdm-q26-nav-");
        var sqlPath = Path.Combine(tempDir.FullName, "saved-nav.sql");
        await File.WriteAllTextAsync(sqlPath,
            string.Join('\n', Enumerable.Range(1, 30).Select(n => $"SELECT {n};")));

        var window = new MainWindow { Width = 1200, Height = 700, OpenDisconnectedNewQuery = true };
        window.Show();
        try
        {
            var file = await window.StorageProvider.TryGetFileFromPathAsync(sqlPath);
            Assert.NotNull(file);
            window.PickOpenFiles = _ => Task.FromResult<IReadOnlyList<Avalonia.Platform.Storage.IStorageFile>>([file!]);
            window.Commands["OpenFileDisconnected"].Execute(null);
            Update(window);

            var dock = FindDock(window);
            var savedDoc = Assert.IsType<Document>(dock.ActiveDockable);
            var savedEditor = Assert.IsType<QueryDocumentView>(savedDoc.Content).Editor;
            savedEditor.GoToLine(22);
            Update(window);

            // Open an unsaved tab, then close the saved file tab.
            var unsavedEditor = OpenFocusedQueryEditor(window, "SELECT 'unsaved';");
            var unsavedDoc = Assert.IsType<Document>(dock.ActiveDockable);
            var factory = Assert.IsType<ShellDockFactory>(Assert.Single(window.GetVisualDescendants().OfType<DockControl>()).Factory);
            factory.CloseDockable(savedDoc);
            Update(window);

            // Navigating backward reopens the closed saved file and moves the caret to line 22.
            Assert.True(window.Commands["NavigateBackward"].CanExecute(null));
            window.Commands["NavigateBackward"].Execute(null);
            for (var i = 0; i < 10 && dock.ActiveDockable == unsavedDoc; i++)
            {
                await Task.Delay(25);
                Update(window);
            }

            var reopenedDoc = Assert.IsType<Document>(dock.ActiveDockable);
            Assert.NotSame(unsavedDoc, reopenedDoc);
            var reopenedEditor = Assert.IsType<QueryDocumentView>(reopenedDoc.Content).Editor;
            Assert.Equal(22, reopenedEditor.TextArea.Caret.Line);

            // Closing the unsaved tab prunes its forward entry cleanly.
            factory.CloseDockable(unsavedDoc);
            Update(window);
            Assert.False(window.Commands["NavigateForward"].CanExecute(null));
            _ = unsavedEditor;
        }
        finally
        {
            window.Close();
            tempDir.Delete(recursive: true);
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void CaptureIncrementalSearchAndNavigationScreenshots(bool dark)
    {
        var directory = Environment.GetEnvironmentVariable("TSDM_CAPTURE_Q26_SCREENSHOTS");
        if (string.IsNullOrWhiteSpace(directory))
            return;

        var app = Application.Current!;
        var previousTheme = app.RequestedThemeVariant;
        app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        var window = new MainWindow { Width = 1280, Height = 800, OpenDisconnectedNewQuery = true };
        window.Show();
        try
        {
            var script = string.Join('\n',
                "-- Incremental search (Ctrl+I) and Navigate Backward/Forward (Ctrl+- / Ctrl+Shift+-)",
                "SELECT TOP (50)",
                "    o.OrderId,",
                "    o.CustomerId,",
                "    o.OrderDate,",
                "    o.TotalAmount",
                "FROM dbo.Orders AS o",
                "WHERE o.Status = 'Open'",
                "ORDER BY o.OrderDate DESC;",
                "",
                "-- Spacer section to exceed the 10-line navigation threshold",
                "GO",
                "",
                "SELECT",
                "    c.CustomerId,",
                "    c.CustomerName,",
                "    COUNT(o.OrderId) AS OrderCount",
                "FROM dbo.Customers AS c",
                "INNER JOIN dbo.Orders AS o ON o.CustomerId = c.CustomerId",
                "GROUP BY c.CustomerId, c.CustomerName",
                "HAVING COUNT(o.OrderId) > 5",
                "ORDER BY OrderCount DESC;");

            var editor = OpenFocusedQueryEditor(window, script);
            editor.GoToLine(1);
            Update(window);
            editor.GoToLine(19);
            Update(window);
            editor.GoToLine(2);
            Update(window);

            // Start incremental search from line 2 and type "Orders" so the match is highlighted and status bar updates.
            Press(window, Key.I, RawInputModifiers.Control, PhysicalKey.I);
            TypeText(window, "Orders");
            Update(window);

            Directory.CreateDirectory(directory);
            using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
            bitmap.Render(window);
            bitmap.Save(Path.Combine(directory, $"Q-26-{(dark ? "dark" : "light")}.png"),
                new PngBitmapEncoderOptions());
        }
        finally
        {
            window.Close();
            app.RequestedThemeVariant = previousTheme;
        }
    }

    private static SqlEditor OpenFocusedQueryEditor(MainWindow window, string text)
    {
        Update(window);
        window.OpenScriptQueryAsync(text).GetAwaiter().GetResult();
        Update(window);
        var dock = FindDock(window);
        var activeDoc = Assert.IsType<Document>(dock.ActiveDockable);
        var editor = Assert.IsType<QueryDocumentView>(activeDoc.Content).Editor;
        Assert.True(editor.TextArea.Focus());
        Update(window);
        return editor;
    }

    private static DocumentDock FindDock(MainWindow window)
    {
        var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
        return Assert.IsType<DocumentDock>(host.Factory!.FindDockable(host.Layout!, item => item.Id == "documents"));
    }

    private static void TypeText(MainWindow window, string text)
    {
        foreach (var ch in text)
        {
            window.KeyTextInput(ch.ToString());
            Update(window);
        }
    }

    private static void Press(MainWindow window, Key key, RawInputModifiers modifiers, PhysicalKey physical)
    {
        window.KeyPress(key, modifiers, physical, null);
        window.KeyRelease(key, modifiers, physical, null);
        Update(window);
    }

    private static void Update(MainWindow window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }
}
