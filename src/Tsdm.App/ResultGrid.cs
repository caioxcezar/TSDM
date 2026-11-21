using System.ComponentModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>A hyperlink cell the user opened (RS-001 §5): the column it is in, what it links
/// to and the complete value.</summary>
internal sealed record CellLinkRequest(string ColumnName, CellLinkKind Kind, string Value);

/// <summary>Read-only grid for one result set (RS-001): a <see cref="ResultGridSurface"/>
/// that draws only the visible rows of the result set's <see cref="ResultRowStore"/>
/// (QE-006 §7 Memory protection), with a vertical scroll bar in whole rows and a horizontal
/// one in pixels. Rows appended to the store appear on <see cref="Refresh"/>.</summary>
internal sealed class ResultGrid : Grid, IDisposable
{
    // RS-001 §4: row height ≈ 19 px at 100 % scaling, header row the same.
    private const double RowHeight = 19;
    // Characters of JSON-shaped values whose parse result is kept, so a frame does not parse
    // the same text again.
    private const int JsonCacheChars = 1 << 20;

    private readonly Localizer _language;
    private readonly ResultGridLayout _layout;
    private readonly double[] _headerWidths;
    private readonly double[] _valueWidths;
    private readonly bool _jsonInTextAsLink;
    private readonly Dictionary<string, bool> _jsonValues = new(StringComparer.Ordinal);
    private long _jsonCachedChars;
    private int _fittedRows;
    private bool _syncing;
    private bool _disposed;

    /// <param name="types">SQL type name of each column; values of <c>xml</c> and <c>json</c>
    /// columns, and JSON in character columns when <paramref name="jsonInTextAsLink"/> is on,
    /// are drawn as hyperlinks (RS-001 §5). Omitted, no value links.</param>
    public ResultGrid(Localizer language, IReadOnlyList<string> columns, ResultRowStore store,
        IReadOnlyList<string>? types = null, bool jsonInTextAsLink = true)
    {
        _language = language;
        Store = store;
        Columns = columns;
        Types = types ?? [.. columns.Select(_ => string.Empty)];
        _jsonInTextAsLink = jsonInTextAsLink;
        Classes.Add("resultsGrid");
        SetValue(MainWindow.KeyScopeProperty, KeyBindingScopes.ResultsGrid);
        _headerWidths = new double[columns.Count];
        _valueWidths = new double[columns.Count];
        _layout = new ResultGridLayout(new double[columns.Count], RowHeight);
        Surface = new ResultGridSurface(_layout, HeaderTexts(), store.Read, (column, value) => LinkKind(column, value) != CellLinkKind.None)
        {
            Name = "ResultCells",
            Classes = { "resultGridSurface" }
        };
        Surface.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ResultsGridName"));
        VerticalBar = new ScrollBar { Orientation = Orientation.Vertical, SmallChange = 1, IsVisible = false };
        HorizontalBar = new ScrollBar { Orientation = Orientation.Horizontal, SmallChange = 16, IsVisible = false };

        ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)];
        RowDefinitions = [new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto)];
        SetColumn(VerticalBar, 1);
        SetRow(HorizontalBar, 1);
        Children.Add(Surface);
        Children.Add(VerticalBar);
        Children.Add(HorizontalBar);

        Surface.OffsetsChanged += (_, _) => SyncBars();
        Surface.LinkActivated += (_, cell) =>
        {
            if (Store.Read(cell.Row)[cell.Column] is { } value && LinkKind(cell.Column, value) is var kind and not CellLinkKind.None)
                LinkActivated?.Invoke(this, new CellLinkRequest(Columns[cell.Column], kind, value));
        };
        Surface.SizeChanged += (_, _) => SyncBars();
        Surface.PropertyChanged += (_, args) =>
        {
            // Text widths depend on the font, which the style sets after construction.
            if (args.Property == ResultGridSurface.FontFamilyProperty || args.Property == ResultGridSurface.FontSizeProperty)
                FitColumns(remeasure: true);
        };
        VerticalBar.PropertyChanged += (_, args) =>
        {
            if (!_syncing && args.Property == RangeBase.ValueProperty)
                Surface.FirstRow = (int)Math.Round(VerticalBar.Value);
        };
        HorizontalBar.PropertyChanged += (_, args) =>
        {
            if (!_syncing && args.Property == RangeBase.ValueProperty)
                Surface.HorizontalOffset = HorizontalBar.Value;
        };
        language.PropertyChanged += OnLanguageChanged;
        FitColumns(remeasure: true);
        RegisterCommands();
    }

    private void RegisterCommands()
    {
        var scope = new CommandScope();
        scope.Register("Copy", () => { }, () => RowCount > 0 && Columns.Count > 0);
        scope.Register("CopyWithHeaders", () => { }, () => RowCount > 0 && Columns.Count > 0);
        scope.Register("SelectAll", () =>
        {
            if (RowCount > 0 && Columns.Count > 0)
                Surface.MoveCurrentCell(0, 0);
        }, () => RowCount > 0 && Columns.Count > 0);
        scope.Register("GridMoveLeft", () => MoveCell(0, -1), () => Surface.CurrentCell != null);
        scope.Register("GridMoveRight", () => MoveCell(0, 1), () => Surface.CurrentCell != null);
        scope.Register("GridMoveUp", () => MoveCell(-1, 0), () => Surface.CurrentCell != null);
        scope.Register("GridMoveDown", () => MoveCell(1, 0), () => Surface.CurrentCell != null);
        scope.Register("GridMoveRowStart", () =>
        {
            if (Surface.CurrentCell is { } cell)
                Surface.MoveCurrentCell(cell.Row, 0);
        }, () => Surface.CurrentCell != null);
        scope.Register("GridMoveRowEnd", () =>
        {
            if (Surface.CurrentCell is { } cell)
                Surface.MoveCurrentCell(cell.Row, Math.Max(0, Columns.Count - 1));
        }, () => Surface.CurrentCell != null);
        scope.Register("GridMoveFirstCell", () => Surface.MoveCurrentCell(0, 0), () => Surface.CurrentCell != null);
        scope.Register("GridMoveLastCell", () => Surface.MoveCurrentCell(Math.Max(0, RowCount - 1), Math.Max(0, Columns.Count - 1)), () => Surface.CurrentCell != null);
        scope.Register("GridMovePageUp", () => MoveCell(-Math.Max(1, _layout.FullyVisibleRows(Surface.Bounds.Height)), 0), () => Surface.CurrentCell != null);
        scope.Register("GridMovePageDown", () => MoveCell(Math.Max(1, _layout.FullyVisibleRows(Surface.Bounds.Height)), 0), () => Surface.CurrentCell != null);
        scope.Register("GridSelectLeft", () => MoveCell(0, -1), () => Surface.CurrentCell != null);
        scope.Register("GridSelectRight", () => MoveCell(0, 1), () => Surface.CurrentCell != null);
        scope.Register("GridSelectUp", () => MoveCell(-1, 0), () => Surface.CurrentCell != null);
        scope.Register("GridSelectDown", () => MoveCell(1, 0), () => Surface.CurrentCell != null);
        scope.Register("GridSelectRowStart", () =>
        {
            if (Surface.CurrentCell is { } cell)
                Surface.MoveCurrentCell(cell.Row, 0);
        }, () => Surface.CurrentCell != null);
        scope.Register("GridSelectRowEnd", () =>
        {
            if (Surface.CurrentCell is { } cell)
                Surface.MoveCurrentCell(cell.Row, Math.Max(0, Columns.Count - 1));
        }, () => Surface.CurrentCell != null);
        scope.Register("GridSelectFirstCell", () => Surface.MoveCurrentCell(0, 0), () => Surface.CurrentCell != null);
        scope.Register("GridSelectLastCell", () => Surface.MoveCurrentCell(Math.Max(0, RowCount - 1), Math.Max(0, Columns.Count - 1)), () => Surface.CurrentCell != null);
        scope.Register("GridSelectPageUp", () => MoveCell(-Math.Max(1, _layout.FullyVisibleRows(Surface.Bounds.Height)), 0), () => Surface.CurrentCell != null);
        scope.Register("GridSelectPageDown", () => MoveCell(Math.Max(1, _layout.FullyVisibleRows(Surface.Bounds.Height)), 0), () => Surface.CurrentCell != null);
        SetValue(MainWindow.CommandScopeProperty, scope);

        void MoveCell(int rowDelta, int columnDelta)
        {
            if (Surface.CurrentCell is { } cell)
                Surface.MoveCurrentCell(cell.Row + rowDelta, cell.Column + columnDelta);
        }
    }

    public ResultRowStore Store { get; }

    /// <summary>Raised when the user opens a hyperlink cell (RS-001 §5).</summary>
    public event EventHandler<CellLinkRequest>? LinkActivated;

    /// <summary>SQL type name of each column, empty when unknown.</summary>
    public IReadOnlyList<string> Types { get; }

    /// <summary>Column names as returned by the server; empty for an unnamed expression.</summary>
    public IReadOnlyList<string> Columns { get; }

    public ResultGridSurface Surface { get; }

    public ScrollBar VerticalBar { get; }

    public ScrollBar HorizontalBar { get; }

    /// <summary>Rows the grid shows; rows still in the store but not yet refreshed are not counted.</summary>
    public int RowCount => Surface.RowCount;

    /// <summary>Shows rows appended to the store since the last refresh.</summary>
    public void Refresh()
    {
        if (_disposed)
            return;
        int count = Store.Count;
        if (count == Surface.RowCount)
            return;
        FitColumns(remeasure: false, count);
        _layout.FitRowHeader(count, Surface.MeasureText("0"));
        Surface.SetRowCount(count);
        SyncBars();
    }

    public void Dispose()
    {
        _disposed = true;
        _language.PropertyChanged -= OnLanguageChanged;
        Store.Dispose();
    }

    /// <summary>RS-001 §5 Hyperlink cell for a value of <paramref name="column"/>.</summary>
    public CellLinkKind LinkKind(int column, string? value)
    {
        if (value is null)
            return CellLinkKind.None;
        var type = Types[column];
        // Parse a JSON-shaped character value once; the frame asks again for every visible cell.
        if (!_jsonInTextAsLink || type is "xml" or "json" || !CellLink.LooksLikeJsonContainer(value))
            return CellLink.Kind(type, value, _jsonInTextAsLink);
        if (!_jsonValues.TryGetValue(value, out var json))
        {
            if (_jsonCachedChars + value.Length > JsonCacheChars)
            {
                _jsonValues.Clear();
                _jsonCachedChars = 0;
            }
            json = CellLink.Kind(type, value, jsonInTextAsLink: true) == CellLinkKind.Json;
            if (value.Length <= JsonCacheChars)
            {
                _jsonValues[value] = json;
                _jsonCachedChars += value.Length;
            }
        }
        return json ? CellLinkKind.Json : CellLinkKind.None;
    }

    private string[] HeaderTexts() =>
        [.. Columns.Select(name => ResultGridLayout.HeaderText(name, _language["NoColumnName"]))];

    private void OnLanguageChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName != "Item[]")
            return;
        Surface.SetHeaders(HeaderTexts());
        FitColumns(remeasure: true);
    }

    /// <summary>RS-001 §4 Initial column width from the header and the values of the first
    /// <see cref="ResultGridLayout.FitRows"/> rows. Rows that stream in after the first refresh
    /// still count until that many have been seen; widths only grow meanwhile.</summary>
    private void FitColumns(bool remeasure, int rowCount = -1)
    {
        // Removing a disposed grid from the tree re-applies inherited font values.
        if (_disposed)
            return;
        if (rowCount < 0)
            rowCount = Surface.RowCount;
        if (remeasure)
        {
            var headers = Surface.Headers;
            for (int i = 0; i < headers.Count; i++)
                _headerWidths[i] = Surface.MeasureText(headers[i]);
            Array.Clear(_valueWidths);
            _fittedRows = 0;
        }
        int rows = Math.Min(rowCount, ResultGridLayout.FitRows);
        for (int row = _fittedRows; row < rows; row++)
        {
            var cells = Store.Read(row);
            for (int i = 0; i < cells.Count; i++)
                _valueWidths[i] = Math.Max(_valueWidths[i], Surface.MeasureText(cells[i] ?? ResultGridLayout.NullText));
        }
        if (!remeasure && rows == _fittedRows)
            return;
        _fittedRows = rows;
        for (int i = 0; i < _headerWidths.Length; i++)
            _layout.SetColumnWidth(i, ResultGridLayout.InitialColumnWidth(_headerWidths[i], _valueWidths[i]));
        Surface.InvalidateVisual();
        SyncBars();
    }

    /// <summary>Matches the scroll bars to the surface's offsets and extent. A bar shows only
    /// when there is something to scroll.</summary>
    private void SyncBars()
    {
        _syncing = true;
        try
        {
            double height = Surface.Bounds.Height;
            double width = Surface.Bounds.Width;
            int page = Math.Max(1, _layout.FullyVisibleRows(height));
            VerticalBar.Maximum = Surface.MaxFirstRow;
            VerticalBar.ViewportSize = page;
            VerticalBar.LargeChange = page;
            VerticalBar.Value = Surface.FirstRow;
            VerticalBar.IsVisible = Surface.MaxFirstRow > 0;
            double dataWidth = _layout.DataViewportWidth(width);
            HorizontalBar.Maximum = Surface.MaxHorizontalOffset;
            HorizontalBar.ViewportSize = dataWidth;
            HorizontalBar.LargeChange = Math.Max(1, dataWidth);
            HorizontalBar.Value = Surface.HorizontalOffset;
            HorizontalBar.IsVisible = Surface.MaxHorizontalOffset > 0;
        }
        finally
        {
            _syncing = false;
        }
    }
}
