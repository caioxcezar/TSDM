using System.ComponentModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.VisualTree;
using Tsdm.Core;
using DockSide = Avalonia.Controls.Dock;

namespace Tsdm.App;

/// <summary>Object Explorer Details document: toolbar, path bar, the list of the current folder's
/// children and the property pane (OE-008 §4, §5, §7).</summary>
internal sealed partial class ObjectExplorerDetailsView : DockPanel
{
    private readonly Localizer _language;
    private readonly CommandRegistry _commands;
    private readonly ContextMenu _headerMenu;
    private bool _syncingSelection;

    public ObjectExplorerDetailsView(Localizer language, CommandRegistry commands, ObjectExplorerDetailsModel model)
    {
        _language = language;
        _commands = commands;
        Model = model;
        Name = "ObjectExplorerDetailsView";

        BackButton = CreateTextButton("ObjectExplorerDetailsBack", "ObjectExplorerDetailsBack", () => Model.GoBack());
        ForwardButton = CreateTextButton("ObjectExplorerDetailsForward", "ObjectExplorerDetailsForward", () => Model.GoForward());
        UpButton = CreateIconButton("ObjectExplorerDetailsUp", "ObjectExplorerDetailsUp",
            "M8,13 V3 M3.5,7.5 L8,3 L12.5,7.5", () => Model.GoUp());
        SynchronizeButton = CreateIconButton("ObjectExplorerDetailsSynchronize", "ObjectExplorerDetailsSynchronize",
            "M2,5.5 H13 M10,2.5 L13,5.5 L10,8.5 M14,10.5 H3 M6,7.5 L3,10.5 L6,13.5", () => Synchronize());
        FilterButton = CreateIconButton("ObjectExplorerDetailsFilter", "ObjectExplorerFilter",
            "M2,3 H14 L9.5,8.5 V13 L6.5,11.5 V8.5 Z", OpenFilter);
        RefreshButton = CreateIconButton("ObjectExplorerDetailsRefresh", "ObjectExplorerRefresh",
            "M12.5,6.5 A4.8,4.8 0 1 0 12.2,10.5 M12.5,3 V6.5 H9", () => _ = Model.RefreshAsync());

        var toolbarItems = new StackPanel
        {
            Name = "ObjectExplorerDetailsToolbar",
            Orientation = Orientation.Horizontal,
            Spacing = 2,
            Children = { BackButton, ForwardButton, UpButton, SynchronizeButton, FilterButton, RefreshButton }
        };
        toolbarItems.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ObjectExplorerDetailsToolbar"));
        var toolbar = new Border { Classes = { "toolbar", "explorerToolbar" }, Child = toolbarItems };
        SetDock(toolbar, DockSide.Top);
        Children.Add(toolbar);

        PathBar = new TextBox
        {
            Name = "ObjectExplorerDetailsPath",
            IsReadOnly = true,
            BorderThickness = new Thickness(0),
            Margin = new Thickness(0, 0, 0, 1)
        };
        PathBar.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ObjectExplorerDetailsPathName"));
        SetDock(PathBar, DockSide.Top);
        Children.Add(PathBar);

        Header = new StackPanel { Name = "ObjectExplorerDetailsHeader", Orientation = Orientation.Horizontal };
        var header = new Border { Classes = { "toolbar" }, Child = Header };
        _headerMenu = new ContextMenu();
        header.ContextMenu = _headerMenu;
        SetDock(header, DockSide.Top);

        List = new ListBox
        {
            Name = "ObjectExplorerDetailsList",
            Focusable = true,
            SelectionMode = SelectionMode.Multiple,
            ItemsSource = model.Items,
            ItemTemplate = CreateRowTemplate()
        };
        ScrollViewer.SetHorizontalScrollBarVisibility(List, Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled);
        List.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ObjectExplorerDetailsListName"));
        List.SelectionChanged += (_, _) =>
        {
            if (_syncingSelection)
                return;
            _syncingSelection = true;
            try
            {
                Model.SelectItems(List.SelectedItems?.OfType<ObjectExplorerNode>() ?? []);
            }
            finally
            {
                _syncingSelection = false;
            }
        };
        List.DoubleTapped += (_, args) =>
        {
            if (args.Source is Visual source &&
                source.FindAncestorOfType<ListBoxItem>(includeSelf: true)?.DataContext is ObjectExplorerNode node)
            {
                OpenItem(node);
                args.Handled = true;
            }
        };
        var grid = new DockPanel { Children = { header, List } };
        var listArea = new ScrollViewer
        {
            Content = grid,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled
        };
        PaneSplitter = new GridSplitter
        {
            Name = "ObjectExplorerDetailsPaneSplitter",
            Height = 4,
            Focusable = true,
            ResizeDirection = GridResizeDirection.Rows,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        PaneSplitter.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ObjectExplorerDetailsPaneSplitterName"));
        PropertyPane = CreatePropertyPane(out var paneIcon, out var paneTitle, out var paneSummary, out var paneCopy, out var propertyList);
        PaneIcon = paneIcon;
        PaneTitle = paneTitle;
        PaneSummary = paneSummary;
        PaneCopyButton = paneCopy;
        PropertyList = propertyList;
        Grid.SetRow(PaneSplitter, 1);
        Grid.SetRow(PropertyPane, 2);
        Children.Add(new Grid
        {
            RowDefinitions =
            {
                new RowDefinition(GridLength.Star) { MinHeight = 40 },
                new RowDefinition(GridLength.Auto),
                new RowDefinition(new GridLength(DefaultPaneHeight)) { MinHeight = 24 }
            },
            Children = { listArea, PaneSplitter, PropertyPane }
        });

        var viewScope = CreateViewCommandScope();
        var listScope = CreateViewCommandScope();
        listScope.Register("DefaultAction", () =>
        {
            if (Model.SelectedItem is { } item)
                OpenItem(item);
        }, () => Model.SelectedItem != null);
        List.SetValue(MainWindow.CommandScopeProperty, listScope);
        SetValue(MainWindow.CommandScopeProperty, viewScope);
        SetValue(MainWindow.KeyScopeProperty, KeyBindingScopes.ObjectExplorerDetails);

        Model.PropertyChanged += OnModelPropertyChanged;
        Model.ViewChanged += OnModelViewChanged;
        Model.Items.CollectionChanged += OnItemsChanged;
        language.PropertyChanged += OnLanguageChanged;
        RebuildHeader();
        UpdateState();
        SyncListSelection();
        UpdatePane();
    }

    internal ObjectExplorerDetailsModel Model { get; }
    internal Button BackButton { get; }
    internal Button ForwardButton { get; }
    internal Button UpButton { get; }
    internal Button SynchronizeButton { get; }
    internal Button FilterButton { get; }
    internal Button RefreshButton { get; }
    internal TextBox PathBar { get; }
    internal ListBox List { get; }
    internal StackPanel Header { get; }

    /// <summary>Header width of a column; Name is wider so object names fit (OE-008 §4).</summary>
    internal static double ColumnWidth(string columnId) => columnId == ObjectExplorerDetailsColumns.Name ? 280 : 140;

    /// <summary>Moves keyboard focus to the list (F7 on an open tab).</summary>
    internal void FocusList()
    {
        if (List.IsAttachedToVisualTree())
            List.Focus();
        else
            List.Loaded += FocusWhenLoaded;

        void FocusWhenLoaded(object? sender, RoutedEventArgs args)
        {
            List.Loaded -= FocusWhenLoaded;
            List.Focus();
        }
    }

    /// <summary>Stops following the Object Explorer tree when the tab closes.</summary>
    internal void Close()
    {
        Model.PropertyChanged -= OnModelPropertyChanged;
        Model.ViewChanged -= OnModelViewChanged;
        Model.Items.CollectionChanged -= OnItemsChanged;
        _language.PropertyChanged -= OnLanguageChanged;
        Model.Dispose();
    }

    /// <summary>Drills into a folder, or runs a leaf's default action from the tree (OE-008 §7.2).</summary>
    private bool OpenItem(ObjectExplorerNode node)
    {
        if (Model.Open(node))
        {
            FocusList();
            return true;
        }

        if (ObjectExplorerContextMenuBuilder.GetDefaultAction(node) is not { } defaultAction)
            return false;
        Model.SelectedItem = node;
        Model.Synchronize();
        var command = _commands[defaultAction.CommandName];
        if (command.CanExecute(null))
            command.Execute(null);
        return true;
    }

    private bool Synchronize()
    {
        if (!Model.Synchronize())
            return false;
        _commands["ObjectExplorer"].Execute(null);
        return true;
    }

    private void OpenFilter()
    {
        if (Model.CurrentNode is not { } folder)
            return;
        Model.Explorer.SelectedNode = folder;
        var command = _commands["FilterObjectExplorer"];
        if (command.CanExecute(null))
            command.Execute(null);
    }

    private void OnModelPropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(ObjectExplorerDetailsModel.SelectedItem))
            SyncListSelection();
        else if (args.PropertyName == nameof(ObjectExplorerDetailsModel.PropertyPane))
            UpdatePane();
        UpdateState();
        _commands.Refresh();
    }

    private void OnLanguageChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == "Item[]")
        {
            UpdateState();
            RebuildHeader();
            UpdatePane();
        }
    }

    private void UpdateState()
    {
        BackButton.IsEnabled = Model.CanGoBack;
        ForwardButton.IsEnabled = Model.CanGoForward;
        UpButton.IsEnabled = Model.CanGoUp;
        SynchronizeButton.IsEnabled = Model.CanSynchronize;
        FilterButton.IsEnabled = Model.CanFilter;
        RefreshButton.IsEnabled = Model.CanRefresh;
        PathBar.Text = Model.IsLoading
            ? _language.Format("ObjectExplorerDetailsPathLoading", Model.PathText)
            : Model.PathText;
    }

    private void SyncListSelection()
    {
        if (_syncingSelection)
            return;
        _syncingSelection = true;
        try
        {
            if (Model.SelectedItem is { } selected)
            {
                List.SelectedItems?.Clear();
                List.SelectedItem = selected;
                foreach (var item in Model.SelectedItems)
                {
                    if (!ReferenceEquals(item, selected))
                        List.SelectedItems?.Add(item);
                }
                List.ScrollIntoView(selected);
            }
            else
            {
                List.SelectedItems?.Clear();
            }
        }
        finally
        {
            _syncingSelection = false;
        }
    }

    private CommandScope CreateViewCommandScope()
    {
        var scope = new CommandScope();
        scope.Register("ObjectExplorerDetailsBack", () => Model.GoBack(), () => Model.CanGoBack);
        scope.Register("ObjectExplorerDetailsForward", () => Model.GoForward(), () => Model.CanGoForward);
        scope.Register("ObjectExplorerDetailsUp", () => Model.GoUp(), () => Model.CanGoUp);
        scope.Register("ObjectExplorerDetailsSynchronize", () => Synchronize(), () => Model.CanSynchronize);
        scope.Register("Refresh", () => _ = Model.RefreshAsync(), () => Model.CanRefresh);
        scope.Register("NextPane", TogglePaneFocus);
        scope.Register("PreviousPane", TogglePaneFocus);
        return scope;
    }

    private Button CreateTextButton(string name, string key, Action action)
    {
        var button = new Button { Name = name, Classes = { "explorerToolButton" } };
        button.Bind(ContentControl.ContentProperty, LocExtension.Bind(_language, key));
        button.Bind(ToolTip.TipProperty, LocExtension.Bind(_language, key));
        button.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, key));
        button.Click += (_, _) => action();
        return button;
    }

    private Button CreateIconButton(string name, string tooltipKey, string geometry, Action action)
    {
        var button = new Button
        {
            Name = name,
            Classes = { "explorerToolButton" },
            Content = ObjectExplorerView.CreateStrokeIcon(geometry)
        };
        button.Bind(ToolTip.TipProperty, LocExtension.Bind(_language, tooltipKey));
        button.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, tooltipKey));
        button.Click += (_, _) => action();
        return button;
    }

    private void OnModelViewChanged(object? sender, EventArgs args)
    {
        RebuildHeader();
        // A new template makes the list rebuild its rows with the current columns and values.
        List.ItemTemplate = CreateRowTemplate();
        SyncListSelection();
    }

    /// <summary>One header button per visible column; a click sorts by it and an arrow shows the
    /// direction (OE-008 §7.3). Each header has the C-OED-HEADER context menu.</summary>
    private void RebuildHeader()
    {
        Header.Children.Clear();
        foreach (var column in Model.VisibleColumns)
        {
            var label = _language[column.LabelKey];
            var sorted = column.Id == Model.SortColumn;
            var text = new TextBlock
            {
                Text = sorted ? label + (Model.SortDescending ? "  \u25BC" : "  \u25B2") : label,
                FontWeight = Avalonia.Media.FontWeight.SemiBold,
                TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis
            };
            var button = new Button
            {
                Name = "ObjectExplorerDetailsHeader_" + column.Id,
                Classes = { "explorerToolButton" },
                Width = ColumnWidth(column.Id),
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Content = text,
                Tag = column.Id
            };
            AutomationProperties.SetName(button, sorted
                ? _language.Format(Model.SortDescending ? "ObjectExplorerDetailsHeaderSortedDescending" : "ObjectExplorerDetailsHeaderSortedAscending", label)
                : label);
            var columnId = column.Id;
            button.Click += (_, _) => Model.ToggleSort(columnId);
            var menu = new ContextMenu();
            FillHeaderMenu(menu, columnId);
            button.ContextMenu = menu;
            Header.Children.Add(button);
        }
        FillHeaderMenu(_headerMenu, ObjectExplorerDetailsColumns.Name);
    }

    /// <summary>C-OED-HEADER: Sort Ascending, Sort Descending, the column check list (Name checked and
    /// disabled), Reset View (OE-008 §6).</summary>
    internal void FillHeaderMenu(ContextMenu menu, string columnId)
    {
        menu.Items.Clear();
        var ascending = CreateMenuItem("ObjectExplorerDetailsSortAscending", () => Model.Sort(columnId, descending: false));
        ascending.Name = "ObjectExplorerDetailsSortAscending";
        var descending = CreateMenuItem("ObjectExplorerDetailsSortDescending", () => Model.Sort(columnId, descending: true));
        descending.Name = "ObjectExplorerDetailsSortDescending";
        menu.Items.Add(ascending);
        menu.Items.Add(descending);
        menu.Items.Add(new Separator());
        foreach (var column in Model.AvailableColumns)
        {
            var id = column.Id;
            var visible = Model.IsColumnVisible(id);
            var item = new MenuItem
            {
                Name = "ObjectExplorerDetailsColumnToggle_" + id,
                Header = _language[column.LabelKey],
                ToggleType = MenuItemToggleType.CheckBox,
                IsChecked = visible,
                IsEnabled = id != ObjectExplorerDetailsColumns.Name
            };
            item.Click += (_, _) => Model.SetColumnVisible(id, !visible);
            menu.Items.Add(item);
        }
        menu.Items.Add(new Separator());
        var reset = CreateMenuItem("ObjectExplorerDetailsResetView", Model.ResetView);
        reset.Name = "ObjectExplorerDetailsResetView";
        menu.Items.Add(reset);
    }

    private MenuItem CreateMenuItem(string key, Action action)
    {
        var item = new MenuItem { Header = _language[key] };
        item.Click += (_, _) => action();
        return item;
    }

    private FuncDataTemplate<ObjectExplorerNode> CreateRowTemplate()
    {
        var columns = Model.VisibleColumns;
        return new FuncDataTemplate<ObjectExplorerNode>((node, _) => CreateRowVisual(node, columns), supportsRecycling: false);
    }

    private Control CreateRowVisual(ObjectExplorerNode? node, IReadOnlyList<ObjectExplorerDetailsColumn> columns)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var name = CreateNameCell();
        name.Width = ColumnWidth(ObjectExplorerDetailsColumns.Name) - 8;
        row.Children.Add(name);
        if (node == null)
            return row;
        foreach (var column in columns.Skip(1))
        {
            row.Children.Add(new TextBlock
            {
                Width = ColumnWidth(column.Id),
                Padding = new Thickness(8, 0, 4, 0),
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis,
                Text = Model.GetCellText(node, column.Id)
            });
        }
        return row;
    }

    private static Control CreateNameCell()
    {
        var icon = new ObjectExplorerIconImage();
        icon.Bind(ObjectExplorerIconImage.IconKeyProperty, new Binding(nameof(ObjectExplorerNode.IconKey)));
        var label = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        label.Bind(TextBlock.TextProperty, new Binding(nameof(ObjectExplorerNode.Text)));
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 5,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { icon, label }
        };
        row.Bind(AutomationProperties.NameProperty, new Binding(nameof(ObjectExplorerNode.Text)));
        return row;
    }
}
