using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Avalonia.Controls;
using Dock.Model.Controls;
using Tsdm.App;
using Tsdm.Core;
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

    private const string Leading = "SELECT a\n     , b\nFROM t";

    [AvaloniaFact]
    public void P2018_2_CommaPlacementLeadingSettingPutsCommasAtLineStarts()
    {
        using var home = new TempHome();
        var window = CreateWindow(home.Settings);
        try
        {
            var editor = OpenQueryEditor(window, "select a, b from t");
            SendChord(window, Key.K, Key.Q);
            Assert.Equal("SELECT a,\n       b\nFROM t", editor.Text);

            // DLG-010 §7.2: the change applies at once, to the next format.
            home.Settings.Set(SqlFormatterSettings.CommaPlacement, SqlCommaPlacement.Leading);
            editor.Text = "select a, b from t";
            Flush(window);
            SendChord(window, Key.K, Key.Q);

            Assert.Equal(Leading, editor.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task P2018_3_EditorConfigCommaPlacementLeadingOverridesTheSetting()
    {
        using var home = new TempHome();
        home.Settings.Set(SqlFormatterSettings.CommaPlacement, SqlCommaPlacement.Trailing);
        var project = Directory.CreateDirectory(Path.Combine(home.Path, "project"));
        File.WriteAllText(Path.Combine(project.FullName, ".editorconfig"), "root = true\n\n[*.sql]\ncomma_placement = leading\n");
        var path = Path.Combine(project.FullName, "list.sql");
        File.WriteAllText(path, "select a, b from t");
        var window = CreateWindow(home.Settings);
        try
        {
            var editor = await OpenFileAsync(window, path);
            SendChord(window, Key.K, Key.Q);
            Assert.Equal(Leading, editor.Text);

            // An unsaved query in the same session still uses the setting.
            var untitled = OpenQueryEditor(window, "select a, b from t");
            SendChord(window, Key.K, Key.Q);
            Assert.Equal("SELECT a,\n       b\nFROM t", untitled.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task P2018_4_FormatOnSaveFormatsNamedFileBeforeWritingIt()
    {
        using var home = new TempHome();
        home.Settings.Set(SqlFormatterSettings.FormatOnSave, true);
        var path = Path.Combine(home.Path, "saved.sql");
        File.WriteAllText(path, "select 1");
        var window = CreateWindow(home.Settings);
        try
        {
            var editor = await OpenFileAsync(window, path);
            editor.Text = Unformatted;
            editor.Document.UndoStack.ClearAll();
            Flush(window);

            window.Commands["SaveDocument"].Execute(null);
            await WaitForSaveAsync(window, editor);

            Assert.Equal(Formatted, editor.Text);
            Assert.Equal(Formatted, File.ReadAllText(path));
            Assert.True(editor.Undo());
            Assert.Equal(Unformatted, editor.Text);
            Assert.False(editor.Document.UndoStack.CanUndo);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task P2018_4_WithFormatOnSaveOffSavingKeepsTheText()
    {
        using var home = new TempHome();
        var path = Path.Combine(home.Path, "kept.sql");
        File.WriteAllText(path, "select 1");
        var window = CreateWindow(home.Settings);
        try
        {
            var editor = await OpenFileAsync(window, path);
            editor.Text = Unformatted;
            Flush(window);

            window.Commands["SaveDocument"].Execute(null);
            await WaitForSaveAsync(window, editor);

            Assert.Equal(Unformatted, File.ReadAllText(path));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task P2018_4_EditorConfigFormatOnSaveAndSyntaxErrorsStillSave()
    {
        using var home = new TempHome();
        File.WriteAllText(Path.Combine(home.Path, ".editorconfig"), "root = true\n[*.sql]\nformat_on_save = true\n");
        var path = Path.Combine(home.Path, "broken.sql");
        File.WriteAllText(path, "select 1");
        var window = CreateWindow(home.Settings);
        try
        {
            var editor = await OpenFileAsync(window, path);
            const string broken = "select a,, from t where";
            editor.Text = broken;
            Flush(window);

            window.Commands["SaveDocument"].Execute(null);
            await WaitForSaveAsync(window, editor);

            Assert.Equal(broken, File.ReadAllText(path));
            Assert.Equal(broken, editor.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task P2018_4_FormatOnSaveCancelingEncodingDialogLeavesEditorUnchanged()
    {
        using var home = new TempHome();
        home.Settings.Set(SqlFormatterSettings.FormatOnSave, true);
        var path = Path.Combine(home.Path, "latin.sql");
        await File.WriteAllBytesAsync(path, [.. "SELECT '"u8, 0xE9, .. "';"u8]); // é in Windows-1252
        var window = CreateWindow(home.Settings);
        try
        {
            var editor = await OpenFileAsync(window, path);
            const string unformattedUnicode = "select a, N'日本' from t";
            editor.Text = unformattedUnicode;
            editor.Document.UndoStack.ClearAll();
            Flush(window);

            window.Commands["SaveDocument"].Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<DocumentFilePromptDialog>().Any());
            var dialog = Assert.Single(window.OwnedWindows.OfType<DocumentFilePromptDialog>());
            Assert.Equal("UnicodeSaveDialog", dialog.Name);
            var cancelButton = dialog.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "Cancel");
            cancelButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await WaitUntilAsync(window, () => !window.OwnedWindows.OfType<DocumentFilePromptDialog>().Any());

            Assert.Equal(unformattedUnicode, editor.Text);
            Assert.False(editor.Document.UndoStack.CanUndo);

            // Confirming the dialog proceeds to format and write as UTF-8 with BOM.
            window.Commands["SaveDocument"].Execute(null);
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<DocumentFilePromptDialog>().Any());
            var confirmDialog = Assert.Single(window.OwnedWindows.OfType<DocumentFilePromptDialog>());
            var yesButton = confirmDialog.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "Yes");
            yesButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            const string expectedFormatted = "SELECT a,\n       N'日本'\nFROM t";
            await WaitForSaveAsync(window, editor);

            Assert.Equal(expectedFormatted, editor.Text);
            var bytes = await File.ReadAllBytesAsync(path);
            Assert.Equal([0xEF, 0xBB, 0xBF], bytes[..3]);
            Assert.Equal(expectedFormatted, Encoding.UTF8.GetString(bytes[3..]));
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void CaptureSqlFormatterOptionsScreenshots(bool dark)
    {
        var screenshots = Environment.GetEnvironmentVariable("TSDM_CAPTURE_P64_SCREENSHOTS");
        if (string.IsNullOrWhiteSpace(screenshots))
            return;
        using var home = new TempHome();
        home.Settings.Set(SqlFormatterSettings.CommaPlacement, SqlCommaPlacement.Leading);
        home.Settings.Set(SqlFormatterSettings.FormatOnSave, true);
        var window = new MainWindow(settings: home.Settings)
        {
            Width = 1280,
            Height = 800,
            RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light
        };
        window.Show();
        try
        {
            window.Commands["Options"].Execute(null);
            Flush(window);
            var view = window.GetVisualDescendants().OfType<OptionsDocumentView>().Single();
            view.SelectCategory("sqlFormatter.formatting");
            Flush(window);
            using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
            bitmap.Render(window);
            bitmap.Save(Path.Combine(screenshots, $"P-64-options-{(dark ? "dark" : "light")}.png"), new PngBitmapEncoderOptions());
        }
        finally { window.Close(); }
    }

    private static async Task<SqlEditor> OpenFileAsync(MainWindow window, string path)
    {
        window.PickOpenFiles = async _ =>
            [Assert.IsAssignableFrom<IStorageFile>(await window.StorageProvider.TryGetFileFromPathAsync(path))];
        var existing = window.GetVisualDescendants().OfType<QueryDocumentView>().ToHashSet();
        window.Commands["OpenFileDisconnected"].Execute(null);
        await WaitUntilAsync(window, () => window.GetVisualDescendants().OfType<QueryDocumentView>().Any(view => !existing.Contains(view)));
        var editor = window.GetVisualDescendants().OfType<QueryDocumentView>()
            .Single(view => !existing.Contains(view)).Editor;
        editor.TextArea.Focus();
        Flush(window);
        return editor;
    }

    private static Document FindDocument(MainWindow window, SqlEditor editor)
    {
        var host = window.GetVisualDescendants().OfType<DockControl>().First();
        var factory = (ShellDockFactory)host.Factory!;
        var layout = (IRootDock)host.Layout!;
        return factory.GetOpenDocuments(layout)
            .Single(doc => doc.Content is QueryDocumentView view && ReferenceEquals(view.Editor, editor));
    }

    private static async Task WaitForSaveAsync(MainWindow window, SqlEditor editor)
    {
        var doc = FindDocument(window, editor);
        var state = Assert.IsType<QueryDocument>(doc.GetValue(QueryDocument.StateProperty));
        await WaitUntilAsync(window, () => !doc.IsModified && !state.IsSaving);
    }

    private static async Task WaitUntilAsync(MainWindow window, Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++)
        {
            Flush(window);
            await Task.Delay(20);
        }

        Flush(window);
        Assert.True(condition());
    }

    private sealed class TempHome : IDisposable
    {
        private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("tsdm-p64-");

        public TempHome()
        {
            var config = System.IO.Path.Combine(_directory.FullName, "config");
            Settings = new SettingsStore(new AppPaths(config, config, config, config), _ => { });
        }

        public string Path => _directory.FullName;

        public SettingsStore Settings { get; }

        public void Dispose() => _directory.Delete(recursive: true);
    }

    private static MainWindow CreateWindow(SettingsStore settings)
    {
        var window = new MainWindow(settings: settings) { OpenDisconnectedNewQuery = true };
        window.Show();
        Flush(window);
        return window;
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
