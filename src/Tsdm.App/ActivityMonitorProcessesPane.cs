using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>The Processes pane grid (P2-002 §4–§6): OQ-030 columns, click-to-sort, drag-to-reorder and
/// filterable headers plus the row menu with Details, Kill Process and Show Blocking Sessions †.</summary>
internal sealed class ActivityMonitorProcessesPane : DockPanel
{
    private readonly Localizer _language;
    private readonly Dictionary<string, ActivityMonitorProcessColumn> _processColumns =
        ActivityMonitorProcesses.Columns.ToDictionary(column => column.Name, StringComparer.Ordinal);

    internal ActivityMonitorProcessesPane(Localizer language)
    {
        _language = language;
        Name = "ActivityMonitorProcesses";

        var gridColumns = ActivityMonitorProcesses.Columns
            .Select(column => new ActivityMonitorColumn<ActivityMonitorProcess>(
                column.Name, column.TitleKey, column.Width, column.Value, column.IsNumeric, column.Text))
            .ToList();
        var state = new ActivityMonitorGridState<ActivityMonitorProcess>(
            gridColumns,
            gridColumns[0],
            defaultSortDescending: false,
            tieBreaker: row => row.SessionId);

        Grid = new ActivityMonitorGridPane<ActivityMonitorProcess>(
            language,
            "ActivityMonitorProcessesGrid",
            "ActivityMonitorProcessRows",
            "ActivityMonitorProcessHeader",
            "ActivityMonitorPaneProcesses",
            state,
            rowKey: row => row.SessionId,
            preFilter: ApplyBlockingChain,
            height: 280);

        Menu = BuildMenu();
        List.ContextMenu = Menu;
        List.ContextRequested += (_, _) => UpdateMenu();
        List.SelectionChanged += (_, _) => UpdateMenu();
        List.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Enter && Selected is { } row)
            {
                DetailsRequested?.Invoke(row);
                e.Handled = true;
            }
        });

        Filter = new TextBlock
        {
            Name = "ActivityMonitorProcessFilter",
            IsVisible = false,
            Margin = new Thickness(4, 2),
            FontStyle = FontStyle.Italic
        };
        SetDock(Filter, Avalonia.Controls.Dock.Top);
        Children.Add(Filter);
        Children.Add(Grid);
        UpdateMenu();
    }

    internal ActivityMonitorGridPane<ActivityMonitorProcess> Grid { get; }

    internal ListBox List => Grid.List;

    internal ContextMenu Menu { get; }

    internal TextBlock Filter { get; }

    /// <summary>The session Show Blocking Sessions filters on, or null to show every session.</summary>
    internal int? BlockingChainOf { get; private set; }

    internal ActivityMonitorProcessColumn SortColumn => _processColumns[Grid.State.SortColumn.Name];

    internal bool SortDescending => Grid.State.SortDescending;

    internal ActivityMonitorProcess? Selected => Grid.Selected;

    internal IReadOnlyList<ActivityMonitorProcess> Shown => Grid.Shown;

    internal event Action<ActivityMonitorProcess>? DetailsRequested;

    internal event Action<ActivityMonitorProcess>? KillRequested;

    /// <summary>Replaces the rows after a poll, keeping the sort, column order, filters and selected session.</summary>
    internal void SetRows(IReadOnlyList<ActivityMonitorProcess> rows) => Grid.SetRows(rows);

    internal void SortBy(ActivityMonitorProcessColumn column)
    {
        var match = Grid.State.Columns.Single(candidate => candidate.Name == column.Name);
        Grid.SortBy(match);
    }

    /// <summary>Show Blocking Sessions † toggles the filter to the selected session's blocking chain.</summary>
    internal void ToggleBlockingChain()
    {
        BlockingChainOf = BlockingChainOf is null && Selected is { } row ? row.SessionId : null;
        Grid.RefreshView();
        UpdateMenu();
    }

    internal bool Select(int sessionId)
    {
        var row = Shown.FirstOrDefault(candidate => candidate.SessionId == sessionId);
        List.SelectedItem = row;
        return row != null;
    }

    private IReadOnlyList<ActivityMonitorProcess> ApplyBlockingChain(IReadOnlyList<ActivityMonitorProcess> rows)
    {
        IReadOnlyList<ActivityMonitorProcess> result = rows;
        if (BlockingChainOf is { } session)
        {
            result = ActivityMonitorProcesses.BlockingChain(rows, session);
            if (result.Count == 0)
            {
                BlockingChainOf = null;
                result = rows;
            }
        }
        Filter.IsVisible = BlockingChainOf != null;
        Filter.Text = BlockingChainOf is { } filtered ? _language.Format("ActivityMonitorBlockingChainShown", filtered) : "";
        return result;
    }

    private ContextMenu BuildMenu()
    {
        var details = new MenuItem { Name = "ActivityMonitorProcessDetails", Header = _language["ActivityMonitorProcessDetails"] };
        details.Click += (_, _) =>
        {
            if (Selected is { } row)
                DetailsRequested?.Invoke(row);
        };
        var kill = new MenuItem { Name = "ActivityMonitorKillProcess", Header = _language["ActivityMonitorKillProcess"] };
        kill.Click += (_, _) =>
        {
            if (Selected is { } row)
                KillRequested?.Invoke(row);
        };
        var chain = new MenuItem
        {
            Name = "ActivityMonitorShowBlockingSessions",
            Header = _language["ActivityMonitorShowBlockingSessions"],
            ToggleType = MenuItemToggleType.CheckBox
        };
        chain.Click += (_, _) => ToggleBlockingChain();
        return new ContextMenu { Items = { details, kill, new Separator(), chain } };
    }

    private void UpdateMenu()
    {
        var items = Menu.Items.OfType<MenuItem>().ToDictionary(item => item.Name!);
        var hasRow = Selected != null;
        items["ActivityMonitorProcessDetails"].IsEnabled = hasRow;
        items["ActivityMonitorKillProcess"].IsEnabled = hasRow;
        var chain = items["ActivityMonitorShowBlockingSessions"];
        chain.IsChecked = BlockingChainOf != null;
        chain.IsEnabled = BlockingChainOf != null || Selected is { } row && (row.BlockedBy != null || row.IsHeadBlocker);
    }
}

/// <summary>Details for one session: its last T-SQL batch and a Kill Process button (P2-002 §6).</summary>
internal sealed class ActivityMonitorProcessDetailsDialog : Window
{
    internal ActivityMonitorProcessDetailsDialog(Localizer language, ActivityMonitorProcess process, string batch)
    {
        Name = "ActivityMonitorProcessDetailsDialog";
        Title = language.Format("ActivityMonitorProcessDetailsTitle", process.SessionId);
        Width = 560;
        Height = 360;
        CanMinimize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        BatchText = new TextBox
        {
            Name = "ActivityMonitorProcessBatch",
            Text = batch,
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            FontFamily = new FontFamily("monospace")
        };
        BatchText.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ActivityMonitorProcessBatchLabel"));
        KillButton = new Button { Name = "ActivityMonitorProcessDetailsKill", Content = language["ActivityMonitorKillProcess"] };
        KillButton.Click += (_, _) => Close(true);
        var close = new Button { Name = "Close", IsCancel = true, IsDefault = true, MinWidth = 80 };
        close.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "Close"));
        close.Click += (_, _) => Close(false);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Margin = new Thickness(0, 8, 0, 0),
            Children = { KillButton, close }
        };
        var layout = new DockPanel { Margin = new Thickness(12) };
        var label = LoginDialog.Label(language, "ActivityMonitorProcessBatchLabel");
        DockPanel.SetDock(label, Avalonia.Controls.Dock.Top);
        DockPanel.SetDock(buttons, Avalonia.Controls.Dock.Bottom);
        layout.Children.Add(label);
        layout.Children.Add(buttons);
        layout.Children.Add(BatchText);
        Content = layout;
    }

    internal TextBox BatchText { get; }

    internal Button KillButton { get; }
}
