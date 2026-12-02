using System.Diagnostics;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Input.TextInput;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Highlighting;
using AvaloniaEdit.Rendering;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

public class SqlEditorTests(ITestOutputHelper output)
{
    [AvaloniaFact]
    public void QE002_5_CommentAndUncommentThreeSelectedLinesAreSingleUndoSteps()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            window.Commands["NewQuery"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var editor = Assert.Single(window.GetVisualDescendants().OfType<SqlEditor>());
            Assert.True(editor.TextArea.IsFocused);

            const string original = "SELECT 1\nFROM dbo.Orders\nWHERE id = 1\nORDER BY id";
            editor.Text = original;
            // Select lines 1-3 ending at column 0 of line 4: line 4 must not be touched.
            var line4Offset = editor.Document.GetLineByNumber(4).Offset;
            editor.Select(0, line4Offset);
            Dispatcher.UIThread.RunJobs();

            window.Commands["CommentSelection"].Execute(null);
            const string commented = "--SELECT 1\n--FROM dbo.Orders\n--WHERE id = 1\nORDER BY id";
            Assert.Equal(commented, editor.Text);

            // Commenting all three lines is a single undo step.
            Assert.True(editor.Undo());
            Assert.Equal(original, editor.Text);
            Assert.True(editor.Redo());
            Assert.Equal(commented, editor.Text);

            // Uncommenting removes the prefix from all three lines in one undo step.
            window.Commands["UncommentSelection"].Execute(null);
            Assert.Equal(original, editor.Text);
            Assert.True(editor.Undo());
            Assert.Equal(commented, editor.Text);

            // An editing command breaks any preceding typing undo burst.
            editor.Text = string.Empty;
            editor.Document.UndoStack.ClearAll();
            foreach (var ch in "SELECT")
                window.KeyTextInput(ch.ToString());
            Dispatcher.UIThread.RunJobs();
            window.Commands["CommentSelection"].Execute(null);
            Assert.Equal("--SELECT", editor.Text);
            Assert.True(editor.Undo());
            Assert.Equal("SELECT", editor.Text);
            Assert.True(editor.Undo());
            Assert.Equal(string.Empty, editor.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void QE002_5_CommentWithoutSelectionAffectsCaretLineAndUncommentIgnoresBlockComments()
    {
        var (window, editor) = ShowFocusedEditor("    SELECT 1\n/* block */ SELECT 2");
        try
        {
            editor.CaretOffset = 6;
            editor.CommentSelection();
            Assert.Equal("    --SELECT 1\n/* block */ SELECT 2", editor.Text);

            editor.SelectAll();
            editor.UncommentSelection();
            Assert.Equal("    SELECT 1\n/* block */ SELECT 2", editor.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void QE002_6_IncreaseAndDecreaseIndentShiftSelectedLinesViaCommandsAndTabKeys()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            window.Commands["NewQuery"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var editor = Assert.Single(window.GetVisualDescendants().OfType<SqlEditor>());

            const string original = "SELECT 1\nFROM dbo.T\nWHERE x = 1\nORDER BY x";
            editor.Text = original;
            editor.Select(0, editor.Document.GetLineByNumber(4).Offset);
            Dispatcher.UIThread.RunJobs();

            // Default Keep tabs (4/4): IncreaseIndent command adds one tab to lines 1-3.
            window.Commands["IncreaseIndent"].Execute(null);
            Assert.Equal("\tSELECT 1\n\tFROM dbo.T\n\tWHERE x = 1\nORDER BY x", editor.Text);

            // Multi-line Tab adds another tab; single undo step reverts all 3 lines at once.
            window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, "\t");
            Assert.Equal("\t\tSELECT 1\n\t\tFROM dbo.T\n\t\tWHERE x = 1\nORDER BY x", editor.Text);
            Assert.True(editor.Undo());
            Assert.Equal("\tSELECT 1\n\tFROM dbo.T\n\tWHERE x = 1\nORDER BY x", editor.Text);

            // Shift+Tab removes one indent unit across the selected lines.
            window.KeyPress(Key.Tab, RawInputModifiers.Shift, PhysicalKey.Tab, null);
            Assert.Equal(original, editor.Text);

            // InsertSpaces with custom IndentSize = 2 shifts by 2 spaces.
            editor.ApplyOptions(editor.EditorOptions with { InsertSpaces = true, IndentSize = 2, TabSize = 4 });
            editor.Select(0, editor.Document.GetLineByNumber(3).EndOffset);
            window.Commands["IncreaseIndent"].Execute(null);
            Assert.Equal("  SELECT 1\n  FROM dbo.T\n  WHERE x = 1\nORDER BY x", editor.Text);
            window.Commands["DecreaseIndent"].Execute(null);
            Assert.Equal(original, editor.Text);

            // Tab with no selection inserts spaces/tab according to options.
            editor.ApplyOptions(EditorOptions.Default);
            editor.Text = "SELECT";
            editor.CaretOffset = 0;
            window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, "\t");
            Assert.Equal("\tSELECT", editor.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void QE002_UppercaseAndLowercaseTransformSelectionViaCommandsAndShortcuts()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            window.Commands["NewQuery"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var editor = Assert.Single(window.GetVisualDescendants().OfType<SqlEditor>());

            editor.Text = "select name\nfrom dbo.Orders";
            editor.Select(0, 16);
            Dispatcher.UIThread.RunJobs();

            window.KeyPress(Key.U, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.U, null);
            Assert.Equal("SELECT NAME\nFROM dbo.Orders", editor.Text);
            Assert.Equal("SELECT NAME\nFROM", editor.SelectedText);

            window.KeyPress(Key.L, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.L, null);
            Assert.Equal("select name\nfrom dbo.Orders", editor.Text);
            Assert.Equal("select name\nfrom", editor.SelectedText);

            // Undo reverts the lowercase transform in one step.
            Assert.True(editor.Undo());
            Assert.Equal("SELECT NAME\nFROM dbo.Orders", editor.Text);

            // With no selection, case commands are no-ops and push no undo entry.
            editor.TextArea.ClearSelection();
            editor.CaretOffset = 0;
            window.Commands["Lowercase"].Execute(null);
            Assert.Equal("SELECT NAME\nFROM dbo.Orders", editor.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void QE002_AdvancedEditingCommandsEnableOnlyWhenEditorHasFocus()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            string[] names =
            [
                "CommentSelection", "UncommentSelection",
                "IncreaseIndent", "DecreaseIndent",
                "Uppercase", "Lowercase"
            ];
            foreach (var name in names)
                Assert.False(window.Commands[name].CanExecute(null), name);

            window.Commands["NewQuery"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var editor = Assert.Single(window.GetVisualDescendants().OfType<SqlEditor>());
            Assert.True(editor.TextArea.IsFocused);
            foreach (var name in names)
                Assert.True(window.Commands[name].CanExecute(null), name);

            var view = Assert.IsType<QueryDocumentView>(editor.FindAncestorOfType<QueryDocumentView>());
            view.ResultsVisible = true;
            view.ResultsPane.ShowTabs(new ResultTabLayout(ResultTab.Messages, ResultTab.Messages));
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            view.Output.TextArea.Focus();
            Dispatcher.UIThread.RunJobs();
            foreach (var name in names)
                Assert.False(window.Commands[name].CanExecute(null), name);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void QE002_8_EndConversationIsSkippedWhenHighlightingAndJumping()
    {
        const string text = "BEGIN\n    END CONVERSATION @handle;\nEND";
        var statementEnd = text.IndexOf("END", StringComparison.Ordinal);
        var blockEnd = text.LastIndexOf("END", StringComparison.Ordinal);
        var (window, editor) = ShowFocusedEditor(text[..^1]);
        try
        {
            editor.CaretOffset = editor.Document.TextLength;
            window.KeyTextInput("D");
            var pair = Assert.IsType<SqlDelimiterPair>(editor.HighlightedDelimiters);
            Assert.Equal((0, blockEnd), (pair.Opening.Start, pair.Closing.Start));

            editor.CaretOffset = 0;
            Jump();
            Assert.Equal(blockEnd, editor.CaretOffset);
            Jump();
            Assert.Equal(0, editor.CaretOffset);

            editor.CaretOffset = statementEnd;
            Jump();
            Assert.Equal(statementEnd, editor.CaretOffset);

            void Jump() => window.KeyPress(Key.OemCloseBrackets, RawInputModifiers.Control,
                PhysicalKey.BracketRight, "]");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void QE002_8_TypingAdjacentOpeningParenthesis_HighlightsCompletedOuterPair()
    {
        var (window, editor) = ShowFocusedEditor("SELECT (1))");
        try
        {
            editor.CaretOffset = 7;
            window.KeyTextInput("(");
            Assert.Equal("SELECT ((1))", editor.Text);
            Assert.Equal(8, editor.CaretOffset);
            var pair = Assert.IsType<SqlDelimiterPair>(editor.HighlightedDelimiters);
            Assert.Equal((7, 11), (pair.Opening.Start, pair.Closing.Start));

            window.KeyPress(Key.OemCloseBrackets, RawInputModifiers.Control, PhysicalKey.BracketRight, "]");
            Assert.Equal(10, editor.CaretOffset);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void QE002_8_TypingUnmatchedParenthesis_DoesNotHighlightAdjacentPair()
    {
        var (window, editor) = ShowFocusedEditor("SELECT (1)");
        try
        {
            editor.CaretOffset = editor.Document.TextLength;
            window.KeyTextInput("(");
            Assert.Equal("SELECT (1)(", editor.Text);
            Assert.Null(editor.HighlightedDelimiters);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData("BEGIN\nSELECT 1;\nEN", "D", 18, 16)]
    [InlineData("BEIN\nSELECT 1;\nEND", "G", 2, 16)]
    public void QE002_8_TypingCompletesPair_CaretMoveClears_CtrlBracketJumpsBothWays(
        string text, string typed, int insertion, int closing)
    {
        var (window, editor) = ShowFocusedEditor(text);
        try
        {
            editor.CaretOffset = insertion;
            window.KeyTextInput(typed);
            var pair = Assert.IsType<SqlDelimiterPair>(editor.HighlightedDelimiters);
            Assert.Equal("BEGIN", editor.Document.GetText(pair.Opening.Start, pair.Opening.Length));
            Assert.Equal("END", editor.Document.GetText(pair.Closing.Start, pair.Closing.Length));

            editor.CaretOffset = 1;
            Assert.Null(editor.HighlightedDelimiters);
            Jump();
            Assert.Equal(closing, editor.CaretOffset);
            Jump();
            Assert.Equal(0, editor.CaretOffset);

            void Jump() => window.KeyPress(Key.OemCloseBrackets, RawInputModifiers.Control,
                PhysicalKey.BracketRight, "]");
        }
        finally { window.Close(); }
    }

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
            var highlighter = Assert.IsAssignableFrom<IHighlighter>(editor.TextArea.TextView.GetService(typeof(IHighlighter)));
            Assert.Collection(highlighter.HighlightLine(1).Sections,
                section => AssertSection(editor, section, "SELECT", "Keyword"),
                section => AssertSection(editor, section, "FROM", "Keyword"),
                section => AssertSection(editor, section, "sys.objects", "SystemObject"),
                section => AssertSection(editor, section, "WHERE", "Keyword"),
                section => AssertSection(editor, section, "=", "Operator"),
                section => AssertSection(editor, section, "N'x''y'", "String"),
                section => AssertSection(editor, section, "-- c", "Comment"));
            var tail = highlighter.HighlightLine(3).Sections;
            Assert.Contains(tail, section => section.Color.Name == "Comment" &&
                editor.Document.GetText(section.Offset, section.Length) == " */ still outside */");
            Assert.Contains(tail, section => section.Color.Name == "Function" &&
                editor.Document.GetText(section.Offset, section.Length) == "GETDATE");
            Assert.Contains(tail, section => section.Color.Name == "StoredProcedure" &&
                editor.Document.GetText(section.Offset, section.Length) == "sp_help");
            AssertSection(editor, Assert.Single(highlighter.HighlightLine(4).Sections), "go", "Keyword");
            Assert.Single(highlighter.HighlightLine(5).Sections, section => section.Color.Name == "Keyword");

            var lightKeyword = ColorOf(highlighter.GetNamedColor("Keyword"));
            window.RequestedThemeVariant = new ThemeVariant("Test dark palette", ThemeVariant.Dark);
            Assert.NotEqual(lightKeyword, ColorOf(highlighter.GetNamedColor("Keyword")));
            highlighter.HighlightLine(3);
            editor.Document.Remove(editor.Text.IndexOf("/* inside", StringComparison.Ordinal), 2);
            var remainingComment = Assert.Single(highlighter.HighlightLine(3).Sections,
                section => section.Color.Name == "Comment");
            AssertSection(editor, remainingComment, " */", "Comment");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void QE002_1_LightThemeColorsMatchDocumentedDefaultHues()
    {
        var (window, editor) = ShowFocusedEditor("SELECT name FROM sys.objects WHERE name = 'x' -- c\n<Table_Name, sysname, t>");
        window.RequestedThemeVariant = ThemeVariant.Light;
        Dispatcher.UIThread.RunJobs();
        try
        {
            var highlighter = editor.Highlighter;
            Assert.NotNull(highlighter);
            var line1 = highlighter.HighlightLine(1).Sections;
            Assert.Collection(line1,
                s => AssertSectionWithColor(editor, s, "SELECT", "Keyword", Color.Parse("#0000FF")),
                s => AssertSectionWithColor(editor, s, "FROM", "Keyword", Color.Parse("#0000FF")),
                s => AssertSectionWithColor(editor, s, "sys.objects", "SystemObject", Color.Parse("#008000")),
                s => AssertSectionWithColor(editor, s, "WHERE", "Keyword", Color.Parse("#0000FF")),
                s => AssertSectionWithColor(editor, s, "=", "Operator", Color.Parse("#404040")),
                s => AssertSectionWithColor(editor, s, "'x'", "String", Color.Parse("#FF0000")),
                s => AssertSectionWithColor(editor, s, "-- c", "Comment", Color.Parse("#006400")));

            var template = Assert.Single(highlighter.HighlightLine(2).Sections);
            AssertSectionWithColor(editor, template, "<Table_Name, sysname, t>", "TemplateParameter", Color.Parse("#008080"));
            Assert.Equal(Color.Parse("#008080"), Assert.IsAssignableFrom<ISolidColorBrush>(editor.LineNumbersForeground).Color);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void QE002_2_GetDateIsMagentaAndSpHelpIsMaroon()
    {
        var (window, editor) = ShowFocusedEditor("SELECT GETDATE(); EXEC sp_help;");
        window.RequestedThemeVariant = ThemeVariant.Light;
        Dispatcher.UIThread.RunJobs();
        try
        {
            var highlighter = editor.Highlighter;
            Assert.NotNull(highlighter);
            var sections = highlighter.HighlightLine(1).Sections;
            AssertSectionWithColor(editor, Assert.Single(sections, s => s.Color.Name == "Function"),
                "GETDATE", "Function", Color.Parse("#FF00FF"));
            AssertSectionWithColor(editor, Assert.Single(sections, s => s.Color.Name == "StoredProcedure"),
                "sp_help", "StoredProcedure", Color.Parse("#800000"));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void QE002_3_NestedBlockCommentsAreColoredAsOneComment()
    {
        var (window, editor) = ShowFocusedEditor("/* a /* b */ c */");
        window.RequestedThemeVariant = ThemeVariant.Light;
        Dispatcher.UIThread.RunJobs();
        try
        {
            var highlighter = editor.Highlighter;
            Assert.NotNull(highlighter);
            var section = Assert.Single(highlighter.HighlightLine(1).Sections);
            AssertSectionWithColor(editor, section, "/* a /* b */ c */", "Comment", Color.Parse("#006400"));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void QE002_4_DisconnectedEditorColorsAndConnectedEngineVersionSelectsVocabulary()
    {
        var window = new MainWindow { RequestedThemeVariant = ThemeVariant.Light };
        window.Show();
        try
        {
            window.Commands["NewQuery"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var editor = Assert.Single(window.GetVisualDescendants().OfType<SqlEditor>());
            editor.Text = "SELECT REGEXP_LIKE(name, '^a'), VECTOR_DISTANCE('cosine', a, b) FROM sys.objects";
            var highlighter = editor.Highlighter;
            Assert.NotNull(highlighter);

            // Disconnected editor defaults to the latest vocabulary (SQL Server 2025 / v17).
            Assert.Equal(SqlVocabulary.Latest.EngineMajorVersion, highlighter.Vocabulary.EngineMajorVersion);
            var latestSections = highlighter.HighlightLine(1).Sections;
            Assert.Contains(latestSections, s => s.Color.Name == "Function" &&
                editor.Document.GetText(s.Offset, s.Length) == "REGEXP_LIKE");
            Assert.Contains(latestSections, s => s.Color.Name == "Function" &&
                editor.Document.GetText(s.Offset, s.Length) == "VECTOR_DISTANCE");

            // Switching to SQL Server 2017 (v14) drops v17 functions while keeping standard SQL colored.
            editor.EngineMajorVersion = 14;
            var v14Sections = highlighter.HighlightLine(1).Sections;
            Assert.DoesNotContain(v14Sections, s => s.Color.Name == "Function" &&
                editor.Document.GetText(s.Offset, s.Length) == "REGEXP_LIKE");
            Assert.Contains(v14Sections, s => s.Color.Name == "Keyword" &&
                editor.Document.GetText(s.Offset, s.Length) == "SELECT");
            Assert.Contains(v14Sections, s => s.Color.Name == "SystemObject" &&
                editor.Document.GetText(s.Offset, s.Length) == "sys.objects");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void QE002_14_ChangingKeywordColorInOptionsRecolorsOpenEditorsImmediately()
    {
        var temp = Directory.CreateTempSubdirectory();
        var paths = new AppPaths(temp.FullName, temp.FullName, temp.FullName, temp.FullName);
        var settings = new SettingsStore(paths, _ => { });
        var window = new MainWindow(settings: settings) { RequestedThemeVariant = ThemeVariant.Light };
        window.Show();
        try
        {
            window.Commands["NewQuery"].Execute(null);
            window.Commands["NewQuery"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            var host = Assert.Single(window.GetVisualDescendants().OfType<Dock.Avalonia.Controls.DockControl>());
            var dock = Assert.IsType<Dock.Model.Avalonia.Controls.DocumentDock>(
                host.Factory!.FindDockable(host.Layout!, item => item.Id == "documents"));
            var tabs = dock.VisibleDockables!.OfType<Dock.Model.Avalonia.Controls.Document>().ToArray();
            Assert.Equal(2, tabs.Length);
            var activeEditor = Assert.IsType<QueryDocumentView>(tabs[0].Content).Editor;
            var inactiveEditor = Assert.IsType<QueryDocumentView>(tabs[1].Content).Editor;
            activeEditor.Text = "SELECT 1";
            inactiveEditor.Text = "SELECT 2";

            var activeHighlighter = activeEditor.Highlighter;
            Assert.NotNull(activeHighlighter);
            var notified = 0;
            activeHighlighter.HighlightingStateChanged += (_, _) => notified++;

            Assert.Equal(Color.Parse("#0000FF"), ColorOf(activeHighlighter.HighlightLine(1).Sections[0].Color));

            // Simulate changing Keyword color in Options ▸ Environment ▸ Fonts and Colors.
            var custom = Color.Parse("#800080");
            settings.Set(SettingsStore.EditorColors("Light"), new Dictionary<string, SyntaxColorOverride>
            {
                ["Keyword"] = new("#800080", Bold: true)
            });

            Assert.True(notified > 0);
            var updated = activeHighlighter.HighlightLine(1).Sections[0].Color;
            Assert.Equal(custom, ColorOf(updated));
            Assert.Equal(FontWeight.Bold, updated.FontWeight);

            // Activating the other open tab shows the updated keyword color there too.
            host.Factory.SetActiveDockable(tabs[1]);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var inactiveHighlighter = inactiveEditor.Highlighter;
            Assert.NotNull(inactiveHighlighter);
            Assert.Equal(custom, ColorOf(inactiveHighlighter.HighlightLine(1).Sections[0].Color));

            // Resetting to defaults restores the Light theme keyword hue immediately.
            settings.Set(SettingsStore.EditorColors("Light"), []);
            var restored = inactiveHighlighter.HighlightLine(1).Sections[0].Color;
            Assert.Equal(Color.Parse("#0000FF"), ColorOf(restored));
            Assert.Null(restored.FontWeight);
        }
        finally
        {
            window.Close();
            Directory.Delete(temp.FullName, recursive: true);
        }
    }

    [AvaloniaFact]
    public void QE002_DarkThemeSyntaxColorsMeetMinimumContrastRatio()
    {
        var (window, editor) = ShowFocusedEditor("SELECT 1");
        window.RequestedThemeVariant = ThemeVariant.Dark;
        Dispatcher.UIThread.RunJobs();
        try
        {
            var background = Assert.IsAssignableFrom<ISolidColorBrush>(editor.Background).Color;
            var highlighter = editor.Highlighter;
            Assert.NotNull(highlighter);
            string[] categories =
            [
                "Keyword", "String", "Comment", "Function", "SystemObject",
                "StoredProcedure", "Operator", "TemplateParameter", "LineNumber"
            ];
            foreach (var category in categories)
            {
                var foreground = ColorOf(highlighter.GetNamedColor(category));
                Assert.True(ContrastRatio(foreground, background) >= 4.5,
                    $"Dark theme {category} ({foreground}) on {background} has contrast below 4.5:1.");
            }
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

    [AvaloniaFact]
    public void QE002_12_CtrlGAcceptsLineNumberAndMovesCaretThere()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            Assert.False(window.Commands["GoToLine"].CanExecute(null));

            window.Commands["NewQuery"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var editor = Assert.Single(window.GetVisualDescendants().OfType<SqlEditor>());
            Assert.True(editor.TextArea.IsFocused);
            Assert.True(window.Commands["GoToLine"].CanExecute(null));

            editor.Text = string.Join("\n", Enumerable.Range(1, 10).Select(n => $"SELECT {n};"));
            editor.Select(0, 8);
            Dispatcher.UIThread.RunJobs();

            // Press Ctrl+G to open the Go To Line modal dialog.
            window.KeyPress(Key.G, RawInputModifiers.Control, PhysicalKey.G, "g");
            window.KeyRelease(Key.G, RawInputModifiers.Control, PhysicalKey.G, "g");
            Dispatcher.UIThread.RunJobs();

            var dialog = Assert.Single(window.OwnedWindows.OfType<GoToLineDialog>());
            Assert.Equal("Go To Line", dialog.Title);
            Assert.Equal(10, dialog.MaxLine);
            Assert.Equal("Line number (1 - 10):", AutomationProperties.GetName(dialog.LineNumberInput));
            Assert.Equal("1", dialog.LineNumberInput.Text);
            Assert.True(dialog.OkButton.IsEnabled);

            // Out-of-range and non-numeric values disable OK and Enter does not dismiss the dialog.
            foreach (var invalid in new[] { "0", "11", "-2", "abc", "" })
            {
                dialog.LineNumberInput.Text = invalid;
                Dispatcher.UIThread.RunJobs();
                Assert.False(dialog.OkButton.IsEnabled, $"Expected '{invalid}' to disable OK.");
                dialog.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
                dialog.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
                Dispatcher.UIThread.RunJobs();
                Assert.True(dialog.IsVisible);
            }

            // Valid line number re-enables OK and moves the caret to the start of that line.
            dialog.LineNumberInput.Text = "7";
            Dispatcher.UIThread.RunJobs();
            Assert.True(dialog.OkButton.IsEnabled);
            dialog.OkButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();

            Assert.False(dialog.IsVisible);
            Assert.True(editor.TextArea.Selection.IsEmpty);
            Assert.Equal(7, editor.TextArea.Caret.Line);
            Assert.Equal(1, editor.TextArea.Caret.Column);
            Assert.Equal(editor.Document.GetLineByNumber(7).Offset, editor.CaretOffset);

            // Reopen with Ctrl+G: defaults to current caret line (7); Escape cancels without moving the caret.
            window.KeyPress(Key.G, RawInputModifiers.Control, PhysicalKey.G, "g");
            window.KeyRelease(Key.G, RawInputModifiers.Control, PhysicalKey.G, "g");
            Dispatcher.UIThread.RunJobs();

            var secondDialog = Assert.Single(window.OwnedWindows.OfType<GoToLineDialog>());
            Assert.Equal("7", secondDialog.LineNumberInput.Text);
            secondDialog.LineNumberInput.Text = "2";
            Dispatcher.UIThread.RunJobs();
            secondDialog.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Dispatcher.UIThread.RunJobs();

            Assert.False(secondDialog.IsVisible);
            Assert.Equal(7, editor.TextArea.Caret.Line);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void QE002_15_LineNumbersAreShownByDefaultAndDisappearWhenOptionIsTurnedOff()
    {
        var temp = Directory.CreateTempSubdirectory();
        var paths = new AppPaths(temp.FullName, temp.FullName, temp.FullName, temp.FullName);
        var settings = new SettingsStore(paths, _ => { });
        var window = new MainWindow(settings: settings);
        window.Show();
        try
        {
            window.Commands["NewQuery"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var editor = Assert.Single(window.GetVisualDescendants().OfType<SqlEditor>());

            // Line numbers are shown by default between the indicator margin and the change bar.
            Assert.True(editor.ShowLineNumbers);
            Assert.True(editor.EditorOptions.LineNumbers);
            Assert.Contains(editor.TextArea.LeftMargins, margin => margin is LineNumberMargin);

            // Turning the option off in SettingsStore hides line numbers on open editors immediately.
            settings.Set(SettingsStore.EditorLineNumbers, false);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.False(editor.ShowLineNumbers);
            Assert.False(editor.EditorOptions.LineNumbers);
            Assert.DoesNotContain(editor.TextArea.LeftMargins, margin => margin is LineNumberMargin);

            // Turning the option back on restores the line-number margin in its QE-002 §4 position.
            settings.Set(SettingsStore.EditorLineNumbers, true);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.True(editor.ShowLineNumbers);
            Assert.True(editor.EditorOptions.LineNumbers);
            Assert.IsType<LineNumberMargin>(editor.TextArea.LeftMargins[1]);
        }
        finally
        {
            window.Close();
            Directory.Delete(temp.FullName, recursive: true);
        }
    }

    [AvaloniaFact]
    public void QE002_WordWrapAndViewWhitespaceToggleViaCommandsAndChords()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            window.Commands["NewQuery"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var editor = Assert.Single(window.GetVisualDescendants().OfType<SqlEditor>());
            Assert.True(editor.TextArea.IsFocused);

            Assert.False(editor.WordWrap);
            Assert.False(editor.EditorOptions.WordWrap);
            var marginScrollBar = Assert.Single(window.GetVisualDescendants().OfType<ScrollBar>(),
                control => control.Name == "MarginHorizontalScrollBar");
            Assert.True(marginScrollBar.IsVisible);
            Assert.Equal(ScrollBarVisibility.Hidden, editor.HorizontalScrollBarVisibility);
            Assert.False(editor.ShowWhitespace);
            Assert.False(editor.Options.ShowSpaces);
            Assert.False(editor.Options.ShowTabs);

            // Ctrl+E, Ctrl+W toggles Word Wrap on and hides the horizontal scrollbar.
            window.KeyPress(Key.E, RawInputModifiers.Control, PhysicalKey.E, null);
            window.KeyRelease(Key.E, RawInputModifiers.Control, PhysicalKey.E, null);
            window.KeyPress(Key.W, RawInputModifiers.Control, PhysicalKey.W, null);
            window.KeyRelease(Key.W, RawInputModifiers.Control, PhysicalKey.W, null);
            Dispatcher.UIThread.RunJobs();
            Assert.True(editor.WordWrap);
            Assert.True(editor.EditorOptions.WordWrap);
            Assert.Equal(ScrollBarVisibility.Disabled, editor.HorizontalScrollBarVisibility);
            Assert.False(marginScrollBar.IsVisible);

            // Edit ▸ Advanced ▸ Word Wrap command toggles it back off and restores the horizontal scrollbar.
            window.Commands["WordWrap"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.False(editor.WordWrap);
            Assert.False(editor.EditorOptions.WordWrap);
            Assert.Equal(ScrollBarVisibility.Hidden, editor.HorizontalScrollBarVisibility);
            Assert.True(marginScrollBar.IsVisible);

            // Ctrl+R, Ctrl+W toggles View White Space on (dots for spaces, arrows for tabs).
            window.KeyPress(Key.R, RawInputModifiers.Control, PhysicalKey.R, null);
            window.KeyRelease(Key.R, RawInputModifiers.Control, PhysicalKey.R, null);
            window.KeyPress(Key.W, RawInputModifiers.Control, PhysicalKey.W, null);
            window.KeyRelease(Key.W, RawInputModifiers.Control, PhysicalKey.W, null);
            Dispatcher.UIThread.RunJobs();
            Assert.True(editor.ShowWhitespace);
            Assert.True(editor.EditorOptions.ShowWhitespace);
            Assert.True(editor.Options.ShowSpaces);
            Assert.True(editor.Options.ShowTabs);

            // Edit ▸ Advanced ▸ View White Space command toggles it back off.
            window.Commands["ViewWhitespace"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.False(editor.ShowWhitespace);
            Assert.False(editor.Options.ShowSpaces);
            Assert.False(editor.Options.ShowTabs);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Q41_MoveSelectedLinesUpAndDown_RouteViaCommandsAndShortcutsAsSingleUndoStep()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            window.Commands["NewQuery"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var editor = Assert.Single(window.GetVisualDescendants().OfType<SqlEditor>());
            editor.Text = "SELECT 1\nSELECT 2\nSELECT 3";
            editor.CaretOffset = 12; // inside "SELECT 2"

            // Alt+Up moves the caret line up as one undo step.
            window.KeyPress(Key.Up, RawInputModifiers.Alt, PhysicalKey.ArrowUp, null);
            window.KeyRelease(Key.Up, RawInputModifiers.Alt, PhysicalKey.ArrowUp, null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("SELECT 2\nSELECT 1\nSELECT 3", editor.Text);
            Assert.Equal(3, editor.CaretOffset);

            // Alt+Down moves it back down.
            window.KeyPress(Key.Down, RawInputModifiers.Alt, PhysicalKey.ArrowDown, null);
            window.KeyRelease(Key.Down, RawInputModifiers.Alt, PhysicalKey.ArrowDown, null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("SELECT 1\nSELECT 2\nSELECT 3", editor.Text);

            // Multi-line selection moves as one block and preserves selection.
            editor.Select(9, 17); // "SELECT 2\nSELECT 3"
            window.Commands["MoveLinesUp"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("SELECT 2\nSELECT 3\nSELECT 1", editor.Text);
            Assert.Equal("SELECT 2\nSELECT 3", editor.SelectedText);

            // Single undo restores previous state.
            window.Commands["Undo"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("SELECT 1\nSELECT 2\nSELECT 3", editor.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Q41_ToggleLineAndBlockComment_RouteViaCommandsAndShortcutsAsSingleUndoStep()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            window.Commands["NewQuery"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var editor = Assert.Single(window.GetVisualDescendants().OfType<SqlEditor>());
            editor.Text = "SELECT 1\nFROM dbo.T";
            editor.Select(0, editor.Text.Length);

            // Ctrl+/ toggles line comments on.
            window.KeyPress(Key.OemQuestion, RawInputModifiers.Control, PhysicalKey.Slash, "/");
            window.KeyRelease(Key.OemQuestion, RawInputModifiers.Control, PhysicalKey.Slash, "/");
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("--SELECT 1\n--FROM dbo.T", editor.Text);

            // Ctrl+/ again toggles line comments off in one step.
            window.KeyPress(Key.OemQuestion, RawInputModifiers.Control, PhysicalKey.Slash, "/");
            window.KeyRelease(Key.OemQuestion, RawInputModifiers.Control, PhysicalKey.Slash, "/");
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("SELECT 1\nFROM dbo.T", editor.Text);

            // Undo restores commented lines in a single step.
            window.Commands["Undo"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("--SELECT 1\n--FROM dbo.T", editor.Text);

            // Ctrl+Shift+/ wraps and unwraps a block comment around the selection.
            editor.Text = "SELECT a, b FROM dbo.T";
            editor.Select(7, 4); // "a, b"
            window.KeyPress(Key.OemQuestion, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.Slash, "?");
            window.KeyRelease(Key.OemQuestion, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.Slash, "?");
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("SELECT /*a, b*/ FROM dbo.T", editor.Text);
            Assert.Equal("/*a, b*/", editor.SelectedText);

            window.Commands["ToggleBlockComment"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("SELECT a, b FROM dbo.T", editor.Text);
            Assert.Equal("a, b", editor.SelectedText);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Q41_SortAndJoinLines_RouteViaCommandsAndChordsAsSingleUndoStep()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            window.Commands["NewQuery"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var editor = Assert.Single(window.GetVisualDescendants().OfType<SqlEditor>());
            editor.Text = "cherry\nApple\nbanana";
            editor.CaretOffset = 0;

            // Shift+Alt+L, Shift+Alt+S sorts all lines when there is no selection.
            window.KeyPress(Key.L, RawInputModifiers.Shift | RawInputModifiers.Alt, PhysicalKey.L, null);
            window.KeyRelease(Key.L, RawInputModifiers.Shift | RawInputModifiers.Alt, PhysicalKey.L, null);
            window.KeyPress(Key.S, RawInputModifiers.Shift | RawInputModifiers.Alt, PhysicalKey.S, null);
            window.KeyRelease(Key.S, RawInputModifiers.Shift | RawInputModifiers.Alt, PhysicalKey.S, null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("Apple\nbanana\ncherry", editor.Text);

            window.Commands["Undo"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("cherry\nApple\nbanana", editor.Text);

            // Shift+Alt+L, Shift+Alt+J joins selected lines into one line.
            editor.Text = "SELECT\n    a,\n    b";
            editor.Select(0, editor.Text.Length);
            window.KeyPress(Key.L, RawInputModifiers.Shift | RawInputModifiers.Alt, PhysicalKey.L, null);
            window.KeyRelease(Key.L, RawInputModifiers.Shift | RawInputModifiers.Alt, PhysicalKey.L, null);
            window.KeyPress(Key.J, RawInputModifiers.Shift | RawInputModifiers.Alt, PhysicalKey.J, null);
            window.KeyRelease(Key.J, RawInputModifiers.Shift | RawInputModifiers.Alt, PhysicalKey.J, null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("SELECT a, b", editor.Text);

            window.Commands["Undo"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("SELECT\n    a,\n    b", editor.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Q41_ExpandSelectionAndExpandToLine_RouteViaCommandsAndShortcuts()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            window.Commands["NewQuery"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var editor = Assert.Single(window.GetVisualDescendants().OfType<SqlEditor>());
            editor.Text = "SELECT COUNT(name) FROM sys.objects\nWHERE id = 1";
            editor.CaretOffset = 13; // 'n' in 'name'

            // Shift+Alt+= expands from caret -> word -> parens -> line.
            window.KeyPress(Key.OemPlus, RawInputModifiers.Shift | RawInputModifiers.Alt, PhysicalKey.Equal, "+");
            window.KeyRelease(Key.OemPlus, RawInputModifiers.Shift | RawInputModifiers.Alt, PhysicalKey.Equal, "+");
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("name", editor.SelectedText);

            window.Commands["ExpandSelection"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("(name)", editor.SelectedText);

            // Shift+Alt+E expands to the full line and advances on repeat.
            editor.TextArea.ClearSelection();
            editor.CaretOffset = 3;
            window.KeyPress(Key.E, RawInputModifiers.Shift | RawInputModifiers.Alt, PhysicalKey.E, null);
            window.KeyRelease(Key.E, RawInputModifiers.Shift | RawInputModifiers.Alt, PhysicalKey.E, null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("SELECT COUNT(name) FROM sys.objects\n", editor.SelectedText);

            window.Commands["ExpandToLine"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("SELECT COUNT(name) FROM sys.objects\nWHERE id = 1", editor.SelectedText);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Q41_WordWrapMenuToggleAndSplitEditorCommandRouting()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            window.Commands["NewQuery"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            var view = Assert.Single(window.GetVisualDescendants().OfType<QueryDocumentView>());
            var primary = view.Editor;
            var menuBar = Assert.Single(window.GetVisualDescendants().OfType<ShellMenu>());
            var editMenu = Assert.Single(menuBar.GetVisualDescendants().OfType<MenuItem>(), m => m.Name == "EditMenu");
            var advancedMenu = Assert.Single(editMenu.Items.OfType<MenuItem>(), m => m.Name == "AdvancedMenu");
            var wordWrapItem = Assert.Single(advancedMenu.Items.OfType<MenuItem>(), m => m.Name == "WordWrap");

            Assert.Equal(MenuItemToggleType.CheckBox, wordWrapItem.ToggleType);
            Assert.False(wordWrapItem.IsChecked);

            window.Commands["WordWrap"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.True(primary.WordWrap);
            Assert.True(wordWrapItem.IsChecked);

            // Split the editor and focus the secondary pane: Q-41 commands route to the active pane.
            window.Commands["SplitTab"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var secondary = Assert.IsType<SqlEditor>(view.SecondaryEditor);
            secondary.Focus();
            Dispatcher.UIThread.RunJobs();

            secondary.Text = "b\na";
            secondary.CaretOffset = 0;
            window.Commands["SortLines"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("a\nb", primary.Text);

            window.Commands["WordWrap"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.False(secondary.WordWrap);
            Assert.False(wordWrapItem.IsChecked);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void QE002_ZoomIsPerEditorAndRespondsToCtrlWheelAndPresets()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            window.Commands["NewQuery"].Execute(null);
            window.Commands["NewQuery"].Execute(null);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            var host = Assert.Single(window.GetVisualDescendants().OfType<Dock.Avalonia.Controls.DockControl>());
            var dock = Assert.IsType<Dock.Model.Avalonia.Controls.DocumentDock>(
                host.Factory!.FindDockable(host.Layout!, item => item.Id == "documents"));
            var tabs = dock.VisibleDockables!.OfType<Dock.Model.Avalonia.Controls.Document>().ToArray();
            var activeEditor = Assert.IsType<QueryDocumentView>(tabs[0].Content).Editor;
            var otherEditor = Assert.IsType<QueryDocumentView>(tabs[1].Content).Editor;

            Assert.Equal(100, activeEditor.ZoomPercent);
            Assert.Equal(100, otherEditor.ZoomPercent);
            var baseFontSize = activeEditor.FontSize;

            // Ctrl+wheel up zooms the active editor in by 10 % without affecting the other editor.
            var wheelUp = new PointerWheelEventArgs(
                activeEditor,
                new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, true),
                window,
                new Point(10, 10),
                0,
                new PointerPointProperties(RawInputModifiers.Control, PointerUpdateKind.Other),
                KeyModifiers.Control,
                new Vector(0, 1));
            activeEditor.RaiseEvent(wheelUp);
            Assert.True(wheelUp.Handled);
            Assert.Equal(110, activeEditor.ZoomPercent);
            Assert.Equal(baseFontSize * 1.1, activeEditor.FontSize, 4);
            Assert.Equal(100, otherEditor.ZoomPercent);

            // Ctrl+wheel down zooms out by 10 %.
            var wheelDown = new PointerWheelEventArgs(
                activeEditor,
                new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, true),
                window,
                new Point(10, 10),
                0,
                new PointerPointProperties(RawInputModifiers.Control, PointerUpdateKind.Other),
                KeyModifiers.Control,
                new Vector(0, -2));
            activeEditor.RaiseEvent(wheelDown);
            Assert.True(wheelDown.Handled);
            Assert.Equal(90, activeEditor.ZoomPercent);
            Assert.Equal(baseFontSize * 0.9, activeEditor.FontSize, 4);

            // Presets and out-of-range clamping (20 % .. 400 %).
            foreach (var preset in EditorZoom.Presets)
            {
                activeEditor.ZoomPercent = preset;
                Assert.Equal(preset, activeEditor.ZoomPercent);
                Assert.Equal(baseFontSize * (preset / 100.0), activeEditor.FontSize, 4);
            }
            activeEditor.ZoomPercent = 5;
            Assert.Equal(20, activeEditor.ZoomPercent);
            activeEditor.ZoomPercent = 900;
            Assert.Equal(400, activeEditor.ZoomPercent);
            activeEditor.ResetZoom();
            Assert.Equal(100, activeEditor.ZoomPercent);
            Assert.Equal(baseFontSize, activeEditor.FontSize, 4);
        }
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

    private static void AssertSectionWithColor(SqlEditor editor, HighlightedSection section, string text,
        string category, Color expectedColor)
    {
        AssertSection(editor, section, text, category);
        Assert.Equal(expectedColor, ColorOf(section.Color));
    }

    private static Color ColorOf(HighlightingColor? color)
    {
        Assert.NotNull(color);
        Assert.NotNull(color.Foreground);
        return Assert.IsAssignableFrom<ISolidColorBrush>(color.Foreground.GetBrush(null)).Color;
    }

    private static double ContrastRatio(Color a, Color b)
    {
        var l1 = RelativeLuminance(a);
        var l2 = RelativeLuminance(b);
        return (Math.Max(l1, l2) + 0.05) / (Math.Min(l1, l2) + 0.05);

        static double RelativeLuminance(Color c) =>
            0.2126 * Linear(c.R / 255.0) + 0.7152 * Linear(c.G / 255.0) + 0.0722 * Linear(c.B / 255.0);

        static double Linear(double channel) =>
            channel <= 0.03928 ? channel / 12.92 : Math.Pow((channel + 0.055) / 1.055, 2.4);
    }
}
