using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit.Rendering;
using Tsdm.App;
using Tsdm.Core;
using Xunit;

namespace Tsdm.UiTests;

public sealed class EditorOutliningTests
{
    private const string Script = """
        SELECT 0;
        BEGIN
            SELECT 1
            UNION ALL SELECT 2;
            SELECT 3;
        END;
        GO
        SELECT 4;
        SELECT 5;
        """;

    [AvaloniaFact]
    public async Task QE002_7_OutlineMarkerCollapsesBlockAndShowsHiddenCodeInTooltip()
    {
        var (window, editor) = await OpenEditor();
        try
        {
            var marker = Markers(editor)[1];
            Assert.Equal("Toggle Outlining Expansion", AutomationProperties.GetName(marker));
            var point = CenterIn(marker, window);
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
            Update(window);
            var fold = Assert.Single(editor.Outlining.Manager!.AllFoldings, fold => fold.IsFolded);
            Assert.Equal(Script, editor.Text);
            Assert.False(editor.CanUndo);

            var view = editor.TextArea.TextView;
            var line = view.GetVisualLine(2);
            Assert.Equal(6, line.LastDocumentLine.LineNumber);
            var column = line.GetVisualColumn(fold.StartOffset - line.FirstDocumentLine.Offset);
            var visual = line.GetVisualPosition(column, VisualYPosition.TextMiddle);
            var hover = view.TranslatePoint(visual - view.ScrollOffset + new Vector(1, 0), window)!.Value;
            ToolTip.SetShowDelay(view, 0);
            window.MouseMove(hover);
            Assert.True(ToolTip.GetIsOpen(view));
            Assert.Equal("\n    SELECT 1\n    UNION ALL SELECT 2;\n    SELECT 3;\nEND;", ToolTip.GetTip(view));

            point = CenterIn(Markers(editor)[1], window);
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
            Update(window);
            Assert.False(fold.IsFolded);
            Assert.Equal(2, view.GetVisualLine(2).LastDocumentLine.LineNumber);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE002_9_OutlineBoxesAppearOnBatchBlockAndMultilineStatementStartLines()
    {
        var (window, editor) = await OpenEditor();
        try
        {
            var view = editor.TextArea.TextView;
            var markerLines = Markers(editor).Select(marker =>
            {
                var center = CenterIn(marker, view);
                return view.GetVisualLineFromVisualTop(center.Y + view.VerticalOffset).FirstDocumentLine.LineNumber;
            });
            Assert.Equal([1, 2, 3, 7], markerLines);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE002_9_BatchWithTrailingBlankLineGetsAnOutlineMarker()
    {
        const string script = """
            SELECT 0;

            GO
            BEGIN
                SELECT 1
                UNION ALL SELECT 2;
            END;
            """;
        var (window, editor) = await OpenEditor(script);
        try
        {
            var view = editor.TextArea.TextView;
            var marker = Markers(editor)[0];
            var center = CenterIn(marker, view);
            Assert.Equal(1, view.GetVisualLineFromVisualTop(center.Y + view.VerticalOffset).FirstDocumentLine.LineNumber);

            var point = CenterIn(marker, window);
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
            Update(window);

            Assert.Equal(2, view.GetVisualLine(1).LastDocumentLine.LineNumber);
            Assert.Equal(3, view.GetVisualLine(3).FirstDocumentLine.LineNumber);
            Assert.Equal(script, editor.Text);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE002_7And9_BlockAndBatchOnSameLineCanBeCollapsedIndependently()
    {
        const string script = """
            BEGIN
                SELECT 1
                UNION ALL SELECT 2;
            END;
            SELECT 3;
            GO
            SELECT 4;
            """;
        var (window, editor) = await OpenEditor(script, expectedFolds: 4);
        try
        {
            var view = editor.TextArea.TextView;
            var marker = Markers(editor)[0];
            Assert.Equal("Choose outlining region", AutomationProperties.GetName(marker));
            ChooseRegion(marker, 0, "Collapse through line 4");

            var block = Assert.Single(editor.Outlining.Manager!.AllFoldings, fold => fold.IsFolded);
            var line = view.GetVisualLine(1);
            Assert.Equal(4, line.LastDocumentLine.LineNumber);
            Assert.Equal(5, view.GetVisualLine(5).FirstDocumentLine.LineNumber);
            var column = line.GetVisualColumn(block.StartOffset);
            var position = line.GetVisualPosition(column, VisualYPosition.TextMiddle);
            ToolTip.SetShowDelay(view, 0);
            window.MouseMove(view.TranslatePoint(position - view.ScrollOffset + new Vector(1, 0), window)!.Value);
            Assert.True(ToolTip.GetIsOpen(view));
            Assert.Equal("\n    SELECT 1\n    UNION ALL SELECT 2;\nEND;", ToolTip.GetTip(view));

            ChooseRegion(Markers(editor)[0], 1, "Collapse through line 5");
            Assert.Equal(5, view.GetVisualLine(1).LastDocumentLine.LineNumber);
            Assert.Equal(1, view.GetVisualLine(5).FirstDocumentLine.LineNumber);

            ChooseRegion(Markers(editor)[0], 1, "Expand through line 5");
            Assert.Equal(5, view.GetVisualLine(5).FirstDocumentLine.LineNumber);
            Assert.True(block.IsFolded);
            Assert.Equal(script, editor.Text);
            Assert.False(editor.CanUndo);
        }
        finally { window.Close(); }

        void ChooseRegion(Control marker, int index, string header)
        {
            var point = CenterIn(marker, window);
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
            var menu = Assert.IsType<ContextMenu>(marker.ContextMenu);
            Assert.True(menu.IsOpen);
            Assert.Equal(2, menu.Items.Count);
            var item = Assert.IsType<MenuItem>(menu.Items[index]);
            Assert.Equal(header, item.Header);
            item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            menu.Close();
            Update(window);
        }
    }

    [AvaloniaFact]
    public async Task QE002_OutliningCommandsAndSettingsControlTheActiveEditor()
    {
        var directory = Directory.CreateTempSubdirectory();
        var paths = new AppPaths(directory.FullName, directory.FullName, directory.FullName, directory.FullName);
        var settings = new SettingsStore(paths, _ => { });
        var window = new MainWindow(settings: settings) { OpenDisconnectedNewQuery = true };
        window.Show();
        try
        {
            window.Commands["NewQuery"].Execute(null);
            Update(window);
            var editor = window.GetVisualDescendants().OfType<QueryDocumentView>().Last().Editor;
            editor.Text = Script;
            editor.CaretOffset = editor.Document.GetLineByNumber(2).Offset;
            editor.TextArea.Focus();
            await WaitForOutlines(window, editor);

            window.KeyPress(Key.M, RawInputModifiers.Control, PhysicalKey.M, null);
            window.KeyPress(Key.M, RawInputModifiers.Control, PhysicalKey.M, null);
            Assert.True(editor.Outlining.Manager!.AllFoldings.ElementAt(1).IsFolded);

            window.Commands["ToggleAllOutlining"].Execute(null);
            Assert.All(editor.Outlining.Manager.AllFoldings, fold => Assert.False(fold.IsFolded));
            window.Commands["ToggleAllOutlining"].Execute(null);
            Assert.All(editor.Outlining.Manager.AllFoldings, fold => Assert.True(fold.IsFolded));

            window.Commands["StopOutlining"].Execute(null);
            Update(window);
            Assert.Empty(Markers(editor));
            Assert.Equal(Script, editor.Text);
            window.Commands["StartOutlining"].Execute(null);
            await WaitForOutlines(window, editor);
            Assert.All(editor.Outlining.Manager!.AllFoldings, fold => Assert.False(fold.IsFolded));

            settings.Set(SettingsStore.IntelliSenseOutlineStatements, false);
            Assert.Null(editor.Outlining.Manager);
            settings.Set(SettingsStore.IntelliSenseOutlineStatements, true);
            await WaitForOutlines(window, editor);

            settings.Set(SettingsStore.IntelliSenseMaxScriptSize, IntelliSenseMaximumScriptSize.Size100KB);
            editor.Text = Script + "\n-- " + new string('x', 102400);
            Assert.Null(editor.Outlining.Manager);
            editor.Text = Script;
            await WaitForOutlines(window, editor);
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task QE002_OutliningSurvivesUnparseableSqlAndRecoversWhenValidAgain()
    {
        var (window, editor) = await OpenEditor();
        try
        {
            editor.Text = "SELECT 1;\nCREATE PROCEDURE p AS\nBEGIN\nSELECT (";
            await WaitForOutlines(window, editor, expectedFolds: 1);

            editor.Text = "SELECT 'unterminated\nSELECT 1;";
            await WaitForOutlines(window, editor, expectedFolds: 1);

            editor.Text = Script;
            await WaitForOutlines(window, editor, expectedFolds: 4);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CaptureOutliningScreenshots(bool dark)
    {
        var directory = Environment.GetEnvironmentVariable("TSDM_CAPTURE_Q22_SCREENSHOTS");
        if (string.IsNullOrWhiteSpace(directory))
            return;

        var app = Application.Current!;
        var previousTheme = app.RequestedThemeVariant;
        app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        var window = new MainWindow { Width = 1100, Height = 650, OpenDisconnectedNewQuery = true };
        window.Show();
        try
        {
            window.Commands["NewQuery"].Execute(null);
            Update(window);
            var editor = window.GetVisualDescendants().OfType<QueryDocumentView>().Last().Editor;
            editor.Text = Script;
            editor.CaretOffset = editor.Document.GetLineByNumber(2).Offset;
            editor.TextArea.Focus();
            await WaitForOutlines(window, editor);
            Assert.True(window.Commands["ToggleOutlining"].CanExecute(null));
            window.Commands["ToggleOutlining"].Execute(null);
            Assert.True(editor.Outlining.Manager!.AllFoldings.ElementAt(1).IsFolded);
            Update(window);
            Directory.CreateDirectory(directory);
            using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
            bitmap.Render(window);
            bitmap.Save(Path.Combine(directory, $"Q-22-{(dark ? "dark" : "light")}.png"), new PngBitmapEncoderOptions());
        }
        finally
        {
            window.Close();
            app.RequestedThemeVariant = previousTheme;
        }
    }

    private static async Task<(Window Window, SqlEditor Editor)> OpenEditor(string script = Script, int expectedFolds = 4)
    {
        var editor = new SqlEditor(((DesktopApp)Application.Current!).Language) { Text = script };
        var window = new Window { Content = editor, Width = 650, Height = 350 };
        window.Show();
        try
        {
            await WaitForOutlines(window, editor, expectedFolds);
            return (window, editor);
        }
        catch
        {
            window.Close();
            throw;
        }
    }

    private static Point CenterIn(Control control, Visual target) =>
        control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), target)!.Value;

    private static Control[] Markers(SqlEditor editor) => [.. editor.OutliningMargin.GetVisualChildren().OfType<Control>()];

    private static async Task WaitForOutlines(Window window, SqlEditor editor, int expectedFolds = 4)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (editor.Outlining.Manager?.AllFoldings.Count() != expectedFolds)
            await Task.Delay(20, deadline.Token);
        Update(window);
    }

    private static void Update(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }
}
