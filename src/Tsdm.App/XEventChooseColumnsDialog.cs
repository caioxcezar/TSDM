using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Modal Choose Columns dialog for the XEvent Profiler viewer: Available / Selected lists
/// with move and order buttons, plus a Merge Columns section (P2-014 §5).</summary>
internal sealed class XEventChooseColumnsDialog : Window
{
    private readonly Localizer _language;
    private readonly IReadOnlyList<string> _defaultColumns;
    private readonly IReadOnlyList<string> _allKnownColumns;
    private readonly ObservableCollection<string> _available = [];
    private readonly ObservableCollection<string> _selected = [];
    private readonly ObservableCollection<XEventMergedColumn> _merged = [];
    private readonly Button _okButton;
    private readonly Button _moveUpButton;
    private readonly Button _moveDownButton;
    private readonly Button _removeButton;
    private readonly Button _addButton;
    private readonly Button _removeMergeButton;

    public XEventChooseColumnsDialog(
        Localizer language,
        IReadOnlyList<string> defaultColumns,
        IReadOnlyList<string> allKnownColumns,
        XEventColumnLayout currentLayout)
    {
        ArgumentNullException.ThrowIfNull(language);
        ArgumentNullException.ThrowIfNull(defaultColumns);
        ArgumentNullException.ThrowIfNull(allKnownColumns);
        ArgumentNullException.ThrowIfNull(currentLayout);

        _language = language;
        _defaultColumns = defaultColumns;
        _allKnownColumns = allKnownColumns;

        Name = "XEventChooseColumnsDialog";
        Width = 640;
        Height = 520;
        MinWidth = 520;
        MinHeight = 420;
        CanResize = true;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Title = language["XEventChooseColumnsDialogTitle"];

        foreach (var col in currentLayout.SelectedColumns)
            _selected.Add(col);
        foreach (var merged in currentLayout.MergedColumns)
            _merged.Add(merged);
        PopulateAvailable();

        AvailableList = new ListBox
        {
            Name = "XEventAvailableColumnsList",
            ItemsSource = _available,
            SelectionMode = SelectionMode.Multiple
        };
        AutomationProperties.SetName(AvailableList, language["XEventChooseColumnsAvailable"]);
        AvailableList.DoubleTapped += (_, _) => AddSelected();

        SelectedList = new ListBox
        {
            Name = "XEventSelectedColumnsList",
            ItemsSource = _selected,
            SelectionMode = SelectionMode.Multiple
        };
        AutomationProperties.SetName(SelectedList, language["XEventChooseColumnsSelected"]);
        SelectedList.DoubleTapped += (_, _) => RemoveSelected();

        _addButton = new Button { Name = "XEventColumnsAddButton", Content = ">", MinWidth = 40, HorizontalContentAlignment = HorizontalAlignment.Center };
        AutomationProperties.SetName(_addButton, language["XEventChooseColumnsAddName"]);
        _addButton.Click += (_, _) => AddSelected();

        _removeButton = new Button { Name = "XEventColumnsRemoveButton", Content = "<", MinWidth = 40, HorizontalContentAlignment = HorizontalAlignment.Center };
        AutomationProperties.SetName(_removeButton, language["XEventChooseColumnsRemoveName"]);
        _removeButton.Click += (_, _) => RemoveSelected();

        var addAllButton = new Button { Name = "XEventColumnsAddAllButton", Content = ">>", MinWidth = 40, HorizontalContentAlignment = HorizontalAlignment.Center };
        AutomationProperties.SetName(addAllButton, language["XEventChooseColumnsAddAllName"]);
        addAllButton.Click += (_, _) => AddAll();

        _moveUpButton = new Button { Name = "XEventColumnsMoveUpButton", Content = language["XEventChooseColumnsMoveUp"], MinWidth = 88 };
        _moveUpButton.Click += (_, _) => MoveSelected(-1);

        _moveDownButton = new Button { Name = "XEventColumnsMoveDownButton", Content = language["XEventChooseColumnsMoveDown"], MinWidth = 88 };
        _moveDownButton.Click += (_, _) => MoveSelected(1);

        var resetButton = new Button { Name = "XEventColumnsResetButton", Content = language["XEventChooseColumnsReset"], MinWidth = 88 };
        resetButton.Click += (_, _) => ResetDefaults();

        var listsGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto,*,Auto"),
            RowDefinitions = new RowDefinitions("Auto,*"),
            ColumnSpacing = 8,
            RowSpacing = 4
        };
        var availableLabel = new TextBlock { Text = language["XEventChooseColumnsAvailable"], FontWeight = FontWeight.SemiBold };
        var selectedLabel = new TextBlock { Text = language["XEventChooseColumnsSelected"], FontWeight = FontWeight.SemiBold };
        Grid.SetColumn(availableLabel, 0);
        Grid.SetColumn(selectedLabel, 2);
        Grid.SetRow(AvailableList, 1);
        Grid.SetColumn(AvailableList, 0);
        Grid.SetRow(SelectedList, 1);
        Grid.SetColumn(SelectedList, 2);

        var transferButtons = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Spacing = 6,
            Children = { _addButton, _removeButton, addAllButton }
        };
        Grid.SetRow(transferButtons, 1);
        Grid.SetColumn(transferButtons, 1);

        var orderButtons = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Top,
            Spacing = 6,
            Children = { _moveUpButton, _moveDownButton, resetButton }
        };
        Grid.SetRow(orderButtons, 1);
        Grid.SetColumn(orderButtons, 3);

        listsGrid.Children.Add(availableLabel);
        listsGrid.Children.Add(selectedLabel);
        listsGrid.Children.Add(AvailableList);
        listsGrid.Children.Add(transferButtons);
        listsGrid.Children.Add(SelectedList);
        listsGrid.Children.Add(orderButtons);

        // Merge columns section (P2-014 §5)
        MergeNameInput = new TextBox
        {
            Name = "XEventMergeColumnNameInput",
            PlaceholderText = language["XEventChooseColumnsMergeNamePlaceholder"],
            Width = 180
        };
        AutomationProperties.SetName(MergeNameInput, language["XEventChooseColumnsMergeNamePlaceholder"]);

        MergeSourceInput = new TextBox
        {
            Name = "XEventMergeColumnSourcesInput",
            PlaceholderText = "batch_text, statement",
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        AutomationProperties.SetName(MergeSourceInput, language["XEventChooseColumnsMergeSourcesName"]);

        var mergeButton = new Button
        {
            Name = "XEventColumnsMergeButton",
            Content = language["XEventChooseColumnsMergeButton"]
        };
        mergeButton.Click += (_, _) => CreateMergedColumn();

        MergedList = new ListBox
        {
            Name = "XEventMergedColumnsList",
            Height = 76,
            ItemsSource = _merged
        };
        AutomationProperties.SetName(MergedList, language["XEventChooseColumnsMergeHeading"]);

        _removeMergeButton = new Button
        {
            Name = "XEventRemoveMergeButton",
            Content = language["XEventChooseColumnsRemoveMerge"],
            VerticalAlignment = VerticalAlignment.Top
        };
        _removeMergeButton.Click += (_, _) => RemoveSelectedMerge();

        var mergeControls = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
            ColumnSpacing = 6
        };
        Grid.SetColumn(MergeNameInput, 0);
        Grid.SetColumn(MergeSourceInput, 1);
        Grid.SetColumn(mergeButton, 2);
        mergeControls.Children.Add(MergeNameInput);
        mergeControls.Children.Add(MergeSourceInput);
        mergeControls.Children.Add(mergeButton);

        var mergedRow = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            ColumnSpacing = 6
        };
        Grid.SetColumn(MergedList, 0);
        Grid.SetColumn(_removeMergeButton, 1);
        mergedRow.Children.Add(MergedList);
        mergedRow.Children.Add(_removeMergeButton);

        var mergeSection = new StackPanel
        {
            Spacing = 6,
            Margin = new Thickness(0, 10, 0, 0),
            Children =
            {
                new TextBlock { Text = language["XEventChooseColumnsMergeHeading"], FontWeight = FontWeight.SemiBold },
                mergeControls,
                mergedRow
            }
        };

        _okButton = new Button
        {
            Name = "XEventChooseColumnsOkButton",
            Content = language["DialogOk"],
            IsDefault = true,
            MinWidth = 76
        };
        _okButton.Click += (_, _) =>
        {
            ResultLayout = new XEventColumnLayout([.. _selected], [.. _merged]);
            Close(ResultLayout);
        };

        var cancelButton = new Button
        {
            Name = "XEventChooseColumnsCancelButton",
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
            Children = { _okButton, cancelButton }
        };

        var root = new DockPanel { Margin = new Thickness(12), LastChildFill = true };
        DockPanel.SetDock(footer, Avalonia.Controls.Dock.Bottom);
        DockPanel.SetDock(mergeSection, Avalonia.Controls.Dock.Bottom);
        root.Children.Add(footer);
        root.Children.Add(mergeSection);
        root.Children.Add(listsGrid);
        Content = root;

        AvailableList.SelectionChanged += (_, _) => UpdateButtons();
        SelectedList.SelectionChanged += (_, _) => UpdateButtons();
        MergedList.SelectionChanged += (_, _) => UpdateButtons();
        UpdateButtons();
    }

    public XEventColumnLayout? ResultLayout { get; private set; }

    internal ListBox AvailableList { get; }
    internal ListBox SelectedList { get; }
    internal ListBox MergedList { get; }
    internal TextBox MergeNameInput { get; }
    internal TextBox MergeSourceInput { get; }

    private void PopulateAvailable()
    {
        _available.Clear();
        var selectedSet = new HashSet<string>(_selected, StringComparer.Ordinal);
        foreach (var col in _allKnownColumns)
        {
            if (!selectedSet.Contains(col))
                _available.Add(col);
        }
        foreach (var merged in _merged)
        {
            if (!selectedSet.Contains(merged.Name) && !_available.Contains(merged.Name, StringComparer.Ordinal))
                _available.Add(merged.Name);
        }
    }

    private void AddSelected()
    {
        var items = AvailableList.SelectedItems?.Cast<string>().ToArray() ?? [];
        if (items.Length == 0)
            return;
        foreach (var item in items)
        {
            _available.Remove(item);
            if (!_selected.Contains(item, StringComparer.Ordinal))
                _selected.Add(item);
        }
        UpdateButtons();
    }

    private void RemoveSelected()
    {
        var items = SelectedList.SelectedItems?.Cast<string>().ToArray() ?? [];
        if (items.Length == 0 || _selected.Count - items.Length < 1)
            return;
        foreach (var item in items)
        {
            _selected.Remove(item);
            if (!_available.Contains(item, StringComparer.Ordinal))
                _available.Add(item);
        }
        UpdateButtons();
    }

    private void AddAll()
    {
        foreach (var item in _available.ToArray())
        {
            _available.Remove(item);
            if (!_selected.Contains(item, StringComparer.Ordinal))
                _selected.Add(item);
        }
        UpdateButtons();
    }

    private void MoveSelected(int delta)
    {
        var index = SelectedList.SelectedIndex;
        var target = index + delta;
        if (index < 0 || target < 0 || target >= _selected.Count)
            return;
        var item = _selected[index];
        _selected.RemoveAt(index);
        _selected.Insert(target, item);
        SelectedList.SelectedIndex = target;
        UpdateButtons();
    }

    private void ResetDefaults()
    {
        _selected.Clear();
        foreach (var col in _defaultColumns)
            _selected.Add(col);
        PopulateAvailable();
        UpdateButtons();
    }

    private void CreateMergedColumn()
    {
        var name = MergeNameInput.Text?.Trim();
        var sources = (MergeSourceInput.Text ?? string.Empty)
            .Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (string.IsNullOrWhiteSpace(name) || sources.Length < 2)
            return;

        var existing = _merged.FirstOrDefault(m => string.Equals(m.Name, name, StringComparison.Ordinal));
        if (existing != null)
            _merged.Remove(existing);

        var merged = new XEventMergedColumn(name, sources);
        _merged.Add(merged);
        _available.Remove(name);
        if (!_selected.Contains(name, StringComparer.Ordinal))
            _selected.Add(name);
        MergeNameInput.Text = string.Empty;
        MergeSourceInput.Text = string.Empty;
        UpdateButtons();
    }

    private void RemoveSelectedMerge()
    {
        if (MergedList.SelectedItem is not XEventMergedColumn selected)
            return;
        _merged.Remove(selected);
        _available.Remove(selected.Name);
        if (_selected.Count > 1)
            _selected.Remove(selected.Name);
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        _addButton.IsEnabled = (AvailableList.SelectedItems?.Count ?? 0) > 0;
        var selectedCount = SelectedList.SelectedItems?.Count ?? 0;
        _removeButton.IsEnabled = selectedCount > 0 && _selected.Count - selectedCount >= 1;
        _moveUpButton.IsEnabled = SelectedList.SelectedIndex > 0;
        _moveDownButton.IsEnabled = SelectedList.SelectedIndex >= 0 && SelectedList.SelectedIndex < _selected.Count - 1;
        _removeMergeButton.IsEnabled = MergedList.SelectedItem != null;
        _okButton.IsEnabled = _selected.Count > 0;
    }
}
