using System.ComponentModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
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
    private readonly SettingsStore? _settings;
    private readonly ContextMenu _headerMenu;
    private readonly MenuFlyout _rowContextMenu = new() { Placement = PlacementMode.BottomEdgeAlignedLeft };
    private bool _syncingSelection;

    public ObjectExplorerDetailsView(
        Localizer language,
        CommandRegistry commands,
        ObjectExplorerDetailsModel model,
        SettingsStore? settings = null)
    {
        _language = language;
        _commands = commands;
        _settings = settings;
        Model = model;
        Name = "ObjectExplorerDetailsView";

        BackButton = CreateTextButton("ObjectExplorerDetailsBack", "ObjectExplorerDetailsBack", () => Model.GoBack());
        ForwardButton = CreateTextButton("ObjectExplorerDetailsForward", "ObjectExplorerDetailsForward", () => Model.GoForward());
        UpButton = CreateIconButton("ObjectExplorerDetailsUp", "ObjectExplorerDetailsUp",
            "M8,13 V3 M3.5,7.5 L8,3 L12.5,7.5", () => Model.GoUp());
        SynchronizeButton = CreateIconButton("ObjectExplorerDetailsSynchronize", "ObjectExplorerDetailsSynchronize",
            "M2,5.5 H13 M10,2.5 L13,5.5 L10,8.5 M14,10.5 H3 M6,7.5 L3,10.5 L6,13.5", () => _ = SynchronizeAsync());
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
        SearchBox = new TextBox
        {
            Name = "ObjectExplorerDetailsSearch",
            Width = 250,
            Margin = new Thickness(6, 0, 0, 0)
        };
        SearchBox.Bind(TextBox.PlaceholderTextProperty, LocExtension.Bind(language, "ObjectExplorerDetailsSearch"));
        SearchBox.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ObjectExplorerDetailsSearch"));
        var toolbarLayout = new DockPanel { LastChildFill = false, Children = { toolbarItems, SearchBox } };
        SetDock(SearchBox, DockSide.Right);
        var toolbar = new Border { Classes = { "toolbar", "explorerToolbar" }, Child = toolbarLayout };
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
        SearchStopButton = CreateTextButton("ObjectExplorerDetailsSearchStop", "ObjectExplorerStop", Model.StopSearch);
        SearchProgress = new ProgressBar { IsIndeterminate = true, Width = 72, Margin = new Thickness(6, 0) };
        SearchProgress.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ObjectExplorerDetailsSearchProgress"));
        SetDock(SearchStopButton, DockSide.Right);
        SetDock(SearchProgress, DockSide.Right);
        var pathLayout = new DockPanel { Children = { SearchStopButton, SearchProgress, PathBar } };
        SetDock(pathLayout, DockSide.Top);
        Children.Add(pathLayout);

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
        List.AddHandler(PointerPressedEvent, (_, args) =>
        {
            if (!args.GetCurrentPoint(List).Properties.IsRightButtonPressed)
                return;
            if (args.Source is not Visual source ||
                source.FindAncestorOfType<ListBoxItem>(includeSelf: true) is not { DataContext: ObjectExplorerNode node })
                return;

            // Keep an existing multi-selection intact when right-clicking one of the selected rows (OE-008 §6).
            if (!Model.SelectedItems.Contains(node, ReferenceEqualityComparer.Instance))
                Model.SelectedItem = node;
            List.Focus();
            args.Handled = true;
        }, RoutingStrategies.Tunnel);
        List.AddHandler(PointerReleasedEvent, (_, args) =>
        {
            if (args.InitialPressMouseButton != MouseButton.Right || args.Source is not Visual source ||
                source.FindAncestorOfType<ListBoxItem>(includeSelf: true) is not { DataContext: ObjectExplorerNode node } item)
                return;

            if (!Model.SelectedItems.Contains(node, ReferenceEqualityComparer.Instance))
                Model.SelectedItem = node;
            List.Focus();
            ShowContextMenuForSelection(item);
            args.Handled = true;
        }, RoutingStrategies.Tunnel);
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
        listScope.Register("ContextMenu", () => ShowContextMenuForSelection(), () => Model.SelectedItems.Count > 0);
        listScope.Register("Delete", () => DeleteSelection(), () => Model.CanDeleteSelection);
        listScope.Register("Copy", () => _ = CopySelectedRowsAsync(), () => Model.SelectedItems.Count > 0);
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
    internal TextBox SearchBox { get; }
    private Button SearchStopButton { get; }
    private ProgressBar SearchProgress { get; }

    internal bool TryHandleSearchKey(KeyEventArgs args)
    {
        if (args.KeyModifiers != KeyModifiers.None)
            return false;
        if (args.Key == Key.Enter && SearchBox.IsKeyboardFocusWithin && Model.CanSearch)
        {
            _ = Model.SearchAsync(SearchBox.Text ?? string.Empty);
            return true;
        }
        if (args.Key == Key.Escape && Model.IsSearching)
        {
            Model.StopSearch();
            return true;
        }
        return false;
    }
    internal Button BackButton { get; }
    internal Button ForwardButton { get; }
    internal Button UpButton { get; }
    internal Button SynchronizeButton { get; }
    internal Button FilterButton { get; }
    internal Button RefreshButton { get; }
    internal TextBox PathBar { get; }
    internal ListBox List { get; }
    internal StackPanel Header { get; }
    internal MenuFlyout RowContextMenu => _rowContextMenu;

    /// <summary>Raised when the user picks a target under <c>Script &lt;Type&gt; as ▸</c> for one or
    /// more selected rows (OE-006 §7.3, OE-008 §6, §7.7).</summary>
    internal event Func<IReadOnlyList<ObjectExplorerNode>, IReadOnlyList<ScriptAsRequest>, ScriptAsAction, ScriptAsTarget, Task>? ScriptRequested;

    /// <summary>Raised when the user chooses <c>Delete</c> (context menu or Del) for the selected
    /// row(s) (OE-008 §6, §7.7, §8; DLG-011 §7.1).</summary>
    internal event Action<IReadOnlyList<ObjectExplorerNode>>? DeleteRequested;

    /// <summary>Opens the row context menu for the current selection (right-click, Shift+F10, Menu).</summary>
    internal bool ShowContextMenuForSelection(Control? anchor = null)
    {
        var selection = Model.SelectedItems.ToArray();
        if (selection.Length == 0 || Model.IsSearchView)
            return false;

        _rowContextMenu.Items.Clear();
        foreach (var item in BuildSelectionContextMenuItems(selection))
            _rowContextMenu.Items.Add(item);

        var targetAnchor = anchor
            ?? (Model.SelectedItem is { } primary ? List.ContainerFromItem(primary) : null)
            ?? List;
        _rowContextMenu.ShowAt(targetAnchor);
        return true;
    }

    /// <summary>Builds the row context menu items for <paramref name="nodes"/> (OE-008 §6): single-row
    /// selections get the OE-004 menu, multi-row selections keep only multi-object commands
    /// (<c>Script &lt;Type&gt; as ▸</c>, <c>Delete</c>, <c>Refresh</c>).</summary>
    internal IReadOnlyList<Control> BuildSelectionContextMenuItems(IReadOnlyList<ObjectExplorerNode> nodes)
    {
        var selection = nodes.ToArray();
        var selectLimit = _settings?.Get(SettingsStore.ObjectExplorerSelectTopRows)
            ?? SettingsStore.ObjectExplorerSelectTopRows.DefaultValue;
        var editLimit = _settings?.Get(SettingsStore.ObjectExplorerEditTopRows)
            ?? SettingsStore.ObjectExplorerEditTopRows.DefaultValue;

        var definitions = ObjectExplorerContextMenuBuilder.BuildMultiSelect(
            selection,
            new ObjectExplorerContextMenuOptions(selectLimit, editLimit));

        var items = new List<Control>(definitions.Count);
        foreach (var definition in definitions)
            items.Add(MaterializeMenuItem(selection, definition, selectLimit, editLimit));

        return items;

        Control MaterializeMenuItem(
            ObjectExplorerNode[] selectedNodes,
            ObjectExplorerContextMenuItem definition,
            int selectTopRows,
            int editTopRows)
        {
            if (definition.IsSeparator)
                return new Separator();

            if (definition.ScriptAsMenu is { } scriptMenu)
            {
                return ObjectExplorerView.CreateScriptAsSubmenu(_language, scriptMenu, (action, target) =>
                    ScriptRequested?.Invoke(selectedNodes, scriptMenu.AllRequests, action, target) ?? Task.CompletedTask);
            }

            var menuItem = new MenuItem { Name = definition.Name };

            if (definition.Name == "ObjectExplorerSelectTopRows")
            {
                menuItem.Header = ObjectExplorerCommands.FormatSelectTopMenuLabel(
                    selectTopRows,
                    key => _language[key],
                    (key, args) => _language.Format(key, args));
            }
            else if (definition.Name == "ObjectExplorerEditTopRows")
            {
                menuItem.Header = ObjectExplorerCommands.FormatEditTopMenuLabel(
                    editTopRows,
                    key => _language[key],
                    (key, args) => _language.Format(key, args));
            }
            else
            {
                menuItem.Bind(MenuItem.HeaderProperty, LocExtension.Bind(_language, definition.LabelKey));
            }

            if (definition.IsDefault)
                menuItem.FontWeight = FontWeight.Bold;

            if (definition.Children is { Count: > 0 } children)
            {
                menuItem.IsEnabled = definition.IsEnabled;
                foreach (var child in children)
                    menuItem.Items.Add(MaterializeMenuItem(selectedNodes, child, selectTopRows, editTopRows));
            }
            else if (!definition.IsEnabled)
            {
                menuItem.IsEnabled = false;
            }
            else if (definition.CommandName == "Delete")
            {
                var canDelete = ObjectExplorerContextMenuBuilder.CanDeleteAll(selectedNodes);
                menuItem.Command = new ObjectExplorerView.NodeActionCommand(
                    () =>
                    {
                        _rowContextMenu.Hide();
                        DeleteRequested?.Invoke(selectedNodes);
                    },
                    canDelete);
            }
            else if (definition.CommandName == "RefreshObjectExplorer")
            {
                menuItem.Command = new ObjectExplorerView.NodeActionCommand(
                    () =>
                    {
                        _rowContextMenu.Hide();
                        _ = Model.RefreshAsync();
                    },
                    Model.CanRefresh);
            }
            else if (selectedNodes.Length == 1 && definition.CommandName == "Rename")
            {
                var targetNode = selectedNodes[0];
                menuItem.Command = new ObjectExplorerView.NodeActionCommand(
                    () =>
                    {
                        _rowContextMenu.Hide();
                        Model.SelectedItem = targetNode;
                        if (Model.Synchronize())
                        {
                            _commands["ObjectExplorer"].Execute(null);
                            var rename = _commands["Rename"];
                            if (rename.CanExecute(null))
                                rename.Execute(null);
                        }
                    },
                    targetNode.ServerRoot.Connection != null && ObjectExplorerRenameModel.CanRename(targetNode));
            }
            else if (selectedNodes.Length == 1 && definition.CommandName is { } commandName)
            {
                var targetNode = selectedNodes[0];
                var hasHandler = _commands.HasHandler(commandName);
                menuItem.Command = new ObjectExplorerView.NodeActionCommand(
                    () =>
                    {
                        _rowContextMenu.Hide();
                        Model.SelectedItem = targetNode;
                        Model.Synchronize();
                        var command = _commands[commandName];
                        if (command.CanExecute(definition.CommandParameter))
                            command.Execute(definition.CommandParameter);
                    },
                    hasHandler);
            }

            return menuItem;
        }
    }

    /// <summary>Copies the displayed text of the selected rows to the clipboard (OE-008 §7.4).</summary>
    internal async Task<bool> CopySelectedRowsAsync()
    {
        var text = Model.FormatSelectedRowsForCopy();
        if (string.IsNullOrEmpty(text) || TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard)
            return false;
        await clipboard.SetTextAsync(text);
        return true;
    }

    private void DeleteSelection()
    {
        if (!Model.CanDeleteSelection)
            return;
        DeleteRequested?.Invoke(Model.SelectedItems.ToArray());
    }

    /// <summary>Header width of a column; Name is wider so object names fit (OE-008 §4).</summary>
    internal static double ColumnWidth(string columnId) => columnId switch
    {
        ObjectExplorerDetailsColumns.Name => 280,
        ObjectExplorerDetailsModel.SearchPathColumn => 480,
        _ => 140
    };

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
        _rowContextMenu.Hide();
        Model.PropertyChanged -= OnModelPropertyChanged;
        Model.ViewChanged -= OnModelViewChanged;
        Model.Items.CollectionChanged -= OnItemsChanged;
        _language.PropertyChanged -= OnLanguageChanged;
        Model.Dispose();
    }

    /// <summary>Drills into a folder, or runs a leaf's default action from the tree (OE-008 §7.2).</summary>
    private bool OpenItem(ObjectExplorerNode node)
    {
        if (Model.IsSearchView)
        {
            Model.SelectedItem = node;
            _ = SynchronizeAsync();
            return true;
        }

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

    private async Task SynchronizeAsync()
    {
        if (await Model.SynchronizeAsync())
            _commands["ObjectExplorer"].Execute(null);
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
        else if (args.PropertyName == nameof(ObjectExplorerDetailsModel.SearchPattern))
            SearchBox.Text = Model.SearchPattern;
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
            OnModelViewChanged(this, EventArgs.Empty);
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
        SearchBox.IsEnabled = Model.CanSearch;
        SearchStopButton.IsVisible = Model.IsSearching;
        SearchProgress.IsVisible = Model.IsSearching;
        PathBar.Text = Model.IsSearchView ? FormatSearchStatus() : Model.IsLoading
            ? _language.Format("ObjectExplorerDetailsPathLoading", Model.PathText)
            : Model.PathText;
    }

    private string FormatSearchStatus()
    {
        var scope = Model.SearchDatabase is { } database
            ? _language.Format("ObjectExplorerDetailsSearchDatabase", database)
            : _language["ObjectExplorerDetailsSearchAllDatabases"];
        var key = "ObjectExplorerDetailsSearch" + Model.SearchStatus;
        return _language.Format(key, Model.SearchPattern ?? string.Empty, scope, Model.Items.Count);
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
        scope.Register("ObjectExplorerDetailsFocusSearch", () => SearchBox.Focus(), () => Model.CanSearch);
        scope.Register("ObjectExplorerDetailsBack", () => Model.GoBack(), () => Model.CanGoBack);
        scope.Register("ObjectExplorerDetailsForward", () => Model.GoForward(), () => Model.CanGoForward);
        scope.Register("ObjectExplorerDetailsUp", () => Model.GoUp(), () => Model.CanGoUp);
        scope.Register("ObjectExplorerDetailsSynchronize", () => _ = SynchronizeAsync(), () => Model.CanSynchronize);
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
                IsEnabled = !Model.IsSearchView && id != ObjectExplorerDetailsColumns.Name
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
            var cell = new TextBlock
            {
                Width = ColumnWidth(column.Id),
                Padding = new Thickness(8, 0, 4, 0),
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis,
                Text = Model.GetCellText(node, column.Id)
            };
            if (column.Id == ObjectExplorerDetailsModel.SearchPathColumn)
                ToolTip.SetTip(cell, cell.Text);
            row.Children.Add(cell);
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
