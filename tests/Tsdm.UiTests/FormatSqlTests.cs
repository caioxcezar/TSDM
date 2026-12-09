using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Tsdm.App;
using Xunit;

namespace Tsdm.UiTests;

/// <summary>P2-018 SQL formatter, engine and command (P-63, #65).</summary>
public class FormatSqlTests
{
    private const string Unformatted = "select a, b from t where x = 1 and y = 2";
    private const string Formatted = "SELECT a,\n       b\nFROM t\nWHERE x = 1\n      AND y = 2";

    [AvaloniaFact]
    public void P2018_1_CtrlKCtrlQWithoutSelectionFormatsWholeDocument()
    {
        var window = CreateWindow();
        try
        {
            var editor = OpenQueryEditor(window, Unformatted + ";\nselect 1");
            editor.CaretOffset = 0;
            Flush(window);

            SendChord(window, Key.K, Key.Q);

            Assert.Equal(Formatted + ";\nSELECT 1", editor.Text);
            Assert.True(editor.TextArea.Selection.IsEmpty);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void P2018_1_CtrlKCtrlQWithSelectionFormatsOnlySelection()
    {
        var window = CreateWindow();
        try
        {
            const string before = "select   1   -- keep me\n";
            const string after = "\nselect   2";
            var editor = OpenQueryEditor(window, before + Unformatted + after);
            editor.Select(before.Length, Unformatted.Length);
            Flush(window);

            SendChord(window, Key.K, Key.Q);

            Assert.Equal(before + Formatted + after, editor.Text);
            Assert.Equal(before.Length, editor.SelectionStart);
            Assert.Equal(Formatted.Length, editor.SelectionLength);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void P2018_1_SelectionKeepsTheIndentationOfItsLine()
    {
        var window = CreateWindow();
        try
        {
            const string text = "BEGIN\n    select a, b from t\nEND";
            var editor = OpenQueryEditor(window, text);
            var start = text.IndexOf("select", StringComparison.Ordinal);
            editor.Select(start, "select a, b from t".Length);
            Flush(window);

            window.Commands["FormatSql"].Execute(null);

            Assert.Equal("BEGIN\n    SELECT a,\n           b\n    FROM t\nEND", editor.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void P2018_5_SyntaxErrorLeavesTextUnchangedAndStatusBarSaysWhy()
    {
        var window = CreateWindow();
        try
        {
            const string broken = "select a,, from t where";
            var editor = OpenQueryEditor(window, broken);
            var undoDepth = editor.UndoStepCount;

            SendChord(window, Key.K, Key.Q);

            Assert.Equal(broken, editor.Text);
            Assert.Equal(undoDepth, editor.UndoStepCount);
            Assert.Equal("Format SQL: the script contains syntax errors", window.StatusText);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void P2018_6_OneCtrlZUndoesAFormat()
    {
        var window = CreateWindow();
        try
        {
            var editor = OpenQueryEditor(window, Unformatted);
            editor.Document.UndoStack.ClearAll();

            SendChord(window, Key.K, Key.Q);
            Assert.Equal(Formatted, editor.Text);

            window.KeyPress(Key.Z, RawInputModifiers.Control, PhysicalKey.Z, null);
            window.KeyRelease(Key.Z, RawInputModifiers.Control, PhysicalKey.Z, null);
            Flush(window);

            Assert.Equal(Unformatted, editor.Text);
            Assert.False(editor.Document.UndoStack.CanUndo);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void P2018_FormatSqlAppliesToQueryEditorsOnly()
    {
        var window = CreateWindow();
        try
        {
            var query = OpenQueryEditor(window, Unformatted);
            Assert.True(query.FormatsSql);
            Assert.True(window.Commands["FormatSql"].CanExecute(null));
        }
        finally { window.Close(); }

        // Plain-text editors (non-SQL files) leave Format SQL off.
        var plain = new SqlEditor(((DesktopApp)Application.Current!).Language) { Text = Unformatted };
        Assert.False(plain.FormatsSql);
        plain.FormatSql();
        Assert.Equal(Unformatted, plain.Text);
    }

    [AvaloniaFact]
    public void P2018_FormatsAScriptWithCommentsAndBatches()
    {
        var window = CreateWindow();
        try
        {
            const string script =
                "-- Orders over 10 from active customers\n"
                + "select o.id, o.total, c.name from dbo.Orders o inner join dbo.Customers c on c.id = o.customer_id "
                + "where o.total > 10 and c.id in (select customer_id from dbo.Active) order by o.id;\n"
                + "go\n"
                + "if @@rowcount = 0 begin print 'none' end";
            var editor = OpenQueryEditor(window, script);

            SendChord(window, Key.K, Key.Q);

            Assert.Equal(
                "-- Orders over 10 from active customers\n"
                + "SELECT o.id,\n       o.total,\n       c.name\n"
                + "FROM dbo.Orders o\nINNER JOIN dbo.Customers c\n    ON c.id = o.customer_id\n"
                + "WHERE o.total > 10\n      AND c.id IN (\n          SELECT customer_id\n          FROM dbo.Active\n      )\n"
                + "ORDER BY o.id;\n"
                + "go\n"
                + "IF @@rowcount = 0\nBEGIN\n    PRINT 'none'\nEND",
                editor.Text);

            if (Environment.GetEnvironmentVariable("TSDM_CAPTURE_P63_SCREENSHOTS") is { Length: > 0 } screenshots)
            {
                foreach (var (theme, name) in new[] { (ThemeVariant.Light, "light"), (ThemeVariant.Dark, "dark") })
                {
                    window.RequestedThemeVariant = theme;
                    Flush(window);
                    using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
                    bitmap.Render(window);
                    bitmap.Save(Path.Combine(screenshots, $"P-63-formatted-{name}.png"), new PngBitmapEncoderOptions());
                }
            }
        }
        finally { window.Close(); }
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
}
