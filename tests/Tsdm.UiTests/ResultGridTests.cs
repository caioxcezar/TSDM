using System.Diagnostics;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

/// <summary>R-01: virtualized results grid (RS-001 §4, §7, §11).</summary>
public sealed class ResultGridTests : IDisposable
{
    private readonly DirectoryInfo _cache = Directory.CreateTempSubdirectory();

    public void Dispose() => _cache.Delete(recursive: true);

    /// <summary>Renders <paramref name="grid"/> once so its surface records the frame.</summary>
    internal static void Draw(ResultGrid grid)
    {
        var size = grid.Surface.Bounds.Size;
        using var bitmap = new RenderTargetBitmap(new PixelSize(Math.Max(1, (int)size.Width), Math.Max(1, (int)size.Height)));
        bitmap.Render(grid.Surface);
    }

    [AvaloniaFact]
    public void RS001_ResultSet_ShowsHeaderRowNumberedRowHeaderFromOneAndThinGridLines()
    {
        var (window, grid) = Show(["CustomerId", "Name"], [["1", "Orlando"], ["2", "Keith"], ["3", null]]);
        try
        {
            var surface = grid.Surface;
            var texts = surface.LastFrameTexts;
            Assert.Equal(["CustomerId", "Name"], Texts(texts, text => text.Cell.Row == -1));
            Assert.All(texts.Where(text => text.Cell.Row == -1), text => Assert.Equal(0, text.Bounds.Y));
            Assert.All(texts.Where(text => text.Cell.Row == -1), text => Assert.Equal(19, text.Bounds.Height));

            var numbers = texts.Where(text => text.Cell.Column == -1).ToList();
            Assert.Equal(["1", "2", "3"], numbers.Select(text => text.Text));
            Assert.All(numbers, text => Assert.Equal(0, text.Bounds.X));
            Assert.Equal([19.0, 38, 57], numbers.Select(text => text.Bounds.Y));
            Assert.Equal(["1", "Orlando", "2", "Keith", "3", "NULL"], Texts(texts, text => text.Cell is { Row: >= 0, Column: >= 0 }));

            // Thin lines: one pixel, between every row and column, in the theme's line color.
            Assert.All(surface.LastFrameLines, line => Assert.Equal(1, line.Thickness));
            var horizontal = surface.LastFrameLines.Where(line => line.Start.Y == line.End.Y).Select(line => line.Start.Y + 0.5).Distinct();
            Assert.Equal([19.0, 38, 57, 76], horizontal.Order());
            double right = surface.Layout.RowHeaderWidth + surface.Layout.ColumnsWidth;
            var vertical = surface.LastFrameLines.Where(line => line.Start.X == line.End.X).Select(line => line.Start.X + 0.5).Distinct();
            Assert.Contains(Math.Round(surface.Layout.RowHeaderWidth), vertical);
            Assert.Contains(Math.Round(right), vertical);
            Assert.True(window.TryFindResource("BorderBrush", window.ActualThemeVariant, out var border));
            Assert.Equal(((ISolidColorBrush)border!).Color, ((ISolidColorBrush)surface.GridLineBrush!).Color);
            // The grid does not stretch the last column (RS-001 §4).
            Assert.True(right < surface.Bounds.Width);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void RS001_EmptyResultSet_ShowsHeaderRowOnly()
    {
        var (window, grid) = Show(["OrderId", "Total"], []);
        try
        {
            Assert.Equal(0, grid.RowCount);
            Assert.Null(grid.Surface.CurrentCell);
            Assert.Equal(["OrderId", "Total"], Texts(grid.Surface.LastFrameTexts, _ => true));
            Assert.False(grid.VerticalBar.IsVisible);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void RS001_ExpressionWithoutAlias_ShowsNoColumnName()
    {
        var (window, grid) = Show(["n", "", ""], [["1", "2", "<a b=\"1\" />"]]);
        try
        {
            Assert.Equal(["n", "", ""], grid.Columns);
            Assert.Equal(["n", "(No column name)", "(No column name)"], grid.Surface.Headers);
            Assert.Equal(["n", "(No column name)", "(No column name)"],
                Texts(grid.Surface.LastFrameTexts, text => text.Cell.Row == -1));
            // The header is wider than the value, so it sets the column width.
            Assert.Equal(ResultGridLayout.InitialColumnWidth(grid.Surface.MeasureText("(No column name)"), grid.Surface.MeasureText("2")),
                grid.Surface.Layout.ColumnWidths[1]);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void RS001_8_InitialWidthFitsUpTo260AndLongTextEndsWithThreeDots()
    {
        string longText = new('x', 400);
        const string withWhitespace = "short\r\nline\twith tab";
        var (window, grid) = Show(["Id", "Notes", "Text"], [["1", "short", withWhitespace], ["2", longText, null]]);
        try
        {
            var layout = grid.Surface.Layout;
            Assert.Equal(ResultGridLayout.InitialColumnWidth(grid.Surface.MeasureText("Id"), grid.Surface.MeasureText("2")),
                layout.ColumnWidths[0]);
            Assert.Equal(ResultGridLayout.MaxInitialColumnWidth, layout.ColumnWidths[1]);
            Assert.Equal(ResultGridLayout.InitialColumnWidth(grid.Surface.MeasureText("Text"), grid.Surface.MeasureText("short  line with tab")),
                layout.ColumnWidths[2]);
            var clipped = grid.Surface.LastFrameTexts.Single(text => text.Cell == new GridCell(1, 1)).Text;
            Assert.EndsWith("...", clipped, StringComparison.Ordinal);
            Assert.InRange(clipped.Length, 4, longText.Length - 1);
            Assert.Contains(grid.Surface.LastFrameTexts, text => text.Cell == new GridCell(0, 2) && text.Text == "short  line with tab");
            Assert.Equal(withWhitespace, grid.Store.Read(0)[2]);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void RS001_4_DraggingAVisibleColumnEdgeResizesItThroughPointerCapture()
    {
        var (window, grid) = Show(["First", "Second", "Third"], [[new string('a', 80), new string('b', 80), new string('c', 80)]]);
        try
        {
            var surface = grid.Surface;
            var layout = surface.Layout;
            grid.HorizontalBar.Value = 200;
            double oldWidth = layout.ColumnWidths[1];
            double oldMaximum = grid.HorizontalBar.Maximum;
            var edge = new Point(layout.RowHeaderWidth + layout.ColumnLeft(2) - surface.HorizontalOffset - 1, 8);
            // Cross into the data rows while dragging. Only the second column should change.
            var target = edge + new Point(60, 40);
            window.MouseDown(edge, MouseButton.Left);
            window.MouseMove(target, RawInputModifiers.LeftMouseButton);
            window.MouseUp(target, MouseButton.Left);

            Assert.Equal(oldWidth + 60, layout.ColumnWidths[1]);
            Assert.Equal([260, 320, 260], layout.ColumnWidths);
            Assert.Equal(oldMaximum + 60, grid.HorizontalBar.Maximum);
            Assert.Equal(new GridCell(0, 0), surface.CurrentCell);

            grid.Store.Append(["later", new string('x', 200), "row"]);
            grid.Refresh();
            Assert.Equal(oldWidth + 60, layout.ColumnWidths[1]);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(50)]
    [InlineData(200)]
    public void RS001_4_DoubleClickAutoFitsUsingLoadedRowsBeyondTheInitialSample(int valueLength)
    {
        string lateValue = new('x', valueLength);
        var rows = Enumerable.Range(0, 145).Select(row => new string?[] { row == 135 ? lateValue : "a" }).ToArray();
        var (window, grid) = Show(["Value"], rows);
        try
        {
            var surface = grid.Surface;
            var layout = surface.Layout;
            var edge = new Point(layout.RowHeaderWidth + layout.ColumnWidths[0] - 1, 8);
            for (int click = 0; click < 2; click++)
            {
                window.MouseDown(edge, MouseButton.Left);
                window.MouseUp(edge, MouseButton.Left);
            }
            Dispatcher.UIThread.RunJobs();

            double expected = Math.Min(surface.MeasureText(lateValue) + ResultGridLayout.CellPadding, ResultGridLayout.MaxAutoFitColumnWidth);
            Assert.Equal(expected, layout.ColumnWidths[0]);
            Assert.Equal(new GridCell(0, 0), surface.CurrentCell);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void RS001_HorizontalScroll_KeepsRowNumbersAndHeaderRowInPlace()
    {
        var columns = Enumerable.Range(1, 20).Select(i => $"Column{i}").ToArray();
        var rows = Enumerable.Range(1, 200).Select(row => columns.Select(_ => (string?)new string('v', 30)).ToArray()).ToArray();
        var (window, grid) = Show(columns, rows);
        try
        {
            Assert.True(grid.HorizontalBar.IsVisible);
            Assert.True(grid.VerticalBar.IsVisible);
            // Both bars sit at the grid's edges, not inside scrolled content.
            Assert.Equal(grid.Bounds.Width, grid.VerticalBar.Bounds.Right, 1);
            Assert.Equal(grid.Bounds.Height, grid.HorizontalBar.Bounds.Bottom, 1);

            grid.HorizontalBar.Value = grid.HorizontalBar.Maximum;
            Draw(grid);
            var texts = grid.Surface.LastFrameTexts;
            Assert.Equal(grid.Surface.MaxHorizontalOffset, grid.Surface.HorizontalOffset);
            Assert.Contains(texts, text => text.Cell == new GridCell(-1, 19));
            Assert.DoesNotContain(texts, text => text.Cell == new GridCell(-1, 0));
            Assert.Contains(texts, text => text.Cell == new GridCell(0, -1) && text.Bounds.X == 0 && text.Text == "1");
            Assert.All(texts.Where(text => text.Cell.Row == -1), text => Assert.Equal(0, text.Bounds.Y));

            window.MouseWheel(Center(grid), new Vector(0, -2));
            Draw(grid);
            Assert.Equal(6, grid.Surface.FirstRow);
            Assert.Equal(6, grid.VerticalBar.Value);
            Assert.Contains(grid.Surface.LastFrameTexts, text => text.Cell == new GridCell(6, -1) && text.Text == "7" && text.Bounds.Y == 19);
            Assert.All(grid.Surface.LastFrameTexts.Where(text => text.Cell.Row == -1), text => Assert.Equal(0, text.Bounds.Y));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void RS001_MillionRowResult_ScrollsSmoothlyFromFirstToLastRow()
    {
        const int Rows = 1_000_000;
        var store = ResultRowStore.Create(Paths, 3);
        for (int row = 1; row <= Rows; row++)
        {
            string n = row.ToString(CultureInfo.InvariantCulture);
            store.Append([n, "name " + n, row % 7 == 0 ? null : "2026-11-20"]);
        }
        var (window, grid) = Show(["id", "name", "day"], store);
        try
        {
            var surface = grid.Surface;
            int visible = surface.Layout.VisibleRows(surface.Bounds.Height);
            Assert.Equal(Rows, grid.RowCount);
            Assert.Equal(surface.MaxFirstRow, grid.VerticalBar.Maximum);
            // The row-number column fits the largest number.
            Assert.True(surface.Layout.RowHeaderWidth >= surface.MeasureText("1000000") + ResultGridLayout.CellPadding);

            // Drag the thumb from the top to the bottom in small steps, as a user would,
            // timing every frame. Each frame reads only the rows in view.
            List<double> frames = [];
            var clock = new Stopwatch();
            const int Steps = 2000;
            for (int step = 0; step <= Steps; step++)
            {
                grid.VerticalBar.Value = (double)surface.MaxFirstRow * step / Steps;
                clock.Restart();
                Draw(grid);
                frames.Add(clock.Elapsed.TotalMilliseconds);
                Assert.InRange(surface.RowsReadLastFrame, 1, visible);
            }
            Assert.Equal(surface.MaxFirstRow, surface.FirstRow);
            var last = surface.LastFrameTexts.Where(text => text.Cell.Column == -1).Last();
            Assert.Equal("1000000", last.Text);
            Assert.True(last.Bounds.Bottom <= surface.Bounds.Height);
            var lastName = Assert.Single(surface.LastFrameTexts, text => text.Cell == new GridCell(Rows - 1, 1));
            Assert.StartsWith("name ", lastName.Text, StringComparison.Ordinal);
            Assert.EndsWith("...", lastName.Text, StringComparison.Ordinal);
            Assert.Equal("name 1000000", grid.Store.Read(Rows - 1)[1]);

            // Back to the top with the keyboard, and down a page at a time with the wheel.
            surface.Focus();
            window.KeyPress(Key.Home, RawInputModifiers.Control, PhysicalKey.Home, null);
            Assert.Equal(0, surface.FirstRow);
            Assert.Equal(new GridCell(0, 0), surface.CurrentCell);
            for (int notch = 0; notch < 200; notch++)
            {
                window.MouseWheel(Center(grid), new Vector(0, -1));
                clock.Restart();
                Draw(grid);
                frames.Add(clock.Elapsed.TotalMilliseconds);
            }
            Assert.Equal(600, surface.FirstRow);
            window.KeyPress(Key.End, RawInputModifiers.Control, PhysicalKey.End, null);
            Draw(grid);
            Assert.Equal(new GridCell(Rows - 1, 2), surface.CurrentCell);
            Assert.Equal(surface.MaxFirstRow, surface.FirstRow);

            frames.Sort();
            double p95 = frames[(int)(frames.Count * 0.95)];
            TestContext.Current.TestOutputHelper?.WriteLine($"frame p95 {p95:F3} ms, max {frames[^1]:F3} ms");
            // The grid's share of a frame stays within one 60 Hz frame (16.7 ms).
            Assert.InRange(p95, 0, 16);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void RS001_CellsCannotBeEdited()
    {
        var (window, grid) = Show(["Name"], [["Orlando"], ["Keith"]]);
        try
        {
            var surface = grid.Surface;
            var cell = new Point(surface.Layout.RowHeaderWidth + 10, 19 + 5);
            window.MouseDown(cell, MouseButton.Left);
            window.MouseUp(cell, MouseButton.Left);
            window.MouseDown(cell, MouseButton.Left, RawInputModifiers.None);
            window.MouseUp(cell, MouseButton.Left);
            Assert.True(surface.IsFocused);
            window.KeyPress(Key.F2, RawInputModifiers.None, PhysicalKey.F2, null);
            window.KeyTextInput("Changed");
            window.KeyPress(Key.Back, RawInputModifiers.None, PhysicalKey.Backspace, null);
            window.KeyPress(Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, null);
            window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            Dispatcher.UIThread.RunJobs();
            Draw(grid);

            Assert.Empty(grid.GetVisualDescendants().OfType<TextBox>());
            Assert.Equal(["Orlando"], grid.Store.Read(0));
            Assert.Equal(["Keith"], grid.Store.Read(1));
            Assert.Equal(["Orlando", "Keith"], Texts(surface.LastFrameTexts, text => text.Cell is { Row: >= 0, Column: >= 0 }));
            Assert.True(surface.IsFocused);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void RS001_CurrentCell_StartsAtFirstCellAndFollowsClicksAndArrows()
    {
        var (window, grid) = Show(["a", "b"], [["1", "2"], ["3", "4"], ["5", "6"]]);
        try
        {
            var surface = grid.Surface;
            Assert.Equal(new GridCell(0, 0), surface.CurrentCell);
            var cell = new Point(surface.Layout.RowHeaderWidth + surface.Layout.ColumnWidths[0] + 5, 19 * 2 + 5);
            window.MouseDown(cell, MouseButton.Left);
            window.MouseUp(cell, MouseButton.Left);
            Assert.Equal(new GridCell(1, 1), surface.CurrentCell);
            window.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
            window.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
            Assert.Equal(new GridCell(2, 1), surface.CurrentCell);
            window.KeyPress(Key.Home, RawInputModifiers.None, PhysicalKey.Home, null);
            Assert.Equal(new GridCell(2, 0), surface.CurrentCell);
            window.KeyPress(Key.Up, RawInputModifiers.None, PhysicalKey.ArrowUp, null);
            window.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
            Assert.Equal(new GridCell(1, 1), surface.CurrentCell);
            Assert.Equal("Result grid", Avalonia.Automation.AutomationProperties.GetName(surface));
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public void RS001_Null_ShowsNullOnTintedBackgroundUnlikeTheStringNull(string theme)
    {
        var (window, grid) = Show(["id", "note"], [["1", "x"], ["2", null], ["3", "NULL"], ["4", ""]],
            theme == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light);
        try
        {
            var surface = grid.Surface;
            var cells = surface.LastFrameTexts.Where(text => text.Cell is { Row: >= 0, Column: 1 }).ToArray();
            var nullCell = cells[1];
            var nullString = cells[2];
            var empty = cells[3];
            Assert.Equal(("NULL", true), (nullCell.Text, nullCell.IsNull));
            Assert.Equal(("NULL", false), (nullString.Text, nullString.IsNull));
            Assert.Equal(("", false), (empty.Text, empty.IsNull));

            // The NULL tint comes from the theme and differs from the plain cell background.
            Assert.True(window.TryFindResource("NullCellBrush", window.ActualThemeVariant, out var tint));
            var nullColor = ((ISolidColorBrush)tint!).Color;
            var cellColor = ((ISolidColorBrush)surface.CellBackground!).Color;
            Assert.Equal(nullColor, Assert.IsAssignableFrom<ISolidColorBrush>(nullCell.Background).Color);
            Assert.NotEqual(cellColor, nullColor);
            Assert.Null(nullString.Background);
            Assert.Null(empty.Background);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void RS001_UnmovedCurrentCell_KeepsPlainBackgroundEvenWhenNull()
    {
        var (window, grid) = Show(["n", "m"], [[null, null], [null, "1"]]);
        try
        {
            var surface = grid.Surface;
            DrawnText Cell(int row, int column) =>
                surface.LastFrameTexts.Single(text => text.Cell == new GridCell(row, column));
            Assert.Equal(new GridCell(0, 0), surface.CurrentCell);
            Assert.Null(Cell(0, 0).Background);
            Assert.NotNull(Cell(0, 1).Background);
            Assert.NotNull(Cell(1, 0).Background);

            // Once the current cell has moved, the first cell shows its NULL tint (G-Q2).
            surface.Focus();
            window.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
            Draw(grid);
            Assert.NotNull(Cell(0, 0).Background);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public void RS001_10_XmlValue_IsDrawnAsUnderlinedLinkInThemeLinkColor(string theme)
    {
        var (window, grid) = Show(["id", "profile", "note"], ["int", "xml", "nvarchar"],
            [["1", "<a b=\"1\" />", "<a />"], ["2", null, "x"]], theme: theme == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light);
        try
        {
            DrawnText Cell(int row, int column) =>
                grid.Surface.LastFrameTexts.Single(text => text.Cell == new GridCell(row, column));
            Assert.True(Cell(0, 1).IsLink);
            Assert.Equal("<a b=\"1\" />", Cell(0, 1).Text);
            Assert.False(Cell(0, 0).IsLink);
            Assert.False(Cell(0, 2).IsLink);
            Assert.False(Cell(1, 1).IsLink);
            Assert.True(Cell(1, 1).IsNull);

            Assert.True(window.TryFindResource("LinkCellBrush", window.ActualThemeVariant, out var link));
            var linkColor = ((ISolidColorBrush)link!).Color;
            Assert.Equal(linkColor, Assert.IsAssignableFrom<ISolidColorBrush>(grid.Surface.LinkForeground).Color);
            Assert.NotEqual(((ISolidColorBrush)grid.Surface.Foreground!).Color, linkColor);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void RS001_10_ClickOnXmlValue_RaisesLinkWithColumnAndCompleteValue()
    {
        var value = "<profile>" + new string('x', 2000) + "</profile>";
        var (window, grid) = Show(["id", "Profile"], ["int", "xml"], [["1", value], ["2", "<b />"]]);
        try
        {
            var opened = new List<CellLinkRequest>();
            grid.LinkActivated += (_, request) => opened.Add(request);
            var layout = grid.Surface.Layout;
            var link = new Point(layout.RowHeaderWidth + layout.ColumnWidths[0] + 10, 19 + 5);
            var plain = new Point(layout.RowHeaderWidth + 10, 19 + 5);

            window.MouseDown(plain, MouseButton.Left);
            window.MouseUp(plain, MouseButton.Left);
            Assert.Empty(opened);

            window.MouseDown(link, MouseButton.Left);
            window.MouseUp(link, MouseButton.Left);
            Assert.Equal([new CellLinkRequest("Profile", CellLinkKind.Xml, value)], opened);
            Assert.Equal(new GridCell(0, 1), grid.Surface.CurrentCell);

            // A press that ends on another cell, or a right click, opens nothing.
            window.MouseDown(link, MouseButton.Left);
            window.MouseUp(link + new Point(0, 19), MouseButton.Left);
            window.MouseDown(link, MouseButton.Right);
            window.MouseUp(link, MouseButton.Right);
            Assert.Single(opened);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void RS001_10_EnterOnCurrentLinkCell_OpensIt()
    {
        var (window, grid) = Show(["x", "n"], ["xml", "int"], [["<a />", "1"]]);
        try
        {
            var opened = new List<CellLinkRequest>();
            grid.LinkActivated += (_, request) => opened.Add(request);
            grid.Surface.Focus();
            window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            Assert.Equal([new CellLinkRequest("x", CellLinkKind.Xml, "<a />")], opened);
            window.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
            window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            Assert.Single(opened);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void RS001_JsonInTextColumns_IsLinkOnlyWithOption(bool option)
    {
        var (window, grid) = Show(["doc", "j"], ["nvarchar", "json"], [["{\"a\":1}", "[1]"], ["not json", "{}"]], option);
        try
        {
            DrawnText Cell(int row, int column) =>
                grid.Surface.LastFrameTexts.Single(text => text.Cell == new GridCell(row, column));
            Assert.Equal(option, Cell(0, 0).IsLink);
            Assert.False(Cell(1, 0).IsLink);
            Assert.True(Cell(0, 1).IsLink);
            Assert.Equal(option ? CellLinkKind.Json : CellLinkKind.None, grid.LinkKind(0, "{\"a\":1}"));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void RS001_5_ClickingColumnHeaderSelectsColumnAndCornerSelectsAll()
    {
        var (window, grid) = Show(["CustomerId", "Name", "Email"],
            [["1", "Orlando", "orlando@example.test"], ["2", "Keith", null], ["3", "Donna", "donna@example.test"]]);
        try
        {
            var surface = grid.Surface;
            var selectionColor = ((ISolidColorBrush)surface.SelectionBackground!).Color;

            // Click column header 1 ("Name"): whole column selected, no sorting, header cell not highlighted.
            var colHeader = ColumnHeaderPoint(surface, 1);
            window.MouseDown(colHeader, MouseButton.Left);
            window.MouseUp(colHeader, MouseButton.Left);
            Draw(grid);

            Assert.Equal([new GridCellRange(0, 1, 2, 1)], grid.Selection.Ranges);
            Assert.Equal(["1", "2", "3"], Texts(surface.LastFrameTexts, text => text.Cell is { Row: >= 0, Column: 0 }));
            Assert.All(surface.LastFrameTexts.Where(text => text.Cell is { Row: >= 0, Column: 1 }), text =>
            {
                Assert.True(text.IsSelected);
                Assert.Equal(selectionColor, Assert.IsAssignableFrom<ISolidColorBrush>(text.Background).Color);
            });
            Assert.All(surface.LastFrameTexts.Where(text => text.Cell is { Row: >= 0, Column: not 1 }), text => Assert.False(text.IsSelected));
            Assert.All(surface.LastFrameTexts.Where(text => text.Cell.Row == -1 || text.Cell.Column == -1), text =>
            {
                Assert.False(text.IsSelected);
                Assert.Null(text.Background);
            });

            // Click row header 1 (row "2"): whole row selected, row header itself not highlighted.
            var rowHeader = RowHeaderPoint(surface, 1);
            window.MouseDown(rowHeader, MouseButton.Left);
            window.MouseUp(rowHeader, MouseButton.Left);
            Draw(grid);

            Assert.Equal([new GridCellRange(1, 0, 1, 2)], grid.Selection.Ranges);
            Assert.All(surface.LastFrameTexts.Where(text => text.Cell is { Row: 1, Column: >= 0 }), text => Assert.True(text.IsSelected));
            Assert.All(surface.LastFrameTexts.Where(text => text.Cell.Column == -1), text => Assert.False(text.IsSelected));

            // Click top-left corner: every data cell selected.
            var corner = new Point(5, 5);
            window.MouseDown(corner, MouseButton.Left);
            window.MouseUp(corner, MouseButton.Left);
            Draw(grid);

            Assert.Equal([new GridCellRange(0, 0, 2, 2)], grid.Selection.Ranges);
            Assert.All(surface.LastFrameTexts.Where(text => text.Cell is { Row: >= 0, Column: >= 0 }), text => Assert.True(text.IsSelected));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void RS001_6_ShiftClickAndCtrlClickBuildRangeAndMultiRangeSelections()
    {
        var (window, grid) = Show(["A", "B", "C"],
            [["1", "2", "3"], ["4", "5", "6"], ["7", "8", "9"], ["10", "11", "12"]]);
        try
        {
            var surface = grid.Surface;
            var start = CellPoint(surface, 0, 0);
            var end = CellPoint(surface, 2, 1);

            // Click (0, 0) then Shift+click (2, 1): rectangular range, anchor keeps the dotted focus rectangle.
            window.MouseDown(start, MouseButton.Left);
            window.MouseUp(start, MouseButton.Left);
            window.MouseDown(end, MouseButton.Left, RawInputModifiers.Shift);
            window.MouseUp(end, MouseButton.Left, RawInputModifiers.Shift);
            Draw(grid);

            Assert.Equal([new GridCellRange(0, 0, 2, 1)], grid.Selection.Ranges);
            Assert.Equal(new GridCell(0, 0), surface.CurrentCell);
            Assert.Equal(new GridCell(0, 0), surface.LastFrameFocusCell);

            // Ctrl+click (1, 2) and drag to (3, 2): adds a disjoint range without clearing the first range.
            var ctrlStart = CellPoint(surface, 1, 2);
            var ctrlEnd = CellPoint(surface, 3, 2);
            window.MouseDown(ctrlStart, MouseButton.Left, RawInputModifiers.Control);
            window.MouseMove(ctrlEnd, RawInputModifiers.LeftMouseButton | RawInputModifiers.Control);
            window.MouseUp(ctrlEnd, MouseButton.Left, RawInputModifiers.Control);
            Draw(grid);

            Assert.Equal([new GridCellRange(0, 0, 2, 1), new GridCellRange(1, 2, 3, 2)], grid.Selection.Ranges);
            Assert.Equal(new GridCell(1, 2), surface.LastFrameFocusCell);
            Assert.True(surface.LastFrameTexts.Single(text => text.Cell == new GridCell(0, 0)).IsSelected);
            Assert.True(surface.LastFrameTexts.Single(text => text.Cell == new GridCell(2, 1)).IsSelected);
            Assert.True(surface.LastFrameTexts.Single(text => text.Cell == new GridCell(3, 2)).IsSelected);
            Assert.False(surface.LastFrameTexts.Single(text => text.Cell == new GridCell(0, 2)).IsSelected);
            Assert.False(surface.LastFrameTexts.Single(text => text.Cell == new GridCell(3, 0)).IsSelected);

            // Dragging row headers selects a range of rows.
            window.MouseDown(RowHeaderPoint(surface, 1), MouseButton.Left);
            window.MouseMove(RowHeaderPoint(surface, 3), RawInputModifiers.LeftMouseButton);
            window.MouseUp(RowHeaderPoint(surface, 3), MouseButton.Left);
            Draw(grid);

            Assert.Equal([new GridCellRange(1, 0, 3, 2)], grid.Selection.Ranges);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public void RS001_SelectionHighlight_ReplacesNullTintAndMutesWhenUnfocusedInBothThemes(string theme)
    {
        var store = ResultRowStore.Create(Paths, 2);
        store.Append(["1", "Orlando"]);
        store.Append(["2", null]);
        var language = Assert.IsType<DesktopApp>(Application.Current).Language;
        var metadata = new[] { new ResultColumn("id", "int", false), new ResultColumn("note", "nvarchar", true) };
        var grid = new ResultGrid(language, metadata, store);
        var other = new TextBox { Name = "OtherFocusTarget", Height = 24 };
        var host = new DockPanel();
        DockPanel.SetDock(other, Avalonia.Controls.Dock.Top);
        host.Children.Add(other);
        host.Children.Add(grid);
        var window = new Window
        {
            Width = 640,
            Height = 400,
            Content = host,
            RequestedThemeVariant = theme == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light
        };
        window.Closed += (_, _) => grid.Dispose();
        window.Show();
        grid.Refresh();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        try
        {
            var surface = grid.Surface;
            var focusedColor = Assert.IsAssignableFrom<ISolidColorBrush>(surface.SelectionBackground).Color;
            var unfocusedColor = Assert.IsAssignableFrom<ISolidColorBrush>(surface.InactiveSelectionBackground).Color;
            var nullColor = Assert.IsAssignableFrom<ISolidColorBrush>(surface.NullBackground).Color;
            var cellColor = Assert.IsAssignableFrom<ISolidColorBrush>(surface.CellBackground).Color;

            Assert.NotEqual(focusedColor, cellColor);
            Assert.NotEqual(focusedColor, nullColor);
            Assert.NotEqual(unfocusedColor, focusedColor);
            Assert.NotEqual(unfocusedColor, cellColor);
            Assert.NotEqual(unfocusedColor, nullColor);

            // Select the NULL cell (1, 1) while focused: selection fill replaces the NULL tint.
            var nullPoint = surface.TranslatePoint(CellPoint(surface, 1, 1), window)!.Value;
            window.MouseDown(nullPoint, MouseButton.Left);
            window.MouseUp(nullPoint, MouseButton.Left);
            Draw(grid);

            var selectedNull = surface.LastFrameTexts.Single(text => text.Cell == new GridCell(1, 1));
            Assert.True(selectedNull.IsNull);
            Assert.True(selectedNull.IsSelected);
            Assert.Equal(focusedColor, Assert.IsAssignableFrom<ISolidColorBrush>(selectedNull.Background).Color);

            // Move focus away: selection remains visible in the muted unfocused color.
            other.Focus();
            Dispatcher.UIThread.RunJobs();
            Draw(grid);

            var unfocusedNull = surface.LastFrameTexts.Single(text => text.Cell == new GridCell(1, 1));
            Assert.True(unfocusedNull.IsSelected);
            Assert.Equal(unfocusedColor, Assert.IsAssignableFrom<ISolidColorBrush>(unfocusedNull.Background).Color);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void RS001_KeyboardSelection_ExtendsRangeFromAnchorAndSupportsCommandScope()
    {
        var (window, grid) = Show(["A", "B", "C"],
            [["1", "2", "3"], ["4", "5", "6"], ["7", "8", "9"]]);
        try
        {
            var surface = grid.Surface;
            var scope = grid.GetValue(MainWindow.CommandScopeProperty)!;
            surface.Focus();

            window.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
            window.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
            Assert.Equal(new GridCell(1, 1), surface.CurrentCell);

            // Shift+Down and Shift+Right extend from anchor (1, 1) while keeping the dotted rect at (1, 1).
            window.KeyPress(Key.Down, RawInputModifiers.Shift, PhysicalKey.ArrowDown, null);
            window.KeyPress(Key.Right, RawInputModifiers.Shift, PhysicalKey.ArrowRight, null);
            Draw(grid);
            Assert.Equal([new GridCellRange(1, 1, 2, 2)], grid.Selection.Ranges);
            Assert.Equal(new GridCell(1, 1), surface.LastFrameFocusCell);

            // Ctrl+Space selects current column; Shift+Space selects current row; Ctrl+A selects all.
            window.KeyPress(Key.Space, RawInputModifiers.Control, PhysicalKey.Space, null);
            Assert.Equal([new GridCellRange(0, 1, 2, 1)], grid.Selection.Ranges);
            Assert.Equal(new GridCell(1, 1), surface.CurrentCell);

            window.KeyPress(Key.Space, RawInputModifiers.Shift, PhysicalKey.Space, null);
            Assert.Equal([new GridCellRange(1, 0, 1, 2)], grid.Selection.Ranges);
            Assert.Equal(new GridCell(1, 1), surface.CurrentCell);

            window.KeyPress(Key.A, RawInputModifiers.Control, PhysicalKey.A, null);
            Assert.Equal([new GridCellRange(0, 0, 2, 2)], grid.Selection.Ranges);

            // CommandScope handlers mirror the keyboard gestures.
            var commands = new CommandRegistry();
            commands.SetContext(scope, null);
            commands["GridMoveFirstCell"].Execute(null);
            commands["GridSelectDown"].Execute(null);
            commands["GridSelectRight"].Execute(null);
            Assert.Equal([new GridCellRange(0, 0, 1, 1)], grid.Selection.Ranges);
            Assert.Equal(new GridCell(0, 0), surface.CurrentCell);

            commands["GridSelectColumn"].Execute(null);
            Assert.Equal([new GridCellRange(0, 0, 2, 0)], grid.Selection.Ranges);
            commands["GridSelectRow"].Execute(null);
            Assert.Equal([new GridCellRange(0, 0, 0, 2)], grid.Selection.Ranges);
            commands["SelectAll"].Execute(null);
            Assert.Equal([new GridCellRange(0, 0, 2, 2)], grid.Selection.Ranges);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void RS001_StreamingRowsAndLargeSelection_ReadOnlyVisibleRowsPerFrame()
    {
        const int InitialRows = 50;
        const int StreamedRows = 100_000;
        var store = ResultRowStore.Create(Paths, 2);
        for (int i = 1; i <= InitialRows; i++)
            store.Append([i.ToString(CultureInfo.InvariantCulture), "row " + i]);
        var (window, grid) = Show(["id", "label"], store);
        try
        {
            var surface = grid.Surface;
            window.MouseDown(ColumnHeaderPoint(surface, 1), MouseButton.Left);
            window.MouseUp(ColumnHeaderPoint(surface, 1), MouseButton.Left);
            Assert.Equal([new GridCellRange(0, 1, InitialRows - 1, 1)], grid.Selection.Ranges);

            for (int i = InitialRows + 1; i <= StreamedRows; i++)
                store.Append([i.ToString(CultureInfo.InvariantCulture), "row " + i]);
            grid.Refresh();
            Draw(grid);

            int visible = surface.Layout.VisibleRows(surface.Bounds.Height);
            Assert.Equal([new GridCellRange(0, 1, StreamedRows - 1, 1)], grid.Selection.Ranges);
            Assert.True(grid.Selection.IsSelected(StreamedRows - 1, 1));
            Assert.InRange(surface.RowsReadLastFrame, 1, visible);

            // Corner select-all on 100,000 rows also reads only visible rows per frame.
            window.MouseDown(new Point(5, 5), MouseButton.Left);
            window.MouseUp(new Point(5, 5), MouseButton.Left);
            Draw(grid);
            Assert.Equal([new GridCellRange(0, 0, StreamedRows - 1, 1)], grid.Selection.Ranges);
            Assert.InRange(surface.RowsReadLastFrame, 1, visible);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void RS001_10_DragOrModifiedClickOnXmlCell_SelectsWithoutOpeningLink()
    {
        var (window, grid) = Show(["id", "Profile"], ["int", "xml"], [["1", "<a />"], ["2", "<b />"]]);
        try
        {
            var opened = new List<CellLinkRequest>();
            grid.LinkActivated += (_, request) => opened.Add(request);
            var surface = grid.Surface;
            var linkCell = CellPoint(surface, 0, 1);
            var nextCell = CellPoint(surface, 1, 1);

            // Ctrl+click selects the link cell without opening it.
            window.MouseDown(linkCell, MouseButton.Left, RawInputModifiers.Control);
            window.MouseUp(linkCell, MouseButton.Left, RawInputModifiers.Control);
            Assert.Empty(opened);
            Assert.True(grid.Selection.IsSelected(0, 1));

            // Dragging off the link cell and back before releasing does not open the link.
            window.MouseDown(linkCell, MouseButton.Left);
            window.MouseMove(nextCell, RawInputModifiers.LeftMouseButton);
            window.MouseMove(linkCell, RawInputModifiers.LeftMouseButton);
            window.MouseUp(linkCell, MouseButton.Left);
            Assert.Empty(opened);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task RS002_1_2_5_TwoByTwoSelection_CtrlCAndCtrlShiftCCopyWithAndWithoutHeadersAndNull()
    {
        var (window, grid) = Show(
            ["ColA", "ColB", "ColC"],
            [
                ["a", "b", "x"],
                ["c", null, "y"],
                ["e", "f", "z"]
            ]);
        try
        {
            var surface = grid.Surface;
            window.MouseDown(CellPoint(surface, 0, 0), MouseButton.Left);
            window.MouseUp(CellPoint(surface, 0, 0), MouseButton.Left);
            window.MouseDown(CellPoint(surface, 1, 1), MouseButton.Left, RawInputModifiers.Shift);
            window.MouseUp(CellPoint(surface, 1, 1), MouseButton.Left, RawInputModifiers.Shift);

            window.KeyPress(Key.C, RawInputModifiers.Control, PhysicalKey.C, null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("a\tb\r\nc\tNULL", await window.Clipboard!.TryGetTextAsync());

            window.KeyPress(Key.C, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.C, null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("ColA\tColB\r\na\tb\r\nc\tNULL", await window.Clipboard!.TryGetTextAsync());
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task RS002_3_6_CopyReplacesControlCharsByDefaultAndCopiesWideValueInFull()
    {
        string longValue = new('w', 500);
        const string withControls = "Line one\r\nLine two\twith tab";
        var (window, grid) = Show(["Notes", "Wide"], [[withControls, longValue]]);
        try
        {
            var surface = grid.Surface;
            var clipped = surface.LastFrameTexts.Single(text => text.Cell == new GridCell(0, 1)).Text;
            Assert.EndsWith("...", clipped, StringComparison.Ordinal);

            window.MouseDown(new Point(5, 5), MouseButton.Left);
            window.MouseUp(new Point(5, 5), MouseButton.Left);
            window.KeyPress(Key.C, RawInputModifiers.Control, PhysicalKey.C, null);
            Dispatcher.UIThread.RunJobs();

            Assert.Equal($"Line one  Line two with tab\t{longValue}", await window.Clipboard!.TryGetTextAsync());

            grid.RetainLineBreaksOnCopy = true;
            window.KeyPress(Key.C, RawInputModifiers.Control, PhysicalKey.C, null);
            Dispatcher.UIThread.RunJobs();

            Assert.Equal($"{withControls}\t{longValue}", await window.Clipboard!.TryGetTextAsync());
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RS002_7_WholeColumnCopyAndContextMenuItemsWork(bool dark)
    {
        var (window, grid) = Show(
            ["Id", "Name", ""],
            [
                ["1", "Ana", "10"],
                ["2", "Bruno", null],
                ["3", "Carla", "30"]
            ],
            theme: dark ? ThemeVariant.Dark : ThemeVariant.Light);
        try
        {
            var surface = grid.Surface;
            window.MouseDown(ColumnHeaderPoint(surface, 1), MouseButton.Left);
            window.MouseUp(ColumnHeaderPoint(surface, 1), MouseButton.Left);

            window.KeyPress(Key.C, RawInputModifiers.Control, PhysicalKey.C, null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("Ana\r\nBruno\r\nCarla", await window.Clipboard!.TryGetTextAsync());

            // Unnamed column uses "(No column name)" when copying with headers via context menu.
            window.MouseDown(ColumnHeaderPoint(surface, 2), MouseButton.Left);
            window.MouseUp(ColumnHeaderPoint(surface, 2), MouseButton.Left);

            var menu = Assert.IsType<ContextMenu>(surface.ContextMenu);
            var names = menu.Items.OfType<MenuItem>().Select(item => item.Name ?? string.Empty).ToArray();
            Assert.Equal(["GridCopy", "GridCopyWithHeaders", "GridSelectAll", "GridSaveResultsAs", "GridPageSetup", "GridPrint"], names);

            if (Environment.GetEnvironmentVariable("TSDM_CAPTURE_R06_SCREENSHOTS") is { Length: > 0 } directory)
            {
                menu.Open(surface);
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
                bitmap.Render(window);
                bitmap.Save(Path.Combine(directory, $"R-06-{(dark ? "dark" : "light")}.png"), new PngBitmapEncoderOptions());
                menu.Close();
            }

            var copyWithHeaders = menu.Items.OfType<MenuItem>().Single(item => item.Name == "GridCopyWithHeaders");
            Assert.Equal(KeyGesture.Parse("Ctrl+Shift+C"), copyWithHeaders.InputGesture);
            copyWithHeaders.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Dispatcher.UIThread.RunJobs();

            Assert.Equal("(No column name)\r\n10\r\nNULL\r\n30", await window.Clipboard!.TryGetTextAsync());
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void RS001_GridZoom_CombinesWithCustomGridResultsFontAndScalesColumnsAndRowHeader()
    {
        var settingsDir = Directory.CreateTempSubdirectory();
        var paths = new AppPaths(settingsDir.FullName, settingsDir.FullName, settingsDir.FullName, settingsDir.FullName);
        var settings = new SettingsStore(paths, _ => { });
        FontsAndColorsCatalog.SetFontSize(settings, FontsAndColorsCatalog.GridResults, 14);
        FontsAndColorsCatalog.SetFontFamily(settings, FontsAndColorsCatalog.GridResults, FontsAndColorsCatalog.DefaultMonospaceFontFamily);

        var store = ResultRowStore.Create(Paths, 2);
        for (int i = 1; i <= 25; i++)
            store.Append([i.ToString(CultureInfo.InvariantCulture), $"Row value {i}"]);
        var language = Assert.IsType<DesktopApp>(Application.Current).Language;
        var metadata = new[]
        {
            new ResultColumn("Id", "int", false),
            new ResultColumn("Description", "nvarchar", true, 50)
        };
        var grid = new ResultGrid(language, metadata, store, settings: settings);
        var window = new Window { Width = 640, Height = 300, Content = grid };
        window.Closed += (_, _) => grid.Dispose();
        window.Show();
        try
        {
            grid.Refresh();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Draw(grid);

            var surface = grid.Surface;
            var baseDip = FontsAndColorsCatalog.PointsToDips(14);
            Assert.Equal(FontsAndColorsCatalog.DefaultMonospaceFontFamily, surface.FontFamily.Name);
            Assert.Equal(baseDip, surface.FontSize, precision: 3);
            var rowHeightAt100 = surface.Layout.RowHeight;
            Assert.True(rowHeightAt100 > ResultGridLayout.DefaultRowHeight);

            // Manually resize column 0 so we can verify overridden widths scale proportionally on zoom.
            var start = new Point(surface.Layout.RowHeaderWidth + surface.Layout.ColumnWidths[0], 5);
            var end = new Point(start.X + 40, 5);
            window.MouseDown(start, MouseButton.Left);
            window.MouseMove(end, RawInputModifiers.LeftMouseButton);
            window.MouseUp(end, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            var manualWidthAt100 = surface.Layout.ColumnWidths[0];

            // Ctrl+wheel over the surface zooms instead of scrolling vertically.
            surface.FirstRow = 5;
            Dispatcher.UIThread.RunJobs();
            window.MouseWheel(Center(grid), new Vector(0, 5), RawInputModifiers.Control);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Draw(grid);

            Assert.Equal(150, grid.ZoomPercent);
            Assert.Equal(5, surface.FirstRow);
            Assert.Equal(GridZoom.ScaleFontSize(baseDip, 150), surface.FontSize, precision: 3);
            Assert.True(surface.Layout.RowHeight > rowHeightAt100);
            Assert.Equal(manualWidthAt100 * 1.5, surface.Layout.ColumnWidths[0], precision: 1);
            var rowHeaderAt150 = surface.Layout.RowHeaderWidth;

            // Zooming back down to 50 % clamps cleanly and shrinks the row header back down.
            window.MouseWheel(Center(grid), new Vector(0, -20), RawInputModifiers.Control);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Draw(grid);

            Assert.Equal(GridZoom.MinPercent, grid.ZoomPercent);
            Assert.Equal(GridZoom.ScaleFontSize(baseDip, 50), surface.FontSize, precision: 3);
            Assert.True(surface.Layout.RowHeaderWidth < rowHeaderAt150);

            // Ctrl+wheel up past the maximum clamps at 400 %.
            window.MouseWheel(Center(grid), new Vector(0, 50), RawInputModifiers.Control);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(GridZoom.MaxPercent, grid.ZoomPercent);
        }
        finally
        {
            window.Close();
            settingsDir.Delete(recursive: true);
        }
    }

    private static Point CellPoint(ResultGridSurface surface, int row, int column) =>
        new(surface.Layout.RowHeaderWidth + surface.Layout.ColumnLeft(column) - surface.HorizontalOffset + 5,
            surface.Layout.RowHeight * (row - surface.FirstRow + 1) + 5);

    private static Point ColumnHeaderPoint(ResultGridSurface surface, int column) =>
        new(surface.Layout.RowHeaderWidth + surface.Layout.ColumnLeft(column) - surface.HorizontalOffset + 10, 5);

    private static Point RowHeaderPoint(ResultGridSurface surface, int row) =>
        new(5, surface.Layout.RowHeight * (row - surface.FirstRow + 1) + 5);

    private AppPaths Paths => new(_cache.FullName, _cache.FullName, _cache.FullName, _cache.FullName);

    private (Window Window, ResultGrid Grid) Show(string[] columns, string?[][] rows, ThemeVariant? theme = null)
    {
        var store = ResultRowStore.Create(Paths, columns.Length);
        foreach (var row in rows)
            store.Append(row);
        return Show(columns, store, theme);
    }

    private (Window Window, ResultGrid Grid) Show(string[] columns, string[] types, string?[][] rows,
        bool jsonInTextAsLink = true, ThemeVariant? theme = null)
    {
        var store = ResultRowStore.Create(Paths, columns.Length);
        foreach (var row in rows)
            store.Append(row);
        return Show(columns, store, theme, types, jsonInTextAsLink);
    }

    private static (Window Window, ResultGrid Grid) Show(string[] columns, ResultRowStore store, ThemeVariant? theme = null,
        string[]? types = null, bool jsonInTextAsLink = true)
    {
        var language = Assert.IsType<DesktopApp>(Application.Current).Language;
        var metadata = columns.Select((name, index) => new ResultColumn(name, types?[index] ?? string.Empty, null)).ToArray();
        var grid = new ResultGrid(language, metadata, store, jsonInTextAsLink);
        var window = new Window { Width = 640, Height = 400, Content = grid };
        if (theme != null)
            window.RequestedThemeVariant = theme;
        window.Closed += (_, _) => grid.Dispose();
        window.Show();
        grid.Refresh();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Draw(grid);
        return (window, grid);
    }

    private static Point Center(ResultGrid grid) => new(grid.Surface.Bounds.Width / 2, grid.Surface.Bounds.Height / 2);

    private static string[] Texts(IEnumerable<DrawnText> texts, Func<DrawnText, bool> where) =>
        [.. texts.Where(where).Select(text => text.Text)];
}
