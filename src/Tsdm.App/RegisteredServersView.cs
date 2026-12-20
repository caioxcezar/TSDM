using System.ComponentModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Kind of a Registered Servers tree node (P2-004 §4).</summary>
internal enum RegisteredServerNodeKind
{
    DatabaseEngine,
    LocalServerGroups,
    Group,
    Server
}

/// <summary>Identifies what a Registered Servers tree item shows.</summary>
internal sealed record RegisteredServerNode(RegisteredServerNodeKind Kind, RegisteredServerGroup? Group = null,
    RegisteredServer? Server = null)
{
    public Guid? Id => Server?.Id ?? (Kind == RegisteredServerNodeKind.Group ? Group?.Id : null);

    /// <summary>The group that new registrations and groups go into: the node itself or its parent group.</summary>
    public bool IsContainer => Kind is RegisteredServerNodeKind.LocalServerGroups or RegisteredServerNodeKind.Group;
}

/// <summary>Actions the Registered Servers window asks its host to carry out (P2-004 §6, §7).</summary>
internal interface IRegisteredServersHost
{
    Task NewRegistrationAsync(RegisteredServerGroup parent);
    Task NewGroupAsync(RegisteredServerGroup parent);
    Task NewQueryAsync(RegisteredServer server);

    /// <summary>P2-004 §7.7 multi-server query on every server in <paramref name="group"/> and its subgroups.</summary>
    Task NewGroupQueryAsync(RegisteredServerGroup group);
    Task ConnectObjectExplorerAsync(IReadOnlyList<RegisteredServer> servers);
    Task MoveToAsync(Guid id);
    Task MoveAsync(Guid id, RegisteredServerGroup target);
    Task DeleteAsync(Guid id);
    Task RenameAsync(Guid id);
    Task PropertiesAsync(Guid id);
    Task ExportAsync(Guid id);
    Task ImportAsync(Guid targetGroup);
}

/// <summary>Registered Servers tool window (P2-004 §4–§8): Database Engine ▸ Local Server Groups ▸ nested groups and
/// servers, context menus, double-click New Query, Enter Object Explorer, F2 rename, Del delete and drag to move.</summary>
internal sealed class RegisteredServersView : DockPanel
{
    private const double DragThreshold = 5;
    private static readonly DataFormat<string> NodeDragFormat = DataFormat.CreateStringApplicationFormat("tsdm-registered-server");

    private readonly Localizer _language;
    private readonly RegisteredServerStore _store;
    private readonly HashSet<Guid> _collapsed = [];
    private Point? _dragStart;
    private PointerPressedEventArgs? _dragPressedArgs;
    private Guid? _dragCandidate;

    public RegisteredServersView(Localizer language, RegisteredServerStore store)
    {
        _language = language;
        _store = store;
        Name = "RegisteredServersView";
        this.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "RegisteredServers"));

        Tree = new TreeView { Name = "RegisteredServersTree", SelectionMode = SelectionMode.Single };
        Tree.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "RegisteredServers"));
        Tree.AddHandler(DoubleTappedEvent, (_, e) =>
        {
            // P2-004 §7.1 †: double-click a server opens New Query.
            if ((e.Source as Control)?.FindAncestorOfType<TreeViewItem>(includeSelf: true)?.Tag is
                RegisteredServerNode { Server: { } server })
            {
                e.Handled = true;
                _ = Host?.NewQueryAsync(server);
            }
        }, RoutingStrategies.Bubble, handledEventsToo: true);
        Tree.AddHandler(KeyDownEvent, OnTreeKeyDown, RoutingStrategies.Tunnel);
        Tree.AddHandler(PointerPressedEvent, OnTreePointerPressed, RoutingStrategies.Tunnel);
        Tree.AddHandler(PointerMovedEvent, OnTreePointerMoved, RoutingStrategies.Tunnel);
        Tree.AddHandler(PointerReleasedEvent, (_, _) => ClearDragCandidate(), RoutingStrategies.Tunnel);
        DragDrop.SetAllowDrop(Tree, true);
        Tree.AddHandler(DragDrop.DragOverEvent, OnTreeDragOver);
        Tree.AddHandler(DragDrop.DropEvent, OnTreeDrop);
        Children.Add(Tree);

        _store.Changed += StoreChanged;
        AttachedToVisualTree += (_, _) => _language.PropertyChanged += LanguageChanged;
        DetachedFromVisualTree += (_, _) => _language.PropertyChanged -= LanguageChanged;
        Rebuild();
    }

    internal TreeView Tree { get; }

    /// <summary>Receives the actions chosen in the tree; set by the shell.</summary>
    internal IRegisteredServersHost? Host { get; set; }

    internal RegisteredServerNode? SelectedNode => (Tree.SelectedItem as TreeViewItem)?.Tag as RegisteredServerNode;

    /// <summary>The group a new registration or group goes into for the current selection.</summary>
    internal RegisteredServerGroup TargetGroup => SelectedNode switch
    {
        { Kind: RegisteredServerNodeKind.Group, Group: { } group } => group,
        { Server: { } server } => _store.ParentOf(server.Id) ?? _store.Root,
        _ => _store.Root
    };

    /// <summary>The <c>Local Server Groups</c> item.</summary>
    internal TreeViewItem? LocalServerGroupsItem => FindItem(RegisteredServerNodeKind.LocalServerGroups);

    /// <summary>Finds the item of a node kind and, optionally, a group or server name.</summary>
    internal TreeViewItem? FindItem(RegisteredServerNodeKind kind, string? name = null) =>
        Descendants(Tree.Items.OfType<TreeViewItem>()).FirstOrDefault(item => item.Tag is RegisteredServerNode node &&
            node.Kind == kind && (name == null ||
                string.Equals(node.Server?.Name ?? node.Group?.Name, name, StringComparison.Ordinal)));

    internal TreeViewItem? FindItem(Guid id) =>
        Descendants(Tree.Items.OfType<TreeViewItem>()).FirstOrDefault(item => item.Tag is RegisteredServerNode node && node.Id == id);

    internal bool Select(RegisteredServerNodeKind kind, string? name = null)
    {
        if (FindItem(kind, name) is not { } item)
            return false;
        Tree.SelectedItem = item;
        return true;
    }

    internal void FocusTree()
    {
        if (Tree.SelectedItem == null && LocalServerGroupsItem is { } root)
            Tree.SelectedItem = root;
        (Tree.SelectedItem as TreeViewItem ?? (Control)Tree).Focus();
    }

    /// <summary>Builds the context menu for a node (P2-004 §6). Group New Query opens a multi-server
    /// editor (P-15). Import on a server imports into the server's group.</summary>
    internal ContextMenu BuildContextMenu(RegisteredServerNode node)
    {
        var menu = new ContextMenu { Name = "RegisteredServersContextMenu" };
        switch (node.Kind)
        {
            case RegisteredServerNodeKind.LocalServerGroups:
                menu.Items.Add(Item("RegisteredServerNewRegistration", () => Host?.NewRegistrationAsync(node.Group!)));
                menu.Items.Add(Item("RegisteredServerNewGroup", () => Host?.NewGroupAsync(node.Group!)));
                menu.Items.Add(new Separator());
                menu.Items.Add(Item("RegisteredServerObjectExplorer",
                    () => Host?.ConnectObjectExplorerAsync(node.Group!.ServersIn(recursive: true).ToArray()),
                    node.Group!.ServersIn(recursive: true).Any()));
                menu.Items.Add(TasksMenu(null, node.Group!.Id, node.Group!.Id));
                break;
            case RegisteredServerNodeKind.Group:
                menu.Items.Add(Item("RegisteredServerNewRegistration", () => Host?.NewRegistrationAsync(node.Group!)));
                menu.Items.Add(Item("RegisteredServerNewGroup", () => Host?.NewGroupAsync(node.Group!)));
                menu.Items.Add(new Separator());
                menu.Items.Add(Item("RegisteredServerNewQuery", () => Host?.NewGroupQueryAsync(node.Group!),
                    node.Group!.ServersIn(recursive: true).Any()));
                menu.Items.Add(Item("RegisteredServerObjectExplorer",
                    () => Host?.ConnectObjectExplorerAsync(node.Group!.ServersIn(recursive: true).ToArray()),
                    node.Group!.ServersIn(recursive: true).Any()));
                menu.Items.Add(new Separator());
                menu.Items.Add(TasksMenu(node.Group!.Id, node.Group!.Id, node.Group!.Id));
                menu.Items.Add(new Separator());
                menu.Items.Add(Item("RegisteredServerDelete", () => Host?.DeleteAsync(node.Group!.Id), gesture: "Delete"));
                menu.Items.Add(Item("RegisteredServerRename", () => Host?.RenameAsync(node.Group!.Id), gesture: "F2"));
                menu.Items.Add(Item("RegisteredServerProperties", () => Host?.PropertiesAsync(node.Group!.Id)));
                break;
            case RegisteredServerNodeKind.Server:
                menu.Items.Add(Item("RegisteredServerNewQuery", () => Host?.NewQueryAsync(node.Server!)));
                menu.Items.Add(Item("RegisteredServerObjectExplorer", () => Host?.ConnectObjectExplorerAsync([node.Server!])));
                menu.Items.Add(new Separator());
                menu.Items.Add(TasksMenu(node.Server!.Id, node.Server!.Id, _store.ParentOf(node.Server!.Id)?.Id ?? _store.Root.Id));
                menu.Items.Add(new Separator());
                menu.Items.Add(Item("RegisteredServerDelete", () => Host?.DeleteAsync(node.Server!.Id), gesture: "Delete"));
                menu.Items.Add(Item("RegisteredServerRename", () => Host?.RenameAsync(node.Server!.Id), gesture: "F2"));
                menu.Items.Add(Item("RegisteredServerProperties", () => Host?.PropertiesAsync(node.Server!.Id)));
                break;
        }
        return menu;
    }

    private MenuItem TasksMenu(Guid? movable, Guid exported, Guid importTarget)
    {
        var tasks = new MenuItem { Name = "RegisteredServerTasks" };
        tasks.Bind(MenuItem.HeaderProperty, LocExtension.Bind(_language, "RegisteredServerTasks"));
        if (movable is { } id)
            tasks.Items.Add(Item("RegisteredServerMoveTo", () => Host?.MoveToAsync(id)));
        tasks.Items.Add(Item("RegisteredServerImport", () => Host?.ImportAsync(importTarget)));
        tasks.Items.Add(Item("RegisteredServerExport", () => Host?.ExportAsync(exported)));
        return tasks;
    }

    private void OnTreeKeyDown(object? sender, KeyEventArgs e)
    {
        if (SelectedNode is not { } node || e.KeyModifiers != KeyModifiers.None)
            return;
        Task? action = (e.Key, node) switch
        {
            // P2-004 §8: Enter connects Object Explorer, F2 renames, Del deletes.
            (Key.Enter, { Server: { } server }) => Host?.ConnectObjectExplorerAsync([server]),
            (Key.F2, { Id: { } id }) => Host?.RenameAsync(id),
            (Key.Delete, { Id: { } id }) => Host?.DeleteAsync(id),
            _ => null
        };
        if (action != null)
            e.Handled = true;
    }

    private void OnTreePointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(Tree).Properties.IsLeftButtonPressed)
            return;
        if ((e.Source as Control)?.FindAncestorOfType<TreeViewItem>(includeSelf: true)?.Tag is RegisteredServerNode { Id: { } id })
        {
            _dragStart = e.GetPosition(Tree);
            _dragPressedArgs = e;
            _dragCandidate = id;
        }
    }

    private async void OnTreePointerMoved(object? sender, PointerEventArgs e)
    {
        if (_dragStart is not { } start || _dragPressedArgs is not { } pressed || _dragCandidate is not { } id)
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
        var data = new DataTransfer();
        data.Add(DataTransferItem.Create(NodeDragFormat, id.ToString("N")));
        await DragDrop.DoDragDropAsync(pressed, data, DragDropEffects.Move);
    }

    private void ClearDragCandidate()
    {
        _dragStart = null;
        _dragPressedArgs = null;
        _dragCandidate = null;
    }

    private void OnTreeDragOver(object? sender, DragEventArgs e)
    {
        if (DraggedId(e) is not { } id || DropTarget(e.Source as Control) is not { } target || !_store.CanMove(id, target))
        {
            e.DragEffects = DragDropEffects.None;
            return;
        }
        e.DragEffects = DragDropEffects.Move;
        e.Handled = true;
    }

    private void OnTreeDrop(object? sender, DragEventArgs e)
    {
        if (DraggedId(e) is not { } id || DropTarget(e.Source as Control) is not { } target)
            return;
        e.Handled = true;
        // P2-004 §7.4: drag and drop also moves.
        _ = Host?.MoveAsync(id, target);
    }

    private static Guid? DraggedId(DragEventArgs e) =>
        e.DataTransfer.TryGetValue(NodeDragFormat) is { } text && Guid.TryParse(text, out var id) ? id : null;

    private RegisteredServerGroup? DropTarget(Control? source) =>
        (source?.FindAncestorOfType<TreeViewItem>(includeSelf: true)?.Tag as RegisteredServerNode) switch
        {
            { IsContainer: true, Group: { } group } => group,
            { Server: { } server } => _store.ParentOf(server.Id),
            _ => null
        };

    private MenuItem Item(string key, Func<Task?> action, bool enabled = true, string? gesture = null)
    {
        var item = new MenuItem { Name = key, IsEnabled = enabled };
        item.Bind(MenuItem.HeaderProperty, LocExtension.Bind(_language, key));
        if (gesture != null)
            item.InputGesture = KeyGesture.Parse(gesture);
        item.Click += (_, _) => _ = action();
        return item;
    }

    private static IEnumerable<TreeViewItem> Descendants(IEnumerable<TreeViewItem> items)
    {
        foreach (var item in items)
        {
            yield return item;
            foreach (var child in Descendants(item.Items.OfType<TreeViewItem>()))
                yield return child;
        }
    }

    private void StoreChanged(object? sender, EventArgs e)
    {
        if (Dispatcher.UIThread.CheckAccess())
            Rebuild();
        else
            Dispatcher.UIThread.Post(Rebuild);
    }

    private void LanguageChanged(object? sender, PropertyChangedEventArgs e) => Rebuild();

    private void Rebuild()
    {
        var selectedId = SelectedNode?.Id;
        var selectedKind = SelectedNode?.Kind;
        Tree.Items.Clear();

        var engine = CreateItem("server", _language["RegisteredServersDatabaseEngine"],
            new RegisteredServerNode(RegisteredServerNodeKind.DatabaseEngine), null);
        var local = CreateItem("folder", _language["RegisteredServersLocalGroups"],
            new RegisteredServerNode(RegisteredServerNodeKind.LocalServerGroups, _store.Root), null);
        AddChildren(local, _store.Root);
        local.IsExpanded = true;
        engine.Items.Add(local);
        engine.IsExpanded = true;
        Tree.Items.Add(engine);

        Tree.SelectedItem = selectedId is { } id ? FindItem(id) ?? local
            : selectedKind is { } kind ? FindItem(kind) : null;
    }

    private void AddChildren(TreeViewItem parent, RegisteredServerGroup group)
    {
        foreach (var child in group.Groups.OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            var item = CreateItem("folder", child.Name, new RegisteredServerNode(RegisteredServerNodeKind.Group, child),
                string.IsNullOrEmpty(child.Description) ? null : child.Description);
            AddChildren(item, child);
            item.IsExpanded = !_collapsed.Contains(child.Id);
            var id = child.Id;
            item.PropertyChanged += (_, args) =>
            {
                if (args.Property != TreeViewItem.IsExpandedProperty)
                    return;
                if (item.IsExpanded)
                    _collapsed.Remove(id);
                else
                    _collapsed.Add(id);
            };
            parent.Items.Add(item);
        }
        foreach (var server in group.Servers.OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            // P2-004 §5: servers show the registered name; the tooltip shows the real server name and description.
            var tip = string.IsNullOrEmpty(server.Description)
                ? server.Profile.Server
                : _language.Format("RegisteredServerToolTip", server.Profile.Server, server.Description);
            parent.Items.Add(CreateItem("server", server.Name, new RegisteredServerNode(RegisteredServerNodeKind.Server, Server: server), tip));
        }
    }

    private TreeViewItem CreateItem(string icon, string text, RegisteredServerNode node, string? tip)
    {
        var header = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            Children =
            {
                new ObjectExplorerIconImage { IconKey = icon },
                new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center }
            }
        };
        var item = new TreeViewItem { Header = header, Tag = node };
        AutomationProperties.SetName(item, text);
        if (tip != null)
        {
            ToolTip.SetTip(header, tip);
            AutomationProperties.SetHelpText(item, tip);
        }
        item.ContextRequested += (_, e) =>
        {
            if (!ReferenceEquals((e.Source as Control)?.FindAncestorOfType<TreeViewItem>(includeSelf: true), item))
                return;
            Tree.SelectedItem = item;
            var menu = BuildContextMenu(node);
            if (menu.Items.Count == 0)
                return;
            menu.Open(item);
            e.Handled = true;
        };
        return item;
    }
}
