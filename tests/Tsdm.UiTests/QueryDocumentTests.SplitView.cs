using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

public partial class QueryDocumentTests
{
    [AvaloniaFact]
    public async Task QE001_14_DraggingSplitHandleShowsTwoSynchronizedViewsWithIndependentNavigation()
    {
        var directory = Directory.CreateTempSubdirectory("tsdm-split-");
        var path = Path.Combine(directory.FullName, "split.sql");
        await File.WriteAllBytesAsync(path, []);
        var window = new MainWindow { Width = 1000, Height = 640 };
        window.PickSaveFile = async _ =>
            Assert.IsAssignableFrom<IStorageFile>(await window.StorageProvider.TryGetFileFromPathAsync(path));
        window.Show();
        try
        {
            var tab = OpenQuery(window, FindDock(window));
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            var lines = Enumerable.Range(1, 120).Select(i => $"SELECT {i} AS RowNum -- line {i}");
            view.Editor.Text = string.Join("\n", lines);
            view.Editor.ChangeBar.Reset();
            view.Editor.Document.UndoStack.ClearAll();
            Update(window);

            // QE-001 §5: split handle sits above the vertical scrollbar with tooltip "Split".
            Assert.False(view.IsSplit);
            Assert.True(view.SplitHandle.IsVisible);
            Assert.False(view.SplitDivider.IsVisible);
            Assert.Equal("Split", ToolTip.GetTip(view.SplitHandle));
            Assert.Equal("Split editor", AutomationProperties.GetName(view.SplitHandle));
            Assert.Equal("Resize split editor panes", AutomationProperties.GetName(view.SplitDivider));

            // Drag the split handle down to the middle of the editor pane.
            var handleCenter = CenterInWindow(view.SplitHandle, window);
            var editorCenter = CenterInWindow(view.Editor, window);
            Drag(window, handleCenter, new Point(handleCenter.X, editorCenter.Y));

            Assert.True(view.IsSplit);
            Assert.False(view.SplitHandle.IsVisible);
            Assert.True(view.SplitDivider.IsVisible);
            var secondary = Assert.IsType<SqlEditor>(view.SecondaryEditor);
            Assert.True(secondary.IsVisible);
            Assert.Same(view.Editor.Document, secondary.Document);
            Assert.True(view.Editor.Bounds.Height >= EditorSplitLayout.MinPaneHeight);
            Assert.True(secondary.Bounds.Height >= EditorSplitLayout.MinPaneHeight);

            // Independent navigation: scroll and move caret in bottom pane while top pane stays at line 1.
            view.Editor.CaretOffset = 0;
            view.Editor.ScrollToLine(1);
            secondary.TextArea.Focus();
            secondary.GoToLine(100);
            Update(window);

            Assert.Equal(1, view.Editor.TextArea.Caret.Line);
            Assert.Equal(100, secondary.TextArea.Caret.Line);
            Assert.True(secondary.TextArea.TextView.VerticalOffset > view.Editor.TextArea.TextView.VerticalOffset + 100);

            // Bookmark on line 100 renders on both panes and shifts once (not twice) when inserting a line above.
            window.Commands["ToggleBookmark"].Execute(null);
            Update(window);
            Assert.NotNull(view.Editor.IndicatorMargin.GetBookmarkForLine(100));
            Assert.NotNull(secondary.IndicatorMargin.GetBookmarkForLine(100));

            // Edit in bottom pane synchronizes to top pane, updates ChangeBar in both panes, and shares Undo.
            var line100Offset = secondary.Document.GetLineByNumber(100).Offset;
            secondary.Document.Insert(line100Offset, "-- added above\n");
            Update(window);

            Assert.Contains("-- added above", view.Editor.Text, StringComparison.Ordinal);
            Assert.Equal(view.Editor.Text, secondary.Text);
            Assert.True(tab.IsModified);
            Assert.Equal(LineChange.Unsaved, view.Editor.ChangeBar.GetChange(100));
            Assert.Equal(LineChange.Unsaved, secondary.ChangeBar.GetChange(100));
            Assert.NotNull(view.Editor.IndicatorMargin.GetBookmarkForLine(101));
            Assert.NotNull(secondary.IndicatorMargin.GetBookmarkForLine(101));

            window.Commands["Undo"].Execute(null);
            Update(window);
            Assert.DoesNotContain("-- added above", view.Editor.Text, StringComparison.Ordinal);
            Assert.DoesNotContain("-- added above", secondary.Text, StringComparison.Ordinal);

            // Edit in top pane synchronizes to bottom pane, and saving turns both ChangeBars to Saved.
            view.Editor.Document.Insert(0, "-- header\n");
            Update(window);
            Assert.StartsWith("-- header\n", secondary.Text, StringComparison.Ordinal);
            Assert.Equal(LineChange.Unsaved, view.Editor.ChangeBar.GetChange(1));
            Assert.Equal(LineChange.Unsaved, secondary.ChangeBar.GetChange(1));

            Assert.True(await State(tab).SaveAsync());
            Assert.Equal(LineChange.Saved, view.Editor.ChangeBar.GetChange(1));
            Assert.Equal(LineChange.Saved, secondary.ChangeBar.GetChange(1));
        }
        finally
        {
            window.Close();
            directory.Delete(recursive: true);
        }
    }

    [AvaloniaFact]
    public async Task QE001_SplitView_MarginBarTracksActivePaneAndExecuteUsesFocusedPaneSelection()
    {
        var session = new FakeQuerySession();
        var window = new MainWindow
        {
            Width = 1000,
            Height = 640,
            ServerConnection = _ => Task.FromResult<IQuerySession>(session)
        };
        window.Show();
        try
        {
            var tab = OpenQuery(window, FindDock(window));
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            view.Editor.Text = "SELECT 1;\nSELECT 2;\nSELECT 3;";
            view.SetSplit(true, 0.5);
            Update(window);

            var secondary = Assert.IsType<SqlEditor>(view.SecondaryEditor);
            var caretLabel = MarginControl<TextBlock>(view, "MarginCaret");
            var selectionLabel = MarginControl<TextBlock>(view, "MarginSelection");
            var zoomButton = MarginControl<DropDownButton>(view, "MarginZoom");

            // Focus top pane at line 1 col 3.
            view.Editor.TextArea.Focus();
            view.Editor.CaretOffset = 2;
            Update(window);
            Assert.Same(view.Editor, view.ActiveEditor);
            Assert.Equal("Ln: 1  Ch: 3", caretLabel.Text);

            // Focus bottom pane, select line 2 ("SELECT 2;"), and verify MarginBar + Execute use bottom pane.
            secondary.TextArea.Focus();
            var line2 = secondary.Document.GetLineByNumber(2);
            secondary.Select(line2.Offset, line2.Length);
            Update(window);

            Assert.Same(secondary, view.ActiveEditor);
            Assert.Equal("Ln: 2  Ch: 10", caretLabel.Text);
            Assert.True(selectionLabel.IsVisible);
            Assert.Equal("(9 chars, 1 lines)", selectionLabel.Text);

            await State(tab).ExecuteAsync();
            Assert.Equal(["SELECT 2;"], session.Sent);

            // Zoom and view options synchronize between both split panes.
            secondary.ZoomPercent = 150;
            Update(window);
            Assert.Equal(150, view.Editor.ZoomPercent);
            Assert.Equal("150 %", zoomButton.Content);

            secondary.ToggleWordWrap();
            Update(window);
            Assert.True(view.Editor.WordWrap);
            Assert.True(secondary.WordWrap);

            secondary.ToggleWhitespace();
            Update(window);
            Assert.True(view.Editor.ShowWhitespace);
            Assert.True(secondary.ShowWhitespace);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task QE001_SplitView_F6AndShiftF6CycleEditorPanesAndResults()
    {
        var window = new MainWindow
        {
            Width = 1000,
            Height = 640,
            ServerConnection = _ => Task.FromResult<IQuerySession>(new FakeQuerySession
            {
                OnExecute = receive =>
                {
                    receive(new BatchEvent.Columns(0, [new ResultColumn("Value", "int", false)]));
                    receive(new BatchEvent.Row(0, ["42"]));
                    return Task.CompletedTask;
                }
            })
        };
        window.Show();
        try
        {
            var tab = OpenQuery(window, FindDock(window));
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            view.Editor.Text = "SELECT 42;";
            view.Editor.TextArea.Focus();
            Update(window);

            // Unsplit without results: NextPane / PreviousPane disabled.
            Assert.False(window.Commands["NextPane"].CanExecute(null));
            Assert.False(window.Commands["PreviousPane"].CanExecute(null));

            // Split without results: F6 cycles between top and bottom editor panes.
            view.SetSplit(true, 0.5);
            Update(window);
            var secondary = Assert.IsType<SqlEditor>(view.SecondaryEditor);
            Assert.True(window.Commands["NextPane"].CanExecute(null));
            Assert.True(window.Commands["PreviousPane"].CanExecute(null));
            Assert.True(view.Editor.TextArea.IsFocused);

            window.KeyPressQwerty(PhysicalKey.F6, RawInputModifiers.None);
            Update(window);
            Assert.True(secondary.TextArea.IsFocused);

            window.KeyPressQwerty(PhysicalKey.F6, RawInputModifiers.None);
            Update(window);
            Assert.True(view.Editor.TextArea.IsFocused);

            // With results visible: F6 cycles Top -> Bottom -> Results -> Top; Shift+F6 reverses.
            await State(tab).ExecuteAsync();
            Update(window);
            Assert.True(view.ResultsVisible);
            view.Editor.TextArea.Focus();
            Update(window);

            window.KeyPressQwerty(PhysicalKey.F6, RawInputModifiers.None);
            Update(window);
            Assert.True(secondary.TextArea.IsFocused);

            window.KeyPressQwerty(PhysicalKey.F6, RawInputModifiers.None);
            Update(window);
            Assert.False(view.Editor.TextArea.IsFocused);
            Assert.False(secondary.TextArea.IsFocused);
            Assert.True(view.ResultsPane.IsKeyboardFocusWithin);

            window.KeyPressQwerty(PhysicalKey.F6, RawInputModifiers.None);
            Update(window);
            Assert.True(view.Editor.TextArea.IsFocused);

            // Shift+F6 reverses: Top -> Results -> Bottom -> Top.
            window.KeyPressQwerty(PhysicalKey.F6, RawInputModifiers.Shift);
            Update(window);
            Assert.True(view.ResultsPane.IsKeyboardFocusWithin);

            window.KeyPressQwerty(PhysicalKey.F6, RawInputModifiers.Shift);
            Update(window);
            Assert.True(secondary.TextArea.IsFocused);

            window.KeyPressQwerty(PhysicalKey.F6, RawInputModifiers.Shift);
            Update(window);
            Assert.True(view.Editor.TextArea.IsFocused);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void QE001_SplitView_WindowSplitTabDividerResizeDragToTopAndDoubleClick()
    {
        var window = new MainWindow { Width = 1000, Height = 640 };
        window.Show();
        try
        {
            var tab = OpenQuery(window, FindDock(window));
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            view.Editor.Text = string.Join("\n", Enumerable.Range(1, 80).Select(i => $"SELECT {i};"));
            Update(window);

            // Micro-drag within the collapse threshold does not split.
            var handleCenter = CenterInWindow(view.SplitHandle, window);
            Drag(window, handleCenter, handleCenter + new Point(0, 6));
            Assert.False(view.IsSplit);

            // Window ▸ Split Tab toggles split on (50/50) and off.
            Assert.True(window.Commands["SplitTab"].CanExecute(null));
            window.Commands["SplitTab"].Execute(null);
            Update(window);
            Assert.True(view.IsSplit);
            Assert.Equal(EditorSplitLayout.DefaultRatio, view.SplitRatio, precision: 2);

            // Dragging the split divider downward grows the top pane and shrinks the bottom pane.
            var beforeTopHeight = view.Editor.Bounds.Height;
            var dividerCenter = CenterInWindow(view.SplitDivider, window);
            Drag(window, dividerCenter, dividerCenter + new Point(0, 80));
            Assert.True(view.IsSplit);
            Assert.True(view.Editor.Bounds.Height > beforeTopHeight + 40);

            // Keyboard Up/Down on the focused divider adjusts the split ratio.
            var ratioBeforeKey = view.SplitRatio;
            Assert.True(view.SplitDivider.Focus());
            Update(window);
            window.KeyPressQwerty(PhysicalKey.ArrowUp, RawInputModifiers.None);
            Update(window);
            Assert.True(view.SplitRatio < ratioBeforeKey);

            // Dragging the divider to the top removes the split and preserves the bottom pane's caret.
            var secondary = Assert.IsType<SqlEditor>(view.SecondaryEditor);
            secondary.GoToLine(50);
            Update(window);
            var dividerNow = CenterInWindow(view.SplitDivider, window);
            var editorTop = view.Editor.TranslatePoint(new Point(0, 2), window)!.Value;
            Drag(window, dividerNow, new Point(dividerNow.X, editorTop.Y));
            Assert.False(view.IsSplit);
            Assert.True(view.SplitHandle.IsVisible);
            Assert.Equal(50, view.Editor.TextArea.Caret.Line);

            // Double-clicking the split handle splits, and double-clicking the divider unsplits (QE-002 §7).
            var handlePoint = CenterInWindow(view.SplitHandle, window);
            DoubleClick(window, handlePoint);
            Assert.True(view.IsSplit);

            var dividerPoint = CenterInWindow(view.SplitDivider, window);
            DoubleClick(window, dividerPoint);
            Assert.False(view.IsSplit);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(false, "Q-27-light.png")]
    [InlineData(true, "Q-27-dark.png")]
    public async Task QE001_SplitView_RendersInLightAndDarkThemes(bool dark, string filename)
    {
        var window = new MainWindow
        {
            Width = 1120,
            Height = 730,
            RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light,
            ServerConnection = _ => Task.FromResult<IQuerySession>(new FakeQuerySession
            {
                OnExecute = receive =>
                {
                    receive(new BatchEvent.Columns(0, [
                        new ResultColumn("OrderId", "int", false),
                        new ResultColumn("Customer", "nvarchar", false),
                        new ResultColumn("Total", "decimal", false)
                    ]));
                    receive(new BatchEvent.Row(0, ["1042", "Northwind Roasters", "248.50"]));
                    receive(new BatchEvent.Row(0, ["1043", "Cascara Supply", "910.00"]));
                    return Task.CompletedTask;
                }
            })
        };
        window.Show();
        try
        {
            var tab = OpenQuery(window, FindDock(window));
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            var scriptLines = new List<string>
            {
                "-- Order summary query (top pane: CTE definition)",
                "WITH ActiveOrders AS (",
                "    SELECT o.OrderId, c.Name AS Customer, o.Total",
                "    FROM dbo.Orders AS o",
                "    INNER JOIN dbo.Customers AS c ON c.CustomerId = o.CustomerId",
                "    WHERE o.Status = 'Open'",
                ")"
            };
            for (var i = 1; i <= 35; i++)
                scriptLines.Add($"-- Intermediate transformation step {i}");
            scriptLines.Add("-- Bottom pane: final projection");
            scriptLines.Add("SELECT OrderId, Customer, Total");
            scriptLines.Add("FROM ActiveOrders");
            scriptLines.Add("ORDER BY Total DESC;");

            view.Editor.Text = string.Join("\n", scriptLines);
            view.Editor.ChangeBar.Reset();
            view.Editor.Document.Replace(0, 2, "--");
            await State(tab).ExecuteAsync();

            view.SetSplit(true, 0.5);
            Update(window);

            var secondary = Assert.IsType<SqlEditor>(view.SecondaryEditor);
            view.Editor.ScrollToLine(1);
            view.Editor.CaretOffset = view.Editor.Document.GetLineByNumber(3).Offset + 4;
            secondary.GoToLine(scriptLines.Count - 2);
            Update(window);

            Assert.True(view.IsSplit);
            Assert.True(secondary.IsVisible);
            Assert.True(view.SplitDivider.IsVisible);

            CaptureSplitView(window, filename);
        }
        finally
        {
            window.Close();
        }
    }

    private static Point CenterInWindow(Control control, Window window)
    {
        var point = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window);
        Assert.NotNull(point);
        return point.Value;
    }

    private static void Drag(MainWindow window, Point start, Point end)
    {
        window.MouseDown(start, MouseButton.Left);
        window.MouseMove(end, RawInputModifiers.LeftMouseButton);
        window.MouseUp(end, MouseButton.Left);
        Update(window);
    }

    private static void DoubleClick(MainWindow window, Point point)
    {
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Update(window);
    }

    private static void CaptureSplitView(MainWindow window, string filename)
    {
        var captureDir = Environment.GetEnvironmentVariable("TSDM_Q27_CAPTURE_DIR");
        if (string.IsNullOrWhiteSpace(captureDir))
            return;

        using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
        bitmap.Render(window);
        Directory.CreateDirectory(captureDir);
        bitmap.Save(Path.Combine(captureDir, filename), new PngBitmapEncoderOptions());
    }
}
