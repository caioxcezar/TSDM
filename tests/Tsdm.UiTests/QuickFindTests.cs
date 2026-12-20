using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Avalonia.Controls;
using Tsdm.App;
using Xunit;

namespace Tsdm.UiTests;

public class QuickFindTests
{
    [AvaloniaFact]
    public void P2006_1_CtrlFOpensPanelWithSelectionPrefilled_EnterSelectsNextMatch()
    {
        var window = NewWindow();
        try
        {
            const string sql = "SELECT OrderId FROM dbo.Orders WHERE OrderId > 1;";
            var editor = OpenFocusedQueryEditor(window, sql);
            editor.Select(sql.IndexOf("OrderId", StringComparison.Ordinal), "OrderId".Length);
            Update(window);

            Press(window, Key.F, RawInputModifiers.Control, PhysicalKey.F);
            var panel = editor.QuickFind;
            Assert.True(panel.IsOpen);
            Assert.True(panel.IsEffectivelyVisible);
            Assert.False(panel.IsReplaceVisible);
            Assert.Equal("OrderId", panel.FindBox.Text);
            Assert.True(panel.FindBox.IsFocused);
            // TSDM's panel replaces AvaloniaEdit's built-in, unlocalized search panel.
            Assert.False(editor.SearchPanel?.IsOpened ?? false);
            // The panel paints its themed background and glyphs (they resolve from the theme dictionaries).
            Assert.NotNull(panel.Background);
            Assert.All(new ContentControl[] { panel.ReplaceToggle, panel.FindNextButton, panel.CloseButton, panel.ReplaceNextButton, panel.ReplaceAllButton },
                button => Assert.NotNull(Assert.IsType<Avalonia.Controls.Shapes.Path>(button.Content).Stroke));

            Press(window, Key.Enter, RawInputModifiers.None, PhysicalKey.Enter);
            Assert.Equal(sql, editor.Text);
            Assert.Equal(sql.LastIndexOf("OrderId", StringComparison.Ordinal), editor.SelectionStart);
            Assert.Equal("OrderId", editor.SelectedText);
            Assert.True(panel.FindBox.IsFocused);

            // The next Enter wraps to the first match and says so in the status bar.
            Press(window, Key.Enter, RawInputModifiers.None, PhysicalKey.Enter);
            Assert.Equal(sql.IndexOf("OrderId", StringComparison.Ordinal), editor.SelectionStart);
            Assert.Equal("Find reached the starting point of the search.", window.StatusText);

            // Shift+Enter searches backward.
            Press(window, Key.Enter, RawInputModifiers.Shift, PhysicalKey.Enter);
            Assert.Equal(sql.LastIndexOf("OrderId", StringComparison.Ordinal), editor.SelectionStart);

            // Esc closes the panel and returns focus to the editor with the match selected.
            Press(window, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape);
            Assert.False(panel.IsOpen);
            Assert.True(editor.TextArea.IsFocused);
            Assert.Equal("OrderId", editor.SelectedText);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void P2006_1_CtrlFWithoutSelectionUsesWordAtCaret_NotFoundTurnsBoxRed()
    {
        var window = NewWindow();
        try
        {
            const string sql = "SELECT alpha FROM beta;";
            var editor = OpenFocusedQueryEditor(window, sql);
            editor.CaretOffset = sql.IndexOf("alpha", StringComparison.Ordinal) + 2;
            Update(window);

            Assert.True(window.Commands["QuickFind"].CanExecute(null));
            window.Commands["QuickFind"].Execute(null);
            Update(window);
            var panel = editor.QuickFind;
            Assert.True(panel.IsOpen);
            Assert.Equal("alpha", panel.FindBox.Text);

            panel.FindBox.Text = "gamma";
            Press(window, Key.Enter, RawInputModifiers.None, PhysicalKey.Enter);
            Assert.True(panel.IsNotFound);
            Assert.Contains("notFound", panel.FindBox.Classes);
            Assert.Equal("The following specified text was not found: gamma", window.StatusText);

            // Typing again clears the red state.
            TypeText(window, "x");
            Assert.False(panel.IsNotFound);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void P2006_2_ReplaceRowFromToggleOrCtrlH_ReplaceAllReportsCountAndUndoesInOneStep()
    {
        var window = NewWindow();
        try
        {
            const string sql = "SELECT a.id, b.id FROM t a JOIN t b ON a.id = b.id;";
            var editor = OpenFocusedQueryEditor(window, sql);
            editor.CaretOffset = 0;
            Update(window);

            Press(window, Key.F, RawInputModifiers.Control, PhysicalKey.F);
            var panel = editor.QuickFind;
            Assert.False(panel.IsReplaceVisible);
            Click(window, panel.ReplaceToggle);
            Assert.True(panel.IsReplaceVisible);
            Assert.True(panel.ReplaceBox.IsEffectivelyVisible);
            Click(window, panel.ReplaceToggle);
            Assert.False(panel.IsReplaceVisible);

            Press(window, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape);
            Press(window, Key.H, RawInputModifiers.Control, PhysicalKey.H);
            Assert.True(panel.IsOpen);
            Assert.True(panel.IsReplaceVisible);
            // Ctrl+F switches back to the find-only form, Ctrl+H to the replace form.
            Press(window, Key.F, RawInputModifiers.Control, PhysicalKey.F);
            Assert.False(panel.IsReplaceVisible);
            Press(window, Key.H, RawInputModifiers.Control, PhysicalKey.H);
            Assert.True(panel.IsReplaceVisible);

            panel.FindBox.Text = ".id";
            panel.ReplaceBox.Text = ".code";
            Click(window, panel.ReplaceAllButton);
            Assert.Equal("SELECT a.code, b.code FROM t a JOIN t b ON a.code = b.code;", editor.Text);
            Assert.Equal("4 occurrence(s) replaced.", window.StatusText);

            Press(window, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape);
            Assert.True(editor.TextArea.IsFocused);
            Press(window, Key.Z, RawInputModifiers.Control, PhysicalKey.Z);
            Assert.Equal(sql, editor.Text);
            Assert.False(editor.CanUndo);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void P2006_2_ReplaceNextReplacesTheSelectedMatchAndMovesOn()
    {
        var window = NewWindow();
        try
        {
            const string sql = "x = 1; x = 2; x = 3;";
            var editor = OpenFocusedQueryEditor(window, sql);
            editor.CaretOffset = 0;
            Update(window);

            Press(window, Key.H, RawInputModifiers.Control, PhysicalKey.H);
            var panel = editor.QuickFind;
            panel.FindBox.Text = "x";
            panel.ReplaceBox.Text = "y";

            // The first Replace Next only selects the first match; the next one replaces it.
            Click(window, panel.ReplaceNextButton);
            Assert.Equal(sql, editor.Text);
            Assert.Equal(0, editor.SelectionStart);
            Click(window, panel.ReplaceNextButton);
            Assert.Equal("y = 1; x = 2; x = 3;", editor.Text);
            Assert.Equal(7, editor.SelectionStart);
            Assert.Equal("x", editor.SelectedText);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void P2006_3_MatchCaseAndWholeWordChangeTheMatchesFound()
    {
        var window = NewWindow();
        try
        {
            const string sql = "Name, name_list, names, name, NAME";
            var editor = OpenFocusedQueryEditor(window, sql);
            editor.CaretOffset = 0;
            Update(window);

            Press(window, Key.H, RawInputModifiers.Control, PhysicalKey.H);
            var panel = editor.QuickFind;
            panel.FindBox.Text = "name";
            panel.ReplaceBox.Text = "N";

            Click(window, panel.MatchCaseToggle);
            Assert.True(panel.Options.MatchCase);
            Click(window, panel.WholeWordToggle);
            Assert.True(panel.Options.WholeWord);
            Click(window, panel.ReplaceAllButton);
            Assert.Equal("Name, name_list, names, N, NAME", editor.Text);
            Assert.Equal("1 occurrence(s) replaced.", window.StatusText);

            // Whole word only: every case of "name" as a word.
            editor.Text = sql;
            Click(window, panel.MatchCaseToggle);
            Click(window, panel.ReplaceAllButton);
            Assert.Equal("N, name_list, names, N, N", editor.Text);

            // Neither option: substrings match too.
            editor.Text = sql;
            Click(window, panel.WholeWordToggle);
            Click(window, panel.ReplaceAllButton);
            Assert.Equal("N, N_list, Ns, N, N", editor.Text);

            // Alt+C toggles Match case from the keyboard.
            panel.FindBox.Focus();
            Press(window, Key.C, RawInputModifiers.Alt, PhysicalKey.C);
            Assert.True(panel.Options.MatchCase);
            Assert.True(window.SearchState.MatchCase);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void P2006_5_SelectionScopeLimitsReplacementToTheSelectedText()
    {
        var window = NewWindow();
        try
        {
            const string sql = "SELECT 1 AS v;\nSELECT 2 AS v;\nSELECT 3 AS v;\nSELECT 4 AS v;";
            var editor = OpenFocusedQueryEditor(window, sql);
            var secondLine = sql.IndexOf("SELECT 2", StringComparison.Ordinal);
            var fourthLine = sql.IndexOf("SELECT 4", StringComparison.Ordinal);
            editor.Select(secondLine, fourthLine - secondLine);
            Update(window);

            // A multi-line selection limits the search to the selection automatically.
            Press(window, Key.H, RawInputModifiers.Control, PhysicalKey.H);
            var panel = editor.QuickFind;
            Assert.True(panel.IsSelectionScope);
            Assert.Equal("Selection", ((ContentControl)panel.ScopeBox.SelectedItem!).Content);

            panel.FindBox.Text = "SELECT";
            panel.ReplaceBox.Text = "PRINT";
            Click(window, panel.ReplaceAllButton);
            Assert.Equal("SELECT 1 AS v;\nPRINT 2 AS v;\nPRINT 3 AS v;\nSELECT 4 AS v;", editor.Text);
            Assert.Equal("2 occurrence(s) replaced.", window.StatusText);

            // Picking Current Document widens it again.
            panel.ScopeBox.SelectedIndex = 0;
            Update(window);
            Click(window, panel.ReplaceAllButton);
            Assert.Equal("PRINT 1 AS v;\nPRINT 2 AS v;\nPRINT 3 AS v;\nPRINT 4 AS v;", editor.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void P2006_5_SelectionScopeChosenFromTheListUsesTheCurrentSelection()
    {
        var window = NewWindow();
        try
        {
            const string sql = "a b a b a";
            var editor = OpenFocusedQueryEditor(window, sql);
            editor.CaretOffset = 0;
            Update(window);

            Press(window, Key.H, RawInputModifiers.Control, PhysicalKey.H);
            var panel = editor.QuickFind;
            panel.FindBox.Text = "a";
            panel.ReplaceBox.Text = "c";
            Assert.False(panel.IsSelectionScope);

            editor.Select(2, 5); // "b a b"
            panel.ScopeBox.SelectedIndex = 1;
            Update(window);
            Click(window, panel.ReplaceAllButton);
            Assert.Equal("a b c b a", editor.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task P2006_7_TextCanBeCopiedFromAndPastedIntoTheFindBoxes()
    {
        var window = NewWindow();
        try
        {
            const string sql = "SELECT copied_text;";
            var editor = OpenFocusedQueryEditor(window, sql);
            editor.Select(7, "copied_text".Length);
            Update(window);

            Press(window, Key.H, RawInputModifiers.Control, PhysicalKey.H);
            var panel = editor.QuickFind;
            Assert.Equal("copied_text", panel.FindBox.Text);
            panel.FindBox.Focus();
            panel.FindBox.SelectAll();
            Update(window);

            Press(window, Key.C, RawInputModifiers.Control, PhysicalKey.C);
            var clipboard = await window.Clipboard!.TryGetTextAsync();
            Assert.Equal("copied_text", clipboard);
            // Copy in the box leaves the editor text and selection alone.
            Assert.Equal(sql, editor.Text);

            panel.ReplaceBox.Focus();
            panel.ReplaceBox.Text = string.Empty;
            Update(window);
            Press(window, Key.V, RawInputModifiers.Control, PhysicalKey.V);
            Update(window);
            Assert.Equal("copied_text", panel.ReplaceBox.Text);
            Assert.Equal(sql, editor.Text);

            // Cut and Undo act on the box too.
            panel.ReplaceBox.SelectAll();
            Press(window, Key.X, RawInputModifiers.Control, PhysicalKey.X);
            Assert.Equal(string.Empty, panel.ReplaceBox.Text);
            Assert.Equal(sql, editor.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void P2006_F3RepeatsTheLastSearchWithoutThePanel()
    {
        var window = NewWindow();
        try
        {
            const string sql = "go x go y go";
            var editor = OpenFocusedQueryEditor(window, sql);
            editor.CaretOffset = 0;
            Update(window);

            Press(window, Key.F, RawInputModifiers.Control, PhysicalKey.F);
            var panel = editor.QuickFind;
            panel.FindBox.Text = "go";
            Press(window, Key.Enter, RawInputModifiers.None, PhysicalKey.Enter);
            Assert.Equal(0, editor.SelectionStart);
            Press(window, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape);

            Press(window, Key.F3, RawInputModifiers.None, PhysicalKey.F3);
            Assert.False(panel.IsOpen);
            Assert.Equal(5, editor.SelectionStart);
            Press(window, Key.F3, RawInputModifiers.Shift, PhysicalKey.F3);
            Assert.Equal(0, editor.SelectionStart);

            // Ctrl+F3 searches for the word at the caret.
            editor.Text = "y go y";
            editor.CaretOffset = 0;
            Press(window, Key.F3, RawInputModifiers.Control, PhysicalKey.F3);
            Assert.Equal(5, editor.SelectionStart);
            Assert.Equal("y", editor.SelectedText);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void P2006_4_RegexCaptureGroupWithDollarOneInReplacement_Works()
    {
        var window = NewWindow();
        try
        {
            const string sql = "SELECT OrderId, CustomerId FROM dbo.Orders WHERE OrderId > 1;";
            var editor = OpenFocusedQueryEditor(window, sql);
            editor.CaretOffset = 0;
            Update(window);

            Press(window, Key.H, RawInputModifiers.Control, PhysicalKey.H);
            var panel = editor.QuickFind;
            Assert.True(panel.RegexToggle.IsEffectivelyVisible);
            Assert.False(panel.Options.Mode == Tsdm.Core.QuickFindMode.RegularExpressions);

            // Alt+E inside the panel toggles Use regular expressions.
            Press(window, Key.E, RawInputModifiers.Alt, PhysicalKey.E);
            Assert.True(panel.RegexToggle.IsChecked);
            Assert.Equal(Tsdm.Core.QuickFindMode.RegularExpressions, panel.Options.Mode);
            Assert.True(panel.IsOpen);

            panel.FindBox.Text = @"(\w+)Id\b";
            panel.ReplaceBox.Text = "[$1Key]";

            // Replace Next selects the first match, then replaces it with its own capture.
            Click(window, panel.ReplaceNextButton);
            Assert.Equal("OrderId", editor.SelectedText);
            Click(window, panel.ReplaceNextButton);
            Assert.Equal("SELECT [OrderKey], CustomerId FROM dbo.Orders WHERE OrderId > 1;", editor.Text);
            Assert.Equal("CustomerId", editor.SelectedText);

            // Replace All expands $1 per match and stays one undo step.
            Click(window, panel.ReplaceAllButton);
            Assert.Equal("SELECT [OrderKey], [CustomerKey] FROM dbo.Orders WHERE [OrderKey] > 1;", editor.Text);
            Assert.Equal("2 occurrence(s) replaced.", window.StatusText);
            Press(window, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape);
            Press(window, Key.Z, RawInputModifiers.Control, PhysicalKey.Z);
            Assert.Equal("SELECT [OrderKey], CustomerId FROM dbo.Orders WHERE OrderId > 1;", editor.Text);

            // Without the toggle the same text is literal and $1 is not expanded.
            Press(window, Key.H, RawInputModifiers.Control, PhysicalKey.H);
            Assert.True(panel.RegexToggle.IsChecked);
            Click(window, panel.RegexToggle);
            panel.FindBox.Text = "[OrderKey]";
            panel.ReplaceBox.Text = "$1";
            Click(window, panel.ReplaceAllButton);
            Assert.Equal("SELECT $1, CustomerId FROM dbo.Orders WHERE OrderId > 1;", editor.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void P2006_RegexMode_InvalidPatternTurnsBoxRedAndPrefillIsEscaped()
    {
        var window = NewWindow();
        try
        {
            const string sql = "SELECT a.b FROM t WHERE a.b = axb;";
            var editor = OpenFocusedQueryEditor(window, sql);
            editor.CaretOffset = 0;
            Update(window);

            Press(window, Key.F, RawInputModifiers.Control, PhysicalKey.F);
            var panel = editor.QuickFind;
            Click(window, panel.RegexToggle);
            panel.FindBox.Text = "(a";
            Press(window, Key.Enter, RawInputModifiers.None, PhysicalKey.Enter);
            Assert.True(panel.IsNotFound);
            Assert.StartsWith("The search pattern is not valid: ", window.StatusText, StringComparison.Ordinal);
            Assert.Equal(sql, editor.Text);
            Press(window, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape);

            // Ctrl+F with a selection fills Find what so it matches the selected text literally.
            editor.Select(sql.IndexOf("a.b", StringComparison.Ordinal), 3);
            Press(window, Key.F, RawInputModifiers.Control, PhysicalKey.F);
            Assert.True(panel.RegexToggle.IsChecked);
            Assert.Equal(@"a\.b", panel.FindBox.Text);
            Press(window, Key.Enter, RawInputModifiers.None, PhysicalKey.Enter);
            Assert.False(panel.IsNotFound);
            Assert.Equal(sql.LastIndexOf("a.b", StringComparison.Ordinal), editor.SelectionStart);
            Press(window, Key.Enter, RawInputModifiers.None, PhysicalKey.Enter);
            Assert.Equal(sql.IndexOf("a.b", StringComparison.Ordinal), editor.SelectionStart);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void CaptureRegexFindScreenshots(bool dark)
    {
        var directory = Environment.GetEnvironmentVariable("TSDM_CAPTURE_P19_SCREENSHOTS");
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
                "-- Orders placed this year\n" +
                "SELECT o.OrderId, o.CustomerId, o.OrderDate\n" +
                "FROM dbo.Orders AS o\n" +
                "WHERE o.OrderDate >= '2026-01-01'\n" +
                "ORDER BY o.OrderId;");
            editor.CaretOffset = 0;
            Press(window, Key.H, RawInputModifiers.Control, PhysicalKey.H);
            Press(window, Key.E, RawInputModifiers.Alt, PhysicalKey.E);
            editor.QuickFind.FindBox.Text = @"o\.(\w+)Id\b";
            editor.QuickFind.ReplaceBox.Text = "o.[$1Key]";
            Press(window, Key.Enter, RawInputModifiers.None, PhysicalKey.Enter);
            Update(window);

            Directory.CreateDirectory(directory);
            using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
            bitmap.Render(window);
            bitmap.Save(System.IO.Path.Combine(directory, $"P-19-{(dark ? "dark" : "light")}.png"), new PngBitmapEncoderOptions());
        }
        finally
        {
            window.Close();
            app.RequestedThemeVariant = previousTheme;
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void CaptureQuickFindScreenshots(bool dark)
    {
        var directory = Environment.GetEnvironmentVariable("TSDM_CAPTURE_P18_SCREENSHOTS");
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
                "-- Orders placed this year\n" +
                "SELECT o.OrderId, o.CustomerId, o.OrderDate\n" +
                "FROM dbo.Orders AS o\n" +
                "WHERE o.OrderDate >= '2026-01-01'\n" +
                "ORDER BY o.OrderId;");
            editor.CaretOffset = editor.Text.IndexOf("OrderId", StringComparison.Ordinal) + 1;
            Press(window, Key.H, RawInputModifiers.Control, PhysicalKey.H);
            editor.QuickFind.ReplaceBox.Text = "OrderNumber";
            Press(window, Key.Enter, RawInputModifiers.Shift, PhysicalKey.Enter);
            Update(window);

            Directory.CreateDirectory(directory);
            using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
            bitmap.Render(window);
            bitmap.Save(System.IO.Path.Combine(directory, $"P-18-{(dark ? "dark" : "light")}.png"), new PngBitmapEncoderOptions());
        }
        finally
        {
            window.Close();
            app.RequestedThemeVariant = previousTheme;
        }
    }

    private static MainWindow NewWindow()
    {
        var window = new MainWindow { Width = 1200, Height = 700, OpenDisconnectedNewQuery = true };
        window.Show();
        return window;
    }

    private static void Click(MainWindow window, Control control)
    {
        Update(window);
        var point = control.TranslatePoint(new Avalonia.Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window);
        Assert.NotNull(point);
        window.MouseDown(point.Value, MouseButton.Left);
        window.MouseUp(point.Value, MouseButton.Left);
        Update(window);
    }

    private static SqlEditor OpenFocusedQueryEditor(MainWindow window, string text)
    {
        Update(window);
        window.OpenScriptQueryAsync(text).GetAwaiter().GetResult();
        Update(window);
        var host = Assert.Single(window.GetVisualDescendants().OfType<DockControl>());
        var dock = Assert.IsType<DocumentDock>(host.Factory!.FindDockable(host.Layout!, item => item.Id == "documents"));
        var activeDoc = Assert.IsType<Document>(dock.ActiveDockable);
        var editor = Assert.IsType<QueryDocumentView>(activeDoc.Content).Editor;
        Assert.True(editor.TextArea.Focus());
        Update(window);
        return editor;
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
