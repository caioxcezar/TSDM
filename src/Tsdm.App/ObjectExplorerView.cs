using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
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
    private static readonly FuncValueConverter<ObjectExplorerNodeKind, IImage> IconConverter =
        new(ObjectExplorerIconAssets.ImageFor);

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
    private readonly Button _filterButton;
    private readonly Avalonia.Controls.Shapes.Path _stopIcon;
    private bool _syncingSelection;

    public ObjectExplorerView(Localizer language, CommandRegistry commands, ObjectExplorerModel model)
    {
        _language = language;
        _commands = commands;
        _model = model;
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
                refreshButton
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
                source.FindAncestorOfType<TreeViewItem>(includeSelf: true)?.DataContext is ObjectExplorerNode node &&
                node.ShowExpander)
            {
                node.IsExpanded = !node.IsExpanded;
                args.Handled = true;
            }
        };

        Tree.KeyDown += (_, args) =>
        {
            if (args.Key == Key.F5 && args.KeyModifiers == KeyModifiers.None)
            {
                var refresh = _commands["RefreshObjectExplorer"];
                if (refresh.CanExecute(null))
                {
                    refresh.Execute(null);
                    args.Handled = true;
                }
            }
            else if (args.Key == Key.Enter && args.KeyModifiers == KeyModifiers.None &&
                _model.SelectedNode is { ShowExpander: true } selected)
            {
                selected.IsExpanded = !selected.IsExpanded;
                args.Handled = true;
            }
            else if (args.Key == Key.Right && args.KeyModifiers == KeyModifiers.None &&
                _model.SelectedNode is { ShowExpander: true, IsExpanded: false } expandNode)
            {
                expandNode.IsExpanded = true;
                args.Handled = true;
            }
            else if (args.Key == Key.Left && args.KeyModifiers == KeyModifiers.None &&
                _model.SelectedNode is { IsExpanded: true } collapseNode)
            {
                collapseNode.IsExpanded = false;
                args.Handled = true;
            }
        };

        Children.Add(Tree);

        var scope = new CommandScope();
        scope.Register("Refresh",
            () => _commands["RefreshObjectExplorer"].Execute(null),
            () => _commands["RefreshObjectExplorer"].CanExecute(null));
        SetValue(MainWindow.CommandScopeProperty, scope);

        _model.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(ObjectExplorerModel.SelectedNode))
            {
                SyncTreeSelection();
                UpdateFilterState();
            }
            else if (args.PropertyName == nameof(ObjectExplorerModel.CanStop))
            {
                UpdateStopIconAppearance();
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
        var icon = new Image { Width = 16, Height = 16 };
        icon.Bind(Image.SourceProperty, new Binding(nameof(ObjectExplorerNode.Kind)) { Converter = IconConverter });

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

    private static Control CreateStrokeIcon(string geometry)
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
}
