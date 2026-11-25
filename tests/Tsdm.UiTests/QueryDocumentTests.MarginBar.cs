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
        var window = new MainWindow();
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
        var captureDir = Environment.GetEnvironmentVariable("TSDM_Q40_CAPTURE_DIR");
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

                if (!string.IsNullOrWhiteSpace(captureDir))
                {
                    using var bitmap = new RenderTargetBitmap(new PixelSize(1120, 730), new Vector(96, 96));
                    bitmap.Render(window);
                    Directory.CreateDirectory(captureDir);
                    bitmap.Save(Path.Combine(captureDir, filename), new PngBitmapEncoderOptions());
                }
            }
            finally
            {
                window.Close();
            }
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
