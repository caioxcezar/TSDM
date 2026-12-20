using System.Data.Common;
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
using Tsdm.Core;
using Tsdm.Data;

namespace Tsdm.App;

/// <summary>Activity Monitor document tab: six collapsible panes, the Overview graphs and the
/// refresh control (P2-002 §4–§7). Polling and rate math live in <see cref="ActivityMonitorPoller"/>
/// and <see cref="ActivityMonitorOverview"/>.</summary>
internal sealed class ActivityMonitorView : DockPanel
{
    private readonly Localizer _language;
    private readonly TimeProvider _time;
    private readonly Dictionary<ActivityMonitorGraph, (ActivityMonitorChart Chart, TextBlock Value)> _graphs = [];
    private readonly List<MenuItem> _intervalItems = [];
    private readonly ActivityMonitorWaitsTracker _waitsTracker = new();
    private readonly ActivityMonitorDataFileIoTracker _dataFileIoTracker = new();
    private readonly ScrollViewer _scrollViewer;
    private IActivityMonitorSession? _session;
    private int _ownSessionId;
    private bool _closed;

    public ActivityMonitorView(Localizer language, ObjectExplorerNode serverRoot, TimeProvider? time = null)
    {
        _language = language;
        _time = time ?? TimeProvider.System;
        Focusable = true;
        ServerRoot = serverRoot;
        Overview = new ActivityMonitorOverview();
        Poller = new ActivityMonitorPoller(PollAsync, _time, action => Dispatcher.UIThread.Post(action));
        Poller.StateChanged += UpdateState;
        Poller.Failed += OnPollFailed;

        PausedBanner = new Border
        {
            Name = "ActivityMonitorPausedBanner",
            IsVisible = false,
            Padding = new Thickness(8, 4),
            BorderThickness = new Thickness(0, 0, 0, 1),
            Child = new TextBlock { Text = language["ActivityMonitorPaused"], FontWeight = FontWeight.SemiBold }
        };
        PausedBanner.Bind(Border.BackgroundProperty, PausedBanner.GetResourceObservable("InfoBannerBackgroundBrush"));
        PausedBanner.Bind(Border.BorderBrushProperty, PausedBanner.GetResourceObservable("InfoBannerBorderBrush"));

        Message = new TextBlock
        {
            Name = "ActivityMonitorMessage",
            IsVisible = false,
            Margin = new Thickness(8, 6),
            TextWrapping = TextWrapping.Wrap
        };

        var panes = new StackPanel { Orientation = Orientation.Vertical };
        foreach (var pane in ActivityMonitorLayout.Panes)
        {
            var expander = new Expander
            {
                Name = "ActivityMonitorPane" + pane,
                Header = language[ActivityMonitorLayout.TitleKey(pane)],
                IsExpanded = ActivityMonitorLayout.IsExpandedOnOpen(pane),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Margin = new Thickness(4, 2)
            };
            AutomationProperties.SetName(expander, language[ActivityMonitorLayout.TitleKey(pane)]);
            Panes.Add(expander);
            panes.Children.Add(expander);
        }

        OverviewPane.Content = BuildGraphs();
        OverviewMenu = BuildOverviewMenu();
        OverviewPane.ContextMenu = OverviewMenu;
        Processes = new ActivityMonitorProcessesPane(language);
        Processes.DetailsRequested += row => _ = ShowDetailsAsync(row);
        Processes.KillRequested += row => _ = KillAsync(row);
        ProcessesPane.Content = Processes;

        ResourceWaits = new ActivityMonitorGridPane<ActivityMonitorWaitRow>(
            language,
            "ActivityMonitorResourceWaits",
            "ActivityMonitorResourceWaitRows",
            "ActivityMonitorWaitHeader",
            "ActivityMonitorPaneResourceWaits",
            new ActivityMonitorGridState<ActivityMonitorWaitRow>(
                ActivityMonitorWaits.Columns,
                ActivityMonitorWaits.DefaultSort,
                defaultSortDescending: true,
                tieBreaker: row => row.WaitCategory),
            rowKey: row => row.WaitCategory);
        ResourceWaitsPane.Content = ResourceWaits;

        DataFileIo = new ActivityMonitorGridPane<ActivityMonitorDataFileIoRow>(
            language,
            "ActivityMonitorDataFileIo",
            "ActivityMonitorDataFileIoRows",
            "ActivityMonitorIoHeader",
            "ActivityMonitorPaneDataFileIo",
            new ActivityMonitorGridState<ActivityMonitorDataFileIoRow>(
                ActivityMonitorDataFileIo.Columns,
                ActivityMonitorDataFileIo.DefaultSort,
                defaultSortDescending: false,
                tieBreaker: row => row.FileName),
            rowKey: row => (row.DatabaseId, row.FileId));
        DataFileIoPane.Content = DataFileIo;

        RecentExpensiveQueries = new ActivityMonitorExpensiveQueriesPane(
            language,
            "ActivityMonitorRecentExpensiveQueries",
            "ActivityMonitorRecentExpensiveQueryRows",
            "ActivityMonitorRecentQueryHeader",
            "ActivityMonitorPaneRecentExpensiveQueries",
            ActivityMonitorExpensiveQueries.RecentColumns,
            ActivityMonitorExpensiveQueries.DefaultRecentSort);
        RecentExpensiveQueries.EditQueryTextRequested += OnEditQueryTextRequested;
        RecentExpensiveQueries.ShowExecutionPlanRequested += row => _ = ShowExecutionPlanAsync(row);
        RecentExpensiveQueriesPane.Content = RecentExpensiveQueries;

        ActiveExpensiveQueries = new ActivityMonitorExpensiveQueriesPane(
            language,
            "ActivityMonitorActiveExpensiveQueries",
            "ActivityMonitorActiveExpensiveQueryRows",
            "ActivityMonitorActiveQueryHeader",
            "ActivityMonitorPaneActiveExpensiveQueries",
            ActivityMonitorExpensiveQueries.ActiveColumns,
            ActivityMonitorExpensiveQueries.DefaultActiveSort);
        ActiveExpensiveQueries.EditQueryTextRequested += OnEditQueryTextRequested;
        ActiveExpensiveQueries.ShowExecutionPlanRequested += row => _ = ShowExecutionPlanAsync(row);
        ActiveExpensiveQueriesPane.Content = ActiveExpensiveQueries;

        // Expanding any pane fetches it at once; collapsed panes stop their queries (P2-002 §5).
        foreach (var expander in Panes)
        {
            expander.PropertyChanged += (_, args) =>
            {
                if (args.Property != Expander.IsExpandedProperty)
                    return;
                if (!expander.IsExpanded)
                {
                    if (expander == OverviewPane)
                        Overview.ResetBaseline();
                    else if (expander == ResourceWaitsPane)
                        _waitsTracker.ResetBaseline();
                    else if (expander == DataFileIoPane)
                        _dataFileIoTracker.ResetBaseline();
                }
                else if (!Poller.IsPaused)
                {
                    _ = Poller.RefreshAsync();
                }
            };
        }
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);

        _scrollViewer = new ScrollViewer
        {
            Content = panes,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };

        SetDock(PausedBanner, Avalonia.Controls.Dock.Top);
        SetDock(Message, Avalonia.Controls.Dock.Top);
        Children.Add(PausedBanner);
        Children.Add(Message);
        Children.Add(_scrollViewer);
        UpdateState();
    }

    internal ObjectExplorerNode ServerRoot { get; }
    internal ActivityMonitorOverview Overview { get; }
    internal ActivityMonitorPoller Poller { get; }
    internal List<Expander> Panes { get; } = [];
    internal Expander OverviewPane => Panes[0];
    internal Expander ProcessesPane => Panes[1];
    internal Expander ResourceWaitsPane => Panes[2];
    internal Expander DataFileIoPane => Panes[3];
    internal Expander RecentExpensiveQueriesPane => Panes[4];
    internal Expander ActiveExpensiveQueriesPane => Panes[5];
    internal ActivityMonitorProcessesPane Processes { get; }
    internal ActivityMonitorGridPane<ActivityMonitorWaitRow> ResourceWaits { get; }
    internal ActivityMonitorGridPane<ActivityMonitorDataFileIoRow> DataFileIo { get; }
    internal ActivityMonitorExpensiveQueriesPane RecentExpensiveQueries { get; }
    internal ActivityMonitorExpensiveQueriesPane ActiveExpensiveQueries { get; }
    internal int ProcessReads { get; private set; }
    internal int ResourceWaitReads { get; private set; }
    internal int DataFileIoReads { get; private set; }
    internal int RecentExpensiveQueryReads { get; private set; }
    internal int ActiveExpensiveQueryReads { get; private set; }

    /// <summary>Raised when Edit Query Text is chosen on an expensive-query row (P2-002 §6).</summary>
    internal event Action<string, string>? EditQueryTextRequested;

    /// <summary>Raised when Show Execution Plan succeeds on an expensive-query row (P2-002 §6).</summary>
    internal event Action<ExecutionPlan>? ExecutionPlanRequested;

    /// <summary>Asks before a kill (P2-002 §6); replaceable in tests.</summary>
    internal Func<int, Task<bool>>? ConfirmKill { get; set; }

    /// <summary>Shows the Details dialog and returns true when its Kill Process button was used; replaceable in tests.</summary>
    internal Func<ActivityMonitorProcessDetailsDialog, Task<bool>>? ShowDetails { get; set; }
    internal ContextMenu OverviewMenu { get; }
    internal Border PausedBanner { get; }
    internal TextBlock Message { get; }
    internal int SampleCount { get; private set; }

    /// <summary>Raised with a line for the Output window's Activity Monitor channel (P2-002 §7.3).</summary>
    internal event Action<string>? Logged;

    internal ActivityMonitorChart Chart(ActivityMonitorGraph graph) => _graphs[graph].Chart;
    internal TextBlock ValueText(ActivityMonitorGraph graph) => _graphs[graph].Value;

    /// <summary>Takes ownership of <paramref name="session"/>, checks VIEW SERVER STATE and starts
    /// polling. A login without it gets the permission message and empty panes (P2-002 §7.1).</summary>
    internal async Task StartAsync(IActivityMonitorSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (_closed)
        {
            await session.DisposeAsync();
            return;
        }
        _session = session;
        UpdateState();
        bool permitted;
        try
        {
            permitted = await session.HasViewServerStateAsync();
        }
        catch (Exception error) when (IsConnectionError(error))
        {
            ShowError(error.Message);
            return;
        }
        if (_closed)
            return;
        if (!permitted)
        {
            ShowMessage(_language["ActivityMonitorNoViewServerState"]);
            Poller.Dispose();
            UpdateState();
            return;
        }
        try
        {
            _ownSessionId = await session.ReadOwnSessionIdAsync();
        }
        catch (Exception error) when (IsConnectionError(error))
        {
            ShowError(error.Message);
            return;
        }
        if (_closed)
            return;
        await Poller.StartAsync();
    }

    /// <summary>Shows a failure to open the monitor's connection.</summary>
    internal void ShowError(string message)
    {
        ShowMessage(_language.Format("ActivityMonitorConnectionFailed", message));
        Poller.Dispose();
        UpdateState();
    }

    /// <summary>Stops polling and closes the monitor's connection (P2-002 §7.5).</summary>
    internal async ValueTask CloseAsync()
    {
        if (_closed)
            return;
        _closed = true;
        Poller.Dispose();
        if (_session is { } session)
        {
            _session = null;
            try
            {
                await session.DisposeAsync();
            }
            catch (Exception error) when (IsConnectionError(error))
            {
            }
        }
    }

    internal void SelectInterval(TimeSpan interval)
    {
        Poller.Interval = interval;
        UpdateState();
    }

    internal void Pause() => Poller.Pause();

    internal Task ResumeAsync() => Poller.ResumeAsync();

    internal Task RefreshAsync() => Poller.RefreshAsync();

    private async Task PollAsync(CancellationToken cancellationToken)
    {
        if (_session is not { } session)
            return;
        var now = _time.GetUtcNow();
        if (OverviewPane.IsExpanded)
            await PollOverviewAsync(session, cancellationToken);
        if (ProcessesPane.IsExpanded && !cancellationToken.IsCancellationRequested)
        {
            var rows = await session.ReadProcessesAsync(cancellationToken);
            if (cancellationToken.IsCancellationRequested)
                return;
            ProcessReads++;
            Processes.SetRows(rows);
        }
        if (ResourceWaitsPane.IsExpanded && !cancellationToken.IsCancellationRequested)
        {
            var samples = await session.ReadResourceWaitsAsync(cancellationToken);
            if (cancellationToken.IsCancellationRequested)
                return;
            ResourceWaitReads++;
            ResourceWaits.SetRows(_waitsTracker.Add(now, samples));
        }
        if (DataFileIoPane.IsExpanded && !cancellationToken.IsCancellationRequested)
        {
            var samples = await session.ReadDataFileIoAsync(cancellationToken);
            if (cancellationToken.IsCancellationRequested)
                return;
            DataFileIoReads++;
            DataFileIo.SetRows(_dataFileIoTracker.Add(now, samples));
        }
        if (RecentExpensiveQueriesPane.IsExpanded && !cancellationToken.IsCancellationRequested)
        {
            var rows = await session.ReadRecentExpensiveQueriesAsync(cancellationToken);
            if (cancellationToken.IsCancellationRequested)
                return;
            RecentExpensiveQueryReads++;
            RecentExpensiveQueries.SetRows(rows);
        }
        if (ActiveExpensiveQueriesPane.IsExpanded && !cancellationToken.IsCancellationRequested)
        {
            var rows = await session.ReadActiveExpensiveQueriesAsync(cancellationToken);
            if (cancellationToken.IsCancellationRequested)
                return;
            ActiveExpensiveQueryReads++;
            ActiveExpensiveQueries.SetRows(rows);
        }
    }

    private async Task PollOverviewAsync(IActivityMonitorSession session, CancellationToken cancellationToken)
    {
        // A collapsed pane stops its queries (P2-002 §5).
        var sample = await session.ReadOverviewAsync(cancellationToken);
        if (cancellationToken.IsCancellationRequested)
            return;
        Overview.Add(_time.GetUtcNow(), sample);
        SampleCount++;
        foreach (var graph in ActivityMonitorLayout.Graphs)
        {
            var (chart, value) = _graphs[graph];
            chart.Points = [.. Overview.Series(graph)];
            value.Text = FormatValue(graph, Overview.Latest(graph));
        }
    }

    /// <summary>Details: the session's last batch, with Kill Process (P2-002 §6).</summary>
    internal async Task ShowDetailsAsync(ActivityMonitorProcess row)
    {
        if (_session is not { } session || Poller.IsDisposed)
            return;
        string batch;
        try
        {
            batch = await session.ReadLastBatchAsync(row.SessionId);
        }
        catch (Exception error) when (IsConnectionError(error))
        {
            await ShowErrorDialogAsync("ActivityMonitorProcessDetails", error.Message);
            return;
        }
        var dialog = new ActivityMonitorProcessDetailsDialog(_language, row, batch);
        var kill = ShowDetails is { } show ? await show(dialog)
            : TopLevel.GetTopLevel(this) is Window owner && await dialog.ShowDialog<bool>(owner);
        if (kill)
            await KillAsync(row);
    }

    /// <summary>Kill Process: refuses the monitor's own and system sessions, asks, runs KILL, then refreshes.
    /// Errors such as a missing ALTER ANY CONNECTION go to the error box (P2-002 §6, §7.4).</summary>
    internal async Task KillAsync(ActivityMonitorProcess row)
    {
        if (_session is not { } session || Poller.IsDisposed)
            return;
        if (ActivityMonitorProcesses.KillRefusal(row, _ownSessionId) is { } refusal)
        {
            await ShowErrorDialogAsync("ActivityMonitorKillProcess", _language.Format(refusal, row.SessionId));
            return;
        }
        if (!await (ConfirmKill ?? ConfirmKillAsync)(row.SessionId))
            return;
        try
        {
            await session.KillAsync(row.SessionId);
        }
        catch (Exception error) when (IsConnectionError(error))
        {
            await ShowErrorDialogAsync("ActivityMonitorKillProcess", error.Message);
            return;
        }
        Logged?.Invoke(_language.Format("ActivityMonitorKilled", row.SessionId));
        await Poller.RefreshAsync();
    }

    /// <summary>Shows an error box; replaceable in tests.</summary>
    internal Func<string, string, Task>? ShowErrorBox { get; set; }

    private Task ShowErrorDialogAsync(string titleKey, string message)
    {
        if (ShowErrorBox is { } show)
            return show(_language[titleKey], message);
        return TopLevel.GetTopLevel(this) is Window owner
            ? new ErrorDialog(_language[titleKey], message, []).ShowDialog(owner)
            : Task.CompletedTask;
    }

    private async Task<bool> ConfirmKillAsync(int sessionId)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner)
            return false;
        var message = new TextBlock { Text = _language.Format("ActivityMonitorKillConfirm", sessionId), TextWrapping = TextWrapping.Wrap };
        var dialog = LoginDialog.CreatePicker(_language, "ActivityMonitorKillProcess", message, "ConnectionTrustYes",
            "ConnectionTrustNo", "ConfirmKill", out var accept);
        accept.Click += (_, _) => dialog.Close(true);
        return await dialog.ShowDialog<bool>(owner);
    }

    private void OnPollFailed(Exception error)
    {
        // Connection loss pauses automatically and is logged (P2-002 §7.3).
        var text = _language.Format("ActivityMonitorPollFailed", error.Message);
        ShowMessage(text);
        Logged?.Invoke(text);
    }

    private void UpdateState()
    {
        var active = !Poller.IsDisposed && _session != null;
        PausedBanner.IsVisible = active && Poller.IsPaused;
        if (Poller.IsPaused)
        {
            Overview.ResetBaseline();
            _waitsTracker.ResetBaseline();
            _dataFileIoTracker.ResetBaseline();
        }
        foreach (var item in _intervalItems)
            item.IsChecked = item.Tag is TimeSpan interval && interval == Poller.Interval;
        if (OverviewMenu == null)
            return;
        Find("ActivityMonitorPause").IsEnabled = active && !Poller.IsPaused;
        Find("ActivityMonitorResume").IsEnabled = active && Poller.IsPaused;
        Find("ActivityMonitorRefresh").IsEnabled = active;

        MenuItem Find(string name) => OverviewMenu.Items.OfType<MenuItem>().Single(item => item.Name == name);
    }

    private void OnEditQueryTextRequested(ActivityMonitorExpensiveQuery row)
    {
        if (!string.IsNullOrWhiteSpace(row.QueryText))
            EditQueryTextRequested?.Invoke(row.QueryText, row.Database);
    }

    /// <summary>Fetches and opens the cached Showplan XML for an expensive query row (P2-002 §6).</summary>
    internal async Task ShowExecutionPlanAsync(ActivityMonitorExpensiveQuery row)
    {
        if (_session is not { } session || Poller.IsDisposed || row.PlanHandle is not { Length: > 0 } handle)
            return;
        string? xml;
        try
        {
            xml = await session.ReadQueryPlanXmlAsync(handle);
        }
        catch (Exception error) when (IsConnectionError(error))
        {
            await ShowErrorDialogAsync("ActivityMonitorShowExecutionPlan", error.Message);
            return;
        }
        if (string.IsNullOrWhiteSpace(xml))
        {
            await ShowErrorDialogAsync("ActivityMonitorShowExecutionPlan", _language["ActivityMonitorExecutionPlanUnavailable"]);
            return;
        }
        try
        {
            var plan = ExecutionPlan.Parse(xml);
            ExecutionPlanRequested?.Invoke(plan);
        }
        catch (Exception error)
        {
            await ShowErrorDialogAsync("ActivityMonitorShowExecutionPlan", error.Message);
        }
    }

    private void ShowMessage(string text)
    {
        Message.Text = text;
        Message.IsVisible = true;
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (!e.Handled && TryHandleShortcut(e))
            e.Handled = true;
    }

    /// <summary>Handles Activity Monitor shortcuts (P2-002 §8) before global shell bindings intercept
    /// keys like Ctrl+- (NavigateBackward) or Ctrl+Shift+F.</summary>
    internal bool TryHandleShortcut(KeyEventArgs e)
    {
        if (e.Key == Key.F5 && e.KeyModifiers == KeyModifiers.None && !Poller.IsDisposed)
        {
            _ = Poller.RefreshAsync();
            return true;
        }
        if (e.Key == Key.F6 && (e.KeyModifiers == KeyModifiers.None || e.KeyModifiers == KeyModifiers.Shift))
        {
            var focusedIndex = FocusedPaneIndex();
            var step = e.KeyModifiers == KeyModifiers.Shift ? -1 : 1;
            var next = focusedIndex < 0 ? 0 : (focusedIndex + step + Panes.Count) % Panes.Count;
            FocusPane(Panes[next]);
            return true;
        }
        if (e.Key is Key.OemPlus or Key.Add)
        {
            if (e.KeyModifiers == KeyModifiers.Control)
            {
                var focused = FocusedPaneIndex();
                if (focused >= 0)
                    Panes[focused].IsExpanded = true;
                return true;
            }
            if (e.KeyModifiers == KeyModifiers.None && e.Source is not TextBox)
            {
                foreach (var pane in Panes)
                    pane.IsExpanded = true;
                return true;
            }
        }
        if (e.Key is Key.OemMinus or Key.Subtract)
        {
            if (e.KeyModifiers == KeyModifiers.Control)
            {
                var focused = FocusedPaneIndex();
                if (focused >= 0)
                    Panes[focused].IsExpanded = false;
                return true;
            }
            if (e.KeyModifiers == KeyModifiers.None && e.Source is not TextBox)
            {
                foreach (var pane in Panes)
                    pane.IsExpanded = false;
                return true;
            }
        }
        if (e.KeyModifiers == (KeyModifiers.Control | KeyModifiers.Alt) && e.Key is Key.Up or Key.Down)
        {
            var delta = e.Key == Key.Down ? 48 : -48;
            var nextY = Math.Max(0, _scrollViewer.Offset.Y + delta);
            _scrollViewer.Offset = new Vector(_scrollViewer.Offset.X, nextY);
            return true;
        }
        if (e.Key == Key.F && e.KeyModifiers == (KeyModifiers.Control | KeyModifiers.Shift))
            return OpenFocusedPaneFilter();
        return false;
    }

    internal static bool FocusPane(Expander pane)
    {
        var header = pane.GetVisualDescendants().OfType<ToggleButton>().FirstOrDefault(button => button.Focusable);
        return header?.Focus() ?? pane.Focus();
    }

    private int FocusedPaneIndex()
    {
        for (var index = 0; index < Panes.Count; index++)
        {
            if (Panes[index].IsKeyboardFocusWithin)
                return index;
        }
        return -1;
    }

    private bool OpenFocusedPaneFilter()
    {
        var index = FocusedPaneIndex();
        if (index == 1 && ProcessesPane.IsExpanded)
        {
            Processes.Grid.OpenFilterMenu();
            return true;
        }
        if (index == 2 && ResourceWaitsPane.IsExpanded)
        {
            ResourceWaits.OpenFilterMenu();
            return true;
        }
        if (index == 3 && DataFileIoPane.IsExpanded)
        {
            DataFileIo.OpenFilterMenu();
            return true;
        }
        if (index == 4 && RecentExpensiveQueriesPane.IsExpanded)
        {
            RecentExpensiveQueries.Grid.OpenFilterMenu();
            return true;
        }
        if (index == 5 && ActiveExpensiveQueriesPane.IsExpanded)
        {
            ActiveExpensiveQueries.Grid.OpenFilterMenu();
            return true;
        }
        return false;
    }

    private Control BuildGraphs()
    {
        var grid = new UniformGrid { Columns = ActivityMonitorLayout.Graphs.Count, Margin = new Thickness(4) };
        foreach (var graph in ActivityMonitorLayout.Graphs)
        {
            var caption = _language[ActivityMonitorLayout.TitleKey(graph)];
            var chart = new ActivityMonitorChart
            {
                Name = "ActivityMonitorGraph" + graph,
                Height = 110,
                Window = Overview.Window,
                FixedMaximum = graph == ActivityMonitorGraph.ProcessorTime ? 100 : null,
                Margin = new Thickness(0, 4)
            };
            chart.Bind(ActivityMonitorChart.StrokeProperty, chart.GetResourceObservable("LinkCellBrush"));
            chart.Bind(ActivityMonitorChart.GridProperty, chart.GetResourceObservable("PrintGridRuleBrush"));
            AutomationProperties.SetName(chart, caption);
            var value = new TextBlock
            {
                Name = "ActivityMonitorValue" + graph,
                Text = FormatValue(graph, null),
                HorizontalAlignment = HorizontalAlignment.Right
            };
            _graphs[graph] = (chart, value);
            var header = new DockPanel();
            SetDock(value, Avalonia.Controls.Dock.Right);
            header.Children.Add(value);
            header.Children.Add(new TextBlock { Text = caption, FontWeight = FontWeight.SemiBold });
            var card = new StackPanel { Margin = new Thickness(6, 0) };
            card.Children.Add(header);
            card.Children.Add(chart);
            grid.Children.Add(card);
        }
        return grid;
    }

    private ContextMenu BuildOverviewMenu()
    {
        var intervals = new MenuItem { Name = "ActivityMonitorRefreshInterval", Header = _language["ActivityMonitorRefreshInterval"] };
        foreach (var option in ActivityMonitorLayout.RefreshIntervals)
        {
            var item = new MenuItem
            {
                Name = "ActivityMonitorInterval" + (int)option.Interval.TotalSeconds,
                Header = _language[option.LabelKey],
                ToggleType = MenuItemToggleType.Radio,
                GroupName = "ActivityMonitorRefreshInterval",
                Tag = option.Interval
            };
            item.Click += (_, _) => SelectInterval(option.Interval);
            _intervalItems.Add(item);
            intervals.Items.Add(item);
        }

        var pause = new MenuItem { Name = "ActivityMonitorPause", Header = _language["ActivityMonitorPause"] };
        pause.Click += (_, _) => Pause();
        var resume = new MenuItem { Name = "ActivityMonitorResume", Header = _language["ActivityMonitorResume"] };
        resume.Click += (_, _) => _ = ResumeAsync();
        var refresh = new MenuItem { Name = "ActivityMonitorRefresh", Header = _language["ActivityMonitorRefresh"], InputGesture = new KeyGesture(Key.F5) };
        refresh.Click += (_, _) => _ = RefreshAsync();
        return new ContextMenu { Items = { intervals, pause, resume, refresh } };
    }

    private string FormatValue(ActivityMonitorGraph graph, double? value)
    {
        if (value is not { } shown)
            return _language["ActivityMonitorNoValue"];
        return graph switch
        {
            ActivityMonitorGraph.ProcessorTime => string.Format(_language.Culture, "{0:0} %", shown),
            ActivityMonitorGraph.WaitingTasks => shown.ToString("0", _language.Culture),
            ActivityMonitorGraph.DatabaseIo => shown.ToString("0.0", _language.Culture),
            _ => shown.ToString("0", _language.Culture)
        };
    }

    private static bool IsConnectionError(Exception error) =>
        error is DbException or InvalidOperationException or IOException or ObjectDisposedException
            or CertificateValidationException;
}

/// <summary>A minimal auto-scaled line chart over a fixed time window (P2-002 §5 Graphs).</summary>
internal sealed class ActivityMonitorChart : Control
{
    public static readonly StyledProperty<IBrush?> StrokeProperty =
        AvaloniaProperty.Register<ActivityMonitorChart, IBrush?>(nameof(Stroke));

    public static readonly StyledProperty<IBrush?> GridProperty =
        AvaloniaProperty.Register<ActivityMonitorChart, IBrush?>(nameof(Grid));

    private IReadOnlyList<ActivityMonitorPoint> _points = [];

    static ActivityMonitorChart() => AffectsRender<ActivityMonitorChart>(StrokeProperty, GridProperty);

    public IBrush? Stroke
    {
        get => GetValue(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    public IBrush? Grid
    {
        get => GetValue(GridProperty);
        set => SetValue(GridProperty, value);
    }

    public TimeSpan Window { get; set; } = ActivityMonitorLayout.GraphWindow;

    /// <summary>Fixed top of the value axis (100 for percentages); null auto-scales.</summary>
    public double? FixedMaximum { get; set; }

    public IReadOnlyList<ActivityMonitorPoint> Points
    {
        get => _points;
        set
        {
            _points = value ?? [];
            InvalidateVisual();
        }
    }

    /// <summary>The value at the top of the chart for the current points.</summary>
    public double Maximum
    {
        get
        {
            if (FixedMaximum is { } fixedMaximum)
                return fixedMaximum;
            var peak = _points.Count == 0 ? 0 : _points.Max(point => point.Value);
            return peak <= 0 ? 1 : peak * 1.1;
        }
    }

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        if (bounds.Width <= 1 || bounds.Height <= 1)
            return;
        if (Grid is { } gridBrush)
        {
            var gridPen = new Pen(gridBrush, 1);
            context.DrawRectangle(null, gridPen, bounds.Deflate(0.5));
            for (var line = 1; line < 4; line++)
            {
                var y = Math.Round(bounds.Height * line / 4) + 0.5;
                context.DrawLine(gridPen, new Point(0, y), new Point(bounds.Width, y));
            }
        }
        if (_points.Count == 0 || Stroke is not { } stroke)
            return;

        var end = _points[^1].At;
        var start = end - Window;
        var maximum = Maximum;
        var geometry = new StreamGeometry();
        using (var figure = geometry.Open())
        {
            for (var index = 0; index < _points.Count; index++)
            {
                var point = _points[index];
                var x = bounds.Width * Math.Clamp((point.At - start) / Window, 0, 1);
                var y = bounds.Height - (bounds.Height - 2) * Math.Clamp(point.Value / maximum, 0, 1) - 1;
                if (index == 0)
                    figure.BeginFigure(new Point(x, y), false);
                else
                    figure.LineTo(new Point(x, y));
            }
            figure.EndFigure(false);
        }
        context.DrawGeometry(null, new Pen(stroke, 1.5), geometry);
    }
}
