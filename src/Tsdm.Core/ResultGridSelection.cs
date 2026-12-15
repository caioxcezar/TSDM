namespace Tsdm.Core;

/// <summary>An inclusive rectangular cell range in a results grid (RS-001 §7 Selection 1).</summary>
public readonly record struct GridCellRange(int TopRow, int LeftColumn, int BottomRow, int RightColumn)
{
    public bool Contains(int row, int column) =>
        row >= TopRow && row <= BottomRow && column >= LeftColumn && column <= RightColumn;

    public bool Contains(GridCell cell) => Contains(cell.Row, cell.Column);

    public long CellCount => (long)(BottomRow - TopRow + 1) * (RightColumn - LeftColumn + 1);
}

/// <summary>Selection state for one results grid (RS-001 §4, §7): a set of rectangular cell
/// ranges, the anchor cell where the dotted focus rectangle sits, and the active end moved by
/// keyboard extension. Full-column and all-cell ranges grow automatically as rows stream in.</summary>
public sealed class ResultGridSelection
{
    private enum RangeKind
    {
        Cells,
        Rows,
        Columns,
        All
    }

    private readonly record struct SelectionRange(
        RangeKind Kind,
        int AnchorRow,
        int AnchorColumn,
        int ActiveRow,
        int ActiveColumn)
    {
        public GridCellRange Materialize(int rowCount, int columnCount) => Kind switch
        {
            RangeKind.All => new GridCellRange(0, 0, rowCount - 1, columnCount - 1),
            RangeKind.Columns => new GridCellRange(
                0,
                Math.Min(AnchorColumn, ActiveColumn),
                rowCount - 1,
                Math.Max(AnchorColumn, ActiveColumn)),
            RangeKind.Rows => new GridCellRange(
                Math.Min(AnchorRow, ActiveRow),
                0,
                Math.Max(AnchorRow, ActiveRow),
                columnCount - 1),
            _ => new GridCellRange(
                Math.Min(AnchorRow, ActiveRow),
                Math.Min(AnchorColumn, ActiveColumn),
                Math.Max(AnchorRow, ActiveRow),
                Math.Max(AnchorColumn, ActiveColumn))
        };

        public bool Contains(int row, int column) => Kind switch
        {
            RangeKind.All => true,
            RangeKind.Columns => column >= Math.Min(AnchorColumn, ActiveColumn)
                && column <= Math.Max(AnchorColumn, ActiveColumn),
            RangeKind.Rows => row >= Math.Min(AnchorRow, ActiveRow)
                && row <= Math.Max(AnchorRow, ActiveRow),
            _ => row >= Math.Min(AnchorRow, ActiveRow)
                && row <= Math.Max(AnchorRow, ActiveRow)
                && column >= Math.Min(AnchorColumn, ActiveColumn)
                && column <= Math.Max(AnchorColumn, ActiveColumn)
        };
    }

    private readonly List<SelectionRange> _ranges = [];
    private int _dataRowCount;

    public int RowCount { get; private set; }

    public int ColumnCount { get; private set; }

    /// <summary>The range anchor cell (RS-001 §4, §7: drawn with the dotted focus rectangle);
    /// <see langword="null"/> while the grid has no cells.</summary>
    public GridCell? FocusCell { get; private set; }

    /// <summary>The moving end of the current range; equals <see cref="FocusCell"/> when a
    /// single cell, whole row, whole column or all cells were selected without dragging or
    /// Shift-extending.</summary>
    public GridCell? ActiveCell { get; private set; }

    /// <summary>True after the first rows arrive and before any click, selection or move
    /// (RS-001 §4, G-Q2: row 1, col 1 has a dotted rectangle and plain background even if NULL).</summary>
    public bool IsInitialUnmoved { get; private set; }

    public bool HasSelection => _ranges.Count > 0 && RowCount > 0 && ColumnCount > 0;

    /// <summary>Normalized rectangular ranges in the current selection.</summary>
    public IReadOnlyList<GridCellRange> Ranges
    {
        get
        {
            if (!HasSelection)
                return [];
            return [.. _ranges
                .Where(range => _dataRowCount > 0 || range.Kind is RangeKind.Cells or RangeKind.Rows)
                .Select(range => range.Materialize(_dataRowCount, ColumnCount))];
        }
    }

    /// <summary>Updates the grid dimensions when rows stream in or reset.</summary>
    public void SetDimensions(int rowCount, int columnCount, int? dataRowCount = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(rowCount);
        ArgumentOutOfRangeException.ThrowIfNegative(columnCount);

        RowCount = rowCount;
        _dataRowCount = dataRowCount ?? rowCount;
        ColumnCount = columnCount;

        if (rowCount == 0 || columnCount == 0)
        {
            _ranges.Clear();
            FocusCell = null;
            ActiveCell = null;
            IsInitialUnmoved = false;
            return;
        }

        if (FocusCell is null)
        {
            var first = new GridCell(0, 0);
            FocusCell = first;
            ActiveCell = first;
            IsInitialUnmoved = true;
            return;
        }

        FocusCell = Clamp(FocusCell.Value);
        ActiveCell = ActiveCell is { } active ? Clamp(active) : FocusCell;
        for (int i = 0; i < _ranges.Count; i++)
        {
            var range = _ranges[i];
            _ranges[i] = range with
            {
                AnchorRow = Math.Clamp(range.AnchorRow, 0, rowCount - 1),
                AnchorColumn = Math.Clamp(range.AnchorColumn, 0, columnCount - 1),
                ActiveRow = Math.Clamp(range.ActiveRow, 0, rowCount - 1),
                ActiveColumn = Math.Clamp(range.ActiveColumn, 0, columnCount - 1)
            };
        }
    }

    /// <summary>Whether <paramref name="row"/>, <paramref name="column"/> lies in any selected range.</summary>
    public bool IsSelected(int row, int column)
    {
        if (!HasSelection || row < 0 || row >= RowCount || column < 0 || column >= ColumnCount)
            return false;
        for (int i = 0; i < _ranges.Count; i++)
        {
            var range = _ranges[i];
            if (row >= _dataRowCount && range.Kind is RangeKind.Columns or RangeKind.All)
                continue;
            if (range.Contains(row, column))
                return true;
        }
        return false;
    }

    public bool IsSelected(GridCell cell) => IsSelected(cell.Row, cell.Column);

    public bool IsWholeRowSelected(int row) =>
        _ranges.Any(range => range.Kind == RangeKind.Rows && range.Contains(row, 0));

    public IEnumerable<int> SelectedWholeRows()
    {
        return _ranges.Where(range => range.Kind == RangeKind.Rows)
            .Select(range => range.Materialize(RowCount, ColumnCount))
            .SelectMany(range => Enumerable.Range(range.TopRow, Math.Max(0, Math.Min(_dataRowCount - 1, range.BottomRow) - range.TopRow + 1)))
            .Distinct().Order();
    }

    /// <summary>Selects a data cell: plain click replaces selection, Shift extends from the
    /// anchor, Ctrl adds a new disjoint range (RS-001 §7 Selection 2).</summary>
    public void SelectCell(int row, int column, bool extend = false, bool add = false)
    {
        if (RowCount == 0 || ColumnCount == 0)
            return;

        var target = Clamp(new GridCell(row, column));
        IsInitialUnmoved = false;

        if (extend)
        {
            var anchor = FocusCell ?? target;
            var entry = new SelectionRange(RangeKind.Cells, anchor.Row, anchor.Column, target.Row, target.Column);
            if (add && _ranges.Count > 0)
                _ranges[^1] = entry;
            else
            {
                if (!add)
                    _ranges.Clear();
                _ranges.Add(entry);
            }
            FocusCell = anchor;
            ActiveCell = target;
            return;
        }

        if (!add)
            _ranges.Clear();
        _ranges.Add(new SelectionRange(RangeKind.Cells, target.Row, target.Column, target.Row, target.Column));
        FocusCell = target;
        ActiveCell = target;
    }

    /// <summary>Updates the active range while dragging across data cells.</summary>
    public void DragToCell(int row, int column)
    {
        if (RowCount == 0 || ColumnCount == 0)
            return;

        var target = Clamp(new GridCell(row, column));
        IsInitialUnmoved = false;
        var anchor = FocusCell ?? target;
        var entry = new SelectionRange(RangeKind.Cells, anchor.Row, anchor.Column, target.Row, target.Column);
        if (_ranges.Count == 0)
            _ranges.Add(entry);
        else
            _ranges[^1] = entry;
        FocusCell = anchor;
        ActiveCell = target;
    }

    /// <summary>Selects a whole column from its header: plain click replaces, Shift selects a
    /// range of columns from the anchor, Ctrl adds a column (RS-001 §7 Selection 3).</summary>
    public void SelectColumn(int column, bool extend = false, bool add = false)
    {
        if (RowCount == 0 || ColumnCount == 0)
            return;

        column = Math.Clamp(column, 0, ColumnCount - 1);
        IsInitialUnmoved = false;

        if (extend)
        {
            int anchorRow = FocusCell?.Row ?? 0;
            int anchorColumn = FocusCell?.Column ?? column;
            var entry = new SelectionRange(RangeKind.Columns, anchorRow, anchorColumn, anchorRow, column);
            if (add && _ranges.Count > 0)
                _ranges[^1] = entry;
            else
            {
                if (!add)
                    _ranges.Clear();
                _ranges.Add(entry);
            }
            FocusCell = new GridCell(anchorRow, anchorColumn);
            ActiveCell = new GridCell(anchorRow, column);
            return;
        }

        if (!add)
            _ranges.Clear();
        _ranges.Add(new SelectionRange(RangeKind.Columns, 0, column, 0, column));
        var cell = new GridCell(0, column);
        FocusCell = cell;
        ActiveCell = cell;
    }

    /// <summary>Updates the active column range while dragging across column headers.</summary>
    public void DragToColumn(int column)
    {
        if (RowCount == 0 || ColumnCount == 0)
            return;

        column = Math.Clamp(column, 0, ColumnCount - 1);
        IsInitialUnmoved = false;
        int anchorRow = FocusCell?.Row ?? 0;
        int anchorColumn = FocusCell?.Column ?? column;
        var entry = new SelectionRange(RangeKind.Columns, anchorRow, anchorColumn, anchorRow, column);
        if (_ranges.Count == 0)
            _ranges.Add(entry);
        else
            _ranges[^1] = entry;
        FocusCell = new GridCell(anchorRow, anchorColumn);
        ActiveCell = new GridCell(anchorRow, column);
    }

    /// <summary>Selects the whole column of the current cell (RS-001 §7 Selection 4: Ctrl+Space).</summary>
    public void SelectCurrentColumn()
    {
        if (RowCount == 0 || ColumnCount == 0)
            return;

        var cell = FocusCell ?? new GridCell(0, 0);
        IsInitialUnmoved = false;
        _ranges.Clear();
        _ranges.Add(new SelectionRange(RangeKind.Columns, cell.Row, cell.Column, cell.Row, cell.Column));
        FocusCell = cell;
        ActiveCell = cell;
    }

    /// <summary>Selects a whole row from its row header: plain click replaces, Shift selects a
    /// range of rows from the anchor, Ctrl adds a row (RS-001 §7 Selection 3).</summary>
    public void SelectRow(int row, bool extend = false, bool add = false)
    {
        if (RowCount == 0 || ColumnCount == 0)
            return;

        row = Math.Clamp(row, 0, RowCount - 1);
        IsInitialUnmoved = false;

        if (extend)
        {
            int anchorRow = FocusCell?.Row ?? row;
            int anchorColumn = FocusCell?.Column ?? 0;
            var entry = new SelectionRange(RangeKind.Rows, anchorRow, anchorColumn, row, anchorColumn);
            if (add && _ranges.Count > 0)
                _ranges[^1] = entry;
            else
            {
                if (!add)
                    _ranges.Clear();
                _ranges.Add(entry);
            }
            FocusCell = new GridCell(anchorRow, anchorColumn);
            ActiveCell = new GridCell(row, anchorColumn);
            return;
        }

        if (!add)
            _ranges.Clear();
        _ranges.Add(new SelectionRange(RangeKind.Rows, row, 0, row, 0));
        var cell = new GridCell(row, 0);
        FocusCell = cell;
        ActiveCell = cell;
    }

    /// <summary>Updates the active row range while dragging across row headers.</summary>
    public void DragToRow(int row)
    {
        if (RowCount == 0 || ColumnCount == 0)
            return;

        row = Math.Clamp(row, 0, RowCount - 1);
        IsInitialUnmoved = false;
        int anchorRow = FocusCell?.Row ?? row;
        int anchorColumn = FocusCell?.Column ?? 0;
        var entry = new SelectionRange(RangeKind.Rows, anchorRow, anchorColumn, row, anchorColumn);
        if (_ranges.Count == 0)
            _ranges.Add(entry);
        else
            _ranges[^1] = entry;
        FocusCell = new GridCell(anchorRow, anchorColumn);
        ActiveCell = new GridCell(row, anchorColumn);
    }

    /// <summary>Selects the whole row of the current cell (RS-001 §7 Selection 4: Shift+Space).</summary>
    public void SelectCurrentRow()
    {
        if (RowCount == 0 || ColumnCount == 0)
            return;

        var cell = FocusCell ?? new GridCell(0, 0);
        IsInitialUnmoved = false;
        _ranges.Clear();
        _ranges.Add(new SelectionRange(RangeKind.Rows, cell.Row, cell.Column, cell.Row, cell.Column));
        FocusCell = cell;
        ActiveCell = cell;
    }

    /// <summary>Selects every cell in the grid (RS-001 §5 Corner, §7 Selection 4: Ctrl+A).</summary>
    public void SelectAll()
    {
        if (RowCount == 0 || ColumnCount == 0)
            return;

        IsInitialUnmoved = false;
        _ranges.Clear();
        _ranges.Add(new SelectionRange(RangeKind.All, 0, 0, 0, 0));
        var cell = new GridCell(0, 0);
        FocusCell = cell;
        ActiveCell = cell;
    }

    /// <summary>Moves to or extends the selection to <paramref name="row"/>, <paramref name="column"/>.</summary>
    public void MoveTo(int row, int column, bool extend = false) =>
        SelectCell(row, column, extend: extend, add: false);

    /// <summary>Moves or extends relative to the current active end.</summary>
    public void MoveBy(int rowDelta, int columnDelta, bool extend = false)
    {
        if (RowCount == 0 || ColumnCount == 0)
            return;

        var origin = ActiveCell ?? FocusCell ?? new GridCell(0, 0);
        MoveTo(origin.Row + rowDelta, origin.Column + columnDelta, extend);
    }

    private GridCell Clamp(GridCell cell) =>
        new(Math.Clamp(cell.Row, 0, RowCount - 1), Math.Clamp(cell.Column, 0, ColumnCount - 1));
}
