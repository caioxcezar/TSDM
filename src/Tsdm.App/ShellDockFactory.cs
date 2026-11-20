using Avalonia;
using Dock.Avalonia.Controls;
using Dock.Model.Avalonia.Core;
using Tsdm.Core;
using Avalonia.Automation;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Threading;
using Dock.Model.Avalonia;
using Dock.Model.Avalonia.Controls;
using Dock.Model.Avalonia.Json;
using Dock.Model.Controls;
using Dock.Model.Core;
using Dock.Settings;

namespace Tsdm.App;

internal sealed class ShellDockFactory : Factory, IDockWindowHostFactory
{
    internal const string NativeToolWindowId = "TsdmToolWindow";
    private IDockable? _explicitlyFloatingTool;

    private const string ExplorerId = "Object Explorer";
    private readonly Localizer _language;
    private readonly AvaloniaDockSerializer _serializer = new();

    public ShellDockFactory(Localizer language)
    {
        _language = language;
        DockableUnpinned += (_, e) => Dispatcher.UIThread.Post(() => RestoreUnpinnedSize(e.Dockable));
    }

    public override void FloatDockable(IDockable dockable, DockWindowOptions? options)
    {
        var previous = _explicitlyFloatingTool;
        _explicitlyFloatingTool = dockable is ITool ? dockable : null;
        try
        {
            base.FloatDockable(dockable, options);
        }
        finally
        {
            _explicitlyFloatingTool = previous;
        }
    }

    public override IDockWindow? CreateWindowFrom(IDockable dockable)
    {
        var source = dockable.Owner as IToolDock;
        var window = base.CreateWindowFrom(dockable);
        if (window != null && window.Layout?.ActiveDockable is IToolDock pane &&
            (ReferenceEquals(_explicitlyFloatingTool, dockable) ||
             DockSettings.ResolveFloatingWindowHostMode(FindRoot(dockable)) != DockFloatingWindowHostMode.Managed))
        {
            window.Id = NativeToolWindowId;
            if (source != null && !ReferenceEquals(source, pane))
                pane.Proportion = source.Proportion;
        }
        return window;
    }

    public IHostWindow? CreateHostWindow(IDockWindow window)
    {
        if (window.Id != NativeToolWindowId)
            return GetHostWindow(window.Id);

        window.OwnerMode = DockWindowOwnerMode.None;
        var title = (window.Layout?.ActiveDockable as IDock)?.ActiveDockable?.Title;
        window.Title = _language.Format("ToolWindowTitle", title ?? _language["ProductName"]);
        return new FloatingToolWindow();
    }

    internal event Action? ToolReturned;

    public void DockToolInMainWindow(IDockable tool)
    {
        if (tool is not ITool || tool.Owner is not IToolDock source ||
            FindRoot(tool)?.Window is not { Id: NativeToolWindowId, Owner: IRootDock main } window ||
            FindDockable(main, d => d.Id == "documents") is not IDocumentDock documents)
            return;

        var destination = FindDockable(main, d => d is IToolDock && d.Id == source.Id &&
            FindRoot(d) == main) as IToolDock;
        if (destination != null)
        {
            MoveDockable(source, destination, tool, targetDockable: null);
            RestoreFocusIfHostRemains();
            return;
        }

        var pane = CreateToolDock();
        pane.Id = source.Id;
        pane.Alignment = source.Alignment;
        var edge = source.Alignment switch
        {
            Alignment.Right => DockOperation.Right,
            Alignment.Top => DockOperation.Top,
            Alignment.Bottom => DockOperation.Bottom,
            _ => DockOperation.Left
        };
        SplitToDock(documents, pane, edge);
        var proportion = source.Proportion;
        MoveDockable(source, pane, tool, targetDockable: null);
        var available = pane.Proportion + documents.Proportion;
        if (proportion > 0 && proportion < available)
        {
            pane.Proportion = proportion;
            documents.Proportion = available - proportion;
        }
        RestoreFocusIfHostRemains();

        void RestoreFocusIfHostRemains()
        {
            // Removing the last tool closes the host and raises WindowRemoved.
            if (window.Host != null && FindRoot(tool) == main)
                ToolReturned?.Invoke();
        }
    }

    private static void RestoreUnpinnedSize(IDockable? tool)
    {
        // Dock serializes the flyout bounds, but a collapsed pane's split proportion is zero.
        if (tool?.Owner is not ToolDock { Proportion: 0, Owner: ProportionalDock parent } pane)
            return;
        parent.GetVisibleBounds(out _, out _, out var width, out var height);
        tool.GetPinnedBounds(out _, out _, out var toolWidth, out var toolHeight);
        var fraction = parent.Orientation == Orientation.Horizontal ? toolWidth / width : toolHeight / height;
        if (fraction is not (> 0 and < 1) || parent.VisibleDockables == null)
            return;
        foreach (var sibling in parent.VisibleDockables.Where(d => d != pane && d.Proportion > 0))
            sibling.Proportion *= 1 - fraction;
        pane.Proportion = fraction;
    }

    public override IRootDock CreateLayout()
    {
        var explorer = new Tool { Id = ExplorerId };
        var left = new ToolDock
        {
            Id = "explorer-dock",
            Alignment = Alignment.Left,
            Proportion = 300d / 1280,
            ActiveDockable = explorer,
            VisibleDockables = CreateList<IDockable>(explorer)
        };
        var documents = new DocumentDock { Id = "documents", IsCollapsable = false };
        var panes = new ProportionalDock
        {
            Orientation = Orientation.Horizontal,
            ActiveDockable = documents,
            VisibleDockables = CreateList<IDockable>(left, new ProportionalDockSplitter(), documents)
        };
        var root = (RootDock)CreateRootDock();
        root.ActiveDockable = panes;
        root.VisibleDockables = CreateList<IDockable>(panes);
        return root;
    }

    public RootDock Restore(string json)
    {
        var root = _serializer.Deserialize<RootDock>(json);
        if (root?.VisibleDockables is not { Count: > 0 } || FindDockable(root, d => d.Id == "documents") is not DocumentDock)
            throw new InvalidDataException(_language["DocumentWellMissing"]);

        // The edge strips bind to Count, which must notify when a tool is pinned or unpinned.
        root.LeftPinnedDockables = new AvaloniaList<IDockable>(root.LeftPinnedDockables ?? []);
        root.RightPinnedDockables = new AvaloniaList<IDockable>(root.RightPinnedDockables ?? []);
        root.TopPinnedDockables = new AvaloniaList<IDockable>(root.TopPinnedDockables ?? []);
        root.BottomPinnedDockables = new AvaloniaList<IDockable>(root.BottomPinnedDockables ?? []);
        return root;
    }

    public void BindContent(IRootDock root)
    {
        var pinnedOrHidden = new[] { root.LeftPinnedDockables, root.RightPinnedDockables,
            root.TopPinnedDockables, root.BottomPinnedDockables, root.HiddenDockables };
        var explorer = (FindDockable(root, d => d.Id == ExplorerId)
            ?? pinnedOrHidden.OfType<IList<IDockable>>().SelectMany(list => list).FirstOrDefault(d => d.Id == ExplorerId)) as Tool;
        if (explorer != null)
        {
            var tree = new TreeView();
            tree.Bind(AutomationProperties.NameProperty, LocExtension.Bind(_language, "ObjectExplorer"));
            BindTitle(explorer, "ObjectExplorer");
            explorer.Content = tree;
        }
        if (FindDockable(root, d => d.Id == "documents") is DocumentDock documents)
            documents.EmptyContent = string.Empty;
        InitLayout(root);
        // A new session restores tool placement and starts with an empty document well.
        while (FindDockable(root, d => d is IDocument and not ITool) is IDocument document)
            RemoveDockable(document, collapse: true);
    }

    internal void BindTitle(DockableBase dockable, string key) =>
        dockable.Bind(DockableBase.TitleProperty, LocExtension.Bind(_language, key));

    public string Serialize(IRootDock root) => _serializer.Serialize((RootDock)root);
}
