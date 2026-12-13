namespace Tsdm.Core;

/// <summary>Per-editor results grid zoom model (RS-001 §6): 50 % – 400 % with 100 % default
/// and Ctrl+wheel stepping.</summary>
public static class GridZoom
{
    public const int DefaultPercent = 100;
    public const int MinPercent = 50;
    public const int MaxPercent = 400;
    public const int WheelStepPercent = 10;

    /// <summary>RS-001 §4 default 9 pt grid font size in Avalonia DIPs (9 * 96 / 72 = 12).</summary>
    public static double DefaultFontSizeDip =>
        FontsAndColorsCatalog.PointsToDips(FontsAndColorsCatalog.DefaultGridFontSize);

    /// <summary>RS-001 §6 results-pane zoom drop-down percentages.</summary>
    public static IReadOnlyList<int> Presets { get; } = [50, 70, 100, 150, 200, 400];

    public static int Clamp(int percent) => Math.Clamp(percent, MinPercent, MaxPercent);

    public static double ScaleFactor(int zoomPercent) => Clamp(zoomPercent) / 100.0;

    public static int StepWheel(int currentPercent, double wheelDeltaY)
    {
        var clamped = Clamp(currentPercent);
        if (double.IsNaN(wheelDeltaY) || double.IsInfinity(wheelDeltaY) || wheelDeltaY == 0)
            return clamped;

        var steps = (int)Math.Round(wheelDeltaY, MidpointRounding.AwayFromZero);
        if (steps == 0)
            steps = Math.Sign(wheelDeltaY);
        return Clamp(clamped + steps * WheelStepPercent);
    }

    public static double ScaleFontSize(double baseFontSize, int zoomPercent)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(baseFontSize);
        return baseFontSize * ScaleFactor(zoomPercent);
    }

    public static string FormatPercent(int zoomPercent) =>
        FormattableString.Invariant($"{Clamp(zoomPercent)} %");
}

/// <summary>A cell position in a results grid. <see cref="Row"/> is -1 for the header row
/// and <see cref="Column"/> is -1 for the row-number column.</summary>
public readonly record struct GridCell(int Row, int Column);

/// <summary>Geometry of one results grid (RS-001 §4, §7 Data loading): a frozen header row,
/// a frozen row-number column and data cells. The grid scrolls vertically by whole rows,
/// so any row count fits in an <see cref="int"/> offset, and horizontally by pixels. All
/// sizes are device-independent pixels; text widths are measured by the caller.</summary>
public sealed class ResultGridLayout
{
    /// <summary>RS-001 §4: default row height at 100 % scaling for the default 9 pt font.</summary>
    public const double DefaultRowHeight = 19;

    /// <summary>Smallest row height allowed at minimum font size and zoom.</summary>
    public const double MinRowHeight = 10;

    /// <summary>RS-001 §4 Initial column width: the cap of about 260 px.</summary>
    public const double MaxInitialColumnWidth = 260;

    /// <summary>RS-001 §5: the cap for an explicit auto-fit.</summary>
    public const double MaxAutoFitColumnWidth = 600;

    /// <summary>Smallest column width when dragged, leaving room for the text inset and ellipsis.</summary>
    public const double MinColumnWidth = 24;

    private const double ResizeEdgeTolerance = 4;

    /// <summary>RS-001 §4 Initial column width: padding added to the widest text.</summary>
    public const double CellPadding = 12;

    /// <summary>RS-001 §4 Initial column width: values of this many leading rows are measured.</summary>
    public const int FitRows = 100;

    /// <summary>RS-001 §5: the text of a NULL value, drawn on the NULL background.</summary>
    public const string NullText = "NULL";

    /// <summary>Narrowest row-number column (G-Q1: about 30 px for rows 1–3).</summary>
    public const double MinRowHeaderWidth = 30;

    private readonly double[] _widths;
    private readonly double[] _lefts;
    private readonly double? _fixedRowHeaderWidth;

    /// <param name="columnWidths">Width of each data column.</param>
    /// <param name="rowHeight">Height of the header row and of each data row (RS-001 §4: ≈ 19 px).</param>
    /// <param name="fixedRowHeaderWidth">Unscaled width when the row header displays markers instead of numbers.</param>
    public ResultGridLayout(IReadOnlyList<double> columnWidths, double rowHeight, double? fixedRowHeaderWidth = null)
    {
        ArgumentNullException.ThrowIfNull(columnWidths);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rowHeight);
        _widths = [.. columnWidths];
        _lefts = new double[_widths.Length + 1];
        RowHeight = rowHeight;
        _fixedRowHeaderWidth = fixedRowHeaderWidth;
        RowHeaderWidth = fixedRowHeaderWidth ?? MinRowHeaderWidth;
        UpdateLefts();
    }

    public double RowHeight { get; private set; }

    /// <summary>Current grid zoom scale factor (1.0 at 100 % zoom).</summary>
    public double Scale { get; private set; } = 1.0;

    /// <summary>Zoom-scaled horizontal padding added to cell text widths.</summary>
    public double EffectiveCellPadding =>
        Math.Max(6, Math.Round(CellPadding * Scale, MidpointRounding.AwayFromZero));

    /// <summary>Zoom-scaled initial column width cap.</summary>
    public double EffectiveMaxInitialColumnWidth =>
        Math.Round(MaxInitialColumnWidth * Scale, MidpointRounding.AwayFromZero);

    /// <summary>Zoom-scaled auto-fit column width cap.</summary>
    public double EffectiveMaxAutoFitColumnWidth =>
        Math.Round(MaxAutoFitColumnWidth * Scale, MidpointRounding.AwayFromZero);

    /// <summary>Zoom-scaled minimum width of the row-number column.</summary>
    public double EffectiveMinRowHeaderWidth =>
        Math.Round(MinRowHeaderWidth * Scale, MidpointRounding.AwayFromZero);

    /// <summary>Zoom-scaled minimum column width when dragging borders.</summary>
    public double EffectiveMinColumnWidth =>
        Math.Max(16, Math.Round(MinColumnWidth * Scale, MidpointRounding.AwayFromZero));

    /// <summary>Width of the frozen row-number column, see <see cref="FitRowHeader(int, double)"/>.</summary>
    public double RowHeaderWidth { get; private set; }

    public int ColumnCount => _widths.Length;

    /// <summary>Total width of the data columns, without the row-number column.</summary>
    public double ColumnsWidth => _lefts[^1];

    public IReadOnlyList<double> ColumnWidths => _widths;

    /// <summary>Header text of a column: the name as returned, or <paramref name="unnamed"/>
    /// (<c>(No column name)</c>) when the server returned no name (RS-001 §4).</summary>
    public static string HeaderText(string? name, string unnamed) =>
        string.IsNullOrEmpty(name) ? unnamed : name;

    /// <summary>RS-001 §4: <c>min(max(header width, widest value) + 12 px, 260 px)</c>.</summary>
    public static double InitialColumnWidth(double headerWidth, double widestValueWidth) =>
        Math.Min(Math.Max(headerWidth, widestValueWidth) + CellPadding, MaxInitialColumnWidth);

    /// <summary>Computes the single-line row height for an effective font size in DIPs
    /// (RS-001 §4: ≈ 19 px at 9 pt / 100 %, scaling with font size and zoom without clipping
    /// <paramref name="measuredLineHeight"/>).</summary>
    public static double RowHeightForFont(double fontSizeDip, double measuredLineHeight = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(fontSizeDip);
        double scaled = Math.Round(DefaultRowHeight * (fontSizeDip / GridZoom.DefaultFontSizeDip),
            MidpointRounding.AwayFromZero);
        double forGlyphs = measuredLineHeight > 0 ? Math.Ceiling(measuredLineHeight) : 0;
        return Math.Max(MinRowHeight, Math.Max(scaled, forGlyphs));
    }

    /// <summary>Updates the header and data row height after a font size or zoom change.</summary>
    public void SetRowHeight(double rowHeight)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rowHeight);
        RowHeight = rowHeight;
    }

    /// <summary>Updates the zoom scale factor (0.5–4.0 for 50–400 %).</summary>
    public void SetScale(double scale)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(scale);
        Scale = scale;
    }

    /// <summary>Zoom-scaled initial column width for the current <see cref="Scale"/>.</summary>
    public double ScaledInitialColumnWidth(double headerWidth, double widestValueWidth) =>
        Math.Min(Math.Max(headerWidth, widestValueWidth) + EffectiveCellPadding, EffectiveMaxInitialColumnWidth);

    /// <summary>Widens the row-number column so the largest row number of
    /// <paramref name="rowCount"/> rows fits (RS-001 §4). It never narrows while rows stream in.</summary>
    /// <param name="digitWidth">Width of one digit in the grid font.</param>
    /// <returns>Whether the width changed.</returns>
    public bool FitRowHeader(int rowCount, double digitWidth) =>
        FitRowHeader(rowCount, digitWidth, allowShrink: false);

    /// <summary>Fits the row-number column for <paramref name="rowCount"/> rows, optionally
    /// allowing it to shrink when the font size or zoom decreases.</summary>
    public bool FitRowHeader(int rowCount, double digitWidth, bool allowShrink)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(rowCount);
        int digits = Math.Max(1, (int)Math.Floor(Math.Log10(Math.Max(1, rowCount))) + 1);
        double width = _fixedRowHeaderWidth is { } fixedWidth
            ? Math.Round(fixedWidth * Scale, MidpointRounding.AwayFromZero)
            : Math.Max(EffectiveMinRowHeaderWidth, digits * digitWidth + EffectiveCellPadding);
        if (!allowShrink && width <= RowHeaderWidth)
            return false;
        if (Math.Abs(width - RowHeaderWidth) < 0.001)
            return false;
        RowHeaderWidth = width;
        return true;
    }

    /// <summary>Sets a column width, for example after fitting more rows.</summary>
    public void SetColumnWidth(int column, double width)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(width);
        _widths[column] = width;
        UpdateLefts();
    }

    /// <summary>Left edge of a data column in content coordinates (0 = first data column).</summary>
    public double ColumnLeft(int column) => _lefts[column];

    /// <summary>Rows whose full height fits below the header row.</summary>
    public int FullyVisibleRows(double viewportHeight) =>
        Math.Max(0, (int)Math.Floor((viewportHeight - RowHeight) / RowHeight));

    /// <summary>Rows touched by the area below the header row, the last one possibly cut.</summary>
    public int VisibleRows(double viewportHeight) =>
        Math.Max(0, (int)Math.Ceiling((viewportHeight - RowHeight) / RowHeight));

    /// <summary>Largest first-row offset: the last row ends at the bottom of the viewport.</summary>
    public int MaxFirstRow(int rowCount, double viewportHeight) =>
        Math.Max(0, rowCount - Math.Max(1, FullyVisibleRows(viewportHeight)));

    /// <summary>Width available to data columns beside the row-number column.</summary>
    public double DataViewportWidth(double viewportWidth) => Math.Max(0, viewportWidth - RowHeaderWidth);

    /// <summary>Largest horizontal offset.</summary>
    public double MaxHorizontalOffset(double viewportWidth) =>
        Math.Max(0, ColumnsWidth - DataViewportWidth(viewportWidth));

    /// <summary>Rows <c>[first, first + count)</c> to draw; never past <paramref name="rowCount"/>.</summary>
    public (int First, int Count) VisibleRowRange(int firstRow, int rowCount, double viewportHeight)
    {
        int first = Math.Clamp(firstRow, 0, rowCount);
        return (first, Math.Min(VisibleRows(viewportHeight), rowCount - first));
    }

    /// <summary>Columns <c>[first, first + count)</c> that intersect the data viewport.</summary>
    public (int First, int Count) VisibleColumnRange(double horizontalOffset, double viewportWidth)
    {
        double right = horizontalOffset + DataViewportWidth(viewportWidth);
        int first = ColumnAt(horizontalOffset);
        if (first < 0)
            return (ColumnCount, 0);
        int last = first;
        while (last + 1 < ColumnCount && _lefts[last + 1] < right)
            last++;
        return (first, last - first + 1);
    }

    /// <summary>The cell under a point of the viewport, or <see langword="null"/> when the
    /// point is outside every row or column (the blank area right of or below the cells).</summary>
    public GridCell? HitTest(double x, double y, int firstRow, double horizontalOffset, int rowCount)
    {
        if (x < 0 || y < 0)
            return null;
        int row = y < RowHeight ? -1 : firstRow + (int)Math.Floor((y - RowHeight) / RowHeight);
        if (row >= rowCount)
            return null;
        int column = x < RowHeaderWidth ? -1 : ColumnAt(x - RowHeaderWidth + horizontalOffset);
        if (x >= RowHeaderWidth && column < 0)
            return null;
        return new GridCell(row, column);
    }

    /// <summary>Row index for a drag point, clamped to <c>[0, rowCount - 1]</c>.</summary>
    public int ClampedRowAt(double y, int firstRow, int rowCount)
    {
        if (rowCount <= 0)
            return -1;
        int row = firstRow + (int)Math.Floor((y - RowHeight) / RowHeight);
        return Math.Clamp(row, 0, rowCount - 1);
    }

    /// <summary>Column index for a drag point, clamped to <c>[0, ColumnCount - 1]</c>.</summary>
    public int ClampedColumnAt(double x, double horizontalOffset)
    {
        if (ColumnCount <= 0)
            return -1;
        double contentX = x - RowHeaderWidth + horizontalOffset;
        if (contentX <= 0)
            return 0;
        if (contentX >= ColumnsWidth)
            return ColumnCount - 1;
        return ColumnAt(contentX);
    }

    /// <summary>Column whose visible right edge is within the header's resize target.</summary>
    public int ResizeColumnAt(double x, double horizontalOffset, double viewportWidth)
    {
        if (x < RowHeaderWidth || x >= viewportWidth || ColumnCount == 0)
            return -1;

        double contentX = x - RowHeaderWidth + horizontalOffset;
        int afterEdge = ColumnAt(contentX + ResizeEdgeTolerance);
        int column = afterEdge < 0 ? ColumnCount - 1 : afterEdge - 1;
        if (column < 0)
            return -1;

        double edge = _lefts[column + 1];
        return Math.Abs(edge - contentX) <= ResizeEdgeTolerance && edge > horizontalOffset
            && edge <= horizontalOffset + DataViewportWidth(viewportWidth) ? column : -1;
    }

    /// <summary>First-row offset that keeps <paramref name="row"/> fully visible, changing
    /// <paramref name="firstRow"/> as little as possible.</summary>
    public int ScrollRowIntoView(int row, int firstRow, double viewportHeight)
    {
        int page = Math.Max(1, FullyVisibleRows(viewportHeight));
        if (row < firstRow)
            return row;
        if (row >= firstRow + page)
            return row - page + 1;
        return firstRow;
    }

    /// <summary>Horizontal offset that shows <paramref name="column"/>, preferring its left edge
    /// when it is wider than the viewport.</summary>
    public double ScrollColumnIntoView(int column, double horizontalOffset, double viewportWidth)
    {
        double width = DataViewportWidth(viewportWidth);
        double left = _lefts[column];
        double right = _lefts[column + 1];
        if (left < horizontalOffset || right - left > width)
            return left;
        if (right > horizontalOffset + width)
            return right - width;
        return horizontalOffset;
    }

    /// <summary>Index of the column containing content x, or -1 past the last column.</summary>
    private int ColumnAt(double x)
    {
        if (x < 0 || x >= ColumnsWidth)
            return -1;
        int index = Array.BinarySearch(_lefts, x);
        return index >= 0 ? Math.Min(index, ColumnCount - 1) : ~index - 1;
    }

    private void UpdateLefts()
    {
        for (int i = 0; i < _widths.Length; i++)
            _lefts[i + 1] = _lefts[i] + _widths[i];
    }
}
