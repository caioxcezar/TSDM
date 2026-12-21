using System.Text;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit;
using Tsdm.Core;
using Tsdm.Data;

namespace Tsdm.App;

/// <summary>Lower half of the query editor (QE-006): <c>Results</c> and <c>Messages</c> tabs at
/// the top left, the run status below. Grid mode stacks one <see cref="ResultGrid"/> per result
/// set in the Results tab; text mode shows one read-only text view there.</summary>
internal sealed class ResultsPane : DockPanel
{
    // Original icons: a 3×3 grid and a page with text lines, 12 px.
    private const string GridIcon = "M1,1 H11 V11 H1 Z M1,4.5 H11 M1,8 H11 M4.5,1 V11 M8,1 V11";
    private const string PageIcon = "M2,1 H8 L10,3 V11 H2 Z M4,5 H8 M4,7 H8 M4,9 H8";
    private const string StatisticsIcon = "M1,11 H11 M3,11 V6 M6,11 V2 M9,11 V4";
    // Original icon: three linked operator boxes, root on the left (P2-001 §4).
    private const string PlanIcon = "M1,4.5 H4 V7.5 H1 Z M8,1 H11 V4 H8 Z M8,8 H11 V11 H8 Z M4,6 H6 V2.5 H8 M6,6 V9.5 H8";
    private const string LiveIcon = "M1,6.5 H3.5 L5,2.5 L7,10 L8.5,5 L11,6.5";
    private const double DefaultMinimumGridHeight = 120;
    private const double GridSplitterHeight = 4;

    private readonly Localizer _language;
    private readonly SettingsStore? _settings;
    private readonly Grid _grids = new() { Name = "ResultGrids" };
    private readonly ScrollViewer _gridScroll;
    private readonly Border _gridZoomBar;
    private readonly DropDownButton _gridZoomButton;
    private readonly ClientStatisticsView _statistics;
    private readonly ExecutionPlanView _plan;
    private readonly ExecutionPlanView _live;
    private readonly List<ResultGrid> _gridList = [];
    private readonly StringBuilder _messages = new();
    private readonly StringBuilder _pendingText = new();
    private readonly List<(int FirstLine, int LineCount, int? EditorLine)> _pendingMessageErrors = [];
    private readonly TextScrollFollowState _textScrollFollow = new();
    private Func<Func<QueryPrintSource>, Task>? _print;
    private Func<Task>? _pageSetup;
    private Func<bool>? _canPrint;
    private ScrollViewer? _textScrollViewer;
    private ResultGrid? _lastFocusedGrid;
    private GridCell? _reportedGridCell;
    private DispatcherOperation? _pendingFlush;
    private int _gridZoomPercent = GridZoom.DefaultPercent;
    private int _nextMessageLine = 1;
    private bool _programmaticTextScroll;

    public ResultsPane(Localizer language, SettingsStore? settings = null)
    {
        _language = language;
        _settings = settings;
        Name = "ResultsPane";
        _gridScroll = new ScrollViewer
        {
            BringIntoViewOnFocusChange = false,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = _grids
        };
        _gridScroll.GotFocus += (_, args) =>
        {
            // Pointer focus can move a partially visible grid before the click is released.
            if (args.NavigationMethod != NavigationMethod.Pointer && args.Source is Control control && control != _gridScroll)
                control.BringIntoView();
        };

        var zoomPresets = new MenuFlyout();
        foreach (var percent in GridZoom.Presets)
        {
            var preset = new MenuItem { Header = GridZoom.FormatPercent(percent) };
            preset.Click += (_, _) =>
            {
                GridZoomPercent = percent;
                (_lastFocusedGrid ?? _gridList.FirstOrDefault())?.Surface.Focus();
            };
            zoomPresets.Items.Add(preset);
        }

        _gridZoomButton = new DropDownButton
        {
            Name = "ResultsGridZoom",
            Classes = { "queryMarginButton" },
            Flyout = zoomPresets,
            Content = GridZoom.FormatPercent(_gridZoomPercent),
            HorizontalAlignment = HorizontalAlignment.Left
        };
        _gridZoomButton.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ResultsGridZoom"));

        _gridZoomBar = new Border
        {
            Name = "ResultsGridZoomBar",
            Classes = { "queryMarginBar" },
            IsVisible = false,
            Child = _gridZoomButton
        };
        _gridZoomBar.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ResultsGridMarginName"));
        _gridZoomBar.AddHandler(PointerWheelChangedEvent, OnZoomBarPointerWheelChanged, RoutingStrategies.Tunnel);
        SetDock(_gridZoomBar, Avalonia.Controls.Dock.Bottom);

        Messages = new MessageEditor();
        Messages.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "QueryOutputName"));
        TextView = new TextEditor
        {
            Name = "ResultsText",
            IsReadOnly = true,
            ShowLineNumbers = false,
            WordWrap = false,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Classes = { "resultsText" }
        };
        TextView.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ResultsTextName"));
        TextView.ContextMenu = BuildTextContextMenu(language);
        TextView.TextArea.TextView.AttachedToVisualTree += (_, _) => AttachTextScrollViewer();
        TextView.TextArea.TextView.DetachedFromVisualTree += (_, _) => DetachTextScrollViewer();
        TextView.TextArea.TextView.ScrollOffsetChanged += OnTextScrollOffsetChanged;
        ResultsTab = new TabItem { Name = "ResultsTab", IsVisible = false };
        MessagesTab = new TabItem { Name = "MessagesTab", IsVisible = false, Content = Messages };
        _statistics = new ClientStatisticsView(language);
        ClientStatisticsTab = new TabItem
        {
            Name = "ClientStatisticsTab",
            IsVisible = false,
            Content = _statistics,
            Header = Header(StatisticsIcon, "ClientStatisticsTab")
        };
        _plan = new ExecutionPlanView(language);
        ExecutionPlanTab = new TabItem
        {
            Name = "ExecutionPlanTab",
            IsVisible = false,
            Content = _plan,
            Header = Header(PlanIcon, "ExecutionPlanTab")
        };
        ExecutionPlanTab.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ExecutionPlanTab"));
        _live = new ExecutionPlanView(language) { Name = "LiveQueryStatisticsView" };
        _live.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "LiveQueryStatisticsTab"));
        LiveStatisticsTab = new TabItem
        {
            Name = "LiveQueryStatisticsTab",
            IsVisible = false,
            Content = _live,
            Header = Header(LiveIcon, "LiveQueryStatisticsTab")
        };
        LiveStatisticsTab.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "LiveQueryStatisticsTab"));
        ResultsTab.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ResultsTab"));
        MessagesTab.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "MessagesTab"));
        ClientStatisticsTab.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ClientStatisticsTab"));
        Tabs = new TabControl
        {
            Name = "ResultTabs",
            TabStripPlacement = Avalonia.Controls.Dock.Top,
            Classes = { "resultTabs" },
            Items = { ResultsTab, MessagesTab, ExecutionPlanTab, ClientStatisticsTab, LiveStatisticsTab }
        };
        Tabs.SelectionChanged += (_, _) =>
        {
            UpdateGridZoomBarVisibility();
            PlanSelectionChanged?.Invoke(this, EventArgs.Empty);
        };
        _plan.SelectedOperatorChanged += (_, _) => PlanSelectionChanged?.Invoke(this, EventArgs.Empty);
        _live.SelectedOperatorChanged += (_, _) => PlanSelectionChanged?.Invoke(this, EventArgs.Empty);
        Children.Add(_gridZoomBar);
        Children.Add(Tabs);
        language.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == "Item[]")
            {
                UpdateHeaders();
                _statistics.Refresh();
                _plan.Refresh();
                _live.Refresh();
            }
        };
        UpdateHeaders();
    }

    public TabControl Tabs { get; }
    public TabItem ResultsTab { get; }
    public TabItem MessagesTab { get; }
    public TabItem ClientStatisticsTab { get; }
    /// <summary>The Execution plan tab after Messages (P2-001 §4); shown while the pane holds a plan.</summary>
    public TabItem ExecutionPlanTab { get; }
    public ExecutionPlanView ExecutionPlan => _plan;

    /// <summary>The selected execution plan operator when the Execution plan tab is active and visible,
    /// or null otherwise (P2-001 §5, SH-008 §7).</summary>
    public ExecutionPlanOperator? SelectedPlanOperator =>
        ExecutionPlanTab.IsVisible && Tabs.SelectedItem == ExecutionPlanTab ? _plan.SelectedOperator
        : LiveStatisticsTab.IsVisible && Tabs.SelectedItem == LiveStatisticsTab ? _live.SelectedOperator
        : null;

    /// <summary>The Live Query Statistics tab (P2-001 §7.3, QE-006 §4); shown after a run with Include Live Query
    /// Statistics on once the server reported a plan.</summary>
    public TabItem LiveStatisticsTab { get; }
    public ExecutionPlanView LiveStatistics => _live;

    /// <summary>Raised when the active execution plan operator selection changes or the user switches tabs.</summary>
    public event EventHandler? PlanSelectionChanged;
    public MessageEditor Messages { get; }
    public TextEditor TextView { get; }
    public Border GridZoomBar => _gridZoomBar;
    public DropDownButton GridZoomButton => _gridZoomButton;

    /// <summary>Grids of the current grid-mode run, top to bottom.</summary>
    public IReadOnlyList<ResultGrid> Grids => _gridList;

    /// <summary>Per-editor zoom percentage applied to all results grids in this pane (RS-001 §6: 50–400 %).</summary>
    public int GridZoomPercent
    {
        get => _gridZoomPercent;
        set
        {
            var clamped = GridZoom.Clamp(value);
            if (clamped == _gridZoomPercent)
                return;
            _gridZoomPercent = clamped;
            _gridZoomButton.Content = GridZoom.FormatPercent(_gridZoomPercent);
            foreach (var grid in _gridList)
                grid.ZoomPercent = _gridZoomPercent;
            GridZoomChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public void ZoomInGrid() => GridZoomPercent = GridZoom.StepWheel(GridZoomPercent, 1);

    public void ZoomOutGrid() => GridZoomPercent = GridZoom.StepWheel(GridZoomPercent, -1);

    public void ResetGridZoom() => GridZoomPercent = GridZoom.DefaultPercent;

    /// <summary>Raised when <see cref="GridZoomPercent"/> changes.</summary>
    public event EventHandler? GridZoomChanged;

    public Func<ResultGrid, Task<bool>>? ExportGrid { get; set; }
    public Func<ResultGrid, bool>? CanExportGrid { get; set; }

    /// <summary>"Display JSON in text columns as Hyperlink" for grids added from now on
    /// (RS-001 §5; QE-008 Grid "JSON as link").</summary>
    public bool JsonInTextAsLink { get; set; } = SettingsStore.DisplayJsonAsHyperlink.DefaultValue;

    /// <summary>"Retain CR/LF on copy or save" for grids added from now on (RS-002 §7).</summary>
    public bool RetainLineBreaksOnCopy { get; set; } = SettingsStore.GridExportRetainLineBreaks.DefaultValue;

    /// <summary>"Quote strings containing list separators when saving .csv results" for grids added
    /// from now on (QE-008 §5, RS-002 §5).</summary>
    public bool QuoteCsvOnSave { get; set; } = SettingsStore.GridExportQuoteCsv.DefaultValue;

    /// <summary>"Scroll as results are received" for Results to Text (RS-003 §5, §7).</summary>
    public bool ScrollTextAsReceived { get; set; } = SettingsStore.ResultsToTextScrollAsReceived.DefaultValue;

    /// <summary>True while the Results to Text view is following incoming output.</summary>
    public bool IsFollowingTextOutput => _textScrollFollow.IsFollowing;

    /// <summary>Raised when the user opens a hyperlink cell of any grid (RS-001 §5).</summary>
    public event EventHandler<CellLinkRequest>? LinkActivated;

    /// <summary>Raised when the selection of any results grid changes.</summary>
    public event EventHandler? GridSelectionChanged;

    /// <summary>Current cell of the last focused results grid, or of the first grid with rows
    /// before any grid has been focused; <see langword="null"/> when no grid cell is active
    /// (QE-007 §5).</summary>
    public GridCell? CurrentGridCell
    {
        get
        {
            if (Destination != ResultDestination.Grid)
                return null;
            if (_lastFocusedGrid is { } focused)
                return focused.Surface.CurrentCell;
            foreach (var grid in _gridList)
            {
                if (grid.Surface.CurrentCell is { } cell)
                    return cell;
            }
            return null;
        }
    }

    /// <summary>Raised when <see cref="CurrentGridCell"/> changes (QE-007 §5).</summary>
    public event EventHandler<GridCell?>? GridPositionChanged;

    /// <summary>Raised when the user invokes Save Results As... from the text view context menu (RS-003 §6).</summary>
    public event EventHandler? SaveTextResultsRequested;

    /// <summary>Destination the shown results were produced with.</summary>
    public ResultDestination Destination { get; private set; } = ResultDestination.Grid;

    /// <summary>Text of the Messages tab, including output not yet flushed to the view.</summary>
    public string MessagesText => _messages.ToString();

    /// <summary>Text of the text-mode view, including output not yet flushed.</summary>
    public string ResultsText => TextView.Text + _pendingText;

    /// <summary>Registers Copy and Select All on the text results view's focus scope.</summary>
    public void RegisterTextViewCommands(Action refresh)
    {
        var focus = new CommandScope();
        TextView.SetValue(MainWindow.CommandScopeProperty, focus);
        focus.Register("Copy", () => TextView.Copy(), () => TextView.CanCopy);
        focus.Register("SelectAll", () => TextView.SelectAll(), () => TextView.CanSelectAll);
        TextView.TextArea.SelectionChanged += (_, _) => refresh();
    }

    internal void RegisterPrinting(Func<Func<QueryPrintSource>, Task> print, Func<Task> setup, Func<bool> canPrint)
    {
        _print = print;
        _pageSetup = setup;
        _canPrint = canPrint;
        var scope = new CommandScope();
        SetValue(MainWindow.CommandScopeProperty, scope);
        scope.Register("Print", async () => await print(() => ActivePrintSource()!), () => canPrint() && HasActivePrintSource());
        var messageMenu = new ContextMenu { Name = "QueryMessagesContextMenu" };
        var copy = ContextItem("Copy", () => { Messages.Copy(); return Task.CompletedTask; });
        var selectAll = ContextItem("SelectAll", () => { Messages.SelectAll(); return Task.CompletedTask; });
        var pageSetup = ContextItem("PageSetup", setup);
        var printItem = ContextItem("Print", () => print(() => new QueryPrintSource(MessagesText)));
        messageMenu.Items.Add(copy);
        messageMenu.Items.Add(selectAll);
        messageMenu.Items.Add(new Separator());
        messageMenu.Items.Add(pageSetup);
        messageMenu.Items.Add(printItem);
        messageMenu.Opening += (_, _) =>
        {
            copy.IsEnabled = Messages.CanCopy;
            selectAll.IsEnabled = Messages.CanSelectAll;
            pageSetup.IsEnabled = printItem.IsEnabled = canPrint();
        };
        Messages.ContextMenu = messageMenu;
    }

    private bool HasActivePrintSource() => Tabs.SelectedItem == MessagesTab ||
        (Tabs.SelectedItem == ResultsTab && (Destination == ResultDestination.Text || _gridList.Count > 0));

    private QueryPrintSource? ActivePrintSource()
    {
        if (Tabs.SelectedItem == MessagesTab)
            return new QueryPrintSource(MessagesText);
        if (Tabs.SelectedItem != ResultsTab)
            return null;
        if (Destination == ResultDestination.Text)
            return new QueryPrintSource(ResultsText);
        return (_lastFocusedGrid ?? _gridList.FirstOrDefault())?.CreatePrintSource();
    }

    private MenuItem ContextItem(string key, Func<Task> action)
    {
        var item = new MenuItem { Name = key };
        item.Bind(MenuItem.HeaderProperty, LocExtension.Bind(_language, key));
        item.Click += async (_, _) => await action();
        return item;
    }

    /// <summary>Clears the previous run's output and prepares the Results tab for
    /// <paramref name="destination"/> (QE-006 §7 Clearing). Grid stores are deleted.</summary>
    public void Clear(ResultDestination destination)
    {
        Destination = destination;
        DiscardPendingText();
        DiscardGrids();
        _messages.Clear();
        Messages.ClearMessages();
        _nextMessageLine = 1;
        _textScrollFollow.Reset(ScrollTextAsReceived);
        _programmaticTextScroll = true;
        try
        {
            TextView.Text = string.Empty;
        }
        finally
        {
            _programmaticTextScroll = false;
        }
        ResultsTab.Content = destination == ResultDestination.Text ? TextView : _gridScroll;
        ShowExecutionPlan(null);
        ShowLiveStatistics(null);
        UpdateHeaders();
        UpdateGridZoomBarVisibility();
    }

    /// <summary>Adds a grid below the existing ones, with a splitter between neighbors (QE-006 §7).</summary>
    public ResultGrid AddGrid(IReadOnlyList<ResultColumn> columns, ResultRowStore store)
    {
        var grid = new ResultGrid(_language, columns, store, JsonInTextAsLink, RetainLineBreaksOnCopy, QuoteCsvOnSave,
            _settings, _gridZoomPercent);
        if (ExportGrid is { } export && CanExportGrid is { } canExport)
            grid.RegisterExport(export, canExport);
        if (_print is { } print && _pageSetup is { } setup && _canPrint is { } canPrint)
            grid.RegisterPrinting(print, setup, canPrint);
        grid.LinkActivated += (_, request) => LinkActivated?.Invoke(this, request);
        grid.SelectionChanged += (_, _) =>
        {
            NotifyGridPositionChanged();
            GridSelectionChanged?.Invoke(this, EventArgs.Empty);
        };
        grid.ZoomWheelRequested += (_, deltaY) => GridZoomPercent = GridZoom.StepWheel(GridZoomPercent, deltaY);
        grid.Surface.GotFocus += (_, _) =>
        {
            _lastFocusedGrid = grid;
            NotifyGridPositionChanged();
        };
        double weight = 1;
        if (_gridList.Count > 0)
        {
            // GridSplitter expresses resized rows as star weights. Give a newly streamed
            // result an equal share while retaining the proportions of the existing rows.
            weight = _grids.RowDefinitions.Where(row => row.Height.IsStar).Average(row => row.Height.Value);
            var splitter = new GridSplitter
            {
                ResizeDirection = GridResizeDirection.Rows,
                ResizeBehavior = GridResizeBehavior.PreviousAndNext,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                Classes = { "resultGridSplitter" }
            };
            splitter.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, "ResultsSplitterName"));
            Grid.SetRow(splitter, _grids.RowDefinitions.Count);
            _grids.RowDefinitions.Add(new RowDefinition(new GridLength(GridSplitterHeight)));
            _grids.Children.Add(splitter);
            if (_gridList.Count == 1)
                _grids.RowDefinitions[0].MinHeight = ResultGrid.MinimumResizableHeight;
        }
        Grid.SetRow(grid, _grids.RowDefinitions.Count);
        _grids.RowDefinitions.Add(new RowDefinition(new GridLength(weight, GridUnitType.Star))
        {
            MinHeight = _gridList.Count == 0 ? 0 : ResultGrid.MinimumResizableHeight
        });
        _grids.Children.Add(grid);
        if (_gridList.Count > 0)
            _grids.MinHeight = (_gridList.Count + 1) * DefaultMinimumGridHeight + _gridList.Count * GridSplitterHeight;
        _gridList.Add(grid);
        return grid;
    }

    public void RefreshGrids()
    {
        foreach (var grid in _gridList)
            grid.Refresh();
    }

    public void AppendMessage(string line, bool isError = false, int? editorLine = null, bool separate = false,
        bool surroundWithBlankLines = false)
    {
        bool endsWithBlankLine = _messages.Length >= 2 && _messages[^2] == '\n';
        if ((surroundWithBlankLines || (separate && _messages.Length > 0)) && !endsWithBlankLine)
        {
            _messages.Append('\n');
            _nextMessageLine++;
        }
        line = line.ReplaceLineEndings("\n");
        int lineCount = 1 + line.AsSpan().Count('\n');
        if (isError)
            _pendingMessageErrors.Add((_nextMessageLine, lineCount, editorLine));
        _nextMessageLine += lineCount;
        _messages.Append(line).Append('\n');
        if (surroundWithBlankLines)
        {
            _messages.Append('\n');
            _nextMessageLine++;
        }
        ScheduleTextFlush();
    }

    public void AppendText(string text)
    {
        _pendingText.Append(text);
        ScheduleTextFlush();
    }

    /// <summary>Writes pending messages and text results to the views.</summary>
    public void FlushTextOutput()
    {
        CancelTextFlush();
        PublishTextOutput();
    }

    /// <summary>Discards text and error highlights that have not reached the views.</summary>
    public void DiscardPendingText()
    {
        CancelTextFlush();
        _messages.Length = Messages.Document.TextLength;
        _nextMessageLine = Messages.Document.LineCount;
        _pendingMessageErrors.Clear();
        _pendingText.Clear();
    }

    public void ShowTabs(ResultTabLayout layout)
    {
        ResultsTab.IsVisible = layout.Visible.HasFlag(ResultTab.Results);
        MessagesTab.IsVisible = layout.Visible.HasFlag(ResultTab.Messages);
        // Someone watching a run's live statistics keeps watching when results arrive or the run ends (P2-001 §7.3).
        if (!(LiveStatisticsTab.IsVisible && Tabs.SelectedItem == LiveStatisticsTab))
            Tabs.SelectedItem = layout.Active == ResultTab.Results ? ResultsTab : MessagesTab;
        UpdateGridZoomBarVisibility();
    }

    public void ShowClientStatistics(IReadOnlyList<ClientStatisticsTrial> trials)
    {
        _statistics.ShowTrials(trials);
        if (trials.Count == 0 && Tabs.SelectedItem == ClientStatisticsTab)
            Tabs.SelectedItem = ResultsTab.IsVisible ? ResultsTab : MessagesTab;
        ClientStatisticsTab.IsVisible = trials.Count > 0;
    }

    /// <summary>Shows <paramref name="plan"/> in the Execution plan tab, or hides the tab for null.
    /// With <paramref name="activate"/> the tab becomes the selected one (P2-001 §7.1).</summary>
    public void ShowExecutionPlan(ExecutionPlan? plan, bool activate = false)
    {
        _plan.ShowPlan(plan);
        var visible = plan is { Statements.Count: > 0 };
        if (!visible && Tabs.SelectedItem == ExecutionPlanTab)
            Tabs.SelectedItem = ResultsTab.IsVisible ? ResultsTab : MessagesTab;
        ExecutionPlanTab.IsVisible = visible;
        if (visible && activate)
            Tabs.SelectedItem = ExecutionPlanTab;
        UpdateGridZoomBarVisibility();
    }

    /// <summary>Shows <paramref name="plan"/> in the Live Query Statistics tab, or hides the tab for null. A newer
    /// snapshot of the same run keeps the zoom, scroll position and selection; <paramref name="activate"/> selects the
    /// tab (P2-001 §7.3).</summary>
    public void ShowLiveStatistics(ExecutionPlan? plan, bool activate = false)
    {
        var visible = plan is { Statements.Count: > 0 };
        if (visible && LiveStatisticsTab.IsVisible)
            _live.UpdatePlan(plan);
        else
            _live.ShowPlan(visible ? plan : null);
        if (!visible && Tabs.SelectedItem == LiveStatisticsTab)
            Tabs.SelectedItem = ResultsTab.IsVisible ? ResultsTab : MessagesTab;
        LiveStatisticsTab.IsVisible = visible;
        if (visible && activate)
            Tabs.SelectedItem = LiveStatisticsTab;
        UpdateGridZoomBarVisibility();
    }

    public bool SelectAdjacentTab(int delta)
    {
        var visible = Tabs.Items.OfType<TabItem>().Where(item => item.IsVisible).ToArray();
        if (visible.Length < 2)
            return false;

        var currentIndex = Array.IndexOf(visible, Tabs.SelectedItem as TabItem);
        var nextIndex = currentIndex < 0 ? 0 : (currentIndex + delta + visible.Length) % visible.Length;
        Tabs.SelectedItem = visible[nextIndex];
        return true;
    }

    public bool FocusActiveTabContent()
    {
        if (!IsVisible)
            return false;

        if (Tabs.SelectedItem == ResultsTab)
        {
            if (Destination == ResultDestination.Text)
                return TextView.TextArea.Focus();
            if (_gridList.FirstOrDefault() is { } grid)
                return grid.Surface.Focus();
        }
        else if (Tabs.SelectedItem == MessagesTab)
        {
            return Messages.TextArea.Focus();
        }
        else if (Tabs.SelectedItem == ClientStatisticsTab)
        {
            return _statistics.Focus();
        }
        else if (Tabs.SelectedItem == ExecutionPlanTab)
        {
            return _plan.Focus();
        }
        else if (Tabs.SelectedItem == LiveStatisticsTab)
        {
            return _live.Focus();
        }

        return Tabs.Focus();
    }

    /// <summary>Deletes the grids' row stores when the editor closes.</summary>
    public void Close()
    {
        DiscardPendingText();
        DiscardGrids();
        _messages.Clear();
    }

    private void DiscardGrids()
    {
        _lastFocusedGrid = null;
        foreach (var grid in _gridList)
            grid.Dispose();
        _gridList.Clear();
        _grids.Children.Clear();
        _grids.RowDefinitions.Clear();
        _grids.MinHeight = 0;
        _gridScroll.Offset = default;
        NotifyGridPositionChanged();
    }

    private void NotifyGridPositionChanged()
    {
        var current = CurrentGridCell;
        if (current == _reportedGridCell)
            return;
        _reportedGridCell = current;
        GridPositionChanged?.Invoke(this, current);
    }

    private void OnZoomBarPointerWheelChanged(object? sender, PointerWheelEventArgs e)
    {
        if (!e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.Delta.Y == 0)
            return;
        GridZoomPercent = GridZoom.StepWheel(GridZoomPercent, e.Delta.Y);
        e.Handled = true;
    }

    private void UpdateGridZoomBarVisibility() =>
        _gridZoomBar.IsVisible = Destination == ResultDestination.Grid
            && ResultsTab.IsVisible
            && ReferenceEquals(Tabs.SelectedItem, ResultsTab);

    private void ScheduleTextFlush() => _pendingFlush ??= Dispatcher.UIThread.InvokeAsync(() =>
    {
        _pendingFlush = null;
        PublishTextOutput();
    }, DispatcherPriority.Background);

    private void CancelTextFlush()
    {
        _pendingFlush?.Abort();
        _pendingFlush = null;
    }

    private void PublishTextOutput()
    {
        foreach (var (firstLine, lineCount, editorLine) in _pendingMessageErrors)
            Messages.MarkError(firstLine, lineCount, editorLine);
        _pendingMessageErrors.Clear();
        var document = Messages.Document;
        if (document.TextLength < _messages.Length)
            document.Insert(document.TextLength, _messages.ToString(document.TextLength,
                _messages.Length - document.TextLength));
        if (_pendingText.Length == 0)
            return;
        bool shouldFollow = _textScrollFollow.IsFollowing;
        _programmaticTextScroll = true;
        try
        {
            TextView.Document.Insert(TextView.Document.TextLength, _pendingText.ToString());
            _pendingText.Clear();
            if (shouldFollow)
                ScrollTextViewToEnd();
        }
        finally
        {
            _programmaticTextScroll = false;
        }
    }

    private void ScrollTextViewToEnd()
    {
        var textView = TextView.TextArea.TextView;
        textView.EnsureVisualLines();
        if (_textScrollViewer == null || _textScrollViewer.Viewport.Height <= 0)
            return;
        var maxOffset = Math.Max(0, textView.DocumentHeight - _textScrollViewer.Viewport.Height);
        _textScrollViewer.Offset = new Vector(_textScrollViewer.Offset.X, maxOffset);
        _textScrollFollow.RecordProgrammaticScroll(maxOffset);
    }

    private void AttachTextScrollViewer()
    {
        DetachTextScrollViewer();
        _textScrollViewer = TextView.TextArea.TextView.FindAncestorOfType<ScrollViewer>();
        if (_textScrollViewer != null)
            _textScrollViewer.ScrollChanged += OnTextScrollChanged;
    }

    private void DetachTextScrollViewer()
    {
        if (_textScrollViewer != null)
        {
            _textScrollViewer.ScrollChanged -= OnTextScrollChanged;
            _textScrollViewer = null;
        }
    }

    private void OnTextScrollChanged(object? sender, ScrollChangedEventArgs e)
    {
        if (_programmaticTextScroll || _textScrollViewer == null)
            return;
        var documentHeight = TextView.TextArea.TextView.DocumentHeight;
        if (_textScrollFollow.IsFollowing &&
            (Math.Abs(e.ExtentDelta.Y) > 0.01 || Math.Abs(e.ViewportDelta.Y) > 0.01))
        {
            var maxOffset = Math.Max(0, documentHeight - _textScrollViewer.Viewport.Height);
            if (Math.Abs(_textScrollViewer.Offset.Y - maxOffset) > 0.5)
            {
                _programmaticTextScroll = true;
                try
                {
                    _textScrollViewer.Offset = new Vector(_textScrollViewer.Offset.X, maxOffset);
                    _textScrollFollow.RecordProgrammaticScroll(maxOffset);
                }
                finally
                {
                    _programmaticTextScroll = false;
                }
                return;
            }
        }
        if (Math.Abs(e.OffsetDelta.Y) < 0.01)
            return;
        _textScrollFollow.OnUserScroll(
            _textScrollViewer.Offset.Y,
            _textScrollViewer.Viewport.Height,
            documentHeight);
    }

    private void OnTextScrollOffsetChanged(object? sender, EventArgs e)
    {
        if (_programmaticTextScroll)
            return;
        var textView = TextView.TextArea.TextView;
        var scrollable = (IScrollable)textView;
        _textScrollFollow.OnUserScroll(scrollable.Offset.Y, scrollable.Viewport.Height, textView.DocumentHeight);
    }

    /// <summary>RS-003 §6 context menu for the Results to Text view.</summary>
    private ContextMenu BuildTextContextMenu(Localizer language)
    {
        var copy = CreateItem("Copy", "Copy", KeyGesture.Parse("Ctrl+C"));
        copy.Click += (_, _) => TextView.Copy();

        var selectAll = CreateItem("SelectAll", "SelectAll", KeyGesture.Parse("Ctrl+A"));
        selectAll.Click += (_, _) => TextView.SelectAll();

        var saveResultsAs = CreateItem("SaveResultsAs", "SaveResultsAs");
        saveResultsAs.Click += (_, _) => SaveTextResultsRequested?.Invoke(this, EventArgs.Empty);

        var find = CreateItem("Find", "Find", KeyGesture.Parse("Ctrl+F"));
        find.IsEnabled = false;

        var print = CreateItem("Print", "Print");
        print.Click += async (_, _) =>
        {
            if (_print is { } show)
                await show(() => new QueryPrintSource(ResultsText));
        };

        var menu = new ContextMenu
        {
            Name = "ResultsTextContextMenu",
            Items =
            {
                copy,
                selectAll,
                new Separator(),
                saveResultsAs,
                new Separator(),
                find,
                print
            }
        };

        void SyncEnabled()
        {
            copy.IsEnabled = TextView.CanCopy;
            selectAll.IsEnabled = TextView.CanSelectAll;
            saveResultsAs.IsEnabled = ResultsText.Length > 0;
            print.IsEnabled = _canPrint?.Invoke() == true;
        }

        menu.Opening += (_, _) => SyncEnabled();
        menu.Opened += (_, _) => SyncEnabled();
        SyncEnabled();
        return menu;

        MenuItem CreateItem(string name, string labelKey, KeyGesture? gesture = null)
        {
            var item = new MenuItem { Name = name, InputGesture = gesture };
            item.Bind(MenuItem.HeaderProperty, LocExtension.Bind(language, labelKey));
            return item;
        }
    }

    private void UpdateHeaders()
    {
        ResultsTab.Header = Header(Destination == ResultDestination.Text ? PageIcon : GridIcon, "ResultsTab");
        MessagesTab.Header = Header(PageIcon, "MessagesTab");
    }

    private StackPanel Header(string icon, string key) => new()
    {
        Orientation = Orientation.Horizontal,
        Spacing = 4,
        Children =
        {
            new Avalonia.Controls.Shapes.Path
            {
                Data = Geometry.Parse(icon),
                Width = 12,
                Height = 12,
                StrokeThickness = 1,
                Classes = { "resultTabIcon" }
            },
            HeaderText(key)
        }
    };

    private TextBlock HeaderText(string key)
    {
        var text = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        text.Bind(TextBlock.TextProperty, LocExtension.Bind(_language, key));
        return text;
    }
}
