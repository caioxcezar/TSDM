using System.ComponentModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Threading;
using Tsdm.Core;
using Tsdm.Data;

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
    // Leave space for the headers and a data row or horizontal scrollbar after resizing.
    internal const double MinimumResizableHeight = 2 * RowHeight;
    // Characters of JSON-shaped values whose parse result is kept, so a frame does not parse
    // the same text again.
    private const int JsonCacheChars = 1 << 20;

    private readonly Localizer _language;
    private readonly ResultGridLayout _layout;
    private readonly IReadOnlyList<ResultColumn> _columns;
    private readonly double[] _headerWidths;
    private readonly double[] _valueWidths;
    private readonly bool[] _widthsOverridden;
    private readonly int[] _resizeVersions;
    private readonly bool _jsonInTextAsLink;
    private readonly Dictionary<string, bool> _jsonValues = new(StringComparer.Ordinal);
    private Func<ResultGrid, Task<bool>>? _saveExport;
    private Func<ResultGrid, bool>? _canSaveExport;
    private long _jsonCachedChars;
    private int _fittedRows;
    private bool _syncing;
    private bool _disposed;

    public ResultGrid(Localizer language, IReadOnlyList<ResultColumn> columns, ResultRowStore store,
        bool jsonInTextAsLink = true, bool retainLineBreaksOnCopy = false, bool quoteCsvOnSave = true)
    {
        _language = language;
        Store = store;
        _columns = columns;
        Columns = [.. columns.Select(column => column.Name)];
        _jsonInTextAsLink = jsonInTextAsLink;
        RetainLineBreaksOnCopy = retainLineBreaksOnCopy;
        QuoteCsvOnSave = quoteCsvOnSave;
        Classes.Add("resultsGrid");
        SetValue(MainWindow.KeyScopeProperty, KeyBindingScopes.ResultsGrid);
        _headerWidths = new double[columns.Count];
        _valueWidths = new double[columns.Count];
        _widthsOverridden = new bool[columns.Count];
        _resizeVersions = new int[columns.Count];
        _layout = new ResultGridLayout(new double[columns.Count], RowHeight);
        Selection = new ResultGridSelection();
        Selection.SetDimensions(0, columns.Count);
        Surface = new ResultGridSurface(_layout, Selection, HeaderTexts(), store.Read,
            (column, value) => LinkKind(column, value) != CellLinkKind.None, HeaderTip)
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
        Surface.ColumnResized += (column, width) =>
        {
            _resizeVersions[column]++;
            ApplyColumnWidth(column, width);
        };
        Surface.ColumnAutoFitRequested += async (_, column) => await AutoFitColumnAsync(column);
        Surface.LinkActivated += (_, cell) =>
        {
            if (Store.Read(cell.Row)[cell.Column] is { } value && LinkKind(cell.Column, value) is var kind and not CellLinkKind.None)
                LinkActivated?.Invoke(this, new CellLinkRequest(Columns[cell.Column], kind, value));
        };
        Surface.SelectionChanged += (_, _) => SelectionChanged?.Invoke(this, EventArgs.Empty);
        Surface.CopyRequested += (_, includeHeaders) => _ = CopySelectionAsync(includeHeaders);
        Surface.ContextMenu = BuildContextMenu();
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
        scope.Register("Copy", () => _ = CopySelectionAsync(includeHeaders: false), () => Selection.HasSelection);
        scope.Register("CopyWithHeaders", () => _ = CopySelectionAsync(includeHeaders: true), () => Selection.HasSelection);
        scope.Register("SelectAll", () => Surface.SelectAll(), () => RowCount > 0 && Columns.Count > 0);
        scope.Register("GridMoveLeft", () => Surface.MoveSelectionBy(0, -1, extend: false), () => Surface.CurrentCell != null);
        scope.Register("GridMoveRight", () => Surface.MoveSelectionBy(0, 1, extend: false), () => Surface.CurrentCell != null);
        scope.Register("GridMoveUp", () => Surface.MoveSelectionBy(-1, 0, extend: false), () => Surface.CurrentCell != null);
        scope.Register("GridMoveDown", () => Surface.MoveSelectionBy(1, 0, extend: false), () => Surface.CurrentCell != null);
        scope.Register("GridMoveRowStart", () =>
        {
            if ((Selection.ActiveCell ?? Surface.CurrentCell) is { } cell)
                Surface.MoveCurrentCell(cell.Row, 0, extend: false);
        }, () => Surface.CurrentCell != null);
        scope.Register("GridMoveRowEnd", () =>
        {
            if ((Selection.ActiveCell ?? Surface.CurrentCell) is { } cell)
                Surface.MoveCurrentCell(cell.Row, Math.Max(0, Columns.Count - 1), extend: false);
        }, () => Surface.CurrentCell != null);
        scope.Register("GridMoveFirstCell", () => Surface.MoveCurrentCell(0, 0, extend: false), () => Surface.CurrentCell != null);
        scope.Register("GridMoveLastCell", () => Surface.MoveCurrentCell(Math.Max(0, RowCount - 1), Math.Max(0, Columns.Count - 1), extend: false), () => Surface.CurrentCell != null);
        scope.Register("GridMovePageUp", () => Surface.MoveSelectionBy(-Math.Max(1, _layout.FullyVisibleRows(Surface.Bounds.Height)), 0, extend: false), () => Surface.CurrentCell != null);
        scope.Register("GridMovePageDown", () => Surface.MoveSelectionBy(Math.Max(1, _layout.FullyVisibleRows(Surface.Bounds.Height)), 0, extend: false), () => Surface.CurrentCell != null);
        scope.Register("GridSelectLeft", () => Surface.MoveSelectionBy(0, -1, extend: true), () => Surface.CurrentCell != null);
        scope.Register("GridSelectRight", () => Surface.MoveSelectionBy(0, 1, extend: true), () => Surface.CurrentCell != null);
        scope.Register("GridSelectUp", () => Surface.MoveSelectionBy(-1, 0, extend: true), () => Surface.CurrentCell != null);
        scope.Register("GridSelectDown", () => Surface.MoveSelectionBy(1, 0, extend: true), () => Surface.CurrentCell != null);
        scope.Register("GridSelectRowStart", () =>
        {
            if ((Selection.ActiveCell ?? Surface.CurrentCell) is { } cell)
                Surface.MoveCurrentCell(cell.Row, 0, extend: true);
        }, () => Surface.CurrentCell != null);
        scope.Register("GridSelectRowEnd", () =>
        {
            if ((Selection.ActiveCell ?? Surface.CurrentCell) is { } cell)
                Surface.MoveCurrentCell(cell.Row, Math.Max(0, Columns.Count - 1), extend: true);
        }, () => Surface.CurrentCell != null);
        scope.Register("GridSelectFirstCell", () => Surface.MoveCurrentCell(0, 0, extend: true), () => Surface.CurrentCell != null);
        scope.Register("GridSelectLastCell", () => Surface.MoveCurrentCell(Math.Max(0, RowCount - 1), Math.Max(0, Columns.Count - 1), extend: true), () => Surface.CurrentCell != null);
        scope.Register("GridSelectPageUp", () => Surface.MoveSelectionBy(-Math.Max(1, _layout.FullyVisibleRows(Surface.Bounds.Height)), 0, extend: true), () => Surface.CurrentCell != null);
        scope.Register("GridSelectPageDown", () => Surface.MoveSelectionBy(Math.Max(1, _layout.FullyVisibleRows(Surface.Bounds.Height)), 0, extend: true), () => Surface.CurrentCell != null);
        scope.Register("GridSelectColumn", () => Surface.SelectCurrentColumn(), () => Surface.CurrentCell != null);
        scope.Register("GridSelectRow", () => Surface.SelectCurrentRow(), () => Surface.CurrentCell != null);
        SetValue(MainWindow.CommandScopeProperty, scope);
    }

    public void RegisterExport(Func<ResultGrid, Task<bool>> save, Func<ResultGrid, bool> canSave)
    {
        _saveExport = save;
        _canSaveExport = canSave;
        GetValue(MainWindow.CommandScopeProperty)!.Register("SaveResultsAs", async () => await save(this), () => canSave(this));
    }

    /// <summary>Copies the selected cells to the clipboard as tab-delimited text (RS-002 §7).</summary>
    public async Task<bool> CopySelectionAsync(bool includeHeaders)
    {
        if (_disposed || !Selection.HasSelection)
            return false;
        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is null)
            return false;
        var text = GridResultClipboard.Format(Selection, Surface.Headers, Store, includeHeaders, RetainLineBreaksOnCopy);
        await clipboard.SetTextAsync(text);
        return true;
    }

    private ContextMenu BuildContextMenu()
    {
        var copy = CreateItem("GridCopy", "GridCopyMenuAction", KeyGesture.Parse("Ctrl+C"));
        copy.Click += async (_, _) => await CopySelectionAsync(includeHeaders: false);

        var copyWithHeaders = CreateItem("GridCopyWithHeaders", "GridCopyWithHeadersMenuAction", KeyGesture.Parse("Ctrl+Shift+C"));
        copyWithHeaders.Click += async (_, _) => await CopySelectionAsync(includeHeaders: true);

        var selectAll = CreateItem("GridSelectAll", "GridSelectAllMenuAction", KeyGesture.Parse("Ctrl+A"));
        selectAll.Click += (_, _) => Surface.SelectAll();

        var save = CreateItem("GridSaveResultsAs", "GridExportMenuAction");
        save.Click += async (_, _) =>
        {
            if (_saveExport is { } export)
                await export(this);
        };

        var menu = new ContextMenu
        {
            Name = "ResultGridContextMenu",
            Items =
            {
                copy,
                copyWithHeaders,
                selectAll,
                new Separator(),
                save
            }
        };

        void SyncEnabled()
        {
            bool hasSelection = Selection.HasSelection;
            copy.IsEnabled = hasSelection;
            copyWithHeaders.IsEnabled = hasSelection;
            selectAll.IsEnabled = RowCount > 0 && Columns.Count > 0;
            save.IsEnabled = _canSaveExport?.Invoke(this) ?? false;
        }

        menu.Opening += (_, _) => SyncEnabled();
        menu.Opened += (_, _) => SyncEnabled();
        SyncEnabled();
        return menu;

        MenuItem CreateItem(string name, string labelKey, KeyGesture? gesture = null)
        {
            var item = new MenuItem { Name = name, InputGesture = gesture };
            item.Bind(MenuItem.HeaderProperty, LocExtension.Bind(_language, labelKey));
            return item;
        }
    }

    public ResultRowStore Store { get; }

    /// <summary>Whether "Retain CR/LF on copy or save" is enabled for this grid (RS-002 §7).</summary>
    public bool RetainLineBreaksOnCopy { get; set; }

    /// <summary>Whether "Quote strings containing list separators when saving .csv results" is enabled
    /// for this grid (QE-008 §5, RS-002 §5).</summary>
    public bool QuoteCsvOnSave { get; set; }

    /// <summary>Current cell and rectangular selection ranges for this grid (RS-001 §7).</summary>
    public ResultGridSelection Selection { get; }

    /// <summary>Raised when the grid selection changes.</summary>
    public event EventHandler? SelectionChanged;

    /// <summary>Raised when the user opens a hyperlink cell (RS-001 §5).</summary>
    public event EventHandler<CellLinkRequest>? LinkActivated;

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
        var type = _columns[column].SqlType;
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

    private string? HeaderTip(int index)
    {
        var column = _columns[index];
        if (string.IsNullOrEmpty(column.SqlType))
            return null;
        string declaration = column.TypeDeclaration;
        return column.Nullable switch
        {
            true => _language.Format("ResultColumnNullableType", declaration),
            false => _language.Format("ResultColumnNonNullableType", declaration),
            null => declaration
        };
    }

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
            {
                _resizeVersions[i]++;
                _headerWidths[i] = Surface.MeasureText(headers[i]);
            }
            Array.Clear(_valueWidths);
            _fittedRows = 0;
        }
        int rows = Math.Min(rowCount, ResultGridLayout.FitRows);
        for (int row = _fittedRows; row < rows; row++)
        {
            var cells = Store.Read(row);
            for (int i = 0; i < cells.Count; i++)
                if (!_widthsOverridden[i] && _valueWidths[i] < ResultGridLayout.MaxInitialColumnWidth - ResultGridLayout.CellPadding)
                    _valueWidths[i] = Math.Max(_valueWidths[i], Surface.MeasureCell(cells[i]));
        }
        if (!remeasure && rows == _fittedRows)
            return;
        _fittedRows = rows;
        for (int i = 0; i < _headerWidths.Length; i++)
            if (!_widthsOverridden[i])
                _layout.SetColumnWidth(i, ResultGridLayout.InitialColumnWidth(_headerWidths[i], _valueWidths[i]));
        Surface.RefreshColumnLayout();
        SyncBars();
    }

    private async Task AutoFitColumnAsync(int column)
    {
        int version = ++_resizeVersions[column];
        double width = _headerWidths[column] + ResultGridLayout.CellPadding;
        int rows = RowCount;
        for (int row = 0; row < rows && width < ResultGridLayout.MaxAutoFitColumnWidth; row++)
        {
            // A fit can scan a large disk-backed result. Let input and rendering run between slices.
            if (row > 0 && row % 128 == 0)
            {
                await Dispatcher.Yield(DispatcherPriority.Background);
                if (_disposed || version != _resizeVersions[column])
                    return;
            }
            width = Math.Max(width, Surface.MeasureCell(Store.Read(row)[column]) + ResultGridLayout.CellPadding);
        }
        ApplyColumnWidth(column, Math.Min(width, ResultGridLayout.MaxAutoFitColumnWidth));
    }

    private void ApplyColumnWidth(int column, double width)
    {
        _widthsOverridden[column] = true;
        _layout.SetColumnWidth(column, width);
        Surface.RefreshColumnLayout();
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
