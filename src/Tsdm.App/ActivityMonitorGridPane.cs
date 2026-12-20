using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Shared tabular grid for Activity Monitor panes (Processes, Resource Waits, Data File I/O,
/// Recent/Active Expensive Queries): click-to-sort, drag-to-reorder and header drop-down filtering
/// plus Ctrl+C / Ctrl+Shift+C copy and Alt+Down / Ctrl+Shift+F filter shortcuts (P2-002 §4, §5, §8).</summary>
internal sealed class ActivityMonitorGridPane<TRow> : DockPanel
{
    private const double DragThreshold = 6;
    private readonly Localizer _language;
    private readonly string _headerPrefix;
    private readonly Func<TRow, object?>? _rowKey;
    private readonly Func<IReadOnlyList<TRow>, IReadOnlyList<TRow>>? _preFilter;
    private readonly Grid _header;
    private readonly Dictionary<string, Button> _sortButtons = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Button> _filterButtons = new(StringComparer.Ordinal);
    private IReadOnlyList<TRow> _rows = [];
    private int _activeColumnIndex;
    private int _dragFromIndex = -1;
    private Point _dragStart;
    private bool _dragging;
    private bool _suppressNextClick;

    internal ActivityMonitorGridPane(
        Localizer language,
        string paneName,
        string listName,
        string headerPrefix,
        string accessibleTitleKey,
        ActivityMonitorGridState<TRow> state,
        Func<TRow, object?>? rowKey = null,
        Func<IReadOnlyList<TRow>, IReadOnlyList<TRow>>? preFilter = null,
        double height = 180)
    {
        _language = language;
        _headerPrefix = headerPrefix;
        _rowKey = rowKey;
        _preFilter = preFilter;
        State = state;
        Name = paneName;
        Height = height;

        _header = new Grid();
        _header.AddHandler(PointerMovedEvent, OnHeaderPointerMoved, RoutingStrategies.Tunnel);
        _header.AddHandler(PointerReleasedEvent, OnHeaderPointerReleased, RoutingStrategies.Tunnel);

        List = new ListBox
        {
            Name = listName,
            SelectionMode = SelectionMode.Single,
            ItemTemplate = new FuncDataTemplate<TRow>((row, _) => row == null ? null : BuildRow(row))
        };
        List.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, accessibleTitleKey));
        List.AddHandler(KeyDownEvent, OnListKeyDown, RoutingStrategies.Tunnel);

        var table = new DockPanel();
        SetDock(_header, Avalonia.Controls.Dock.Top);
        table.Children.Add(_header);
        table.Children.Add(List);

        Children.Add(new ScrollViewer
        {
            Content = table,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled
        });

        RebuildHeader();
    }

    internal ActivityMonitorGridState<TRow> State { get; }

    internal ListBox List { get; }

    internal TRow? Selected => List.SelectedItem is TRow row ? row : default;

    internal IReadOnlyList<TRow> Shown => List.ItemsSource as IReadOnlyList<TRow> ?? [];

    internal int ActiveColumnIndex
    {
        get => _activeColumnIndex;
        set => _activeColumnIndex = Math.Clamp(value, 0, State.Columns.Count - 1);
    }

    /// <summary>Clipboard writer for Ctrl+C / Ctrl+Shift+C; replaceable in tests.</summary>
    internal Func<string, Task>? CopyText { get; set; }

    internal Button HeaderButton(string columnName) => _sortButtons[columnName];

    internal Button FilterButton(string columnName) => _filterButtons[columnName];

    internal void SetRows(IReadOnlyList<TRow> rows)
    {
        _rows = rows ?? [];
        RefreshView();
    }

    internal void RefreshView()
    {
        var selectedKey = Selected is { } current && _rowKey is not null ? _rowKey(current) : null;
        var source = _preFilter is not null ? _preFilter(_rows) : _rows;
        var applied = State.Apply(source);
        List.ItemsSource = applied;
        if (selectedKey is not null && _rowKey is not null)
        {
            var match = applied.FirstOrDefault(candidate => Equals(_rowKey(candidate), selectedKey));
            if (match is not null)
                List.SelectedItem = match;
        }
    }

    internal void SortBy(ActivityMonitorColumn<TRow> column)
    {
        State.SortBy(column);
        UpdateHeaderIndicators();
        RefreshView();
    }

    internal bool MoveColumn(int fromIndex, int toIndex)
    {
        if (!State.MoveColumn(fromIndex, toIndex))
            return false;
        _activeColumnIndex = Math.Clamp(toIndex, 0, State.Columns.Count - 1);
        RebuildHeader();
        // Force ListBox items to re-materialize in the new column order.
        List.ItemsSource = null;
        RefreshView();
        return true;
    }

    internal bool MoveColumn(string columnName, int toIndex)
    {
        var fromIndex = State.Columns.ToList().FindIndex(column => column.Name == columnName);
        return fromIndex >= 0 && MoveColumn(fromIndex, toIndex);
    }

    internal void SetFilter(string columnName, ActivityMonitorColumnFilter filter)
    {
        State.SetFilter(columnName, filter);
        UpdateHeaderIndicators();
        RefreshView();
    }

    internal ContextMenu BuildFilterMenu(ActivityMonitorColumn<TRow> column)
    {
        var active = State.GetFilter(column.Name);
        var source = _preFilter is not null ? _preFilter(_rows) : _rows;
        var distinct = State.DistinctValues(source, column);
        var menu = new ContextMenu { Name = Name + "FilterMenu" + column.Name };

        void AddOption(string name, string label, ActivityMonitorColumnFilter option)
        {
            var item = new MenuItem
            {
                Name = name,
                Header = label,
                ToggleType = MenuItemToggleType.Radio,
                GroupName = menu.Name,
                IsChecked = active == option
            };
            item.Click += (_, _) => SetFilter(column.Name, option);
            menu.Items.Add(item);
        }

        AddOption(Name + "FilterAll" + column.Name, _language["ActivityMonitorFilterAll"], ActivityMonitorColumnFilter.All);
        AddOption(Name + "FilterBlanks" + column.Name, _language["ActivityMonitorFilterBlanks"], ActivityMonitorColumnFilter.Blanks);
        AddOption(Name + "FilterNonBlanks" + column.Name, _language["ActivityMonitorFilterNonBlanks"], ActivityMonitorColumnFilter.NonBlanks);

        if (distinct.Count > 0)
        {
            menu.Items.Add(new Separator());
            foreach (var value in distinct)
                AddOption(Name + "FilterValue" + column.Name, value, ActivityMonitorColumnFilter.EqualsValue(value));
        }

        return menu;
    }

    internal void OpenFilterMenu(int? columnIndex = null)
    {
        var index = Math.Clamp(columnIndex ?? _activeColumnIndex, 0, State.Columns.Count - 1);
        var column = State.Columns[index];
        var button = _filterButtons[column.Name];
        var menu = BuildFilterMenu(column);
        button.ContextMenu = menu;
        menu.Open(button);
    }

    internal Task CopySelectedRowAsync()
    {
        if (Selected is not { } row)
            return Task.CompletedTask;
        return WriteClipboardAsync(State.FormatRow(row));
    }

    internal Task CopySelectedCellAsync()
    {
        if (Selected is not { } row)
            return Task.CompletedTask;
        return WriteClipboardAsync(State.FormatCell(row, _activeColumnIndex));
    }

    private Task WriteClipboardAsync(string text)
    {
        if (CopyText is { } custom)
            return custom(text);
        return TopLevel.GetTopLevel(this)?.Clipboard?.SetTextAsync(text) ?? Task.CompletedTask;
    }

    private void RebuildHeader()
    {
        _header.Children.Clear();
        _header.ColumnDefinitions.Clear();
        _sortButtons.Clear();
        _filterButtons.Clear();

        for (var index = 0; index < State.Columns.Count; index++)
        {
            var column = State.Columns[index];
            var columnIndex = index;
            _header.ColumnDefinitions.Add(new ColumnDefinition(column.Width, GridUnitType.Pixel));

            var sortButton = new Button
            {
                Name = _headerPrefix + column.Name,
                Content = BuildCell(_language[column.TitleKey], column, FontWeight.SemiBold),
                Padding = new Thickness(0),
                [!Button.BackgroundProperty] = new DynamicResourceExtension("HitTestTransparentBrush"),
                BorderThickness = new Thickness(0),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch
            };
            AutomationProperties.SetName(sortButton, _language[column.TitleKey]);
            sortButton.AddHandler(PointerPressedEvent, (_, e) => OnSortHeaderPointerPressed(columnIndex, e), RoutingStrategies.Tunnel);
            sortButton.Click += (_, _) =>
            {
                _activeColumnIndex = columnIndex;
                if (_suppressNextClick)
                {
                    _suppressNextClick = false;
                    return;
                }
                SortBy(column);
            };
            sortButton.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Down && e.KeyModifiers == KeyModifiers.Alt)
                {
                    _activeColumnIndex = columnIndex;
                    OpenFilterMenu(columnIndex);
                    e.Handled = true;
                }
            };

            var filterButton = new Button
            {
                Name = Name + "Filter" + column.Name,
                Content = "▾",
                Width = 20,
                Padding = new Thickness(2, 0),
                [!Button.BackgroundProperty] = new DynamicResourceExtension("HitTestTransparentBrush"),
                BorderThickness = new Thickness(0),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center
            };
            AutomationProperties.SetName(filterButton, _language.Format("ActivityMonitorFilterColumnAccessible", _language[column.TitleKey]));
            filterButton.Click += (_, _) =>
            {
                _activeColumnIndex = columnIndex;
                OpenFilterMenu(columnIndex);
            };

            var cell = new DockPanel();
            SetDock(filterButton, Avalonia.Controls.Dock.Right);
            cell.Children.Add(filterButton);
            cell.Children.Add(sortButton);

            Grid.SetColumn(cell, index);
            _header.Children.Add(cell);
            _sortButtons[column.Name] = sortButton;
            _filterButtons[column.Name] = filterButton;
        }

        UpdateHeaderIndicators();
    }

    private void UpdateHeaderIndicators()
    {
        foreach (var column in State.Columns)
        {
            var text = _language[column.TitleKey];
            if (column.Name == State.SortColumn.Name)
                text += State.SortDescending ? " ▼" : " ▲";
            ((TextBlock)_sortButtons[column.Name].Content!).Text = text;
            var filtered = State.HasFilter(column.Name);
            _filterButtons[column.Name].Content = filtered ? "▼" : "▾";
            _filterButtons[column.Name].FontWeight = filtered ? FontWeight.Bold : FontWeight.Normal;
        }
    }

    private void OnSortHeaderPointerPressed(int columnIndex, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(_header).Properties.IsLeftButtonPressed)
            return;
        _activeColumnIndex = columnIndex;
        _dragFromIndex = columnIndex;
        _dragStart = e.GetPosition(_header);
        _dragging = false;
        _suppressNextClick = false;
    }

    private void OnHeaderPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_dragFromIndex < 0)
            return;
        if (!e.GetCurrentPoint(_header).Properties.IsLeftButtonPressed)
        {
            _dragFromIndex = -1;
            _dragging = false;
            return;
        }
        var current = e.GetPosition(_header);
        if (!_dragging && Math.Abs(current.X - _dragStart.X) >= DragThreshold)
        {
            _dragging = true;
            e.Pointer.Capture(_header);
        }
    }

    private void OnHeaderPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_dragFromIndex < 0)
            return;
        var from = _dragFromIndex;
        var wasDragging = _dragging;
        _dragFromIndex = -1;
        _dragging = false;
        if (wasDragging)
        {
            e.Pointer.Capture(null);
            var target = ColumnIndexAt(e.GetPosition(_header).X);
            if (target != from)
                MoveColumn(from, target);
            _suppressNextClick = true;
            e.Handled = true;
        }
    }

    private int ColumnIndexAt(double x)
    {
        var cursor = 0.0;
        for (var index = 0; index < State.Columns.Count; index++)
        {
            cursor += State.Columns[index].Width;
            if (x < cursor)
                return index;
        }
        return State.Columns.Count - 1;
    }

    private void OnListKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.C && e.KeyModifiers == KeyModifiers.Control)
        {
            _ = CopySelectedRowAsync();
            e.Handled = true;
        }
        else if (e.Key == Key.C && e.KeyModifiers == (KeyModifiers.Control | KeyModifiers.Shift))
        {
            _ = CopySelectedCellAsync();
            e.Handled = true;
        }
        else if (e.Key == Key.Down && e.KeyModifiers == KeyModifiers.Alt)
        {
            OpenFilterMenu();
            e.Handled = true;
        }
        else if (e.Key == Key.F && e.KeyModifiers == (KeyModifiers.Control | KeyModifiers.Shift))
        {
            OpenFilterMenu();
            e.Handled = true;
        }
        else if (e.Key == Key.Left && e.KeyModifiers == KeyModifiers.None)
        {
            ActiveColumnIndex = _activeColumnIndex - 1;
            e.Handled = true;
        }
        else if (e.Key == Key.Right && e.KeyModifiers == KeyModifiers.None)
        {
            ActiveColumnIndex = _activeColumnIndex + 1;
            e.Handled = true;
        }
    }

    private Control BuildRow(TRow row)
    {
        var grid = new Grid();
        for (var index = 0; index < State.Columns.Count; index++)
        {
            var column = State.Columns[index];
            var columnIndex = index;
            grid.ColumnDefinitions.Add(new ColumnDefinition(column.Width, GridUnitType.Pixel));
            var cell = BuildCell(column.Text(row), column, FontWeight.Normal);
            cell.PointerPressed += (_, _) => _activeColumnIndex = columnIndex;
            Grid.SetColumn(cell, index);
            grid.Children.Add(cell);
        }
        return grid;
    }

    private static TextBlock BuildCell(string text, ActivityMonitorColumn<TRow> column, FontWeight weight) => new()
    {
        Text = text,
        FontWeight = weight,
        Margin = new Thickness(4, 1),
        TextTrimming = TextTrimming.CharacterEllipsis,
        TextAlignment = column.IsNumeric ? TextAlignment.Right : TextAlignment.Left,
        VerticalAlignment = VerticalAlignment.Center
    };
}

/// <summary>Recent or Active Expensive Queries pane: shared grid plus Edit Query Text and
/// Show Execution Plan context menu (P2-002 §4–§6).</summary>
internal sealed class ActivityMonitorExpensiveQueriesPane : DockPanel
{
    internal ActivityMonitorExpensiveQueriesPane(
        Localizer language,
        string paneName,
        string listName,
        string headerPrefix,
        string accessibleTitleKey,
        IReadOnlyList<ActivityMonitorColumn<ActivityMonitorExpensiveQuery>> columns,
        ActivityMonitorColumn<ActivityMonitorExpensiveQuery> defaultSort)
    {
        Name = paneName;
        var state = new ActivityMonitorGridState<ActivityMonitorExpensiveQuery>(
            columns,
            defaultSort,
            defaultSortDescending: true,
            tieBreaker: row => row.QuerySnippet);
        Grid = new ActivityMonitorGridPane<ActivityMonitorExpensiveQuery>(
            language,
            paneName + "Grid",
            listName,
            headerPrefix,
            accessibleTitleKey,
            state,
            rowKey: row => (row.SessionId, row.QueryText));

        var edit = new MenuItem { Name = paneName + "EditQueryText", Header = language["ActivityMonitorEditQueryText"] };
        edit.Click += (_, _) =>
        {
            if (Selected is { } row && !string.IsNullOrWhiteSpace(row.QueryText))
                EditQueryTextRequested?.Invoke(row);
        };
        var plan = new MenuItem { Name = paneName + "ShowExecutionPlan", Header = language["ActivityMonitorShowExecutionPlan"] };
        plan.Click += (_, _) =>
        {
            if (Selected is { } row && row.PlanHandle is { Length: > 0 })
                ShowExecutionPlanRequested?.Invoke(row);
        };
        Menu = new ContextMenu { Items = { edit, plan } };
        Grid.List.ContextMenu = Menu;
        Grid.List.ContextRequested += (_, _) => UpdateMenu();
        Grid.List.SelectionChanged += (_, _) => UpdateMenu();

        Children.Add(Grid);
        UpdateMenu();
    }

    internal ActivityMonitorGridPane<ActivityMonitorExpensiveQuery> Grid { get; }

    internal ContextMenu Menu { get; }

    internal ActivityMonitorExpensiveQuery? Selected => Grid.Selected;

    internal IReadOnlyList<ActivityMonitorExpensiveQuery> Shown => Grid.Shown;

    internal event Action<ActivityMonitorExpensiveQuery>? EditQueryTextRequested;

    internal event Action<ActivityMonitorExpensiveQuery>? ShowExecutionPlanRequested;

    internal void SetRows(IReadOnlyList<ActivityMonitorExpensiveQuery> rows)
    {
        Grid.SetRows(rows);
        UpdateMenu();
    }

    private void UpdateMenu()
    {
        var items = Menu.Items.OfType<MenuItem>().ToDictionary(item => item.Name!);
        items[Name + "EditQueryText"].IsEnabled = Selected is { } row && !string.IsNullOrWhiteSpace(row.QueryText);
        items[Name + "ShowExecutionPlan"].IsEnabled = Selected is { } withPlan && withPlan.PlanHandle is { Length: > 0 };
    }
}
