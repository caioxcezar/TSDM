using System.ComponentModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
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
    private const double RowHeight = ResultGridLayout.DefaultRowHeight;
    // Leave space for the headers and a data row or horizontal scrollbar after resizing.
    internal const double MinimumResizableHeight = 2 * RowHeight;
    // Characters of JSON-shaped values whose parse result is kept, so a frame does not parse
    // the same text again.
    private const int JsonCacheChars = 1 << 20;

    private readonly Localizer _language;
    private readonly SettingsStore? _settings;
    private readonly ResultGridLayout _layout;
    private readonly IReadOnlyList<ResultColumn> _columns;
    private readonly double[] _headerWidths;
    private readonly double[] _valueWidths;
    private readonly bool[] _widthsOverridden;
    private readonly int[] _resizeVersions;
    private readonly bool _jsonInTextAsLink;
    private readonly bool _editRows;
    private readonly Func<int, IReadOnlyList<string?>> _readRow;
    private readonly Func<int>? _rowCountOverride;
    private readonly Dictionary<string, bool> _jsonValues = new(StringComparer.Ordinal);
    private Func<ResultGrid, Task<bool>>? _saveExport;
    private Func<ResultGrid, bool>? _canSaveExport;
    private Func<Task>? _pageSetup;
    private Func<Task>? _print;
    private Func<bool>? _canPrint;
    private Action? _editRowsReload;
    private Action? _editRowsSetNull;
    private Func<bool>? _editRowsCanSetNull;
    private Action? _editRowsPaste;
    private Action? _editRowsDelete;
    private Func<bool>? _editRowsCanPaste;
    private Func<bool>? _editRowsCanDelete;
    private long _jsonCachedChars;
    private int _fittedRows;
    private int _zoomPercent;
    private bool _syncing;
    private bool _suppressSurfaceRefit;
    private bool _disposed;

    public ResultGrid(Localizer language, IReadOnlyList<ResultColumn> columns, ResultRowStore store,
        bool jsonInTextAsLink = true, bool retainLineBreaksOnCopy = false, bool quoteCsvOnSave = true,
        SettingsStore? settings = null, int zoomPercent = GridZoom.DefaultPercent, bool editRows = false,
        Func<int, IReadOnlyList<string?>>? readRowOverride = null, Func<int>? rowCountOverride = null)
    {
        _language = language;
        _settings = settings;
        _zoomPercent = GridZoom.Clamp(zoomPercent);
        Store = store;
        _readRow = readRowOverride ?? store.Read;
        _rowCountOverride = rowCountOverride;
        _columns = columns;
        Columns = [.. columns.Select(column => column.Name)];
        _jsonInTextAsLink = jsonInTextAsLink;
        _editRows = editRows;
        RetainLineBreaksOnCopy = retainLineBreaksOnCopy;
        QuoteCsvOnSave = quoteCsvOnSave;
        Classes.Add("resultsGrid");
        SetValue(MainWindow.KeyScopeProperty, KeyBindingScopes.ResultsGrid);
        _headerWidths = new double[columns.Count];
        _valueWidths = new double[columns.Count];
        _widthsOverridden = new bool[columns.Count];
        _resizeVersions = new int[columns.Count];
        _layout = new ResultGridLayout(new double[columns.Count], RowHeight, editRows ? 24 : null);
        _layout.SetScale(GridZoom.ScaleFactor(_zoomPercent));
        Selection = new ResultGridSelection();
        Selection.SetDimensions(0, columns.Count);
        Surface = new ResultGridSurface(_layout, Selection, HeaderTexts(), _readRow,
            (column, value) => LinkKind(column, value) != CellLinkKind.None, HeaderTip, editRows)
        {
            Name = "ResultCells",
            Classes = { "resultGridSurface" }
        };
        Surface.Bind(AutomationProperties.NameProperty,
            LocExtension.Bind(language, editRows ? "EditRowsGridName" : "ResultsGridName"));
        VerticalBar = new ScrollBar { Orientation = Orientation.Vertical, SmallChange = 1, IsVisible = false };
        HorizontalBar = new ScrollBar { Orientation = Orientation.Horizontal, SmallChange = 16, IsVisible = false };

        ColumnDefinitions = [new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto)];
        RowDefinitions = [new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto)];
        SetColumn(VerticalBar, 1);
        SetRow(HorizontalBar, 1);
        Children.Add(Surface);
        if (editRows)
        {
            EditorOverlay = new Canvas { ClipToBounds = true, IsVisible = false };
            Children.Add(EditorOverlay);
        }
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
            if (_readRow(cell.Row)[cell.Column] is { } value && LinkKind(cell.Column, value) is var kind and not CellLinkKind.None)
                LinkActivated?.Invoke(this, new CellLinkRequest(Columns[cell.Column], kind, value));
        };
        Surface.SelectionChanged += (_, _) => SelectionChanged?.Invoke(this, EventArgs.Empty);
        Surface.CopyRequested += (_, includeHeaders) => _ = CopySelectionAsync(includeHeaders);
        Surface.ZoomWheelRequested += (_, deltaY) =>
        {
            if (ZoomWheelRequested is { } handler)
                handler(this, deltaY);
            else
                ZoomPercent = GridZoom.StepWheel(ZoomPercent, deltaY);
        };
        Surface.ContextMenu = BuildContextMenu();
        Surface.SizeChanged += (_, _) => SyncBars();
        Surface.PropertyChanged += (_, args) =>
        {
            // Text widths and row height depend on the font, which styles or settings may set after construction.
            if (!_suppressSurfaceRefit && (args.Property == ResultGridSurface.FontFamilyProperty
                || args.Property == ResultGridSurface.FontSizeProperty
                || args.Property == ResultGridSurface.PlainTextFontWeightProperty
                || args.Property == ResultGridSurface.NullFontWeightProperty))
            {
                UpdateLayoutForCurrentFont();
            }
        };
        ResourcesChanged += (_, _) =>
        {
            if (_presenterFont != PresenterTypography.EnvironmentFont)
                ApplyFontsAndColors();
        };
        Surface.ActualThemeVariantChanged += (_, _) => ApplyFontsAndColors();
        AttachedToVisualTree += (_, _) => ApplyFontsAndColors();
        if (_settings != null)
            _settings.Changed += OnSettingsChanged;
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
        ApplyFontsAndColors();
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

    internal void RegisterPrinting(Func<Func<QueryPrintSource>, Task> print, Func<Task> setup, Func<bool> canPrint)
    {
        _pageSetup = setup;
        _print = () => print(CreatePrintSource);
        _canPrint = canPrint;
        GetValue(MainWindow.CommandScopeProperty)!.Register("Print", async () => await _print(), canPrint);
    }

    internal QueryPrintSource CreatePrintSource() => new(null, Grid: new PrintGridData(HeaderTexts(),
        _layout.ColumnWidths.Select(width => width / _layout.Scale * 72 / 96).ToArray(), RowCount, _readRow));

    internal void RegisterEditRowsActions(Action onReload, Action onSetNull, Func<bool> canSetNull,
        Action onPaste, Func<bool> canPaste, Action onDelete, Func<bool> canDelete)
    {
        _editRowsReload = onReload;
        _editRowsSetNull = onSetNull;
        _editRowsCanSetNull = canSetNull;
        _editRowsPaste = onPaste;
        _editRowsCanPaste = canPaste;
        _editRowsDelete = onDelete;
        _editRowsCanDelete = canDelete;
    }

    /// <summary>Copies the selected cells to the clipboard as tab-delimited text (RS-002 §7).</summary>
    public async Task<bool> CopySelectionAsync(bool includeHeaders)
    {
        if (_disposed || !Selection.HasSelection)
            return false;
        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is null)
            return false;
        var text = GridResultClipboard.Format(Selection, Surface.Headers, _readRow, includeHeaders, RetainLineBreaksOnCopy);
        await clipboard.SetTextAsync(text);
        return true;
    }

    private ContextMenu BuildContextMenu()
    {
        var executeSql = CreateItem("EditRowsExecuteSql", "EditRowsExecuteSqlMenuAction", KeyGesture.Parse("Ctrl+R"));
        executeSql.Click += (_, _) => _editRowsReload?.Invoke();

        var copy = CreateItem("GridCopy", "GridCopyMenuAction", KeyGesture.Parse("Ctrl+C"));
        copy.Click += async (_, _) => await CopySelectionAsync(includeHeaders: false);

        var copyWithHeaders = CreateItem("GridCopyWithHeaders", "GridCopyWithHeadersMenuAction", KeyGesture.Parse("Ctrl+Shift+C"));
        copyWithHeaders.Click += async (_, _) => await CopySelectionAsync(includeHeaders: true);

        var selectAll = CreateItem("GridSelectAll", "GridSelectAllMenuAction", KeyGesture.Parse("Ctrl+A"));
        selectAll.Click += (_, _) => Surface.SelectAll();

        var paste = CreateItem("EditRowsPaste", "Paste", KeyGesture.Parse("Ctrl+V"));
        paste.Click += (_, _) => _editRowsPaste?.Invoke();
        var delete = CreateItem("EditRowsDelete", "Delete", new KeyGesture(Key.Delete));
        delete.Click += (_, _) => _editRowsDelete?.Invoke();

        var setNull = CreateItem("EditRowsSetNull", "EditRowsSetNullMenuAction", KeyGesture.Parse("Ctrl+D0"));
        setNull.Click += (_, _) => _editRowsSetNull?.Invoke();

        var save = CreateItem("GridSaveResultsAs", "GridExportMenuAction");
        save.Click += async (_, _) =>
        {
            if (_saveExport is { } export)
                await export(this);
        };

        var setup = CreateItem("GridPageSetup", "GridPageSetupMenuAction");
        setup.Click += async (_, _) =>
        {
            if (_canPrint?.Invoke() == true && _pageSetup is { } show)
                await show();
        };
        var print = CreateItem("GridPrint", "GridPrintMenuAction");
        print.Click += async (_, _) =>
        {
            if (_canPrint?.Invoke() == true && _print is { } show)
                await show();
        };

        var menu = new ContextMenu
        {
            Name = "ResultGridContextMenu"
        };
        if (_editRows)
        {
            menu.Items.Add(executeSql);
            menu.Items.Add(new Separator());
        }
        menu.Items.Add(copy);
        if (_editRows)
        {
            menu.Items.Add(paste);
            menu.Items.Add(delete);
        }
        menu.Items.Add(copyWithHeaders);
        menu.Items.Add(selectAll);
        if (_editRows)
        {
            menu.Items.Add(new Separator());
            menu.Items.Add(setNull);
        }
        else
        {
            menu.Items.Add(new Separator());
            menu.Items.Add(save);
            menu.Items.Add(new Separator());
            menu.Items.Add(setup);
            menu.Items.Add(print);
        }

        void SyncEnabled()
        {
            bool hasSelection = Selection.HasSelection;
            executeSql.IsEnabled = _editRowsReload != null;
            copy.IsEnabled = hasSelection;
            copyWithHeaders.IsEnabled = hasSelection;
            selectAll.IsEnabled = RowCount > 0 && Columns.Count > 0;
            paste.IsEnabled = _editRowsCanPaste?.Invoke() ?? false;
            delete.IsEnabled = _editRowsCanDelete?.Invoke() ?? false;
            setNull.IsEnabled = _editRowsCanSetNull?.Invoke() ?? false;
            save.IsEnabled = _canSaveExport?.Invoke(this) ?? false;
            setup.IsEnabled = print.IsEnabled = _canPrint?.Invoke() == true;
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

    /// <summary>Raised when Ctrl+wheel is rolled over the grid surface (RS-001 §6).</summary>
    public event EventHandler<double>? ZoomWheelRequested;

    /// <summary>Raised when <see cref="ZoomPercent"/> changes.</summary>
    public event EventHandler? ZoomPercentChanged;

    /// <summary>Zoom percentage for this grid (RS-001 §6: 50–400 %, default 100 %).</summary>
    public int ZoomPercent
    {
        get => _zoomPercent;
        set
        {
            var clamped = GridZoom.Clamp(value);
            if (clamped == _zoomPercent)
                return;
            double ratio = (double)clamped / _zoomPercent;
            _zoomPercent = clamped;
            _layout.SetScale(GridZoom.ScaleFactor(_zoomPercent));
            for (int i = 0; i < _widthsOverridden.Length; i++)
            {
                if (_widthsOverridden[i])
                {
                    double scaled = Math.Max(_layout.EffectiveMinColumnWidth, _layout.ColumnWidths[i] * ratio);
                    _layout.SetColumnWidth(i, scaled);
                }
            }
            ApplyFontsAndColors();
            ZoomPercentChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Column names as returned by the server; empty for an unnamed expression.</summary>
    public IReadOnlyList<string> Columns { get; }
    internal IEnumerable<string> SqlTypes => _columns.Select(column => column.SqlType);

    public ResultGridSurface Surface { get; }

    internal Canvas? EditorOverlay { get; }

    public ScrollBar VerticalBar { get; }

    public ScrollBar HorizontalBar { get; }

    /// <summary>Data rows currently shown by the grid.</summary>
    public int RowCount => Surface.RowCount;

    /// <summary>Shows rows appended to the store and optionally displays the Edit Rows placeholder.</summary>
    public void Refresh(bool showPlaceholder = false, bool force = false)
    {
        if (_disposed)
            return;
        int count = _rowCountOverride?.Invoke() ?? Store.Count;
        if (!force && count == Surface.RowCount && showPlaceholder == Surface.PlaceholderRow.HasValue)
            return;
        FitColumns(remeasure: false, count);
        _layout.FitRowHeader(count, Surface.MeasureText("0"));
        Surface.SetRowCount(count, showPlaceholder);
        if (force)
            Surface.InvalidateVisual();
        SyncBars();
    }

    public void Dispose()
    {
        _disposed = true;
        // A compositor pass may still render this surface after a tab starts closing.
        Surface.SetRowCount(0, showPlaceholder: false);
        _language.PropertyChanged -= OnLanguageChanged;
        if (_settings != null)
            _settings.Changed -= OnSettingsChanged;
        Store.Dispose();
    }

    /// <summary>RS-001 §5 Hyperlink cell for a value of <paramref name="column"/>.</summary>
    public CellLinkKind LinkKind(int column, string? value)
    {
        if (_editRows || value is null)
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

    private void OnSettingsChanged(object? sender, string? key)
    {
        if (_disposed)
            return;
        if (key != null && !key.StartsWith(FontsAndColorsCatalog.SettingPrefix, StringComparison.Ordinal))
            return;

        if (Dispatcher.UIThread.CheckAccess())
            ApplyFontsAndColors();
        else
            Dispatcher.UIThread.Post(ApplyFontsAndColors);
    }

    private PresenterFont? _presenterFont;

    internal void ApplyFontsAndColors()
    {
        if (_disposed)
            return;

        var category = FontsAndColorsCatalog.GridResults;
        _suppressSurfaceRefit = true;
        try
        {
            _presenterFont = PresenterTypography.EnvironmentFont;
            if (_presenterFont is { } presenting)
                Surface.FontFamily = presenting.Family;
            else if (_settings != null && FontsAndColorsCatalog.GetCustomFontFamily(_settings, category) is { } customFamily)
                Surface.FontFamily = ResolveFontFamily(customFamily);
            else
                Surface.ClearValue(ResultGridSurface.FontFamilyProperty);

            double baseFontSize = _presenterFont?.Size ?? (_settings != null
                ? FontsAndColorsCatalog.PointsToDips(FontsAndColorsCatalog.GetEffectiveFontSize(_settings, category))
                : ResolveDefaultGridFontSize());
            if (_presenterFont == null && _settings == null && _zoomPercent == GridZoom.DefaultPercent)
                Surface.ClearValue(ResultGridSurface.FontSizeProperty);
            else
                Surface.FontSize = GridZoom.ScaleFontSize(baseFontSize, _zoomPercent);

            if (_settings != null)
            {
                var themeName = ThemeCatalog.BaseName(ActualThemeVariant);
                ApplyColorOverride(
                    FontsAndColorsCatalog.GetColorOverride(_settings, category.Id, themeName, "PlainText"),
                    ResultGridSurface.ForegroundProperty,
                    ResultGridSurface.CellBackgroundProperty,
                    ResultGridSurface.PlainTextFontWeightProperty);
                ApplyColorOverride(
                    FontsAndColorsCatalog.GetColorOverride(_settings, category.Id, themeName, "NullCell"),
                    ResultGridSurface.NullForegroundProperty,
                    ResultGridSurface.NullBackgroundProperty,
                    ResultGridSurface.NullFontWeightProperty);
                ApplyColorOverride(
                    FontsAndColorsCatalog.GetColorOverride(_settings, category.Id, themeName, "Hyperlink"),
                    ResultGridSurface.LinkForegroundProperty,
                    ResultGridSurface.LinkBackgroundProperty,
                    ResultGridSurface.LinkFontWeightProperty);
            }
        }
        finally
        {
            _suppressSurfaceRefit = false;
        }

        UpdateLayoutForCurrentFont();
    }

    private FontFamily ResolveFontFamily(string familyName)
    {
        if (string.Equals(familyName, FontsAndColorsCatalog.DefaultMonospaceFontFamily, StringComparison.OrdinalIgnoreCase) &&
            Application.Current?.TryGetResource("EditorFont", ActualThemeVariant, out var editorFont) == true &&
            editorFont is FontFamily embeddedMono)
        {
            return embeddedMono;
        }
        if (string.Equals(familyName, FontsAndColorsCatalog.DefaultUiFontFamily, StringComparison.OrdinalIgnoreCase) &&
            Application.Current?.TryGetResource("UiFont", ActualThemeVariant, out var uiFont) == true &&
            uiFont is FontFamily embeddedUi)
        {
            return embeddedUi;
        }
        return new FontFamily(familyName);
    }

    private double ResolveDefaultGridFontSize() =>
        Application.Current?.TryGetResource("UiFontSize", ActualThemeVariant, out var resource) == true &&
        resource is double configured && configured > 0
            ? configured
            : GridZoom.DefaultFontSizeDip;

    private void ApplyColorOverride(
        SyntaxColorOverride? colorOverride,
        StyledProperty<IBrush?> foregroundProperty,
        StyledProperty<IBrush?> backgroundProperty,
        StyledProperty<FontWeight> weightProperty)
    {
        if (TryParseBrush(colorOverride?.Foreground, out var fg))
            Surface.SetValue(foregroundProperty, fg);
        else
            Surface.ClearValue(foregroundProperty);

        if (TryParseBrush(colorOverride?.Background, out var bg))
            Surface.SetValue(backgroundProperty, bg);
        else
            Surface.ClearValue(backgroundProperty);

        Surface.SetValue(weightProperty, colorOverride?.Bold == true ? FontWeight.Bold : FontWeight.Normal);
    }

    private static bool TryParseBrush(string? hex, out IBrush brush)
    {
        if (!string.IsNullOrWhiteSpace(hex) && Color.TryParse(hex, out var color))
        {
            brush = new SolidColorBrush(color).ToImmutable();
            return true;
        }
        brush = null!;
        return false;
    }

    private void UpdateLayoutForCurrentFont()
    {
        if (_disposed)
            return;
        _layout.SetScale(GridZoom.ScaleFactor(_zoomPercent));
        double effectiveFontSize = Surface.FontSize > 0
            ? Surface.FontSize
            : GridZoom.ScaleFontSize(GridZoom.DefaultFontSizeDip, _zoomPercent);
        _layout.SetRowHeight(ResultGridLayout.RowHeightForFont(effectiveFontSize, Surface.MeasureLineHeight()));
        _layout.FitRowHeader(RowCount, Surface.MeasureText("0"), allowShrink: true);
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
        double maxTextWidth = _layout.EffectiveMaxInitialColumnWidth - _layout.EffectiveCellPadding;
        int rows = Math.Min(rowCount, ResultGridLayout.FitRows);
        if (_fittedRows > rows)
            _fittedRows = rows;
        for (int row = _fittedRows; row < rows; row++)
        {
            var cells = _readRow(row);
            for (int i = 0; i < cells.Count; i++)
                if (!_widthsOverridden[i] && _valueWidths[i] < maxTextWidth)
                    _valueWidths[i] = Math.Max(_valueWidths[i], Surface.MeasureCell(cells[i]));
        }
        if (!remeasure && rows == _fittedRows)
            return;
        _fittedRows = rows;
        for (int i = 0; i < _headerWidths.Length; i++)
            if (!_widthsOverridden[i])
                _layout.SetColumnWidth(i, _layout.ScaledInitialColumnWidth(_headerWidths[i], _valueWidths[i]));
        Surface.RefreshColumnLayout();
        SyncBars();
    }

    internal async Task AutoFitColumnAsync(int column)
    {
        int version = ++_resizeVersions[column];
        double padding = _layout.EffectiveCellPadding;
        double maxWidth = _layout.EffectiveMaxAutoFitColumnWidth;
        double width = _headerWidths[column] + padding;
        int rows = RowCount;
        for (int row = 0; row < rows && width < maxWidth; row++)
        {
            // A fit can scan a large disk-backed result. Let input and rendering run between slices.
            if (row > 0 && row % 128 == 0)
            {
                await Dispatcher.Yield(DispatcherPriority.Background);
                if (_disposed || version != _resizeVersions[column] || RowCount < rows)
                    return;
            }
            width = Math.Max(width, Surface.MeasureCell(_readRow(row)[column]) + padding);
        }
        ApplyColumnWidth(column, Math.Min(width, maxWidth));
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
