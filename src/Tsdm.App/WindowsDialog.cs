using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Dock.Model.Avalonia.Controls;
using Tsdm.Core;

namespace Tsdm.App;

internal sealed record WindowsDialogEntry(Document Document, WindowDocumentItem Item);

/// <summary>Modal dialog for Window ▸ Windows... listing all open documents with Activate, Save and Close Window(s) (SH-002 §6).</summary>
internal sealed class WindowsDialog : Window
{
    private sealed record RowModel(Document Document, WindowDocumentItem Item, string DisplayName, string FullTooltip);

    private readonly Localizer _language;
    private readonly Func<IReadOnlyList<WindowsDialogEntry>> _getEntries;
    private readonly Action<Document> _activate;
    private readonly Func<Document, Task<bool>> _saveAsync;
    private readonly Func<Document, Task<bool>> _closeAsync;

    private readonly ListBox _list;
    private readonly Button _activateButton;
    private readonly Button _saveButton;
    private readonly Button _closeButton;
    private readonly Button _okButton;

    private WindowDocumentSortColumn _sortColumn = WindowDocumentSortColumn.None;
    private bool _sortDescending;
    private bool _isBusy;

    internal WindowsDialog(
        Localizer language,
        Func<IReadOnlyList<WindowsDialogEntry>> getEntries,
        Action<Document> activate,
        Func<Document, Task<bool>> saveAsync,
        Func<Document, Task<bool>> closeAsync)
    {
        _language = language;
        _getEntries = getEntries;
        _activate = activate;
        _saveAsync = saveAsync;
        _closeAsync = closeAsync;

        Name = "WindowsDialog";
        Width = 600;
        Height = 360;
        MinWidth = 460;
        MinHeight = 260;
        CanResize = true;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        this.Bind(TitleProperty, LocExtension.Bind(language, "WindowsDialogTitle"));
        this.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "WindowsDialogTitle"));

        var headerGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("2*,3*"),
            ColumnSpacing = 8,
            Margin = new Thickness(8, 0)
        };
        var nameHeader = CreateHeaderButton("SortByName", "WindowsDialogColumnName", WindowDocumentSortColumn.Name);
        var pathHeader = CreateHeaderButton("SortByPath", "WindowsDialogColumnPath", WindowDocumentSortColumn.Path);
        Grid.SetColumn(nameHeader, 0);
        Grid.SetColumn(pathHeader, 1);
        headerGrid.Children.Add(nameHeader);
        headerGrid.Children.Add(pathHeader);

        var headerBorder = new Border
        {
            BorderThickness = new Thickness(0, 0, 0, 1),
            Child = headerGrid
        };
        headerBorder.Bind(Border.BackgroundProperty, new DynamicResourceExtension("HeaderBrush"));
        headerBorder.Bind(Border.BorderBrushProperty, new DynamicResourceExtension("BorderBrush"));
        DockPanel.SetDock(headerBorder, Avalonia.Controls.Dock.Top);

        _list = new ListBox
        {
            Name = "WindowsDocumentList",
            SelectionMode = SelectionMode.Multiple,
            BorderThickness = new Thickness(0),
            ItemTemplate = new FuncDataTemplate<RowModel>((row, _) =>
            {
                var rowGrid = new Grid
                {
                    ColumnDefinitions = new ColumnDefinitions("2*,3*"),
                    ColumnSpacing = 8
                };
                if (row != null)
                {
                    var nameBlock = new TextBlock
                    {
                        Text = row.DisplayName,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    ToolTip.SetTip(nameBlock, row.FullTooltip);

                    var pathBlock = new TextBlock
                    {
                        Text = row.Item.Path,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    if (!string.IsNullOrEmpty(row.Item.Path))
                        ToolTip.SetTip(pathBlock, row.Item.Path);

                    Grid.SetColumn(nameBlock, 0);
                    Grid.SetColumn(pathBlock, 1);
                    rowGrid.Children.Add(nameBlock);
                    rowGrid.Children.Add(pathBlock);
                }
                return rowGrid;
            })
        };
        _list.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "WindowsDialogListName"));
        _list.SelectionChanged += (_, _) => UpdateButtons();
        _list.DoubleTapped += OnListDoubleTapped;

        var listPane = new DockPanel();
        listPane.Children.Add(headerBorder);
        listPane.Children.Add(_list);

        var listBorder = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(3),
            ClipToBounds = true,
            Child = listPane
        };
        listBorder.Bind(Border.BorderBrushProperty, new DynamicResourceExtension("BorderBrush"));

        _activateButton = CreateActionButton("Activate", "WindowsDialogActivate", isDefault: true, isAccent: true);
        _activateButton.Click += (_, _) => ActivateSelected();

        _saveButton = CreateActionButton("Save", "WindowsDialogSave");
        _saveButton.Click += async (_, _) => await SaveSelectedAsync();

        _closeButton = CreateActionButton("CloseWindows", "WindowsDialogCloseWindows");
        _closeButton.Click += async (_, _) => await CloseSelectedAsync();

        var topActions = new StackPanel
        {
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Top,
            Children = { _activateButton, _saveButton, _closeButton }
        };

        _okButton = CreateActionButton("Ok", "WindowsDialogOk", isCancel: true);
        _okButton.VerticalAlignment = VerticalAlignment.Bottom;
        _okButton.Click += (_, _) => Close();

        var root = new Grid
        {
            Margin = new Thickness(16),
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            RowDefinitions = new RowDefinitions("*,Auto"),
            ColumnSpacing = 12,
            RowSpacing = 12
        };

        Grid.SetRow(listBorder, 0);
        Grid.SetRowSpan(listBorder, 2);
        Grid.SetColumn(listBorder, 0);
        root.Children.Add(listBorder);

        Grid.SetRow(topActions, 0);
        Grid.SetColumn(topActions, 1);
        root.Children.Add(topActions);

        Grid.SetRow(_okButton, 1);
        Grid.SetColumn(_okButton, 1);
        root.Children.Add(_okButton);

        Content = root;

        RefreshList(preserveSelection: false, preferredIndex: null);
    }

    private Button CreateHeaderButton(string name, string resourceKey, WindowDocumentSortColumn column)
    {
        var button = new Button
        {
            Name = name,
            BorderThickness = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(4, 6),
            FontWeight = FontWeight.SemiBold
        };
        button.Bind(BackgroundProperty, new DynamicResourceExtension("HeaderBrush"));
        button.Bind(ContentControl.ContentProperty, LocExtension.Bind(_language, resourceKey));
        button.Click += (_, _) => ToggleSort(column);
        return button;
    }

    private Button CreateActionButton(string name, string resourceKey, bool isDefault = false, bool isCancel = false, bool isAccent = false)
    {
        var button = new Button
        {
            Name = name,
            MinWidth = 124,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            IsDefault = isDefault,
            IsCancel = isCancel
        };
        if (isAccent)
            button.Classes.Add("accent");
        button.Bind(ContentControl.ContentProperty, LocExtension.Bind(_language, resourceKey));
        return button;
    }

    private void ToggleSort(WindowDocumentSortColumn column)
    {
        if (_sortColumn == column)
            _sortDescending = !_sortDescending;
        else
        {
            _sortColumn = column;
            _sortDescending = false;
        }
        RefreshList(preserveSelection: true, preferredIndex: null);
    }

    private void RefreshList(bool preserveSelection, int? preferredIndex)
    {
        var selectedDocs = preserveSelection
            ? GetSelectedRows().Select(row => row.Document).ToHashSet()
            : null;

        var entries = _getEntries();
        var byId = entries.ToDictionary(e => e.Item.Id, StringComparer.Ordinal);
        var sortedItems = WindowDocumentList.SortDialogItems(
            entries.Select(e => e.Item).ToArray(),
            _sortColumn,
            _sortDescending);

        var rows = new List<RowModel>(sortedItems.Count);
        foreach (var item in sortedItems)
        {
            if (!byId.TryGetValue(item.Id, out var entry))
                continue;
            var displayName = item.IsModified && !item.Name.EndsWith("*", StringComparison.Ordinal)
                ? _language.Format("ModifiedDocumentName", item.Name)
                : item.Name;
            var tooltip = string.IsNullOrEmpty(item.Path) ? displayName : $"{displayName}\n{item.Path}";
            rows.Add(new RowModel(entry.Document, item, displayName, tooltip));
        }

        _list.ItemsSource = rows;
        _list.SelectedItems?.Clear();

        if (rows.Count > 0)
        {
            if (selectedDocs is { Count: > 0 })
            {
                foreach (var row in rows)
                {
                    if (selectedDocs.Contains(row.Document))
                        _list.SelectedItems?.Add(row);
                }
            }

            if ((_list.SelectedItems?.Count ?? 0) == 0)
            {
                RowModel? fallback = null;
                if (preferredIndex is { } index)
                    fallback = rows[Math.Clamp(index, 0, rows.Count - 1)];
                else
                    fallback = rows.FirstOrDefault(r => r.Item.IsActive) ?? rows[0];
                _list.SelectedItems?.Add(fallback);
            }
        }

        UpdateButtons();
    }

    private IReadOnlyList<RowModel> GetSelectedRows() =>
        _list.SelectedItems?.OfType<RowModel>().ToArray() ?? [];

    private void UpdateButtons()
    {
        var selectedItems = GetSelectedRows().Select(r => r.Item).ToArray();
        var state = WindowDocumentList.ComputeButtonState(selectedItems);
        _activateButton.IsEnabled = !_isBusy && state.CanActivate;
        _saveButton.IsEnabled = !_isBusy && state.CanSave;
        _closeButton.IsEnabled = !_isBusy && state.CanClose;
        _okButton.IsEnabled = !_isBusy;
    }

    private void OnListDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (!_isBusy && GetSelectedRows().Count == 1)
            ActivateSelected();
    }

    private void ActivateSelected()
    {
        var selected = GetSelectedRows();
        if (selected.Count != 1)
            return;
        _activate(selected[0].Document);
        Close();
    }

    private async Task SaveSelectedAsync()
    {
        if (_isBusy)
            return;
        var targets = GetSelectedRows().Where(r => r.Item.CanSave).ToArray();
        if (targets.Length == 0)
            return;

        _isBusy = true;
        UpdateButtons();
        try
        {
            foreach (var row in targets)
            {
                var saved = await _saveAsync(row.Document);
                if (!saved)
                    break;
            }
        }
        finally
        {
            _isBusy = false;
            RefreshList(preserveSelection: true, preferredIndex: null);
        }
    }

    private async Task CloseSelectedAsync()
    {
        if (_isBusy)
            return;
        var targets = GetSelectedRows();
        if (targets.Count == 0)
            return;

        var firstSelectedIndex = _list.SelectedIndex;
        _isBusy = true;
        UpdateButtons();
        try
        {
            foreach (var row in targets)
                await _closeAsync(row.Document);
        }
        finally
        {
            _isBusy = false;
            RefreshList(preserveSelection: true, preferredIndex: firstSelectedIndex >= 0 ? firstSelectedIndex : 0);
        }
    }
}
