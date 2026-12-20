using System.Data.Common;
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

/// <summary>What a Job Activity Monitor row menu item asks the main window to do (P2-013 §4).</summary>
internal enum JobActivityAction
{
    Start,
    Stop,
    Enable,
    Disable
}

/// <summary>Job Activity Monitor document tab: every job with the documented columns, Refresh, Filter... and the
/// job row menu (P2-013 §4).</summary>
internal sealed class JobActivityMonitorView : DockPanel
{
    private readonly Localizer _language;
    private readonly Func<CancellationToken, Task<IReadOnlyList<AgentJobActivityRow>>> _load;
    private readonly Grid _header;
    private IReadOnlyList<AgentJobActivityRow> _rows = [];
    private AgentJobActivityColumn _sort = AgentJobActivityMonitor.Columns[0];
    private bool _descending;
    private CancellationTokenSource? _loading;

    internal JobActivityMonitorView(Localizer language, ObjectExplorerNode serverRoot,
        Func<CancellationToken, Task<IReadOnlyList<AgentJobActivityRow>>> load)
    {
        _language = language;
        _load = load;
        ServerRoot = serverRoot;
        Name = "JobActivityMonitor";

        RefreshButton = ToolbarButton("JobActivityRefresh", "JobActivityRefresh");
        RefreshButton.Click += (_, _) => _ = RefreshAsync();
        FilterButton = ToolbarButton("JobActivityFilter", "JobActivityFilter");
        FilterButton.Click += (_, _) => _ = EditFilterAsync();
        FilterSummary = new TextBlock { Name = "JobActivityFilterSummary", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0) };
        var toolbar = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Margin = new Thickness(6, 4),
            Children = { RefreshButton, FilterButton, FilterSummary }
        };

        Status = new TextBlock { Name = "JobActivityStatus", Margin = new Thickness(6, 2), TextWrapping = TextWrapping.Wrap };
        _header = Columns();
        foreach (var (column, index) in AgentJobActivityMonitor.Columns.Select((column, index) => (column, index)))
        {
            var button = new Button
            {
                Name = "JobActivityHeader" + column.Name,
                Content = Cell(language[column.TitleKey], FontWeight.SemiBold),
                Padding = new Thickness(0),
                [!Button.BackgroundProperty] = new DynamicResourceExtension("HitTestTransparentBrush"),
                BorderThickness = new Thickness(0),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch
            };
            AutomationProperties.SetName(button, language[column.TitleKey]);
            button.Click += (_, _) => SortBy(column);
            Grid.SetColumn(button, index);
            _header.Children.Add(button);
        }

        List = new ListBox
        {
            Name = "JobActivityRows",
            SelectionMode = SelectionMode.Single,
            ItemTemplate = new FuncDataTemplate<AgentJobActivityRow>((row, _) => row == null ? null : Row(row))
        };
        List.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "JobActivityGridName"));
        Menu = BuildMenu();
        List.ContextMenu = Menu;
        List.SelectionChanged += (_, _) => UpdateMenu();
        List.ContextRequested += (_, _) => UpdateMenu();

        var table = new DockPanel();
        SetDock(_header, Avalonia.Controls.Dock.Top);
        table.Children.Add(_header);
        table.Children.Add(List);
        SetDock(toolbar, Avalonia.Controls.Dock.Top);
        SetDock(Status, Avalonia.Controls.Dock.Bottom);
        Children.Add(toolbar);
        Children.Add(Status);
        Children.Add(new ScrollViewer
        {
            Content = table,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled
        });
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.F5 && e.KeyModifiers == KeyModifiers.None)
            {
                _ = RefreshAsync();
                e.Handled = true;
            }
        };
        UpdateHeaders();
        UpdateFilterSummary();
        UpdateMenu();
    }

    internal ObjectExplorerNode ServerRoot { get; }
    internal Button RefreshButton { get; }
    internal Button FilterButton { get; }
    internal TextBlock FilterSummary { get; }
    internal TextBlock Status { get; }
    internal ListBox List { get; }
    internal ContextMenu Menu { get; }
    internal AgentJobActivityFilter Filter { get; private set; } = new();

    internal IReadOnlyList<AgentJobActivityRow> Shown => List.ItemsSource as IReadOnlyList<AgentJobActivityRow> ?? [];

    internal AgentJobActivityRow? Selected => List.SelectedItem as AgentJobActivityRow;

    /// <summary>Raised by the row menu; the main window runs the job command and refreshes.</summary>
    internal event Func<JobActivityAction, AgentJobActivityRow, Task>? ActionRequested;

    /// <summary>Shows Filter... and returns the chosen filter, or null on Cancel; replaceable in tests.</summary>
    internal Func<JobActivityFilterDialog, Task<AgentJobActivityFilter?>>? ShowFilterDialog { get; set; }

    /// <summary>Reloads every job; a failure is shown under the grid and keeps the previous rows.</summary>
    internal async Task RefreshAsync()
    {
        if (_loading is not null)
            await _loading.CancelAsync();
        using var loading = new CancellationTokenSource();
        _loading = loading;
        RefreshButton.IsEnabled = false;
        Status.Text = _language["JobActivityLoading"];
        try
        {
            var rows = await _load(loading.Token);
            if (loading.IsCancellationRequested)
                return;
            _rows = rows;
            Arrange();
            Status.Text = _language.Format("JobActivityLoaded", rows.Count, DateTime.Now.ToString("T", _language.Culture));
        }
        catch (OperationCanceledException) when (loading.IsCancellationRequested)
        {
        }
        catch (Exception error) when (error is DbException or InvalidOperationException or NotSupportedException or IOException)
        {
            Status.Text = _language.Format("JobActivityLoadFailed", error.Message);
        }
        finally
        {
            if (_loading == loading)
            {
                _loading = null;
                RefreshButton.IsEnabled = true;
            }
        }
    }

    internal void ApplyFilter(AgentJobActivityFilter filter)
    {
        Filter = filter ?? new AgentJobActivityFilter();
        UpdateFilterSummary();
        Arrange();
    }

    internal void SortBy(AgentJobActivityColumn column)
    {
        _descending = column == _sort && !_descending;
        _sort = column;
        UpdateHeaders();
        Arrange();
    }

    internal bool Select(string jobName)
    {
        var row = Shown.FirstOrDefault(candidate => string.Equals(candidate.Name, jobName, StringComparison.Ordinal));
        List.SelectedItem = row;
        return row != null;
    }

    /// <summary>Cell text for a row and column, as the grid shows it.</summary>
    internal string Text(AgentJobActivityRow row, AgentJobActivityColumn column) => column.Name switch
    {
        "Name" => row.Name,
        "Enabled" => YesNo(row.Enabled),
        "Status" => _language[AgentJobActivityMonitor.StatusKey(row.Status)],
        "LastRunOutcome" => _language[AgentJobActivityMonitor.OutcomeKey(row.LastRunOutcome)],
        "LastRun" => Date(row.LastRun),
        "NextRun" => Date(row.NextRun),
        "Category" => row.Category,
        "Runnable" => YesNo(row.Runnable),
        "Scheduled" => YesNo(row.Scheduled),
        _ => ""
    };

    private async Task EditFilterAsync()
    {
        var categories = _rows.Select(row => row.Category).Distinct(StringComparer.Ordinal).Order(StringComparer.CurrentCultureIgnoreCase).ToList();
        var dialog = new JobActivityFilterDialog(_language, Filter, categories);
        AgentJobActivityFilter? chosen;
        if (ShowFilterDialog is { } show)
            chosen = await show(dialog);
        else if (TopLevel.GetTopLevel(this) is Window owner)
            chosen = await dialog.ShowDialog<AgentJobActivityFilter?>(owner);
        else
            return;
        if (chosen is not null)
            ApplyFilter(chosen);
    }

    private void Arrange()
    {
        var selected = Selected?.Name;
        List.ItemsSource = AgentJobActivityMonitor.Arrange(_rows, Filter, _sort, _descending);
        if (selected is not null)
            Select(selected);
        UpdateMenu();
    }

    private void UpdateHeaders()
    {
        foreach (var (button, column) in _header.Children.OfType<Button>().Zip(AgentJobActivityMonitor.Columns))
        {
            var text = _language[column.TitleKey];
            if (column == _sort)
                text += _descending ? " ▼" : " ▲";
            ((TextBlock)button.Content!).Text = text;
        }
    }

    private void UpdateFilterSummary() =>
        FilterSummary.Text = _language[Filter.IsEmpty ? "JobActivityNoFilter" : "JobActivityFilterApplied"];

    private ContextMenu BuildMenu()
    {
        MenuItem Item(string name, Func<AgentJobActivityRow, Task>? run)
        {
            var item = new MenuItem { Name = name, Header = _language[name], IsEnabled = run is not null };
            if (run is not null)
            {
                item.Click += (_, _) =>
                {
                    if (Selected is { } row)
                        _ = run(row);
                };
            }
            return item;
        }

        Func<AgentJobActivityRow, Task> Request(JobActivityAction action) => row =>
            ActionRequested?.Invoke(action, row) ?? Task.CompletedTask;

        return new ContextMenu
        {
            Items =
            {
                Item("JobActivityStartJob", Request(JobActivityAction.Start)),
                Item("JobActivityStopJob", Request(JobActivityAction.Stop)),
                new Separator(),
                Item("JobActivityEnable", Request(JobActivityAction.Enable)),
                Item("JobActivityDisable", Request(JobActivityAction.Disable)),
                new Separator(),
                Item("JobActivityRefreshItem", _ => RefreshAsync()),
                new Separator(),
                // View History (P-36) and Properties (P-34) arrive with their own dialogs.
                Item("JobActivityViewHistory", null),
                Item("JobActivityProperties", null)
            }
        };
    }

    private void UpdateMenu()
    {
        var items = Menu.Items.OfType<MenuItem>().ToDictionary(item => item.Name!);
        var row = Selected;
        items["JobActivityStartJob"].IsEnabled = row is not null;
        items["JobActivityStopJob"].IsEnabled = row is not null && AgentJobActivityMonitor.NormalizeStatus(row.Status) != 4;
        items["JobActivityEnable"].IsEnabled = row is { Enabled: false };
        items["JobActivityDisable"].IsEnabled = row is { Enabled: true };
    }

    private Control Row(AgentJobActivityRow row)
    {
        var grid = Columns();
        foreach (var (column, index) in AgentJobActivityMonitor.Columns.Select((column, index) => (column, index)))
        {
            var cell = Cell(Text(row, column), FontWeight.Normal);
            Grid.SetColumn(cell, index);
            grid.Children.Add(cell);
        }
        return grid;
    }

    private string YesNo(bool value) => _language[value ? "JobActivityYes" : "JobActivityNo"];

    private string Date(DateTime? value) => value is { } date ? date.ToString("g", _language.Culture) : "";

    private static Grid Columns()
    {
        var grid = new Grid();
        foreach (var width in new[] { 220, 70, 120, 120, 150, 150, 170, 80, 80 })
            grid.ColumnDefinitions.Add(new ColumnDefinition(width, GridUnitType.Pixel));
        return grid;
    }

    private static TextBlock Cell(string text, FontWeight weight) => new()
    {
        Text = text,
        FontWeight = weight,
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

/// <summary>Filter Settings for the Job Activity Monitor: name, category, enabled, status, outcome, runnable and
/// scheduled (P2-013 §4).</summary>
internal sealed class JobActivityFilterDialog : Window
{
    private readonly Localizer _language;

    internal JobActivityFilterDialog(Localizer language, AgentJobActivityFilter current, IReadOnlyList<string> categories)
    {
        _language = language;
        Name = "JobActivityFilterDialog";
        Title = language["JobActivityFilterTitle"];
        Width = 440;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        NameInput = new TextBox { Name = "JobActivityFilterName", Text = current.Name };
        Category = Choice("JobActivityFilterCategory", categories.Select(category => (category, (object?)category)), current.Category);
        Enabled = YesNoChoice("JobActivityFilterEnabled", current.Enabled);
        Status = Choice("JobActivityFilterStatus",
            AgentJobActivityMonitor.Statuses.Select(status => (language[AgentJobActivityMonitor.StatusKey(status)], (object?)status)), current.Status);
        Outcome = Choice("JobActivityFilterOutcome",
            AgentJobActivityMonitor.Outcomes.Select(outcome => (language[AgentJobActivityMonitor.OutcomeKey(outcome)], (object?)outcome)),
            current.LastRunOutcome);
        Runnable = YesNoChoice("JobActivityFilterRunnable", current.Runnable);
        Scheduled = YesNoChoice("JobActivityFilterScheduled", current.Scheduled);

        var ok = new Button { Name = "Ok", IsDefault = true, MinWidth = 80 };
        ok.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "DialogOk"));
        ok.Click += (_, _) => Close(Result());
        var clear = new Button { Name = "JobActivityFilterClear" };
        clear.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "JobActivityFilterClear"));
        clear.Click += (_, _) => Close(new AgentJobActivityFilter());
        var cancel = new Button { Name = "Cancel", IsCancel = true, MinWidth = 80 };
        cancel.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "ConnectionCancel"));
        cancel.Click += (_, _) => Close(null);

        var fields = new StackPanel { Margin = new Thickness(16), Spacing = 4 };
        foreach (var (key, control) in new (string, Control)[]
                 {
                     ("JobActivityFilterNameLabel", NameInput), ("JobActivityFilterCategoryLabel", Category),
                     ("JobActivityFilterEnabledLabel", Enabled), ("JobActivityFilterStatusLabel", Status),
                     ("JobActivityFilterOutcomeLabel", Outcome), ("JobActivityFilterRunnableLabel", Runnable),
                     ("JobActivityFilterScheduledLabel", Scheduled)
                 })
        {
            fields.Children.Add(AgentFilterRow(key, control));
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

    internal TextBox NameInput { get; }
    internal ComboBox Category { get; }
    internal ComboBox Enabled { get; }
    internal ComboBox Status { get; }
    internal ComboBox Outcome { get; }
    internal ComboBox Runnable { get; }
    internal ComboBox Scheduled { get; }

    /// <summary>The filter the fields describe.</summary>
    internal AgentJobActivityFilter Result() => new(
        NameInput.Text?.Trim() ?? "",
        Value(Category) as string,
        Value(Enabled) as bool?,
        Value(Status) as int?,
        Value(Outcome) as int?,
        Value(Runnable) as bool?,
        Value(Scheduled) as bool?);

    private static object? Value(ComboBox combo) => (combo.SelectedItem as ComboBoxItem)?.Tag;

    private Grid AgentFilterRow(string key, Control control)
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("130,*") };
        var label = LoginDialog.Label(_language, key);
        row.Children.Add(label);
        Grid.SetColumn(control, 1);
        row.Children.Add(control);
        control.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, key));
        return row;
    }

    private ComboBox YesNoChoice(string name, bool? current) =>
        Choice(name, [(_language["JobActivityYes"], true), (_language["JobActivityNo"], false)], current);

    private ComboBox Choice(string name, IEnumerable<(string Text, object? Value)> options, object? current)
    {
        var combo = new ComboBox { Name = name, HorizontalAlignment = HorizontalAlignment.Stretch };
        combo.Items.Add(new ComboBoxItem { Content = _language["JobActivityFilterAll"], Tag = null });
        foreach (var (text, value) in options)
            combo.Items.Add(new ComboBoxItem { Content = text, Tag = value });
        combo.SelectedItem = combo.Items.OfType<ComboBoxItem>().FirstOrDefault(item => Equals(item.Tag, current)) ?? combo.Items[0];
        return combo;
    }
}
