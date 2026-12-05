using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Dock.Controls.ProportionalStackPanel;
using Dock.Model.Avalonia.Controls;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

public partial class QueryDocumentTests
{
    [AvaloniaFact]
    public async Task QE002_10_MarginShowsCaretSelectionIndentationLineEndingsAndEncoding()
    {
        var directory = Directory.CreateTempSubdirectory("tsdm-margin-");
        var path = Path.Combine(directory.FullName, "mixed.sql");
        const string sql = "SELECT 'café';\r\n    SELECT 2;\nSELECT 3;";
        await File.WriteAllBytesAsync(path, TextFileEncoding.Windows1252.CreateEncoding().GetBytes(sql));
        // Keep the mixed endings: DLG-010 "Check for consistent line endings on load" would prompt first.
        var settings = new SettingsStore(new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName), _ => { });
        settings.Set(SettingsStore.DocumentsCheckLineEndings, false);
        var window = new MainWindow(settings: settings);
        window.PickOpenFiles = async _ =>
            [Assert.IsAssignableFrom<IStorageFile>(await window.StorageProvider.TryGetFileFromPathAsync(path))];
        window.Show();
        try
        {
            var dock = FindDock(window);
            var firstTab = OpenQuery(window, dock);
            var first = Assert.IsType<QueryDocumentView>(firstTab.Content);
            Assert.Equal("Ln: 1  Ch: 1", MarginControl<TextBlock>(first, "MarginCaret").Text);
            Assert.Equal("TABS", MarginControl<TextBlock>(first, "MarginIndentation").Text);
            Assert.Equal("LF", MarginControl<Button>(first, "MarginLineEnding").Content);
            Assert.Equal("UTF-8 with BOM", MarginControl<Button>(first, "MarginEncoding").Content);
            Assert.False(MarginControl<TextBlock>(first, "MarginSelection").IsVisible);

            window.Commands["OpenFileDisconnected"].Execute(null);
            await WaitUntilAsync(window, () => dock.VisibleDockables?.Count == 2);
            var fileTab = Assert.IsType<Document>(dock.ActiveDockable);
            var file = Assert.IsType<QueryDocumentView>(fileTab.Content);
            var editor = file.Editor;
            editor.CaretOffset = editor.Document.GetLineByNumber(2).Offset + 4;
            Assert.Equal("Ln: 2  Ch: 5", MarginControl<TextBlock>(file, "MarginCaret").Text);
            editor.Select(0, editor.Document.GetLineByNumber(3).Offset);
            Update(window);

            Assert.Equal("Ln: 3  Ch: 1", MarginControl<TextBlock>(file, "MarginCaret").Text);
            var selection = MarginControl<TextBlock>(file, "MarginSelection");
            Assert.True(selection.IsVisible);
            Assert.Equal("(30 chars, 2 lines)", selection.Text);
            Assert.Equal("SPC", MarginControl<TextBlock>(file, "MarginIndentation").Text);
            Assert.Equal("MIXED", MarginControl<Button>(file, "MarginLineEnding").Content);
            Assert.Equal("Windows 1252", MarginControl<Button>(file, "MarginEncoding").Content);

            editor.TextArea.ClearSelection();
            Assert.False(selection.IsVisible);
            editor.Document.Replace(editor.Document.GetLineByNumber(2).Offset, 4, "\t");
            Assert.Equal("TABS", MarginControl<TextBlock>(file, "MarginIndentation").Text);
            Assert.True(await State(fileTab).SaveAsync());
            Assert.Equal("CRLF", MarginControl<Button>(file, "MarginLineEnding").Content);

            // Changes in one query must not carry into the other when it becomes active again.
            dock.ActiveDockable = firstTab;
            Update(window);
            Assert.Equal("Ln: 1  Ch: 1", MarginControl<TextBlock>(first, "MarginCaret").Text);
            Assert.Equal("UTF-8 with BOM", MarginControl<Button>(first, "MarginEncoding").Content);
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaTheory]
    [InlineData(false, "Q-40-narrow-light.png")]
    [InlineData(true, "Q-40-narrow-dark.png")]
    public void QE002_10_MarginFormatControlsStayReachableWhileResizingWithSelection(bool dark, string filename)
    {
        var window = new MainWindow
        {
            Width = 800,
            Height = 500,
            RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light
        };
        window.Show();
        try
        {
            var tab = OpenQuery(window, FindDock(window));
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            view.Editor.Text = $"SELECT '{new string('x', 1000)}';";
            view.Editor.Select(0, view.Editor.Document.TextLength);
            Update(window);
            var singleRowHeight = view.MarginBar.Bounds.Height;

            var divider = Assert.Single(window.GetVisualDescendants().OfType<ProportionalStackPanelSplitter>());
            var originalWidth = view.MarginBar.Bounds.Width;
            ResizeEditorTo(397);

            Assert.InRange(view.MarginBar.Bounds.Width, 394, 400);
            var selection = MarginControl<TextBlock>(view, "MarginSelection");
            Assert.True(selection.IsVisible);
            Assert.Equal("(1010 chars, 1 lines)", selection.Text);

            var lineEndings = MarginControl<Button>(view, "MarginLineEnding");
            var encoding = MarginControl<Button>(view, "MarginEncoding");
            Assert.Equal("LF", lineEndings.Content);
            Assert.Equal("UTF-8 with BOM", encoding.Content);
            var caret = MarginControl<TextBlock>(view, "MarginCaret");
            var indentation = MarginControl<TextBlock>(view, "MarginIndentation");
            foreach (var cell in new Control[] { caret, selection, indentation, lineEndings, encoding })
            {
                var topLeft = cell.TranslatePoint(default, view.MarginBar)!.Value;
                var cellBounds = new Rect(topLeft, cell.Bounds.Size);
                Assert.True(cellBounds.Width > 0 && cellBounds.Height > 0);
                Assert.True(new Rect(view.MarginBar.Bounds.Size).Contains(cellBounds),
                    $"{cell.Name} is clipped at {cellBounds} in a {view.MarginBar.Bounds.Size} margin.");
            }
            CaptureMargin(window, filename);

            ClickMarginControl(window, lineEndings);
            var flyout = Assert.IsType<MenuFlyout>(lineEndings.Flyout);
            Assert.True(flyout.IsOpen);
            flyout.Hide();
            Update(window);
            ClickMarginControl(window, encoding);
            var dialog = Assert.Single(window.OwnedWindows.OfType<AdvancedSaveOptionsDialog>());
            ClickDialogButton(dialog, "CancelButton");

            ResizeEditorTo(originalWidth);
            Assert.InRange(view.MarginBar.Bounds.Width, originalWidth - 2, originalWidth + 2);
            Assert.Equal(singleRowHeight, view.MarginBar.Bounds.Height);

            void ResizeEditorTo(double width)
            {
                var start = divider.TranslatePoint(divider.Bounds.Center - divider.Bounds.Position, window)!.Value;
                var end = start + new Point(view.MarginBar.Bounds.Width - width, 0);
                window.MouseDown(start, MouseButton.Left);
                window.MouseMove(end, RawInputModifiers.LeftMouseButton);
                window.MouseUp(end, MouseButton.Left);
                Update(window);
            }
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task QE002_MarginCommandsUseEditorZoomNavigationAndFileFormat()
    {
        var directory = Directory.CreateTempSubdirectory("tsdm-margin-save-");
        var path = Path.Combine(directory.FullName, "converted.sql");
        await File.WriteAllBytesAsync(path, []);
        var window = new MainWindow();
        window.PickSaveFile = async _ =>
            Assert.IsAssignableFrom<IStorageFile>(await window.StorageProvider.TryGetFileFromPathAsync(path));
        window.Show();
        try
        {
            var tab = OpenQuery(window, FindDock(window));
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            var editor = view.Editor;
            editor.Text = $"SELECT 1;\nSELECT '{new string('x', 250)}';";
            Update(window);

            var zoom = MarginControl<DropDownButton>(view, "MarginZoom");
            var presets = Assert.IsType<MenuFlyout>(zoom.Flyout).Items.OfType<MenuItem>().ToArray();
            Assert.Equal(EditorZoom.Presets.Select(EditorZoom.FormatPercent), presets.Select(item => item.Header));
            presets.Single(item => Equals("150 %", item.Header)).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Assert.Equal(150, editor.ZoomPercent);
            Assert.Equal("150 %", zoom.Content);
            editor.ZoomIn();
            Assert.Equal("160 %", zoom.Content);

            var scrollBar = MarginControl<ScrollBar>(view, "MarginHorizontalScrollBar");
            Update(window);
            Assert.True(scrollBar.Maximum > 0);
            scrollBar.Value = scrollBar.Maximum / 2;
            Update(window);
            Assert.Equal(scrollBar.Value, editor.TextArea.TextView.HorizontalOffset);
            var scrollViewer = Assert.Single(editor.GetVisualDescendants().OfType<ScrollViewer>(),
                control => control.Name == "PART_ScrollViewer");
            scrollViewer.Offset = new Vector(0, scrollViewer.Offset.Y);
            Update(window);
            Assert.Equal(0, scrollBar.Value);

            var caret = MarginControl<TextBlock>(view, "MarginCaret");
            ClickMarginControl(window, caret);
            Assert.Empty(window.OwnedWindows);
            ClickMarginControl(window, caret);
            var goTo = Assert.Single(window.OwnedWindows.OfType<GoToLineDialog>());
            goTo.LineNumberInput.Text = "2";
            goTo.OkButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Update(window);
            Assert.Equal("Ln: 2  Ch: 1", caret.Text);

            var lineEndings = MarginControl<Button>(view, "MarginLineEnding");
            ClickMarginControl(window, lineEndings);
            var lineEndingMenu = Assert.IsType<MenuFlyout>(lineEndings.Flyout);
            Assert.True(lineEndingMenu.IsOpen);
            var lineEndingChoices = lineEndingMenu.Items.OfType<MenuItem>().ToArray();
            Assert.Equal(["Convert to CRLF", "Convert to LF"], lineEndingChoices.Select(item => item.Header));
            lineEndingChoices[0].Command!.Execute(null);
            lineEndingMenu.Hide();
            Assert.Equal("CRLF", lineEndings.Content);

            var encoding = MarginControl<Button>(view, "MarginEncoding");
            ClickMarginControl(window, encoding);
            var options = Assert.Single(window.OwnedWindows.OfType<AdvancedSaveOptionsDialog>());
            var encodingBox = Assert.Single(options.GetVisualDescendants().OfType<ComboBox>(),
                control => control.Name == "EncodingComboBox");
            encodingBox.SelectedIndex = 1;
            ClickDialogButton(options, "OkButton");
            Update(window);
            Assert.Equal("UTF-8", encoding.Content);

            Assert.True(await State(tab).SaveAsync());
            Assert.True(encoding.IsEnabled);
            Assert.Equal(Encoding.UTF8.GetBytes(editor.Text.ReplaceLineEndings("\r\n")),
                await File.ReadAllBytesAsync(path));
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task QE002_MarginRendersAboveResultsInBothThemes()
    {
        foreach (var (variant, filename) in new[]
                 {
                     (ThemeVariant.Light, "Q-40-light.png"),
                     (ThemeVariant.Dark, "Q-40-dark.png")
                 })
        {
            var window = new MainWindow
            {
                Width = 1120,
                Height = 730,
                RequestedThemeVariant = variant,
                ServerConnection = _ => Task.FromResult<IQuerySession>(new FakeQuerySession
                {
                    OnExecute = receive =>
                    {
                        receive(new BatchEvent.Columns(0, [new ResultColumn("Product", "nvarchar", false),
                            new ResultColumn("Units", "int", false)]));
                        receive(new BatchEvent.Row(0, ["Cascara Tea", "12"]));
                        receive(new BatchEvent.Row(0, ["Cold Brew", "9"]));
                        return Task.CompletedTask;
                    }
                })
            };
            window.Show();
            try
            {
                var tab = OpenQuery(window, FindDock(window));
                var view = Assert.IsType<QueryDocumentView>(tab.Content);
                view.Editor.Text = """
                    -- Inventory for the next order
                    SELECT Product, Units
                        FROM dbo.Inventory
                        ORDER BY Units DESC;
                    """;
                await State(tab).ExecuteAsync();
                view.Editor.CaretOffset = view.Editor.Document.GetLineByNumber(3).Offset + 4;
                view.Editor.Select(view.Editor.Document.GetLineByNumber(3).Offset,
                    view.Editor.Document.GetLineByNumber(3).Length + 1 + view.Editor.Document.GetLineByNumber(4).Length);
                Update(window);

                Assert.True(view.ResultsVisible);
                Assert.InRange(view.MarginBar.Bounds.Height, 20, 21);
                var marginBottom = view.MarginBar.TranslatePoint(new Point(0, view.MarginBar.Bounds.Height), view);
                Assert.Equal(view.Splitter.Bounds.Top, marginBottom!.Value.Y, precision: 1);
                Assert.Equal("Analysis unavailable", MarginControl<TextBlock>(view, "MarginIssues").Text);

                CaptureMargin(window, filename);
            }
            finally
            {
                window.Close();
            }
        }
    }

    private static void CaptureMargin(MainWindow window, string filename)
    {
        var captureDir = Environment.GetEnvironmentVariable("TSDM_Q40_CAPTURE_DIR");
        if (string.IsNullOrWhiteSpace(captureDir))
            return;

        using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
        bitmap.Render(window);
        Directory.CreateDirectory(captureDir);
        bitmap.Save(Path.Combine(captureDir, filename), new PngBitmapEncoderOptions());
    }

    [AvaloniaFact]
    public void Q42_EditAdvancedSetEolIndentationEncoding_UpdateDocumentMarginAndMenuChecks()
    {
        var directory = Directory.CreateTempSubdirectory("tsdm-q42-");
        var settings = new SettingsStore(new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName), _ => { });
        var window = new MainWindow(settings: settings);
        window.Show();
        try
        {
            var dock = FindDock(window);
            var tab = OpenQuery(window, dock);
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            var editor = view.Editor;
            editor.Text = "SELECT 1\n\tFROM t\n  \tWHERE x = 1";
            editor.Focus();
            Update(window);

            var menuBar = Assert.Single(window.GetVisualDescendants().OfType<ShellMenu>());
            var editMenu = Assert.Single(menuBar.GetVisualDescendants().OfType<MenuItem>(), m => m.Name == "EditMenu");
            var advanced = Assert.Single(editMenu.Items.OfType<MenuItem>(), m => m.Name == "AdvancedMenu");
            MenuItem[] Items(string branch) =>
                Assert.Single(advanced.Items.OfType<MenuItem>(), m => m.Name == branch).Items.OfType<MenuItem>().ToArray();
            var formatItems = Items("EndOfLineMenu").Concat(Items("IndentationMenu")).Concat(Items("EncodingMenu")).ToArray();
            Assert.Equal(["CrLf", "Lf", "Tabs", "Spaces", "Utf8Bom", "Utf8", "Utf16Le", "Utf16Be", "Windows1252"],
                formatItems.Select(item => item.Name));
            Assert.All(formatItems, item => Assert.Equal(MenuItemToggleType.Radio, item.ToggleType));
            string[] Checked()
            {
                menuBar.SyncFormatState();
                return formatItems.Where(item => item.IsChecked).Select(item => item.Name!).ToArray();
            }

            Assert.Equal(["Lf", "Tabs", "Utf8Bom"], Checked());
            Assert.Equal("TABS", MarginControl<TextBlock>(view, "MarginIndentation").Text);

            // Set Indentation ▸ Spaces converts the leading whitespace in one undo step.
            Assert.True(window.Commands["Spaces"].CanExecute(null));
            window.Commands["Spaces"].Execute(null);
            Update(window);
            Assert.Equal("SELECT 1\n    FROM t\n    WHERE x = 1", editor.Text);
            Assert.True(editor.Options.ConvertTabsToSpaces);
            Assert.Equal("SPC", MarginControl<TextBlock>(view, "MarginIndentation").Text);
            Assert.Equal(["Lf", "Spaces", "Utf8Bom"], Checked());
            editor.Undo();
            Assert.Equal("SELECT 1\n\tFROM t\n  \tWHERE x = 1", editor.Text);
            editor.Redo();

            // The choice stays with the document when editor settings change and carries into a split pane.
            settings.Set(SettingsStore.EditorTabSize, 2);
            Update(window);
            Assert.True(editor.EditorOptions.InsertSpaces);
            window.Commands["SplitTab"].Execute(null);
            Update(window);
            Assert.True(Assert.IsType<SqlEditor>(view.SecondaryEditor).EditorOptions.InsertSpaces);

            editor.Focus();
            Update(window);
            window.Commands["Tabs"].Execute(null);
            Update(window);
            Assert.Equal("SELECT 1\n\t\tFROM t\n\t\tWHERE x = 1", editor.Text);
            Assert.False(view.SecondaryEditor!.EditorOptions.InsertSpaces);
            Assert.Equal("TABS", MarginControl<TextBlock>(view, "MarginIndentation").Text);

            // Set End of Line Sequence and Set Encoding change the save format and mark the document modified.
            window.Commands["CrLf"].Execute(null);
            window.Commands["Utf16Le"].Execute(null);
            Update(window);
            Assert.Equal("CRLF", MarginControl<Button>(view, "MarginLineEnding").Content);
            Assert.Equal("UTF-16 LE", MarginControl<Button>(view, "MarginEncoding").Content);
            Assert.Equal(["CrLf", "Tabs", "Utf16Le"], Checked());
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    private static T MarginControl<T>(QueryDocumentView view, string name) where T : Control =>
        Assert.Single(view.MarginBar.GetVisualDescendants().OfType<T>(), control => control.Name == name);

    private static void ClickMarginControl(MainWindow window, Control control)
    {
        var center = control.TranslatePoint(control.Bounds.Center - control.Bounds.Position, window);
        Assert.NotNull(center);
        window.MouseDown(center.Value, MouseButton.Left);
        window.MouseUp(center.Value, MouseButton.Left);
        Update(window);
    }
}
