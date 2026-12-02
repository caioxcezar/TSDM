using System.ComponentModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Kind of a Solution Explorer tree node (P2-005 §4).</summary>
internal enum SolutionNodeKind
{
    Solution,
    Project,
    ConnectionsFolder,
    QueriesFolder,
    MiscellaneousFolder,
    Connection,
    Query,
    MiscellaneousFile
}

/// <summary>Identifies what a Solution Explorer tree item shows.</summary>
internal sealed record SolutionNode(SolutionNodeKind Kind, SqlProject? Project = null, string? Path = null, string? Name = null);

/// <summary>Actions Solution Explorer asks its host to carry out (P2-005 §5–§7).</summary>
internal interface ISolutionExplorerHost
{
    Task OpenItemAsync(SqlProject project, string path);
    Task AddNewItemAsync(SqlProject project);
    Task AddExistingItemAsync(SqlProject project);
    Task AddNewProjectAsync();
    Task AddExistingProjectAsync();
    Task RemoveProjectAsync(SqlProject project);
    Task NewConnectionAsync(SqlProject project);
    Task NewQueryAsync(SqlProject project, string connection);
    Task RemoveConnectionAsync(SqlProject project, string connection);
    Task RenameItemAsync(SqlProject project, string path);
    Task RemoveItemAsync(SqlProject project, string path, bool deleteFile);
    Task TransferAsync(SqlProject source, string path, SqlProject target, bool copy);
}

/// <summary>Solution Explorer tool window (P2-005 §4–§6): toolbar, the solution ▸ project ▸
/// Connections / Queries / Miscellaneous tree, context menus, F2 rename, Del delete, double-click
/// open, Cut/Copy/Paste and drag (move) or Ctrl+drag (copy) between projects.</summary>
internal sealed class SolutionExplorerView : DockPanel
{
    // Original 16×16 stroke icons.
    private static readonly Dictionary<string, string> IconGeometry = new(StringComparer.Ordinal)
    {
        ["Home"] = "M2,8 L8,2.5 L14,8 M4,6.5 V13.5 H12 V6.5 M6.8,13.5 V10 H9.2 V13.5",
        ["Refresh"] = "M13,8 A5,5 0 1 1 11.5,4.5 M13,2.5 V5.5 H10",
        ["Solution"] = "M2,3 H7 V8 H2 Z M9,3 H14 V8 H9 Z M5.5,8 V11 H11.5 V8 M8.5,11 V13.5",
        ["Project"] = "M2,4.5 L8,2 L14,4.5 V11.5 L8,14 L2,11.5 Z M2,4.5 L8,7 L14,4.5 M8,7 V14",
        ["Folder"] = "M1.5,4 H6 L7.5,5.5 H14.5 V12.5 H1.5 Z",
        ["Connection"] = "M5,2 V5 M11,2 V5 M3.5,5 H12.5 V8 A4.5,4.5 0 0 1 3.5,8 Z M8,12.5 V14.5",
        ["File"] = "M3.5,1.5 H9.5 L12.5,4.5 V14.5 H3.5 Z M9.5,1.5 V4.5 H12.5"
    };

    private const double DragThreshold = 5;
    private static readonly DataFormat<string> ItemDragFormat = DataFormat.CreateStringApplicationFormat("tsdm-solution-item");

    private readonly Localizer _language;
    private readonly SolutionWorkspace _workspace;
    private (SqlProject Project, string Path, bool Copy)? _clipboard;
    private Point? _dragStart;
    private PointerPressedEventArgs? _dragPressedArgs;
    private SolutionNode? _dragCandidate;

    public SolutionExplorerView(Localizer language, SolutionWorkspace workspace)
    {
        _language = language;
        _workspace = workspace;

        Name = "SolutionExplorerView";
        this.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "SolutionExplorer"));

        var toolbar = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 2,
            Margin = new Thickness(4, 2),
            Children =
            {
                CreateButton("Home", "SolutionExplorerHomeTooltip", CollapseToSolution),
                CreateButton("Refresh", "SolutionExplorerRefreshTooltip", Refresh)
            }
        };
        var toolbarBorder = new Border { Classes = { "toolbar" }, Child = toolbar };
        DockPanel.SetDock(toolbarBorder, Avalonia.Controls.Dock.Top);
        Children.Add(toolbarBorder);

        Tree = new TreeView { Name = "SolutionExplorerTree", SelectionMode = SelectionMode.Single };
        Tree.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "SolutionExplorer"));
        Tree.AddHandler(DoubleTappedEvent, (_, e) =>
        {
            if ((e.Source as Control)?.FindAncestorOfType<TreeViewItem>(includeSelf: true)?.Tag is SolutionNode node)
                _ = ActivateAsync(node);
        }, RoutingStrategies.Bubble, handledEventsToo: true);
        Tree.AddHandler(KeyDownEvent, OnTreeKeyDown, RoutingStrategies.Tunnel);
        Tree.AddHandler(PointerPressedEvent, OnTreePointerPressed, RoutingStrategies.Tunnel);
        Tree.AddHandler(PointerMovedEvent, OnTreePointerMoved, RoutingStrategies.Tunnel);
        Tree.AddHandler(PointerReleasedEvent, (_, _) => ClearDragCandidate(), RoutingStrategies.Tunnel);
        DragDrop.SetAllowDrop(Tree, true);
        Tree.AddHandler(DragDrop.DragOverEvent, OnTreeDragOver);
        Tree.AddHandler(DragDrop.DropEvent, OnTreeDrop);
        Children.Add(Tree);

        _workspace.Changed += WorkspaceChanged;
        AttachedToVisualTree += (_, _) => _language.PropertyChanged += LanguageChanged;
        DetachedFromVisualTree += (_, _) => _language.PropertyChanged -= LanguageChanged;
        Rebuild();
    }

    internal TreeView Tree { get; }

    /// <summary>Receives the actions chosen in the tree; set by the shell.</summary>
    internal ISolutionExplorerHost? Host { get; set; }

    internal SolutionNode? SelectedNode => (Tree.SelectedItem as TreeViewItem)?.Tag as SolutionNode;

    /// <summary>The project of the selected node, or the only project of the solution.</summary>
    internal SqlProject? SelectedProject =>
        SelectedNode?.Project ?? (_workspace.Current?.Projects is { Count: 1 } projects ? projects[0] : null);

    /// <summary>Finds the tree item for a node kind and, optionally, a path or name.</summary>
    internal TreeViewItem? FindItem(SolutionNodeKind kind, string? pathOrName = null) =>
        Descendants(Tree.Items.OfType<TreeViewItem>()).FirstOrDefault(item => item.Tag is SolutionNode node &&
            node.Kind == kind && (pathOrName == null ||
                string.Equals(node.Path, pathOrName, StringComparison.Ordinal) ||
                string.Equals(node.Name, pathOrName, StringComparison.Ordinal) ||
                (node.Kind is SolutionNodeKind.Project or SolutionNodeKind.ConnectionsFolder or SolutionNodeKind.QueriesFolder
                    or SolutionNodeKind.MiscellaneousFolder &&
                 string.Equals(node.Project?.Name, pathOrName, StringComparison.Ordinal))));

    /// <summary>Selects the item showing <paramref name="pathOrName"/>.</summary>
    internal bool Select(SolutionNodeKind kind, string? pathOrName = null)
    {
        if (FindItem(kind, pathOrName) is not { } item)
            return false;
        Tree.SelectedItem = item;
        return true;
    }

    /// <summary>Builds the context menu for a node (P2-005 §6).</summary>
    internal ContextMenu BuildContextMenu(SolutionNode node)
    {
        var menu = new ContextMenu();
        var project = node.Project;
        switch (node.Kind)
        {
            case SolutionNodeKind.Solution:
                menu.Items.Add(Submenu("SolutionExplorerAdd",
                    Item("SolutionExplorerNewProject", () => Host?.AddNewProjectAsync()),
                    Item("SolutionExplorerExistingProject", () => Host?.AddExistingProjectAsync())));
                break;
            case SolutionNodeKind.Project:
                menu.Items.Add(AddSubmenu(project!));
                menu.Items.Add(Item("SolutionExplorerPaste", () => PasteAsync(project!), _clipboard != null));
                menu.Items.Add(new Separator());
                menu.Items.Add(Item("SolutionExplorerRemove", () => Host?.RemoveProjectAsync(project!)));
                break;
            case SolutionNodeKind.QueriesFolder or SolutionNodeKind.MiscellaneousFolder:
                menu.Items.Add(AddSubmenu(project!));
                menu.Items.Add(Item("SolutionExplorerPaste", () => PasteAsync(project!), _clipboard != null));
                break;
            case SolutionNodeKind.ConnectionsFolder:
                menu.Items.Add(Item("SolutionExplorerNewConnection", () => Host?.NewConnectionAsync(project!)));
                break;
            case SolutionNodeKind.Connection:
                menu.Items.Add(Item("SolutionExplorerNewQuery", () => Host?.NewQueryAsync(project!, node.Name!)));
                menu.Items.Add(Item("SolutionExplorerRemove", () => Host?.RemoveConnectionAsync(project!, node.Name!)));
                break;
            case SolutionNodeKind.Query or SolutionNodeKind.MiscellaneousFile:
                menu.Items.Add(Item("SolutionExplorerOpen", () => Host?.OpenItemAsync(project!, node.Path!)));
                menu.Items.Add(new Separator());
                menu.Items.Add(Item("SolutionExplorerCut", () => SetClipboard(node, copy: false), gesture: "Ctrl+X"));
                menu.Items.Add(Item("SolutionExplorerCopy", () => SetClipboard(node, copy: true), gesture: "Ctrl+C"));
                menu.Items.Add(Item("SolutionExplorerPaste", () => PasteAsync(project!), _clipboard != null, "Ctrl+V"));
                menu.Items.Add(Item("SolutionExplorerRemove", () => Host?.RemoveItemAsync(project!, node.Path!, false)));
                menu.Items.Add(Item("SolutionExplorerDelete", () => Host?.RemoveItemAsync(project!, node.Path!, true), gesture: "Delete"));
                menu.Items.Add(Item("SolutionExplorerRename", () => Host?.RenameItemAsync(project!, node.Path!), gesture: "F2"));
                break;
        }
        return menu;
    }

    /// <summary>Cut (move) or Copy the item to Solution Explorer's own clipboard.</summary>
    internal void SetClipboard(SolutionNode node, bool copy)
    {
        if (node is { Project: { } project, Path: { } path, Kind: SolutionNodeKind.Query or SolutionNodeKind.MiscellaneousFile })
            _clipboard = (project, path, copy);
    }

    /// <summary>Pastes the clipboard item into <paramref name="target"/>; a cut item is pasted once.</summary>
    internal Task PasteAsync(SqlProject target)
    {
        if (_clipboard is not { } entry || Host is null)
            return Task.CompletedTask;
        if (!entry.Copy)
            _clipboard = null;
        return Host.TransferAsync(entry.Project, entry.Path, target, entry.Copy);
    }

    private Task ActivateAsync(SolutionNode node) => node switch
    {
        { Kind: SolutionNodeKind.Query or SolutionNodeKind.MiscellaneousFile, Project: { } project, Path: { } path } =>
            Host?.OpenItemAsync(project, path) ?? Task.CompletedTask,
        { Kind: SolutionNodeKind.Connection, Project: { } project, Name: { } name } =>
            Host?.NewQueryAsync(project, name) ?? Task.CompletedTask,
        _ => Task.CompletedTask
    };

    private void OnTreeKeyDown(object? sender, KeyEventArgs e)
    {
        if (SelectedNode is not { } node)
            return;
        var isFile = node is { Kind: SolutionNodeKind.Query or SolutionNodeKind.MiscellaneousFile, Project: not null, Path: not null };
        Task? action = (e.Key, e.KeyModifiers) switch
        {
            (Key.Enter, KeyModifiers.None) => ActivateAsync(node),
            (Key.F2, KeyModifiers.None) when isFile => Host?.RenameItemAsync(node.Project!, node.Path!),
            (Key.Delete, KeyModifiers.None) when isFile => Host?.RemoveItemAsync(node.Project!, node.Path!, true),
            (Key.X, KeyModifiers.Control) when isFile => Done(() => SetClipboard(node, copy: false)),
            (Key.C, KeyModifiers.Control) when isFile => Done(() => SetClipboard(node, copy: true)),
            (Key.V, KeyModifiers.Control) when node.Project != null => PasteAsync(node.Project),
            _ => null
        };
        if (action != null)
            e.Handled = true;

        static Task Done(Action act)
        {
            act();
            return Task.CompletedTask;
        }
    }

    private void OnTreePointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(Tree).Properties.IsLeftButtonPressed)
            return;
        if ((e.Source as Control)?.FindAncestorOfType<TreeViewItem>(includeSelf: true)?.Tag is
            SolutionNode { Kind: SolutionNodeKind.Query or SolutionNodeKind.MiscellaneousFile } node)
        {
            _dragStart = e.GetPosition(Tree);
            _dragPressedArgs = e;
            _dragCandidate = node;
        }
    }

    private async void OnTreePointerMoved(object? sender, PointerEventArgs e)
    {
        if (_dragStart is not { } start || _dragPressedArgs is not { } pressed || _dragCandidate is not { Path: { } path })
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
        data.Add(DataTransferItem.Create(ItemDragFormat, path));
        await DragDrop.DoDragDropAsync(pressed, data, DragDropEffects.Move | DragDropEffects.Copy);
    }

    private void ClearDragCandidate()
    {
        _dragStart = null;
        _dragPressedArgs = null;
        _dragCandidate = null;
    }

    private void OnTreeDragOver(object? sender, DragEventArgs e)
    {
        if (e.DataTransfer.TryGetValue(ItemDragFormat) == null || DropTarget(e.Source as Control) == null)
        {
            e.DragEffects = DragDropEffects.None;
            return;
        }
        e.DragEffects = e.KeyModifiers.HasFlag(KeyModifiers.Control) ? DragDropEffects.Copy : DragDropEffects.Move;
        e.Handled = true;
    }

    private void OnTreeDrop(object? sender, DragEventArgs e)
    {
        if (e.DataTransfer.TryGetValue(ItemDragFormat) is not { } path || DropTarget(e.Source as Control) is not { } target ||
            _workspace.Current is not { } solution || SqlSolutionItems.FindProject(solution, path) is not { } source)
            return;
        e.Handled = true;
        // Drag moves; Ctrl+drag copies (P2-005 §5).
        _ = Host?.TransferAsync(source, path, target, e.KeyModifiers.HasFlag(KeyModifiers.Control));
    }

    private static SqlProject? DropTarget(Control? source) =>
        (source?.FindAncestorOfType<TreeViewItem>(includeSelf: true)?.Tag as SolutionNode)?.Project;

    private MenuItem AddSubmenu(SqlProject project) =>
        Submenu("SolutionExplorerAdd",
            Item("SolutionExplorerNewItem", () => Host?.AddNewItemAsync(project), gesture: "Ctrl+Shift+A"),
            Item("SolutionExplorerExistingItem", () => Host?.AddExistingItemAsync(project), gesture: "Shift+Alt+A"));

    private MenuItem Submenu(string key, params MenuItem[] items)
    {
        var menu = new MenuItem { Name = key };
        menu.Bind(MenuItem.HeaderProperty, LocExtension.Bind(_language, key));
        foreach (var item in items)
            menu.Items.Add(item);
        return menu;
    }

    private MenuItem Item(string key, Func<Task?> action, bool enabled = true, string? gesture = null)
    {
        var item = new MenuItem { Name = key, IsEnabled = enabled };
        item.Bind(MenuItem.HeaderProperty, LocExtension.Bind(_language, key));
        if (gesture != null)
            item.InputGesture = KeyGesture.Parse(gesture);
        item.Click += (_, _) => _ = action();
        return item;
    }

    private MenuItem Item(string key, Action action, bool enabled = true, string? gesture = null) =>
        Item(key, () =>
        {
            action();
            return Task.CompletedTask;
        }, enabled, gesture);

    private static IEnumerable<TreeViewItem> Descendants(IEnumerable<TreeViewItem> items)
    {
        foreach (var item in items)
        {
            yield return item;
            foreach (var child in Descendants(item.Items.OfType<TreeViewItem>()))
                yield return child;
        }
    }

    /// <summary>Top-level tree item, or null when no solution is open.</summary>
    internal TreeViewItem? SolutionItem => Tree.Items.OfType<TreeViewItem>().FirstOrDefault();

    /// <summary>Re-reads the open solution's project files from disk and rebuilds the tree.</summary>
    internal void Refresh()
    {
        if (_workspace.Current is { } solution)
        {
            for (var i = 0; i < solution.Projects.Count; i++)
            {
                try
                {
                    if (File.Exists(solution.Projects[i].FilePath))
                        solution.Projects[i] = SqlSolutionFiles.LoadProject(solution.Projects[i].FilePath);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
                {
                    // Keep the in-memory project when its file cannot be read.
                }
            }
        }
        Rebuild();
    }

    private void CollapseToSolution()
    {
        if (SolutionItem is not { } root)
            return;
        foreach (var item in root.Items.OfType<TreeViewItem>())
            item.IsExpanded = false;
        root.IsExpanded = true;
        Tree.SelectedItem = root;
    }

    private void WorkspaceChanged(object? sender, EventArgs e)
    {
        if (Dispatcher.UIThread.CheckAccess())
            Rebuild();
        else
            Dispatcher.UIThread.Post(Rebuild);
    }

    private void LanguageChanged(object? sender, PropertyChangedEventArgs e) => Rebuild();

    private void Rebuild()
    {
        Tree.Items.Clear();
        if (_workspace.Current is not { } solution)
            return;

        var countKey = solution.Projects.Count == 1 ? "SolutionExplorerSolutionOneProject" : "SolutionExplorerSolutionProjects";
        var root = CreateItem("Solution", _language.Format(countKey, solution.Name, solution.Projects.Count),
            new SolutionNode(SolutionNodeKind.Solution));
        foreach (var project in solution.Projects)
        {
            var projectItem = CreateItem("Project", project.Name, new SolutionNode(SolutionNodeKind.Project, project, project.FilePath));

            var connections = CreateFolder("SolutionExplorerConnections", SolutionNodeKind.ConnectionsFolder, project);
            foreach (var connection in project.Connections)
                connections.Items.Add(CreateItem("Connection", connection.Name,
                    new SolutionNode(SolutionNodeKind.Connection, project, Name: connection.Name)));

            var queries = CreateFolder("SolutionExplorerQueries", SolutionNodeKind.QueriesFolder, project);
            foreach (var query in project.Queries)
                queries.Items.Add(CreateItem("File", Path.GetFileName(query.Path),
                    new SolutionNode(SolutionNodeKind.Query, project, query.Path)));

            var misc = CreateFolder("SolutionExplorerMiscellaneous", SolutionNodeKind.MiscellaneousFolder, project);
            foreach (var file in project.Miscellaneous)
                misc.Items.Add(CreateItem("File", Path.GetFileName(file),
                    new SolutionNode(SolutionNodeKind.MiscellaneousFile, project, file)));

            projectItem.Items.Add(connections);
            projectItem.Items.Add(queries);
            projectItem.Items.Add(misc);
            projectItem.IsExpanded = true;
            root.Items.Add(projectItem);
        }
        root.IsExpanded = true;
        Tree.Items.Add(root);
    }

    private TreeViewItem CreateFolder(string key, SolutionNodeKind kind, SqlProject project)
    {
        var folder = CreateItem("Folder", _language[key], new SolutionNode(kind, project));
        folder.IsExpanded = true;
        return folder;
    }

    private TreeViewItem CreateItem(string icon, string text, SolutionNode node)
    {
        var header = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            Children = { CreateIcon(icon), new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center } }
        };
        var item = new TreeViewItem { Header = header, Tag = node };
        AutomationProperties.SetName(item, text);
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

    private Button CreateButton(string icon, string tooltipKey, Action action)
    {
        var button = new Button
        {
            Name = $"SolutionExplorerToolbar_{icon}",
            Content = CreateIcon(icon),
            Classes = { "standardToolButton" }
        };
        button.Click += (_, _) => action();
        button.Bind(ToolTip.TipProperty, LocExtension.Bind(_language, tooltipKey));
        button.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, tooltipKey));
        return button;
    }

    private static Control CreateIcon(string key)
    {
        var path = new Avalonia.Controls.Shapes.Path
        {
            Width = 16,
            Height = 16,
            Data = Geometry.Parse(IconGeometry[key]),
            StrokeThickness = 1.3,
            StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round,
            Stretch = Stretch.None
        };
        path.Bind(Avalonia.Controls.Shapes.Shape.StrokeProperty, new DynamicResourceExtension("TextBrush"));
        return path;
    }
}
