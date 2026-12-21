using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Modal Grouping and Aggregation dialog for the XEvent Profiler viewer (P2-014 §5).</summary>
internal sealed class XEventGroupingDialog : Window
{
    private static readonly (XEventAggregateFunction Function, string Label)[] AggregateFunctions =
    [
        (XEventAggregateFunction.Sum, "SUM"),
        (XEventAggregateFunction.Average, "AVG"),
        (XEventAggregateFunction.Min, "MIN"),
        (XEventAggregateFunction.Max, "MAX")
    ];

    private readonly IReadOnlyList<string> _allColumns;
    private readonly ObservableCollection<string> _available = [];
    private readonly ObservableCollection<string> _groupBy = [];
    private readonly ObservableCollection<XEventAggregation> _aggregations = [];
    private readonly Button _addGroupButton;
    private readonly Button _removeGroupButton;
    private readonly Button _moveUpButton;
    private readonly Button _moveDownButton;
    private readonly Button _removeAggButton;

    public XEventGroupingDialog(
        Localizer language,
        IReadOnlyList<string> allColumns,
        XEventGrouping currentGrouping)
    {
        ArgumentNullException.ThrowIfNull(language);
        ArgumentNullException.ThrowIfNull(allColumns);
        ArgumentNullException.ThrowIfNull(currentGrouping);

        _allColumns = allColumns;

        Name = "XEventGroupingDialog";
        Width = 620;
        Height = 480;
        MinWidth = 500;
        MinHeight = 380;
        CanResize = true;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Title = language["XEventGroupingDialogTitle"];

        foreach (var col in currentGrouping.GroupByColumns)
            _groupBy.Add(col);
        foreach (var agg in currentGrouping.Aggregations.Where(a => a.Function != XEventAggregateFunction.Count))
            _aggregations.Add(agg);
        PopulateAvailable();

        AvailableList = new ListBox
        {
            Name = "XEventGroupingAvailableList",
            ItemsSource = _available,
            SelectionMode = SelectionMode.Single
        };
        AutomationProperties.SetName(AvailableList, language["XEventGroupingAvailable"]);
        AvailableList.DoubleTapped += (_, _) => AddGroupColumn();

        GroupByList = new ListBox
        {
            Name = "XEventGroupingSelectedList",
            ItemsSource = _groupBy,
            SelectionMode = SelectionMode.Single
        };
        AutomationProperties.SetName(GroupByList, language["XEventGroupingSelected"]);
        GroupByList.DoubleTapped += (_, _) => RemoveGroupColumn();

        _addGroupButton = new Button { Name = "XEventGroupingAddButton", Content = ">", MinWidth = 40, HorizontalContentAlignment = HorizontalAlignment.Center };
        AutomationProperties.SetName(_addGroupButton, language["XEventGroupingAddName"]);
        _addGroupButton.Click += (_, _) => AddGroupColumn();

        _removeGroupButton = new Button { Name = "XEventGroupingRemoveButton", Content = "<", MinWidth = 40, HorizontalContentAlignment = HorizontalAlignment.Center };
        AutomationProperties.SetName(_removeGroupButton, language["XEventGroupingRemoveName"]);
        _removeGroupButton.Click += (_, _) => RemoveGroupColumn();

        _moveUpButton = new Button { Name = "XEventGroupingMoveUpButton", Content = language["XEventChooseColumnsMoveUp"], MinWidth = 88 };
        _moveUpButton.Click += (_, _) => MoveGroupColumn(-1);

        _moveDownButton = new Button { Name = "XEventGroupingMoveDownButton", Content = language["XEventChooseColumnsMoveDown"], MinWidth = 88 };
        _moveDownButton.Click += (_, _) => MoveGroupColumn(1);

        var clearButton = new Button { Name = "XEventGroupingClearButton", Content = language["XEventGroupingClear"], MinWidth = 88 };
        clearButton.Click += (_, _) => ClearGrouping();

        var listsGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto,*,Auto"),
            RowDefinitions = new RowDefinitions("Auto,*"),
            ColumnSpacing = 8,
            RowSpacing = 4
        };
        var availableLabel = new TextBlock { Text = language["XEventGroupingAvailable"], FontWeight = FontWeight.SemiBold };
        var selectedLabel = new TextBlock { Text = language["XEventGroupingSelected"], FontWeight = FontWeight.SemiBold };
        Grid.SetColumn(availableLabel, 0);
        Grid.SetColumn(selectedLabel, 2);
        Grid.SetRow(AvailableList, 1);
        Grid.SetColumn(AvailableList, 0);
        Grid.SetRow(GroupByList, 1);
        Grid.SetColumn(GroupByList, 2);

        var transferButtons = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Spacing = 6,
            Children = { _addGroupButton, _removeGroupButton }
        };
        Grid.SetRow(transferButtons, 1);
        Grid.SetColumn(transferButtons, 1);

        var orderButtons = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Top,
            Spacing = 6,
            Children = { _moveUpButton, _moveDownButton, clearButton }
        };
        Grid.SetRow(orderButtons, 1);
        Grid.SetColumn(orderButtons, 3);

        listsGrid.Children.Add(availableLabel);
        listsGrid.Children.Add(selectedLabel);
        listsGrid.Children.Add(AvailableList);
        listsGrid.Children.Add(transferButtons);
        listsGrid.Children.Add(GroupByList);
        listsGrid.Children.Add(orderButtons);

        // Aggregations section
        FunctionBox = new ComboBox
        {
            Name = "XEventAggregationFunctionBox",
            Width = 100,
            ItemsSource = AggregateFunctions.Select(f => f.Label).ToArray(),
            SelectedIndex = 0
        };
        AutomationProperties.SetName(FunctionBox, language["XEventGroupingFunctionName"]);

        FieldBox = new ComboBox
        {
            Name = "XEventAggregationFieldBox",
            MinWidth = 180,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = _allColumns,
            SelectedItem = _allColumns.Contains("duration", StringComparer.Ordinal) ? "duration" : _allColumns.FirstOrDefault()
        };
        AutomationProperties.SetName(FieldBox, language["XEventGroupingFieldName"]);

        var addAggButton = new Button
        {
            Name = "XEventAddAggregationButton",
            Content = language["XEventGroupingAddAggregation"]
        };
        addAggButton.Click += (_, _) => AddAggregation();

        AggregationsList = new ListBox
        {
            Name = "XEventAggregationsList",
            Height = 84,
            ItemsSource = _aggregations
        };
        AutomationProperties.SetName(AggregationsList, language["XEventGroupingAggregationsHeading"]);

        _removeAggButton = new Button
        {
            Name = "XEventRemoveAggregationButton",
            Content = language["XEventGroupingRemoveAggregation"],
            VerticalAlignment = VerticalAlignment.Top
        };
        _removeAggButton.Click += (_, _) => RemoveAggregation();

        var aggControls = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
            ColumnSpacing = 6
        };
        Grid.SetColumn(FunctionBox, 0);
        Grid.SetColumn(FieldBox, 1);
        Grid.SetColumn(addAggButton, 2);
        aggControls.Children.Add(FunctionBox);
        aggControls.Children.Add(FieldBox);
        aggControls.Children.Add(addAggButton);

        var aggRow = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            ColumnSpacing = 6
        };
        Grid.SetColumn(AggregationsList, 0);
        Grid.SetColumn(_removeAggButton, 1);
        aggRow.Children.Add(AggregationsList);
        aggRow.Children.Add(_removeAggButton);

        var aggSection = new StackPanel
        {
            Spacing = 6,
            Margin = new Thickness(0, 10, 0, 0),
            Children =
            {
                new TextBlock { Text = language["XEventGroupingAggregationsHeading"], FontWeight = FontWeight.SemiBold },
                aggControls,
                aggRow
            }
        };

        var okButton = new Button
        {
            Name = "XEventGroupingOkButton",
            Content = language["DialogOk"],
            IsDefault = true,
            MinWidth = 76
        };
        okButton.Click += (_, _) =>
        {
            ResultGrouping = _groupBy.Count == 0
                ? XEventGrouping.None
                : new XEventGrouping([.. _groupBy], [.. _aggregations]);
            Close(ResultGrouping);
        };

        var cancelButton = new Button
        {
            Name = "XEventGroupingCancelButton",
            Content = language["DialogCancel"],
            IsCancel = true,
            MinWidth = 76
        };
        cancelButton.Click += (_, _) => Close(null);

        var footer = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Margin = new Thickness(0, 10, 0, 0),
            Children = { okButton, cancelButton }
        };

        var root = new DockPanel { Margin = new Thickness(12), LastChildFill = true };
        DockPanel.SetDock(footer, Avalonia.Controls.Dock.Bottom);
        DockPanel.SetDock(aggSection, Avalonia.Controls.Dock.Bottom);
        root.Children.Add(footer);
        root.Children.Add(aggSection);
        root.Children.Add(listsGrid);
        Content = root;

        AvailableList.SelectionChanged += (_, _) => UpdateButtons();
        GroupByList.SelectionChanged += (_, _) => UpdateButtons();
        AggregationsList.SelectionChanged += (_, _) => UpdateButtons();
        UpdateButtons();
    }

    public XEventGrouping? ResultGrouping { get; private set; }

    internal ListBox AvailableList { get; }
    internal ListBox GroupByList { get; }
    internal ComboBox FunctionBox { get; }
    internal ComboBox FieldBox { get; }
    internal ListBox AggregationsList { get; }

    private void PopulateAvailable()
    {
        _available.Clear();
        var selected = new HashSet<string>(_groupBy, StringComparer.Ordinal);
        foreach (var col in _allColumns)
        {
            if (!selected.Contains(col))
                _available.Add(col);
        }
    }

    private void AddGroupColumn()
    {
        if (AvailableList.SelectedItem is not string col)
            return;
        _available.Remove(col);
        if (!_groupBy.Contains(col, StringComparer.Ordinal))
            _groupBy.Add(col);
        UpdateButtons();
    }

    private void RemoveGroupColumn()
    {
        if (GroupByList.SelectedItem is not string col)
            return;
        _groupBy.Remove(col);
        if (!_available.Contains(col, StringComparer.Ordinal))
            _available.Add(col);
        UpdateButtons();
    }

    private void MoveGroupColumn(int delta)
    {
        var index = GroupByList.SelectedIndex;
        var target = index + delta;
        if (index < 0 || target < 0 || target >= _groupBy.Count)
            return;
        var item = _groupBy[index];
        _groupBy.RemoveAt(index);
        _groupBy.Insert(target, item);
        GroupByList.SelectedIndex = target;
        UpdateButtons();
    }

    private void ClearGrouping()
    {
        _groupBy.Clear();
        _aggregations.Clear();
        PopulateAvailable();
        UpdateButtons();
    }

    private void AddAggregation()
    {
        if (FieldBox.SelectedItem is not string field || string.IsNullOrWhiteSpace(field))
            return;
        var index = Math.Clamp(FunctionBox.SelectedIndex, 0, AggregateFunctions.Length - 1);
        var aggregation = new XEventAggregation(AggregateFunctions[index].Function, field);
        if (!_aggregations.Contains(aggregation))
            _aggregations.Add(aggregation);
        UpdateButtons();
    }

    private void RemoveAggregation()
    {
        if (AggregationsList.SelectedItem is XEventAggregation selected)
            _aggregations.Remove(selected);
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        _addGroupButton.IsEnabled = AvailableList.SelectedItem != null;
        _removeGroupButton.IsEnabled = GroupByList.SelectedItem != null;
        _moveUpButton.IsEnabled = GroupByList.SelectedIndex > 0;
        _moveDownButton.IsEnabled = GroupByList.SelectedIndex >= 0 && GroupByList.SelectedIndex < _groupBy.Count - 1;
        _removeAggButton.IsEnabled = AggregationsList.SelectedItem != null;
    }
}
