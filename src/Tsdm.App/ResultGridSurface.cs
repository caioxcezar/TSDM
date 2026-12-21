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
/// marks the text of a NULL value; <see cref="Background"/> is the fill drawn under a selected
/// or NULL cell, <see langword="null"/> when the cell keeps the plain cell background.
/// <see cref="IsLink"/> marks a value drawn as a hyperlink (RS-001 §5 Hyperlink cell);
/// <see cref="IsSelected"/> marks a selected data cell (RS-001 §7 Selection).</summary>
internal readonly record struct DrawnText(GridCell Cell, Rect Bounds, string Text, bool IsNull = false, IBrush? Background = null,
    bool IsLink = false, bool IsSelected = false);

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
    private readonly bool _editRows;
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
    public static readonly StyledProperty<IBrush?> SelectionBackgroundProperty =
        AvaloniaProperty.Register<ResultGridSurface, IBrush?>(nameof(SelectionBackground));
    public static readonly StyledProperty<IBrush?> InactiveSelectionBackgroundProperty =
        AvaloniaProperty.Register<ResultGridSurface, IBrush?>(nameof(InactiveSelectionBackground));
    public static readonly StyledProperty<IBrush?> HeaderBackgroundProperty =
        AvaloniaProperty.Register<ResultGridSurface, IBrush?>(nameof(HeaderBackground));
    public static readonly StyledProperty<IBrush?> EmptyBackgroundProperty =
        AvaloniaProperty.Register<ResultGridSurface, IBrush?>(nameof(EmptyBackground));
    public static readonly StyledProperty<IBrush?> GridLineBrushProperty =
        AvaloniaProperty.Register<ResultGridSurface, IBrush?>(nameof(GridLineBrush));
    public static readonly StyledProperty<IBrush?> LinkForegroundProperty =
        AvaloniaProperty.Register<ResultGridSurface, IBrush?>(nameof(LinkForeground));
    public static readonly StyledProperty<IBrush?> LinkBackgroundProperty =
        AvaloniaProperty.Register<ResultGridSurface, IBrush?>(nameof(LinkBackground));
    public static readonly StyledProperty<IBrush?> NullForegroundProperty =
        AvaloniaProperty.Register<ResultGridSurface, IBrush?>(nameof(NullForeground));
    public static readonly StyledProperty<IBrush?> ReadOnlyCellBackgroundProperty =
        AvaloniaProperty.Register<ResultGridSurface, IBrush?>(nameof(ReadOnlyCellBackground));
    public static readonly StyledProperty<IBrush?> ErrorRowHeaderBrushProperty =
        AvaloniaProperty.Register<ResultGridSurface, IBrush?>(nameof(ErrorRowHeaderBrush));
    public static readonly StyledProperty<FontWeight> PlainTextFontWeightProperty =
        AvaloniaProperty.Register<ResultGridSurface, FontWeight>(nameof(PlainTextFontWeight), FontWeight.Normal);
    public static readonly StyledProperty<FontWeight> NullFontWeightProperty =
        AvaloniaProperty.Register<ResultGridSurface, FontWeight>(nameof(NullFontWeight), FontWeight.Normal);
    public static readonly StyledProperty<FontWeight> LinkFontWeightProperty =
        AvaloniaProperty.Register<ResultGridSurface, FontWeight>(nameof(LinkFontWeight), FontWeight.Normal);

    private enum DragMode
    {
        Cells,
        Rows,
        Columns
    }

    private readonly Dictionary<string, FormattedText> _headerTexts = new(StringComparer.Ordinal);
    private readonly Dictionary<string, FormattedText> _texts = new(StringComparer.Ordinal);
    private readonly Dictionary<string, FormattedText> _nullTexts = new(StringComparer.Ordinal);
    private readonly Dictionary<string, FormattedText> _linkTexts = new(StringComparer.Ordinal);
    private readonly Func<int, IReadOnlyList<string?>> _readRow;
    private readonly Func<int, string?, bool> _isLink;
    private readonly Func<int, string?> _headerTip;
    private readonly DispatcherTimer _headerHoverTimer;
    private GridCell? _pressedLink;
    private (IPointer Pointer, int Column, double PressX, double InitialWidth)? _resize;
    private (IPointer Pointer, DragMode Mode)? _drag;
    private int _hoveredColumn = -1;
    private string[] _headers;
    private Typeface _headerTypeface;
    private Typeface _plainTypeface;
    private Typeface _nullTypeface;
    private Typeface _linkTypeface;
    private int _firstRow;
    private double _horizontalOffset;

    static ResultGridSurface()
    {
        FocusableProperty.OverrideDefaultValue<ResultGridSurface>(true);
        AffectsRender<ResultGridSurface>(ForegroundProperty, CellBackgroundProperty, NullBackgroundProperty,
            NullForegroundProperty, ReadOnlyCellBackgroundProperty, ErrorRowHeaderBrushProperty,
            SelectionBackgroundProperty, InactiveSelectionBackgroundProperty,
            HeaderBackgroundProperty, EmptyBackgroundProperty, GridLineBrushProperty,
            LinkForegroundProperty, LinkBackgroundProperty,
            PlainTextFontWeightProperty, NullFontWeightProperty, LinkFontWeightProperty);
    }

    /// <param name="isLink">Whether a non-NULL value of a column is drawn as a hyperlink.</param>
    public ResultGridSurface(ResultGridLayout layout, ResultGridSelection selection, IReadOnlyList<string> headers,
        Func<int, IReadOnlyList<string?>> readRow, Func<int, string?, bool> isLink, Func<int, string?> headerTip,
        bool editRows = false)
    {
        Layout = layout;
        Selection = selection;
        _headers = [.. headers];
        _readRow = readRow;
        _isLink = isLink;
        _headerTip = headerTip;
        _editRows = editRows;
        // This surface draws many headers on one control, so hover state is tracked per column.
        ToolTip.SetServiceEnabled(this, false);
        _headerHoverTimer = new DispatcherTimer();
        _headerHoverTimer.Tick += (_, _) =>
        {
            _headerHoverTimer.Stop();
            ToolTip.SetIsOpen(this, true);
        };
        ClipToBounds = true;
        RebuildTypefaces();
    }

    /// <summary>Raised when the first row or the horizontal offset changes.</summary>
    public event EventHandler? OffsetsChanged;

    /// <summary>Raised when a hyperlink cell is clicked, or Enter is pressed on one
    /// (RS-001 §5 Hyperlink cell).</summary>
    public event EventHandler<GridCell>? LinkActivated;
    public event Action<int, double>? ColumnResized;
    public event EventHandler<int>? ColumnAutoFitRequested;
    /// <summary>Raised when the grid selection changes.</summary>
    public event EventHandler? SelectionChanged;
    /// <summary>Raised when Ctrl+C or Ctrl+Shift+C is pressed directly on the surface;
    /// the argument is <see langword="true"/> for Copy with Headers.</summary>
    public event EventHandler<bool>? CopyRequested;
    /// <summary>Raised when Ctrl+wheel is rolled over the surface (RS-001 §6); the argument is
    /// the vertical wheel delta.</summary>
    public event EventHandler<double>? ZoomWheelRequested;

    /// <summary>Optional read-only check for Edit Top Rows cells (OE-007 §5, §7.8, #9).</summary>
    public Func<int, int, bool>? IsCellReadOnly { get; set; }

    /// <summary>Optional row-header glyph state provider for Edit Top Rows (OE-007 §5).</summary>
    public Func<int, EditRowHeaderState>? GetRowHeaderState { get; set; }
    public Func<int, bool>? InterceptColumnHeaderClick { get; set; }
    public GridCell? LastRightClickedHit { get; private set; }

    /// <summary>Optional hook that intercepts a selection or navigation operation whose resulting active row is
    /// <c>targetRow</c>. Receives <c>targetRow</c> and a continuation receiving the active <see cref="ResultGridSurface"/>
    /// and a row-index shift (e.g. <c>-1</c> when an earlier row was deleted during commit) to replay the exact
    /// selection operation after saving. Return <see langword="true"/> to defer/cancel the immediate selection change.</summary>
    public Func<int, Action<ResultGridSurface, int>, bool>? InterceptRowChange { get; set; }

    /// <summary>Raised when F2 or double-click requests editing a cell in Edit Top Rows (OE-007 §7.3, §8).</summary>
    public event EventHandler<GridCell>? EditCellRequested;

    /// <summary>Raised when printable text input starts editing the current cell in Edit Top Rows (OE-007 §7.3).</summary>
    public event EventHandler<(GridCell Cell, string Text)>? TextInputEditRequested;

    /// <summary>Raised when Esc is pressed in Edit Top Rows (OE-007 §7.3, #5).</summary>
    public event EventHandler<GridCell>? CancelEditRequested;

    /// <summary>Raised when Ctrl+0 is pressed in Edit Top Rows (OE-007 §7.7a, #10).</summary>
    public event EventHandler<GridCell>? SetNullRequested;

    /// <summary>Raised when Tab or Shift+Tab is pressed in Edit Top Rows (OE-007 §8).</summary>
    public event EventHandler<(GridCell Cell, bool Backward)>? TabNavigationRequested;

    /// <summary>Raised when Enter is pressed in Edit Top Rows (OE-007 §8).</summary>
    public event EventHandler<GridCell>? CommitRowKeyRequested;

    /// <summary>Raised when Ctrl+R is pressed in Edit Top Rows (OE-007 §6, §8).</summary>
    public event EventHandler? ReloadRequested;

    public ResultGridLayout Layout { get; }

    public ResultGridSelection Selection { get; }
    internal int? PlaceholderRow { get; private set; }

    internal bool CanEditPlaceholder { get; set; }

    private int SelectableRowCount => RowCount + (CanEditPlaceholder && PlaceholderRow.HasValue ? 1 : 0);

    internal event EventHandler? PasteRequested;
    internal event EventHandler? DeleteRowsRequested;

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

    /// <summary>Background of selected cells while the grid has focus (RS-001 §7 Selection 5).</summary>
    public IBrush? SelectionBackground
    {
        get => GetValue(SelectionBackgroundProperty);
        set => SetValue(SelectionBackgroundProperty, value);
    }

    /// <summary>Muted background of selected cells while the grid does not have focus (RS-001 §7 Selection 5).</summary>
    public IBrush? InactiveSelectionBackground
    {
        get => GetValue(InactiveSelectionBackgroundProperty);
        set => SetValue(InactiveSelectionBackgroundProperty, value);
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

    /// <summary>Optional background fill for an unselected hyperlink cell (DLG-010 Fonts and Colors).</summary>
    public IBrush? LinkBackground
    {
        get => GetValue(LinkBackgroundProperty);
        set => SetValue(LinkBackgroundProperty, value);
    }

    /// <summary>Optional foreground color override for NULL cells (DLG-010 Fonts and Colors).</summary>
    public IBrush? NullForeground
    {
        get => GetValue(NullForegroundProperty);
        set => SetValue(NullForegroundProperty, value);
    }

    /// <summary>Background fill for read-only cells in Edit Top Rows (OE-007 §5).</summary>
    public IBrush? ReadOnlyCellBackground
    {
        get => GetValue(ReadOnlyCellBackgroundProperty);
        set => SetValue(ReadOnlyCellBackgroundProperty, value);
    }

    /// <summary>Foreground brush for the red '!' error badge in the Edit Top Rows row header (OE-007 §5).</summary>
    public IBrush? ErrorRowHeaderBrush
    {
        get => GetValue(ErrorRowHeaderBrushProperty);
        set => SetValue(ErrorRowHeaderBrushProperty, value);
    }

    /// <summary>Font weight for plain data cells (DLG-010 Fonts and Colors).</summary>
    public FontWeight PlainTextFontWeight
    {
        get => GetValue(PlainTextFontWeightProperty);
        set => SetValue(PlainTextFontWeightProperty, value);
    }

    /// <summary>Font weight for NULL cells (DLG-010 Fonts and Colors).</summary>
    public FontWeight NullFontWeight
    {
        get => GetValue(NullFontWeightProperty);
        set => SetValue(NullFontWeightProperty, value);
    }

    /// <summary>Font weight for hyperlink cells (DLG-010 Fonts and Colors).</summary>
    public FontWeight LinkFontWeight
    {
        get => GetValue(LinkFontWeightProperty);
        set => SetValue(LinkFontWeightProperty, value);
    }

    /// <summary>Data rows currently shown by the grid.</summary>
    public int RowCount { get; private set; }

    private int DisplayRowCount => RowCount + (PlaceholderRow.HasValue ? 1 : 0);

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

    /// <summary>The focused cell for query results and the active cell for the editable grid.</summary>
    public GridCell? CurrentCell => _editRows ? Selection.ActiveCell ?? Selection.FocusCell : Selection.FocusCell;

    /// <summary>The cell where the dotted focus rectangle was drawn in the last frame, or
    /// <see langword="null"/> if none was visible.</summary>
    public GridCell? LastFrameFocusCell { get; private set; }

    /// <summary>Data rows read from the store by the last frame.</summary>
    public int RowsReadLastFrame { get; private set; }

    /// <summary>Texts drawn by the last frame, with the cell they were drawn in.</summary>
    public IReadOnlyList<DrawnText> LastFrameTexts => _frameTexts;

    /// <summary>Grid lines drawn by the last frame.</summary>
    public IReadOnlyList<DrawnLine> LastFrameLines => _frameLines;

    private readonly List<DrawnText> _frameTexts = [];
    private readonly List<DrawnLine> _frameLines = [];

    public int MaxFirstRow => Layout.MaxFirstRow(DisplayRowCount, Bounds.Height);

    public double MaxHorizontalOffset => Layout.MaxHorizontalOffset(Bounds.Width);

    /// <summary>Width of a text in the grid header/plain font, for column and row-number fitting.</summary>
    public double MeasureText(string text) => HeaderText(text).WidthIncludingTrailingWhitespace;

    public double MeasureCell(string? value) => value is null
        ? NullFormattedText(ResultGridLayout.NullText).WidthIncludingTrailingWhitespace
        : PlainText(CellText(value)).WidthIncludingTrailingWhitespace;

    /// <summary>Height of a single line in the current grid font, used to compute row height without clipping.</summary>
    public double MeasureLineHeight() => Math.Max(HeaderText("Ag").Height, PlainText("Ag").Height);

    public void RefreshColumnLayout()
    {
        SetOffsets(_firstRow, _horizontalOffset);
        InvalidateVisual();
    }

    /// <summary>Shows <paramref name="rowCount"/> rows; the first one becomes current.</summary>
    public void SetRowCount(int rowCount, bool showPlaceholder)
    {
        RowCount = rowCount;
        PlaceholderRow = showPlaceholder ? rowCount : null;
        Selection.SetDimensions(SelectableRowCount, Layout.ColumnCount, RowCount);
        SetOffsets(_firstRow, _horizontalOffset);
        InvalidateVisual();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    public void SetHeaders(IReadOnlyList<string> headers)
    {
        _headers = [.. headers];
        SetHoveredColumn(-1);
        InvalidateVisual();
    }

    /// <summary>Returns the pixel bounds of a visible data cell relative to this surface, or null if scrolled out of view.</summary>
    public Rect? GetCellBounds(int row, int column)
    {
        if (row < 0 || row >= SelectableRowCount || column < 0 || column >= Layout.ColumnCount)
            return null;
        double top = Layout.RowHeight * (row - _firstRow + 1);
        if (top < Layout.RowHeight || top >= Bounds.Height)
            return null;
        var rect = CellRect(column, top);
        if (rect.Right <= Layout.RowHeaderWidth || rect.X >= Bounds.Width)
            return null;
        double left = Math.Max(Layout.RowHeaderWidth, rect.X);
        double right = Math.Min(Bounds.Width, rect.Right);
        double bottom = Math.Min(Bounds.Height, rect.Bottom);
        return right > left && bottom > top ? new Rect(left, top, right - left, bottom - top) : null;
    }

    /// <summary>Moves to or extends the selection to <paramref name="row"/>, <paramref name="column"/>
    /// and scrolls the active cell into view.</summary>
    public void MoveCurrentCell(int row, int column, bool extend = false)
    {
        if (SelectableRowCount == 0 || Layout.ColumnCount == 0)
            return;
        int targetRow = Math.Clamp(row, 0, SelectableRowCount - 1);
        int targetColumn = Math.Clamp(column, 0, Layout.ColumnCount - 1);
        if (InterceptRowChange?.Invoke(targetRow, (surface, rowShift) =>
                surface.ApplyMoveCurrentCell(targetRow + rowShift, targetColumn, extend)) == true)
            return;
        ApplyMoveCurrentCell(targetRow, targetColumn, extend);
    }

    internal void ApplyMoveCurrentCell(int row, int column, bool extend = false)
    {
        if (SelectableRowCount == 0 || Layout.ColumnCount == 0)
            return;
        int targetRow = Math.Clamp(row, 0, SelectableRowCount - 1);
        int targetColumn = Math.Clamp(column, 0, Layout.ColumnCount - 1);
        Selection.MoveTo(targetRow, targetColumn, extend);
        ScrollCellIntoView(Selection.ActiveCell ?? Selection.FocusCell);
        InvalidateVisual();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Moves or extends the selection relative to the active end and scrolls it into view.</summary>
    public void MoveSelectionBy(int rowDelta, int columnDelta, bool extend = false)
    {
        if (SelectableRowCount == 0 || Layout.ColumnCount == 0)
            return;
        var origin = Selection.ActiveCell ?? CurrentCell ?? new GridCell(0, 0);
        MoveCurrentCell(origin.Row + rowDelta, origin.Column + columnDelta, extend);
    }

    /// <summary>Selects every cell in the grid (RS-001 §7 Selection 4: Ctrl+A).</summary>
    public void SelectAll()
    {
        if (RowCount == 0 || Layout.ColumnCount == 0)
            return;
        if (_editRows && InterceptRowChange?.Invoke(0, static (surface, _) => surface.ApplySelectAll()) == true)
            return;
        ApplySelectAll();
    }

    internal void ApplySelectAll()
    {
        if (RowCount == 0 || Layout.ColumnCount == 0)
            return;
        Selection.SelectAll();
        InvalidateVisual();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Selects the whole column of the current cell (RS-001 §7 Selection 4: Ctrl+Space).</summary>
    public void SelectCurrentColumn()
    {
        if (RowCount == 0 || Layout.ColumnCount == 0)
            return;
        var anchor = Selection.FocusCell ?? new GridCell(0, 0);
        if (_editRows && InterceptRowChange?.Invoke(anchor.Row, (surface, rowShift) =>
            {
                surface.RestoreSelectionAnchor(anchor, rowShift);
                surface.ApplySelectCurrentColumn();
            }) == true)
            return;
        ApplySelectCurrentColumn();
    }

    internal void ApplySelectCurrentColumn()
    {
        if (RowCount == 0 || Layout.ColumnCount == 0)
            return;
        Selection.SelectCurrentColumn();
        InvalidateVisual();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Selects the whole row of the current cell (RS-001 §7 Selection 4: Shift+Space).</summary>
    public void SelectCurrentRow()
    {
        if (SelectableRowCount == 0 || Layout.ColumnCount == 0)
            return;
        var anchor = Selection.FocusCell ?? new GridCell(0, 0);
        if (_editRows && InterceptRowChange?.Invoke(anchor.Row, (surface, rowShift) =>
            {
                surface.RestoreSelectionAnchor(anchor, rowShift);
                surface.ApplySelectCurrentRow();
            }) == true)
            return;
        ApplySelectCurrentRow();
    }

    internal void ApplySelectCurrentRow()
    {
        if (SelectableRowCount == 0 || Layout.ColumnCount == 0)
            return;
        Selection.SelectCurrentRow();
        InvalidateVisual();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    internal GridCell? ApplySelectCell(int row, int column, bool extend, bool add)
    {
        if (SelectableRowCount == 0 || Layout.ColumnCount == 0)
            return null;
        int targetRow = Math.Clamp(row, 0, SelectableRowCount - 1);
        int targetColumn = Math.Clamp(column, 0, Layout.ColumnCount - 1);
        var cell = new GridCell(targetRow, targetColumn);
        Selection.SelectCell(targetRow, targetColumn, extend: extend, add: add);
        ScrollCellIntoView(cell);
        InvalidateVisual();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
        return cell;
    }

    internal void ApplySelectColumn(int column, bool extend, bool add)
    {
        if (RowCount == 0 || Layout.ColumnCount == 0)
            return;
        Selection.SelectColumn(column, extend: extend, add: add);
        InvalidateVisual();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    private void RestoreSelectionAnchor(GridCell anchor, int rowShift)
    {
        var target = new GridCell(anchor.Row + rowShift, anchor.Column);
        if (Selection.FocusCell != target)
            Selection.MoveTo(target.Row, target.Column);
    }

    internal void ApplySelectRow(int row, bool extend, bool add)
    {
        if (SelectableRowCount == 0 || Layout.ColumnCount == 0)
            return;
        int targetRow = Math.Clamp(row, 0, SelectableRowCount - 1);
        Selection.SelectRow(targetRow, extend: extend, add: add);
        InvalidateVisual();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    internal void ApplyDragToCell(int row, int column)
    {
        if (SelectableRowCount == 0 || Layout.ColumnCount == 0)
            return;
        int targetRow = Math.Clamp(row, 0, SelectableRowCount - 1);
        int targetColumn = Math.Clamp(column, 0, Layout.ColumnCount - 1);
        Selection.DragToCell(targetRow, targetColumn);
        ScrollCellIntoView(new GridCell(targetRow, targetColumn));
        InvalidateVisual();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    internal void ApplyDragToRow(int row)
    {
        if (SelectableRowCount == 0 || Layout.ColumnCount == 0)
            return;
        int targetRow = Math.Clamp(row, 0, SelectableRowCount - 1);
        Selection.DragToRow(targetRow);
        SetOffsets(Layout.ScrollRowIntoView(targetRow, _firstRow, Bounds.Height), _horizontalOffset);
        InvalidateVisual();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    private void ScrollCellIntoView(GridCell? cell)
    {
        if (cell is not { } target)
            return;
        SetOffsets(Layout.ScrollRowIntoView(target.Row, _firstRow, Bounds.Height),
            Layout.ScrollColumnIntoView(target.Column, _horizontalOffset, Bounds.Width));
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        InvalidateVisual();
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        InvalidateVisual();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == FontFamilyProperty || change.Property == FontSizeProperty
            || change.Property == ForegroundProperty || change.Property == NullForegroundProperty
            || change.Property == LinkForegroundProperty || change.Property == PlainTextFontWeightProperty
            || change.Property == NullFontWeightProperty || change.Property == LinkFontWeightProperty)
        {
            RebuildTypefaces();
            _headerTexts.Clear();
            _texts.Clear();
            _nullTexts.Clear();
            _linkTexts.Clear();
            InvalidateVisual();
        }
        else if (change.Property == BoundsProperty)
        {
            SetOffsets(_firstRow, _horizontalOffset);
        }
    }

    private void RebuildTypefaces()
    {
        _headerTypeface = new Typeface(FontFamily);
        _plainTypeface = new Typeface(FontFamily, weight: PlainTextFontWeight);
        _nullTypeface = new Typeface(FontFamily, _editRows ? FontStyle.Italic : FontStyle.Normal, NullFontWeight);
        _linkTypeface = new Typeface(FontFamily, weight: LinkFontWeight);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus(NavigationMethod.Pointer);
        var properties = e.GetCurrentPoint(this).Properties;
        _pressedLink = null;
        _drag = null;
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
            e.Handled = true;
            return;
        }

        var hit = Layout.HitTest(point.X, point.Y, _firstRow, _horizontalOffset, SelectableRowCount);
        if (properties.PointerUpdateKind == PointerUpdateKind.LeftButtonPressed && hit is { } target)
        {
            bool shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
            bool control = e.KeyModifiers.HasFlag(KeyModifiers.Control);
            if (target is { Row: -1, Column: -1 })
            {
                SelectAll();
            }
            else if (target.Row == -1)
            {
                int targetColumn = target.Column;
                if (InterceptColumnHeaderClick?.Invoke(targetColumn) == true)
                {
                    e.Handled = true;
                    return;
                }
                var anchor = Selection.FocusCell ?? new GridCell(0, targetColumn);
                int targetRow = shift ? anchor.Row : 0;
                if (_editRows && InterceptRowChange?.Invoke(targetRow, (surface, rowShift) =>
                    {
                        if (shift)
                            surface.RestoreSelectionAnchor(anchor, rowShift);
                        surface.ApplySelectColumn(targetColumn, shift, control);
                    }) == true)
                {
                    e.Handled = true;
                    return;
                }
                ApplySelectColumn(targetColumn, shift, control);
                _drag = (e.Pointer, DragMode.Columns);
                e.Pointer.Capture(this);
            }
            else if (target.Column == -1)
            {
                int targetRow = target.Row;
                if (_editRows && InterceptRowChange?.Invoke(targetRow, (surface, rowShift) =>
                        surface.ApplySelectRow(targetRow + rowShift, shift, control)) == true)
                {
                    e.Handled = true;
                    return;
                }
                ApplySelectRow(targetRow, shift, control);
                _drag = (e.Pointer, DragMode.Rows);
                e.Pointer.Capture(this);
            }
            else
            {
                int targetRow = target.Row;
                int targetColumn = target.Column;
                bool editOnReplay = _editRows && !shift && !control && e.ClickCount == 2;
                if (_editRows && InterceptRowChange?.Invoke(targetRow, (surface, rowShift) =>
                    {
                        var replayed = surface.ApplySelectCell(targetRow + rowShift, targetColumn, shift, control);
                        if (editOnReplay && replayed is { } editTarget)
                            surface.EditCellRequested?.Invoke(surface, editTarget);
                    }) == true)
                {
                    e.Handled = true;
                    return;
                }
                ApplySelectCell(targetRow, targetColumn, shift, control);
                _drag = (e.Pointer, DragMode.Cells);
                e.Pointer.Capture(this);
                if (!shift && !control && e.KeyModifiers == KeyModifiers.None && IsLinkCell(target))
                    _pressedLink = target;
                if (editOnReplay)
                {
                    _drag = null;
                    e.Pointer.Capture(null);
                    EditCellRequested?.Invoke(this, target);
                }
            }
        }
        else if (properties.PointerUpdateKind == PointerUpdateKind.RightButtonPressed)
        {
            LastRightClickedHit = hit;
            if (_editRows && hit is { Row: >= 0, Column: -1 } header)
            {
                if (!Selection.IsWholeRowSelected(header.Row) &&
                    InterceptRowChange?.Invoke(header.Row, (surface, shift) =>
                        surface.ApplySelectRow(header.Row + shift, extend: false, add: false)) != true)
                    ApplySelectRow(header.Row, extend: false, add: false);
            }
            else if (hit is { Row: >= 0, Column: >= 0 } rightHit && !Selection.IsSelected(rightHit))
            {
                if (_editRows && InterceptRowChange?.Invoke(rightHit.Row, (surface, rowShift) =>
                        surface.ApplySelectCell(rightHit.Row + rowShift, rightHit.Column, extend: false, add: false)) == true)
                {
                    e.Handled = true;
                    return;
                }
                ApplySelectCell(rightHit.Row, rightHit.Column, extend: false, add: false);
            }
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
        if (_drag is { } drag && e.Pointer == drag.Pointer && e.InitialPressMouseButton == MouseButton.Left)
        {
            _drag = null;
            e.Pointer.Capture(null);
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
            double minimum = Math.Min(Layout.EffectiveMinColumnWidth, resize.InitialWidth);
            double width = Math.Max(minimum, resize.InitialWidth + point.X - resize.PressX);
            if (width != Layout.ColumnWidths[resize.Column])
                ColumnResized?.Invoke(resize.Column, width);
            Cursor = s_resizeCursor ??= new Cursor(StandardCursorType.SizeWestEast);
            e.Handled = true;
            return;
        }

        if (_drag is { } drag && e.Pointer == drag.Pointer)
        {
            switch (drag.Mode)
            {
                case DragMode.Cells:
                    {
                        int row = Layout.ClampedRowAt(point.Y, _firstRow, SelectableRowCount);
                        int column = Layout.ClampedColumnAt(point.X, _horizontalOffset);
                        if (row >= 0 && column >= 0)
                        {
                            if (_editRows && InterceptRowChange?.Invoke(row, (surface, rowShift) =>
                                    surface.ApplyDragToCell(row + rowShift, column)) == true)
                            {
                                _drag = null;
                                e.Pointer.Capture(null);
                                e.Handled = true;
                                return;
                            }
                            var cell = new GridCell(row, column);
                            if (_pressedLink is { } link && link != cell)
                                _pressedLink = null;
                            Selection.DragToCell(row, column);
                            ScrollCellIntoView(cell);
                            InvalidateVisual();
                        }
                        break;
                    }
                case DragMode.Columns:
                    {
                        int column = Layout.ClampedColumnAt(point.X, _horizontalOffset);
                        if (column >= 0)
                        {
                            Selection.DragToColumn(column);
                            SetOffsets(_firstRow, Layout.ScrollColumnIntoView(column, _horizontalOffset, Bounds.Width));
                            InvalidateVisual();
                        }
                        break;
                    }
                case DragMode.Rows:
                    {
                        int row = Layout.ClampedRowAt(point.Y, _firstRow, SelectableRowCount);
                        if (row >= 0)
                        {
                            if (_editRows && InterceptRowChange?.Invoke(row, (surface, rowShift) =>
                                    surface.ApplyDragToRow(row + rowShift)) == true)
                            {
                                _drag = null;
                                e.Pointer.Capture(null);
                                e.Handled = true;
                                return;
                            }
                            Selection.DragToRow(row);
                            SetOffsets(Layout.ScrollRowIntoView(row, _firstRow, Bounds.Height), _horizontalOffset);
                            InvalidateVisual();
                        }
                        break;
                    }
            }
            e.Handled = true;
            return;
        }

        if (ResizeColumnAt(point) >= 0)
        {
            Cursor = s_resizeCursor ??= new Cursor(StandardCursorType.SizeWestEast);
            SetHoveredColumn(-1);
            return;
        }

        bool linked = DataCellAt(point) is { } hoveredCell && IsLinkCell(hoveredCell);
        Cursor = linked ? s_handCursor ??= new Cursor(StandardCursorType.Hand) : null;
        var hovered = Layout.HitTest(point.X, point.Y, _firstRow, _horizontalOffset, SelectableRowCount);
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
        if (_drag is { } drag && e.Pointer == drag.Pointer)
            _drag = null;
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
        Layout.HitTest(point.X, point.Y, _firstRow, _horizontalOffset, SelectableRowCount) is { Row: >= 0, Column: >= 0 } hit
            ? hit
            : null;

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control) && e.Delta.Y != 0)
        {
            ZoomWheelRequested?.Invoke(this, e.Delta.Y);
            e.Handled = true;
            return;
        }
        double vertical = e.Delta.Y;
        double horizontal = e.Delta.X;
        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift) && horizontal == 0)
            (vertical, horizontal) = (0, vertical);
        bool canScrollVertically = vertical < 0 ? _firstRow < MaxFirstRow : vertical > 0 && _firstRow > 0;
        SetOffsets(_firstRow - (int)Math.Round(vertical * WheelRows), _horizontalOffset - horizontal * WheelPixels);
        // Fractional deltas can round to zero even when rows are available in that direction.
        e.Handled = horizontal != 0 || canScrollVertically;
    }

    /// <summary>RS-001 §7 Selection 4: arrows, Shift+arrows, Ctrl+A, Ctrl+Home/End, Home/End,
    /// PageUp/PageDown, Ctrl+Space and Shift+Space.</summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled)
            return;
        if (_editRows && e.Key == Key.R && e.KeyModifiers == KeyModifiers.Control)
        {
            ReloadRequested?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
            return;
        }
        if (_editRows && e.Key == Key.V && e.KeyModifiers == KeyModifiers.Control)
        {
            PasteRequested?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
            return;
        }
        if (_editRows && e.Key == Key.Delete && e.KeyModifiers == KeyModifiers.None)
        {
            DeleteRowsRequested?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
            return;
        }
        if (CurrentCell is not { } cell)
            return;
        if (_editRows)
        {
            bool editControl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
            bool editShift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
            bool editAlt = e.KeyModifiers.HasFlag(KeyModifiers.Alt);
            if (!editAlt)
            {
                if (e.Key == Key.F2 && !editControl && !editShift)
                {
                    EditCellRequested?.Invoke(this, cell);
                    e.Handled = true;
                    return;
                }
                if (e.Key == Key.Escape && !editControl && !editShift)
                {
                    CancelEditRequested?.Invoke(this, cell);
                    e.Handled = true;
                    return;
                }
                if ((e.Key == Key.D0 || e.Key == Key.NumPad0) && editControl && !editShift)
                {
                    SetNullRequested?.Invoke(this, cell);
                    e.Handled = true;
                    return;
                }
                if (e.Key == Key.Tab && !editControl)
                {
                    TabNavigationRequested?.Invoke(this, (cell, editShift));
                    e.Handled = true;
                    return;
                }
                if (e.Key == Key.Enter && !editControl && !editShift)
                {
                    CommitRowKeyRequested?.Invoke(this, cell);
                    e.Handled = true;
                    return;
                }
            }
        }
        if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None && IsLinkCell(cell))
        {
            e.Handled = true;
            LinkActivated?.Invoke(this, cell);
            return;
        }
        bool control = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        bool shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        bool alt = e.KeyModifiers.HasFlag(KeyModifiers.Alt);
        if (alt)
            return;
        if (e.Key == Key.C && control)
        {
            if (Selection.HasSelection)
                CopyRequested?.Invoke(this, shift);
            e.Handled = true;
            return;
        }
        if (e.Key == Key.A && control && !shift)
        {
            SelectAll();
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Space && control && !shift)
        {
            SelectCurrentColumn();
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Space && shift && !control)
        {
            SelectCurrentRow();
            e.Handled = true;
            return;
        }
        var origin = Selection.ActiveCell ?? cell;
        int page = Math.Max(1, Layout.FullyVisibleRows(Bounds.Height));
        (int Row, int Column)? target = e.Key switch
        {
            Key.Up => (origin.Row - 1, origin.Column),
            Key.Down => (origin.Row + 1, origin.Column),
            Key.Left => (origin.Row, origin.Column - 1),
            Key.Right => (origin.Row, origin.Column + 1),
            Key.PageUp => (origin.Row - page, origin.Column),
            Key.PageDown => (origin.Row + page, origin.Column),
            Key.Home when control => (0, 0),
            Key.End when control => (SelectableRowCount - 1, Layout.ColumnCount - 1),
            Key.Home => (origin.Row, 0),
            Key.End => (origin.Row, Layout.ColumnCount - 1),
            _ => null
        };
        if (target is not { } move)
            return;
        MoveCurrentCell(move.Row, move.Column, extend: shift);
        e.Handled = true;
    }

    protected override void OnTextInput(TextInputEventArgs e)
    {
        base.OnTextInput(e);
        if (e.Handled || !_editRows || CurrentCell is not { } cell)
            return;
        if (string.IsNullOrEmpty(e.Text) || char.IsControl(e.Text[0]))
            return;
        TextInputEditRequested?.Invoke(this, (cell, e.Text));
        e.Handled = true;
    }

    public override void Render(DrawingContext context)
    {
        var size = Bounds.Size;
        double rowHeight = Layout.RowHeight;
        double header = Layout.RowHeaderWidth;
        var (firstRow, rowCount) = Layout.VisibleRowRange(_firstRow, DisplayRowCount, size.Height);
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
        LastFrameFocusCell = null;
        var selectionBrush = IsFocused ? SelectionBackground : InactiveSelectionBackground ?? SelectionBackground;
        using (context.PushClip(new Rect(header, rowHeight, Math.Max(0, dataRight - header), Math.Max(0, dataBottom - rowHeight))))
        {
            for (int i = 0; i < rowCount; i++)
            {
                int row = firstRow + i;
                var values = row == PlaceholderRow && !CanEditPlaceholder ? null : _readRow(row);
                if (values != null)
                    RowsReadLastFrame++;
                double top = rowHeight * (i + 1);
                for (int column = firstColumn; column < firstColumn + columnCount; column++)
                {
                    var cell = new GridCell(row, column);
                    var rect = CellRect(column, top);
                    bool selected = Selection.IsSelected(row, column);
                    bool readOnlyCell = _editRows && IsCellReadOnly?.Invoke(row, column) == true;
                    var readOnlyFill = readOnlyCell ? ReadOnlyCellBackground ?? HeaderBackground : null;
                    if (values?[column] is { } text)
                    {
                        bool isLink = _isLink(column, text);
                        var cellFill = selected ? selectionBrush : (readOnlyFill ?? (isLink ? LinkBackground : null));
                        if (cellFill != null)
                            context.FillRectangle(cellFill, rect);
                        DrawCellText(context, text, rect, cell, isNull: false, cellFill, isLink: isLink,
                            isSelected: selected);
                        continue;
                    }
                    // RS-001 §5, §7: selection fill replaces the NULL tint while selected;
                    // otherwise NULL gets a tinted background, except the unmoved first cell (G-Q2).
                    var fill = selected
                        ? selectionBrush
                        : (readOnlyFill ?? (!Selection.IsInitialUnmoved || cell != CurrentCell ? NullBackground : null));
                    if (fill != null)
                        context.FillRectangle(fill, rect);
                    DrawCellText(context, ResultGridLayout.NullText, rect, cell, isNull: true, fill, isLink: false,
                        isSelected: selected);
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
                LastFrameFocusCell = current;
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
                int row = firstRow + i;
                var headerState = _editRows ? GetEditRowHeaderState(row) : EditRowHeaderState.None;
                var headerText = _editRows ? FormatRowHeaderGlyph(headerState) : (row + 1).ToString(CultureInfo.InvariantCulture);
                DrawCellText(context, headerText, new Rect(0, top, header, rowHeight), new GridCell(row, -1),
                    foregroundOverride: headerState == EditRowHeaderState.Error ? ErrorRowHeaderBrush : null);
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

    private EditRowHeaderState GetEditRowHeaderState(int row)
    {
        if (GetRowHeaderState is { } provider)
            return provider(row);
        if (row == PlaceholderRow)
            return EditRowHeaderState.Placeholder;
        return row == (Selection.ActiveCell ?? CurrentCell)?.Row ? EditRowHeaderState.Current : EditRowHeaderState.None;
    }

    private static string FormatRowHeaderGlyph(EditRowHeaderState state) => state switch
    {
        EditRowHeaderState.Current => "▶",
        EditRowHeaderState.Editing => "✎",
        EditRowHeaderState.Error => "!",
        EditRowHeaderState.Placeholder => "*",
        _ => string.Empty
    };

    private Rect CellRect(int column, double top) =>
        new(Layout.RowHeaderWidth + Layout.ColumnLeft(column) - _horizontalOffset, top,
            Layout.ColumnWidths[column], Layout.RowHeight);

    private void DrawCellText(DrawingContext context, string text, Rect cell, GridCell position,
        bool isNull = false, IBrush? background = null, bool isLink = false, bool isSelected = false,
        IBrush? foregroundOverride = null)
    {
        if (position is { Row: >= 0, Column: >= 0 })
            text = CellText(text);
        if (text.Length == 0)
        {
            _frameTexts.Add(new DrawnText(position, cell, text, isNull, background, isLink, isSelected));
            return;
        }

        double width = Math.Max(1, cell.Width - Layout.EffectiveCellPadding);
        double textInset = Math.Max(3, Math.Round(TextInset * Layout.Scale, MidpointRounding.AwayFromZero));
        using var clip = context.PushClip(cell.Deflate(new Thickness(0, 0, 1, 1)));
        bool isHeaderOrRowNumber = position.Row < 0 || position.Column < 0;
        var formatted = foregroundOverride != null
            ? new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, _headerTypeface, FontSize, foregroundOverride)
            : isHeaderOrRowNumber
                ? HeaderText(text)
                : isNull
                    ? NullFormattedText(text)
                    : isLink
                        ? LinkText(text)
                        : PlainText(text);
        if (position.Column >= 0 && formatted.WidthIncludingTrailingWhitespace > width)
        {
            var typeface = isHeaderOrRowNumber
                ? _headerTypeface
                : isNull
                    ? _nullTypeface
                    : isLink
                        ? _linkTypeface
                        : _plainTypeface;
            var brush = isHeaderOrRowNumber
                ? Foreground
                : isNull
                    ? NullForeground ?? Foreground
                    : isLink
                        ? LinkForeground ?? Foreground
                        : Foreground;
            using var trimmed = new TextLayout(text, typeface, FontSize, brush,
                textTrimming: ThreeDotTrimming, textDecorations: isLink ? TextDecorations.Underline : null,
                maxWidth: width, maxLines: 1);
            trimmed.Draw(context, TextOrigin(trimmed.Height));
            var line = trimmed.TextLines[0];
            if (line.HasCollapsed)
                text = string.Concat(line.TextRuns.OfType<ShapedTextRun>().Select(run => run.Text.ToString()));
        }
        else
        {
            context.DrawText(formatted, TextOrigin(formatted.Height));
        }
        _frameTexts.Add(new DrawnText(position, cell, text, isNull, background, isLink, isSelected));

        Point TextOrigin(double height) => new(cell.X + textInset, cell.Y + Math.Max(0, (cell.Height - height) / 2));
    }

    internal static string CellText(string text) => text.IndexOfAny(CellControlCharacters) >= 0
        ? text.Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ')
        : text;

    private FormattedText HeaderText(string text)
    {
        if (_headerTexts.TryGetValue(text, out var formatted))
            return formatted;
        if (_headerTexts.Count >= TextCacheSize)
            _headerTexts.Clear();
        formatted = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, _headerTypeface,
            FontSize, Foreground);
        _headerTexts[text] = formatted;
        return formatted;
    }

    private FormattedText PlainText(string text)
    {
        if (_texts.TryGetValue(text, out var formatted))
            return formatted;
        if (_texts.Count >= TextCacheSize)
            _texts.Clear();
        formatted = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, _plainTypeface,
            FontSize, Foreground);
        _texts[text] = formatted;
        return formatted;
    }

    private FormattedText NullFormattedText(string text)
    {
        if (_nullTexts.TryGetValue(text, out var formatted))
            return formatted;
        if (_nullTexts.Count >= TextCacheSize)
            _nullTexts.Clear();
        formatted = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, _nullTypeface,
            FontSize, NullForeground ?? Foreground);
        _nullTexts[text] = formatted;
        return formatted;
    }

    /// <summary>A hyperlink value: the link color, underlined (RS-001 §5).</summary>
    private FormattedText LinkText(string text)
    {
        if (_linkTexts.TryGetValue(text, out var formatted))
            return formatted;
        if (_linkTexts.Count >= TextCacheSize)
            _linkTexts.Clear();
        formatted = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, _linkTypeface,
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
