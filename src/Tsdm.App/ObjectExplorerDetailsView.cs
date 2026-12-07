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

/// <summary>Object Explorer Details document: toolbar, path bar and the list of the current folder's
/// children (OE-008 §4, §5, §7).</summary>
internal sealed class ObjectExplorerDetailsView : DockPanel
{
    private readonly Localizer _language;
    private readonly CommandRegistry _commands;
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

        var nameHeader = new TextBlock
        {
            Name = "ObjectExplorerDetailsNameHeader",
            Margin = new Thickness(8, 3),
            FontWeight = Avalonia.Media.FontWeight.SemiBold
        };
        nameHeader.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "ObjectExplorerDetailsColumnName"));
        var header = new Border { Classes = { "toolbar" }, Child = nameHeader };
        SetDock(header, DockSide.Top);
        Children.Add(header);

        List = new ListBox
        {
            Name = "ObjectExplorerDetailsList",
            Focusable = true,
            SelectionMode = SelectionMode.Multiple,
            ItemsSource = model.Items,
            ItemTemplate = new FuncDataTemplate<ObjectExplorerNode>((node, _) => CreateRowVisual(), supportsRecycling: true)
        };
        List.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "ObjectExplorerDetailsListName"));
        List.SelectionChanged += (_, _) =>
        {
            if (_syncingSelection)
                return;
            _syncingSelection = true;
            try
            {
                Model.SelectedItem = List.SelectedItem as ObjectExplorerNode;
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
        Children.Add(List);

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
        language.PropertyChanged += OnLanguageChanged;
        UpdateState();
        SyncListSelection();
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
        UpdateState();
        _commands.Refresh();
    }

    private void OnLanguageChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == "Item[]")
            UpdateState();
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

    private static Control CreateRowVisual()
    {
        var icon = new Image { Width = 16, Height = 16 };
        icon.Bind(Image.SourceProperty,
            new Binding(nameof(ObjectExplorerNode.IconKey)) { Converter = ObjectExplorerView.IconConverter });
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
