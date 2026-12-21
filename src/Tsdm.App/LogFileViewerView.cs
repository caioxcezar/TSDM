using System.Data.Common;
using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>One visible Log File Viewer row: a job run (outcome), one of its steps, or a SQL Server Agent error log entry.</summary>
internal sealed record LogFileViewerRow(
    AgentJobHistoryRun? Run,
    AgentJobHistoryEntry Entry,
    bool IsRun,
    AgentErrorLogEntry? AgentLogEntry = null);

/// <summary>Log File Viewer document tab for job history and SQL Server Agent error logs (P2-013 §4, §7.7):
/// Select logs, Refresh, Filter..., the history grid with runs expandable to their steps, and the selected row details.</summary>
internal sealed class LogFileViewerView : DockPanel
{
    private readonly Localizer _language;
    private readonly string _serverName;
    private readonly Func<IReadOnlyList<string>, CancellationToken, Task<IReadOnlyList<AgentJobHistoryEntry>>> _load;
    private readonly Func<int, CancellationToken, Task<IReadOnlyList<AgentErrorLogEntry>>>? _loadAgentLog;
    private readonly StackPanel _jobs = new() { Name = "LogFileViewerJobs", Margin = new Thickness(18, 0, 0, 0) };
    private readonly StackPanel _agentLogs = new() { Name = "LogFileViewerAgentLogArchives", Margin = new Thickness(18, 0, 0, 0) };
    private readonly HashSet<long> _expanded = [];
    private IReadOnlyList<AgentJobHistoryRun> _runs = [];
    private IReadOnlyList<AgentErrorLogEntry> _agentEntries = [];
    private CancellationTokenSource? _loading;

    internal LogFileViewerView(
        Localizer language,
        ObjectExplorerNode serverRoot,
        Func<IReadOnlyList<string>, CancellationToken, Task<IReadOnlyList<AgentJobHistoryEntry>>> load,
        Func<int, CancellationToken, Task<IReadOnlyList<AgentErrorLogEntry>>>? loadAgentLog = null,
        string? serverName = null)
    {
        _language = language;
        _load = load;
        _loadAgentLog = loadAgentLog;
        _serverName = !string.IsNullOrWhiteSpace(serverName) ? serverName : serverRoot.BaseText;
        ServerRoot = serverRoot;
        Name = "LogFileViewer";

        // Select logs: Job History with one check box per job, and SQL Server Agent with one check box per error log archive.
        JobHistory = new CheckBox { Name = "LogFileViewerJobHistory", IsThreeState = true };
        JobHistory.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "JobHistoryLogGroup"));
        JobHistory.Click += (_, _) =>
        {
            var check = JobHistory.IsChecked != false;
            foreach (var box in JobBoxes)
                box.IsChecked = check;
            SyncGroup();
            _ = RefreshAsync();
        };
        AgentLogs = new CheckBox { Name = "LogFileViewerAgentLogs", IsThreeState = true, IsChecked = false };
        AgentLogs.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "AgentErrorLogLogGroup"));
        AgentLogs.Click += (_, _) =>
        {
            var check = AgentLogs.IsChecked != false;
            foreach (var box in AgentLogBoxes)
                box.IsChecked = check;
            SyncAgentLogGroup();
            _ = RefreshAsync();
        };
        var selectTitle = new TextBlock { FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 0, 0, 4) };
        selectTitle.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "JobHistorySelectLogs"));
        var select = new StackPanel { Margin = new Thickness(6), Children = { selectTitle, JobHistory, _jobs, AgentLogs, _agentLogs } };
        var left = new Border
        {
            Width = 220,
            BorderThickness = new Thickness(0, 0, 1, 0),
            Child = new ScrollViewer { Content = select }
        };
        left.Bind(Border.BorderBrushProperty, left.GetResourceObservable("PrintGridRuleBrush"));

        RefreshButton = ToolbarButton("LogFileViewerRefresh", "JobHistoryRefresh");
        RefreshButton.Click += (_, _) => _ = RefreshAsync();
        FilterButton = ToolbarButton("LogFileViewerFilter", "JobHistoryFilter");
        FilterButton.Click += (_, _) => _ = EditFilterAsync();
        StopButton = ToolbarButton("LogFileViewerStop", "JobHistoryStop");
        StopButton.IsEnabled = false;
        StopButton.Click += (_, _) => _loading?.Cancel();
        var toolbar = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Margin = new Thickness(6, 4),
            Children = { RefreshButton, FilterButton, StopButton }
        };
        Summary = new TextBlock { Name = "LogFileViewerSummary", Margin = new Thickness(6, 2) };

        var header = Columns();
        foreach (var (column, index) in AgentJobHistory.Columns.Select((column, index) => (column, index)))
        {
            var cell = Cell(language[column.TitleKey]);
            cell.FontWeight = FontWeight.SemiBold;
            if (index == 0)
                cell.Margin = new Thickness(26, 1, 4, 1);
            Grid.SetColumn(cell, index);
            header.Children.Add(cell);
        }
        List = new ListBox
        {
            Name = "LogFileViewerRows",
            SelectionMode = SelectionMode.Single,
            ItemTemplate = new FuncDataTemplate<LogFileViewerRow>((row, _) => row == null ? null : Row(row))
        };
        List.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "JobHistoryGridName"));
        List.SelectionChanged += (_, _) => Details!.Text = List.SelectedItem is LogFileViewerRow selected ? selected.Entry.Message : "";
        List.KeyDown += (_, e) =>
        {
            if (List.SelectedItem is LogFileViewerRow { IsRun: true, Run: { } run } && e.Key is Key.Add or Key.Right or Key.Subtract or Key.Left)
            {
                SetExpanded(run, e.Key is Key.Add or Key.Right);
                e.Handled = true;
            }
        };
        var table = new DockPanel();
        SetDock(header, Avalonia.Controls.Dock.Top);
        table.Children.Add(header);
        table.Children.Add(List);
        var grid = new ScrollViewer
        {
            Content = table,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled
        };

        Details = new TextBox
        {
            Name = "LogFileViewerDetails",
            IsReadOnly = true,
            TextWrapping = TextWrapping.Wrap,
            AcceptsReturn = true
        };
        Details.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "JobHistorySelectedRowDetails"));
        var detailsTitle = new TextBlock { FontWeight = FontWeight.SemiBold, Margin = new Thickness(6, 4) };
        detailsTitle.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "JobHistorySelectedRowDetails"));
        var details = new DockPanel();
        SetDock(detailsTitle, Avalonia.Controls.Dock.Top);
        details.Children.Add(detailsTitle);
        details.Children.Add(Details);

        var right = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,3*,Auto,*") };
        right.Children.Add(toolbar);
        Grid.SetRow(Summary, 1);
        right.Children.Add(Summary);
        Grid.SetRow(grid, 2);
        right.Children.Add(grid);
        var splitter = new GridSplitter { Height = 4, ResizeDirection = GridResizeDirection.Rows };
        Grid.SetRow(splitter, 3);
        right.Children.Add(splitter);
        Grid.SetRow(details, 4);
        right.Children.Add(details);

        SetDock(left, Avalonia.Controls.Dock.Left);
        Children.Add(left);
        Children.Add(right);
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.F5 && e.KeyModifiers == KeyModifiers.None)
            {
                _ = RefreshAsync();
                e.Handled = true;
            }
        };
        UpdateSummary(null);
    }

    internal ObjectExplorerNode ServerRoot { get; }
    internal CheckBox JobHistory { get; }
    internal IEnumerable<CheckBox> JobBoxes => _jobs.Children.OfType<CheckBox>();
    internal CheckBox AgentLogs { get; }
    internal IEnumerable<CheckBox> AgentLogBoxes => _agentLogs.Children.OfType<CheckBox>();
    internal Button RefreshButton { get; }
    internal Button FilterButton { get; }
    internal Button StopButton { get; }
    internal TextBlock Summary { get; }
    internal ListBox List { get; }
    internal TextBox Details { get; }
    internal AgentJobHistoryFilter Filter { get; private set; } = new();
    internal IReadOnlyList<LogFileViewerRow> Shown => List.ItemsSource as IReadOnlyList<LogFileViewerRow> ?? [];

    /// <summary>Shows Filter... and returns the chosen filter, or null on Cancel; replaceable in tests.</summary>
    internal Func<JobHistoryFilterDialog, Task<AgentJobHistoryFilter?>>? ShowFilterDialog { get; set; }

    internal IReadOnlyList<string> SelectedJobs =>
        JobBoxes.Where(box => box.IsChecked == true).Select(box => (string)box.Tag!).ToList();

    internal IReadOnlyList<int> SelectedAgentLogs =>
        AgentLogBoxes.Where(box => box.IsChecked == true).Select(box => (int)box.Tag!).ToList();

    /// <summary>Lists the server's jobs under Job History and checks <paramref name="selected"/> (all when null).</summary>
    internal void SetJobs(IReadOnlyList<string> jobs, IReadOnlyCollection<string>? selected)
    {
        var checkedNow = selected ?? jobs;
        _jobs.Children.Clear();
        foreach (var job in jobs.Order(StringComparer.OrdinalIgnoreCase))
        {
            var box = new CheckBox
            {
                Name = "LogFileViewerJob",
                Tag = job,
                Content = new TextBlock { Text = job },
                IsChecked = checkedNow.Contains(job, StringComparer.Ordinal)
            };
            AutomationProperties.SetName(box, job);
            box.IsCheckedChanged += (_, _) => SyncGroup();
            box.Click += (_, _) => _ = RefreshAsync();
            _jobs.Children.Add(box);
        }
        SyncGroup();
    }

    /// <summary>Lists the server's SQL Server Agent error log archives under SQL Server Agent and checks
    /// <paramref name="selected"/> (none when empty, all when null).</summary>
    internal void SetAgentLogs(IReadOnlyList<int> archives, IReadOnlyCollection<int>? selected)
    {
        var normalized = AgentProperties.NormalizeArchiveNumbers(archives);
        var checkedNow = selected ?? normalized;
        _agentLogs.Children.Clear();
        foreach (var archive in normalized)
        {
            var label = FormatArchiveLabel(archive);
            var box = new CheckBox
            {
                Name = "LogFileViewerAgentLogArchive",
                Tag = archive,
                Content = new TextBlock { Text = label },
                IsChecked = checkedNow.Contains(archive)
            };
            AutomationProperties.SetName(box, label);
            box.IsCheckedChanged += (_, _) => SyncAgentLogGroup();
            box.Click += (_, _) => _ = RefreshAsync();
            _agentLogs.Children.Add(box);
        }
        SyncAgentLogGroup();
    }

    /// <summary>Checks one more job (View History from another job while the viewer is open) and reloads.</summary>
    internal Task ShowJobAsync(string job)
    {
        if (JobBoxes.FirstOrDefault(box => string.Equals((string)box.Tag!, job, StringComparison.Ordinal)) is { } box)
            box.IsChecked = true;
        return RefreshAsync();
    }

    /// <summary>Checks one SQL Server Agent error log archive (View Agent Log while the viewer is open) and reloads.</summary>
    internal Task ShowAgentLogAsync(int archiveNumber)
    {
        if (AgentLogBoxes.FirstOrDefault(box => Equals(box.Tag, archiveNumber)) is { } box)
            box.IsChecked = true;
        return RefreshAsync();
    }

    /// <summary>Reloads the checked jobs' history and Agent error logs; Stop cancels the read and keeps the rows already shown.</summary>
    internal async Task RefreshAsync()
    {
        _loading?.Cancel();
        using var loading = new CancellationTokenSource();
        _loading = loading;
        StopButton.IsEnabled = true;
        RefreshButton.IsEnabled = false;
        UpdateSummary(_language["JobHistoryLoading"]);
        try
        {
            var selectedJobs = SelectedJobs;
            var entries = selectedJobs.Count > 0
                ? await _load(selectedJobs, loading.Token)
                : [];
            var selectedArchives = SelectedAgentLogs;
            var agentEntries = new List<AgentErrorLogEntry>();
            if (_loadAgentLog is not null && selectedArchives.Count > 0)
            {
                foreach (var archive in selectedArchives)
                {
                    var loaded = await _loadAgentLog(archive, loading.Token);
                    agentEntries.AddRange(loaded);
                }
            }
            if (loading.IsCancellationRequested)
                return;
            _runs = AgentJobHistory.GroupRuns(entries);
            _agentEntries = agentEntries;
            Arrange();
            UpdateSummary(null);
        }
        catch (OperationCanceledException) when (loading.IsCancellationRequested)
        {
            UpdateSummary(_language["JobHistoryStopped"]);
        }
        catch (Exception error) when (error is DbException or InvalidOperationException or NotSupportedException or IOException)
        {
            UpdateSummary(_language.Format("JobHistoryLoadFailed", error.Message));
        }
        finally
        {
            if (_loading == loading)
            {
                _loading = null;
                StopButton.IsEnabled = false;
                RefreshButton.IsEnabled = true;
            }
        }
    }

    internal void ApplyFilter(AgentJobHistoryFilter filter)
    {
        Filter = filter ?? new AgentJobHistoryFilter();
        Arrange();
        UpdateSummary(null);
    }

    internal void SetExpanded(AgentJobHistoryRun? run, bool expanded)
    {
        if (run is not null && (expanded ? _expanded.Add(run.Outcome.InstanceId) : _expanded.Remove(run.Outcome.InstanceId)))
            Arrange();
    }

    /// <summary>Cell text, as the grid shows it.</summary>
    internal string Text(LogFileViewerRow row, AgentJobHistoryColumn column)
    {
        if (row.AgentLogEntry is { } agentLog)
        {
            return column.Name switch
            {
                "Date" => agentLog.LogDate.ToString("G", _language.Culture),
                "Server" => _serverName,
                "JobName" => FormatArchiveLabel(agentLog.ArchiveNumber),
                "StepName" => _language[AgentProperties.ErrorLevelKey(agentLog.ErrorLevel)],
                "Message" => FirstLine(agentLog.Text),
                _ => ""
            };
        }

        var entry = row.Entry;
        return column.Name switch
        {
            "Date" => entry.RunAt.ToString("G", _language.Culture),
            "StepId" => entry.StepId.ToString(CultureInfo.InvariantCulture),
            "Server" => entry.Server,
            "JobName" => entry.JobName,
            "StepName" => entry.IsJobOutcome ? _language["JobHistoryJobOutcome"] : entry.StepName,
            "Notifications" => Notifications(entry),
            "Message" => entry.RunStatus == AgentJobHistory.InProgress && entry.IsJobOutcome
                ? _language["JobHistoryOutcomeInProgress"] : FirstLine(entry.Message),
            "Duration" => entry.Duration.ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture),
            "SqlSeverity" => entry.SqlSeverity.ToString(CultureInfo.InvariantCulture),
            "SqlMessageId" => entry.SqlMessageId.ToString(CultureInfo.InvariantCulture),
            "OperatorEmailed" => entry.OperatorEmailed,
            "RetriesAttempted" => entry.RetriesAttempted.ToString(CultureInfo.InvariantCulture),
            _ => ""
        };
    }

    private string Notifications(AgentJobHistoryEntry entry)
    {
        var sent = new[] { entry.OperatorEmailed, entry.OperatorPaged }.Where(name => name.Length > 0).Distinct(StringComparer.Ordinal).ToList();
        return sent.Count == 0 ? "" : _language.Format("JobHistoryNotified", string.Join(", ", sent));
    }

    private static string FirstLine(string message)
    {
        var end = message.IndexOfAny(['\r', '\n']);
        return end < 0 ? message : message[..end];
    }

    private async Task EditFilterAsync()
    {
        var dialog = new JobHistoryFilterDialog(_language, Filter);
        AgentJobHistoryFilter? chosen;
        if (ShowFilterDialog is { } show)
            chosen = await show(dialog);
        else if (TopLevel.GetTopLevel(this) is Window owner)
            chosen = await dialog.ShowDialog<AgentJobHistoryFilter?>(owner);
        else
            return;
        if (chosen is not null)
            ApplyFilter(chosen);
    }

    private void Arrange()
    {
        var selected = List.SelectedItem as LogFileViewerRow;
        var matchedRuns = _runs.Where(Filter.Matches).ToList();
        var matchedAgentLogs = _agentEntries
            .Where(entry => Filter.Matches(entry, _serverName))
            .OrderByDescending(entry => entry.LogDate)
            .ToList();

        var blocks = new List<(DateTime SortTime, IReadOnlyList<LogFileViewerRow> Rows)>();
        foreach (var run in matchedRuns)
        {
            var runRows = new List<LogFileViewerRow> { new(run, run.Outcome, IsRun: true) };
            if (_expanded.Contains(run.Outcome.InstanceId))
                runRows.AddRange(run.Steps.Select(step => new LogFileViewerRow(run, step, IsRun: false)));
            blocks.Add((run.Outcome.RunAt, runRows));
        }
        var syntheticId = -1L;
        foreach (var log in matchedAgentLogs)
        {
            var synthetic = new AgentJobHistoryEntry(
                InstanceId: syntheticId--,
                JobName: FormatArchiveLabel(log.ArchiveNumber),
                StepId: 0,
                StepName: _language[AgentProperties.ErrorLevelKey(log.ErrorLevel)],
                RunStatus: 1,
                RunAt: log.LogDate,
                Duration: TimeSpan.Zero,
                Server: _serverName,
                Message: log.Text,
                SqlSeverity: 0,
                SqlMessageId: 0,
                OperatorEmailed: "",
                OperatorPaged: "",
                RetriesAttempted: 0);
            blocks.Add((log.LogDate, [new(null, synthetic, IsRun: false, AgentLogEntry: log)]));
        }

        var rows = blocks.OrderByDescending(block => block.SortTime).SelectMany(block => block.Rows).ToList();
        List.ItemsSource = rows;
        if (selected is not null)
        {
            List.SelectedItem = selected.AgentLogEntry is not null
                ? rows.FirstOrDefault(row => row.AgentLogEntry == selected.AgentLogEntry)
                : rows.FirstOrDefault(row => row.AgentLogEntry is null && row.Entry.InstanceId == selected.Entry.InstanceId && row.IsRun == selected.IsRun);
        }
    }

    private void UpdateSummary(string? status)
    {
        if (status is not null)
        {
            Summary.Text = status;
            return;
        }

        var filter = _language[Filter.IsEmpty ? "JobHistoryNoFilter" : "JobHistoryFilterApplied"];
        var runCount = _runs.Count(Filter.Matches);
        var agentCount = _agentEntries.Count(entry => Filter.Matches(entry, _serverName));
        if (agentCount == 0 && SelectedAgentLogs.Count == 0)
            Summary.Text = _language.Format("JobHistorySummary", filter, runCount);
        else if (runCount == 0 && SelectedJobs.Count == 0)
            Summary.Text = _language.Format("AgentErrorLogSummary", filter, agentCount);
        else
            Summary.Text = _language.Format("AgentErrorLogAndJobSummary", filter, runCount, agentCount);
    }

    private void SyncGroup()
    {
        var boxes = JobBoxes.ToList();
        var count = boxes.Count(box => box.IsChecked == true);
        JobHistory.IsChecked = count == 0 ? false : count == boxes.Count ? true : null;
    }

    private void SyncAgentLogGroup()
    {
        var boxes = AgentLogBoxes.ToList();
        var count = boxes.Count(box => box.IsChecked == true);
        AgentLogs.IsChecked = count == 0 ? false : count == boxes.Count ? true : null;
    }

    private string FormatArchiveLabel(int archiveNumber) =>
        archiveNumber == 0
            ? _language["ObjectExplorerCurrentErrorLog"]
            : _language.Format("ObjectExplorerArchivedErrorLog", archiveNumber);

    private Control Row(LogFileViewerRow row)
    {
        var grid = Columns();
        var isExpandable = row.IsRun && row.Run is { Steps.Count: > 0 };
        var isExpanded = row.Run is { } r && _expanded.Contains(r.Outcome.InstanceId);
        foreach (var (column, index) in AgentJobHistory.Columns.Select((column, index) => (column, index)))
        {
            var cell = Cell(Text(row, column));
            if (index == 0)
            {
                var toggle = new Button
                {
                    Name = "LogFileViewerToggle",
                    Content = isExpanded ? "⊟" : "⊞",
                    Padding = new Thickness(0),
                    Width = 18,
                    [!Button.BackgroundProperty] = new DynamicResourceExtension("HitTestTransparentBrush"),
                    BorderThickness = new Thickness(0),
                    IsVisible = isExpandable,
                    VerticalAlignment = VerticalAlignment.Center
                };
                AutomationProperties.SetName(toggle, _language[isExpanded ? "JobHistoryCollapse" : "JobHistoryExpand"]);
                if (row.Run is { } run)
                    toggle.Click += (_, _) => SetExpanded(run, !_expanded.Contains(run.Outcome.InstanceId));
                var first = new DockPanel { Margin = new Thickness(row.IsRun || row.AgentLogEntry is not null ? 4 : 22, 0, 0, 0) };
                SetDock(toggle, Avalonia.Controls.Dock.Left);
                first.Children.Add(toggle);
                first.Children.Add(cell);
                Grid.SetColumn(first, 0);
                grid.Children.Add(first);
                continue;
            }
            Grid.SetColumn(cell, index);
            grid.Children.Add(cell);
        }
        if (row.IsRun)
            grid.Children.OfType<TextBlock>().ToList().ForEach(text => text.FontWeight = FontWeight.SemiBold);
        return grid;
    }

    private static Grid Columns()
    {
        var grid = new Grid();
        foreach (var column in AgentJobHistory.Columns)
            grid.ColumnDefinitions.Add(new ColumnDefinition(column.Width, GridUnitType.Pixel));
        return grid;
    }

    private static TextBlock Cell(string text) => new()
    {
        Text = text,
        Margin = new Thickness(4, 1),
        TextTrimming = TextTrimming.CharacterEllipsis,
        VerticalAlignment = VerticalAlignment.Center
    };

    private Button ToolbarButton(string name, string key)
    {
        var button = new Button { Name = name };
        button.Bind(ContentControl.ContentProperty, LocExtension.Bind(_language, key));
        return button;
    }
}

/// <summary>Filter Settings for job history: dates, computer, message text and outcome (P2-013 §7.7).</summary>
internal sealed class JobHistoryFilterDialog : Window
{
    private readonly Localizer _language;

    internal JobHistoryFilterDialog(Localizer language, AgentJobHistoryFilter current)
    {
        _language = language;
        Name = "JobHistoryFilterDialog";
        Title = language["JobHistoryFilterTitle"];
        Width = 440;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        From = new CalendarDatePicker { Name = "JobHistoryFilterFrom", SelectedDate = current.From, HorizontalAlignment = HorizontalAlignment.Stretch };
        To = new CalendarDatePicker { Name = "JobHistoryFilterTo", SelectedDate = current.To?.Date, HorizontalAlignment = HorizontalAlignment.Stretch };
        Server = new TextBox { Name = "JobHistoryFilterServer", Text = current.Server };
        Message = new TextBox { Name = "JobHistoryFilterMessage", Text = current.Message };
        Outcome = new ComboBox { Name = "JobHistoryFilterOutcome", HorizontalAlignment = HorizontalAlignment.Stretch };
        Outcome.Items.Add(new ComboBoxItem { Content = language["JobHistoryFilterAll"], Tag = null });
        foreach (var status in AgentJobHistory.Outcomes)
            Outcome.Items.Add(new ComboBoxItem { Content = language[AgentJobHistory.OutcomeKey(status)], Tag = status });
        Outcome.SelectedItem = Outcome.Items.OfType<ComboBoxItem>().FirstOrDefault(item => Equals(item.Tag, current.Outcome)) ?? Outcome.Items[0];

        var ok = new Button { Name = "Ok", IsDefault = true, MinWidth = 80 };
        ok.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "DialogOk"));
        ok.Click += (_, _) => Close(Result());
        var clear = new Button { Name = "JobHistoryFilterClear" };
        clear.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "JobHistoryFilterClear"));
        clear.Click += (_, _) => Close(new AgentJobHistoryFilter());
        var cancel = new Button { Name = "Cancel", IsCancel = true, MinWidth = 80 };
        cancel.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "ConnectionCancel"));
        cancel.Click += (_, _) => Close(null);

        var fields = new StackPanel { Margin = new Thickness(16), Spacing = 4 };
        foreach (var (key, control) in new (string, Control)[]
                 {
                     ("JobHistoryFilterFromLabel", From), ("JobHistoryFilterToLabel", To), ("JobHistoryFilterServerLabel", Server),
                     ("JobHistoryFilterMessageLabel", Message), ("JobHistoryFilterOutcomeLabel", Outcome)
                 })
        {
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("130,*") };
            row.Children.Add(LoginDialog.Label(language, key));
            Grid.SetColumn(control, 1);
            row.Children.Add(control);
            control.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, key));
            fields.Children.Add(row);
        }
        fields.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Margin = new Thickness(0, 10, 0, 0),
            Children = { clear, ok, cancel }
        });
        Content = fields;
    }

    internal CalendarDatePicker From { get; }
    internal CalendarDatePicker To { get; }
    internal TextBox Server { get; }
    internal TextBox Message { get; }
    internal ComboBox Outcome { get; }

    /// <summary>The filter the fields describe; the end date includes its whole day.</summary>
    internal AgentJobHistoryFilter Result() => new(
        From.SelectedDate?.Date,
        To.SelectedDate is { } to ? to.Date.AddDays(1).AddTicks(-1) : null,
        Server.Text?.Trim() ?? "",
        Message.Text?.Trim() ?? "",
        (Outcome.SelectedItem as ComboBoxItem)?.Tag as int?);
}
