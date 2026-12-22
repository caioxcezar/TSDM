using System.Data.Common;
using System.Globalization;
using System.Security.Authentication;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Tsdm.Core;
using Tsdm.Data;

namespace Tsdm.App;

/// <summary>Live XEvent Profiler viewer tab: toolbar (Start, Pause, Stop, Clear, Filters, Choose Columns,
/// Grouping, Find, Export, Auto Scroll), event grid, and Details pane (P2-014 §4, §5, §8, §9 †, OQ-047).</summary>
internal sealed class XEventViewerView : DockPanel, IDisposable
{
    private static readonly AppPaths Paths = AppPaths.Resolve(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Environment.GetEnvironmentVariable);

    private readonly Localizer _language;
    private readonly IXEventSessionControl _control;
    private readonly DispatcherTimer _timer;
    private readonly CancellationTokenSource _closing = new();
    private readonly Grid _panes;
    private readonly StackPanel _findBar;
    private readonly TextBox _findInput;
    private readonly ContextMenu _exportMenu;
    private readonly MenuItem _exportSelectedItem;
    private string? _findColumn;
    private long _lastSequence;
    private long _missed;
    private long _waiting;
    private bool _polling;
    private bool _changingState;
    private bool _disposed;
    private string? _error;

    public XEventViewerView(Localizer language, ObjectExplorerNode serverRoot, IXEventSessionControl control,
        XEventProfilerSessionDefinition definition, XEventEventBuffer? buffer = null)
    {
        _language = language;
        _control = control;
        ServerRoot = serverRoot;
        Definition = definition;
        Buffer = buffer ?? new XEventEventBuffer();
        ColumnLayout = XEventColumnLayout.DefaultFor(definition);
        Filter = XEventFilter.Empty;
        Grouping = XEventGrouping.None;
        Sort = XEventSortSpec.None;
        Projection = XEventViewProjection.Build(Buffer.Events, Filter, ColumnLayout, Grouping, Sort, Clock());

        StartButton = ToolbarButton("XEventViewerStart", "XEventViewerStartName", () => _ = StartAsync());
        PauseButton = ToolbarButton("XEventViewerPause", "XEventViewerPauseName", Pause);
        StopButton = ToolbarButton("XEventViewerStop", "XEventViewerStopName", () => _ = StopSessionAsync());
        ClearButton = ToolbarButton("XEventViewerClear", "XEventViewerClearName", Clear);
        FiltersButton = ToolbarButton("XEventViewerFilters", "XEventViewerFiltersName", () => _ = ShowFiltersDialogAsync());
        ChooseColumnsButton = ToolbarButton("XEventViewerChooseColumns", "XEventViewerChooseColumnsName", () => _ = ShowChooseColumnsDialogAsync());
        GroupingButton = ToolbarButton("XEventViewerGrouping", "XEventViewerGroupingName", () => _ = ShowGroupingDialogAsync());
        FindButton = ToolbarButton("XEventViewerFind", "XEventViewerFindName", () => OpenFindBar(column: null));

        var exportCsvItem = new MenuItem { Name = "XEventViewerExportCsvItem", Header = language["XEventViewerExportCsv"] };
        exportCsvItem.Click += (_, _) => _ = ExportCsvAsync(selectedOnly: false);
        _exportSelectedItem = new MenuItem { Name = "XEventViewerExportSelectedCsvItem", Header = language["XEventViewerExportSelectedCsv"] };
        _exportSelectedItem.Click += (_, _) => _ = ExportCsvAsync(selectedOnly: true);
        _exportMenu = new ContextMenu { Items = { exportCsvItem, _exportSelectedItem } };
        _exportMenu.Opening += (_, _) => _exportSelectedItem.IsEnabled = Grid?.Selection.HasSelection == true;

        ExportButton = ToolbarButton("XEventViewerExport", "XEventViewerExportName", () =>
        {
            _exportSelectedItem.IsEnabled = Grid?.Selection.HasSelection == true;
            _exportMenu.Open(ExportButton);
        });
        ExportButton.ContextMenu = _exportMenu;

        AutoScroll = new CheckBox
        {
            Name = "XEventViewerAutoScroll",
            IsChecked = true,
            Content = language["XEventViewerAutoScroll"],
            Margin = new Thickness(8, 0, 0, 0)
        };
        AutoScroll.IsCheckedChanged += (_, _) =>
        {
            if (AutoScroll.IsChecked == true)
                ScrollToNewest();
        };
        Status = new TextBlock
        {
            Name = "XEventViewerStatus",
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12, 0, 0, 0)
        };

        var toolbar = new WrapPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(6, 4)
        };
        foreach (Control item in new Control[]
        {
            StartButton, PauseButton, StopButton, ClearButton,
            FiltersButton, ChooseColumnsButton, GroupingButton, FindButton, ExportButton,
            AutoScroll, Status
        })
        {
            item.Margin = new Thickness(0, 0, 4, 2);
            toolbar.Children.Add(item);
        }

        // Collapsible Find bar (P2-014 §4, §8: Ctrl+F)
        _findInput = new TextBox
        {
            Name = "XEventViewerFindInput",
            Width = 240,
            PlaceholderText = language["XEventViewerFindPlaceholder"]
        };
        AutomationProperties.SetName(_findInput, language["XEventViewerFindName"]);
        _findInput.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                FindNext(backwards: e.KeyModifiers.HasFlag(KeyModifiers.Shift));
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                CloseFindBar();
                e.Handled = true;
            }
        };

        var findNextButton = new Button { Name = "XEventViewerFindNextButton", Content = language["XEventViewerFindNext"] };
        findNextButton.Click += (_, _) => FindNext(backwards: false);
        var findPrevButton = new Button { Name = "XEventViewerFindPrevButton", Content = language["XEventViewerFindPrevious"] };
        findPrevButton.Click += (_, _) => FindNext(backwards: true);
        var findCloseButton = new Button { Name = "XEventViewerFindCloseButton", Content = language["XEventViewerFindClose"] };
        findCloseButton.Click += (_, _) => CloseFindBar();

        _findBar = new StackPanel
        {
            Name = "XEventViewerFindBar",
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Margin = new Thickness(6, 2, 6, 4),
            IsVisible = false,
            Children = { _findInput, findNextButton, findPrevButton, findCloseButton }
        };

        // P2-014 §4: the lower Details pane lists every field of the selected event as Field / Value rows.
        Details = new ListBox
        {
            Name = "XEventViewerDetails",
            SelectionMode = SelectionMode.Single,
            ItemTemplate = new FuncDataTemplate<KeyValuePair<string, string>>((field, _) => DetailRow(field.Key, field.Value, FontWeight.Normal))
        };
        AutomationProperties.SetName(Details, language["XEventViewerDetailsName"]);
        Details.ContextMenu = BuildDetailsContextMenu();

        var detailsTitle = new TextBlock
        {
            Text = language["XEventViewerDetails"],
            FontWeight = FontWeight.SemiBold,
            Margin = new Thickness(6, 4)
        };
        var detailsHeader = DetailRow(language["XEventViewerDetailsField"], language["XEventViewerDetailsValue"], FontWeight.SemiBold);
        detailsHeader.Margin = new Thickness(4, 0, 0, 0);
        var details = new DockPanel();
        DockPanel.SetDock(detailsTitle, Avalonia.Controls.Dock.Top);
        DockPanel.SetDock(detailsHeader, Avalonia.Controls.Dock.Top);
        details.Children.Add(detailsTitle);
        details.Children.Add(detailsHeader);
        details.Children.Add(Details);

        _panes = new Grid { RowDefinitions = new RowDefinitions("3*,Auto,2*") };
        Grid = CreateGrid(Projection.Columns);
        _panes.Children.Add(Grid);
        var splitter = new GridSplitter { Height = 4, ResizeDirection = GridResizeDirection.Rows };
        Avalonia.Controls.Grid.SetRow(splitter, 1);
        _panes.Children.Add(splitter);
        Avalonia.Controls.Grid.SetRow(details, 2);
        _panes.Children.Add(details);

        DockPanel.SetDock(toolbar, Avalonia.Controls.Dock.Top);
        DockPanel.SetDock(_findBar, Avalonia.Controls.Dock.Top);
        Children.Add(toolbar);
        Children.Add(_findBar);
        Children.Add(_panes);

        // P2-014 §8: Ctrl+F find, Ctrl+R filters, F6 switch grid/details.
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.F6 && e.KeyModifiers == KeyModifiers.None)
            {
                if (Details.IsKeyboardFocusWithin)
                    Grid.Surface.Focus();
                else
                    Details.Focus();
                e.Handled = true;
            }
            else if (e.Key == Key.R && e.KeyModifiers == KeyModifiers.Control)
            {
                _ = ShowFiltersDialogAsync();
                e.Handled = true;
            }
            else if (e.Key == Key.F && e.KeyModifiers == KeyModifiers.Control)
            {
                OpenFindBar(column: null);
                e.Handled = true;
            }
        };

        _timer = new DispatcherTimer { Interval = XEventProfiler.PollInterval };
        _timer.Tick += (_, _) => _ = PollAsync();
        if (Projection.RowCount > 0)
            Grid.Refresh(force: true);
        ShowDetails();
        UpdateState();
    }

    internal ObjectExplorerNode ServerRoot { get; }
    internal XEventProfilerSessionDefinition Definition { get; }
    internal XEventEventBuffer Buffer { get; }
    internal Button StartButton { get; }
    internal Button PauseButton { get; }
    internal Button StopButton { get; }
    internal Button ClearButton { get; }
    internal Button FiltersButton { get; }
    internal Button ChooseColumnsButton { get; }
    internal Button GroupingButton { get; }
    internal Button FindButton { get; }
    internal Button ExportButton { get; }
    internal TextBlock Status { get; }
    internal ResultGrid Grid { get; private set; }
    internal CheckBox AutoScroll { get; }
    internal ListBox Details { get; }
    internal TextBox FindInput => _findInput;
    internal bool IsFindBarOpen => _findBar.IsVisible;

    internal XEventFilter Filter { get; private set; }
    internal XEventColumnLayout ColumnLayout { get; private set; }
    internal XEventGrouping Grouping { get; private set; }
    internal XEventSortSpec Sort { get; private set; }
    internal XEventViewProjection Projection { get; private set; }

    /// <summary>Clock used for relative time-range filters; tests can replace it for determinism.</summary>
    internal Func<DateTime> Clock { get; set; } = () => DateTime.Now;

    /// <summary>Optional test seam for picking the CSV export path without an OS file dialog.</summary>
    internal Func<string, Task<string?>>? PickExportPathOverride { get; set; }

    /// <summary>The event behind the grid's current row when ungrouped, or null.</summary>
    internal XEventRecord? SelectedEvent =>
        Grid.Surface.CurrentCell is { } cell ? Projection.GetEvent(cell.Row) : null;

    /// <summary>Every field of <paramref name="record"/> as the Details pane lists them: name, timestamp, then the
    /// event's fields and actions in their order.</summary>
    internal static IReadOnlyList<KeyValuePair<string, string>> DetailFields(XEventRecord record) =>
    [
        new(XEventProfiler.NameColumn, record.Name),
        new(XEventProfiler.TimestampColumn, record.GetValue(XEventProfiler.TimestampColumn)),
        .. record.Fields
    ];

    /// <summary>True while the data feed is polling the session.</summary>
    internal bool IsFeeding => _timer.IsEnabled;

    /// <summary>False once Stop Session stopped the server session or the poll found it stopped.</summary>
    internal bool IsSessionRunning { get; private set; } = true;

    /// <summary>Raised after the viewer started or stopped the server session.</summary>
    internal event EventHandler? SessionStateChanged;

    /// <summary>Begins feeding events of a session the caller has just launched.</summary>
    internal void BeginFeed()
    {
        IsSessionRunning = true;
        _timer.Start();
        UpdateState();
        _ = PollAsync();
    }

    /// <summary>Start (▶): resumes the feed, restarting the session first if it was stopped (P2-014 §5).</summary>
    internal async Task StartAsync()
    {
        if (_disposed || _changingState)
            return;
        if (!IsSessionRunning)
        {
            if (!await ChangeSessionStateAsync(start: true))
                return;
        }
        BeginFeed();
    }

    /// <summary>Pause (⏸): freezes the grid while the session keeps running (P2-014 §5).</summary>
    internal void Pause()
    {
        _timer.Stop();
        UpdateState();
    }

    /// <summary>Stop (■): stops the event session on the server (P2-014 §5).</summary>
    internal async Task StopSessionAsync()
    {
        if (_disposed || _changingState || !IsSessionRunning)
            return;
        _timer.Stop();
        await ChangeSessionStateAsync(start: false);
        UpdateState();
    }

    /// <summary>Clear: empties the grid; the session is unaffected (P2-014 §5).</summary>
    internal void Clear()
    {
        Buffer.Clear();
        _missed = 0;
        RebuildProjection(scrollToNewest: false);
    }

    /// <summary>Applies a new filter and refreshes the grid immediately (P2-014 §5).</summary>
    internal void ApplyFilter(XEventFilter filter)
    {
        ArgumentNullException.ThrowIfNull(filter);
        Filter = filter;
        RebuildProjection(scrollToNewest: false);
    }

    /// <summary>Applies a new column layout (and merged columns), rebuilding the grid columns (P2-014 §5).</summary>
    internal void ApplyColumnLayout(XEventColumnLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        if (layout.SelectedColumns.Count == 0)
            return;
        ColumnLayout = layout;
        RebuildProjection(scrollToNewest: false);
    }

    /// <summary>Applies grouping and aggregations, rebuilding the grid columns (P2-014 §5).</summary>
    internal void ApplyGrouping(XEventGrouping grouping)
    {
        ArgumentNullException.ThrowIfNull(grouping);
        Grouping = grouping;
        RebuildProjection(scrollToNewest: false);
    }

    /// <summary>Applies column sorting and pauses Auto Scroll (P2-014 §5).</summary>
    internal void ApplySort(XEventSortSpec sort)
    {
        ArgumentNullException.ThrowIfNull(sort);
        Sort = sort;
        if (sort.IsActive)
            AutoScroll.IsChecked = false;
        RebuildProjection(scrollToNewest: false);
    }

    /// <summary>Opens the modal Filters dialog and applies the result when confirmed (P2-014 §5).</summary>
    internal async Task ShowFiltersDialogAsync()
    {
        if (_disposed || TopLevel.GetTopLevel(this) is not Window owner)
            return;
        var fields = ColumnLayout.GetAllKnownColumns(Definition, Buffer.Events);
        var dialog = new XEventFiltersDialog(_language, fields, Filter)
        {
            RequestedThemeVariant = owner.RequestedThemeVariant
        };
        var result = await dialog.ShowDialog<XEventFilter?>(owner);
        if (!_disposed && result != null)
            ApplyFilter(result);
    }

    /// <summary>Opens the modal Choose Columns dialog and applies the result when confirmed (P2-014 §5).</summary>
    internal async Task ShowChooseColumnsDialogAsync()
    {
        if (_disposed || TopLevel.GetTopLevel(this) is not Window owner)
            return;
        var allColumns = ColumnLayout.GetAllKnownColumns(Definition, Buffer.Events);
        var dialog = new XEventChooseColumnsDialog(_language, Definition.DefaultColumns, allColumns, ColumnLayout)
        {
            RequestedThemeVariant = owner.RequestedThemeVariant
        };
        var result = await dialog.ShowDialog<XEventColumnLayout?>(owner);
        if (!_disposed && result != null)
            ApplyColumnLayout(result);
    }

    /// <summary>Opens the modal Grouping and Aggregation dialog and applies the result when confirmed (P2-014 §5).</summary>
    internal async Task ShowGroupingDialogAsync()
    {
        if (_disposed || TopLevel.GetTopLevel(this) is not Window owner)
            return;
        var allColumns = ColumnLayout.GetAllKnownColumns(Definition, Buffer.Events);
        var dialog = new XEventGroupingDialog(_language, allColumns, Grouping)
        {
            RequestedThemeVariant = owner.RequestedThemeVariant
        };
        var result = await dialog.ShowDialog<XEventGrouping?>(owner);
        if (!_disposed && result != null)
            ApplyGrouping(result);
    }

    /// <summary>Exports either all visible projected rows or the currently selected rows to CSV (P2-014 §5).</summary>
    internal async Task<bool> ExportCsvAsync(bool selectedOnly = false)
    {
        if (_disposed)
            return false;
        var suggestedName = $"{Definition.SessionName}.csv";
        string? path;
        if (PickExportPathOverride != null)
        {
            path = await PickExportPathOverride(suggestedName);
        }
        else if (TopLevel.GetTopLevel(this) is { StorageProvider: { } provider })
        {
            var file = await provider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = _language["XEventViewerExportDialogTitle"],
                SuggestedFileName = suggestedName,
                DefaultExtension = "csv",
                FileTypeChoices =
                [
                    new FilePickerFileType(_language["XEventViewerExportCsvFileType"]) { Patterns = ["*.csv"] }
                ]
            });
            path = file?.TryGetLocalPath();
        }
        else
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(path))
            return false;

        try
        {
            ExportCsvToPath(path, selectedOnly);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            if (TopLevel.GetTopLevel(this) is Window owner)
            {
                await new ErrorDialog(_language["XEventErrorTitle"],
                    _language.Format("XEventViewerExportErrorHeading", path),
                    OperationErrors.Capture(error))
                {
                    RequestedThemeVariant = owner.RequestedThemeVariant
                }.ShowDialog(owner);
            }
            return false;
        }
    }

    /// <summary>Writes the current visible (or selected) projected rows directly to <paramref name="path"/>.</summary>
    internal void ExportCsvToPath(string path, bool selectedOnly = false, CultureInfo? culture = null)
    {
        var columns = Projection.Columns;
        IEnumerable<IReadOnlyList<string?>> rows;
        if (selectedOnly && Grid.Selection.HasSelection)
        {
            var selectedRows = new List<IReadOnlyList<string?>>();
            for (var r = 0; r < Projection.RowCount; r++)
            {
                var rowSelected = false;
                for (var c = 0; c < columns.Count; c++)
                {
                    if (Grid.Selection.IsSelected(new GridCell(r, c)))
                    {
                        rowSelected = true;
                        break;
                    }
                }
                if (rowSelected)
                    selectedRows.Add(Projection.GetRowValues(r));
            }
            rows = selectedRows;
        }
        else
        {
            rows = Enumerable.Range(0, Projection.RowCount).Select(Projection.GetRowValues);
        }

        XEventViewerExport.SaveCsv(path, columns, rows, culture);
    }

    internal void OpenFindBar(string? column)
    {
        _findColumn = column;
        _findInput.PlaceholderText = string.IsNullOrEmpty(column)
            ? _language["XEventViewerFindPlaceholder"]
            : _language.Format("XEventViewerFindInColumnPlaceholder", column);
        _findBar.IsVisible = true;
        _findInput.Focus();
        _findInput.SelectAll();
    }

    internal void CloseFindBar()
    {
        _findBar.IsVisible = false;
        _findColumn = null;
        Grid.Surface.Focus();
    }

    internal bool FindNext(bool backwards = false)
    {
        var query = _findInput.Text;
        if (string.IsNullOrEmpty(query) || Projection.RowCount == 0)
            return false;
        var currentRow = Grid.Surface.CurrentCell?.Row ?? (backwards ? 0 : -1);
        var startRow = backwards ? currentRow - 1 : currentRow + 1;
        var match = Projection.FindNext(query, startRow, backwards, _findColumn);
        if (match < 0)
            return false;
        var col = !string.IsNullOrEmpty(_findColumn)
            ? Math.Max(0, Projection.Columns.ToList().IndexOf(_findColumn))
            : Grid.Surface.CurrentCell?.Column ?? 0;
        Grid.Surface.MoveCurrentCell(match, col);
        ShowDetails();
        return true;
    }

    /// <summary>Reads the new events once; the timer calls this every <see cref="XEventProfiler.PollInterval"/>.</summary>
    internal async Task PollAsync()
    {
        if (_disposed || _polling || !_timer.IsEnabled)
            return;
        _polling = true;
        try
        {
            var result = await _control.PollEventsAsync(Definition.SessionName, _lastSequence, _closing.Token);
            if (_disposed || !_timer.IsEnabled)
                return;
            _error = null;
            _lastSequence = result.LastSequence;
            _missed += result.Missed;
            _waiting = result.Waiting;
            if (!result.IsRunning)
            {
                IsSessionRunning = false;
                _timer.Stop();
            }
            else if (result.Events.Count > 0)
            {
                Buffer.Append(result.Events);
                RebuildProjection(scrollToNewest: AutoScroll.IsChecked == true);
            }
        }
        catch (OperationCanceledException) when (_closing.IsCancellationRequested)
        {
        }
        catch (Exception error) when (IsSessionError(error))
        {
            _error = error.Message;
        }
        finally
        {
            _polling = false;
            if (!_disposed)
                UpdateState();
        }
    }

    /// <summary>Stops feeding when the tab closes; returns true when the session should be stopped too.</summary>
    internal bool Close()
    {
        if (_disposed)
            return false;
        var wasRunning = IsSessionRunning;
        Dispose();
        return wasRunning;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _timer.Stop();
        _closing.Cancel();
        _closing.Dispose();
        Grid.Dispose();
        Grid.Store.Dispose();
    }

    private void RebuildProjection(bool scrollToNewest)
    {
        var previousColumns = Projection.Columns;
        var nextProjection = XEventViewProjection.Build(Buffer.Events, Filter, ColumnLayout, Grouping, Sort, Clock());
        var columnsChanged = !previousColumns.SequenceEqual(nextProjection.Columns, StringComparer.Ordinal);
        if (columnsChanged)
        {
            var oldGrid = Grid;
            oldGrid.Dispose();
            Projection = nextProjection;
            var newGrid = CreateGrid(Projection.Columns);
            var index = _panes.Children.IndexOf(oldGrid);
            if (index >= 0)
                _panes.Children[index] = newGrid;
            else
                _panes.Children.Insert(0, newGrid);
            Grid = newGrid;
        }
        else
        {
            Projection = nextProjection;
        }

        Grid.Refresh(force: true);
        if (scrollToNewest)
            ScrollToNewest();
        ShowDetails();
        UpdateState();
    }

    private ResultGrid CreateGrid(IReadOnlyList<string> columnNames)
    {
        var columns = columnNames.Select(column => new ResultColumn(column, "nvarchar", true)).ToArray();
        var grid = new ResultGrid(_language, columns, ResultRowStore.Create(Paths, columns.Length), jsonInTextAsLink: false,
            readRowOverride: ReadRow, rowCountOverride: () => Projection.RowCount);
        grid.Name = "XEventViewerEvents";
        AutomationProperties.SetName(grid.Surface, _language["XEventViewerEventsName"]);
        grid.SelectionChanged += (_, _) => ShowDetails();
        grid.Surface.InterceptColumnHeaderClick = columnIndex =>
        {
            if (columnIndex < 0 || columnIndex >= Projection.Columns.Count)
                return false;
            var colName = Projection.Columns[columnIndex];
            var descending = string.Equals(Sort.Column, colName, StringComparison.Ordinal) && !Sort.Descending;
            ApplySort(new XEventSortSpec(colName, descending));
            return true;
        };
        grid.Surface.ContextMenu = BuildGridContextMenu(grid);
        return grid;
    }

    private ContextMenu BuildGridContextMenu(ResultGrid grid)
    {
        var menu = new ContextMenu();
        menu.Opening += (_, _) =>
        {
            menu.Items.Clear();
            var hit = grid.Surface.LastRightClickedHit;
            if (hit is { Row: -1, Column: >= 0 } headerHit && headerHit.Column < Projection.Columns.Count)
            {
                var colName = Projection.Columns[headerHit.Column];
                var sortAsc = new MenuItem { Header = _language["XEventViewerSortAscending"] };
                sortAsc.Click += (_, _) => ApplySort(new XEventSortSpec(colName, Descending: false));
                var sortDesc = new MenuItem { Header = _language["XEventViewerSortDescending"] };
                sortDesc.Click += (_, _) => ApplySort(new XEventSortSpec(colName, Descending: true));
                var clearSort = new MenuItem { Header = _language["XEventViewerClearSort"], IsEnabled = Sort.IsActive };
                clearSort.Click += (_, _) => ApplySort(XEventSortSpec.None);
                var groupBy = new MenuItem { Header = _language["XEventViewerGroupByColumn"] };
                groupBy.Click += (_, _) => ApplyGrouping(new XEventGrouping([colName], Grouping.Aggregations));
                var chooseCols = new MenuItem { Header = _language["XEventViewerChooseColumns"] };
                chooseCols.Click += (_, _) => _ = ShowChooseColumnsDialogAsync();
                var findInCol = new MenuItem { Header = _language["XEventViewerFindInColumn"] };
                findInCol.Click += (_, _) => OpenFindBar(colName);

                menu.Items.Add(sortAsc);
                menu.Items.Add(sortDesc);
                menu.Items.Add(clearSort);
                menu.Items.Add(new Separator());
                menu.Items.Add(groupBy);
                menu.Items.Add(chooseCols);
                menu.Items.Add(findInCol);
                return;
            }

            var copy = new MenuItem { Header = _language["MenuEditCopy"], IsEnabled = grid.Selection.HasSelection };
            copy.Click += (_, _) => _ = grid.CopySelectionAsync(includeHeaders: false);
            var copyHeaders = new MenuItem { Header = _language["GridCopyWithHeaders"], IsEnabled = grid.Selection.HasSelection };
            copyHeaders.Click += (_, _) => _ = grid.CopySelectionAsync(includeHeaders: true);
            var selectAll = new MenuItem { Header = _language["MenuEditSelectAll"], IsEnabled = Projection.RowCount > 0 };
            selectAll.Click += (_, _) => grid.Surface.SelectAll();

            menu.Items.Add(copy);
            menu.Items.Add(copyHeaders);
            menu.Items.Add(selectAll);

            var cell = hit is { Row: >= 0, Column: >= 0 } ? hit : grid.Surface.CurrentCell;
            if (cell is { } active && active.Row >= 0 && active.Row < Projection.RowCount &&
                active.Column >= 0 && active.Column < Projection.Columns.Count)
            {
                var field = Projection.Columns[active.Column];
                var value = Projection.GetRowValues(active.Row)[active.Column] ?? string.Empty;
                var filterByValue = new MenuItem
                {
                    Header = _language["XEventViewerFilterByValue"],
                    IsEnabled = !Grouping.IsActive || Grouping.GroupByColumns.Contains(field, StringComparer.Ordinal)
                };
                filterByValue.Click += (_, _) => ApplyFilterByValue(field, value);
                menu.Items.Add(new Separator());
                menu.Items.Add(filterByValue);
            }

            var choose = new MenuItem { Header = _language["XEventViewerChooseColumns"] };
            choose.Click += (_, _) => _ = ShowChooseColumnsDialogAsync();
            menu.Items.Add(choose);
        };
        return menu;
    }

    private ContextMenu BuildDetailsContextMenu()
    {
        var showColumn = new MenuItem { Name = "XEventDetailsShowColumnItem", Header = _language["XEventViewerShowColumnInTable"] };
        showColumn.Click += (_, _) =>
        {
            if (Details.SelectedItem is KeyValuePair<string, string> field && !Grouping.IsActive)
                ApplyColumnLayout(ColumnLayout.WithColumnAdded(field.Key));
        };

        var filterByValue = new MenuItem { Name = "XEventDetailsFilterByValueItem", Header = _language["XEventViewerFilterByValue"] };
        filterByValue.Click += (_, _) =>
        {
            if (Details.SelectedItem is KeyValuePair<string, string> field)
                ApplyFilterByValue(field.Key, field.Value);
        };

        var menu = new ContextMenu { Items = { showColumn, filterByValue } };
        menu.Opening += (_, _) =>
        {
            var hasItem = Details.SelectedItem is KeyValuePair<string, string>;
            var selected = hasItem ? (KeyValuePair<string, string>)Details.SelectedItem! : default;
            showColumn.IsEnabled = hasItem && !Grouping.IsActive &&
                !ColumnLayout.SelectedColumns.Contains(selected.Key, StringComparer.Ordinal);
            filterByValue.IsEnabled = hasItem && (!Grouping.IsActive || Grouping.GroupByColumns.Contains(selected.Key, StringComparer.Ordinal));
        };
        return menu;
    }

    internal void ApplyFilterByValue(string field, string value)
    {
        var clause = string.IsNullOrEmpty(value)
            ? new XEventFilterClause(field, XEventFilterOperator.IsNull)
            : new XEventFilterClause(field, XEventFilterOperator.Equals, value);
        ApplyFilter(Filter.WithAddedClause(clause));
    }

    private async Task<bool> ChangeSessionStateAsync(bool start)
    {
        _changingState = true;
        UpdateState();
        try
        {
            await _control.SetSessionStateAsync(Definition.SessionName, start, _closing.Token);
            _error = null;
            IsSessionRunning = start;
            _waiting = 0;
            if (start)
                _lastSequence = 0;
            SessionStateChanged?.Invoke(this, EventArgs.Empty);
            return true;
        }
        catch (OperationCanceledException) when (_closing.IsCancellationRequested)
        {
            return false;
        }
        catch (Exception error) when (IsSessionError(error))
        {
            _error = error.Message;
            return false;
        }
        finally
        {
            _changingState = false;
            if (!_disposed)
                UpdateState();
        }
    }

    /// <summary>Auto Scroll: keeps the newest (bottom) row visible (P2-014 §5).</summary>
    private void ScrollToNewest()
    {
        if (Projection.RowCount > 0)
            Dispatcher.UIThread.Post(() =>
            {
                if (!_disposed)
                    Grid.Surface.FirstRow = Grid.Surface.MaxFirstRow;
            }, DispatcherPriority.Background);
    }

    private void ShowDetails()
    {
        var fields = Grid.Surface.CurrentCell is { } cell && cell.Row >= 0 && cell.Row < Projection.RowCount
            ? Projection.GetDetailFields(cell.Row)
            : [];
        if (Details.ItemsSource is IReadOnlyList<KeyValuePair<string, string>> shown && shown.SequenceEqual(fields))
            return;
        Details.ItemsSource = fields;
    }

    private static Grid DetailRow(string field, string value, FontWeight weight)
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("200,*") };
        var name = new TextBlock { Text = field, FontWeight = weight, Margin = new Thickness(4, 1), TextTrimming = TextTrimming.CharacterEllipsis };
        var text = new SelectableTextBlock { Text = value, FontWeight = weight, Margin = new Thickness(4, 1), TextWrapping = TextWrapping.Wrap };
        Avalonia.Controls.Grid.SetColumn(text, 1);
        row.Children.Add(name);
        row.Children.Add(text);
        return row;
    }

    private IReadOnlyList<string?> ReadRow(int row) => Projection.GetRowValues(row);

    private void UpdateState()
    {
        if (_disposed)
            return;
        StartButton.IsEnabled = !_changingState && !_timer.IsEnabled;
        PauseButton.IsEnabled = !_changingState && _timer.IsEnabled;
        StopButton.IsEnabled = !_changingState && IsSessionRunning;
        var count = Buffer.Events.Count;
        var state = _error != null ? _language.Format("XEventViewerStatusError", _error)
            : !IsSessionRunning ? _language.Format("XEventViewerStatusStopped", count)
            : _timer.IsEnabled ? _language.Format("XEventViewerStatusRunning", count)
            : _language.Format("XEventViewerStatusPaused", count);
        if (Filter.IsActive)
            state += " " + _language.Format("XEventViewerStatusFiltered", Projection.FilteredEventCount, count);
        if (Grouping.IsActive)
            state += " " + _language.Format("XEventViewerStatusGrouped", Projection.RowCount);
        if (Buffer.Dropped > 0)
            state += " " + _language.Format("XEventViewerStatusDropped", Buffer.Dropped);
        if (_missed > 0)
            state += " " + _language.Format("XEventViewerStatusMissed", _missed);
        if (_waiting > 0)
            state += " " + _language.Format("XEventViewerStatusWaiting", _waiting);
        Status.Text = state;
    }

    private Button ToolbarButton(string labelKey, string nameKey, Action click)
    {
        var button = new Button { Name = labelKey, Content = _language[labelKey] };
        button.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, nameKey));
        button.Click += (_, _) => click();
        return button;
    }

    internal static bool IsSessionError(Exception error) =>
        error is DbException or InvalidOperationException or NotSupportedException or IOException
            or AuthenticationException or CertificateValidationException or EntraSignInException
            or KerberosAuthenticationException;
}
