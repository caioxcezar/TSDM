using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.VisualTree;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>The Processes pane grid (P2-002 §4–§6): OQ-030 columns, click-to-sort headers and the row
/// menu with Details, Kill Process and Show Blocking Sessions †.</summary>
internal sealed class ActivityMonitorProcessesPane : DockPanel
{
    private readonly Localizer _language;
    private readonly Grid _header;
    private IReadOnlyList<ActivityMonitorProcess> _rows = [];
    private ActivityMonitorProcessColumn _sort = ActivityMonitorProcesses.DefaultSort;
    private bool _descending;

    internal ActivityMonitorProcessesPane(Localizer language)
    {
        _language = language;
        Name = "ActivityMonitorProcesses";
        Height = 280;

        _header = Columns();
        foreach (var (column, index) in ActivityMonitorProcesses.Columns.Select((column, index) => (column, index)))
        {
            var button = new Button
            {
                Name = "ActivityMonitorProcessHeader" + column.Name,
                Content = Cell(language[column.TitleKey], column, FontWeight.SemiBold),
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
            Name = "ActivityMonitorProcessRows",
            SelectionMode = SelectionMode.Single,
            ItemTemplate = new FuncDataTemplate<ActivityMonitorProcess>((row, _) => row == null ? null : Row(row))
        };
        List.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ActivityMonitorPaneProcesses"));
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
        var table = new DockPanel();
        SetDock(_header, Avalonia.Controls.Dock.Top);
        table.Children.Add(_header);
        table.Children.Add(List);
        SetDock(Filter, Avalonia.Controls.Dock.Top);
        Children.Add(Filter);
        Children.Add(new ScrollViewer
        {
            Content = table,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled
        });
        UpdateHeaders();
        UpdateMenu();
    }

    internal ListBox List { get; }

    internal ContextMenu Menu { get; }

    internal TextBlock Filter { get; }

    /// <summary>The session Show Blocking Sessions filters on, or null to show every session.</summary>
    internal int? BlockingChainOf { get; private set; }

    internal ActivityMonitorProcessColumn SortColumn => _sort;

    internal bool SortDescending => _descending;

    internal ActivityMonitorProcess? Selected => List.SelectedItem as ActivityMonitorProcess;

    internal IReadOnlyList<ActivityMonitorProcess> Shown => List.ItemsSource as IReadOnlyList<ActivityMonitorProcess> ?? [];

    internal event Action<ActivityMonitorProcess>? DetailsRequested;

    internal event Action<ActivityMonitorProcess>? KillRequested;

    /// <summary>Replaces the rows after a poll, keeping the sort, the filter and the selected session.</summary>
    internal void SetRows(IReadOnlyList<ActivityMonitorProcess> rows)
    {
        _rows = rows ?? [];
        UpdateRows();
    }

    internal void SortBy(ActivityMonitorProcessColumn column)
    {
        _descending = column == _sort && !_descending;
        _sort = column;
        UpdateHeaders();
        UpdateRows();
    }

    /// <summary>Show Blocking Sessions † toggles the filter to the selected session's blocking chain.</summary>
    internal void ToggleBlockingChain()
    {
        BlockingChainOf = BlockingChainOf is null && Selected is { } row ? row.SessionId : null;
        UpdateRows();
        UpdateMenu();
    }

    internal bool Select(int sessionId)
    {
        var row = Shown.FirstOrDefault(candidate => candidate.SessionId == sessionId);
        List.SelectedItem = row;
        return row != null;
    }

    private void UpdateRows()
    {
        var selected = Selected?.SessionId;
        IReadOnlyList<ActivityMonitorProcess> rows = _rows;
        if (BlockingChainOf is { } session)
        {
            rows = ActivityMonitorProcesses.BlockingChain(_rows, session);
            if (rows.Count == 0)
                BlockingChainOf = null;
        }
        Filter.IsVisible = BlockingChainOf != null;
        Filter.Text = BlockingChainOf is { } filtered ? _language.Format("ActivityMonitorBlockingChainShown", filtered) : "";
        List.ItemsSource = ActivityMonitorProcesses.Sort(BlockingChainOf == null ? _rows : rows, _sort, _descending);
        if (selected is { } id)
            Select(id);
    }

    private void UpdateHeaders()
    {
        foreach (var (button, column) in _header.Children.OfType<Button>().Zip(ActivityMonitorProcesses.Columns))
        {
            var text = _language[column.TitleKey];
            if (column == _sort)
                text += _descending ? " ▼" : " ▲";
            ((TextBlock)button.Content!).Text = text;
        }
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

    private static Grid Columns()
    {
        var grid = new Grid();
        foreach (var column in ActivityMonitorProcesses.Columns)
            grid.ColumnDefinitions.Add(new ColumnDefinition(column.Width, GridUnitType.Pixel));
        return grid;
    }

    private static Control Row(ActivityMonitorProcess process)
    {
        var grid = Columns();
        foreach (var (column, index) in ActivityMonitorProcesses.Columns.Select((column, index) => (column, index)))
        {
            var cell = Cell(column.Text(process), column, FontWeight.Normal);
            Grid.SetColumn(cell, index);
            grid.Children.Add(cell);
        }
        return grid;
    }

    private static TextBlock Cell(string text, ActivityMonitorProcessColumn column, FontWeight weight) => new()
    {
        Text = text,
        FontWeight = weight,
        Margin = new Thickness(4, 1),
        TextTrimming = TextTrimming.CharacterEllipsis,
        TextAlignment = column.IsNumeric ? TextAlignment.Right : TextAlignment.Left,
        VerticalAlignment = VerticalAlignment.Center
    };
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
