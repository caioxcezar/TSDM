using System.Diagnostics;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Input.TextInput;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit;
using AvaloniaEdit.Highlighting;
using AvaloniaEdit.Rendering;
using Tsdm.App;
using Xunit;

namespace Tsdm.UiTests;

public class SqlEditorTests(ITestOutputHelper output)
{
    [AvaloniaFact]
    public void F12_NewQueryShowsDisconnectedEditorWithThemeAwareHighlighting()
    {
        var window = new MainWindow { RequestedThemeVariant = ThemeVariant.Light };
        window.Show();
        try
        {
            window.KeyPress(Key.N, RawInputModifiers.Control, PhysicalKey.N, "n");
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var editor = Assert.Single(window.GetVisualDescendants().OfType<SqlEditor>());
            Assert.Equal("SQL editor", AutomationProperties.GetName(editor));
            Assert.True(editor.TextArea.IsFocused);
            editor.Text = "SELECT name FROM sys.objects WHERE name = N'x''y' -- c\n"
                + "/* outside /* inside\n */ still outside */ SELECT GETDATE(), @@ROWCOUNT, sp_help\n"
                + "  go\nSELECT [x]]FROM], \"x\"\"WHERE\", @SELECT, go";
            using var light = new DocumentHighlighter(editor.Document, editor.SyntaxHighlighting);
            Assert.Collection(light.HighlightLine(1).Sections,
                section => AssertSection(editor, section, "SELECT", "Keyword"),
                section => AssertSection(editor, section, "FROM", "Keyword"),
                section => AssertSection(editor, section, "sys.objects", "SystemObject"),
                section => AssertSection(editor, section, "WHERE", "Keyword"),
                section => AssertSection(editor, section, "=", "Operator"),
                section => AssertSection(editor, section, "N'x''y'", "String"),
                section => AssertSection(editor, section, "-- c", "Comment"));
            var tail = light.HighlightLine(3).Sections;
            Assert.Contains(tail, section => section.Color.Name == "Comment" &&
                editor.Document.GetText(section.Offset, section.Length) == " */ still outside */");
            Assert.Contains(tail, section => section.Color.Name == "Function" &&
                editor.Document.GetText(section.Offset, section.Length) == "GETDATE");
            Assert.Contains(tail, section => section.Color.Name == "StoredProcedure" &&
                editor.Document.GetText(section.Offset, section.Length) == "sp_help");
            AssertSection(editor, Assert.Single(light.HighlightLine(4).Sections), "go", "Keyword");
            Assert.Single(light.HighlightLine(5).Sections, section => section.Color.Name == "Keyword");

            var lightKeyword = editor.SyntaxHighlighting.GetNamedColor("Keyword").Foreground;
            window.RequestedThemeVariant = new ThemeVariant("Test dark palette", ThemeVariant.Dark);
            Assert.NotEqual(lightKeyword, editor.SyntaxHighlighting.GetNamedColor("Keyword").Foreground);
            using var dark = new DocumentHighlighter(editor.Document, editor.SyntaxHighlighting);
            dark.HighlightLine(3);
            editor.Document.Remove(editor.Text.IndexOf("/* inside", StringComparison.Ordinal), 2);
            var remainingComment = Assert.Single(dark.HighlightLine(3).Sections,
                section => section.Color.Name == "Comment");
            AssertSection(editor, remainingComment, " */", "Comment");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void F12_ClickPlacesCaretOnWrappedAndScrolledText()
    {
        var editor = CreateEditor();
        editor.WordWrap = true;
        editor.Text = string.Concat(Enumerable.Repeat("SELECT tabbed_name,\t another_name FROM sys.objects;\n", 80));
        var window = new Window { Content = editor, Width = 250, Height = 190 };
        window.Show();
        try
        {
            var view = editor.TextArea.TextView;
            var line = editor.Document.GetLineByNumber(50);
            editor.ScrollTo(line.LineNumber, line.Length);
            window.UpdateLayout();
            view.EnsureVisualLines();
            Assert.True(view.ScrollOffset.Y > 0);
            Assert.True(view.GetVisualLine(line.LineNumber).TextLines.Count > 1);

            var target = new TextViewPosition(line.LineNumber, line.Length - 2);
            var point = view.GetVisualPosition(target, VisualYPosition.LineMiddle) - view.ScrollOffset;
            var click = view.TranslatePoint(point + new Vector(0.1, 0), window)!.Value;
            window.MouseDown(click, MouseButton.Left);
            window.MouseUp(click, MouseButton.Left);
            Assert.Equal(editor.Document.GetOffset(target.Location), editor.CaretOffset);
        }
        finally { window.Close(); }
    }

    // Shared CI runners are noisy, so CI allows 24 ms; local runs keep the 16 ms ADR-0001 budget.
    // CI runs this test in its own step so parallel suites and SQL work don't skew the timing (F-26).
    private static readonly double LayoutBudgetMs =
        string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase) ? 24 : 16;

    [AvaloniaTheory]
    [InlineData(10_000)]
    [InlineData(100_000)]
    public void F12_LargeDocumentEditsStayWithinLayoutBudget(int lineCount)
    {
        var editor = CreateEditor();
        editor.Text = string.Concat(Enumerable.Repeat("SELECT 1;\n", lineCount));
        var window = new Window { Content = editor, Width = 960, Height = 640 };
        window.Show();
        try
        {
            var view = editor.TextArea.TextView;
            for (var i = 0; i < 10; i++)
                EditAndLayout();

            var samples = new double[50];
            for (var i = 0; i < samples.Length; i++)
            {
                var start = Stopwatch.GetTimestamp();
                EditAndLayout();
                samples[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            }

            Array.Sort(samples);
            var p95 = samples[47];
            output.WriteLine(FormattableString.Invariant($"{lineCount:N0} lines, edit-to-layout p95 {p95:F3} ms"));
            Assert.True(view.VisualLinesValid);
            Assert.Equal(lineCount + 1, editor.Document.LineCount);
            Assert.InRange(p95, 0, LayoutBudgetMs);

            void EditAndLayout()
            {
                editor.Document.Insert(0, "a");
                view.EnsureVisualLines();
                window.UpdateLayout();
            }
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void F20_ImeCommitInsertsComposedTextOnceAtCaretAsOneUndoStep()
    {
        var (window, editor) = ShowFocusedEditor("SELECT  FROM t");
        try
        {
            editor.CaretOffset = "SELECT ".Length;
            var client = RequestInputMethodClient(editor);

            client.SetPreeditText("かな");
            Assert.Equal("SELECT  FROM t", editor.Text);

            client.SetPreeditText(null);
            window.KeyTextInput("かな");
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("SELECT かな FROM t", editor.Text);
            Assert.Equal("SELECT かな".Length, editor.CaretOffset);

            editor.Undo();
            Assert.Equal("SELECT  FROM t", editor.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void F20_CancelledImeCompositionLeavesDocumentAndCaretUnchanged()
    {
        var (window, editor) = ShowFocusedEditor("SELECT かな");
        try
        {
            editor.CaretOffset = editor.Text.Length;
            var client = RequestInputMethodClient(editor);

            client.SetPreeditText("かな");
            client.SetPreeditText(null);
            Dispatcher.UIThread.RunJobs();

            Assert.Equal("SELECT かな", editor.Text);
            Assert.Equal("SELECT かな".Length, editor.CaretOffset);
            Assert.False(editor.CanUndo);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void F20_DeadKeyResultsCommitAsComposedCharacters()
    {
        var (window, editor) = ShowFocusedEditor(string.Empty);
        try
        {
            foreach (var text in new[] { "á", " ", "ã" })
                window.KeyTextInput(text);
            Dispatcher.UIThread.RunJobs();

            Assert.Equal("á ã", editor.Text);
        }
        finally { window.Close(); }
    }

    // Inline preedit at the caret is a known F-20 limitation of the pinned AvaloniaEdit
    // (upstream AvaloniaUI/AvaloniaEdit#592). When this fails, adopt the new capability under Q-44.
    [AvaloniaFact]
    public void F20_PinnedEditorReportsNoInlinePreedit()
    {
        var (window, editor) = ShowFocusedEditor(string.Empty);
        try { Assert.False(RequestInputMethodClient(editor).SupportsPreedit); }
        finally { window.Close(); }
    }

    private static (Window Window, SqlEditor Editor) ShowFocusedEditor(string text)
    {
        var editor = CreateEditor();
        editor.Text = text;
        var window = new Window { Content = editor, Width = 400, Height = 200 };
        window.Show();
        editor.TextArea.Focus();
        Dispatcher.UIThread.RunJobs();
        Assert.True(editor.TextArea.IsFocused);
        return (window, editor);
    }

    private static TextInputMethodClient RequestInputMethodClient(SqlEditor editor)
    {
        var args = new TextInputMethodClientRequestedEventArgs
        {
            RoutedEvent = InputElement.TextInputMethodClientRequestedEvent,
        };
        editor.TextArea.RaiseEvent(args);
        return Assert.IsAssignableFrom<TextInputMethodClient>(args.Client);
    }

    private static SqlEditor CreateEditor() => new(((DesktopApp)Application.Current!).Language);

    private static void AssertSection(SqlEditor editor, HighlightedSection section, string text, string category)
    {
        Assert.Equal(text, editor.Document.GetText(section.Offset, section.Length));
        Assert.Equal(category, section.Color.Name);
    }
}
