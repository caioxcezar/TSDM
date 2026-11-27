using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>A text drawn by <see cref="ResultGridSurface"/>: a header (row -1), a row number
/// (column -1) or a value, with the cell rectangle it was clipped to. <see cref="IsNull"/>
/// marks the text of a NULL value; <see cref="Background"/> is the fill drawn under a NULL
/// value, <see langword="null"/> when the cell keeps the plain cell background.
/// <see cref="IsLink"/> marks a value drawn as a hyperlink (RS-001 §5 Hyperlink cell).</summary>
internal readonly record struct DrawnText(GridCell Cell, Rect Bounds, string Text, bool IsNull = false, IBrush? Background = null,
    bool IsLink = false);

/// <summary>A grid line drawn by <see cref="ResultGridSurface"/>.</summary>
internal readonly record struct DrawnLine(Point Start, Point End, double Thickness);

/// <summary>Draws the visible window of one result set (RS-001 §4, §7 Data loading): the
/// frozen header row, the frozen row-number column, data cells read on demand from the row
/// store and thin grid lines. Only the rows and columns in view are read and drawn, so the
/// cost of a frame does not depend on the row count. The grid is read-only: it has no
/// editor and ignores text input.</summary>
internal sealed class ResultGridSurface : Control
{
    // Left inset of cell text; RS-001 §4 adds 12 px of padding to the text width.
    private const double TextInset = 5;
    // Rows moved by one wheel notch, and pixels moved by one horizontal notch.
    private const int WheelRows = 3;
    private const double WheelPixels = 48;
    // Formatted texts kept between frames; most visible values survive a small scroll.
    private const int TextCacheSize = 4096;
    // One pixel on, one off. DashStyle.Dot uses zero-length dashes that need round caps.
    private static readonly DashStyle FocusDots = new([1, 1], 0);
    private static readonly TextTrailingTrimming ThreeDotTrimming = new("...", isWordBased: false);
    private static readonly char[] CellControlCharacters = ['\r', '\n', '\t'];
    private static Cursor? s_handCursor;
    private static Cursor? s_resizeCursor;

    public static readonly StyledProperty<FontFamily> FontFamilyProperty =
        TextElement.FontFamilyProperty.AddOwner<ResultGridSurface>();
    public static readonly StyledProperty<double> FontSizeProperty =
        TextElement.FontSizeProperty.AddOwner<ResultGridSurface>();
    public static readonly StyledProperty<IBrush?> ForegroundProperty =
        TextElement.ForegroundProperty.AddOwner<ResultGridSurface>();
    public static readonly StyledProperty<IBrush?> CellBackgroundProperty =
        AvaloniaProperty.Register<ResultGridSurface, IBrush?>(nameof(CellBackground));
    public static readonly StyledProperty<IBrush?> NullBackgroundProperty =
        AvaloniaProperty.Register<ResultGridSurface, IBrush?>(nameof(NullBackground));
    public static readonly StyledProperty<IBrush?> HeaderBackgroundProperty =
        AvaloniaProperty.Register<ResultGridSurface, IBrush?>(nameof(HeaderBackground));
    public static readonly StyledProperty<IBrush?> EmptyBackgroundProperty =
        AvaloniaProperty.Register<ResultGridSurface, IBrush?>(nameof(EmptyBackground));
    public static readonly StyledProperty<IBrush?> GridLineBrushProperty =
        AvaloniaProperty.Register<ResultGridSurface, IBrush?>(nameof(GridLineBrush));
    public static readonly StyledProperty<IBrush?> LinkForegroundProperty =
        AvaloniaProperty.Register<ResultGridSurface, IBrush?>(nameof(LinkForeground));

    private readonly Dictionary<string, FormattedText> _texts = new(StringComparer.Ordinal);
    private readonly Dictionary<string, FormattedText> _linkTexts = new(StringComparer.Ordinal);
    private readonly Func<int, IReadOnlyList<string?>> _readRow;
    private readonly Func<int, string?, bool> _isLink;
    private readonly Func<int, string?> _headerTip;
    private readonly DispatcherTimer _headerHoverTimer;
    private GridCell? _pressedLink;
    private (IPointer Pointer, int Column, double PressX, double InitialWidth)? _resize;
    private int _hoveredColumn = -1;
    private string[] _headers;
    private Typeface _typeface;
    private int _firstRow;
    private double _horizontalOffset;
    private bool _currentCellMoved;

    static ResultGridSurface()
    {
        FocusableProperty.OverrideDefaultValue<ResultGridSurface>(true);
        AffectsRender<ResultGridSurface>(ForegroundProperty, CellBackgroundProperty, NullBackgroundProperty, HeaderBackgroundProperty,
            EmptyBackgroundProperty, GridLineBrushProperty, LinkForegroundProperty);
    }

    /// <param name="isLink">Whether a non-NULL value of a column is drawn as a hyperlink.</param>
    public ResultGridSurface(ResultGridLayout layout, IReadOnlyList<string> headers, Func<int, IReadOnlyList<string?>> readRow,
        Func<int, string?, bool> isLink, Func<int, string?> headerTip)
    {
        Layout = layout;
        _headers = [.. headers];
        _readRow = readRow;
        _isLink = isLink;
        _headerTip = headerTip;
        // This surface draws many headers on one control, so hover state is tracked per column.
        ToolTip.SetServiceEnabled(this, false);
        _headerHoverTimer = new DispatcherTimer();
        _headerHoverTimer.Tick += (_, _) =>
        {
            _headerHoverTimer.Stop();
            ToolTip.SetIsOpen(this, true);
        };
        ClipToBounds = true;
        _typeface = new Typeface(FontFamily);
    }

    /// <summary>Raised when the first row or the horizontal offset changes.</summary>
    public event EventHandler? OffsetsChanged;

    /// <summary>Raised when a hyperlink cell is clicked, or Enter is pressed on one
    /// (RS-001 §5 Hyperlink cell).</summary>
    public event EventHandler<GridCell>? LinkActivated;
    public event Action<int, double>? ColumnResized;
    public event EventHandler<int>? ColumnAutoFitRequested;

    public ResultGridLayout Layout { get; }

    public FontFamily FontFamily
    {
        get => GetValue(FontFamilyProperty);
        set => SetValue(FontFamilyProperty, value);
    }

    public double FontSize
    {
        get => GetValue(FontSizeProperty);
        set => SetValue(FontSizeProperty, value);
    }

    public IBrush? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    /// <summary>Background of data cells.</summary>
    public IBrush? CellBackground
    {
        get => GetValue(CellBackgroundProperty);
        set => SetValue(CellBackgroundProperty, value);
    }

    /// <summary>Background of a NULL value (RS-001 §5: pale yellow in the light theme).</summary>
    public IBrush? NullBackground
    {
        get => GetValue(NullBackgroundProperty);
        set => SetValue(NullBackgroundProperty, value);
    }

    /// <summary>Background of the header row and the row-number column.</summary>
    public IBrush? HeaderBackground
    {
        get => GetValue(HeaderBackgroundProperty);
        set => SetValue(HeaderBackgroundProperty, value);
    }

    /// <summary>Background right of the last column and below the last row (G-Q1: light gray).</summary>
    public IBrush? EmptyBackground
    {
        get => GetValue(EmptyBackgroundProperty);
        set => SetValue(EmptyBackgroundProperty, value);
    }

    public IBrush? GridLineBrush
    {
        get => GetValue(GridLineBrushProperty);
        set => SetValue(GridLineBrushProperty, value);
    }

    /// <summary>Text color of a hyperlink cell (RS-001 §5: blue, underlined).</summary>
    public IBrush? LinkForeground
    {
        get => GetValue(LinkForegroundProperty);
        set => SetValue(LinkForegroundProperty, value);
    }

    /// <summary>Rows the grid shows.</summary>
    public int RowCount { get; private set; }

    /// <summary>Header text of each column, as drawn.</summary>
    public IReadOnlyList<string> Headers => _headers;

    /// <summary>Index of the top data row.</summary>
    public int FirstRow
    {
        get => _firstRow;
        set => SetOffsets(value, _horizontalOffset);
    }

    public double HorizontalOffset
    {
        get => _horizontalOffset;
        set => SetOffsets(_firstRow, value);
    }

    /// <summary>The current cell (RS-001 §4: row 1, column 1 after execution), drawn with a
    /// dotted focus rectangle; <see langword="null"/> while the grid has no rows.</summary>
    public GridCell? CurrentCell { get; private set; }

    /// <summary>Data rows read from the store by the last frame.</summary>
    public int RowsReadLastFrame { get; private set; }

    /// <summary>Texts drawn by the last frame, with the cell they were drawn in.</summary>
    public IReadOnlyList<DrawnText> LastFrameTexts => _frameTexts;

    /// <summary>Grid lines drawn by the last frame.</summary>
    public IReadOnlyList<DrawnLine> LastFrameLines => _frameLines;

    private readonly List<DrawnText> _frameTexts = [];
    private readonly List<DrawnLine> _frameLines = [];

    public int MaxFirstRow => Layout.MaxFirstRow(RowCount, Bounds.Height);

    public double MaxHorizontalOffset => Layout.MaxHorizontalOffset(Bounds.Width);

    /// <summary>Width of a text in the grid font, for column and row-number fitting.</summary>
    public double MeasureText(string text) => Text(text).WidthIncludingTrailingWhitespace;

    public double MeasureCell(string? value) => MeasureText(CellText(value ?? ResultGridLayout.NullText));

    public void RefreshColumnLayout()
    {
        SetOffsets(_firstRow, _horizontalOffset);
        InvalidateVisual();
    }

    /// <summary>Shows <paramref name="rowCount"/> rows; the first one becomes current.</summary>
    public void SetRowCount(int rowCount)
    {
        RowCount = rowCount;
        if (CurrentCell == null && rowCount > 0 && Layout.ColumnCount > 0)
            CurrentCell = new GridCell(0, 0);
        SetOffsets(_firstRow, _horizontalOffset);
        InvalidateVisual();
    }

    public void SetHeaders(IReadOnlyList<string> headers)
    {
        _headers = [.. headers];
        SetHoveredColumn(-1);
        InvalidateVisual();
    }

    /// <summary>Makes <paramref name="cell"/> current and scrolls it into view.</summary>
    public void MoveCurrentCell(int row, int column)
    {
        if (RowCount == 0 || Layout.ColumnCount == 0)
            return;
        row = Math.Clamp(row, 0, RowCount - 1);
        column = Math.Clamp(column, 0, Layout.ColumnCount - 1);
        CurrentCell = new GridCell(row, column);
        _currentCellMoved = true;
        SetOffsets(Layout.ScrollRowIntoView(row, _firstRow, Bounds.Height),
            Layout.ScrollColumnIntoView(column, _horizontalOffset, Bounds.Width));
        InvalidateVisual();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == FontFamilyProperty || change.Property == FontSizeProperty
            || change.Property == ForegroundProperty || change.Property == LinkForegroundProperty)
        {
            _typeface = new Typeface(FontFamily);
            _texts.Clear();
            _linkTexts.Clear();
            InvalidateVisual();
        }
        else if (change.Property == BoundsProperty)
        {
            SetOffsets(_firstRow, _horizontalOffset);
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus(NavigationMethod.Pointer);
        var properties = e.GetCurrentPoint(this).Properties;
        _pressedLink = null;
        SetHoveredColumn(-1);
        var point = e.GetPosition(this);
        int resizeColumn = ResizeColumnAt(point);
        if (properties.PointerUpdateKind == PointerUpdateKind.LeftButtonPressed && resizeColumn >= 0)
        {
            if (e.ClickCount == 2)
                ColumnAutoFitRequested?.Invoke(this, resizeColumn);
            else
            {
                _resize = (e.Pointer, resizeColumn, point.X, Layout.ColumnWidths[resizeColumn]);
                e.Pointer.Capture(this);
            }
        }
        else if (DataCellAt(point) is { } hit)
        {
            MoveCurrentCell(hit.Row, hit.Column);
            if (properties.IsLeftButtonPressed && e.KeyModifiers == KeyModifiers.None && IsLinkCell(hit))
                _pressedLink = hit;
        }
        e.Handled = true;
    }

    /// <summary>A click opens a hyperlink cell when the button is released over the cell it
    /// was pressed on.</summary>
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_resize is { } resize && e.Pointer == resize.Pointer && e.InitialPressMouseButton == MouseButton.Left)
        {
            e.Pointer.Capture(null);
            e.Handled = true;
            return;
        }
        var pressed = _pressedLink;
        _pressedLink = null;
        if (pressed is { } cell && e.InitialPressMouseButton == MouseButton.Left && DataCellAt(e.GetPosition(this)) == cell)
        {
            e.Handled = true;
            LinkActivated?.Invoke(this, cell);
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var point = e.GetPosition(this);
        if (_resize is { } resize && e.Pointer == resize.Pointer)
        {
            double minimum = Math.Min(ResultGridLayout.MinColumnWidth, resize.InitialWidth);
            double width = Math.Max(minimum, resize.InitialWidth + point.X - resize.PressX);
            if (width != Layout.ColumnWidths[resize.Column])
                ColumnResized?.Invoke(resize.Column, width);
            Cursor = s_resizeCursor ??= new Cursor(StandardCursorType.SizeWestEast);
            e.Handled = true;
            return;
        }

        if (ResizeColumnAt(point) >= 0)
        {
            Cursor = s_resizeCursor ??= new Cursor(StandardCursorType.SizeWestEast);
            SetHoveredColumn(-1);
            return;
        }

        bool linked = DataCellAt(point) is { } cell && IsLinkCell(cell);
        Cursor = linked ? s_handCursor ??= new Cursor(StandardCursorType.Hand) : null;
        var hovered = Layout.HitTest(point.X, point.Y, _firstRow, _horizontalOffset, RowCount);
        SetHoveredColumn(hovered is { Row: -1 } header ? header.Column : -1);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        SetHoveredColumn(-1);
        if (_resize is null)
            Cursor = null;
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (_resize is { } resize && e.Pointer == resize.Pointer)
        {
            _resize = null;
            Cursor = null;
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        SetHoveredColumn(-1);
        base.OnDetachedFromVisualTree(e);
    }

    private int ResizeColumnAt(Point point) => point.Y >= 0 && point.Y < Math.Min(Layout.RowHeight, Bounds.Height)
        ? Layout.ResizeColumnAt(point.X, _horizontalOffset, Bounds.Width)
        : -1;

    private void SetHoveredColumn(int column)
    {
        if (_hoveredColumn == column)
            return;
        _hoveredColumn = column;
        _headerHoverTimer.Stop();
        ToolTip.SetIsOpen(this, false);
        var tip = column >= 0 ? _headerTip(column) : null;
        ToolTip.SetTip(this, tip);
        if (tip is null)
            return;

        int delay = ToolTip.GetShowDelay(this);
        if (delay <= 0)
            ToolTip.SetIsOpen(this, true);
        else
        {
            _headerHoverTimer.Interval = TimeSpan.FromMilliseconds(delay);
            _headerHoverTimer.Start();
        }
    }

    /// <summary>Whether <paramref name="cell"/> holds a value drawn as a hyperlink.</summary>
    public bool IsLinkCell(GridCell cell) =>
        cell.Row >= 0 && cell.Row < RowCount && cell.Column >= 0 && cell.Column < Layout.ColumnCount
        && _readRow(cell.Row)[cell.Column] is { } value && _isLink(cell.Column, value);

    private GridCell? DataCellAt(Point point) =>
        Layout.HitTest(point.X, point.Y, _firstRow, _horizontalOffset, RowCount) is { Row: >= 0, Column: >= 0 } hit
            ? hit
            : null;

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        double vertical = e.Delta.Y;
        double horizontal = e.Delta.X;
        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift) && horizontal == 0)
            (vertical, horizontal) = (0, vertical);
        bool canScrollVertically = vertical < 0 ? _firstRow < MaxFirstRow : vertical > 0 && _firstRow > 0;
        SetOffsets(_firstRow - (int)Math.Round(vertical * WheelRows), _horizontalOffset - horizontal * WheelPixels);
        // Fractional deltas can round to zero even when rows are available in that direction.
        e.Handled = horizontal != 0 || canScrollVertically;
    }

    /// <summary>RS-001 §7 Selection 4: arrows, PageUp/PageDown, Home/End and Ctrl+Home/End
    /// move the current cell. Extending a selection with Shift is R-03.</summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (CurrentCell is not { } cell)
            return;
        if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None && IsLinkCell(cell))
        {
            e.Handled = true;
            LinkActivated?.Invoke(this, cell);
            return;
        }
        bool control = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        int page = Math.Max(1, Layout.FullyVisibleRows(Bounds.Height));
        (int Row, int Column)? target = e.Key switch
        {
            Key.Up => (cell.Row - 1, cell.Column),
            Key.Down => (cell.Row + 1, cell.Column),
            Key.Left => (cell.Row, cell.Column - 1),
            Key.Right => (cell.Row, cell.Column + 1),
            Key.PageUp => (cell.Row - page, cell.Column),
            Key.PageDown => (cell.Row + page, cell.Column),
            Key.Home when control => (0, 0),
            Key.End when control => (RowCount - 1, Layout.ColumnCount - 1),
            Key.Home => (cell.Row, 0),
            Key.End => (cell.Row, Layout.ColumnCount - 1),
            _ => null
        };
        if (target is not { } move)
            return;
        MoveCurrentCell(move.Row, move.Column);
        e.Handled = true;
    }

    public override void Render(DrawingContext context)
    {
        var size = Bounds.Size;
        double rowHeight = Layout.RowHeight;
        double header = Layout.RowHeaderWidth;
        var (firstRow, rowCount) = Layout.VisibleRowRange(_firstRow, RowCount, size.Height);
        var (firstColumn, columnCount) = Layout.VisibleColumnRange(_horizontalOffset, size.Width);
        double dataRight = Math.Min(size.Width, header + Layout.ColumnsWidth - _horizontalOffset);
        double dataBottom = Math.Min(size.Height, rowHeight * (rowCount + 1));
        var line = GridLineBrush is { } lineBrush ? new Pen(lineBrush, 1) : null;

        if (EmptyBackground is { } empty)
            context.FillRectangle(empty, new Rect(size));
        if (CellBackground is { } cells && rowCount > 0)
            context.FillRectangle(cells, new Rect(header, rowHeight, dataRight - header, dataBottom - rowHeight));
        if (HeaderBackground is { } headers)
        {
            context.FillRectangle(headers, new Rect(0, 0, dataRight, rowHeight));
            context.FillRectangle(headers, new Rect(0, rowHeight, header, dataBottom - rowHeight));
        }

        // Data cells, scrolled both ways.
        _frameTexts.Clear();
        _frameLines.Clear();
        RowsReadLastFrame = 0;
        using (context.PushClip(new Rect(header, rowHeight, Math.Max(0, dataRight - header), Math.Max(0, dataBottom - rowHeight))))
        {
            for (int i = 0; i < rowCount; i++)
            {
                int row = firstRow + i;
                var values = _readRow(row);
                RowsReadLastFrame++;
                double top = rowHeight * (i + 1);
                for (int column = firstColumn; column < firstColumn + columnCount; column++)
                {
                    var cell = new GridCell(row, column);
                    var rect = CellRect(column, top);
                    if (values[column] is { } text)
                    {
                        DrawCellText(context, text, rect, cell, isLink: _isLink(column, text));
                        continue;
                    }
                    // RS-001 §5: NULL on a tinted background, except the current cell of a
                    // grid whose current cell has not moved yet (G-Q2).
                    var fill = _currentCellMoved || cell != CurrentCell ? NullBackground : null;
                    if (fill != null)
                        context.FillRectangle(fill, rect);
                    DrawCellText(context, ResultGridLayout.NullText, rect, cell, isNull: true, fill);
                }
                if (line != null)
                    HorizontalLine(context, line, header, dataRight, top + rowHeight);
            }
            if (line != null && rowCount > 0)
            {
                for (int column = firstColumn; column < firstColumn + columnCount; column++)
                    VerticalLine(context, line, CellRect(column, 0).Right, rowHeight, dataBottom);
            }
            if (CurrentCell is { } current && current.Row >= firstRow && current.Row < firstRow + rowCount
                && current.Column >= firstColumn && current.Column < firstColumn + columnCount && Foreground is { } focus)
            {
                var rect = CellRect(current.Column, rowHeight * (current.Row - firstRow + 1)).Deflate(new Thickness(1, 1, 2, 2));
                context.DrawRectangle(new Pen(focus, 1, FocusDots), PixelAligned(rect));
            }
        }

        // Header row, scrolled horizontally only.
        using (context.PushClip(new Rect(header, 0, Math.Max(0, dataRight - header), rowHeight)))
        {
            for (int column = firstColumn; column < firstColumn + columnCount; column++)
            {
                var rect = CellRect(column, 0);
                DrawCellText(context, _headers[column], rect, new GridCell(-1, column));
                if (line != null)
                    VerticalLine(context, line, rect.Right, 0, rowHeight);
            }
        }

        // Row numbers, scrolled vertically only.
        using (context.PushClip(new Rect(0, rowHeight, header, Math.Max(0, dataBottom - rowHeight))))
        {
            for (int i = 0; i < rowCount; i++)
            {
                double top = rowHeight * (i + 1);
                DrawCellText(context, (firstRow + i + 1).ToString(CultureInfo.InvariantCulture),
                    new Rect(0, top, header, rowHeight), new GridCell(firstRow + i, -1));
                if (line != null)
                    HorizontalLine(context, line, 0, header, top + rowHeight);
            }
        }

        if (line != null)
        {
            HorizontalLine(context, line, 0, dataRight, rowHeight);
            VerticalLine(context, line, header, 0, dataBottom);
        }
    }

    private Rect CellRect(int column, double top) =>
        new(Layout.RowHeaderWidth + Layout.ColumnLeft(column) - _horizontalOffset, top,
            Layout.ColumnWidths[column], Layout.RowHeight);

    private void DrawCellText(DrawingContext context, string text, Rect cell, GridCell position,
        bool isNull = false, IBrush? background = null, bool isLink = false)
    {
        if (position is { Row: >= 0, Column: >= 0 })
            text = CellText(text);
        if (text.Length == 0)
        {
            _frameTexts.Add(new DrawnText(position, cell, text, isNull, background, isLink));
            return;
        }

        double width = Math.Max(1, cell.Width - ResultGridLayout.CellPadding);
        using var clip = context.PushClip(cell.Deflate(new Thickness(0, 0, 1, 1)));
        var formatted = Text(text);
        if (position.Column >= 0 && formatted.WidthIncludingTrailingWhitespace > width)
        {
            using var trimmed = new TextLayout(text, _typeface, FontSize, isLink ? LinkForeground ?? Foreground : Foreground,
                textTrimming: ThreeDotTrimming, textDecorations: isLink ? TextDecorations.Underline : null,
                maxWidth: width, maxLines: 1);
            trimmed.Draw(context, TextOrigin(trimmed.Height));
            var line = trimmed.TextLines[0];
            if (line.HasCollapsed)
                text = string.Concat(line.TextRuns.OfType<ShapedTextRun>().Select(run => run.Text.ToString()));
        }
        else
        {
            if (isLink)
                formatted = LinkText(text);
            context.DrawText(formatted, TextOrigin(formatted.Height));
        }
        _frameTexts.Add(new DrawnText(position, cell, text, isNull, background, isLink));

        Point TextOrigin(double height) => new(cell.X + TextInset, cell.Y + Math.Max(0, (cell.Height - height) / 2));
    }

    private static string CellText(string text) => text.IndexOfAny(CellControlCharacters) >= 0
        ? text.Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ')
        : text;

    private FormattedText Text(string text)
    {
        if (_texts.TryGetValue(text, out var formatted))
            return formatted;
        if (_texts.Count >= TextCacheSize)
            _texts.Clear();
        formatted = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, _typeface,
            FontSize, Foreground);
        _texts[text] = formatted;
        return formatted;
    }

    /// <summary>A hyperlink value: the link color, underlined (RS-001 §5).</summary>
    private FormattedText LinkText(string text)
    {
        if (_linkTexts.TryGetValue(text, out var formatted))
            return formatted;
        if (_linkTexts.Count >= TextCacheSize)
            _linkTexts.Clear();
        formatted = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, _typeface,
            FontSize, LinkForeground ?? Foreground);
        formatted.SetTextDecorations(TextDecorations.Underline);
        _linkTexts[text] = formatted;
        return formatted;
    }

    private void SetOffsets(int firstRow, double horizontalOffset)
    {
        firstRow = Math.Clamp(firstRow, 0, MaxFirstRow);
        horizontalOffset = Math.Clamp(horizontalOffset, 0, MaxHorizontalOffset);
        if (firstRow == _firstRow && horizontalOffset == _horizontalOffset)
            return;
        _firstRow = firstRow;
        if (_horizontalOffset != horizontalOffset)
            SetHoveredColumn(-1);
        _horizontalOffset = horizontalOffset;
        InvalidateVisual();
        OffsetsChanged?.Invoke(this, EventArgs.Empty);
    }

    // One-pixel lines centered on half pixels so they stay thin and crisp.
    private void HorizontalLine(DrawingContext context, Pen pen, double left, double right, double bottom)
    {
        double y = Math.Round(bottom) - 0.5;
        Line(context, pen, new Point(left, y), new Point(right, y));
    }

    private void VerticalLine(DrawingContext context, Pen pen, double right, double top, double bottom)
    {
        double x = Math.Round(right) - 0.5;
        Line(context, pen, new Point(x, top), new Point(x, bottom));
    }

    private void Line(DrawingContext context, Pen pen, Point start, Point end)
    {
        _frameLines.Add(new DrawnLine(start, end, pen.Thickness));
        context.DrawLine(pen, start, end);
    }

    private static Rect PixelAligned(Rect rect) =>
        new(Math.Round(rect.X) + 0.5, Math.Round(rect.Y) + 0.5, Math.Round(rect.Width), Math.Round(rect.Height));
}
