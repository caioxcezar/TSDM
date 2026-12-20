using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

/// <summary>P2-007 snippet engine: picker, placeholders and undo (P-21, #64).</summary>
public partial class SnippetTests
{
    [AvaloniaFact]
    public void P2007_1_CtrlKCtrlXShowsFoldersAndTableCreateTableInsertsHighlightedPlaceholders()
    {
        var window = CreateWindow();
        try
        {
            var editor = OpenQueryEditor(window, "");

            SendChord(window, Key.K, Key.X);

            var picker = Assert.IsType<CodeSnippetPicker>(editor.SnippetPicker);
            Assert.True(editor.SnippetPopup.IsOpen);
            // The popup is hosted in the editor pane, so it is part of the visual tree and renders.
            Assert.True(editor.SnippetPopup.ListBox.IsEffectivelyVisible);
            Assert.True(editor.SnippetPopup.ListBox.Bounds.Height > 0);
            // Surround With holds no expansion snippet, so Insert Snippet hides it.
            Assert.Equal([.. CodeSnippetLibrary.ShippedFolderNames.Where(name => name != CodeSnippetLibrary.SurroundWithFolder),
                    CodeSnippetLibrary.MyCodeSnippets],
                picker.Items.Select(item => item.Label));
            Assert.Equal(picker.Items.Count, editor.SnippetPopup.ListBox.ItemCount);

            window.KeyTextInput("Table");
            Press(window, Key.Enter);
            Assert.Equal("Table > ", editor.SnippetPopup.BreadcrumbText);
            Assert.Contains("Create Table", picker.Items.Select(item => item.Label));

            window.KeyTextInput("Create");
            Assert.Equal("Create", editor.SnippetPopup.FilterText);
            Press(window, Key.Enter);

            Assert.False(editor.SnippetPopup.IsOpen);
            Assert.StartsWith("CREATE TABLE dbo.TableName\n(\n\tColumn1 int NOT NULL,", editor.Text, StringComparison.Ordinal);
            Assert.Contains("CONSTRAINT PK_TableName PRIMARY KEY (Column1)", editor.Text, StringComparison.Ordinal);
            Assert.True(editor.IsSnippetPlaceholderModeActive);
            Assert.Equal(["dbo", "TableName", "Column1", "int", "Column2", "nvarchar(50)"],
                editor.SnippetPlaceholderSegments.Select(segment => editor.Document.GetText(segment)));
            Assert.Equal("dbo", editor.SelectedText);
            Assert.Contains(editor.TextArea.TextView.BackgroundRenderers,
                renderer => renderer.GetType().Namespace == "AvaloniaEdit.Snippets");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void P2007_2_TabMovesBetweenPlaceholdersAndTypingReplacesLinkedOccurrences()
    {
        var window = CreateWindow();
        try
        {
            var editor = OpenQueryEditor(window, "");
            InsertCreateTable(window, editor);

            Press(window, Key.Tab);
            Assert.Equal("TableName", editor.SelectedText);
            window.KeyTextInput("Orders");
            Flush(window);
            Assert.StartsWith("CREATE TABLE dbo.Orders\n", editor.Text, StringComparison.Ordinal);
            Assert.Contains("CONSTRAINT PK_Orders PRIMARY KEY", editor.Text, StringComparison.Ordinal);

            Press(window, Key.Tab, RawInputModifiers.Shift);
            Assert.Equal("dbo", editor.SelectedText);

            Press(window, Key.Tab);
            Press(window, Key.Tab);
            Assert.Equal("Column1", editor.SelectedText);
            window.KeyTextInput("Id");
            Flush(window);
            Assert.Contains("\tId int NOT NULL,", editor.Text, StringComparison.Ordinal);
            Assert.Contains("PRIMARY KEY (Id)", editor.Text, StringComparison.Ordinal);

            // Tab past the last field wraps to the first.
            for (var step = 0; step < 3; step++)
                Press(window, Key.Tab);
            Assert.Equal("nvarchar(50)", editor.SelectedText);
            Press(window, Key.Tab);
            Assert.Equal("dbo", editor.SelectedText);

            // Enter ends placeholder mode and puts the caret at $end$.
            Press(window, Key.Enter);
            Assert.False(editor.IsSnippetPlaceholderModeActive);
            Assert.True(editor.TextArea.Selection.IsEmpty);
            Assert.Equal(editor.Text.IndexOf(");", StringComparison.Ordinal) + 2, editor.CaretOffset);
            Assert.EndsWith(");\n", editor.Text, StringComparison.Ordinal);

            // With placeholder mode over, Tab inserts indentation again.
            var length = editor.Text.Length;
            Press(window, Key.Tab);
            Assert.True(editor.Text.Length > length);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void P2007_2_EscEndsPlaceholderModeAndKeepsTheText()
    {
        var window = CreateWindow();
        try
        {
            var editor = OpenQueryEditor(window, "");
            InsertCreateTable(window, editor);

            Press(window, Key.Escape);

            Assert.False(editor.IsSnippetPlaceholderModeActive);
            Assert.StartsWith("CREATE TABLE dbo.TableName", editor.Text, StringComparison.Ordinal);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void P2007_6_InsertionIsUndoneByASingleCtrlZ()
    {
        var window = CreateWindow();
        try
        {
            const string original = "SELECT 1;\n";
            var editor = OpenQueryEditor(window, original);
            editor.Document.UndoStack.ClearAll();
            editor.CaretOffset = original.Length;
            Flush(window);

            InsertCreateTable(window, editor);
            Assert.StartsWith(original + "CREATE TABLE", editor.Text, StringComparison.Ordinal);

            Press(window, Key.Escape);
            Press(window, Key.Z, RawInputModifiers.Control);

            Assert.Equal(original, editor.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void P2007_7_1_ContinuationLinesAreIndentedToTheCaretColumn()
    {
        var window = CreateWindow();
        try
        {
            var editor = OpenQueryEditor(window, "  x ");
            editor.CaretOffset = 4;
            Flush(window);

            InsertCreateTable(window, editor);

            Assert.StartsWith("  x CREATE TABLE dbo.TableName\n    (\n    \tColumn1", editor.Text, StringComparison.Ordinal);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void P2007_5_PickerBackspaceGoesUpAndEscCancels()
    {
        var window = CreateWindow();
        try
        {
            var editor = OpenQueryEditor(window, "SELECT 1;");
            editor.CaretOffset = 9;
            SendChord(window, Key.K, Key.X);

            window.KeyTextInput("Vi");
            Press(window, Key.Enter);
            Assert.Equal("View > ", editor.SnippetPopup.BreadcrumbText);
            Press(window, Key.Back);
            Assert.Equal("", editor.SnippetPopup.BreadcrumbText);
            Assert.True(editor.SnippetPopup.IsOpen);

            Press(window, Key.Escape);

            Assert.False(editor.SnippetPopup.IsOpen);
            Assert.Equal("SELECT 1;", editor.Text);
            Assert.Equal(9, editor.CaretOffset);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void CapturePickerAndPlaceholders(bool dark)
    {
        // Requires TSDM_USE_SKIA=1 so the headless renderer produces pixels.
        var directory = Environment.GetEnvironmentVariable("TSDM_CAPTURE_P21_SCREENSHOTS");
        if (string.IsNullOrWhiteSpace(directory))
            return;
        var app = Assert.IsType<DesktopApp>(Application.Current);
        var original = app.SelectedTheme;
        app.SelectTheme(dark ? ThemeVariant.Dark : ThemeVariant.Default);
        var window = new MainWindow { Width = 1280, Height = 800, OpenDisconnectedNewQuery = true };
        window.Show();
        try
        {
            var editor = OpenQueryEditor(window, "-- Orders schema\n");
            editor.CaretOffset = editor.Text.Length;
            Flush(window);
            var theme = dark ? "dark" : "light";
            Directory.CreateDirectory(directory);

            SendChord(window, Key.K, Key.X);
            window.KeyTextInput("Table");
            Press(window, Key.Enter);
            Save(window, Path.Combine(directory, $"P-21-picker-{theme}.png"));

            window.KeyTextInput("Create");
            Press(window, Key.Enter);
            Press(window, Key.Tab);
            window.KeyTextInput("Orders");
            Flush(window);
            Save(window, Path.Combine(directory, $"P-21-placeholders-{theme}.png"));
        }
        finally
        {
            window.Close();
            app.SelectTheme(original);
        }
    }

    private static void Save(TopLevel root, string path)
    {
        using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(root.ClientSize, 1), new Vector(96, 96));
        bitmap.Render(root);
        bitmap.Save(path, new PngBitmapEncoderOptions());
    }

    private static void InsertCreateTable(MainWindow window, SqlEditor editor)
    {
        SendChord(window, Key.K, Key.X);
        window.KeyTextInput("Table");
        Press(window, Key.Enter);
        window.KeyTextInput("Create");
        Press(window, Key.Enter);
        Assert.True(editor.IsSnippetPlaceholderModeActive);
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
        editor.SnippetLibraryProvider = () => CodeSnippetLibrary.Load(userRoot: null);
        editor.Text = text;
        editor.TextArea.Focus();
        Flush(window);
        return editor;
    }

    private static void SendChord(MainWindow window, Key first, Key second)
    {
        window.KeyPress(first, RawInputModifiers.Control, PhysicalKey.None, null);
        window.KeyRelease(first, RawInputModifiers.Control, PhysicalKey.None, null);
        Flush(window);
        window.KeyPress(second, RawInputModifiers.Control, PhysicalKey.None, null);
        window.KeyRelease(second, RawInputModifiers.Control, PhysicalKey.None, null);
        Flush(window);
    }

    private static void Press(MainWindow window, Key key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.KeyPress(key, modifiers, PhysicalKey.None, null);
        window.KeyRelease(key, modifiers, PhysicalKey.None, null);
        Flush(window);
    }

    private static void Flush(MainWindow window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }
}
