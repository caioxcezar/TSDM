using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;
using Dock.Avalonia.Controls;
using Dock.Model.Avalonia.Controls;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

public class RectangularSelectionTests
{
    [AvaloniaFact]
    public void QE002_13_ShiftAltDownCreatesColumnSelectionAndTypingInsertsOnEachLine()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var editor = OpenFocusedQueryEditor(window, "one\ntwo\nthree");
            editor.CaretOffset = 0;
            Update(window);

            Press(window, Key.Down, RawInputModifiers.Shift | RawInputModifiers.Alt, PhysicalKey.ArrowDown);
            Press(window, Key.Down, RawInputModifiers.Shift | RawInputModifiers.Alt, PhysicalKey.ArrowDown);

            var rect = Assert.IsType<RectangleSelection>(editor.TextArea.Selection);
            Assert.Equal(1, Math.Min(rect.StartPosition.Line, rect.EndPosition.Line));
            Assert.Equal(3, Math.Max(rect.StartPosition.Line, rect.EndPosition.Line));

            foreach (var ch in "col_")
            {
                window.KeyTextInput(ch.ToString());
                Update(window);
            }

            Assert.Equal("col_one\ncol_two\ncol_three", editor.Text);
            Assert.IsType<RectangleSelection>(editor.TextArea.Selection);

            // Word-grouped typing across the rectangular column reverts in one undo step.
            Assert.True(editor.Undo());
            Assert.Equal("one\ntwo\nthree", editor.Text);
            Assert.True(editor.Redo());
            Assert.Equal("col_one\ncol_two\ncol_three", editor.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void QE002_RectangularSelection_AllKeyboardBoxSelectDirectionsWorkInMainWindow()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var editor = OpenFocusedQueryEditor(window, "alpha beta\ngamma delta\nepsilon zeta");
            editor.CaretOffset = 0;
            Update(window);

            // Shift+Alt+Down twice then Shift+Alt+Right three times selects columns 1..3 across lines 1..3.
            Press(window, Key.Down, RawInputModifiers.Shift | RawInputModifiers.Alt, PhysicalKey.ArrowDown);
            Press(window, Key.Down, RawInputModifiers.Shift | RawInputModifiers.Alt, PhysicalKey.ArrowDown);
            Press(window, Key.Right, RawInputModifiers.Shift | RawInputModifiers.Alt, PhysicalKey.ArrowRight);
            Press(window, Key.Right, RawInputModifiers.Shift | RawInputModifiers.Alt, PhysicalKey.ArrowRight);
            Press(window, Key.Right, RawInputModifiers.Shift | RawInputModifiers.Alt, PhysicalKey.ArrowRight);

            var rect = Assert.IsType<RectangleSelection>(editor.TextArea.Selection);
            Assert.Equal("alp\ngam\neps", EditorRectangularSelection.GetRectangularText(editor, rect, "\n"));

            // Shift+Alt+Left shrinks by one column; Shift+Alt+Up shrinks by one line.
            Press(window, Key.Left, RawInputModifiers.Shift | RawInputModifiers.Alt, PhysicalKey.ArrowLeft);
            Press(window, Key.Up, RawInputModifiers.Shift | RawInputModifiers.Alt, PhysicalKey.ArrowUp);
            rect = Assert.IsType<RectangleSelection>(editor.TextArea.Selection);
            Assert.Equal("al\nga", EditorRectangularSelection.GetRectangularText(editor, rect, "\n"));

            // Ctrl+Shift+Alt+Right extends by word; Shift+Alt+End extends to line end; Shift+Alt+Home returns to line start.
            Press(window, Key.Right, RawInputModifiers.Control | RawInputModifiers.Shift | RawInputModifiers.Alt, PhysicalKey.ArrowRight);
            rect = Assert.IsType<RectangleSelection>(editor.TextArea.Selection);
            Assert.True(rect.Length > 4);

            Press(window, Key.End, RawInputModifiers.Shift | RawInputModifiers.Alt, PhysicalKey.End);
            rect = Assert.IsType<RectangleSelection>(editor.TextArea.Selection);
            Assert.Equal("alpha beta\ngamma delta", EditorRectangularSelection.GetRectangularText(editor, rect, "\n"));

            Press(window, Key.Home, RawInputModifiers.Shift | RawInputModifiers.Alt, PhysicalKey.Home);
            rect = Assert.IsType<RectangleSelection>(editor.TextArea.Selection);
            Assert.True(rect.IsEmpty);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void QE002_RectangularSelection_MultilineReplaceBackspaceAndDeleteWorkInsideMainWindow()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var editor = OpenFocusedQueryEditor(window, "SELECT a1\nSELECT a2\nSELECT a3");
            editor.CaretOffset = 7; // before a1
            Update(window);

            Press(window, Key.Down, RawInputModifiers.Shift | RawInputModifiers.Alt, PhysicalKey.ArrowDown);
            Press(window, Key.Down, RawInputModifiers.Shift | RawInputModifiers.Alt, PhysicalKey.ArrowDown);
            Press(window, Key.Right, RawInputModifiers.Shift | RawInputModifiers.Alt, PhysicalKey.ArrowRight);

            // Typing replaces the selected column on every line, and subsequent typing keeps inserting on every line.
            window.KeyTextInput("b");
            Update(window);
            window.KeyTextInput("c");
            Update(window);
            Assert.Equal("SELECT bc1\nSELECT bc2\nSELECT bc3", editor.Text);

            // Backspace deletes one character on every line of the zero-width rectangular selection.
            Press(window, Key.Back, RawInputModifiers.None, PhysicalKey.Backspace);
            Assert.Equal("SELECT b1\nSELECT b2\nSELECT b3", editor.Text);

            // Delete removes one character to the right on every line.
            Press(window, Key.Delete, RawInputModifiers.None, PhysicalKey.Delete);
            Assert.Equal("SELECT b\nSELECT b\nSELECT b", editor.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void QE002_RectangularSelection_AltDragCreatesBoxSelectionAndSuppressesCompletionPopup()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var editor = OpenFocusedQueryEditor(window, "SELECT alpha\nSELECT beta\nSELECT gamma");
            editor.CompletionProvider = (_, offset) => new SqlCompletionResult(
                SqlCompletionContextKind.General, offset, 0, string.Empty,
                [new SqlCompletionItem("SELECT", "SELECT", SqlCompletionItemKind.Keyword, "keyword")], 0);
            editor.TextArea.TextView.EnsureVisualLines();
            Update(window);

            var startVisual = editor.TextArea.TextView.GetVisualPosition(new TextViewPosition(1, 8), VisualYPosition.LineMiddle)
                - editor.TextArea.TextView.ScrollOffset;
            var endVisual = editor.TextArea.TextView.GetVisualPosition(new TextViewPosition(3, 10), VisualYPosition.LineMiddle)
                - editor.TextArea.TextView.ScrollOffset;
            var startPoint = editor.TextArea.TextView.TranslatePoint(startVisual, window)!.Value;
            var endPoint = editor.TextArea.TextView.TranslatePoint(endVisual, window)!.Value;

            window.MouseDown(startPoint, MouseButton.Left, RawInputModifiers.Alt);
            window.MouseMove(endPoint, RawInputModifiers.LeftMouseButton | RawInputModifiers.Alt);
            window.MouseUp(endPoint, MouseButton.Left, RawInputModifiers.Alt);
            Update(window);

            var rect = Assert.IsType<RectangleSelection>(editor.TextArea.Selection);
            Assert.Equal(1, Math.Min(rect.StartPosition.Line, rect.EndPosition.Line));
            Assert.Equal(3, Math.Max(rect.StartPosition.Line, rect.EndPosition.Line));

            window.KeyTextInput("x");
            Update(window);
            window.KeyTextInput(".");
            Update(window);

            Assert.False(editor.CompletionPopup.IsOpen);
            Assert.Equal("SELECT x.pha\nSELECT x.ta\nSELECT x.mma", editor.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE002_RectangularSelection_CopyPreservesShapeAndPastesColumnWiseAcrossShortLinesAndEof()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var editor = OpenFocusedQueryEditor(window, "SELECT a1, b1\nSELECT a2, b2\nSELECT a3, b3");
            editor.CaretOffset = 7; // before a1
            Update(window);

            Press(window, Key.Down, RawInputModifiers.Shift | RawInputModifiers.Alt, PhysicalKey.ArrowDown);
            Press(window, Key.Down, RawInputModifiers.Shift | RawInputModifiers.Alt, PhysicalKey.ArrowDown);
            Press(window, Key.Right, RawInputModifiers.Shift | RawInputModifiers.Alt, PhysicalKey.ArrowRight);
            Press(window, Key.Right, RawInputModifiers.Shift | RawInputModifiers.Alt, PhysicalKey.ArrowRight);

            // Copy via Ctrl+C preserves rectangular shape and attaches the rectangular clipboard format.
            Press(window, Key.C, RawInputModifiers.Control, PhysicalKey.C);
            Assert.Equal("a1\na2\na3", await window.Clipboard!.TryGetTextAsync());
            using (var data = await window.Clipboard!.TryGetDataAsync())
            {
                Assert.NotNull(data);
                Assert.Contains(data.Formats, format =>
                    string.Equals(format.Identifier, RectangleSelection.RectangularSelectionDataType, StringComparison.Ordinal));
            }

            // Paste into a document with a shorter middle line and fewer lines than the copied block.
            editor.Text = "SELECT x1, y1\nSELECT";
            editor.TextArea.ClearSelection();
            editor.CaretOffset = 11; // before y1 (column 12, 0-based visual 11)
            Update(window);

            Assert.True(await EditorRectangularSelection.PasteAsync(editor));
            Update(window);
            Assert.Equal("SELECT x1, a1y1\nSELECT     a2\n           a3", editor.Text);

            // Single undo step reverts the entire rectangular paste.
            Assert.True(editor.Undo());
            Assert.Equal("SELECT x1, y1\nSELECT", editor.Text);

            // Copying a rectangular block whose first line is shorter preserves the leading blank line.
            editor.Text = "a\n123456\nabcdef";
            editor.TextArea.ClearSelection();
            editor.CaretOffset = editor.Document.GetLineByNumber(3).Offset + 2; // line 3, before 'c'
            Update(window);
            Press(window, Key.Up, RawInputModifiers.Shift | RawInputModifiers.Alt, PhysicalKey.ArrowUp);
            Press(window, Key.Up, RawInputModifiers.Shift | RawInputModifiers.Alt, PhysicalKey.ArrowUp);
            Press(window, Key.Right, RawInputModifiers.Shift | RawInputModifiers.Alt, PhysicalKey.ArrowRight);
            Press(window, Key.Right, RawInputModifiers.Shift | RawInputModifiers.Alt, PhysicalKey.ArrowRight);
            Press(window, Key.Right, RawInputModifiers.Shift | RawInputModifiers.Alt, PhysicalKey.ArrowRight);
            Press(window, Key.Right, RawInputModifiers.Shift | RawInputModifiers.Alt, PhysicalKey.ArrowRight);

            Assert.True(await EditorRectangularSelection.CopyAsync(editor));
            Assert.Equal("\n3456\ncdef", await window.Clipboard!.TryGetTextAsync());

            // A subsequent stream copy clears rectangular paste mode so Paste inserts linearly.
            editor.Text = "first\nsecond";
            editor.SelectAll();
            Update(window);
            Assert.True(await EditorRectangularSelection.CopyAsync(editor));

            editor.Text = "A1\nB2";
            editor.TextArea.ClearSelection();
            editor.CaretOffset = 1;
            Update(window);
            Assert.True(await EditorRectangularSelection.PasteAsync(editor));
            Assert.Equal("Afirst\nsecond1\nB2", editor.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE002_RectangularSelection_CutRemovesColumnAndPastesBackRectangularly()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var editor = OpenFocusedQueryEditor(window, "SELECT a1, b1\nSELECT a2, b2\nSELECT a3, b3");
            editor.CaretOffset = 7;
            Update(window);

            Press(window, Key.Down, RawInputModifiers.Shift | RawInputModifiers.Alt, PhysicalKey.ArrowDown);
            Press(window, Key.Down, RawInputModifiers.Shift | RawInputModifiers.Alt, PhysicalKey.ArrowDown);
            Press(window, Key.Right, RawInputModifiers.Shift | RawInputModifiers.Alt, PhysicalKey.ArrowRight);
            Press(window, Key.Right, RawInputModifiers.Shift | RawInputModifiers.Alt, PhysicalKey.ArrowRight);

            // Cut via Ctrl+X removes the rectangular block and preserves rectangular clipboard data.
            Press(window, Key.X, RawInputModifiers.Control, PhysicalKey.X);
            Assert.Equal("a1\na2\na3", await window.Clipboard!.TryGetTextAsync());
            Assert.Equal("SELECT , b1\nSELECT , b2\nSELECT , b3", editor.Text);

            // Paste via Ctrl+V back into the current 0-width rectangular selection restores the column.
            Press(window, Key.V, RawInputModifiers.Control, PhysicalKey.V);
            Assert.Equal("SELECT a1, b1\nSELECT a2, b2\nSELECT a3, b3", editor.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void QE002_RectangularSelection_MarginBarReportsCharactersAndAllSelectedLines()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var editor = OpenFocusedQueryEditor(window, "123456\nab\nabcdef");
            var selectionLabel = Assert.Single(window.GetVisualDescendants().OfType<TextBlock>(),
                text => text.Name == "MarginSelection");

            editor.TextArea.Selection = new RectangleSelection(editor.TextArea, new TextViewPosition(1, 3), new TextViewPosition(3, 5));
            Update(window);

            // Line 1: "34" (2 chars), Line 2: "" (0 chars, short line), Line 3: "cd" (2 chars) => 4 chars across 3 lines.
            Assert.True(selectionLabel.IsVisible);
            Assert.Equal("(4 chars, 3 lines)", selectionLabel.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE002_RectangularSelection_WorksInPlainTextAndValueViewerEditors()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            Update(window);
            window.Commands["NewFile"].Execute(null);
            Update(window);
            var dialog = Assert.Single(window.OwnedWindows.OfType<NewFileDialog>());
            dialog.TemplateList.SelectedIndex = 1; // Text File
            Update(window);
            dialog.OpenButton.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Update(window);

            var dock = FindDock(window);
            var tab = Assert.IsType<Document>(dock.ActiveDockable);
            var textEditor = Assert.IsType<SqlEditor>(tab.Content);
            textEditor.Text = "row1\nrow2\nrow3";
            textEditor.CaretOffset = 0;
            Assert.True(textEditor.TextArea.Focus());
            Update(window);

            Press(window, Key.Down, RawInputModifiers.Shift | RawInputModifiers.Alt, PhysicalKey.ArrowDown);
            Press(window, Key.Down, RawInputModifiers.Shift | RawInputModifiers.Alt, PhysicalKey.ArrowDown);
            Press(window, Key.Right, RawInputModifiers.Shift | RawInputModifiers.Alt, PhysicalKey.ArrowRight);

            Assert.True(await EditorRectangularSelection.CopyAsync(textEditor));
            Assert.Equal("r\nr\nr", await window.Clipboard!.TryGetTextAsync());

            window.KeyTextInput("R");
            Update(window);
            Assert.Equal("Row1\nRow2\nRow3", textEditor.Text);

            // Read-only ValueViewer supports rectangular selection + copy without allowing cut/paste.
            var language = ((DesktopApp)Application.Current!).Language;
            var viewerTab = new Document { Id = "viewer-1", Title = "Value.json" };
            var viewer = new ValueViewer(window, language, viewerTab, CellLinkKind.Json, """{"a":1,"b":2}""");
            var viewerDocScope = new CommandScope();
            viewerTab.SetValue(MainWindow.CommandScopeProperty, viewerDocScope);
            viewer.RegisterCommands(viewerDocScope, window.Commands.Refresh);
            viewerTab.Content = viewer;
            var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
            host.Factory!.AddDockable(dock, viewerTab);
            host.Factory.SetActiveDockable(viewerTab);
            Update(window);
            viewer.CaretOffset = 0;
            Assert.True(viewer.TextArea.Focus());
            Update(window);

            Press(window, Key.Down, RawInputModifiers.Shift | RawInputModifiers.Alt, PhysicalKey.ArrowDown);
            Press(window, Key.Right, RawInputModifiers.Shift | RawInputModifiers.Alt, PhysicalKey.ArrowRight);
            Assert.IsType<RectangleSelection>(viewer.TextArea.Selection);
            Assert.False(viewer.CanCut);
            Assert.False(viewer.CanPaste);
            Press(window, Key.C, RawInputModifiers.Control, PhysicalKey.C);
            Assert.NotEmpty(await window.Clipboard!.TryGetTextAsync() ?? string.Empty);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void CaptureRectangularSelectionScreenshots(bool dark)
    {
        var directory = Environment.GetEnvironmentVariable("TSDM_CAPTURE_Q25_SCREENSHOTS");
        if (string.IsNullOrWhiteSpace(directory))
            return;

        var app = Application.Current!;
        var previousTheme = app.RequestedThemeVariant;
        app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        var window = new MainWindow { Width = 1280, Height = 800, OpenDisconnectedNewQuery = true };
        window.Show();
        try
        {
            var editor = OpenFocusedQueryEditor(window,
                "-- Column selection and multiline edit (Shift+Alt+Arrows / Alt+Drag)\n" +
                "SELECT\n" +
                "    c.CustomerId   AS Id,\n" +
                "    c.CustomerName AS Name,\n" +
                "    c.CustomerCity AS City,\n" +
                "    c.CustomerTier AS Tier\n" +
                "FROM dbo.Customers AS c\n" +
                "ORDER BY c.CustomerId;");

            editor.CaretOffset = editor.Document.GetLineByNumber(3).Offset + 4; // before c.CustomerId
            Update(window);

            Press(window, Key.Down, RawInputModifiers.Shift | RawInputModifiers.Alt, PhysicalKey.ArrowDown);
            Press(window, Key.Down, RawInputModifiers.Shift | RawInputModifiers.Alt, PhysicalKey.ArrowDown);
            Press(window, Key.Down, RawInputModifiers.Shift | RawInputModifiers.Alt, PhysicalKey.ArrowDown);
            for (var i = 0; i < 10; i++)
                Press(window, Key.Right, RawInputModifiers.Shift | RawInputModifiers.Alt, PhysicalKey.ArrowRight);

            Directory.CreateDirectory(directory);
            using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
            bitmap.Render(window);
            bitmap.Save(Path.Combine(directory, $"Q-25-{(dark ? "dark" : "light")}.png"),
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
        window.Commands["NewQuery"].Execute(null);
        Update(window);
        var editor = Assert.Single(window.GetVisualDescendants().OfType<SqlEditor>());
        editor.Text = text;
        Assert.True(editor.TextArea.Focus());
        Update(window);
        return editor;
    }

    private static DocumentDock FindDock(MainWindow window)
    {
        var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
        return Assert.IsType<DocumentDock>(host.Factory!.FindDockable(host.Layout!, item => item.Id == "documents"));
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
