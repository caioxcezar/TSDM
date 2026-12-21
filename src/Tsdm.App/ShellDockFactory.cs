using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Avalonia;
using Dock.Model.Avalonia.Controls;
using Dock.Model.Avalonia.Core;
using Dock.Model.Avalonia.Json;
using Dock.Model.Controls;
using Dock.Model.Core;
using Dock.Settings;
using Tsdm.Core;

namespace Tsdm.App;

internal sealed class ShellDockFactory : Factory, IDockWindowHostFactory, IDockWindowClosePolicy
{
    internal const string NativeToolWindowId = "TsdmToolWindow";
    private const string NativeDocumentWindowId = "TsdmDocumentWindow";
    private IDockable? _explicitlyFloatingDockable;
    private IRootDock? _main;
    private readonly ConditionalWeakTable<Document, DocumentDock> _documentFloatOrigins = new();
    private readonly Dictionary<IDockable, (string Id, Alignment Edge, double Proportion)> _toolLocations = [];
    private readonly Dictionary<IDockable, IToolDock> _pinnedFrom = [];
    private readonly HashSet<IDockable> _hiddenAutoHide = [];
    private bool _pinningGroup;
    private bool _closingGroup;
    private bool _normalizingGroups;
    private const string HiddenToolsKey = "tsdmHiddenTools";
    internal const string PrimaryDocumentDockId = "documents";

    internal const double DefaultExplorerWidth = 300;
    internal const double DefaultWindowWidth = 1280;
    private const string ExplorerId = "Object Explorer";
    internal const string BookmarksId = "Bookmarks";
    internal const string SolutionExplorerId = "Solution Explorer";
    internal const string OutputId = "Output";
    internal const string ErrorListId = "ErrorList";
    internal const string PropertiesId = "Properties";
    internal const string TemplateBrowserId = "TemplateBrowser";
    internal const string RegisteredServersId = "Registered Servers";
    internal const string FindInFilesId = "FindInFiles";
    internal const string FindResults1Id = "FindResults1";
    internal const string FindResults2Id = "FindResults2";
    private readonly Localizer _language;
    private readonly CommandRegistry _commands;
    private readonly ObjectExplorerModel _explorer;
    private readonly BookmarkStore _bookmarks;
    private readonly OutputLogStore _outputLog;
    private readonly Func<KeyEventArgs, bool>? _handleShortcut;
    private readonly AvaloniaDockSerializer _serializer = new();
    private ObjectExplorerView? _explorerView;
    private BookmarksView? _bookmarksView;
    private SolutionExplorerView? _solutionExplorerView;
    private OutputWindowView? _outputView;
    internal ErrorListView? ErrorListView { get; private set; }
    internal event Action<ErrorListEntry>? DiagnosticNavigateRequested;
    internal SearchSessionState SearchState { get; init; } = new();
    internal FindInFilesView? FindInFilesView { get; private set; }
    internal FindResultsView? FindResults1View { get; private set; }
    internal FindResultsView? FindResults2View { get; private set; }
    internal event Action<FindInFilesMatch>? FindResultNavigateRequested;
    private IFindInFilesHost? _findInFilesHost;
    internal IFindInFilesHost? FindInFilesHost
    {
        get => _findInFilesHost;
        set
        {
            _findInFilesHost = value;
            if (FindInFilesView != null)
                FindInFilesView.Host = value;
        }
    }
    private PropertyGrid? _propertiesGrid;
    private IReadOnlyList<PropertyGridEntry> _properties = [];

    public ShellDockFactory(Localizer language, CommandRegistry commands, ObjectExplorerModel explorer,
        BookmarkStore bookmarks, OutputLogStore outputLog, KeyBindingMap keyMap,
        Func<KeyEventArgs, bool>? handleShortcut = null)
    {
        _language = language;
        _commands = commands;
        _explorer = explorer;
        _bookmarks = bookmarks;
        _outputLog = outputLog;
        KeyMap = keyMap;
        _handleShortcut = handleShortcut;
        HideToolsOnClose = true;
        DockableUnpinned += (_, e) =>
        {
            if (e.Dockable != null)
                _pinnedFrom.Remove(e.Dockable);
            Dispatcher.UIThread.Post(() => RestoreUnpinnedSize(e.Dockable));
        };
    }

    public override void FloatDockable(IDockable dockable, DockWindowOptions? options)
    {
        if (dockable is Document doc && doc is not ITool &&
            !(Settings?.Get(SettingsStore.MaintainPinStatus) ?? SettingsStore.MaintainPinStatus.DefaultValue))
        {
            MainWindow.SetIsDocumentPinned(doc, false);
        }
        var previous = _explicitlyFloatingDockable;
        _explicitlyFloatingDockable = dockable;
        try
        {
            base.FloatDockable(dockable, options);
        }
        finally
        {
            _explicitlyFloatingDockable = previous;
        }
    }

    public override IToolDock CreateToolDock()
    {
        var dock = base.CreateToolDock();
        if (string.IsNullOrEmpty(dock.Id))
            dock.Id = $"tool-dock-{Guid.NewGuid():N}";
        return dock;
    }

    public override IDocumentDock CreateDocumentDock()
    {
        var dock = base.CreateDocumentDock();
        if (string.IsNullOrEmpty(dock.Id))
            dock.Id = $"documents-group-{Guid.NewGuid():N}";
        dock.EmptyContent = string.Empty;
        dock.IsCollapsable = true;
        return dock;
    }

    public override IDockWindow? CreateWindowFrom(IDockable dockable)
    {
        if (dockable is Document document && document.Owner is DocumentDock group && FindRoot(group) == _main)
        {
            _documentFloatOrigins.Remove(document);
            _documentFloatOrigins.Add(document, group);
        }
        var source = dockable.Owner as IToolDock;
        if (source != null && FindRoot(source) == _main && source.Alignment != Alignment.Unset)
        {
            var id = string.IsNullOrEmpty(source.Id) ? $"tool-dock-{Guid.NewGuid():N}" : source.Id;
            _toolLocations[dockable] = (id, source.Alignment, source.Proportion);
        }
        var window = base.CreateWindowFrom(dockable);
        if (window != null && window.Layout?.ActiveDockable is IToolDock pane &&
            (ReferenceEquals(_explicitlyFloatingDockable, dockable) ||
             DockSettings.ResolveFloatingWindowHostMode(FindRoot(dockable)) != DockFloatingWindowHostMode.Managed))
        {
            window.Id = NativeToolWindowId;
            if (source != null && !ReferenceEquals(source, pane))
                pane.Proportion = source.Proportion;
        }
        else if (window != null && dockable is Document && ReferenceEquals(_explicitlyFloatingDockable, dockable))
        {
            window.Id = NativeDocumentWindowId;
        }
        return window;
    }

    public IHostWindow? CreateHostWindow(IDockWindow window)
    {
        if (PreserveLayoutOnHostClose(window))
            return null;
        if (window.Id != NativeToolWindowId)
        {
            var host = window.Id == NativeDocumentWindowId ? new HostWindow() : GetHostWindow(window.Id);
            // Floated documents get a plain native host; route shell shortcuts (for example
            // Shift+Alt+Enter, SH-006 §8) through the main window's key engine.
            if (host is Window native && _handleShortcut is { } handleShortcut)
                native.AddHandler(InputElement.KeyDownEvent, (_, e) =>
                {
                    if (!e.Handled && handleShortcut(e))
                        e.Handled = true;
                }, RoutingStrategies.Tunnel);
            return host;
        }

        var ownerSetting = Settings?.Get(SettingsStore.FloatingWindowOwner) ?? SettingsStore.FloatingWindowOwner.DefaultValue;
        window.OwnerMode = ownerSetting == FloatingWindowOwnerOption.None
            ? DockWindowOwnerMode.None
            : DockWindowOwnerMode.ParentWindow;
        var title = (window.Layout?.ActiveDockable as IDock)?.ActiveDockable?.Title;
        window.Title = _language.Format("ToolWindowTitle", title ?? _language["ProductName"]);
        return new FloatingToolWindow(_handleShortcut);
    }

    public bool PreserveLayoutOnHostClose(IDockWindow window) =>
        window.Layout is { IsEmpty: true, HiddenDockables.Count: > 0 };

    public override bool OnWindowClosing(IDockWindow? window)
    {
        if (!base.OnWindowClosing(window))
            return false;
        // Programmatic layout teardown untracks the host before requesting close.
        if (window is { Host.IsTracked: true, Layout: { ActiveDockable: IDock { ActiveDockable: ITool tool } } layout })
        {
            HideTool(tool, closeHost: false);
            return layout.IsEmpty;
        }
        return true;
    }

    internal SettingsStore? Settings { get; init; }

    /// <summary>The open solution shown by Solution Explorer (P2-005).</summary>
    internal SolutionWorkspace Solutions { get; init; } = new();

    internal SolutionExplorerView? SolutionExplorerView => _solutionExplorerView;

    /// <summary>Carries out the actions chosen in Solution Explorer (P2-005 §5–§7).</summary>
    internal ISolutionExplorerHost? SolutionHost
    {
        get => _solutionHost;
        set
        {
            _solutionHost = value;
            if (_solutionExplorerView != null)
                _solutionExplorerView.Host = value;
        }
    }

    private ISolutionExplorerHost? _solutionHost;

    /// <summary>Template library shown by the Template Browser (P2-003 §7.5, §10).</summary>
    internal TemplateLibrary Templates
    {
        get => _templates ??= new TemplateLibrary(TemplateLibrary.UserRootFor(
            Settings?.DataDirectory ?? Path.Combine(Path.GetTempPath(), $"tsdm-templates-{Environment.ProcessId}")));
        init => _templates = value;
    }

    private TemplateLibrary? _templates;
    private TemplateBrowserView? _templateBrowserView;
    private ITemplateBrowserHost? _templateHost;

    internal TemplateBrowserView? TemplateBrowserView => _templateBrowserView;

    /// <summary>Carries out the Template Browser's Open and Edit actions (P2-003 §7).</summary>
    internal ITemplateBrowserHost? TemplateHost
    {
        get => _templateHost;
        set
        {
            _templateHost = value;
            if (_templateBrowserView != null)
                _templateBrowserView.Host = value;
        }
    }

    /// <summary>Supplies the Registered Servers store (P2-004 §7.8); set by the shell.</summary>
    internal Func<RegisteredServerStore>? RegisteredServerStore { get; set; }

    internal RegisteredServersView? RegisteredServersView { get; private set; }

    /// <summary>Carries out the actions chosen in Registered Servers (P2-004 §6, §7).</summary>
    internal IRegisteredServersHost? RegisteredServersHost
    {
        get => _registeredServersHost;
        set
        {
            _registeredServersHost = value;
            if (RegisteredServersView != null)
                RegisteredServersView.Host = value;
        }
    }

    private IRegisteredServersHost? _registeredServersHost;

    /// <summary>Shows Registered Servers tabbed with Object Explorer on first use (P2-004 §4, Ctrl+Alt+G).</summary>
    internal RegisteredServersView? ShowRegisteredServers(IRootDock root)
    {
        var tool = FindTool(root, RegisteredServersId);
        if (tool == null)
        {
            tool = new Tool { Id = RegisteredServersId };
            if (FindTool(root, ExplorerId) is { Owner: IToolDock explorerPane } && FindRoot(explorerPane) == root)
            {
                BindRegisteredServers(tool);
                AddDockable(explorerPane, tool);
            }
            else
            {
                if (FindDockable(root, d => d.Id == "documents") is not IDocumentDock documents)
                    return null;
                var pane = CreateToolDock();
                pane.Id = "registered-servers-dock";
                pane.Alignment = Alignment.Left;
                SplitToDock(documents, pane, DockOperation.Left);
                pane.Proportion = DefaultExplorerWidth / DefaultWindowWidth;
                documents.Proportion = 1 - pane.Proportion;
                BindRegisteredServers(tool);
                AddDockable(pane, tool);
            }
        }
        else if (tool.Content is not global::Tsdm.App.RegisteredServersView)
        {
            BindRegisteredServers(tool);
        }
        if (tool.DockingState.HasFlag(DockingWindowState.Hidden))
        {
            RestoreDockable(tool);
            if (_hiddenAutoHide.Remove(tool))
                PinDockable(tool);
        }
        if (IsDockablePinned(tool))
            PreviewPinnedDockable(tool);
        SetActiveDockable(tool);
        if (FindRoot(tool)?.Window is { Host: null } window)
            window.Present(window.IsModal);
        ActivateWindow(tool);
        if (RegisteredServersView is { } view)
            FocusToolContent(view.Tree, view.FocusTree);
        return RegisteredServersView;
    }

    private void BindRegisteredServers(Tool tool)
    {
        if (RegisteredServersView == null && RegisteredServerStore?.Invoke() is { } store)
            RegisteredServersView = new RegisteredServersView(_language, store) { Host = _registeredServersHost };
        BindTitle(tool, "RegisteredServers");
        tool.Content = RegisteredServersView;
    }

    internal Func<ObjectExplorerNode, ScriptAsRequest, ScriptAsAction, ScriptAsTarget, Task>? ScriptRequested
    {
        get => _scriptRequested;
        set
        {
            if (_explorerView != null && _scriptRequested != null)
                _explorerView.ScriptRequested -= _scriptRequested;
            _scriptRequested = value;
            if (_explorerView != null && _scriptRequested != null)
                _explorerView.ScriptRequested += _scriptRequested;
        }
    }
    private Func<ObjectExplorerNode, ScriptAsRequest, ScriptAsAction, ScriptAsTarget, Task>? _scriptRequested;
    private bool _insertNewTabsToRight;
    internal bool InsertNewTabsToRight
    {
        get => Settings?.Get(SettingsStore.InsertNewTabsToRight) ?? _insertNewTabsToRight;
        set
        {
            try
            {
                Settings?.Set(SettingsStore.InsertNewTabsToRight, value);
                _insertNewTabsToRight = value;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine(_language.Format("TabSettingsWriteError", ex.Message));
            }
        }
    }

    private readonly HashSet<Document> _pendingClose = [];
    private Document? _approvedClose;

    public override bool OnDockableClosing(IDockable? dockable)
    {
        if (!base.OnDockableClosing(dockable))
            return false;
        if (dockable is not Document document || document == _approvedClose)
            return true;
        if (document.GetValue(QueryDocument.StateProperty) is { } query)
        {
            if (query.IsSaving || query.IsPreparing || _pendingClose.Contains(document))
                return false;
            if (!query.RequiresCloseConfirmation)
                return true;

            _pendingClose.Add(document);
            // Start close confirmation before queued output from a running query is displayed.
            Dispatcher.UIThread.Post(async () =>
            {
                try
                {
                    if (await query.ConfirmCloseAsync() && document.Owner is IDock)
                    {
                        _approvedClose = document;
                        CloseDockable(document);
                    }
                }
                finally
                {
                    _approvedClose = null;
                    _pendingClose.Remove(document);
                }
            }, DispatcherPriority.Send);
            return false;
        }
        if (document.GetValue(PlainTextDocument.StateProperty) is { } textDocument)
        {
            if (textDocument.IsSaving || _pendingClose.Contains(document))
                return false;
            if (!document.IsModified)
                return true;

            _pendingClose.Add(document);
            Dispatcher.UIThread.Post(async () =>
            {
                try
                {
                    if (await textDocument.ConfirmCloseAsync() && document.Owner is IDock)
                    {
                        _approvedClose = document;
                        CloseDockable(document);
                    }
                }
                finally
                {
                    _approvedClose = null;
                    _pendingClose.Remove(document);
                }
            });
            return false;
        }
        if (document.GetValue(TableDesignerDocument.StateProperty) is { } tableDesigner)
        {
            if (tableDesigner.IsSaving || _pendingClose.Contains(document))
                return false;
            if (!document.IsModified)
                return true;

            _pendingClose.Add(document);
            Dispatcher.UIThread.Post(async () =>
            {
                try
                {
                    if (await tableDesigner.ConfirmCloseAsync() && document.Owner is IDock)
                    {
                        _approvedClose = document;
                        CloseDockable(document);
                    }
                }
                finally
                {
                    _approvedClose = null;
                    _pendingClose.Remove(document);
                }
            });
            return false;
        }
        if (document.GetValue(SettingsJsonEditor.StateProperty) is { } jsonEditor)
        {
            if (jsonEditor.IsSaving || _pendingClose.Contains(document))
                return false;
            if (!document.IsModified)
                return true;

            _pendingClose.Add(document);
            Dispatcher.UIThread.Post(async () =>
            {
                try
                {
                    if (await jsonEditor.ConfirmCloseAsync() && document.Owner is IDock)
                    {
                        _approvedClose = document;
                        CloseDockable(document);
                    }
                }
                finally
                {
                    _approvedClose = null;
                    _pendingClose.Remove(document);
                }
            });
            return false;
        }
        if (document.Content is EditRowsDocumentView editRows)
        {
            if (editRows.IsCommitting || _pendingClose.Contains(document))
                return false;
            if (!editRows.PrepareToClose())
                return true;

            _pendingClose.Add(document);
            Dispatcher.UIThread.Post(async () =>
            {
                try
                {
                    if (await editRows.ConfirmCloseAsync() && document.Owner is IDock)
                    {
                        _approvedClose = document;
                        CloseDockable(document);
                    }
                }
                finally
                {
                    _approvedClose = null;
                    _pendingClose.Remove(document);
                }
            });
            return false;
        }
        return true;
    }

    private static bool IsDocumentOpen(Document document) =>
        document.Owner is IDock owner && owner.VisibleDockables?.Contains(document) == true;

    /// <summary>Closes a document, awaiting any unsaved-changes confirmation sequentially before closing.</summary>
    internal async Task<bool> CloseDocumentAsync(Document document)
    {
        if (!IsDocumentOpen(document) || _pendingClose.Contains(document))
            return false;

        if (document.GetValue(QueryDocument.StateProperty) is { } query)
        {
            if (query.IsSaving || query.IsPreparing)
                return false;
            if (query.RequiresCloseConfirmation)
            {
                _pendingClose.Add(document);
                try
                {
                    if (!await query.ConfirmCloseAsync() || !IsDocumentOpen(document))
                        return false;
                    return CloseApproved(document);
                }
                finally
                {
                    _pendingClose.Remove(document);
                }
            }
        }
        else if (document.GetValue(PlainTextDocument.StateProperty) is { } textDocument)
        {
            if (textDocument.IsSaving)
                return false;
            if (document.IsModified)
            {
                _pendingClose.Add(document);
                try
                {
                    if (!await textDocument.ConfirmCloseAsync() || !IsDocumentOpen(document))
                        return false;
                    return CloseApproved(document);
                }
                finally
                {
                    _pendingClose.Remove(document);
                }
            }
        }
        else if (document.GetValue(TableDesignerDocument.StateProperty) is { } tableDesigner)
        {
            if (tableDesigner.IsSaving)
                return false;
            if (document.IsModified)
            {
                _pendingClose.Add(document);
                try
                {
                    if (!await tableDesigner.ConfirmCloseAsync() || !IsDocumentOpen(document))
                        return false;
                    return CloseApproved(document);
                }
                finally
                {
                    _pendingClose.Remove(document);
                }
            }
        }
        else if (document.GetValue(SettingsJsonEditor.StateProperty) is { } jsonEditor)
        {
            if (jsonEditor.IsSaving)
                return false;
            if (document.IsModified)
            {
                _pendingClose.Add(document);
                try
                {
                    if (!await jsonEditor.ConfirmCloseAsync() || !IsDocumentOpen(document))
                        return false;
                    return CloseApproved(document);
                }
                finally
                {
                    _pendingClose.Remove(document);
                }
            }
        }
        else if (document.Content is EditRowsDocumentView editRows)
        {
            if (editRows.IsCommitting)
                return false;
            if (editRows.PrepareToClose())
            {
                _pendingClose.Add(document);
                try
                {
                    if (!await editRows.ConfirmCloseAsync() || !IsDocumentOpen(document))
                        return false;
                    return CloseApproved(document);
                }
                finally
                {
                    _pendingClose.Remove(document);
                }
            }
        }

        CloseDockable(document);
        return !IsDocumentOpen(document);
    }

    private bool CloseApproved(Document document)
    {
        _approvedClose = document;
        try
        {
            CloseDockable(document);
            return !IsDocumentOpen(document);
        }
        finally
        {
            _approvedClose = null;
        }
    }

    public override void OnDockableAdded(IDockable? dockable)
    {
        base.OnDockableAdded(dockable);
        if (!_normalizingGroups && _main != null && (dockable is DocumentDock || dockable?.Owner is DocumentDock))
        {
            UpdateDocumentGroupStates(_main);
            DocumentGroupsChanged?.Invoke();
        }
    }

    public override void OnDockableRemoved(IDockable? dockable)
    {
        base.OnDockableRemoved(dockable);
        if (!_normalizingGroups && _main != null)
        {
            NormalizeDocumentGroups(_main);
            DocumentGroupsChanged?.Invoke();
        }
    }

    public override void OnDockableMoved(IDockable? dockable)
    {
        base.OnDockableMoved(dockable);
        if (!_normalizingGroups && dockable?.Owner is IDocumentDock movedDock)
            NormalizePinnedOrder(movedDock);
        if (!_normalizingGroups && _main != null)
        {
            NormalizeDocumentGroups(_main);
            DocumentGroupsChanged?.Invoke();
        }
    }

    public override void OnDockableClosed(IDockable? dockable)
    {
        base.OnDockableClosed(dockable);
        if (dockable is Document document)
        {
            if (string.IsNullOrWhiteSpace(document.GetValue(MainWindow.CanonicalPathProperty)) &&
                MainWindow.GetBookmarkDocumentKey(document) is { Length: > 0 } unsavedKey)
            {
                _bookmarks.ClearDocument(unsavedKey);
            }
            if (document.GetValue(QueryDocument.StateProperty) is { } query)
                _ = query.CloseAsync();
            if (document.GetValue(PlainTextDocument.StateProperty) is { } textDocument)
                textDocument.Close();
            if (document.GetValue(SettingsJsonEditor.StateProperty) is { } jsonEditor)
                jsonEditor.Close();
            if (document.GetValue(TableDesignerDocument.StateProperty) is { } tableDesigner)
                tableDesigner.Close();
            if (document.Content is OptionsDocumentView options)
                options.Close();
            if (document.Content is ObjectExplorerDetailsView details)
                details.Close();
        }
        if (!_normalizingGroups && _main != null)
        {
            NormalizeDocumentGroups(_main);
            DocumentGroupsChanged?.Invoke();
        }
    }

    internal event Action? DocumentGroupsChanged;

    internal event Action? ToolReturned;

    internal Func<Document, string?>? ResolveDocumentFilePath { get; set; }

    internal Func<Document, string?>? ResolveDocumentFileName { get; set; }

    internal Func<Document, bool>? CanSaveDocument { get; set; }

    internal Func<Document, Task<bool>>? SaveDocumentAsync { get; set; }

    internal KeyBindingMap KeyMap { get; }

    internal void InvokeTabGroupCommand(string commandName, Document document) =>
        _commands[commandName].Execute(document);

    internal void InvokeDocumentCommand(string commandName, Document document) =>
        _commands[commandName].Execute(document);

    internal bool CanInvokeDocumentCommand(string commandName, Document document) =>
        _commands[commandName].CanExecute(document);

    internal Localizer Language => _language;

    internal static bool IsDocumentPinned(IDockable? dockable) =>
        dockable is Document doc && doc is not ITool && MainWindow.GetIsDocumentPinned(doc);

    internal bool CanPinDocument(IDockable? dockable) =>
        dockable is Document doc && doc is not ITool && doc.Owner is DocumentDock;

    internal static bool[] GetPinnedStates(IList<IDockable>? dockables)
    {
        if (dockables == null || dockables.Count == 0)
            return [];
        var states = new bool[dockables.Count];
        for (var i = 0; i < dockables.Count; i++)
            states[i] = IsDocumentPinned(dockables[i]);
        return states;
    }

    internal static int GetPinnedCount(IDocumentDock dock)
    {
        if (dock.VisibleDockables == null)
            return 0;
        var count = 0;
        foreach (var item in dock.VisibleDockables)
        {
            if (IsDocumentPinned(item))
                count++;
        }
        return count;
    }

    internal int GetDocumentInsertionIndex(IDocumentDock dock, bool isPinned = false) =>
        DocumentTabPolicy.GetInsertionIndex(
            dock.VisibleDockables?.Count ?? 0,
            GetPinnedCount(dock),
            InsertNewTabsToRight,
            isPinned);

    /// <summary>Pins or unpins a document tab, keeping pinned tabs grouped to the left of unpinned ones
    /// (SH-006 §5, §6; S-17).</summary>
    internal bool SetDocumentPinned(Document document, bool pinned)
    {
        if (!CanPinDocument(document) || document.Owner is not DocumentDock sourceDock ||
            sourceDock.VisibleDockables is not { } visible)
            return false;

        var currentIndex = visible.IndexOf(document);
        if (currentIndex < 0)
            return false;
        if (IsDocumentPinned(document) == pinned)
            return false;

        var states = GetPinnedStates(visible);
        var targetIndex = DocumentTabPolicy.GetTargetIndexAfterPinChange(states, currentIndex, pinned);
        var previousActive = sourceDock.ActiveDockable;

        _normalizingGroups = true;
        try
        {
            MainWindow.SetIsDocumentPinned(document, pinned);
            if (targetIndex != currentIndex)
            {
                visible.RemoveAt(currentIndex);
                visible.Insert(Math.Clamp(targetIndex, 0, visible.Count), document);
            }
            if (previousActive != null && visible.Contains(previousActive))
                sourceDock.ActiveDockable = previousActive;
        }
        finally
        {
            _normalizingGroups = false;
        }

        if (ReferenceEquals(previousActive, document))
        {
            SetActiveDockable(document);
            SetFocusedDockable(sourceDock, document);
        }
        DocumentGroupsChanged?.Invoke();
        return true;
    }

    internal bool TogglePinDocument(Document document) =>
        SetDocumentPinned(document, !IsDocumentPinned(document));

    internal void NormalizePinnedOrder(IDocumentDock dock)
    {
        if (dock.VisibleDockables is not { Count: > 1 } visible)
            return;
        var states = GetPinnedStates(visible);
        var order = DocumentTabPolicy.GetNormalizedOrder(states);
        if (order == null)
            return;

        var previousActive = dock.ActiveDockable;
        var snapshot = visible.ToArray();
        _normalizingGroups = true;
        try
        {
            visible.Clear();
            foreach (var index in order)
                visible.Add(snapshot[index]);
            if (previousActive != null && visible.Contains(previousActive))
                dock.ActiveDockable = previousActive;
        }
        finally
        {
            _normalizingGroups = false;
        }
    }

    internal async Task CloseDocumentsAsync(IEnumerable<Document> documents)
    {
        foreach (var document in documents.ToArray())
        {
            if (!await CloseDocumentAsync(document))
                return;
        }
    }

    internal IReadOnlyList<DocumentDock> GetDocumentGroups(IRootDock root)
    {
        var groups = new List<DocumentDock>();
        CollectDocumentGroups(root, groups);
        return groups;
    }

    internal DocumentDock? FindPrimaryDocumentDock(IRootDock root) =>
        FindDockable(root, d => d.Id == PrimaryDocumentDockId) as DocumentDock
        ?? GetDocumentGroups(root).FirstOrDefault();

    internal TabGroupCapabilities GetTabGroupCapabilities(IDockable? dockable)
    {
        if (dockable?.Owner is not DocumentDock sourceDock || FindRoot(sourceDock) is not { } root)
            return default;

        var groups = GetDocumentGroups(root);
        var groupIndex = IndexOfReference(groups, sourceDock);
        var groupTabCount = sourceDock.VisibleDockables?.Count ?? 0;
        var totalTabCount = groups.Sum(group => group.VisibleDockables?.Count ?? 0);
        return TabGroupPolicy.Evaluate(groups.Count, groupIndex, groupTabCount, totalTabCount);
    }

    /// <summary>Moves <paramref name="dockable"/> into a new horizontal tab group below its current group (SH-006 §7).</summary>
    internal bool NewHorizontalTabGroup(IDockable dockable) =>
        CreateTabGroup(dockable, Orientation.Vertical);

    /// <summary>Moves <paramref name="dockable"/> into a new vertical tab group to the right of its current group (SH-006 §7).</summary>
    internal bool NewVerticalTabGroup(IDockable dockable) =>
        CreateTabGroup(dockable, Orientation.Horizontal);

    /// <summary>Moves <paramref name="dockable"/> into the next tab group in visual order (SH-006 §6, §7).</summary>
    internal bool MoveToNextTabGroup(IDockable dockable) =>
        MoveToTabGroup(dockable, +1);

    /// <summary>Moves <paramref name="dockable"/> into the previous tab group in visual order (SH-006 §6, §7).</summary>
    internal bool MoveToPreviousTabGroup(IDockable dockable) =>
        MoveToTabGroup(dockable, -1);

    private bool CreateTabGroup(IDockable dockable, Orientation orientation)
    {
        if (dockable.Owner is not DocumentDock sourceDock ||
            FindRoot(sourceDock) is not { } root ||
            sourceDock.VisibleDockables is not { Count: >= 2 } ||
            sourceDock.Owner is not ProportionalDock parent ||
            parent.VisibleDockables == null)
            return false;

        var sourceIndex = parent.VisibleDockables.IndexOf(sourceDock);
        if (sourceIndex < 0)
            return false;

        var targetDock = (DocumentDock)CreateDocumentDock();
        _normalizingGroups = true;
        try
        {
            RemoveDockable(dockable, collapse: false);
            AddDockable(targetDock, dockable);
            targetDock.ActiveDockable = dockable;

            if (IsDocumentOnlyProportionalDock(parent) && parent.Owner is not IRootDock && parent.Orientation == orientation)
            {
                var nonSplitters = parent.VisibleDockables.Where(d => d is not IProportionalDockSplitter).ToList();
                var paneIndex = IndexOfReference(nonSplitters, sourceDock);
                var nextProportions = TabGroupPolicy.SplitSiblingProportions(
                    nonSplitters.Select(d => d.Proportion).ToArray(), paneIndex);

                var splitter = CreateProportionalDockSplitter();
                splitter.Owner = parent;
                splitter.Factory = this;
                targetDock.Owner = parent;
                targetDock.Factory = this;
                parent.VisibleDockables.Insert(sourceIndex + 1, splitter);
                parent.VisibleDockables.Insert(sourceIndex + 2, targetDock);

                var updatedPanes = parent.VisibleDockables.Where(d => d is not IProportionalDockSplitter).ToArray();
                for (var i = 0; i < updatedPanes.Length && i < nextProportions.Length; i++)
                    updatedPanes[i].Proportion = nextProportions[i];
                parent.ActiveDockable = targetDock;
            }
            else
            {
                var originalProportion = sourceDock.Proportion;
                var splitter = CreateProportionalDockSplitter();
                var container = new ProportionalDock
                {
                    Id = $"doc-groups-{Guid.NewGuid():N}",
                    Orientation = orientation,
                    Proportion = originalProportion,
                    IsCollapsable = true,
                    ActiveDockable = targetDock,
                    VisibleDockables = CreateList<IDockable>(sourceDock, splitter, targetDock)
                };
                container.Factory = this;
                container.Owner = parent;
                sourceDock.Owner = container;
                sourceDock.Proportion = 0.5;
                splitter.Factory = this;
                splitter.Owner = container;
                targetDock.Factory = this;
                targetDock.Owner = container;
                targetDock.Proportion = 0.5;
                parent.VisibleDockables[sourceIndex] = container;
                parent.ActiveDockable = container;
            }

            UpdateDocumentGroupStates(root);
        }
        finally
        {
            _normalizingGroups = false;
        }

        SetActiveDockable(dockable);
        SetFocusedDockable(targetDock, dockable);
        DocumentGroupsChanged?.Invoke();
        return true;
    }

    private bool MoveToTabGroup(IDockable dockable, int delta)
    {
        if (dockable.Owner is not DocumentDock sourceDock || FindRoot(sourceDock) is not { } root)
            return false;

        var groups = GetDocumentGroups(root);
        var sourceIndex = IndexOfReference(groups, sourceDock);
        var targetIndex = sourceIndex + delta;
        if (sourceIndex < 0 || targetIndex < 0 || targetIndex >= groups.Count)
            return false;

        var targetDock = groups[targetIndex];
        _normalizingGroups = true;
        try
        {
            RemoveDockable(dockable, collapse: false);
            var existingCount = targetDock.VisibleDockables?.Count ?? 0;
            var insertIndex = GetDocumentInsertionIndex(targetDock, isPinned: IsDocumentPinned(dockable));
            if (insertIndex >= existingCount)
                AddDockable(targetDock, dockable);
            else
                InsertDockable(targetDock, dockable, insertIndex);
            targetDock.ActiveDockable = dockable;
            NormalizeDocumentGroupsCore(root, preferredPrimary: targetDock);
        }
        finally
        {
            _normalizingGroups = false;
        }

        SetActiveDockable(dockable);
        SetFocusedDockable(targetDock, dockable);
        DocumentGroupsChanged?.Invoke();
        return true;
    }

    private void NormalizeDocumentGroups(IRootDock root, DocumentDock? preferredPrimary = null)
    {
        if (_normalizingGroups)
            return;
        _normalizingGroups = true;
        try
        {
            NormalizeDocumentGroupsCore(root, preferredPrimary);
        }
        finally
        {
            _normalizingGroups = false;
        }
    }

    private void NormalizeDocumentGroupsCore(IRootDock root, DocumentDock? preferredPrimary = null)
    {
        while (true)
        {
            var groups = GetDocumentGroups(root);
            if (groups.Count <= 1)
                break;

            var empty = groups.FirstOrDefault(group => group.VisibleDockables is null or { Count: 0 });
            if (empty == null)
                break;

            if (!CollapseEmptyDocumentDock(empty))
                break;
        }

        UpdateDocumentGroupStates(root, preferredPrimary);
    }

    private bool CollapseEmptyDocumentDock(DocumentDock emptyDock)
    {
        if (emptyDock.Owner is not ProportionalDock parent || parent.VisibleDockables == null)
            return false;

        var removedProportion = emptyDock.Proportion;
        if (!parent.VisibleDockables.Remove(emptyDock))
            return false;
        emptyDock.Owner = null;
        CleanupOrphanedSplitters(parent);

        var remaining = parent.VisibleDockables.Where(d => d is not IProportionalDockSplitter).ToArray();
        if (parent.ActiveDockable == emptyDock)
            parent.ActiveDockable = remaining.FirstOrDefault();

        if (IsDocumentOnlyProportionalDock(parent))
        {
            var normalized = TabGroupPolicy.NormalizeRemainingProportions(
                remaining.Select(d => d.Proportion).ToArray());
            for (var i = 0; i < remaining.Length && i < normalized.Length; i++)
                remaining[i].Proportion = normalized[i];
        }
        else if (double.IsFinite(removedProportion) && removedProportion > 0)
        {
            var sibling = remaining.FirstOrDefault(IsDocumentSubtree);
            if (sibling != null && double.IsFinite(sibling.Proportion) && sibling.Proportion > 0)
                sibling.Proportion += removedProportion;
        }

        var current = parent;
        while (current.Owner is ProportionalDock grandParent && grandParent.VisibleDockables != null)
        {
            CleanupOrphanedSplitters(current);
            var children = current.VisibleDockables?.Where(d => d is not IProportionalDockSplitter).ToArray() ?? [];
            if (children.Length == 0)
            {
                grandParent.VisibleDockables.Remove(current);
                current.Owner = null;
                CleanupOrphanedSplitters(grandParent);
                if (grandParent.ActiveDockable == current)
                    grandParent.ActiveDockable = grandParent.VisibleDockables.FirstOrDefault(d => d is not IProportionalDockSplitter);
                current = grandParent;
                continue;
            }
            if (children.Length == 1 && IsDocumentSubtree(children[0]))
            {
                var sole = children[0];
                var index = grandParent.VisibleDockables.IndexOf(current);
                if (index < 0)
                    break;
                var savedProportion = current.Proportion;
                current.VisibleDockables?.Clear();
                current.Owner = null;
                sole.Owner = grandParent;
                sole.Proportion = savedProportion;
                grandParent.VisibleDockables[index] = sole;
                if (grandParent.ActiveDockable == current)
                    grandParent.ActiveDockable = sole;
                current = grandParent;
                continue;
            }
            break;
        }

        return true;
    }

    private static void UpdateDocumentGroupStates(IRootDock root, DocumentDock? preferredPrimary = null)
    {
        var groups = new List<DocumentDock>();
        CollectDocumentGroups(root, groups);
        if (groups.Count == 0)
            return;

        if (groups.Count == 1)
        {
            groups[0].Id = PrimaryDocumentDockId;
            groups[0].IsCollapsable = false;
            groups[0].EmptyContent = string.Empty;
            return;
        }

        var primary = groups.FirstOrDefault(g => g.Id == PrimaryDocumentDockId)
            ?? (preferredPrimary != null && groups.Contains(preferredPrimary) ? preferredPrimary : groups[0]);
        primary.Id = PrimaryDocumentDockId;
        foreach (var group in groups)
        {
            if (!ReferenceEquals(group, primary) && group.Id == PrimaryDocumentDockId)
                group.Id = $"documents-group-{Guid.NewGuid():N}";
            group.IsCollapsable = true;
            group.EmptyContent = string.Empty;
        }
    }

    private static void CollectDocumentGroups(IDock dock, List<DocumentDock> groups)
    {
        if (dock is DocumentDock documentDock)
        {
            if (!groups.Contains(documentDock))
                groups.Add(documentDock);
            return;
        }

        if (dock.VisibleDockables == null)
            return;
        foreach (var child in dock.VisibleDockables)
        {
            if (child is IDock nested)
                CollectDocumentGroups(nested, groups);
        }
    }

    private static bool IsDocumentOnlyProportionalDock(IDock dock)
    {
        if (dock is not ProportionalDock pd || pd.VisibleDockables is not { Count: > 0 })
            return false;
        var hasDocument = false;
        foreach (var child in pd.VisibleDockables)
        {
            if (child is IProportionalDockSplitter)
                continue;
            if (!IsDocumentSubtree(child))
                return false;
            hasDocument = true;
        }
        return hasDocument;
    }

    private static bool IsDocumentSubtree(IDockable dockable) =>
        dockable is IDocumentDock || (dockable is ProportionalDock pd && IsDocumentOnlyProportionalDock(pd));

    private static int IndexOfReference<T>(IReadOnlyList<T> list, T target) where T : class
    {
        for (var i = 0; i < list.Count; i++)
        {
            if (ReferenceEquals(list[i], target))
                return i;
        }
        return -1;
    }

    internal event Action<BookmarkEntry>? BookmarkNavigateRequested;

    internal event EventHandler? BookmarkSelectionChanged;

    internal BookmarksView? BookmarksView => _bookmarksView;

    internal OutputWindowView? OutputView => _outputView;
    internal PropertyGrid? PropertiesGrid => _propertiesGrid;

    /// <summary>Replaces the rows shown by the Properties window (SH-008 §7).</summary>
    internal void SetProperties(IReadOnlyList<PropertyGridEntry> entries)
    {
        _properties = entries;
        _propertiesGrid?.SetProperties(entries);
    }

    internal Binding Localize(string key) => LocExtension.Bind(_language, key);

    internal bool IsFloatingDocument(Document document) =>
        FindRoot(document) is { Window: not null } root && root != _main;

    internal void DockDocumentInMainWindow(Document document)
    {
        if (_main is not { } main || !IsFloatingDocument(document) || document.Owner is not IDocumentDock source)
            return;

        var groups = GetDocumentGroups(main);
        var target = _documentFloatOrigins.TryGetValue(document, out var original) && groups.Contains(original)
            ? original
            : FindPrimaryDocumentDock(main);
        if (target == null)
            return;

        var index = GetDocumentInsertionIndex(target, IsDocumentPinned(document));
        var previous = index > 0 ? target.VisibleDockables?[index - 1] : null;
        MoveDockable(source, target, document, previous);
        SetActiveDockable(document);
        SetFocusedDockable(target, document);
        _documentFloatOrigins.Remove(document);
    }

    public void DockToolInMainWindow(IDockable tool)
    {
        if (IsDockablePinned(tool))
        {
            UnpinDockable(tool);
            return;
        }

        if (_main is not { } main || tool.Owner is not IDock source ||
            FindDockable(main, d => d.Id == "documents") is not IDocumentDock documents)
            return;

        var window = FindRoot(tool)?.Window;
        var location = _toolLocations.TryGetValue(tool, out var saved)
            ? saved
            : source is IToolDock toolDock && toolDock.Alignment != Alignment.Unset
                ? (string.IsNullOrEmpty(toolDock.Id) ? $"tool-dock-{Guid.NewGuid():N}" : toolDock.Id,
                    toolDock.Alignment, toolDock.Proportion)
                : ("explorer-dock", Alignment.Left, 300d / 1280);
        var (id, alignment, proportion) = location;
        var pane = FindDockable(main, d => d is IToolDock && d.Id == id && FindRoot(d) == main) as IToolDock;
        if (pane == null)
        {
            pane = CreateToolDock();
            pane.Id = id;
            pane.Alignment = alignment;
            var edge = alignment switch
            {
                Alignment.Right => DockOperation.Right,
                Alignment.Top => DockOperation.Top,
                Alignment.Bottom => DockOperation.Bottom,
                _ => DockOperation.Left
            };
            SplitToDock(documents, pane, edge);
            MoveDockable(source, pane, tool, targetDockable: null);
            var available = pane.Proportion + documents.Proportion;
            if (proportion > 0 && proportion < available)
            {
                pane.Proportion = proportion;
                documents.Proportion = available - proportion;
            }
        }
        else if (source != pane)
        {
            MoveDockable(source, pane, tool, targetDockable: null);
        }

        // Removing the last tool closes the host and raises WindowRemoved.
        if (window?.Host != null && FindRoot(tool) == main)
            ToolReturned?.Invoke();
    }

    internal bool ToggleToolFloat(IDockable tool)
    {
        if (tool is not ITool)
            return false;
        if (tool.DockingState.HasFlag(DockingWindowState.Floating))
        {
            DockToolInMainWindow(tool);
            return true;
        }
        if (IsDockablePinned(tool) || tool.DockingState.HasFlag(DockingWindowState.Document))
            return false;
        FloatDockable(tool);
        return true;
    }

    internal static bool HandleCaptionDoubleClick(PointerPressedEventArgs e)
    {
        if (e.ClickCount != 2 || e.Source is not Control source)
            return false;
        if (e.GetCurrentPoint(source).Properties.PointerUpdateKind != PointerUpdateKind.LeftButtonPressed)
            return false;
        if (source.FindAncestorOfType<Button>(includeSelf: true) != null)
            return false;
        if (source.FindAncestorOfType<ToolChromeControl>(includeSelf: true) is not { } chrome)
            return false;
        if (!source.GetSelfAndVisualAncestors().OfType<Control>().Any(c => c.Name == "PART_Grip"))
            return false;
        if ((chrome.DataContext as IDock)?.ActiveDockable is not ITool { Factory: ShellDockFactory factory } tool)
            return false;
        if (factory.IsDockablePinned(tool) || tool.DockingState.HasFlag(DockingWindowState.Document))
            return false;

        Dispatcher.UIThread.Post(() => factory.ToggleToolFloat(tool), DispatcherPriority.Input);
        return true;
    }

    internal void TabTool(IDockable tool)
    {
        if (IsDockablePinned(tool))
            UnpinDockable(tool);
        if (_main == null || FindDockable(_main, d => d.Id == "documents") is not IDocumentDock documents ||
            tool.Owner is not IDock source || source == documents)
            return;

        if (source is IToolDock pane && FindRoot(pane) == _main)
            _toolLocations[tool] = (pane.Id, pane.Alignment, pane.Proportion);
        MoveDockable(source, documents, tool, documents.VisibleDockables?.LastOrDefault());
    }

    internal bool AutoHideAffectsActiveToolOnly =>
        Settings?.Get(SettingsStore.AutoHideAffectsActiveToolOnly)
        ?? SettingsStore.AutoHideAffectsActiveToolOnly.DefaultValue;

    public override void PinDockable(IDockable dockable)
    {
        if (_pinningGroup || AutoHideAffectsActiveToolOnly || dockable is not ITool)
        {
            base.PinDockable(dockable);
            return;
        }

        _pinningGroup = true;
        try
        {
            if (IsDockablePinned(dockable))
            {
                var pane = _pinnedFrom.GetValueOrDefault(dockable)
                    ?? dockable.OriginalOwner as IToolDock
                    ?? dockable.Owner as IToolDock;
                var root = FindRoot(dockable) ?? _main;
                var siblings = pane != null && root != null
                    ? GetPinnedDockables(root)
                        .Where(d => d is ITool && ReferenceEquals(
                            _pinnedFrom.GetValueOrDefault(d) ?? d.OriginalOwner ?? d.Owner, pane))
                        .ToArray()
                    : [dockable];
                if (siblings.Length == 0)
                    siblings = [dockable];
                foreach (var sibling in siblings)
                {
                    if (IsDockablePinned(sibling))
                        base.UnpinDockable(sibling);
                    _pinnedFrom.Remove(sibling);
                }
                if (pane != null && pane.VisibleDockables?.Contains(dockable) == true)
                    pane.ActiveDockable = dockable;
                return;
            }

            if (dockable.Owner is IToolDock source && source.VisibleDockables is { Count: > 1 })
            {
                var siblings = source.VisibleDockables.OfType<ITool>().Where(tool => tool.CanPin).ToArray();
                foreach (var sibling in siblings)
                {
                    if (!IsDockablePinned(sibling))
                    {
                        _pinnedFrom[sibling] = source;
                        base.PinDockable(sibling);
                    }
                }
                return;
            }

            if (dockable.Owner is IToolDock singleSource)
                _pinnedFrom[dockable] = singleSource;
            base.PinDockable(dockable);
        }
        finally
        {
            _pinningGroup = false;
        }
    }

    internal void AutoHideTool(IDockable tool)
    {
        if (IsDockablePinned(tool))
            return;
        DockToolInMainWindow(tool);
        PinDockable(tool);
    }

    internal bool HasDockedTools(IRootDock root) => GetDockedTools(root).Count > 0;

    internal bool AutoHideAll(IRootDock root)
    {
        var tools = GetDockedTools(root);
        if (tools.Count == 0)
            return false;

        HidePreviewingDockables(root);
        _pinningGroup = true;
        try
        {
            foreach (var tool in tools)
            {
                if (!IsDockablePinned(tool))
                {
                    if (tool.Owner is IToolDock source)
                        _pinnedFrom[tool] = source;
                    base.PinDockable(tool);
                }
            }
        }
        finally
        {
            _pinningGroup = false;
        }
        return true;
    }

    private List<ITool> GetDockedTools(IRootDock root)
    {
        var tools = new List<ITool>();
        CollectDockedTools(root, tools);
        return tools;
    }

    private void CollectDockedTools(IDock dock, List<ITool> tools)
    {
        if (dock.VisibleDockables == null)
            return;

        foreach (var child in dock.VisibleDockables)
        {
            if (child is IToolDock toolDock)
            {
                if (toolDock.VisibleDockables == null)
                    continue;
                foreach (var item in toolDock.VisibleDockables)
                {
                    if (item is ITool tool && tool.CanPin && !IsDockablePinned(tool))
                        tools.Add(tool);
                }
            }
            else if (child is IDock nested and not IDocumentDock)
            {
                CollectDockedTools(nested, tools);
            }
        }
    }

    private static IEnumerable<IDockable> GetPinnedDockables(IRootDock root) =>
        new[] { root.LeftPinnedDockables, root.RightPinnedDockables, root.TopPinnedDockables, root.BottomPinnedDockables }
            .OfType<IList<IDockable>>()
            .SelectMany(list => list);

    internal bool CloseAffectsActiveToolOnly =>
        Settings?.Get(SettingsStore.CloseAffectsActiveToolOnly)
        ?? SettingsStore.CloseAffectsActiveToolOnly.DefaultValue;

    public override void HideDockable(IDockable tool) => HideTool(tool, closeHost: true);

    private void HideTool(IDockable tool, bool closeHost)
    {
        if (tool is not ITool)
        {
            base.HideDockable(tool);
            return;
        }

        if (!_closingGroup && !CloseAffectsActiveToolOnly &&
            tool.Owner is IToolDock sourcePane && sourcePane.VisibleDockables is { Count: > 1 })
        {
            _closingGroup = true;
            try
            {
                foreach (var sibling in sourcePane.VisibleDockables.OfType<ITool>().ToArray())
                    HideTool(sibling, closeHost);
            }
            finally
            {
                _closingGroup = false;
            }
            return;
        }

        if (IsDockablePinned(tool))
        {
            _hiddenAutoHide.Add(tool);
            UnpinDockable(tool);
        }

        var root = FindRoot(tool);
        var owner = tool.Owner as IDock;
        base.HideDockable(tool);
        if (owner?.ActiveDockable == tool)
            owner.ActiveDockable = owner.VisibleDockables?.FirstOrDefault();
        if (root is { Window: { } window, IsEmpty: true })
        {
            if (closeHost)
                window.Exit();
            ToolReturned?.Invoke();
        }
    }

    internal void ShowObjectExplorer(IRootDock root)
    {
        var tool = FindTool(root, ExplorerId);
        if (tool == null)
        {
            // Layouts saved before tools hid on close can have no Explorer entry.
            if (FindDockable(root, d => d.Id == "documents") is not IDocumentDock documents)
                return;
            var pane = CreateToolDock();
            pane.Id = "explorer-dock";
            pane.Alignment = Alignment.Left;
            SplitToDock(documents, pane, DockOperation.Left);
            pane.Proportion = 300d / 1280;
            documents.Proportion = 1 - pane.Proportion;
            tool = new Tool { Id = ExplorerId };
            BindExplorer(tool);
            AddDockable(pane, tool);
        }
        if (tool.DockingState.HasFlag(DockingWindowState.Hidden))
        {
            RestoreDockable(tool);
            if (_hiddenAutoHide.Remove(tool))
                PinDockable(tool);
        }
        if (IsDockablePinned(tool))
            PreviewPinnedDockable(tool);
        SetActiveDockable(tool);
        if (FindRoot(tool)?.Window is { Host: null } window)
            window.Present(window.IsModal);
        ActivateWindow(tool);
        if ((tool.Content is ObjectExplorerView view ? (Control)view.Tree : tool.Content as Control) is { } content)
        {
            if (content.IsAttachedToVisualTree())
                Dispatcher.UIThread.Post(() => content.Focus(), DispatcherPriority.Input);
            else
                content.Loaded += FocusWhenLoaded;
        }

        void FocusWhenLoaded(object? sender, RoutedEventArgs e)
        {
            var content = (Control)sender!;
            content.Loaded -= FocusWhenLoaded;
            content.Focus();
        }
    }

    /// <summary>Shows Solution Explorer, docked right on first use (P2-005 §4, Ctrl+Alt+L).</summary>
    internal SolutionExplorerView? ShowSolutionExplorer(IRootDock root, bool focus = true)
    {
        var tool = FindTool(root, SolutionExplorerId);
        if (tool == null)
        {
            if (FindDockable(root, d => d.Id == "documents") is not IDocumentDock documents)
                return null;
            var pane = CreateToolDock();
            pane.Id = "solution-explorer-dock";
            pane.Alignment = Alignment.Right;
            SplitToDock(documents, pane, DockOperation.Right);
            pane.Proportion = 0.25;
            documents.Proportion = 0.75;
            tool = new Tool { Id = SolutionExplorerId };
            BindSolutionExplorer(tool);
            AddDockable(pane, tool);
        }
        else if (tool.Content is not global::Tsdm.App.SolutionExplorerView)
        {
            BindSolutionExplorer(tool);
        }
        if (tool.DockingState.HasFlag(DockingWindowState.Hidden))
        {
            RestoreDockable(tool);
            if (_hiddenAutoHide.Remove(tool))
                PinDockable(tool);
        }
        if (IsDockablePinned(tool))
            PreviewPinnedDockable(tool);
        SetActiveDockable(tool);
        if (FindRoot(tool)?.Window is { Host: null } window)
            window.Present(window.IsModal);
        ActivateWindow(tool);
        if (focus && _solutionExplorerView is { } view)
        {
            if (view.Tree.IsAttachedToVisualTree())
                Dispatcher.UIThread.Post(() => view.Tree.Focus(), DispatcherPriority.Input);
            else
                view.Tree.Loaded += FocusSolutionTreeWhenLoaded;
        }
        return _solutionExplorerView;

        void FocusSolutionTreeWhenLoaded(object? sender, RoutedEventArgs e)
        {
            var content = (Control)sender!;
            content.Loaded -= FocusSolutionTreeWhenLoaded;
            content.Focus();
        }
    }

    /// <summary>Shows the Template Browser, docked right on first use (P2-003 §4, Ctrl+Alt+T).</summary>
    internal TemplateBrowserView? ShowTemplateBrowser(IRootDock root)
    {
        var tool = FindTool(root, TemplateBrowserId);
        if (tool == null)
        {
            if (FindDockable(root, d => d.Id == "documents") is not IDocumentDock documents)
                return null;
            var pane = CreateToolDock();
            pane.Id = "template-browser-dock";
            pane.Alignment = Alignment.Right;
            SplitToDock(documents, pane, DockOperation.Right);
            pane.Proportion = 0.25;
            documents.Proportion = 0.75;
            tool = new Tool { Id = TemplateBrowserId };
            BindTemplateBrowser(tool);
            AddDockable(pane, tool);
        }
        else if (tool.Content is not global::Tsdm.App.TemplateBrowserView)
        {
            BindTemplateBrowser(tool);
        }
        if (tool.DockingState.HasFlag(DockingWindowState.Hidden))
        {
            RestoreDockable(tool);
            if (_hiddenAutoHide.Remove(tool))
                PinDockable(tool);
        }
        if (IsDockablePinned(tool))
            PreviewPinnedDockable(tool);
        SetActiveDockable(tool);
        if (FindRoot(tool)?.Window is { Host: null } window)
            window.Present(window.IsModal);
        ActivateWindow(tool);
        if (_templateBrowserView is { } view)
        {
            view.RefreshRecent();
            FocusToolContent(view.Tree, () => view.Tree.Focus());
        }
        return _templateBrowserView;
    }

    internal BookmarksView? ShowBookmarks(IRootDock root)
    {
        var tool = FindTool(root, BookmarksId);
        if (tool == null)
        {
            if (FindDockable(root, d => d.Id == "documents") is not IDocumentDock documents)
                return null;
            var pane = CreateToolDock();
            pane.Id = "bookmarks-dock";
            pane.Alignment = Alignment.Bottom;
            SplitToDock(documents, pane, DockOperation.Bottom);
            pane.Proportion = 0.25;
            documents.Proportion = 0.75;
            tool = new Tool { Id = BookmarksId };
            BindBookmarks(tool);
            AddDockable(pane, tool);
        }
        else if (tool.Content is not global::Tsdm.App.BookmarksView)
        {
            BindBookmarks(tool);
        }
        if (tool.DockingState.HasFlag(DockingWindowState.Hidden))
        {
            RestoreDockable(tool);
            if (_hiddenAutoHide.Remove(tool))
                PinDockable(tool);
        }
        if (IsDockablePinned(tool))
            PreviewPinnedDockable(tool);
        SetActiveDockable(tool);
        if (FindRoot(tool)?.Window is { Host: null } window)
            window.Present(window.IsModal);
        ActivateWindow(tool);
        if (_bookmarksView is { } view)
        {
            if (view.Tree.IsAttachedToVisualTree())
                Dispatcher.UIThread.Post(view.FocusList, DispatcherPriority.Input);
            else
                view.Tree.Loaded += FocusBookmarksWhenLoaded;
        }
        return _bookmarksView;

        void FocusBookmarksWhenLoaded(object? sender, RoutedEventArgs e)
        {
            var content = (Control)sender!;
            content.Loaded -= FocusBookmarksWhenLoaded;
            content.Focus();
        }
    }

    internal OutputWindowView? ShowOutput(IRootDock root)
    {
        if (ShowBottomTool(root, OutputId, "output-dock", BindOutput) is null)
            return null;
        if (_outputView is { } view)
            FocusToolContent(view.Editor, view.FocusLog);
        return _outputView;
    }

    internal ErrorListView? ShowErrorList(IRootDock root)
    {
        if (ShowBottomTool(root, ErrorListId, "error-list-dock", BindErrorList) is null)
            return null;
        if (ErrorListView is { } view)
            FocusToolContent(view.List, () => view.List.Focus());
        return ErrorListView;
    }

    /// <summary>Shows the Find in Files / Replace in Files tool window, docked right on first use (P2-006 §4).</summary>
    internal FindInFilesView? ShowFindInFiles(IRootDock root, bool replaceMode, bool populateFromEditor = true)
    {
        var tool = FindTool(root, FindInFilesId);
        if (tool == null)
        {
            if (FindDockable(root, d => d.Id == "documents") is not IDocumentDock documents)
                return null;
            var pane = CreateToolDock();
            pane.Id = "find-in-files-dock";
            pane.Alignment = Alignment.Right;
            SplitToDock(documents, pane, DockOperation.Right);
            pane.Proportion = 0.28;
            documents.Proportion = 0.72;
            tool = new Tool { Id = FindInFilesId };
            BindFindInFiles(tool);
            AddDockable(pane, tool);
        }
        else if (tool.Content is not global::Tsdm.App.FindInFilesView)
        {
            BindFindInFiles(tool);
        }
        if (tool.DockingState.HasFlag(DockingWindowState.Hidden))
        {
            RestoreDockable(tool);
            if (_hiddenAutoHide.Remove(tool))
                PinDockable(tool);
        }
        if (IsDockablePinned(tool))
            PreviewPinnedDockable(tool);
        SetActiveDockable(tool);
        if (FindRoot(tool)?.Window is { Host: null } window)
            window.Present(window.IsModal);
        ActivateWindow(tool);
        if (FindInFilesView is { } view)
        {
            view.SetMode(replaceMode, populateFromEditor);
            FocusToolContent(view.FindBox, view.FocusFindBox);
        }
        return FindInFilesView;
    }

    /// <summary>Shows Find Results 1 or Find Results 2, docked bottom on first use (P2-006 §4, §7.6).</summary>
    internal FindResultsView? ShowFindResults(IRootDock root, FindResultsTarget target, bool focus = false)
    {
        var id = target == FindResultsTarget.FindResults1 ? FindResults1Id : FindResults2Id;
        var dockId = target == FindResultsTarget.FindResults1 ? "find-results-1-dock" : "find-results-2-dock";
        Action<Tool> bind = target == FindResultsTarget.FindResults1 ? BindFindResults1 : BindFindResults2;

        var tool = FindTool(root, id);
        if (tool == null)
        {
            // Tab Find Results 2 alongside Find Results 1 if the sibling pane already exists.
            var siblingId = target == FindResultsTarget.FindResults1 ? FindResults2Id : FindResults1Id;
            if (FindTool(root, siblingId) is { Owner: IToolDock siblingPane } && FindRoot(siblingPane) == root)
            {
                tool = new Tool { Id = id };
                bind(tool);
                AddDockable(siblingPane, tool);
            }
            else if (ShowBottomTool(root, id, dockId, bind) is null)
            {
                return null;
            }
        }
        else
        {
            if (tool.Content is null)
                bind(tool);
        }

        if (tool != null)
        {
            if (tool.DockingState.HasFlag(DockingWindowState.Hidden))
            {
                RestoreDockable(tool);
                if (_hiddenAutoHide.Remove(tool))
                    PinDockable(tool);
            }
            if (IsDockablePinned(tool))
                PreviewPinnedDockable(tool);
            SetActiveDockable(tool);
            if (FindRoot(tool)?.Window is { Host: null } window)
                window.Present(window.IsModal);
            ActivateWindow(tool);
        }

        var view = target == FindResultsTarget.FindResults1 ? FindResults1View : FindResults2View;
        if (focus && view != null)
            FocusToolContent(view.List, view.FocusList);
        return view;
    }

    private static void FocusToolContent(Control content, Action focus)
    {
        if (content.IsAttachedToVisualTree())
            Dispatcher.UIThread.Post(focus, DispatcherPriority.Input);
        else
            content.Loaded += FocusWhenLoaded;

        void FocusWhenLoaded(object? sender, RoutedEventArgs e)
        {
            content.Loaded -= FocusWhenLoaded;
            focus();
        }
    }

    private Tool? ShowBottomTool(IRootDock root, string id, string dockId, Action<Tool> bind)
    {
        var tool = FindTool(root, id);
        if (tool == null)
        {
            if (FindDockable(root, d => d.Id == "documents") is not IDocumentDock documents)
                return null;
            var pane = CreateToolDock();
            pane.Id = dockId;
            pane.Alignment = Alignment.Bottom;
            SplitToDock(documents, pane, DockOperation.Bottom);
            pane.Proportion = 0.25;
            documents.Proportion = 0.75;
            tool = new Tool { Id = id };
            bind(tool);
            AddDockable(pane, tool);
        }
        else if (tool.Content is null)
        {
            bind(tool);
        }
        if (tool.DockingState.HasFlag(DockingWindowState.Hidden))
        {
            RestoreDockable(tool);
            if (_hiddenAutoHide.Remove(tool))
                PinDockable(tool);
        }
        if (IsDockablePinned(tool))
            PreviewPinnedDockable(tool);
        SetActiveDockable(tool);
        if (FindRoot(tool)?.Window is { Host: null } window)
            window.Present(window.IsModal);
        ActivateWindow(tool);
        return tool;
    }

    /// <summary>Shows the Properties window, docked right at 300 px on first use (SH-008 §4, F4).</summary>
    internal PropertyGrid? ShowProperties(IRootDock root, double workspaceWidth = DefaultWindowWidth)
    {
        var tool = FindTool(root, PropertiesId);
        if (tool == null)
        {
            if (FindDockable(root, d => d.Id == "documents") is not IDocumentDock documents)
                return null;
            var pane = CreateToolDock();
            pane.Id = "properties-dock";
            pane.Alignment = Alignment.Right;
            SplitToDock(documents, pane, DockOperation.Right);
            var proportion = double.IsFinite(workspaceWidth) && workspaceWidth > 0
                ? Math.Clamp(DefaultExplorerWidth / workspaceWidth, 0.1, 0.5)
                : DefaultExplorerWidth / DefaultWindowWidth;
            pane.Proportion = proportion;
            documents.Proportion = 1 - proportion;
            tool = new Tool { Id = PropertiesId };
            BindProperties(tool);
            AddDockable(pane, tool);
        }
        else if (tool.Content is not PropertyGrid)
        {
            BindProperties(tool);
        }
        if (tool.DockingState.HasFlag(DockingWindowState.Hidden))
        {
            RestoreDockable(tool);
            if (_hiddenAutoHide.Remove(tool))
                PinDockable(tool);
        }
        if (IsDockablePinned(tool))
            PreviewPinnedDockable(tool);
        SetActiveDockable(tool);
        if (FindRoot(tool)?.Window is { Host: null } window)
            window.Present(window.IsModal);
        ActivateWindow(tool);
        if (_propertiesGrid is { } grid)
        {
            if (grid.IsAttachedToVisualTree())
                Dispatcher.UIThread.Post(grid.FocusRows, DispatcherPriority.Input);
            else
                grid.Loaded += FocusPropertiesWhenLoaded;
        }
        return _propertiesGrid;

        void FocusPropertiesWhenLoaded(object? sender, RoutedEventArgs e)
        {
            var content = (Control)sender!;
            content.Loaded -= FocusPropertiesWhenLoaded;
            _propertiesGrid?.FocusRows();
        }
    }

    private Tool? FindTool(IRootDock root, string id)
    {
        if (FindDockable(root, d => d is ITool && d.Id == id) is Tool visible)
            return visible;
        var lists = new[] { root.LeftPinnedDockables, root.RightPinnedDockables,
            root.TopPinnedDockables, root.BottomPinnedDockables, root.HiddenDockables };
        return lists.OfType<IList<IDockable>>().SelectMany(list => list).OfType<Tool>().FirstOrDefault(d => d.Id == id)
            ?? root.Windows?.Select(w => w.Layout).OfType<IRootDock>()
                .Select(layout => FindTool(layout, id)).FirstOrDefault(tool => tool != null);
    }

    private static void RestoreUnpinnedSize(IDockable? tool)
    {
        // Dock serializes the flyout bounds, but a collapsed pane's split proportion is zero.
        if (tool?.Owner is not ToolDock { Proportion: 0, Owner: ProportionalDock parent } pane)
            return;
        parent.GetVisibleBounds(out _, out _, out var width, out var height);
        tool.GetPinnedBounds(out _, out _, out var toolWidth, out var toolHeight);
        if ((parent.Orientation == Orientation.Horizontal ? toolWidth : toolHeight) <= 0 && pane.VisibleDockables != null)
        {
            foreach (var sibling in pane.VisibleDockables)
            {
                sibling.GetPinnedBounds(out _, out _, out var w, out var h);
                if ((parent.Orientation == Orientation.Horizontal ? w : h) > 0)
                {
                    toolWidth = w;
                    toolHeight = h;
                    break;
                }
            }
        }
        var fraction = parent.Orientation == Orientation.Horizontal ? toolWidth / width : toolHeight / height;
        if (fraction is not (> 0 and < 1))
            fraction = 300d / 1280;
        if (parent.VisibleDockables == null)
            return;
        foreach (var sibling in parent.VisibleDockables.Where(d => d != pane && d.Proportion > 0))
            sibling.Proportion *= 1 - fraction;
        pane.Proportion = fraction;
    }

    public override IRootDock CreateLayout() => CreateLayout(DefaultWindowWidth);

    internal IRootDock CreateLayout(double workspaceWidth)
    {
        var proportion = double.IsFinite(workspaceWidth) && workspaceWidth > 0
            ? Math.Clamp(DefaultExplorerWidth / workspaceWidth, 0.1, 0.5)
            : DefaultExplorerWidth / DefaultWindowWidth;
        var explorer = new Tool { Id = ExplorerId };
        var left = new ToolDock
        {
            Id = "explorer-dock",
            Alignment = Alignment.Left,
            Proportion = proportion,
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

    internal (IRootDock Layout, DocumentDock Documents) ResetLayout(IRootDock current, double workspaceWidth,
        Action detachHost, Document? preferredActive = null) =>
        ReplaceLayout(current, CreateLayout(workspaceWidth), [], detachHost, preferredActive);

    internal (IRootDock Layout, DocumentDock Documents) ApplySavedLayout(IRootDock current, string json,
        Action detachHost, Document? preferredActive)
    {
        var saved = DeserializeLayout(json, out var hiddenAutoHide);
        return ReplaceLayout(current, saved, hiddenAutoHide, detachHost, preferredActive);
    }

    private (IRootDock Layout, DocumentDock Documents) ReplaceLayout(IRootDock current, IRootDock next,
        IReadOnlyList<ITool> hiddenAutoHide, Action detachHost, Document? preferredActive)
    {
        var openDocuments = new List<Document>();
        Document? activeDocument = preferredActive;
        CollectOpenDocuments(current, openDocuments, ref activeDocument);
        if (current.Windows != null)
        {
            foreach (var floating in current.Windows)
            {
                if (floating.Layout is { } floatingLayout)
                    CollectOpenDocuments(floatingLayout, openDocuments, ref activeDocument);
            }
        }

        HidePreviewingDockables(current);
        if (current.Windows != null)
        {
            foreach (var floating in current.Windows.ToArray())
            {
                if (floating.Host != null)
                    floating.Host.IsTracked = false;
                floating.Exit();
            }
        }

        detachHost();

        if (FindTool(current, ExplorerId) is { } oldExplorer)
            oldExplorer.Content = null;
        if (FindTool(current, BookmarksId) is { } oldBookmarks)
            oldBookmarks.Content = null;
        if (FindTool(current, SolutionExplorerId) is { } oldSolutionExplorer)
            oldSolutionExplorer.Content = null;
        if (FindTool(current, OutputId) is { } oldOutput)
            oldOutput.Content = null;
        if (FindTool(current, ErrorListId) is { } oldErrorList)
            oldErrorList.Content = null;
        if (FindTool(current, PropertiesId) is { } oldProperties)
            oldProperties.Content = null;
        if (FindTool(current, TemplateBrowserId) is { } oldTemplates)
            oldTemplates.Content = null;
        if (FindTool(current, RegisteredServersId) is { } oldRegisteredServers)
            oldRegisteredServers.Content = null;
        if (FindTool(current, FindInFilesId) is { } oldFindInFiles)
            oldFindInFiles.Content = null;
        if (FindTool(current, FindResults1Id) is { } oldFindResults1)
            oldFindResults1.Content = null;
        if (FindTool(current, FindResults2Id) is { } oldFindResults2)
            oldFindResults2.Content = null;
        foreach (var document in openDocuments)
        {
            if (document.Owner is IDock owner)
                owner.VisibleDockables?.Remove(document);
            document.Owner = null;
        }

        _toolLocations.Clear();
        _pinnedFrom.Clear();
        _hiddenAutoHide.Clear();
        foreach (var tool in hiddenAutoHide)
            _hiddenAutoHide.Add(tool);

        BindContent(next);
        var documents = (DocumentDock)FindDockable(next, d => d.Id == "documents")!;
        foreach (var document in openDocuments.OrderByDescending(IsDocumentPinned))
            AddDockable(documents, document);
        if (activeDocument != null && openDocuments.Contains(activeDocument))
            SetActiveDockable(activeDocument);
        else if (openDocuments.Count > 0)
            SetActiveDockable(openDocuments[0]);

        return (next, documents);
    }

    /// <summary>Closes <paramref name="document"/> without its own save prompt, for callers that
    /// already confirmed (Close Solution, P2-005 §7.6).</summary>
    internal void CloseWithoutPrompt(Document document)
    {
        _approvedClose = document;
        try
        {
            CloseDockable(document);
        }
        finally
        {
            _approvedClose = null;
        }
    }

    internal IEnumerable<ITool> GetOpenTools(IRootDock root) =>
        EnumerateVisibleTools(root).Concat((root.Windows ?? [])
            .SelectMany(window => window.Layout is { } layout ? EnumerateVisibleTools(layout) : [])).Distinct();

    private static IEnumerable<ITool> EnumerateVisibleTools(IDock dock)
    {
        foreach (var child in dock.VisibleDockables ?? [])
        {
            if (child is ITool tool)
                yield return tool;
            else if (child is IDock nested)
            {
                foreach (var nestedTool in EnumerateVisibleTools(nested))
                    yield return nestedTool;
            }
        }

        if (dock is IRootDock root)
        {
            foreach (var pinned in GetPinnedDockables(root).OfType<ITool>())
                yield return pinned;
        }
    }

    internal IReadOnlyList<Document> GetOpenDocuments(IRootDock current)
    {
        var openDocuments = new List<Document>();
        Document? activeDocument = null;
        CollectOpenDocuments(current, openDocuments, ref activeDocument);
        if (current.Windows != null)
        {
            foreach (var floating in current.Windows)
            {
                if (floating.Layout is { } floatingLayout)
                    CollectOpenDocuments(floatingLayout, openDocuments, ref activeDocument);
            }
        }
        return openDocuments;
    }

    private static void CollectOpenDocuments(IDock dock, List<Document> documents, ref Document? activeDocument)
    {
        if (dock is IDocumentDock documentDock)
        {
            if (documentDock.ActiveDockable is Document active && active is not ITool)
                activeDocument ??= active;
            if (documentDock.VisibleDockables != null)
            {
                foreach (var item in documentDock.VisibleDockables)
                {
                    if (item is Document document && document is not ITool && !documents.Contains(document))
                        documents.Add(document);
                }
            }
            return;
        }

        if (dock.VisibleDockables == null)
            return;
        foreach (var child in dock.VisibleDockables)
        {
            if (child is IDock nested)
                CollectOpenDocuments(nested, documents, ref activeDocument);
        }
    }

    public RootDock Restore(string json)
    {
        var root = DeserializeLayout(json, out var hiddenAutoHide);
        foreach (var tool in hiddenAutoHide)
            _hiddenAutoHide.Add(tool);
        return root;
    }

    private RootDock DeserializeLayout(string json, out List<ITool> hiddenAutoHide)
    {
        hiddenAutoHide = [];
        var root = _serializer.Deserialize<RootDock>(json);
        if (root?.VisibleDockables is not { Count: > 0 } || FindDockable(root, d => d.Id == "documents") is not DocumentDock)
            throw new InvalidDataException(_language["DocumentWellMissing"]);

        // The edge strips bind to Count, which must notify when a tool is pinned or unpinned.
        root.LeftPinnedDockables = new AvaloniaList<IDockable>(root.LeftPinnedDockables ?? []);
        root.RightPinnedDockables = new AvaloniaList<IDockable>(root.RightPinnedDockables ?? []);
        root.TopPinnedDockables = new AvaloniaList<IDockable>(root.TopPinnedDockables ?? []);
        root.BottomPinnedDockables = new AvaloniaList<IDockable>(root.BottomPinnedDockables ?? []);
        var saved = JsonNode.Parse(json)?[HiddenToolsKey]?.Deserialize<HiddenTool[]>() ?? [];
        foreach (var placement in saved)
        {
            if (FindTool(root, placement.ToolId) is not { } tool ||
                FindDockable(root, d => d is IDock && d.Id == placement.OwnerId) is not IDock owner)
                continue;
            tool.OriginalOwner = owner;
            if (placement.AutoHide)
                hiddenAutoHide.Add(tool);
        }
        return root;
    }

    public void BindContent(IRootDock root)
    {
        _main = root;
        if (FindTool(root, ExplorerId) is Tool explorer)
            BindExplorer(explorer);
        if (FindTool(root, BookmarksId) is Tool bookmarks)
            BindBookmarks(bookmarks);
        if (FindTool(root, SolutionExplorerId) is Tool solutionExplorer)
            BindSolutionExplorer(solutionExplorer);
        if (FindTool(root, OutputId) is Tool output)
            BindOutput(output);
        if (FindTool(root, ErrorListId) is Tool errorList)
            BindErrorList(errorList);
        if (FindTool(root, PropertiesId) is Tool properties)
            BindProperties(properties);
        if (FindTool(root, TemplateBrowserId) is Tool templates)
            BindTemplateBrowser(templates);
        if (FindTool(root, RegisteredServersId) is Tool registeredServers)
            BindRegisteredServers(registeredServers);
        if (FindTool(root, FindInFilesId) is Tool findInFiles)
            BindFindInFiles(findInFiles);
        if (FindTool(root, FindResults1Id) is Tool findResults1)
            BindFindResults1(findResults1);
        if (FindTool(root, FindResults2Id) is Tool findResults2)
            BindFindResults2(findResults2);
        if (FindDockable(root, d => d.Id == "documents") is DocumentDock documents)
            documents.EmptyContent = string.Empty;
        InitLayout(root);
        // A new session restores tool placement and starts with an empty document well.
        while (FindDockable(root, d => d is IDocument and not ITool) is IDocument document)
            RemoveDockable(document, collapse: true);
        NormalizeDocumentGroups(root);
    }

    private void BindExplorer(Tool explorer)
    {
        if (_explorerView == null)
        {
            _explorerView = new ObjectExplorerView(_language, _commands, _explorer, Settings);
            if (ScriptRequested != null)
                _explorerView.ScriptRequested += ScriptRequested;
        }
        BindTitle(explorer, "ObjectExplorer");
        explorer.Content = _explorerView;
    }

    private void BindBookmarks(Tool bookmarks)
    {
        if (_bookmarksView == null)
        {
            _bookmarksView = new BookmarksView(_language, _commands, _bookmarks);
            _bookmarksView.NavigateRequested += entry => BookmarkNavigateRequested?.Invoke(entry);
            _bookmarksView.SelectionChanged += (s, e) => BookmarkSelectionChanged?.Invoke(s, e);
        }
        BindTitle(bookmarks, "BookmarksWindow");
        bookmarks.Content = _bookmarksView;
    }

    private void BindSolutionExplorer(Tool tool)
    {
        _solutionExplorerView ??= new SolutionExplorerView(_language, Solutions) { Host = SolutionHost };
        BindTitle(tool, "SolutionExplorer");
        tool.Content = _solutionExplorerView;
    }

    private void BindOutput(Tool output)
    {
        _outputView ??= new OutputWindowView(_language, _outputLog, Settings);
        BindTitle(output, "Output");
        output.Content = _outputView;
    }

    private void BindErrorList(Tool tool)
    {
        if (ErrorListView is null)
        {
            ErrorListView = new ErrorListView(_language);
            ErrorListView.NavigateRequested += entry => DiagnosticNavigateRequested?.Invoke(entry);
        }
        BindTitle(tool, "ErrorList");
        tool.Content = ErrorListView;
    }

    private void BindFindInFiles(Tool tool)
    {
        FindInFilesView ??= new FindInFilesView(_language, SearchState) { Host = _findInFilesHost };
        BindTitle(tool, "FindInFilesToolTitle");
        tool.Content = FindInFilesView;
    }

    private void BindFindResults1(Tool tool)
    {
        if (FindResults1View is null)
        {
            FindResults1View = new FindResultsView(_language, FindResultsTarget.FindResults1);
            FindResults1View.NavigateRequested += match => FindResultNavigateRequested?.Invoke(match);
        }
        BindTitle(tool, "FindResults1");
        tool.Content = FindResults1View;
    }

    private void BindFindResults2(Tool tool)
    {
        if (FindResults2View is null)
        {
            FindResults2View = new FindResultsView(_language, FindResultsTarget.FindResults2);
            FindResults2View.NavigateRequested += match => FindResultNavigateRequested?.Invoke(match);
        }
        BindTitle(tool, "FindResults2");
        tool.Content = FindResults2View;
    }

    private void BindTemplateBrowser(Tool tool)
    {
        _templateBrowserView ??= new TemplateBrowserView(_language, Templates, Settings) { Host = TemplateHost };
        BindTitle(tool, "TemplateBrowserTitle");
        tool.Content = _templateBrowserView;
    }

    private void BindProperties(Tool tool)
    {
        if (_propertiesGrid == null)
        {
            _propertiesGrid = new PropertyGrid(_language, Settings, "properties-window");
            _propertiesGrid.SetProperties(_properties);
        }
        BindTitle(tool, "PropertiesToolTitle");
        tool.Content = _propertiesGrid;
    }

    internal void BindTitle(DockableBase dockable, string key) =>
        dockable.Bind(DockableBase.TitleProperty, LocExtension.Bind(_language, key));

    public string Serialize(IRootDock root)
    {
        var hidden = new List<HiddenTool>();
        foreach (var layout in new[] { root }.Concat(root.Windows?.Select(w => w.Layout).OfType<IRootDock>() ?? []))
        {
            foreach (var tool in layout.HiddenDockables?.OfType<ITool>() ?? [])
            {
                if (tool.OriginalOwner is not IDock owner)
                    continue;
                if (string.IsNullOrEmpty(owner.Id) || FindDockable(root, d => d.Id == owner.Id) != owner)
                    owner.Id = Guid.NewGuid().ToString("N");
                hidden.Add(new HiddenTool(tool.Id, owner.Id, _hiddenAutoHide.Contains(tool)));
            }
        }
        var json = _serializer.Serialize((RootDock)root);
        if (hidden.Count == 0)
            return json;
        // Dock persists hidden tools but omits their runtime OriginalOwner links.
        var dock = JsonNode.Parse(json)!.AsObject();
        dock[HiddenToolsKey] = JsonSerializer.SerializeToNode(hidden);
        return dock.ToJsonString();
    }

    private sealed record HiddenTool(string ToolId, string OwnerId, bool AutoHide);
}
