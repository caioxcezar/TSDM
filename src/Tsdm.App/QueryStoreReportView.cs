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

/// <summary>Top Resource Consuming Queries and Regressed Queries document: Metric / Statistic toolbar, the top
/// consumers (or regressions) as a bar chart or grid, the plan summary of the selected query with Force Plan /
/// Unforce Plan, and the selected plan in the graphical plan viewer (P2-015 §4, §5, §7).</summary>
internal sealed class QueryStoreReportView : DockPanel
{
    private readonly Localizer _language;
    private readonly IQueryStoreReportSource _source;
    private readonly TextBlock _topHeader = new() { Name = "QueryStoreTopHeader", FontWeight = FontWeight.SemiBold, Margin = new Thickness(6, 4) };
    private readonly TextBlock _planSummaryHeader = new() { Name = "QueryStorePlanSummaryHeader", FontWeight = FontWeight.SemiBold, Margin = new Thickness(6, 4) };
    private readonly TextBlock _planHeader = new() { Name = "QueryStorePlanHeader", FontWeight = FontWeight.SemiBold, Margin = new Thickness(6, 4) };
    private CancellationTokenSource? _loading;
    private bool _syncing;
    private bool _closed;

    public QueryStoreReportView(Localizer language, ObjectExplorerNode serverRoot, string server, string database,
        QueryStoreReportDefinition report, IQueryStoreReportSource source)
    {
        _language = language;
        _source = source;
        ServerRoot = serverRoot;
        Server = server;
        Database = database;
        Report = report;
        Options = QueryStoreReportOptions.For(report.Kind);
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
        foreach (var statistic in QueryStore.Statistics)
            StatisticBox.Items.Add(LocalizedItem(QueryStore.StatisticLabelKey(statistic), statistic));
        StatisticBox.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "QueryStoreStatisticName"));
        MetricBox.SelectionChanged += (_, _) => OnMetricChanged();
        StatisticBox.SelectionChanged += (_, _) => OnStatisticChanged();

        RefreshButton = ToolbarButton("QueryStoreRefresh", "QueryStoreRefresh", () => _ = RefreshAsync());
        ViewToggle = new ToggleButton { Name = "QueryStoreViewToggle", Padding = new Thickness(8, 2) };
        ViewToggle.IsCheckedChanged += (_, _) => UpdateViewMode();
        ViewQueryTextButton = ToolbarButton("QueryStoreViewQueryText", "QueryStoreViewQueryText", () => _ = ViewQueryTextAsync());
        ConfigureButton = ToolbarButton("QueryStoreConfigure", "QueryStoreConfigure", () => { });
        ConfigureButton.Flyout = BuildConfigureFlyout();

        var toolbar = new StackPanel
        {
            Name = "QueryStoreToolbar",
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Margin = new Thickness(6, 4),
            Children =
            {
                Label("QueryStoreMetricLabel"), MetricBox, Label("QueryStoreStatisticLabel"), StatisticBox,
                RefreshButton, ViewToggle, ViewQueryTextButton, ConfigureButton
            }
        };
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
        Chart.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "QueryStoreChartName"));
        Chart.SelectedIndexChanged += (_, _) => SelectQuery(Chart.SelectedIndex);
        Grid = new ListBox
        {
            Name = "QueryStoreGrid",
            SelectionMode = SelectionMode.Single,
            IsVisible = false,
            ItemTemplate = new FuncDataTemplate<QueryStoreTopQuery>((row, _) => row == null ? null : GridRow(row))
        };
        Grid.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "QueryStoreGridName"));
        Grid.SelectionChanged += (_, _) => SelectQuery(Grid.SelectedIndex);
        var gridHeader = GridHeader();
        gridHeader.IsVisible = false;
        GridHeaderRow = gridHeader;
        var left = new DockPanel();
        SetDock(_topHeader, Avalonia.Controls.Dock.Top);
        SetDock(gridHeader, Avalonia.Controls.Dock.Top);
        left.Children.Add(_topHeader);
        left.Children.Add(gridHeader);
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
        var bottom = new DockPanel();
        SetDock(_planHeader, Avalonia.Controls.Dock.Top);
        bottom.Children.Add(_planHeader);
        bottom.Children.Add(PlanView);

        var top = new Grid { ColumnDefinitions = new ColumnDefinitions("*,4,*") };
        Avalonia.Controls.Grid.SetColumn(right, 2);
        var verticalSplitter = new GridSplitter { ResizeDirection = GridResizeDirection.Columns };
        Avalonia.Controls.Grid.SetColumn(verticalSplitter, 1);
        top.Children.Add(left);
        top.Children.Add(verticalSplitter);
        top.Children.Add(right);
        var panes = new Grid { RowDefinitions = new RowDefinitions("*,4,*") };
        var horizontalSplitter = new GridSplitter { ResizeDirection = GridResizeDirection.Rows };
        Avalonia.Controls.Grid.SetRow(horizontalSplitter, 1);
        Avalonia.Controls.Grid.SetRow(bottom, 2);
        panes.Children.Add(top);
        panes.Children.Add(horizontalSplitter);
        panes.Children.Add(bottom);
        Children.Add(panes);

        _syncing = true;
        MetricBox.SelectedIndex = IndexOf(QueryStore.Metrics, Options.Metric);
        StatisticBox.SelectedIndex = IndexOf(QueryStore.Statistics, Options.Statistic);
        _syncing = false;
        UpdateViewMode();
        UpdateHeaders();
        UpdateCommands();
    }

    internal ObjectExplorerNode ServerRoot { get; }
    internal string Server { get; }
    internal string Database { get; }
    internal QueryStoreReportDefinition Report { get; }
    public CommandScope Commands { get; }
    internal QueryStoreReportOptions Options { get; private set; }
    internal IReadOnlyList<QueryStoreTopQuery> TopQueries { get; private set; } = [];
    internal QueryStoreTopQuery? SelectedQuery { get; private set; }
    internal IReadOnlyList<QueryStorePlanPoint> PlanPoints { get; private set; } = [];
    internal long? SelectedPlanId { get; private set; }
    internal bool IsLoading => _loading != null;
    internal ComboBox MetricBox { get; }
    internal ComboBox StatisticBox { get; }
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
    internal QueryStorePlanSummaryChart PlanChart { get; }
    internal ListBox PlanList { get; }
    internal ExecutionPlanView PlanView { get; }
    internal Button ForcePlanButton { get; }
    internal Button UnforcePlanButton { get; }
    internal ComboBox? IntervalBox { get; private set; }
    internal ComboBox? HistoryIntervalBox { get; private set; }
    internal NumericUpDown? TopCountBox { get; private set; }
    internal NumericUpDown? MinPlanCountBox { get; private set; }
    internal Button? ApplyConfigureButton { get; private set; }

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

    /// <summary>Reloads the chart, then the plan summary and plan of the selected query (P2-015 §5 Refresh).</summary>
    public Task RefreshAsync() => RunAsync(async token =>
    {
        var previous = SelectedQuery?.QueryId;
        var rows = await _source.LoadTopQueriesAsync(Options, token);
        token.ThrowIfCancellationRequested();
        TopQueries = rows;
        var index = previous is { } id ? IndexOfQuery(rows, id) : -1;
        if (index < 0 && rows.Count > 0)
            index = 0;
        ShowTopQueries(index);
        if (rows.Count == 0)
            ShowStatus(_language["QueryStoreNoData"]);
        await LoadPlanSummaryAsync(token);
    });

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
        var index = Chart.SelectedIndex;
        ShowTopQueries(index);
        ShowPlanSummary();
        TitleChanged?.Invoke();
    }

    private void OnMetricChanged()
    {
        if (_syncing || MetricBox.SelectedItem is not ComboBoxItem { Tag: QueryStoreMetric metric } || metric == Options.Metric)
            return;
        Options = Options.WithMetric(metric);
        _syncing = true;
        StatisticBox.SelectedIndex = IndexOf(QueryStore.Statistics, Options.Statistic);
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
        if (_syncing || index < 0 || index >= TopQueries.Count || TopQueries[index] == SelectedQuery)
            return;
        SelectedQuery = TopQueries[index];
        SyncQuerySelection(index);
        _ = RunAsync(LoadPlanSummaryAsync);
    }

    private void SelectPlan(long planId)
    {
        if (SelectedPlanId == planId || PlanPoints.All(point => point.PlanId != planId))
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
        // Keep the selected plan across reloads; otherwise show the most recently used plan.
        SelectedPlanId = previousPlan is { } kept && points.Any(point => point.PlanId == kept) ? kept
            : points.Count > 0 ? points[^1].PlanId : null;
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
    // so the forced state shown is the one Query Store reports. A failed write shows the server error (§7.3).
    private async Task ChangePlanForcingAsync(bool force)
    {
        if (_closed || IsLoading || SelectedQuery is not { } query || SelectedPlanId is not { } planId ||
            !(force ? QueryStore.CanForcePlan(PlanPoints, planId) : QueryStore.CanUnforcePlan(PlanPoints, planId)))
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
            if (SelectedQuery?.QueryId == query.QueryId)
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

    private void ShowTopQueries(int index)
    {
        _syncing = true;
        Chart.Bars = TopQueries.Select(row => new QueryStoreBar(row.QueryId, row.Value,
            _language.Format("QueryStoreBarName", row.QueryId, QueryStore.FormatValue(row.Value)))).ToArray();
        Grid.ItemsSource = TopQueries;
        _syncing = false;
        SelectedQuery = index >= 0 ? TopQueries[index] : null;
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
        var planIds = PlanPoints.Select(point => point.PlanId).Distinct().Order().ToArray();
        PlanChart.Points = PlanPoints;
        PlanChart.PlanOrder = planIds;
        _syncing = true;
        PlanList.ItemsSource = planIds.Select(id => new QueryStorePlanItem(id,
            QueryStore.IsForced(PlanPoints, id), Array.IndexOf(planIds, id))).ToArray();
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

    private void UpdateHeaders()
    {
        _topHeader.Text = _language.Format(Options.ComparesHistory ? "QueryStoreRegressedHeader" : "QueryStoreTopHeader",
            Options.TopCount, _language[Options.Metric.LabelKey],
            _language[QueryStore.StatisticLabelKey(Options.Statistic)]);
        _planSummaryHeader.Text = SelectedQuery is { } query
            ? _language.Format("QueryStorePlanSummaryHeader", query.QueryId)
            : _language["QueryStorePlanSummaryEmpty"];
        _planHeader.Text = SelectedPlanId is { } planId
            ? _language.Format(QueryStore.IsForced(PlanPoints, planId) ? "QueryStorePlanHeaderForced" : "QueryStorePlanHeader", planId)
            : _language["QueryStorePlanNone"];
    }

    private void UpdateViewMode()
    {
        var grid = ViewToggle.IsChecked == true;
        Chart.IsVisible = !grid;
        Grid.IsVisible = grid;
        GridHeaderRow.IsVisible = grid;
        // The button names the view it switches to (P2-015 §5 Grid/chart toggle).
        var key = grid ? "QueryStoreShowChart" : "QueryStoreShowGrid";
        ViewToggle.Bind(ContentControl.ContentProperty, LocExtension.Bind(_language, key));
        ViewToggle.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, key));
    }

    private void UpdateCommands()
    {
        ViewQueryTextButton.IsEnabled = SelectedQuery != null;
        ForcePlanButton.IsEnabled = !IsLoading && !_closed && SelectedQuery != null && QueryStore.CanForcePlan(PlanPoints, SelectedPlanId);
        UnforcePlanButton.IsEnabled = !IsLoading && !_closed && SelectedQuery != null && QueryStore.CanUnforcePlan(PlanPoints, SelectedPlanId);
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
        AddRow(form, row++, "QueryStoreConfigureTop", TopCountBox);
        AddRow(form, row++, "QueryStoreConfigureMinPlans", MinPlanCountBox);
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
        var top = (int)Math.Clamp(TopCountBox!.Value ?? Options.TopCount, 1, QueryStore.MaxTopCount);
        var minPlans = (int)Math.Max(1, MinPlanCountBox!.Value ?? Options.MinPlanCount);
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

    private Control GridHeader()
    {
        var header = GridColumns();
        string[] keys = Options.ComparesHistory
            ?
            [
                "QueryStoreGridQueryId", "QueryStoreGridObject", "QueryStoreGridRegression", "QueryStoreGridRecent",
                "QueryStoreGridHistory", "QueryStoreGridExecutions", "QueryStoreGridPlans"
            ]
            : ["QueryStoreGridQueryId", "QueryStoreGridObject", "QueryStoreGridValue", "QueryStoreGridExecutions", "QueryStoreGridPlans"];
        for (var i = 0; i < keys.Length; i++)
        {
            var cell = new TextBlock { FontWeight = FontWeight.SemiBold, Margin = new Thickness(4, 2) };
            cell.Bind(TextBlock.TextProperty, LocExtension.Bind(_language, keys[i]));
            Avalonia.Controls.Grid.SetColumn(cell, i);
            header.Children.Add(cell);
        }
        header.Margin = new Thickness(6, 0, 6, 0);
        return header;
    }

    private Control GridRow(QueryStoreTopQuery row)
    {
        var grid = GridColumns();
        var compared = Options.ComparesHistory
            ? new[] { QueryStore.FormatValue(row.RecentValue ?? 0), QueryStore.FormatValue(row.HistoryValue ?? 0) }
            : [];
        string[] values =
        [
            row.QueryId.ToString(CultureInfo.CurrentCulture),
            row.ObjectName ?? string.Empty,
            QueryStore.FormatValue(row.Value),
            .. compared,
            row.ExecutionCount.ToString("#,0", CultureInfo.CurrentCulture),
            row.PlanCount.ToString(CultureInfo.CurrentCulture)
        ];
        for (var i = 0; i < values.Length; i++)
        {
            var cell = new TextBlock { Text = values[i], Margin = new Thickness(4, 0), TextTrimming = TextTrimming.CharacterEllipsis };
            Avalonia.Controls.Grid.SetColumn(cell, i);
            grid.Children.Add(cell);
        }
        AutomationProperties.SetName(grid, _language.Format("QueryStoreBarName", row.QueryId, values[2]));
        return grid;
    }

    private Grid GridColumns() => new()
    {
        ColumnDefinitions = new ColumnDefinitions(Options.ComparesHistory ? "80,2*,*,*,*,90,60" : "80,2*,*,90,60")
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

/// <summary>One bar of the top consumers chart.</summary>
internal sealed record QueryStoreBar(long QueryId, double Value, string AccessibleName);

/// <summary>Draws the top consumers as vertical bars labeled with their query id; click or Left/Right selects a bar
/// (P2-015 §4).</summary>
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
            SelectedIndex = index;
        Focus();
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_bars.Count == 0)
            return;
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
            var label = new FormattedText(_bars[i].QueryId.ToString(CultureInfo.CurrentCulture), CultureInfo.CurrentCulture,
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
