using System.Data.Common;
using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Tsdm.Core;
using Tsdm.Data;

namespace Tsdm.App;

/// <summary>A Query Store report document (P2-015 §4, §5, §7). Every report but Overall Resource Consumption shows
/// the Metric / Statistic toolbar, a left pane of queries (or wait categories) as a bar chart or grid, the plan summary
/// of the selected query with Force Plan / Unforce Plan, and the selected plan in the graphical plan viewer. Overall
/// Resource Consumption shows four time-series charts instead; Tracked Queries replaces the left pane with a
/// tracking query id box. <see cref="QueryStore.LayoutFor"/> decides what each report shows.</summary>
internal sealed class QueryStoreReportView : DockPanel
{
    private readonly Localizer _language;
    private readonly IQueryStoreReportSource _source;
    private readonly IReadOnlyList<QueryStoreStatistic> _statistics;
    private readonly TextBlock _topHeader = new() { Name = "QueryStoreTopHeader", FontWeight = FontWeight.SemiBold, Margin = new Thickness(6, 4), VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _planSummaryHeader = new() { Name = "QueryStorePlanSummaryHeader", FontWeight = FontWeight.SemiBold, Margin = new Thickness(6, 4) };
    private readonly TextBlock _planHeader = new() { Name = "QueryStorePlanHeader", FontWeight = FontWeight.SemiBold, Margin = new Thickness(6, 4) };
    private readonly ContentControl _gridHeaderHost = new() { Name = "QueryStoreGridHeader", Margin = new Thickness(6, 0, 6, 0) };
    private readonly TextBlock[] _consumptionHeaders = new TextBlock[4];
    private CancellationTokenSource? _loading;
    private bool _syncing;
    private bool _closed;

    // Overall Resource Consumption charts in order; each label key names the chart (P2-015 §5 †).
    private static readonly string[] ConsumptionKeys =
        ["QueryStoreMetricDuration", "QueryStoreConsumptionExecutions", "QueryStoreMetricCpuTime", "QueryStoreMetricLogicalReads"];

    public QueryStoreReportView(Localizer language, ObjectExplorerNode serverRoot, string server, string database,
        QueryStoreReportDefinition report, IQueryStoreReportSource source)
    {
        _language = language;
        _source = source;
        ServerRoot = serverRoot;
        Server = server;
        Database = database;
        Report = report;
        Layout = QueryStore.LayoutFor(report.Kind);
        Options = QueryStoreReportOptions.For(report.Kind);
        _statistics = QueryStore.StatisticsFor(report.Kind);
        Name = "QueryStoreReport";
        Commands = new CommandScope();
        Commands.Register("Refresh", () => _ = RefreshAsync(), () => !_closed);
        Commands.Register("CancelReport", () => _loading?.Cancel(), () => IsLoading);
        SetValue(MainWindow.CommandScopeProperty, Commands);
        SetValue(MainWindow.KeyScopeProperty, KeyBindingScopes.Report);

        MetricBox = new ComboBox { Name = "QueryStoreMetric", MinWidth = 180 };
        foreach (var metric in QueryStore.Metrics)
            MetricBox.Items.Add(LocalizedItem(metric.LabelKey, metric));
        MetricBox.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "QueryStoreMetricName"));
        StatisticBox = new ComboBox { Name = "QueryStoreStatistic", MinWidth = 90 };
        foreach (var statistic in _statistics)
            StatisticBox.Items.Add(LocalizedItem(QueryStore.StatisticLabelKey(statistic), statistic));
        StatisticBox.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "QueryStoreStatisticName"));
        MetricBox.SelectionChanged += (_, _) => OnMetricChanged();
        StatisticBox.SelectionChanged += (_, _) => OnStatisticChanged();

        TrackingQueryBox = new NumericUpDown
        {
            Name = "QueryStoreTrackingQuery",
            Minimum = 1,
            Maximum = long.MaxValue,
            Increment = 1,
            FormatString = "0",
            MinWidth = 140
        };
        TrackingQueryBox.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "QueryStoreTrackingQueryName"));
        TrackingQueryBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                TrackQuery();
                e.Handled = true;
            }
        };
        TrackButton = ToolbarButton("QueryStoreTrack", "QueryStoreTrack", TrackQuery);

        RefreshButton = ToolbarButton("QueryStoreRefresh", "QueryStoreRefresh", () => _ = RefreshAsync());
        ViewToggle = new ToggleButton { Name = "QueryStoreViewToggle", Padding = new Thickness(8, 2) };
        ViewToggle.IsCheckedChanged += (_, _) => UpdateViewMode();
        ViewQueryTextButton = ToolbarButton("QueryStoreViewQueryText", "QueryStoreViewQueryText", () => _ = ViewQueryTextAsync());
        ConfigureButton = ToolbarButton("QueryStoreConfigure", "QueryStoreConfigure", () => { });
        ConfigureButton.Flyout = BuildConfigureFlyout();

        var tracks = Report.Kind == QueryStoreReportKind.TrackedQueries;
        var toolbar = new StackPanel
        {
            Name = "QueryStoreToolbar",
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Margin = new Thickness(6, 4)
        };
        if (tracks)
            toolbar.Children.AddRange([Label("QueryStoreTrackingQueryLabel"), TrackingQueryBox, TrackButton]);
        if (Layout.ShowsMetric)
            toolbar.Children.AddRange([Label("QueryStoreMetricLabel"), MetricBox]);
        if (Layout.ShowsStatistic)
            toolbar.Children.AddRange([Label("QueryStoreStatisticLabel"), StatisticBox]);
        toolbar.Children.Add(RefreshButton);
        if (Layout.ShowsViewToggle)
            toolbar.Children.Add(ViewToggle);
        if (Layout.ShowsPlans)
            toolbar.Children.Add(ViewQueryTextButton);
        toolbar.Children.Add(ConfigureButton);
        toolbar.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "QueryStoreToolbarName"));
        SetDock(toolbar, Avalonia.Controls.Dock.Top);
        Children.Add(toolbar);

        CancelButton = ToolbarButton("QueryStoreCancel", "QueryStoreCancel", () => _loading?.Cancel());
        var loadingText = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        loadingText.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "QueryStoreLoading"));
        LoadingPanel = new StackPanel
        {
            Name = "QueryStoreLoading",
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Margin = new Thickness(12, 2),
            IsVisible = false,
            Children =
            {
                new ProgressBar { IsIndeterminate = true, Width = 120, VerticalAlignment = VerticalAlignment.Center },
                loadingText,
                CancelButton
            }
        };
        SetDock(LoadingPanel, Avalonia.Controls.Dock.Top);
        Children.Add(LoadingPanel);

        Status = new TextBlock { Name = "QueryStoreStatus", Margin = new Thickness(12, 2), TextWrapping = TextWrapping.Wrap, IsVisible = false };
        SetDock(Status, Avalonia.Controls.Dock.Top);
        Children.Add(Status);

        Chart = new QueryStoreBarChart { Name = "QueryStoreChart", Focusable = true, MinHeight = 160 };
        Chart.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language,
            Report.Kind == QueryStoreReportKind.QueryWaitStatistics ? "QueryStoreWaitChartName" : "QueryStoreChartName"));
        Chart.SelectedIndexChanged += (_, _) => SelectQuery(Chart.SelectedIndex);
        Chart.Activated += (_, _) => DrillIntoCategory();
        Grid = new ListBox
        {
            Name = "QueryStoreGrid",
            SelectionMode = SelectionMode.Single,
            IsVisible = false,
            ItemTemplate = new FuncDataTemplate<object>((row, _) => row switch
            {
                QueryStoreTopQuery query => GridRow(query),
                QueryStoreWaitCategory category => CategoryRow(category),
                _ => null
            })
        };
        Grid.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "QueryStoreGridName"));
        Grid.SelectionChanged += (_, _) => SelectQuery(Grid.SelectedIndex);
        Grid.DoubleTapped += (_, _) => DrillIntoCategory();
        Grid.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && ShowsCategories)
            {
                DrillIntoCategory();
                e.Handled = true;
            }
        };
        GridHeaderRow = _gridHeaderHost;
        _gridHeaderHost.IsVisible = false;
        RebuildGridHeader();

        // Query Wait Statistics drills from the categories into the queries waiting on one of them (P2-015 §5).
        DrillButton = ToolbarButton("QueryStoreDrill", "QueryStoreViewCategoryQueries", DrillOrBack);
        DrillButton.Margin = new Thickness(6, 2);
        DrillButton.IsVisible = Report.Kind == QueryStoreReportKind.QueryWaitStatistics;
        var leftHeader = new DockPanel();
        SetDock(DrillButton, Avalonia.Controls.Dock.Right);
        leftHeader.Children.Add(DrillButton);
        leftHeader.Children.Add(_topHeader);
        var left = new DockPanel();
        SetDock(leftHeader, Avalonia.Controls.Dock.Top);
        SetDock(_gridHeaderHost, Avalonia.Controls.Dock.Top);
        left.Children.Add(leftHeader);
        left.Children.Add(_gridHeaderHost);
        left.Children.Add(new Panel { Children = { Chart, Grid } });

        PlanChart = new QueryStorePlanSummaryChart { Name = "QueryStorePlanChart", Focusable = true, MinHeight = 120 };
        PlanChart.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "QueryStorePlanChartName"));
        PlanChart.PlanClicked += (_, planId) => SelectPlan(planId);
        PlanList = new ListBox
        {
            Name = "QueryStorePlans",
            SelectionMode = SelectionMode.Single,
            MaxHeight = 120,
            ItemTemplate = new FuncDataTemplate<QueryStorePlanItem>((item, _) => item == null ? null : PlanListRow(item))
        };
        PlanList.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "QueryStorePlanListName"));
        PlanList.SelectionChanged += (_, _) =>
        {
            if (!_syncing && PlanList.SelectedItem is QueryStorePlanItem item)
                SelectPlan(item.PlanId);
        };
        ForcePlanButton = ToolbarButton("QueryStoreForcePlan", "QueryStoreForcePlan", () => _ = ChangePlanForcingAsync(force: true));
        UnforcePlanButton = ToolbarButton("QueryStoreUnforcePlan", "QueryStoreUnforcePlan", () => _ = ChangePlanForcingAsync(force: false));
        var planActions = new StackPanel
        {
            Name = "QueryStorePlanActions",
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Margin = new Thickness(6, 4),
            Children = { ForcePlanButton, UnforcePlanButton }
        };
        var right = new DockPanel();
        SetDock(_planSummaryHeader, Avalonia.Controls.Dock.Top);
        SetDock(planActions, Avalonia.Controls.Dock.Bottom);
        SetDock(PlanList, Avalonia.Controls.Dock.Bottom);
        right.Children.Add(_planSummaryHeader);
        right.Children.Add(planActions);
        right.Children.Add(PlanList);
        right.Children.Add(PlanChart);

        PlanView = new ExecutionPlanView(language);
        ConsumptionCharts = ConsumptionKeys.Select((_, index) => new QueryStoreBarChart
        {
            Name = FormattableString.Invariant($"QueryStoreConsumptionChart{index}"),
            Focusable = true,
            MinHeight = 100
        }).ToArray();
        ConsumptionDetail = new TextBlock { Name = "QueryStoreConsumptionDetail", Margin = new Thickness(6, 4), TextWrapping = TextWrapping.Wrap };
        if (!Layout.ShowsPlans)
        {
            Children.Add(BuildConsumptionPanes());
        }
        else
        {
            var bottom = new DockPanel();
            SetDock(_planHeader, Avalonia.Controls.Dock.Top);
            bottom.Children.Add(_planHeader);
            bottom.Children.Add(PlanView);

            var top = new Grid { ColumnDefinitions = new ColumnDefinitions("*,4,*") };
            if (Layout.ShowsQueryList)
            {
                Avalonia.Controls.Grid.SetColumn(right, 2);
                var verticalSplitter = new GridSplitter { ResizeDirection = GridResizeDirection.Columns };
                Avalonia.Controls.Grid.SetColumn(verticalSplitter, 1);
                top.Children.Add(left);
                top.Children.Add(verticalSplitter);
            }
            else
            {
                // Tracked Queries: the plan summary of the tracked query spans the top (P2-015 §5 †).
                Avalonia.Controls.Grid.SetColumnSpan(right, 3);
            }
            top.Children.Add(right);
            var panes = new Grid { RowDefinitions = new RowDefinitions("*,4,*") };
            var horizontalSplitter = new GridSplitter { ResizeDirection = GridResizeDirection.Rows };
            Avalonia.Controls.Grid.SetRow(horizontalSplitter, 1);
            Avalonia.Controls.Grid.SetRow(bottom, 2);
            panes.Children.Add(top);
            panes.Children.Add(horizontalSplitter);
            panes.Children.Add(bottom);
            Children.Add(panes);
        }

        _syncing = true;
        MetricBox.SelectedIndex = IndexOf(QueryStore.Metrics, Options.Metric);
        StatisticBox.SelectedIndex = IndexOf(_statistics, Options.Statistic);
        _syncing = false;
        UpdateViewMode();
        UpdateHeaders();
        UpdateDrillButton();
        UpdateCommands();
    }

    internal ObjectExplorerNode ServerRoot { get; }
    internal string Server { get; }
    internal string Database { get; }
    internal QueryStoreReportDefinition Report { get; }
    internal QueryStoreReportLayout Layout { get; }
    public CommandScope Commands { get; }
    internal QueryStoreReportOptions Options { get; private set; }
    internal IReadOnlyList<QueryStoreTopQuery> TopQueries { get; private set; } = [];
    internal QueryStoreTopQuery? SelectedQuery { get; private set; }
    internal IReadOnlyList<QueryStorePlanPoint> PlanPoints { get; private set; } = [];
    internal long? SelectedPlanId { get; private set; }
    internal IReadOnlyList<QueryStoreWaitCategory> WaitCategories { get; private set; } = [];
    internal QueryStoreWaitCategory? SelectedCategory { get; private set; }
    internal IReadOnlyList<QueryStoreConsumptionPoint> Consumption { get; private set; } = [];
    internal long? TrackedQueryId { get; private set; }
    internal bool IsLoading => _loading != null;
    internal ComboBox MetricBox { get; }
    internal ComboBox StatisticBox { get; }
    internal NumericUpDown TrackingQueryBox { get; }
    internal Button TrackButton { get; }
    internal Button RefreshButton { get; }
    internal ToggleButton ViewToggle { get; }
    internal Button ViewQueryTextButton { get; }
    internal Button ConfigureButton { get; }
    internal Button CancelButton { get; }
    internal StackPanel LoadingPanel { get; }
    internal TextBlock Status { get; }
    internal QueryStoreBarChart Chart { get; }
    internal ListBox Grid { get; }
    internal Control GridHeaderRow { get; }
    internal Button DrillButton { get; }
    internal QueryStorePlanSummaryChart PlanChart { get; }
    internal ListBox PlanList { get; }
    internal ExecutionPlanView PlanView { get; }
    internal Button ForcePlanButton { get; }
    internal Button UnforcePlanButton { get; }
    internal IReadOnlyList<QueryStoreBarChart> ConsumptionCharts { get; }
    internal TextBlock ConsumptionDetail { get; }
    internal ComboBox? IntervalBox { get; private set; }
    internal ComboBox? HistoryIntervalBox { get; private set; }
    internal NumericUpDown? TopCountBox { get; private set; }
    internal NumericUpDown? MinPlanCountBox { get; private set; }
    internal Button? ApplyConfigureButton { get; private set; }

    /// <summary>True while Query Wait Statistics lists the wait categories rather than the queries of one.</summary>
    internal bool ShowsCategories => Report.Kind == QueryStoreReportKind.QueryWaitStatistics && Options.WaitCategory == null;

    // Queries With Forced Plans knows the forced plan of each listed query even when it did not run in the interval.
    private long? ListedForcedPlanId => Report.Kind == QueryStoreReportKind.QueriesWithForcedPlans ? SelectedQuery?.ForcedPlanId : null;

    /// <summary>P2-015 §5 View query text: raised with the selected query's statement text.</summary>
    public event Action<string>? QueryTextRequested;

    /// <summary>Asks before forcing (true) or unforcing (false) a plan: (force, query id, plan id). Replaceable in
    /// tests; defaults to a Yes / No dialog.</summary>
    internal Func<bool, long, long, Task<bool>>? ConfirmPlanForcing { get; set; }

    /// <summary>Called when command availability changes.</summary>
    public Action? CommandsChanged { get; set; }

    /// <summary>Raised when <see cref="TabTitle"/> changes after a language switch.</summary>
    public event Action? TitleChanged;

    /// <summary>The document tab title: <c>&lt;report name&gt; [&lt;database&gt;]</c> (P2-015 §4).</summary>
    public string TabTitle => _language.Format("QueryStoreReportTabTitle", _language[Report.LabelKey], Database);

    /// <summary>Reloads the report: the left pane (or the consumption charts), then the plan summary and plan of the
    /// selected query (P2-015 §5 Refresh).</summary>
    public Task RefreshAsync() => RunAsync(LoadReportAsync);

    /// <summary>Tracked Queries: tracks the query id in the box (P2-015 §5 †).</summary>
    internal void TrackQuery()
    {
        if (_closed || TrackingQueryBox.Value is not { } value || value < 1)
            return;
        TrackedQueryId = (long)value;
        _ = RefreshAsync();
    }

    /// <summary>Cancels a running load and ignores later results once the tab closes.</summary>
    public void Close()
    {
        _closed = true;
        _loading?.Cancel();
        _language.PropertyChanged -= OnLanguageChanged;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _language.PropertyChanged -= OnLanguageChanged;
        if (!_closed)
            _language.PropertyChanged += OnLanguageChanged;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _language.PropertyChanged -= OnLanguageChanged;
        base.OnDetachedFromVisualTree(e);
    }

    // Texts formatted in code follow a language switch; bound labels update on their own.
    private void OnLanguageChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        ShowLeftPane(Chart.SelectedIndex);
        ShowPlanSummary();
        ShowConsumption(ConsumptionCharts[0].SelectedIndex);
        TitleChanged?.Invoke();
    }

    private async Task LoadReportAsync(CancellationToken token)
    {
        switch (Report.Kind)
        {
            case QueryStoreReportKind.OverallResourceConsumption:
                var consumption = await _source.LoadConsumptionAsync(Options, token);
                token.ThrowIfCancellationRequested();
                Consumption = consumption;
                ShowConsumption(consumption.Count > 0 ? consumption.Count - 1 : -1);
                if (consumption.Count == 0)
                    ShowStatus(_language["QueryStoreNoData"]);
                return;
            case QueryStoreReportKind.TrackedQueries:
                if (TrackedQueryId is not { } tracked)
                {
                    SelectedQuery = null;
                    await LoadPlanSummaryAsync(token);
                    ShowStatus(_language["QueryStoreTrackingPrompt"]);
                    return;
                }
                if (SelectedQuery?.QueryId != tracked)
                {
                    SelectedQuery = new QueryStoreTopQuery(tracked, 0, 0, 0, null);
                    SelectedPlanId = null;
                }
                await LoadPlanSummaryAsync(token);
                if (PlanPoints.Count == 0)
                    ShowStatus(_language.Format("QueryStoreTrackingNoData", tracked));
                return;
        }

        if (ShowsCategories)
        {
            var previousCategory = SelectedCategory?.Category;
            var categories = await _source.LoadWaitCategoriesAsync(Options, token);
            token.ThrowIfCancellationRequested();
            WaitCategories = categories;
            TopQueries = [];
            SelectedQuery = null;
            var categoryIndex = previousCategory == null ? -1
                : categories.ToList().FindIndex(category => string.Equals(category.Category, previousCategory, StringComparison.Ordinal));
            if (categoryIndex < 0 && categories.Count > 0)
                categoryIndex = 0;
            ShowLeftPane(categoryIndex);
            if (categories.Count == 0)
                ShowStatus(_language["QueryStoreNoData"]);
            await LoadPlanSummaryAsync(token);
            return;
        }

        var previous = SelectedQuery?.QueryId;
        var rows = Report.Kind == QueryStoreReportKind.QueriesWithForcedPlans
            ? await _source.LoadForcedPlanQueriesAsync(token)
            : await _source.LoadTopQueriesAsync(Options, token);
        token.ThrowIfCancellationRequested();
        TopQueries = rows;
        var index = previous is { } id ? IndexOfQuery(rows, id) : -1;
        if (index < 0 && rows.Count > 0)
            index = 0;
        ShowLeftPane(index);
        if (rows.Count == 0)
            ShowStatus(_language[Report.Kind == QueryStoreReportKind.QueriesWithForcedPlans ? "QueryStoreNoForcedPlans" : "QueryStoreNoData"]);
        await LoadPlanSummaryAsync(token);
    }

    private void OnMetricChanged()
    {
        if (_syncing || MetricBox.SelectedItem is not ComboBoxItem { Tag: QueryStoreMetric metric } || metric == Options.Metric)
            return;
        Options = Options.WithMetric(metric);
        _syncing = true;
        StatisticBox.SelectedIndex = IndexOf(_statistics, Options.Statistic);
        _syncing = false;
        UpdateHeaders();
        _ = RefreshAsync();
    }

    private void OnStatisticChanged()
    {
        if (_syncing || StatisticBox.SelectedItem is not ComboBoxItem { Tag: QueryStoreStatistic statistic } || statistic == Options.Statistic)
            return;
        Options = Options with { Statistic = statistic };
        UpdateHeaders();
        _ = RefreshAsync();
    }

    private void SelectQuery(int index)
    {
        if (_syncing)
            return;
        if (ShowsCategories)
        {
            if (index < 0 || index >= WaitCategories.Count)
                return;
            SelectedCategory = WaitCategories[index];
            SyncQuerySelection(index);
            UpdateDrillButton();
            return;
        }
        if (index < 0 || index >= TopQueries.Count || TopQueries[index] == SelectedQuery)
            return;
        SelectedQuery = TopQueries[index];
        SyncQuerySelection(index);
        _ = RunAsync(LoadPlanSummaryAsync);
    }

    private void DrillOrBack()
    {
        if (ShowsCategories)
            DrillIntoCategory();
        else
            BackToCategories();
    }

    /// <summary>Query Wait Statistics: lists the queries waiting on the selected category (P2-015 §5).</summary>
    internal void DrillIntoCategory()
    {
        if (_closed || !ShowsCategories || SelectedCategory is not { } category)
            return;
        Options = Options with { WaitCategory = category.Category };
        SelectedQuery = null;
        SelectedPlanId = null;
        WaitCategories = [];
        ShowLeftPane(-1);
        RebuildGridHeader();
        UpdateDrillButton();
        _ = RefreshAsync();
    }

    /// <summary>Query Wait Statistics: returns from the queries of a category to the categories.</summary>
    internal void BackToCategories()
    {
        if (_closed || Report.Kind != QueryStoreReportKind.QueryWaitStatistics || Options.WaitCategory == null)
            return;
        var category = Options.WaitCategory;
        Options = Options with { WaitCategory = null };
        SelectedQuery = null;
        SelectedPlanId = null;
        TopQueries = [];
        ShowLeftPane(-1);
        // The reload selects the category the queries came from again.
        SelectedCategory = new QueryStoreWaitCategory(category, 0);
        RebuildGridHeader();
        UpdateDrillButton();
        _ = RefreshAsync();
    }

    private void SelectPlan(long planId)
    {
        if (SelectedPlanId == planId || !QueryStore.PlanIds(PlanPoints, ListedForcedPlanId).Contains(planId))
            return;
        SelectedPlanId = planId;
        SyncPlanSelection();
        _ = RunAsync(LoadPlanAsync);
    }

    private async Task LoadPlanSummaryAsync(CancellationToken token)
    {
        var previousPlan = SelectedPlanId;
        if (SelectedQuery is not { } query)
        {
            PlanPoints = [];
            SelectedPlanId = null;
            ShowPlanSummary();
            PlanView.ShowPlan(null);
            UpdateHeaders();
            return;
        }

        var points = await _source.LoadPlanSummaryAsync(query.QueryId, Options, token);
        token.ThrowIfCancellationRequested();
        PlanPoints = points;
        // Keep the selected plan across reloads; otherwise show the forced plan of Queries With Forced Plans or the
        // most recently used plan.
        var plans = QueryStore.PlanIds(points, ListedForcedPlanId);
        SelectedPlanId = previousPlan is { } kept && plans.Contains(kept) ? kept
            : ListedForcedPlanId ?? (points.Count > 0 ? points[^1].PlanId : null);
        ShowPlanSummary();
        await LoadPlanAsync(token);
    }

    private async Task LoadPlanAsync(CancellationToken token)
    {
        UpdateHeaders();
        if (SelectedPlanId is not { } planId)
        {
            PlanView.ShowPlan(null);
            return;
        }
        var xml = await _source.LoadPlanXmlAsync(planId, token);
        token.ThrowIfCancellationRequested();
        if (ExecutionPlan.TryParse(xml, out var plan))
        {
            PlanView.ShowPlan(plan);
        }
        else
        {
            PlanView.ShowPlan(null);
            ShowStatus(_language["QueryStorePlanUnavailable"]);
        }
    }

    // Reads the text alongside any running load instead of replacing it, so the plan pane keeps loading.
    private async Task ViewQueryTextAsync()
    {
        if (_closed || SelectedQuery is not { } query)
            return;
        ViewQueryTextButton.IsEnabled = false;
        try
        {
            var text = await _source.LoadQueryTextAsync(query.QueryId, CancellationToken.None);
            if (_closed)
                return;
            if (text == null)
                ShowStatus(_language["QueryStoreQueryTextUnavailable"]);
            else
                QueryTextRequested?.Invoke(text);
        }
        catch (Exception error) when (error is DbException or InvalidOperationException or NotSupportedException
            or IOException or CertificateValidationException or ArgumentException)
        {
            if (!_closed)
                ShowStatus(_language.Format("QueryStoreFailed", error.Message));
        }
        finally
        {
            UpdateCommands();
        }
    }

    // P2-015 §5 Force Plan / Unforce Plan: confirm, write on the report's own connection, then reload the plan summary
    // so the forced state shown is the one Query Store reports. Queries With Forced Plans reloads its list, too. A
    // failed write shows the server error (§7.3).
    private async Task ChangePlanForcingAsync(bool force)
    {
        if (_closed || IsLoading || SelectedQuery is not { } query || SelectedPlanId is not { } planId ||
            !(force ? QueryStore.CanForcePlan(PlanPoints, planId, ListedForcedPlanId)
                : QueryStore.CanUnforcePlan(PlanPoints, planId, ListedForcedPlanId)))
            return;
        if (!await ConfirmAsync(force, query.QueryId, planId) || _closed)
            return;
        await RunAsync(async token =>
        {
            try
            {
                // The write itself is not canceled midway; a newer load or Cancel stops the reload after it.
                if (force)
                    await _source.ForcePlanAsync(query.QueryId, planId, CancellationToken.None);
                else
                    await _source.UnforcePlanAsync(query.QueryId, planId, CancellationToken.None);
            }
            catch (Exception error) when (error is DbException or InvalidOperationException or NotSupportedException
                or IOException or CertificateValidationException or ArgumentException)
            {
                if (!token.IsCancellationRequested)
                    ShowStatus(_language.Format(force ? "QueryStoreForcePlanFailed" : "QueryStoreUnforcePlanFailed", error.Message));
                return;
            }
            token.ThrowIfCancellationRequested();
            if (Report.Kind == QueryStoreReportKind.QueriesWithForcedPlans)
                await LoadReportAsync(token);
            else if (SelectedQuery?.QueryId == query.QueryId)
                await LoadPlanSummaryAsync(token);
        });
    }

    private async Task<bool> ConfirmAsync(bool force, long queryId, long planId)
    {
        if (ConfirmPlanForcing is { } confirm)
            return await confirm(force, queryId, planId);
        if (TopLevel.GetTopLevel(this) is not Window owner)
            return false;
        var titleKey = force ? "QueryStoreForcePlan" : "QueryStoreUnforcePlan";
        var message = new TextBlock
        {
            Text = _language.Format(force ? "QueryStoreForcePlanConfirm" : "QueryStoreUnforcePlanConfirm", planId, queryId),
            TextWrapping = TextWrapping.Wrap
        };
        var dialog = LoginDialog.CreatePicker(_language, titleKey, message, "ConnectionTrustYes",
            "ConnectionTrustNo", "QueryStoreConfirmPlanForcing", out var accept);
        AutomationProperties.SetName(dialog, _language[titleKey]);
        accept.Click += (_, _) => dialog.Close(true);
        return await dialog.ShowDialog<bool>(owner);
    }

    // P2-015 §7.2: one load at a time shows the progress overlay and can be canceled; a newer load replaces it.
    private async Task RunAsync(Func<CancellationToken, Task> load)
    {
        if (_closed)
            return;
        _loading?.Cancel();
        using var loading = new CancellationTokenSource();
        _loading = loading;
        LoadingPanel.IsVisible = true;
        Status.IsVisible = false;
        UpdateCommands();
        try
        {
            await load(loading.Token);
        }
        catch (OperationCanceledException) when (loading.IsCancellationRequested)
        {
            if (!_closed && _loading == loading)
                ShowStatus(_language["QueryStoreCanceled"]);
        }
        catch (Exception error) when (error is DbException or InvalidOperationException or NotSupportedException
            or IOException or CertificateValidationException or ArgumentException)
        {
            if (!_closed && _loading == loading)
                ShowStatus(_language.Format("QueryStoreFailed", error.Message));
        }
        finally
        {
            if (_loading == loading)
            {
                _loading = null;
                LoadingPanel.IsVisible = false;
            }
            UpdateCommands();
        }
    }

    // Shows the queries, or the wait categories of Query Wait Statistics, and selects the row at index.
    private void ShowLeftPane(int index)
    {
        // Tracked Queries and Overall Resource Consumption have no list; their selection is not the list's.
        if (!Layout.ShowsQueryList)
            return;
        _syncing = true;
        if (ShowsCategories)
        {
            Chart.Bars = WaitCategories.Select((category, i) => new QueryStoreBar(i, category.Value,
                _language.Format("QueryStoreCategoryBarName", category.Category, QueryStore.FormatValue(category.Value)),
                category.Category)).ToArray();
            Grid.ItemsSource = WaitCategories;
        }
        else
        {
            Chart.Bars = TopQueries.Select(row => new QueryStoreBar(row.QueryId, row.Value,
                _language.Format("QueryStoreBarName", row.QueryId, QueryStore.FormatValue(row.Value)))).ToArray();
            Grid.ItemsSource = TopQueries;
        }
        _syncing = false;
        if (ShowsCategories)
        {
            SelectedCategory = index >= 0 && index < WaitCategories.Count ? WaitCategories[index] : null;
            UpdateDrillButton();
        }
        else
        {
            SelectedQuery = index >= 0 && index < TopQueries.Count ? TopQueries[index] : null;
        }
        SyncQuerySelection(index);
        UpdateHeaders();
    }

    private void SyncQuerySelection(int index)
    {
        _syncing = true;
        Chart.SelectedIndex = index;
        Grid.SelectedIndex = index;
        _syncing = false;
        UpdateCommands();
    }

    private void ShowPlanSummary()
    {
        var forcedPlanId = ListedForcedPlanId;
        var planIds = QueryStore.PlanIds(PlanPoints, forcedPlanId).ToArray();
        PlanChart.Points = PlanPoints;
        PlanChart.PlanOrder = planIds;
        _syncing = true;
        PlanList.ItemsSource = planIds.Select(id => new QueryStorePlanItem(id,
            QueryStore.IsForced(PlanPoints, id, forcedPlanId), Array.IndexOf(planIds, id))).ToArray();
        _syncing = false;
        SyncPlanSelection();
    }

    private void SyncPlanSelection()
    {
        PlanChart.SelectedPlanId = SelectedPlanId;
        _syncing = true;
        PlanList.SelectedItem = PlanList.ItemsSource?.OfType<QueryStorePlanItem>().FirstOrDefault(item => item.PlanId == SelectedPlanId);
        _syncing = false;
        UpdateHeaders();
        UpdateCommands();
    }

    // Overall Resource Consumption: one bar per interval in each chart; the selected interval is shared (P2-015 §5 †).
    private void ShowConsumption(int index)
    {
        if (Report.Kind != QueryStoreReportKind.OverallResourceConsumption)
            return;
        var points = Consumption;
        Func<QueryStoreConsumptionPoint, double>[] values =
            [point => point.DurationMs, point => point.ExecutionCount, point => point.CpuTimeMs, point => point.LogicalReadsKb];
        _syncing = true;
        for (var chart = 0; chart < ConsumptionCharts.Count; chart++)
        {
            var value = values[chart];
            var name = _language[ConsumptionKeys[chart]];
            ConsumptionCharts[chart].Bars = points.Select((point, i) => new QueryStoreBar(i, value(point),
                _language.Format("QueryStoreConsumptionBarName", FormatIntervalStart(point.IntervalStart), name,
                    QueryStore.FormatValue(value(point))),
                point.IntervalStart.ToLocalTime().ToString("t", CultureInfo.CurrentCulture))).ToArray();
            ConsumptionCharts[chart].SelectedIndex = index;
            _consumptionHeaders[chart].Text = _language.Format("QueryStoreConsumptionHeader", name,
                QueryStore.FormatValue(points.Sum(value)));
        }
        _syncing = false;
        ConsumptionDetail.Text = index >= 0 && index < points.Count
            ? _language.Format("QueryStoreConsumptionDetail", FormatIntervalStart(points[index].IntervalStart),
                QueryStore.FormatValue(points[index].DurationMs), QueryStore.FormatValue(points[index].ExecutionCount),
                QueryStore.FormatValue(points[index].CpuTimeMs), QueryStore.FormatValue(points[index].LogicalReadsKb))
            : string.Empty;
    }

    private static string FormatIntervalStart(DateTimeOffset start) =>
        start.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);

    private Control BuildConsumptionPanes()
    {
        var charts = new Grid
        {
            Name = "QueryStoreConsumption",
            ColumnDefinitions = new ColumnDefinitions("*,*"),
            RowDefinitions = new RowDefinitions("*,*"),
            ColumnSpacing = 8,
            RowSpacing = 8,
            Margin = new Thickness(6, 0, 6, 6)
        };
        for (var i = 0; i < ConsumptionCharts.Count; i++)
        {
            var chart = ConsumptionCharts[i];
            chart.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, ConsumptionKeys[i]));
            chart.SelectedIndexChanged += (_, _) =>
            {
                if (!_syncing)
                    ShowConsumption(chart.SelectedIndex);
            };
            var header = new TextBlock { FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 4) };
            _consumptionHeaders[i] = header;
            var pane = new DockPanel();
            SetDock(header, Avalonia.Controls.Dock.Top);
            pane.Children.Add(header);
            pane.Children.Add(chart);
            Avalonia.Controls.Grid.SetRow(pane, i / 2);
            Avalonia.Controls.Grid.SetColumn(pane, i % 2);
            charts.Children.Add(pane);
        }
        var panel = new DockPanel();
        SetDock(ConsumptionDetail, Avalonia.Controls.Dock.Bottom);
        panel.Children.Add(ConsumptionDetail);
        panel.Children.Add(charts);
        return panel;
    }

    private void UpdateHeaders()
    {
        var metric = _language[Options.Metric.LabelKey];
        var statistic = _language[QueryStore.StatisticLabelKey(Options.Statistic)];
        _topHeader.Text = Report.Kind switch
        {
            QueryStoreReportKind.QueryWaitStatistics when Options.WaitCategory is { } category =>
                _language.Format("QueryStoreWaitQueriesHeader", Options.TopCount, category, statistic),
            QueryStoreReportKind.QueryWaitStatistics => _language.Format("QueryStoreWaitCategoriesHeader", statistic),
            QueryStoreReportKind.QueriesWithForcedPlans => _language["QueryStoreForcedPlansHeader"],
            QueryStoreReportKind.QueriesWithHighVariation =>
                _language.Format("QueryStoreHighVariationHeader", Options.TopCount, metric, statistic),
            QueryStoreReportKind.RegressedQueries => _language.Format("QueryStoreRegressedHeader", Options.TopCount, metric, statistic),
            _ => _language.Format("QueryStoreTopHeader", Options.TopCount, metric, statistic)
        };
        _planSummaryHeader.Text = SelectedQuery is { } query
            ? _language.Format("QueryStorePlanSummaryHeader", query.QueryId)
            : _language["QueryStorePlanSummaryEmpty"];
        _planHeader.Text = SelectedPlanId is { } planId
            ? _language.Format(QueryStore.IsForced(PlanPoints, planId, ListedForcedPlanId) ? "QueryStorePlanHeaderForced" : "QueryStorePlanHeader", planId)
            : _language["QueryStorePlanNone"];
    }

    private void UpdateDrillButton()
    {
        var key = ShowsCategories ? "QueryStoreViewCategoryQueries" : "QueryStoreBackToCategories";
        DrillButton.Bind(ContentControl.ContentProperty, LocExtension.Bind(_language, key));
        DrillButton.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, key));
        DrillButton.IsEnabled = !ShowsCategories || SelectedCategory != null;
    }

    private void UpdateViewMode()
    {
        // Queries With Forced Plans lists its queries in the grid only (P2-015 §5 †).
        var grid = Layout.ShowsViewToggle ? ViewToggle.IsChecked == true : Report.Kind == QueryStoreReportKind.QueriesWithForcedPlans;
        Chart.IsVisible = !grid;
        Grid.IsVisible = grid;
        _gridHeaderHost.IsVisible = grid;
        // The button names the view it switches to (P2-015 §5 Grid/chart toggle).
        var key = grid ? "QueryStoreShowChart" : "QueryStoreShowGrid";
        ViewToggle.Bind(ContentControl.ContentProperty, LocExtension.Bind(_language, key));
        ViewToggle.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, key));
    }

    private void UpdateCommands()
    {
        var forcedPlanId = ListedForcedPlanId;
        ViewQueryTextButton.IsEnabled = SelectedQuery != null;
        ForcePlanButton.IsEnabled = !IsLoading && !_closed && SelectedQuery != null && QueryStore.CanForcePlan(PlanPoints, SelectedPlanId, forcedPlanId);
        UnforcePlanButton.IsEnabled = !IsLoading && !_closed && SelectedQuery != null && QueryStore.CanUnforcePlan(PlanPoints, SelectedPlanId, forcedPlanId);
        CancelButton.IsEnabled = IsLoading;
        CommandsChanged?.Invoke();
    }

    private void ShowStatus(string text)
    {
        Status.Text = text;
        Status.IsVisible = true;
    }

    private Flyout BuildConfigureFlyout()
    {
        // Regressed Queries compares a Recent interval with the History interval before it (P2-015 §5 †).
        var compares = Options.ComparesHistory;
        var intervalKey = compares ? "QueryStoreConfigureRecent" : "QueryStoreConfigureInterval";
        IntervalBox = new ComboBox { Name = "QueryStoreInterval", MinWidth = 160 };
        foreach (var interval in compares ? QueryStore.RecentIntervals : QueryStore.Intervals)
            IntervalBox.Items.Add(LocalizedItem(interval.LabelKey, interval));
        IntervalBox.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, intervalKey));
        if (compares)
        {
            HistoryIntervalBox = new ComboBox { Name = "QueryStoreHistoryInterval", MinWidth = 160 };
            HistoryIntervalBox.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, "QueryStoreConfigureHistory"));
            IntervalBox.SelectionChanged += (_, _) =>
            {
                if (IntervalBox.SelectedItem is ComboBoxItem { Tag: QueryStoreInterval recent })
                    FillHistoryIntervals(recent, HistoryIntervalBox.SelectedItem is ComboBoxItem { Tag: QueryStoreInterval kept } ? kept : Options.HistoryInterval);
            };
        }
        TopCountBox = new NumericUpDown
        {
            Name = "QueryStoreTopCount",
            Minimum = 1,
            Maximum = QueryStore.MaxTopCount,
            Increment = 1,
            FormatString = "0",
            MinWidth = 120
        };
        TopCountBox.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, "QueryStoreConfigureTop"));
        MinPlanCountBox = new NumericUpDown
        {
            Name = "QueryStoreMinPlanCount",
            Minimum = 1,
            Maximum = 100,
            Increment = 1,
            FormatString = "0",
            MinWidth = 120
        };
        MinPlanCountBox.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, "QueryStoreConfigureMinPlans"));
        var flyout = new Flyout { Placement = PlacementMode.BottomEdgeAlignedLeft };
        ApplyConfigureButton = ToolbarButton("QueryStoreConfigureApply", "QueryStoreConfigureApply", () =>
        {
            ApplyConfiguration();
            flyout.Hide();
        });
        var form = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*"),
            RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto,Auto"),
            RowSpacing = 6,
            ColumnSpacing = 8
        };
        var row = 0;
        AddRow(form, row++, intervalKey, IntervalBox);
        if (HistoryIntervalBox != null)
            AddRow(form, row++, "QueryStoreConfigureHistory", HistoryIntervalBox);
        // Reports that list every forced plan, track one query or total all queries have no Top n (P2-015 §5 †).
        if (Layout.ConfiguresTopCount)
        {
            AddRow(form, row++, "QueryStoreConfigureTop", TopCountBox);
            AddRow(form, row++, "QueryStoreConfigureMinPlans", MinPlanCountBox);
        }
        ApplyConfigureButton.HorizontalAlignment = HorizontalAlignment.Right;
        Avalonia.Controls.Grid.SetRow(ApplyConfigureButton, row);
        Avalonia.Controls.Grid.SetColumn(ApplyConfigureButton, 1);
        form.Children.Add(ApplyConfigureButton);
        flyout.Content = form;
        flyout.Opening += (_, _) => LoadConfiguration();
        LoadConfiguration();
        return flyout;

        void AddRow(Grid grid, int row, string key, Control input)
        {
            var label = Label(key);
            Avalonia.Controls.Grid.SetRow(label, row);
            Avalonia.Controls.Grid.SetRow(input, row);
            Avalonia.Controls.Grid.SetColumn(input, 1);
            grid.Children.Add(label);
            grid.Children.Add(input);
        }
    }

    internal void LoadConfiguration()
    {
        IntervalBox!.SelectedItem = IntervalBox.Items.OfType<ComboBoxItem>().FirstOrDefault(item => Equals(item.Tag, Options.Interval));
        if (HistoryIntervalBox != null)
            FillHistoryIntervals(Options.Interval, Options.HistoryInterval);
        TopCountBox!.Value = Options.TopCount;
        MinPlanCountBox!.Value = Options.MinPlanCount;
    }

    /// <summary>P2-015 §5 Configure: applies the time interval, Top n and minimum plan count, then reloads.</summary>
    internal void ApplyConfiguration()
    {
        var interval = IntervalBox!.SelectedItem is ComboBoxItem { Tag: QueryStoreInterval selected } ? selected : Options.Interval;
        var top = Layout.ConfiguresTopCount ? (int)Math.Clamp(TopCountBox!.Value ?? Options.TopCount, 1, QueryStore.MaxTopCount) : Options.TopCount;
        var minPlans = Layout.ConfiguresTopCount ? (int)Math.Max(1, MinPlanCountBox!.Value ?? Options.MinPlanCount) : Options.MinPlanCount;
        Options = Options with { Interval = interval, TopCount = top, MinPlanCount = minPlans };
        if (Options.ComparesHistory)
        {
            var history = HistoryIntervalBox?.SelectedItem is ComboBoxItem { Tag: QueryStoreInterval chosen } ? chosen : Options.HistoryInterval;
            Options = Options with { HistoryInterval = QueryStore.CoerceHistory(interval, history) };
        }
        UpdateHeaders();
        _ = RefreshAsync();
    }

    // The History choices are the presets longer than the Recent interval; the kept choice stays when still valid.
    private void FillHistoryIntervals(QueryStoreInterval recent, QueryStoreInterval? keep)
    {
        var box = HistoryIntervalBox!;
        var selected = QueryStore.CoerceHistory(recent, keep);
        box.Items.Clear();
        foreach (var interval in QueryStore.HistoryIntervalsFor(recent))
            box.Items.Add(LocalizedItem(interval.LabelKey, interval));
        box.SelectedItem = box.Items.OfType<ComboBoxItem>().FirstOrDefault(item => Equals(item.Tag, selected));
    }

    // The grid columns of the current left pane (P2-015 §5 Grid/chart toggle †).
    private string[] GridColumnKeys() => Report.Kind switch
    {
        QueryStoreReportKind.QueryWaitStatistics when ShowsCategories => ["QueryStoreGridWaitCategory", "QueryStoreGridValue"],
        QueryStoreReportKind.QueriesWithForcedPlans =>
        [
            "QueryStoreGridQueryId", "QueryStoreGridObject", "QueryStoreGridForcedPlan", "QueryStoreGridPlans",
            "QueryStoreGridForceFailures", "QueryStoreGridLastForceFailure"
        ],
        QueryStoreReportKind.RegressedQueries =>
        [
            "QueryStoreGridQueryId", "QueryStoreGridObject", "QueryStoreGridRegression", "QueryStoreGridRecent",
            "QueryStoreGridHistory", "QueryStoreGridExecutions", "QueryStoreGridPlans"
        ],
        _ => ["QueryStoreGridQueryId", "QueryStoreGridObject", "QueryStoreGridValue", "QueryStoreGridExecutions", "QueryStoreGridPlans"]
    };

    private void RebuildGridHeader()
    {
        var header = GridColumns();
        var keys = GridColumnKeys();
        for (var i = 0; i < keys.Length; i++)
        {
            var cell = new TextBlock { FontWeight = FontWeight.SemiBold, Margin = new Thickness(4, 2) };
            cell.Bind(TextBlock.TextProperty, LocExtension.Bind(_language, keys[i]));
            Avalonia.Controls.Grid.SetColumn(cell, i);
            header.Children.Add(cell);
        }
        _gridHeaderHost.Content = header;
    }

    private Control GridRow(QueryStoreTopQuery row)
    {
        var grid = GridColumns();
        string[] values;
        string name;
        if (Report.Kind == QueryStoreReportKind.QueriesWithForcedPlans)
        {
            values =
            [
                row.QueryId.ToString(CultureInfo.CurrentCulture),
                row.ObjectName ?? string.Empty,
                row.ForcedPlanId?.ToString(CultureInfo.CurrentCulture) ?? string.Empty,
                row.PlanCount.ToString(CultureInfo.CurrentCulture),
                row.ForceFailureCount.ToString("#,0", CultureInfo.CurrentCulture),
                row.LastForceFailure ?? string.Empty
            ];
            name = _language.Format("QueryStoreForcedRowName", row.QueryId, values[2]);
        }
        else
        {
            var compared = Options.ComparesHistory
                ? new[] { QueryStore.FormatValue(row.RecentValue ?? 0), QueryStore.FormatValue(row.HistoryValue ?? 0) }
                : [];
            values =
            [
                row.QueryId.ToString(CultureInfo.CurrentCulture),
                row.ObjectName ?? string.Empty,
                QueryStore.FormatValue(row.Value),
                .. compared,
                row.ExecutionCount.ToString("#,0", CultureInfo.CurrentCulture),
                row.PlanCount.ToString(CultureInfo.CurrentCulture)
            ];
            name = _language.Format("QueryStoreBarName", row.QueryId, values[2]);
        }
        AddCells(grid, values);
        AutomationProperties.SetName(grid, name);
        return grid;
    }

    private Control CategoryRow(QueryStoreWaitCategory category)
    {
        var grid = GridColumns();
        var value = QueryStore.FormatValue(category.Value);
        AddCells(grid, [category.Category, value]);
        AutomationProperties.SetName(grid, _language.Format("QueryStoreCategoryBarName", category.Category, value));
        return grid;
    }

    private static void AddCells(Grid grid, string[] values)
    {
        for (var i = 0; i < values.Length; i++)
        {
            var cell = new TextBlock { Text = values[i], Margin = new Thickness(4, 0), TextTrimming = TextTrimming.CharacterEllipsis };
            Avalonia.Controls.Grid.SetColumn(cell, i);
            grid.Children.Add(cell);
        }
    }

    private Grid GridColumns() => new()
    {
        ColumnDefinitions = new ColumnDefinitions(Report.Kind switch
        {
            QueryStoreReportKind.QueryWaitStatistics when ShowsCategories => "2*,*",
            QueryStoreReportKind.QueriesWithForcedPlans => "80,2*,90,60,70,2*",
            QueryStoreReportKind.RegressedQueries => "80,2*,*,*,*,90,60",
            _ => "80,2*,*,90,60"
        })
    };

    private Control PlanListRow(QueryStorePlanItem item)
    {
        var text = new TextBlock
        {
            Text = _language.Format(item.IsForced ? "QueryStorePlanItemForced" : "QueryStorePlanItem", item.PlanId),
            VerticalAlignment = VerticalAlignment.Center
        };
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Children =
            {
                new Border
                {
                    Width = 10, Height = 10, VerticalAlignment = VerticalAlignment.Center,
                    Background = QueryStorePlanSummaryChart.PlanBrush(item.ColorIndex)
                },
                text
            }
        };
        AutomationProperties.SetName(row, text.Text);
        return row;
    }

    private ComboBoxItem LocalizedItem(string key, object tag)
    {
        var item = new ComboBoxItem { Tag = tag };
        item.Bind(ContentControl.ContentProperty, LocExtension.Bind(_language, key));
        item.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, key));
        return item;
    }

    private TextBlock Label(string key)
    {
        var label = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        label.Bind(TextBlock.TextProperty, LocExtension.Bind(_language, key));
        return label;
    }

    private Button ToolbarButton(string name, string key, Action click)
    {
        var button = new Button { Name = name, Padding = new Thickness(8, 2) };
        button.Bind(ContentControl.ContentProperty, LocExtension.Bind(_language, key));
        button.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, key));
        button.Click += (_, _) => click();
        return button;
    }

    private static int IndexOf<T>(IReadOnlyList<T> items, T item)
    {
        for (var i = 0; i < items.Count; i++)
        {
            if (EqualityComparer<T>.Default.Equals(items[i], item))
                return i;
        }
        return -1;
    }

    private static int IndexOfQuery(IReadOnlyList<QueryStoreTopQuery> rows, long queryId)
    {
        for (var i = 0; i < rows.Count; i++)
        {
            if (rows[i].QueryId == queryId)
                return i;
        }
        return -1;
    }
}

/// <summary>Brushes the Query Store charts draw with besides their data colors.</summary>
internal static class QueryStoreChartBrushes
{
    /// <summary>Fully transparent fill that makes the whole chart area hit-testable.</summary>
    internal static IBrush HitTest { get; } = new ImmutableSolidColorBrush(0u);

    /// <summary>The theme's text brush, used for axes and labels when no foreground is inherited.</summary>
    internal static IBrush? Text(Control control) =>
        control.TryFindResource("TextBrush", control.ActualThemeVariant, out var resource) ? resource as IBrush : null;
}

/// <summary>One plan row under the plan summary chart; the swatch matches the plan's chart color.</summary>
internal sealed record QueryStorePlanItem(long PlanId, bool IsForced, int ColorIndex);

/// <summary>One bar of a Query Store bar chart; <see cref="Label"/> replaces the query id under the bar (wait
/// categories, interval times).</summary>
internal sealed record QueryStoreBar(long QueryId, double Value, string AccessibleName, string? Label = null);

/// <summary>Draws the top consumers as vertical bars labeled with their query id; click or Left/Right selects a bar,
/// double-click or Enter activates it (P2-015 §4).</summary>
internal sealed class QueryStoreBarChart : Control
{
    public static readonly StyledProperty<IBrush?> ForegroundProperty =
        TextElement.ForegroundProperty.AddOwner<QueryStoreBarChart>();

    private const double AxisHeight = 18;
    private IReadOnlyList<QueryStoreBar> _bars = [];
    private int _selectedIndex = -1;

    static QueryStoreBarChart() => AffectsRender<QueryStoreBarChart>(ForegroundProperty);

    public IBrush? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    public IReadOnlyList<QueryStoreBar> Bars
    {
        get => _bars;
        set
        {
            _bars = value;
            InvalidateVisual();
        }
    }

    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            if (_selectedIndex == value)
                return;
            _selectedIndex = value;
            InvalidateVisual();
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public event EventHandler? SelectedIndexChanged;

    /// <summary>Raised on a double-click or Enter on the selected bar.</summary>
    public event EventHandler? Activated;

    internal static IBrush BarBrush { get; } = new SolidColorBrush(Color.Parse(ReportPage.SliceColors[0]));
    internal static IBrush SelectedBarBrush { get; } = new SolidColorBrush(Color.Parse(ReportPage.SliceColors[1]));

    /// <summary>Returns the bar under <paramref name="x"/>, or -1.</summary>
    internal int HitTestBar(double x)
    {
        if (_bars.Count == 0 || Bounds.Width <= 0)
            return -1;
        var index = (int)(x / (Bounds.Width / _bars.Count));
        return index >= 0 && index < _bars.Count ? index : -1;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var index = HitTestBar(e.GetPosition(this).X);
        if (index >= 0)
        {
            SelectedIndex = index;
            if (e.ClickCount == 2)
                Activated?.Invoke(this, EventArgs.Empty);
        }
        Focus();
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_bars.Count == 0)
            return;
        if (e.Key == Key.Enter && _selectedIndex >= 0)
        {
            Activated?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
            return;
        }
        var next = e.Key switch
        {
            Key.Left => Math.Max(0, _selectedIndex - 1),
            Key.Right => Math.Min(_bars.Count - 1, _selectedIndex + 1),
            Key.Home => 0,
            Key.End => _bars.Count - 1,
            _ => -1
        };
        if (next >= 0)
        {
            SelectedIndex = next;
            e.Handled = true;
        }
    }

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(QueryStoreChartBrushes.HitTest, new Rect(Bounds.Size));
        if (_bars.Count == 0 || Bounds.Width <= 0 || Bounds.Height <= AxisHeight)
            return;
        var max = Math.Max(_bars.Max(bar => bar.Value), double.Epsilon);
        var slot = Bounds.Width / _bars.Count;
        var plotHeight = Bounds.Height - AxisHeight;
        var foreground = Foreground ?? QueryStoreChartBrushes.Text(this);
        var axis = new Pen(foreground, 1);
        context.DrawLine(axis, new Point(0, plotHeight + 0.5), new Point(Bounds.Width, plotHeight + 0.5));
        for (var i = 0; i < _bars.Count; i++)
        {
            var height = Math.Max(1, _bars[i].Value / max * (plotHeight - 4));
            var width = Math.Max(1, slot * 0.7);
            var rect = new Rect(i * slot + (slot - width) / 2, plotHeight - height, width, height);
            context.FillRectangle(i == _selectedIndex ? SelectedBarBrush : BarBrush, rect);
            var label = new FormattedText(_bars[i].Label ?? _bars[i].QueryId.ToString(CultureInfo.CurrentCulture), CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight, Typeface.Default, 10, foreground);
            if (label.Width <= slot)
                context.DrawText(label, new Point(i * slot + (slot - label.Width) / 2, plotHeight + 2));
        }
    }
}

/// <summary>Plots each plan's statistic per interval over time, one color per plan; a forced plan's points are drawn
/// with a ring. Clicking a point selects its plan (P2-015 §4).</summary>
internal sealed class QueryStorePlanSummaryChart : Control
{
    public static readonly StyledProperty<IBrush?> ForegroundProperty =
        TextElement.ForegroundProperty.AddOwner<QueryStorePlanSummaryChart>();

    private const double ChartMargin = 14;
    private const double PointRadius = 4;
    private IReadOnlyList<QueryStorePlanPoint> _points = [];
    private IReadOnlyList<long> _planOrder = [];
    private long? _selectedPlanId;

    static QueryStorePlanSummaryChart() => AffectsRender<QueryStorePlanSummaryChart>(ForegroundProperty);

    public IBrush? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    public IReadOnlyList<QueryStorePlanPoint> Points
    {
        get => _points;
        set
        {
            _points = value;
            InvalidateVisual();
        }
    }

    /// <summary>Plan ids in color order.</summary>
    public IReadOnlyList<long> PlanOrder
    {
        get => _planOrder;
        set
        {
            _planOrder = value;
            InvalidateVisual();
        }
    }

    public long? SelectedPlanId
    {
        get => _selectedPlanId;
        set
        {
            _selectedPlanId = value;
            InvalidateVisual();
        }
    }

    public event EventHandler<long>? PlanClicked;

    internal static IBrush PlanBrush(int index) =>
        new SolidColorBrush(Color.Parse(ReportPage.SliceColors[Math.Max(0, index) % ReportPage.SliceColors.Count]));

    /// <summary>Returns the screen position of every point, in <see cref="Points"/> order.</summary>
    internal IReadOnlyList<Point> Layout()
    {
        if (_points.Count == 0)
            return [];
        var start = _points.Min(point => point.IntervalStart);
        var span = (_points.Max(point => point.IntervalStart) - start).TotalSeconds;
        var max = Math.Max(_points.Max(point => point.Value), double.Epsilon);
        var width = Math.Max(Bounds.Width - 2 * ChartMargin, 1);
        var height = Math.Max(Bounds.Height - 2 * ChartMargin, 1);
        // Points of a single interval are centered; otherwise time runs left to right.
        return _points.Select(point => new Point(
            ChartMargin + (span <= 0 ? width / 2 : (point.IntervalStart - start).TotalSeconds / span * width),
            ChartMargin + height - point.Value / max * height)).ToArray();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var position = e.GetPosition(this);
        var layout = Layout();
        var best = -1;
        var bestDistance = double.MaxValue;
        for (var i = 0; i < layout.Count; i++)
        {
            var distance = Point.Distance(layout[i], position);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = i;
            }
        }
        if (best >= 0 && bestDistance <= 12)
            PlanClicked?.Invoke(this, _points[best].PlanId);
        Focus();
        e.Handled = true;
    }

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(QueryStoreChartBrushes.HitTest, new Rect(Bounds.Size));
        var foreground = Foreground ?? QueryStoreChartBrushes.Text(this);
        var axis = new Pen(foreground, 1);
        context.DrawLine(axis, new Point(ChartMargin, Bounds.Height - ChartMargin + 0.5), new Point(Bounds.Width - ChartMargin, Bounds.Height - ChartMargin + 0.5));
        var layout = Layout();
        for (var i = 0; i < layout.Count; i++)
        {
            var point = _points[i];
            var colorIndex = IndexOfPlan(point.PlanId);
            var radius = point.PlanId == _selectedPlanId ? PointRadius + 2 : PointRadius;
            context.DrawEllipse(PlanBrush(colorIndex), point.IsForced ? new Pen(foreground, 1.5) : null, layout[i], radius, radius);
        }
    }

    private int IndexOfPlan(long planId)
    {
        for (var i = 0; i < _planOrder.Count; i++)
        {
            if (_planOrder[i] == planId)
                return i;
        }
        return 0;
    }
}
