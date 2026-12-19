using Avalonia.Controls;
using Dock.Model.Avalonia.Controls;
using Dock.Model.Controls;
using Dock.Model.Core.Events;
using Tsdm.Core;
using Tsdm.Data;

namespace Tsdm.App;

/// <summary>Object Explorer commands for XEvent Profiler and Extended Events sessions: Launch Session,
/// Start Session and Stop Session, and the live viewer tabs they open (P2-014 §6, §7).</summary>
internal sealed class XEventProfilerCommands
{
    private readonly Window _owner;
    private readonly Localizer _language;
    private readonly ObjectExplorerModel _explorer;
    private readonly CommandRegistry _commands;
    private readonly ShellDockFactory _factory;
    private readonly Func<IRootDock> _layout;
    private readonly Func<bool> _canOpenDocument;
    private readonly Action<Document> _insertDocument;
    private readonly Action<Document> _activateDocument;
    private readonly HashSet<string> _busy = new(StringComparer.Ordinal);
    private int _viewerNumber;

    public XEventProfilerCommands(Window owner, Localizer language, ObjectExplorerModel explorer, CommandRegistry commands,
        ShellDockFactory factory, Func<IRootDock> layout, Func<bool> canOpenDocument,
        Action<Document> insertDocument, Action<Document> activateDocument)
    {
        _owner = owner;
        _language = language;
        _explorer = explorer;
        _commands = commands;
        _factory = factory;
        _layout = layout;
        _canOpenDocument = canOpenDocument;
        _insertDocument = insertDocument;
        _activateDocument = activateDocument;

        commands.Global.Register(XEventProfiler.LaunchSessionCommandName, () => _ = LaunchSelectedAsync(), CanLaunchSelected);
        commands.Global.Register(XEventProfiler.StartSessionCommandName, () => _ = SetSelectedStateAsync(start: true),
            () => CanChange(XEventProfiler.CanStart));
        commands.Global.Register(XEventProfiler.StopSessionCommandName, () => _ = SetSelectedStateAsync(start: false),
            () => CanChange(XEventProfiler.CanStop));
        factory.DockableClosed += OnDockableClosed;
        owner.Closed += (_, _) =>
        {
            foreach (var view in OpenViewers())
                view.Dispose();
        };
    }

    /// <summary>P2-014 §7.4 (DLG-010 XEvent Profiler option): stop the session when its viewer closes.</summary>
    public bool StopSessionWhenViewerClosed { get; set; } = XEventProfiler.DefaultStopSessionWhenViewerClosed;

    private bool CanLaunchSelected() =>
        _canOpenDocument() &&
        _explorer.SelectedNode is { ServerRoot.Connection: IXEventSessionControl } node &&
        XEventProfiler.GetDefinition(node) is { } definition &&
        !_busy.Contains(BusyKey(node.ServerRoot, definition.SessionName));

    private bool CanChange(Func<ObjectExplorerNode?, bool> applies) =>
        _explorer.SelectedNode is { ServerRoot.Connection: IXEventSessionControl } node &&
        applies(node) &&
        !_busy.Contains(BusyKey(node.ServerRoot, node.ObjectName!));

    // P2-014 §7.1: create the session if needed, start it, then attach the viewer.
    private async Task LaunchSelectedAsync()
    {
        if (!CanLaunchSelected() ||
            _explorer.SelectedNode is not { ServerRoot: { Connection: IXEventSessionControl control } serverRoot } node ||
            XEventProfiler.GetDefinition(node) is not { } definition)
            return;

        if (FindViewer(serverRoot, definition) is { } existing)
        {
            _activateDocument(existing.Tab);
            if (!existing.View.IsFeeding)
                await existing.View.StartAsync();
            return;
        }

        var key = BusyKey(serverRoot, definition.SessionName);
        _busy.Add(key);
        _commands.Refresh();
        try
        {
            await control.LaunchProfilerSessionAsync(definition);
        }
        catch (Exception error) when (XEventViewerView.IsSessionError(error))
        {
            await ShowErrorAsync("XEventLaunchErrorHeading", definition.SessionName, error);
            return;
        }
        finally
        {
            _busy.Remove(key);
            _commands.Refresh();
        }

        RefreshSessionFolder(node);
        var view = new XEventViewerView(_language, serverRoot, control, definition);
        view.SessionStateChanged += (_, _) => RefreshProfilerFolder(serverRoot);
        var serverName = serverRoot.Connection is { } connection && !string.IsNullOrWhiteSpace(connection.Facts.Server)
            ? connection.Facts.Server : serverRoot.BaseText;
        var tab = new Document
        {
            Id = FormattableString.Invariant($"xevent-viewer-{++_viewerNumber}"),
            Title = _language.Format("XEventViewerTabTitle", serverName, node.Text),
            Content = view
        };
        _insertDocument(tab);
        view.BeginFeed();
    }

    // P2-014 §6: Start Session / Stop Session on a profiler or Management session node.
    private async Task SetSelectedStateAsync(bool start)
    {
        if (_explorer.SelectedNode is not { ServerRoot: { Connection: IXEventSessionControl control } serverRoot } node ||
            XEventProfiler.GetSessionName(node) is not { } sessionName ||
            !(start ? XEventProfiler.CanStart(node) : XEventProfiler.CanStop(node)))
            return;

        var key = BusyKey(serverRoot, sessionName);
        if (!_busy.Add(key))
            return;
        _commands.Refresh();
        try
        {
            await control.SetSessionStateAsync(sessionName, start);
        }
        catch (Exception error) when (XEventViewerView.IsSessionError(error))
        {
            await ShowErrorAsync(start ? "XEventStartErrorHeading" : "XEventStopErrorHeading", sessionName, error);
            return;
        }
        finally
        {
            _busy.Remove(key);
            _commands.Refresh();
        }

        RefreshSessionFolder(node);
    }

    private void OnDockableClosed(object? sender, DockableClosedEventArgs args)
    {
        if (args.Dockable is not Document { Content: XEventViewerView view })
            return;
        var stop = view.Close() && StopSessionWhenViewerClosed;
        if (stop && _explorer.Roots.Contains(view.ServerRoot) && view.ServerRoot.Connection is IXEventSessionControl control)
            _ = StopAfterCloseAsync(control, view);
    }

    private async Task StopAfterCloseAsync(IXEventSessionControl control, XEventViewerView view)
    {
        try
        {
            await control.SetSessionStateAsync(view.Definition.SessionName, start: false);
            RefreshProfilerFolder(view.ServerRoot);
        }
        catch (Exception error) when (XEventViewerView.IsSessionError(error))
        {
            await ShowErrorAsync("XEventStopErrorHeading", view.Definition.SessionName, error);
        }
    }

    private (Document Tab, XEventViewerView View)? FindViewer(ObjectExplorerNode serverRoot, XEventProfilerSessionDefinition definition) =>
        _factory.GetOpenDocuments(_layout()).OfType<Document>()
            .Where(doc => doc.Content is XEventViewerView open && open.ServerRoot == serverRoot &&
                open.Definition.SessionName == definition.SessionName)
            .Select(doc => ((Document, XEventViewerView)?)(doc, (XEventViewerView)doc.Content!))
            .FirstOrDefault();

    private IEnumerable<XEventViewerView> OpenViewers() =>
        _factory.GetOpenDocuments(_layout()).OfType<Document>().Select(doc => doc.Content).OfType<XEventViewerView>().ToArray();

    // OE-003: the session icon follows the server once its folder reloads.
    private void RefreshSessionFolder(ObjectExplorerNode node)
    {
        if (node.Parent is { } folder)
            _ = _explorer.RefreshNodeAsync(folder);
    }

    private void RefreshProfilerFolder(ObjectExplorerNode serverRoot)
    {
        if (serverRoot.Children.FirstOrDefault(child => child.FolderKind == ObjectExplorerFolderKind.XEventProfiler) is { } folder &&
            (folder.HasCompletedLoad || folder.IsExpanded))
            _ = _explorer.RefreshNodeAsync(folder);
    }

    private Task ShowErrorAsync(string headingKey, string sessionName, Exception error) =>
        new ErrorDialog(_language["XEventErrorTitle"], _language.Format(headingKey, sessionName), OperationErrors.Capture(error))
        {
            RequestedThemeVariant = _owner.RequestedThemeVariant
        }.ShowDialog(_owner);

    private static string BusyKey(ObjectExplorerNode serverRoot, string sessionName) =>
        $"{serverRoot.NodeKey}|{sessionName}";
}
