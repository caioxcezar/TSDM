using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Tsdm.Core;
using DockSide = Avalonia.Controls.Dock;

namespace Tsdm.App;

/// <summary>Object Explorer tool window view: toolbar and single-selection server tree (OE-001).</summary>
internal sealed class ObjectExplorerView : DockPanel
{
    internal static readonly FuncValueConverter<string?, IImage> IconConverter =
        new(ObjectExplorerIconAssets.ImageForKey);

    internal static readonly AttachedProperty<bool> HasExpanderProperty =
        AvaloniaProperty.RegisterAttached<ObjectExplorerView, TreeViewItem, bool>("HasExpander");

    static ObjectExplorerView()
    {
        HasExpanderProperty.Changed.AddClassHandler<TreeViewItem>((item, args) =>
            item.Classes.Set("hasExpander", args.NewValue is true));
    }

    private readonly Localizer _language;
    private readonly CommandRegistry _commands;
    private readonly ObjectExplorerModel _model;
    private readonly SettingsStore? _settings;
    private readonly Button _filterButton;
    private readonly ToggleButton _groupBySchemaButton;
    private readonly Avalonia.Controls.Shapes.Path _stopIcon;
    private readonly Border _minimumVersionBanner;
    private readonly MenuFlyout _nodeContextMenu;
    private bool _syncingSelection;
    private const double DragThreshold = 6;
    private Point? _dragStart;
    private PointerPressedEventArgs? _dragPressedArgs;
    private ObjectExplorerNode? _dragCandidate;

    internal Func<PointerEventArgs, IDataTransfer, DragDropEffects, Task<DragDropEffects>>? DragDropLauncher { get; set; }

    internal MenuFlyout NodeContextMenu => _nodeContextMenu;

    internal ObjectExplorerNode? ContextMenuNode { get; private set; }

    internal event Func<ObjectExplorerNode, ScriptAsRequest, ScriptAsAction, ScriptAsTarget, Task>? ScriptRequested;

    public ObjectExplorerView(Localizer language, CommandRegistry commands, ObjectExplorerModel model, SettingsStore? settings = null)
    {
        _language = language;
        _commands = commands;
        _model = model;
        _settings = settings;
        Name = "ObjectExplorerView";

        var connectMenuItem = new MenuItem
        {
            Name = "ConnectDatabaseEngine",
            Command = commands["ConnectObjectExplorer"],
            Icon = new Image
            {
                Width = 16,
                Height = 16,
                Source = ObjectExplorerIconAssets.ImageFor(ObjectExplorerNodeKind.Server)
            }
        };
        connectMenuItem.Bind(MenuItem.HeaderProperty, LocExtension.Bind(language, "ObjectExplorerDatabaseEngine"));

        var connectMenu = new DropDownButton
        {
            Name = "ObjectExplorerConnectMenu",
            Classes = { "explorerToolButton", "explorerConnectDropDown" },
            Flyout = new MenuFlyout
            {
                Placement = PlacementMode.BottomEdgeAlignedLeft,
                Items = { connectMenuItem }
            }
        };
        connectMenu.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, "ObjectExplorerConnect"));
        connectMenu.Bind(ToolTip.TipProperty, LocExtension.Bind(language, "ObjectExplorerConnect"));
        connectMenu.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ObjectExplorerConnect"));

        var connectButton = CreateIconButton(
            "ObjectExplorerConnect",
            "ObjectExplorerConnectButton",
            "ConnectObjectExplorer",
            CreatePlugIcon(disconnected: false));

        var disconnectButton = CreateIconButton(
            "ObjectExplorerDisconnect",
            "ObjectExplorerDisconnect",
            "DisconnectObjectExplorer",
            CreatePlugIcon(disconnected: true));

        _stopIcon = new Avalonia.Controls.Shapes.Path
        {
            Width = 10,
            Height = 10,
            Data = Geometry.Parse("M1,1 H9 V9 H1 Z"),
            Stretch = Stretch.Uniform
        };
        UpdateStopIconAppearance();
        var stopButton = CreateIconButton(
            "ObjectExplorerStop",
            "ObjectExplorerStop",
            "StopObjectExplorer",
            _stopIcon);

        _filterButton = CreateIconButton(
            "ObjectExplorerFilter",
            "ObjectExplorerFilter",
            "FilterObjectExplorer",
            CreateStrokeIcon("M2,3 H14 L9.5,8.5 V13 L6.5,11.5 V8.5 Z"));

        var refreshButton = CreateIconButton(
            "ObjectExplorerRefresh",
            "ObjectExplorerRefresh",
            "RefreshObjectExplorer",
            CreateStrokeIcon("M12.5,6.5 A4.8,4.8 0 1 0 12.2,10.5 M12.5,3 V6.5 H9"));

        // OE-001 control 7: original grouped-items glyph (a parent box branching to two child boxes).
        _groupBySchemaButton = new ToggleButton
        {
            Name = "ObjectExplorerGroupBySchema",
            Classes = { "explorerToolButton" },
            Command = _commands["GroupObjectExplorerBySchema"],
            IsChecked = model.GroupBySchema,
            Content = CreateStrokeIcon("M2,2 H7 V5 H2 Z M4,5 V12.5 H8 M4,8.5 H8 M8,7 H14 V10 H8 Z M8,11 H14 V14 H8 Z")
        };
        _groupBySchemaButton.Bind(ToolTip.TipProperty, LocExtension.Bind(language, "ObjectExplorerGroupBySchema"));
        _groupBySchemaButton.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ObjectExplorerGroupBySchema"));

        var toolbarItems = new StackPanel
        {
            Name = "ObjectExplorerToolbar",
            Orientation = Orientation.Horizontal,
            Spacing = 2,
            Children =
            {
                connectMenu,
                connectButton,
                disconnectButton,
                stopButton,
                _filterButton,
                refreshButton,
                _groupBySchemaButton
            }
        };
        toolbarItems.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ObjectExplorerToolbar"));

        var toolbar = new Border
        {
            Classes = { "toolbar", "explorerToolbar" },
            Child = toolbarItems
        };
        SetDock(toolbar, DockSide.Top);
        Children.Add(toolbar);

        _minimumVersionBanner = CreateMinimumVersionBanner(language, model.HasUnsupportedEngineVersion);
        SetDock(_minimumVersionBanner, DockSide.Top);
        Children.Add(_minimumVersionBanner);

        Tree = new TreeView
        {
            Name = "ObjectExplorerTree",
            Focusable = true,
            SelectionMode = SelectionMode.Single,
            ItemsSource = model.Roots,
            ItemTemplate = new FuncTreeDataTemplate<ObjectExplorerNode>(
                (node, _) => CreateNodeVisual(node),
                node => node.Children)
        };
        Tree.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ObjectExplorer"));
        Tree.Styles.Add(new Style(selector => selector.OfType<TreeViewItem>())
        {
            Setters =
            {
                new Setter(TreeViewItem.IsExpandedProperty,
                    new Binding(nameof(ObjectExplorerNode.IsExpanded)) { Mode = BindingMode.TwoWay }),
                new Setter(HasExpanderProperty,
                    new Binding(nameof(ObjectExplorerNode.ShowExpander))),
                new Setter(AutomationProperties.NameProperty,
                    new Binding(nameof(ObjectExplorerNode.Text)))
            }
        });

        Tree.SelectionChanged += (_, _) =>
        {
            if (_syncingSelection)
                return;
            _syncingSelection = true;
            try
            {
                _model.SelectedNode = Tree.SelectedItem as ObjectExplorerNode;
            }
            finally
            {
                _syncingSelection = false;
            }
        };

        Tree.DoubleTapped += (_, args) =>
        {
            if (args.Source is Visual source &&
                source.FindAncestorOfType<TreeViewItem>(includeSelf: true)?.DataContext is ObjectExplorerNode node)
            {
                if (ExecuteNodeDefaultAction(node))
                    args.Handled = true;
            }
        };

        _nodeContextMenu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedLeft };
        Tree.AddHandler(PointerReleasedEvent, (_, args) =>
        {
            if (args.InitialPressMouseButton != MouseButton.Right || args.Source is not Visual source ||
                source.FindAncestorOfType<TreeViewItem>(includeSelf: true) is not { DataContext: ObjectExplorerNode node } item)
                return;

            _model.SelectedNode = node;
            SyncTreeSelection();
            Tree.Focus();
            ShowContextMenuForNode(node, item);
            args.Handled = true;
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);

        Tree.AddHandler(PointerPressedEvent, OnTreePointerPressed, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        Tree.AddHandler(PointerMovedEvent, OnTreePointerMoved, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        Tree.AddHandler(PointerReleasedEvent, (_, _) => ClearDragCandidate(), Avalonia.Interactivity.RoutingStrategies.Tunnel);
        Tree.AddHandler(PointerCaptureLostEvent, (_, _) => ClearDragCandidate(), Avalonia.Interactivity.RoutingStrategies.Tunnel);

        Tree.KeyDown += (_, args) =>
        {
            if (args.Key == Key.Enter && args.KeyModifiers == KeyModifiers.None)
            {
                ExecuteDefaultAction();
                args.Handled = true;
            }
            else if (args.Key == Key.Right && args.KeyModifiers == KeyModifiers.None &&
                ExpandSelectedNode())
            {
                args.Handled = true;
            }
            else if (args.Key == Key.Left && args.KeyModifiers == KeyModifiers.None &&
                CollapseSelectedNode())
            {
                args.Handled = true;
            }
        };

        Children.Add(Tree);

        var scope = new CommandScope();
        scope.Register("Refresh",
            () => _commands["RefreshObjectExplorer"].Execute(null),
            () => _commands["RefreshObjectExplorer"].CanExecute(null));
        scope.Register("ContextMenu", () => ShowContextMenuForSelectedNode(), () => _model.SelectedNode != null);
        scope.Register("TreeExpandNode", () => ExpandSelectedNode(), () => _model.SelectedNode is { ShowExpander: true });
        scope.Register("TreeCollapseNode", () => CollapseSelectedNode(), () => _model.SelectedNode != null);
        scope.Register("TreeExpandAllBelow", () => ExpandAllBelowSelectedNode(), () => _model.SelectedNode is { ShowExpander: true });
        scope.Register("TreeScrollUp", () => ScrollTreeVertical(-1));
        scope.Register("TreeScrollDown", () => ScrollTreeVertical(1));
        scope.Register("DefaultAction", ExecuteDefaultAction, () => _model.SelectedNode != null);
        scope.Register("Rename", () => { }, () => _model.SelectedNode != null);
        scope.Register("Delete",
            () => _commands["DeleteObject"].Execute(null),
            () => _commands["DeleteObject"].CanExecute(null));
        SetValue(MainWindow.CommandScopeProperty, scope);
        SetValue(MainWindow.KeyScopeProperty, KeyBindingScopes.ObjectExplorer);

        _model.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(ObjectExplorerModel.SelectedNode))
            {
                SyncTreeSelection();
                UpdateFilterState();
            }
            else if (args.PropertyName == nameof(ObjectExplorerModel.IsSelectedNodeFiltered))
            {
                UpdateFilterState();
            }
            else if (args.PropertyName == nameof(ObjectExplorerModel.CanStop))
            {
                UpdateStopIconAppearance();
            }
            else if (args.PropertyName == nameof(ObjectExplorerModel.HasUnsupportedEngineVersion))
            {
                _minimumVersionBanner.IsVisible = _model.HasUnsupportedEngineVersion;
            }
            else if (args.PropertyName == nameof(ObjectExplorerModel.GroupBySchema))
            {
                _groupBySchemaButton.IsChecked = _model.GroupBySchema;
            }
        };

        _language.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == "Item[]")
                _model.ApplyLocalization(key => _language[key], _language["ObjectExplorerServerNode"]);
        };

        SyncTreeSelection();
        UpdateFilterState();
    }

    internal TreeView Tree { get; }

    internal bool ShowContextMenuForSelectedNode()
    {
        if (_model.SelectedNode is not { } node)
            return false;

        var container = Tree.GetVisualDescendants().OfType<TreeViewItem>()
            .FirstOrDefault(item => ReferenceEquals(item.DataContext, node));
        ShowContextMenuForNode(node, (Control?)container ?? Tree);
        return true;
    }

    internal void ShowContextMenuForNode(ObjectExplorerNode node, Control anchor)
    {
        ContextMenuNode = node;
        _nodeContextMenu.Items.Clear();
        foreach (var item in BuildNodeContextMenuItems(node))
            _nodeContextMenu.Items.Add(item);
        _nodeContextMenu.ShowAt(anchor);
    }

    internal IReadOnlyList<Control> BuildNodeContextMenuItems(ObjectExplorerNode node)
    {
        var selectLimit = _settings?.Get(SettingsStore.ObjectExplorerSelectTopRows)
            ?? SettingsStore.ObjectExplorerSelectTopRows.DefaultValue;
        var editLimit = _settings?.Get(SettingsStore.ObjectExplorerEditTopRows)
            ?? SettingsStore.ObjectExplorerEditTopRows.DefaultValue;

        var definitions = ObjectExplorerContextMenuBuilder.Build(
            node,
            new ObjectExplorerContextMenuOptions(selectLimit, editLimit));

        var items = new List<Control>(definitions.Count);
        foreach (var definition in definitions)
            items.Add(MaterializeMenuItem(node, definition, selectLimit, editLimit));

        return items;

        Control MaterializeMenuItem(
            ObjectExplorerNode targetNode,
            ObjectExplorerContextMenuItem definition,
            int selectTopRows,
            int editTopRows)
        {
            if (definition.IsSeparator)
                return new Separator();

            if (definition.ScriptAsMenu is { } scriptMenu)
                return CreateScriptAsSubmenu(targetNode, scriptMenu);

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
                    menuItem.Items.Add(MaterializeMenuItem(targetNode, child, selectTopRows, editTopRows));
            }
            else if (!definition.IsEnabled)
            {
                menuItem.IsEnabled = false;
            }
            else if (definition.CommandName != null)
            {
                menuItem.Command = _commands[definition.CommandName];
            }

            return menuItem;
        }

        MenuItem CreateScriptAsSubmenu(ObjectExplorerNode targetNode, ScriptAsMenu menu)
        {
            var typeName = _language[menu.TypeLabelKey];
            var scriptMenu = new MenuItem
            {
                Name = "ObjectExplorerScriptAs",
                Header = _language.Format("ObjectExplorerScriptAs", typeName),
                IsEnabled = menu.IsEnabled
            };

            foreach (var entry in menu.Entries)
            {
                var actionItem = new MenuItem
                {
                    Name = $"ScriptAs_{entry.Action}",
                    Header = _language[entry.LabelKey],
                    IsEnabled = entry.IsEnabled
                };

                if (entry.IsEnabled)
                {
                    actionItem.Items.Add(CreateTargetItem(
                        targetNode, menu.Request, entry.Action, ScriptAsTarget.NewQueryEditorWindow,
                        "ScriptAsTargetNewQueryEditorWindow",
                        "M2 4 H14 V12 H2 Z M2 6.5 H14"));
                    actionItem.Items.Add(new Separator());
                    actionItem.Items.Add(CreateTargetItem(
                        targetNode, menu.Request, entry.Action, ScriptAsTarget.File,
                        "ScriptAsTargetFile",
                        "M3 2 H11 L13 4 V14 H3 Z M5 2 V6 H10 V2 M5 9 H11 V14 H5 Z"));
                    actionItem.Items.Add(CreateTargetItem(
                        targetNode, menu.Request, entry.Action, ScriptAsTarget.Clipboard,
                        "ScriptAsTargetClipboard",
                        "M5 2 H11 V4 H13 V14 H3 V4 H5 Z M6 1.5 H10 V3.5 H6 Z"));
                }

                scriptMenu.Items.Add(actionItem);
                if (entry.SeparatorAfter)
                    scriptMenu.Items.Add(new Separator());
            }

            return scriptMenu;
        }

        MenuItem CreateTargetItem(
            ObjectExplorerNode targetNode,
            ScriptAsRequest request,
            ScriptAsAction action,
            ScriptAsTarget target,
            string labelKey,
            string iconGeometry)
        {
            var targetItem = new MenuItem
            {
                Name = $"ScriptAs_{action}_{target}",
                Header = _language[labelKey],
                Icon = new PathIcon { Width = 14, Height = 14, Data = Geometry.Parse(iconGeometry) }
            };
            targetItem.Click += (_, _) => _ = ScriptRequested?.Invoke(targetNode, request, action, target);
            return targetItem;
        }
    }

    private bool ExpandSelectedNode()
    {
        if (_model.SelectedNode is not { ShowExpander: true } selected)
            return false;

        if (!selected.IsExpanded)
        {
            selected.IsExpanded = true;
            return true;
        }
        return false;
    }

    private bool CollapseSelectedNode()
    {
        if (_model.SelectedNode is not { } selected)
            return false;

        if (selected.IsExpanded)
        {
            selected.IsExpanded = false;
            return true;
        }

        if (selected.Parent is { } parent)
        {
            _model.SelectedNode = parent;
            return true;
        }

        return false;
    }

    private void ExpandAllBelowSelectedNode()
    {
        if (_model.SelectedNode is not { } selected)
            return;

        ExpandSubtree(selected);

        static void ExpandSubtree(ObjectExplorerNode current)
        {
            if (!current.ShowExpander)
                return;
            current.IsExpanded = true;
            foreach (var child in current.Children.ToArray())
                ExpandSubtree(child);
        }
    }

    private void ScrollTreeVertical(int deltaLines)
    {
        if (Tree.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault() is { } scroll)
        {
            var nextY = Math.Clamp(scroll.Offset.Y + deltaLines * 20, 0, Math.Max(0, scroll.Extent.Height - scroll.Viewport.Height));
            scroll.Offset = new Vector(scroll.Offset.X, nextY);
        }
    }

    private void ExecuteDefaultAction()
    {
        if (_model.SelectedNode is { } selected)
            ExecuteNodeDefaultAction(selected);
    }

    private bool ExecuteNodeDefaultAction(ObjectExplorerNode node)
    {
        if (ObjectExplorerContextMenuBuilder.GetDefaultAction(node) is { } defaultAction)
        {
            var command = _commands[defaultAction.CommandName];
            if (command.CanExecute(null))
                command.Execute(null);
            return true;
        }

        if (node.ShowExpander)
        {
            node.IsExpanded = !node.IsExpanded;
            return true;
        }

        return false;
    }

    private void SyncTreeSelection()
    {
        if (_syncingSelection)
            return;
        _syncingSelection = true;
        try
        {
            Tree.SelectedItem = _model.SelectedNode;
        }
        finally
        {
            _syncingSelection = false;
        }
    }

    private void UpdateFilterState()
    {
        _filterButton.Classes.Set("active", _model.SelectedNode?.IsFiltered == true);
    }

    private void UpdateStopIconAppearance()
    {
        if (_model.CanStop)
            _stopIcon.Bind(Shape.FillProperty, new DynamicResourceExtension("ErrorIconBrush"));
        else
            _stopIcon.Bind(Shape.FillProperty, new DynamicResourceExtension("TextBrush"));
    }

    private Button CreateIconButton(string name, string tooltipKey, string commandName, Control icon)
    {
        var button = new Button
        {
            Name = name,
            Classes = { "explorerToolButton" },
            Command = _commands[commandName],
            Content = icon
        };
        button.Bind(ToolTip.TipProperty, LocExtension.Bind(_language, tooltipKey));
        button.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, tooltipKey));
        return button;
    }

    private static Control CreateNodeVisual(ObjectExplorerNode? node)
    {
        var icon = new Image { Name = "ObjectExplorerNodeIcon", Width = 16, Height = 16 };
        icon.Bind(Image.SourceProperty, new Binding(nameof(ObjectExplorerNode.IconKey)) { Converter = IconConverter });

        var label = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        label.Bind(TextBlock.TextProperty, new Binding(nameof(ObjectExplorerNode.Text)));

        return new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 5,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { icon, label }
        };
    }

    internal static Control CreateStrokeIcon(string geometry)
    {
        var path = new Avalonia.Controls.Shapes.Path
        {
            Width = 14,
            Height = 14,
            Data = Geometry.Parse(geometry),
            StrokeThickness = 1.4,
            StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round,
            Stretch = Stretch.Uniform
        };
        path.Bind(Shape.StrokeProperty, new DynamicResourceExtension("TextBrush"));
        return path;
    }

    private static Control CreatePlugIcon(bool disconnected)
    {
        var plug = new Avalonia.Controls.Shapes.Path
        {
            Width = 16,
            Height = 16,
            Data = Geometry.Parse("M5.5,2 V5 M10.5,2 V5 M4,5 H12 V8 A4,4 0 0 1 8,12 A4,4 0 0 1 4,8 Z M8,12 V14.5"),
            StrokeThickness = 1.35,
            StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round,
            Stretch = Stretch.None
        };
        plug.Bind(Shape.StrokeProperty, new DynamicResourceExtension("TextBrush"));

        if (!disconnected)
            return new Canvas { Width = 16, Height = 16, Children = { plug } };

        var cross = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse("M10.5,10.5 L15,15 M15,10.5 L10.5,15"),
            StrokeThickness = 1.6,
            StrokeLineCap = PenLineCap.Round
        };
        cross.Bind(Shape.StrokeProperty, new DynamicResourceExtension("ErrorIconBrush"));

        return new Canvas { Width = 16, Height = 16, Children = { plug, cross } };
    }

    private static Border CreateMinimumVersionBanner(Localizer language, bool isVisible)
    {
        var icon = CreateWarningIcon();
        icon.VerticalAlignment = VerticalAlignment.Top;
        icon.Margin = new Thickness(0, 1, 0, 0);

        var text = new TextBlock
        {
            Name = "ObjectExplorerMinimumVersionBannerText",
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center
        };
        text.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "ObjectExplorerMinimumVersionBanner"));

        var content = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*"),
            ColumnSpacing = 6
        };
        Grid.SetColumn(icon, 0);
        Grid.SetColumn(text, 1);
        content.Children.Add(icon);
        content.Children.Add(text);

        var banner = new Border
        {
            Name = "ObjectExplorerMinimumVersionBanner",
            Classes = { "warningBanner" },
            IsVisible = isVisible,
            Child = content
        };
        banner.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ObjectExplorerMinimumVersionBanner"));
        AutomationProperties.SetLiveSetting(banner, AutomationLiveSetting.Polite);
        return banner;
    }

    private static Control CreateWarningIcon()
    {
        var triangle = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse("M8,1.5 L14.5,13.5 H1.5 Z"),
            StrokeThickness = 1.4,
            StrokeJoin = PenLineJoin.Round
        };
        triangle.Bind(Shape.StrokeProperty, new DynamicResourceExtension("WarningBannerIconBrush"));

        var mark = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse("M8,5.5 V9.5 M8,11.3 V11.7"),
            StrokeThickness = 1.5,
            StrokeLineCap = PenLineCap.Round
        };
        mark.Bind(Shape.StrokeProperty, new DynamicResourceExtension("WarningBannerIconBrush"));

        return new Canvas { Width = 16, Height = 16, Children = { triangle, mark } };
    }

    private void OnTreePointerPressed(object? sender, PointerPressedEventArgs e)
    {
        ClearDragCandidate();
        if (e.ClickCount != 1 || !e.GetCurrentPoint(Tree).Properties.IsLeftButtonPressed)
            return;
        if (e.Source is not Visual source || source.FindAncestorOfType<ToggleButton>(includeSelf: true) != null)
            return;
        if (source.FindAncestorOfType<TreeViewItem>(includeSelf: true)?.DataContext is not ObjectExplorerNode node ||
            !ObjectExplorerCommands.CanDragNode(node))
            return;

        _dragStart = e.GetPosition(Tree);
        _dragPressedArgs = e;
        _dragCandidate = node;
    }

    private async void OnTreePointerMoved(object? sender, PointerEventArgs e)
    {
        if (_dragStart is not { } start || _dragPressedArgs is not { } pressed || _dragCandidate is not { } node)
            return;
        if (!e.GetCurrentPoint(Tree).Properties.IsLeftButtonPressed)
        {
            ClearDragCandidate();
            return;
        }

        var current = e.GetPosition(Tree);
        if (double.Hypot(current.X - start.X, current.Y - start.Y) < DragThreshold)
            return;

        ClearDragCandidate();
        var data = ObjectExplorerDragDrop.CreateDataTransfer(node, _settings, out var deferredToken);
        if (data == null)
            return;

        try
        {
            if (DragDropLauncher != null)
                await DragDropLauncher(pressed, data, DragDropEffects.Copy);
            else
                await DragDrop.DoDragDropAsync(pressed, data, DragDropEffects.Copy);
        }
        finally
        {
            ObjectExplorerDragDrop.ReleaseDeferredToken(deferredToken);
        }
    }

    private void ClearDragCandidate()
    {
        _dragStart = null;
        _dragPressedArgs = null;
        _dragCandidate = null;
    }
}
