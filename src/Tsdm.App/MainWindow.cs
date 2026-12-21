using Avalonia;
using System.Runtime.InteropServices;
using System.Globalization;
using System.Data.Common;
using System.Text.Json;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Dock.Model.Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Controls;
using Dock.Model.Core;
using Dock.Model.Core.Events;
using Tsdm.Core;
using Tsdm.Data;
using Tsdm.Scripting;

namespace Tsdm.App;

public sealed partial class MainWindow : Window
{
    [DllImport("libc", EntryPoint = "geteuid")]
    private static extern uint GetEffectiveUserId();

    /// <summary>Opens a query session on the server connected through File ▸ Connect Object
    /// Explorer, or null when none is connected.</summary>
    internal Func<CancellationToken, Task<IQuerySession>>? ServerConnection { get; set; }

    /// <summary>Test seam: when true, New Query with no active editor connection, Object Explorer
    /// server or <see cref="ServerConnection"/> opens a disconnected editor instead of DLG-001 (SH-003 control 6).
    /// UI tests that only need an editor set <see cref="OpenDisconnectedNewQueryByDefault"/>.</summary>
    internal bool OpenDisconnectedNewQuery { get; set; } = OpenDisconnectedNewQueryByDefault;

    /// <summary>Initial <see cref="OpenDisconnectedNewQuery"/> for new windows; false in the product.</summary>
    internal static bool OpenDisconnectedNewQueryByDefault { get; set; }

    /// <summary>Test seam: when set, DLG-001 opens this connection experience instead of the
    /// Connection Dialog setting. UI tests that drive the classic dialog set
    /// <see cref="ConnectionExperienceOverrideByDefault"/>.</summary>
    internal ConnectionExperienceOption? ConnectionExperienceOverride { get; set; } = ConnectionExperienceOverrideByDefault;

    /// <summary>Initial <see cref="ConnectionExperienceOverride"/> for new windows; null in the product.</summary>
    internal static ConnectionExperienceOption? ConnectionExperienceOverrideByDefault { get; set; }

    /// <summary>Opens an Object Explorer server session from DLG-001 input. Replaceable so tests
    /// can connect servers without a live SQL Server instance.</summary>
    internal OpenExplorerSessionHandler? OpenExplorerSession { get; set; }

    internal delegate Task<IServerSession> OpenExplorerSessionHandler(ConnectionProfile profile, string password,
        Func<EntraDeviceCode, Task> showDeviceCode, CancellationToken cancellationToken);

    /// <summary>Opens a query editor's session from DLG-001 input. Replaceable so tests can attach
    /// a session without a server.</summary>
    internal OpenQuerySessionHandler? OpenQuerySession { get; set; }

    internal delegate Task<IQuerySession> OpenQuerySessionHandler(ConnectionProfile profile, string password,
        Func<EntraDeviceCode, Task> showDeviceCode, CancellationToken cancellationToken);

    public CommandRegistry Commands { get; } = new();

    public KeyBindingMap KeyMap { get; } = new();

    public KeyBindingEngine KeyEngine { get; }

    internal ObjectExplorerModel Explorer { get; } = new();

    internal BookmarkStore Bookmarks { get; } = new();

    internal OutputLogStore OutputLog { get; }

    /// <summary>Clock for new Activity Monitor tabs; tests replace it to drive the refresh timer.</summary>
    internal TimeProvider ActivityMonitorTime { get; set; } = TimeProvider.System;

    internal NavigationHistory NavigationHistory { get; } = new();

    internal SearchSessionState SearchState { get; } = new();

    /// <summary>Optional confirmation seam for Clear Bookmarks (QE-002 §7 Bookmarks 3). Defaults to
    /// showing <see cref="ConfirmClearBookmarksDialog"/>.</summary>
    internal Func<Task<bool>>? ConfirmClearBookmarks { get; set; }

    /// <summary>Opens Help menu links such as <c>ViewHelp</c>; tests replace the system launcher.</summary>
    internal Func<Uri, Task>? OpenHelpLink { get; set; }

    internal string StatusText => _statusText;

    /// <summary>Application status bar state text (SH-005 §7).</summary>
    public ShellStatus Status { get; } = new();

    /// <summary>The non-modal "newer release available" bar (S-38).</summary>
    internal UpdateNoticeBar UpdateNotice { get; }

    /// <summary>S-38 rules 1–2: once per launch, after <paramref name="delay"/>, checks for a newer release
    /// (the request runs on the thread pool) and shows the notice when there is one.</summary>
    internal async Task CheckForUpdatesAsync(StartupUpdateCheck check, TimeSpan delay)
    {
        if (!check.IsAvailable)
            return;
        await Task.Delay(delay);
        var notice = await check.RunAsync();
        if (notice != null)
            UpdateNotice.Show(notice);
    }

    /// <summary>Notifications behind the status bar bell (SH-005 §5).</summary>
    public NotificationCenter Notifications { get; } = new();

    internal ShellStatusBar StatusBar { get; private set; } = null!;

    internal bool IsPresenterMode { get; private set; }

    /// <summary>Opens a file picker for File ▸ Open commands. Replaceable in tests.</summary>
    internal Func<FilePickerOpenOptions, Task<IReadOnlyList<IStorageFile>>> PickOpenFiles { get; set; }

    /// <summary>Optional file picker override for Database ▸ Tasks ▸ Import Flat File tests.</summary>
    internal Func<FilePickerOpenOptions, Task<IReadOnlyList<IStorageFile>>>? PickFlatFile { get; set; }

    /// <summary>Optional database list override for the Import and Export Wizard's SQL Server provider in tests.</summary>
    internal ImportExportDatabaseLister? ListImportExportDatabases { get; set; }
    internal ImportExportCatalogFactory? OpenImportExportCatalog { get; set; }

    /// <summary>Optional save file picker override for document Save/Save As commands in tests.</summary>
    internal Func<FilePickerSaveOptions, Task<IStorageFile?>>? PickSaveFile { get; set; }

    /// <summary>Solution and project commands (P2-005).</summary>
    internal SolutionCommands? Solutions { get; private set; }

    /// <summary>Template Browser actions (P2-003); null until the shell is built.</summary>
    internal TemplateBrowserCommands? Templates { get; private set; }

    /// <summary>Opens a project file, connecting a query with the given profile (P2-005 §7.3).</summary>
    internal Func<string, ConnectionProfile?, Task>? OpenProjectFile { get; private set; }

    /// <summary>Registered Servers storage (P2-004 §7.8); replaceable in tests.</summary>
    internal RegisteredServerStore RegisteredServers
    {
        get => _registeredServers ??= new RegisteredServerStore(_registeredServersPaths!,
            message => Console.Error.WriteLine(message));
        set => _registeredServers = value;
    }

    private RegisteredServerStore? _registeredServers;
    private AppPaths? _registeredServersPaths;

    /// <summary>Registered Servers actions (P2-004).</summary>
    internal RegisteredServerCommands? RegisteredServerActions { get; private set; }

    /// <summary>Opens a connected query editor for a registered server (P2-004 §6).</summary>
    internal Func<ConnectionProfile, Task>? OpenRegisteredQuery { get; private set; }

    /// <summary>P2-004 §7.7: New Query on a registered group; connects each server and opens one multi-server editor.</summary>
    internal Func<string, IReadOnlyList<RegisteredServer>, Task>? OpenRegisteredGroupQuery { get; private set; }

    /// <summary>Connects Object Explorer to a registered server (P2-004 §6).</summary>
    internal Func<ConnectionProfile, Task>? ConnectRegisteredExplorer { get; private set; }

    /// <summary>Creates the New Server Registration / Edit Server Registration Properties dialog (P2-004 §4).</summary>
    internal Func<ConnectionProfile?, ConnectDialogRegistration, ConnectDialog> CreateRegistrationDialog { get; private set; } = null!;

    /// <summary>Shows DLG-001 and returns the profile that connected, for a project's Connections folder.</summary>
    internal Func<Task<ConnectionProfile?>>? DefineConnection { get; set; }

    internal Action? CancelGridExport
    {
        get;
        set
        {
            field = value;
            StatusBar.ShowGridExportProgress(value != null);
        }
    }

    /// <summary>Optional script generator override for Object Explorer Script As in tests.</summary>
    internal Func<ObjectExplorerNode, ScriptAsRequest, ScriptAsAction, ScriptingSettings, CancellationToken, Task<string>>? GenerateObjectScript { get; set; }

    internal Func<ObjectExplorerNode, CancellationToken, Task<TaskDialogSession<INewDatabaseSession>>>? OpenNewDatabaseSession { get; set; }

    /// <summary>Test hook: runs a standard report for the Object Explorer node (P2-016 §7).</summary>
    internal Func<ObjectExplorerNode, ReportDefinition, ReportContext, CancellationToken, Task<ReportData>>? RunStandardReport { get; set; }

    /// <summary>Test hook: opens the Login dialog session (login name null for Login - New).</summary>
    internal Func<ObjectExplorerNode, string?, CancellationToken, Task<TaskDialogSession<ILoginSession>>>? OpenLoginSession { get; set; }

    /// <summary>Test hook: opens the Restore Database dialog session (P2-012).</summary>
    internal Func<ObjectExplorerNode, CancellationToken, Task<TaskDialogSession<IRestoreDatabaseSession>>>? OpenRestoreDatabaseSession { get; set; }

    /// <summary>Test hook replacing the Table Designer save session (server root, database).</summary>
    internal Func<ObjectExplorerNode, string, CancellationToken, Task<ITableDesignerSession>>? OpenTableDesignerSession { get; set; }

    internal Func<ObjectExplorerNode, CancellationToken, Task<TaskDialogSession<IServerPropertiesSession>>>? OpenServerPropertiesSession { get; set; }

    internal Func<ObjectExplorerNode, string, CancellationToken, Task<TaskDialogSession<IDatabasePropertiesSession>>>? OpenDatabasePropertiesSession { get; set; }

    internal Func<ObjectExplorerNode, string, string, string, CancellationToken, Task<TaskDialogSession<ITablePropertiesSession>>>? OpenTablePropertiesSession { get; set; }

    internal Func<ObjectExplorerNode, string, IGenerateScriptsObjectCatalog>? CreateGenerateScriptsCatalog { get; set; }
    internal Func<ObjectExplorerNode, string, IGenerateScriptsGenerator>? CreateGenerateScriptsGenerator { get; set; }

    internal Func<ObjectExplorerNode, CancellationToken, Task<TaskDialogSession<IDeleteObjectSession>>>? OpenDeleteObjectSession { get; set; }

    private readonly Dictionary<ObjectExplorerNode, TaskDialogWindow<IServerPropertiesSession>> _openServerPropertiesDialogs = [];
    private readonly Dictionary<ObjectExplorerNode, Window> _openDatabasePropertiesDialogs = [];
    private readonly Dictionary<ObjectExplorerNode, Window> _openTablePropertiesDialogs = [];

    internal Func<FilterSettingsDialog, Task<ObjectExplorerFolderFilter?>>? ShowFilterSettingsDialog { get; set; }

    /// <summary>Optional clipboard writer override for Script As to Clipboard and Copy Full Path in tests.</summary>
    internal Func<string, Task>? CopyToClipboard { get; set; }

    /// <summary>Optional file-manager launcher override for Open Containing Folder in tests.</summary>
    internal Func<string, Task<bool>>? OpenContainingFolderHandler { get; set; }

    private Func<Task>? _checkExternalChanges;
    private Task? _externalChangeCheckTask;
    private Func<Task<bool>>? _requestClose;
    private Func<bool>? _handleUserClosing;
    private bool _closingInProgress;
    private bool _closeApproved;
    private bool _changingDatabaseAvailability;

    /// <summary>True while a Take Offline or Bring Online operation is running from Object Explorer.</summary>
    internal bool IsChangingDatabaseAvailability => _changingDatabaseAvailability;

    /// <summary>Runs the coordinated shell close flow (SH-001 §7 Closing) and closes the window
    /// if the user does not cancel.</summary>
    internal Task<bool> RequestCloseAsync() => _requestClose?.Invoke() ?? Task.FromResult(true);

    /// <summary>True while the shell exit confirmation flow is active.</summary>
    internal bool IsClosingInProgress => _closingInProgress;

    /// <summary>Simulates a non-programmatic window-manager close request in headless tests.</summary>
    internal bool SimulateUserCloseRequest() => _handleUserClosing?.Invoke() ?? false;

    /// <summary>Checks open file-backed editors for external modifications and prompts to reload
    /// (QE-001 §7 Opening files 6, §10).</summary>
    internal Task CheckExternalFileChangesAsync() => _checkExternalChanges?.Invoke() ?? Task.CompletedTask;

    internal static readonly AttachedProperty<string?> CanonicalPathProperty =
        AvaloniaProperty.RegisterAttached<MainWindow, Document, string?>("CanonicalPath");

    internal static readonly AttachedProperty<string?> BookmarkDocumentKeyProperty =
        AvaloniaProperty.RegisterAttached<MainWindow, Document, string?>("BookmarkDocumentKey");

    internal static string? GetBookmarkDocumentKey(Document document)
    {
        var canonical = document.GetValue(CanonicalPathProperty);
        return !string.IsNullOrWhiteSpace(canonical) ? canonical : document.GetValue(BookmarkDocumentKeyProperty);
    }

    public static readonly AttachedProperty<string?> DocumentTooltipProperty =
        AvaloniaProperty.RegisterAttached<MainWindow, Document, string?>("DocumentTooltip");

    public static string? GetDocumentTooltip(Document document) => document.GetValue(DocumentTooltipProperty);

    public static void SetDocumentTooltip(Document document, string? value) =>
        document.SetValue(DocumentTooltipProperty, value);

    public static readonly AttachedProperty<bool> IsDocumentPinnedProperty =
        AvaloniaProperty.RegisterAttached<MainWindow, Document, bool>("IsDocumentPinned");

    public static bool GetIsDocumentPinned(Document document) => document.GetValue(IsDocumentPinnedProperty);

    public static void SetIsDocumentPinned(Document document, bool value) =>
        document.SetValue(IsDocumentPinnedProperty, value);

    internal static readonly AttachedProperty<QueryWindowTitle?> QueryTitleProperty =
        AvaloniaProperty.RegisterAttached<MainWindow, Document, QueryWindowTitle?>("QueryTitle");

    internal static readonly AttachedProperty<bool> IsTableDesignerProperty =
        AvaloniaProperty.RegisterAttached<MainWindow, Document, bool>("IsTableDesigner");

    internal static readonly AttachedProperty<bool> IsTextEditorProperty =
        AvaloniaProperty.RegisterAttached<MainWindow, Control, bool>("IsTextEditor");

    internal static readonly AttachedProperty<CommandScope?> CommandScopeProperty =
        AvaloniaProperty.RegisterAttached<MainWindow, AvaloniaObject, CommandScope?>("CommandScope");

    // Take the snapshot at close so it reflects successful saves and holds no editor or live session.
    internal const string ObjectExplorerDetailsDocumentId = "object-explorer-details";

    private static readonly AttachedProperty<Func<Func<Task<bool>>>?> CaptureTabReopenProperty =
        AvaloniaProperty.RegisterAttached<MainWindow, Document, Func<Func<Task<bool>>>?>("CaptureTabReopen");

    internal static readonly AttachedProperty<string?> KeyScopeProperty =
        AvaloniaProperty.RegisterAttached<MainWindow, AvaloniaObject, string?>("KeyScope");

    /// <summary>Marks a control (such as the Keyboard Options shortcut capture box) as capturing
    /// raw keystrokes so the shell's shortcut dispatcher ignores them.</summary>
    internal static readonly AttachedProperty<bool> IsShortcutCaptureProperty =
        AvaloniaProperty.RegisterAttached<MainWindow, Control, bool>("IsShortcutCapture");

    /// <summary>Keyring (Linux) or Credential Manager (Windows) for remembered passwords (DLG-001);
    /// replaceable in tests.</summary>
    internal IConnectionPasswordStore PasswordStore { get; set; } = ConnectionPasswordStores.CreateDefault();
    private Func<string, IQuerySession?, Task>? _openScriptQuery;
    private string _statusText = string.Empty;
    private bool _suppressNextTextInput;
    private string? _suppressedTextSymbol;
    /// <summary>The title row hosting the menu bar and caption buttons (S-39).</summary>
    internal ShellTitleBar TitleBar { get; }
    internal IKerberosTicketCache KerberosTicketCache { get; set; } = KerberosTicketCaches.Default;

    /// <summary>Opens a new unsaved query editor pre-populated with generated SQL text (DLG-002 §7.4, OE-006 §6).</summary>
    internal Task OpenScriptQueryAsync(string sql, IQuerySession? session = null) =>
        _openScriptQuery?.Invoke(sql, session) ?? Task.CompletedTask;

    public MainWindow(WindowLayoutStore? store = null, SettingsStore? settings = null,
        ConnectionHistory? history = null, bool runStartup = false, StartupArguments? startupArguments = null,
        bool? nativeTitleBar = null)
    {
        PickOpenFiles = StorageProvider.OpenFilePickerAsync;
        KeyEngine = new KeyBindingEngine(KeyMap, Commands);
        KeyMap.ResetToDefaults();
        var app = Application.Current as DesktopApp;
        var language = app?.Language ?? new Localizer(CultureInfo.CurrentUICulture, viewResources: DesktopApp.AppStrings);
        var title = OperatingSystem.IsLinux() && GetEffectiveUserId() == 0 ? "AdministratorTitle" : "ProductName";
        Title = language[title];
        Classes.Add("mainShell");
        // S-39: one choice for the main window and the dialogs it opens.
        var useNativeTitleBar = nativeTitleBar ?? ShellTitleBar.NativeTitleBarRequested(Environment.GetEnvironmentVariable);
        Icon = AppIcon.CreateWindowIcon();

        AvaloniaObject? activeDocument = null;
        QueryDocument? activeQuery = null;
        ExecutionPlanDocument? activePlanDocument = null;
        ExecutionPlanComparisonDocument? activePlanComparison = null;
        var planComparisonNumber = 0;
        Control? focusedControl = null;
        var isNavigatingHistory = false;
        var chordFallbackTimer = new DispatcherTimer();
        Window? fallbackWindow = null;
        var fallbackUsesControl = false;

        DirectoryInfo? ephemeralSettingsDirectory = null;
        var optionsSettings = settings ?? app?.Settings;
        if (optionsSettings == null)
        {
            ephemeralSettingsDirectory = Directory.CreateTempSubdirectory("tsdm-options-");
            var ephemeralPaths = new AppPaths(
                ephemeralSettingsDirectory.FullName,
                ephemeralSettingsDirectory.FullName,
                ephemeralSettingsDirectory.FullName,
                ephemeralSettingsDirectory.FullName);
            optionsSettings = new SettingsStore(ephemeralPaths, _ => { });
        }

        var recovery = new QueryRecoveryStore(optionsSettings.StateDirectory,
            error => Console.Error.WriteLine(language.Format("AutoRecoverFailed", error.Message)));
        var recoveryTimer = new DispatcherTimer();

        var presenterSettings = optionsSettings.CreatePresenterStore();
        var presenterTypography = app == null ? null : new PresenterTypography(app);
        OutputLog = new OutputLogStore(optionsSettings);
        var navigator = new DocumentNavigator(language);
        var databaseSelector = new AvailableDatabasesSelector(language);
        var shortcutUsesControl = false;
        var configDirectory = Path.GetDirectoryName(optionsSettings.FilePath)!;
        _registeredServersPaths = new AppPaths(configDirectory, configDirectory, configDirectory, configDirectory);
        var factory = new ShellDockFactory(language, Commands, Explorer, Bookmarks, OutputLog, KeyMap, HandleShortcutKeyDown)
        {
            Settings = optionsSettings,
            RegisteredServerStore = () => RegisteredServers,
            SearchState = SearchState
        };
        var layout = factory.CreateLayout();
        try
        {
            layout = store?.Load(factory.Restore) ?? layout;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine(language.Format("LayoutReadError", ex.Message));
        }
        factory.BindContent(layout);
        var host = new DockControl { Factory = factory, Layout = layout, InitializeFactory = true, Focusable = true };
        host.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "DocumentWorkspace"));
        var shell = new DockPanel();
        var entra = new EntraSignIn();
        Explorer.Dispatch = action =>
        {
            if (Dispatcher.UIThread.CheckAccess())
                action();
            else
                Dispatcher.UIThread.Post(action);
        };
        Explorer.ApplyLocalization(key => language[key], language["ObjectExplorerServerNode"]);
        Explorer.LoadFailed += ExplorerLoadFailed;

        Commands.Global.Register("ConnectObjectExplorer", OpenConnectMenu);
        Commands.Global.Register("DisconnectObjectExplorer", DisconnectExplorerServer, () => Explorer.CanDisconnect);
        Commands.Global.Register("StopObjectExplorer", Explorer.StopAll, () => Explorer.CanStop);
        Commands.Global.Register("FilterObjectExplorer", OpenFilterSettingsDialog, () => Explorer.CanFilter);
        Commands.Global.Register("RemoveObjectExplorerFilter", RemoveExplorerFilter, () => Explorer.CanRemoveFilter);
        Commands.Global.Register("RefreshObjectExplorer", RefreshExplorerNode, () => Explorer.CanRefresh);
        Commands.Global.Register("GroupObjectExplorerBySchema",
            () => Explorer.GroupBySchema = !Explorer.GroupBySchema,
            () => Explorer.CanGroupBySchema);
        Commands.Global.Register("NewDatabase", OpenNewDatabaseDialog, CanOpenNewDatabase);
        Commands.Global.Register("NewLogin", () => OpenLoginDialog(null), CanOpenNewLogin);
        Commands.Global.Register("TakeDatabaseOffline", () => _ = TakeSelectedDatabaseOfflineAsync(), CanTakeSelectedDatabaseOffline);
        Commands.Global.Register("BringDatabaseOnline", () => _ = BringSelectedDatabaseOnlineAsync(), CanBringSelectedDatabaseOnline);
        Commands.Global.Register("ImportFlatFile", OpenFlatFileImport, CanOpenFlatFileImport);
        Commands.Global.Register("ImportData", () => OpenImportExportWizard(ImportExportDirection.Import),
            () => CanOpenImportExportWizard(ImportExportDirection.Import));
        Commands.Global.Register("ExportData", () => OpenImportExportWizard(ImportExportDirection.Export),
            () => CanOpenImportExportWizard(ImportExportDirection.Export));
        Commands.Global.Register("GenerateScripts", OpenGenerateScriptsWizard, CanGenerateScripts);
        Commands.Global.Register("BackUpDatabase", () => OpenBackupDatabaseDialog(), CanOpenBackupDatabase);
        Commands.Global.Register("NodeProperties", OpenNodePropertiesDialog, CanOpenNodeProperties);
        Commands.Global.Register("DeleteObject", OpenDeleteObjectDialogForSelectedNode, CanDeleteSelectedNode);
        Commands.Global.Register("ViewDependencies", OpenViewDependenciesForSelectedNode, CanViewDependenciesForSelectedNode);
        Commands.Global.Register("RestoreDatabase", OpenRestoreDatabaseDialog, CanOpenRestoreDatabase);
        var maintenanceDialogOpen = false;
        RegisterMaintenance("RebuildAllIndexes", "ObjectExplorerRebuildAll", ObjectExplorerMaintenanceAction.RebuildIndex, allIndexes: true);
        RegisterMaintenance("ReorganizeAllIndexes", "ObjectExplorerReorganizeAll", ObjectExplorerMaintenanceAction.ReorganizeIndex, allIndexes: true);
        RegisterMaintenance("DisableAllIndexes", "ObjectExplorerDisableAll", ObjectExplorerMaintenanceAction.DisableIndex, allIndexes: true);
        RegisterMaintenance("RebuildIndex", "ObjectExplorerRebuild", ObjectExplorerMaintenanceAction.RebuildIndex);
        RegisterMaintenance("ReorganizeIndex", "ObjectExplorerReorganize", ObjectExplorerMaintenanceAction.ReorganizeIndex);
        RegisterMaintenance("DisableIndex", "ObjectExplorerDisable", ObjectExplorerMaintenanceAction.DisableIndex);
        RegisterMaintenance("EnableTrigger", "ObjectExplorerEnable", ObjectExplorerMaintenanceAction.EnableTrigger);
        RegisterMaintenance("DisableTrigger", "ObjectExplorerDisable", ObjectExplorerMaintenanceAction.DisableTrigger);
        RegisterAgentJobCommands(language);
        RegisterAgentAlertCommands(language);
        RegisterAgentOperatorCommands(language);
        RegisterAgentProxyCommands(language);
        RegisterAgentPropertiesCommands(language);
        Explorer.PropertyChanged += ExplorerStateChanged;
        Commands.Global.Register("ClearEntraCache", ClearEntraCache);
        Commands.Global.Register("Exit", () => _ = RequestCloseAsync());
        Commands.Global.Register("ObjectExplorer", () => factory.ShowObjectExplorer(layout));
        Commands.Global.Register("BookmarksWindow", () => factory.ShowBookmarks(layout));
        var solutionCommands = new SolutionCommands(this, factory, () => layout, language, optionsSettings,
            include => BuildCloseEntries(include));
        solutionCommands.Register(Commands.Global);
        solutionCommands.Workspace.Changed += (_, _) => Commands.Refresh();
        Solutions = solutionCommands;
        RegisteredServerActions = new RegisteredServerCommands(this, factory, () => layout, language);
        RegisteredServerActions.Register(Commands.Global);
        Commands.Global.Register("Output", () => factory.ShowOutput(layout));
        IReadOnlyList<ErrorListEntry> errorEntries = [];
        Commands.Global.Register("ErrorList", () => factory.ShowErrorList(layout)?.SetEntries(errorEntries));
        Commands.Global.Register("PropertiesWindow", () => factory.ShowProperties(layout, host.Bounds.Width));
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (HandleShortcutKeyDown(e) || (!e.Handled && ToolPositionMenu.HandleShortcut(e)))
                e.Handled = true;
        }, RoutingStrategies.Tunnel);
        AddHandler(TextInputEvent, (_, e) =>
        {
            if (!_suppressNextTextInput)
                return;
            var symbol = _suppressedTextSymbol;
            _suppressNextTextInput = false;
            _suppressedTextSymbol = null;
            if (string.IsNullOrEmpty(symbol) || string.Equals(e.Text, symbol, StringComparison.OrdinalIgnoreCase))
                e.Handled = true;
        }, RoutingStrategies.Tunnel);
        AddHandler(KeyUpEvent, (_, _) =>
        {
            _suppressNextTextInput = false;
            _suppressedTextSymbol = null;
        }, RoutingStrategies.Tunnel);
        AddHandler(PointerPressedEvent, (_, e) =>
        {
            CancelPendingChord();
            if (!e.Handled && ShellDockFactory.HandleCaptionDoubleClick(e))
                e.Handled = true;
        }, RoutingStrategies.Tunnel);
        Deactivated += (_, _) => CancelPendingChord();
        // Full screen applies to the window the shortcut came from: the main window or a floating
        // document host. Menu and toolbar invocations target the main window.
        Window? shortcutWindow = null;
        chordFallbackTimer.Tick += (_, _) =>
        {
            shortcutWindow = fallbackWindow;
            shortcutUsesControl = fallbackUsesControl;
            StopChordFallback();
            try
            {
                KeyEngine.CompletePendingFallback();
            }
            finally
            {
                shortcutWindow = null;
                shortcutUsesControl = false;
            }
        };
        Commands.Global.Register("FullScreen", () => FullScreenToggle.Toggle(shortcutWindow ?? this));
        Commands.Global.Register("CloseIdleConnections", SqlConnections.ClearIdlePools);
        Commands.Global.Register("About", async () => await new AboutDialog(language).ShowDialog(this));
        const string project = "https://github.com/caioxcezar/TSDM";
        RegisterHelpLink("ViewHelp", project + "/blob/main/docs/README.md");
        RegisterHelpLink("GettingStarted", project + "/blob/main/docs/README.md#getting-started");
        RegisterHelpLink("TipsAndTricks", project + "/blob/main/docs/README.md#tips-and-tricks");
        RegisterHelpLink("ReleaseNotes", project + "/releases");
        Commands.Global.Register("Help", async () =>
        {
            if (CurrentFocusTarget() is { } target &&
                target.FindAncestorOfType<SqlEditor>(includeSelf: true) is { } activeEditor &&
                activeEditor.SelectedText.Trim() is { Length: > 0 and <= 128 } keyword &&
                keyword.All(character => char.IsAsciiLetterOrDigit(character) || character == '_'))
            {
                var search = Uri.EscapeDataString($"Transact-SQL {keyword}");
                await Launcher.LaunchUriAsync(new Uri($"https://learn.microsoft.com/search/?terms={search}"));
                return;
            }
            Commands["ViewHelp"].Execute(null);
        });
        Commands.Global.Register("PresenterMode", TogglePresenterMode);
        presenterSettings.Changed += PresenterSettingsChanged;
        Closed += (_, _) =>
        {
            presenterSettings.Changed -= PresenterSettingsChanged;
            presenterTypography?.Apply(null);
        };
        Commands.Global.Register("ContextMenu", OpenFocusedContextMenu);
        Commands.Global.Register("CloseToolWindow", () => CloseFocusedToolWindow(), () => CanCloseFocusedToolWindow());
        Commands.Global.Register("DockMenu", () => OpenFocusedToolDockMenu(), () => CanCloseFocusedToolWindow());
        Commands.Global.Register("AutoHide", AutoHideFocusedToolWindow, CanAutoHideFocusedToolWindow);
        Commands.Global.Register("AutoHideAll", () => factory.AutoHideAll(layout), () => factory.HasDockedTools(layout));
        var toolbar = new ShellToolbar(language, Commands, settings, KeyMap);
        toolbar.ActiveEditor = () => activeDocument switch
        {
            Document { Content: QueryDocumentView view } => view.ActiveEditor,
            Document { Content: SqlEditor editor } => editor,
            _ => null
        };
        var menuBar = new ShellMenu(language, app, Commands, toolbar, KeyMap);
        menuBar.RestoreSearchFocus = () => focusedControl?.Focus();
        menuBar.ActiveEditorAppearance = () => optionsSettings.Get(SettingsStore.EditorAppearance);
        Commands.Global.Register("MatchTheme", () => optionsSettings.Set(SettingsStore.EditorAppearance, EditorAppearanceOption.MatchTheme));
        Commands.Global.Register("EditorLight", () => optionsSettings.Set(SettingsStore.EditorAppearance, EditorAppearanceOption.Light));
        Commands.Global.Register("EditorDark", () => optionsSettings.Set(SettingsStore.EditorAppearance, EditorAppearanceOption.Dark));
        Commands.Global.Register("EditorLightContrast", () => optionsSettings.Set(SettingsStore.EditorAppearance, EditorAppearanceOption.LightHighContrast));
        Commands.Global.Register("EditorDarkContrast", () => optionsSettings.Set(SettingsStore.EditorAppearance, EditorAppearanceOption.DarkHighContrast));
        // S-39: the menu row is the title bar unless TSDM_NATIVE_TITLEBAR=1 keeps the desktop's own.
        var titleBar = new ShellTitleBar(this, menuBar, useNativeTitleBar,
            () => Commands["Exit"].Execute(null));
        TitleBar = titleBar;
        DockPanel.SetDock(titleBar, Avalonia.Controls.Dock.Top);
        shell.Children.Add(titleBar);
        DockPanel.SetDock(toolbar, Avalonia.Controls.Dock.Top);
        shell.Children.Add(toolbar);

        var designerBar = new TableDesignerToolbar(language, Commands);
        DockPanel.SetDock(designerBar, Avalonia.Controls.Dock.Top);
        shell.Children.Add(designerBar);

        // SH-004: SQL Editor toolbar on the second toolbar row, hosting AvailableDatabasesSelector (control 3).
        databaseSelector.ReturnFocusToEditor = () =>
        {
            if (activeDocument is Document { Content: QueryDocumentView { ActiveEditor: var sqlEditor } })
                sqlEditor.TextArea.Focus();
        };
        var sqlEditorBar = new SqlEditorToolbar(
            language,
            Commands,
            settings,
            databaseSelector,
            toolbar.CreateVisibilityItems(),
            toolbar.SetSqlEditorVisible,
            KeyMap);
        DockPanel.SetDock(sqlEditorBar, Avalonia.Controls.Dock.Top);
        shell.Children.Add(sqlEditorBar);

        var textEditorBar = new TextEditorToolbar(
            language,
            Commands,
            optionsSettings,
            toolbar.CreateVisibilityItems(),
            toolbar.SetTextEditorVisible,
            KeyMap);
        DockPanel.SetDock(textEditorBar, Avalonia.Controls.Dock.Top);
        shell.Children.Add(textEditorBar);

        // SH-005: the bar always exists so "Show status bar" can hide and show it immediately.
        var statusBar = new ShellStatusBar(language, Notifications);
        StatusBar = statusBar;
        DockPanel.SetDock(statusBar, Avalonia.Controls.Dock.Bottom);
        shell.Children.Add(statusBar);

        // S-38: the update notice sits just above the status bar.
        UpdateNotice = new UpdateNoticeBar(language,
            notice => StartupUpdateCheck.Skip(optionsSettings, notice.Version),
            page => _ = Launcher.LaunchUriAsync(page));
        DockPanel.SetDock(UpdateNotice, Avalonia.Controls.Dock.Bottom);
        shell.Children.Add(UpdateNotice);
        void ApplyEnvironmentSettings(string? key)
        {
            if (key is null || key == SettingsStore.AutoRecoverEnabled.Key || key == SettingsStore.AutoRecoverIntervalMinutes.Key)
                ConfigureAutoRecover();
            if (key is null || key == SettingsStore.KeyboardBindings.Key)
                KeyboardOptions.ApplyFromSettings(KeyMap, optionsSettings);
            if (key is null || key == SettingsStore.ShowStatusBar.Key)
                statusBar.IsVisible = optionsSettings.Get(SettingsStore.ShowStatusBar);
            if (key is null || key == SettingsStore.RecentFilePaths.Key)
                menuBar.SetRecentFiles(RecentFileHistory.Read(optionsSettings));
            if (key is null || key == SettingsStore.RecentFilesCount.Key)
                menuBar.MaxRecentFiles = optionsSettings.Get(SettingsStore.RecentFilesCount);
            if (key is null || key == SettingsStore.WindowMenuItemsCount.Key)
                menuBar.MaxWindowMenuItems = optionsSettings.Get(SettingsStore.WindowMenuItemsCount);
            if (key is null || key == SettingsStore.TitleCaseMenuBar.Key)
                menuBar.UseTitleCaseMenuBar = optionsSettings.Get(SettingsStore.TitleCaseMenuBar);
            if (key is null || key == SettingsStore.EditorAppearance.Key)
                menuBar.SyncEditorAppearance();
            if (key is null || key == SettingsStore.BoldSelectedTab.Key)
                Resources["DocumentTabSelectedFontWeight"] = optionsSettings.Get(SettingsStore.BoldSelectedTab)
                    ? Avalonia.Media.FontWeight.Bold
                    : Avalonia.Media.FontWeight.Normal;
            if (key is null || key == SettingsStore.MinimumTabWidth.Key)
                Resources["DocumentTabMinWidth"] = (double)optionsSettings.Get(SettingsStore.MinimumTabWidth);
            if (key is null || key == SettingsStore.MaximumTabWidth.Key)
                Resources["DocumentTabMaxWidth"] = (double)optionsSettings.Get(SettingsStore.MaximumTabWidth);
            if (key is null || key == SettingsStore.ShowCloseButtonOnTabs.Key)
                Classes.Set("hideTabCloseButton", !optionsSettings.Get(SettingsStore.ShowCloseButtonOnTabs));
            if (key is null || key == SettingsStore.ShowPinButtonOnUnpinnedTabs.Key)
                Classes.Set("hideUnpinnedTabPinButton", !optionsSettings.Get(SettingsStore.ShowPinButtonOnUnpinnedTabs));
            if (key is null || key == SettingsStore.ObjectExplorerHideSystemObjects.Key)
                Explorer.HideSystemObjects = optionsSettings.Get(SettingsStore.ObjectExplorerHideSystemObjects);
            // OE-002 §7.5: the option is the default for the toolbar toggle; saving it resets the toggle.
            if (key is null || key == SettingsStore.ObjectExplorerGroupBySchema.Key)
                Explorer.GroupBySchema = optionsSettings.Get(SettingsStore.ObjectExplorerGroupBySchema);
            if ((key == SettingsStore.Theme.Key || key == SettingsStore.SystemLightTheme.Key || key == SettingsStore.SystemDarkTheme.Key ||
                (key is null && !string.IsNullOrEmpty(optionsSettings.Get(SettingsStore.Theme)))) &&
                (app == null || !ReferenceEquals(optionsSettings, app.Settings)))
            {
                var themeName = optionsSettings.Get(SettingsStore.Theme);
                var matched = string.IsNullOrEmpty(themeName)
                    ? Avalonia.Styling.ThemeVariant.Default
                    : app?.Palettes.FirstOrDefault(p => string.Equals(p.Name, themeName, StringComparison.OrdinalIgnoreCase))?.Variant
                        ?? (string.Equals(themeName, "Dark", StringComparison.OrdinalIgnoreCase)
                            ? Avalonia.Styling.ThemeVariant.Dark
                            : string.Equals(themeName, "Light", StringComparison.OrdinalIgnoreCase)
                                ? Avalonia.Styling.ThemeVariant.Light
                                : Avalonia.Styling.ThemeVariant.Default);
                RequestedThemeVariant = matched;
            }
        }
        void EnvironmentSettingChanged(object? sender, string? key)
        {
            if (Dispatcher.UIThread.CheckAccess())
                ApplyEnvironmentSettings(key);
            else
                Dispatcher.UIThread.Post(() => ApplyEnvironmentSettings(key));
        }
        ApplyEnvironmentSettings(null);
        optionsSettings.Changed += EnvironmentSettingChanged;
        Closed += (_, _) => optionsSettings.Changed -= EnvironmentSettingChanged;
        void UpdateStatus()
        {
            _statusText = ShellStatusBar.Format(language, KeyEngine.Status, Status.Message);
            statusBar.Text = _statusText;
        }
        void KeyStatusChanged(object? sender, KeyBindingStatus status) => UpdateStatus();
        void ShellStatusChanged(object? sender, EventArgs e)
        {
            if (Dispatcher.UIThread.CheckAccess())
                UpdateStatus();
            else
                Dispatcher.UIThread.Post(UpdateStatus);
        }
        KeyEngine.StatusChanged += KeyStatusChanged;
        Status.Changed += ShellStatusChanged;
        void StatusLanguageChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => UpdateStatus();
        language.PropertyChanged += StatusLanguageChanged;
        Closed += (_, _) =>
        {
            language.PropertyChanged -= StatusLanguageChanged;
            Status.Dispose();
        };
        UpdateStatus();

        shell.Children.Add(host);
        Content = shell;
        if (!titleBar.IsNative)
            ShellTitleBar.ApplyDecorations(this, shell);

        var documents = factory.FindPrimaryDocumentDock(layout);
        var trackedDocumentDocks = new HashSet<DocumentDock>();
        var changingLayout = false;
        var namedLayouts = optionsSettings.CreateNamedWindowLayouts();
        var queryNumber = 0;
        var tableDesignerNumber = 0;
        var errorLogNumber = 0;
        var reportNumber = 0;
        var queryStoreReportNumber = 0;
        var activityMonitorNumber = 0;
        var newTableNumber = 0;
        var textFileNumber = 0;
        var openedFileNumber = 0;
        var viewerNumber = 0;
        var executionPlanNumber = 0;
        var closedTabs = new LinkedList<Func<Task<bool>>>();
        var restoringClosedTab = false;
        var lastFileDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Documents", "TSDM");
        var lastOptionsCategoryId = OptionsCatalog.EnvironmentGeneralId;
        Document? previousDocument = null;

        Commands.Global.Register("ResetWindowLayout", async () => await ChangeWindowLayoutAsync(null));
        Commands.Global.Register("SaveWindowLayout", async () => await ShowNamedLayoutDialogAsync(manage: false));
        Commands.Global.Register("ManageWindowLayouts", async () => await ShowNamedLayoutDialogAsync(manage: true));
        Commands.Global.RegisterParameterized("ApplySavedWindowLayout", async parameter =>
        {
            if (parameter is string name)
                await ApplySavedWindowLayoutAsync(name);
        }, parameter => parameter is string);
        try
        {
            menuBar.SetSavedWindowLayouts(namedLayouts.Read());
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine(language.Format("LayoutReadError", error.Message));
        }

        DocumentDock? GetTargetDocumentDock()
        {
            if (documents != null && factory.FindRoot(documents) == layout)
                return documents;
            documents = factory.FindPrimaryDocumentDock(layout);
            return documents;
        }

        Document? GetActiveDocument()
        {
            var currentDock = GetTargetDocumentDock();
            if (currentDock?.ActiveDockable is Document current)
                return current;
            foreach (var group in factory.GetDocumentGroups(layout))
            {
                if (group.ActiveDockable is Document fallback)
                {
                    documents = group;
                    return fallback;
                }
            }
            return null;
        }

        void InsertNewDocument(Document tab)
        {
            var targetDock = GetTargetDocumentDock();
            if (targetDock == null)
                return;
            var existingCount = targetDock.VisibleDockables?.Count ?? 0;
            var insertIndex = factory.GetDocumentInsertionIndex(targetDock, isPinned: GetIsDocumentPinned(tab));
            if (insertIndex >= existingCount)
                factory.AddDockable(targetDock, tab);
            else
                factory.InsertDockable(targetDock, tab, insertIndex);
            documents = targetDock;
            factory.SetActiveDockable(tab);
            factory.SetFocusedDockable(targetDock, tab);
            SyncTrackedDocumentDocks();
            UpdateTitle();
            Commands.Refresh();
        }

        void SyncTrackedDocumentDocks()
        {
            var groups = factory.GetDocumentGroups(layout);
            foreach (var old in trackedDocumentDocks.Where(dock => !groups.Contains(dock)).ToArray())
            {
                old.PropertyChanged -= DocumentSelectionChanged;
                trackedDocumentDocks.Remove(old);
            }
            foreach (var group in groups)
            {
                if (trackedDocumentDocks.Add(group))
                    group.PropertyChanged += DocumentSelectionChanged;
            }
            if (documents == null || !groups.Contains(documents))
            {
                documents = (activeDocument as Document)?.Owner as DocumentDock is { } ownerGroup && groups.Contains(ownerGroup)
                    ? ownerGroup
                    : groups.FirstOrDefault(g => g.ActiveDockable is Document)
                        ?? factory.FindPrimaryDocumentDock(layout);
            }
        }

        void ActivateMovedTab(Document target)
        {
            SyncTrackedDocumentDocks();
            if (target.Owner is DocumentDock targetGroup && factory.FindRoot(targetGroup) == layout)
                documents = targetGroup;
            factory.SetActiveDockable(target);
            if (target.Owner is IDock owner)
                factory.SetFocusedDockable(owner, target);
            UpdateTitle();
            Commands.Refresh();
            if (target.Content is QueryDocumentView { ActiveEditor: var editor })
                Dispatcher.UIThread.Post(() => editor.TextArea.Focus());
            else if (target.Content is AvaloniaEdit.TextEditor plainEditor)
                Dispatcher.UIThread.Post(() => plainEditor.TextArea.Focus());
            else if (target.GetValue(TableDesignerDocument.StateProperty)?.View is { } designerView)
                Dispatcher.UIThread.Post(() => designerView.FocusFirstCell());
        }

        Document? ResolveTabGroupTarget(object? parameter) =>
            parameter as Document ?? GetActiveDocument();

        if (documents != null)
        {
            Commands.Global.Register("Options", OpenOptions);
            // P2-007 §4: Tools ▸ Code Snippets Manager... (Ctrl+K, Ctrl+B).
            Commands.Global.Register("SnippetsManager", () => _ = OpenSnippetsManagerAsync());
            menuBar.OpenSetting = label =>
            {
                OpenOptions();
                var options = factory.GetOpenDocuments(layout).FirstOrDefault(doc => doc.Id == "options");
                (options?.Content as OptionsDocumentView)?.SearchForSetting(label);
            };

            Commands.Global.Register("ObjectExplorerDetails", OpenObjectExplorerDetails);
            Commands.Global.Register("NewQuery", async () => await OpenNewQueryAsync());
            Commands.Global.Register(
                ObjectExplorerContextMenuBuilder.NewQueryCommandName,
                () => _ = OpenNewQueryFromExplorerAsync(),
                () => Explorer.SelectedServer != null);
            Commands.Global.Register(ObjectExplorerContextMenuBuilder.NewConstraintCommandName,
                async () => await OpenExistingTableDesignerAsync(document => document.OpenDefinitionsAsync(openIndexes: false, addNewCheck: true)),
                CanOpenExistingTableDesigner);
            Commands.Global.Register(
                ObjectExplorerContextMenuBuilder.NewTableCommandName,
                OpenNewTableDesignerFromExplorer,
                CanOpenNewTableDesignerFromExplorer);
            Commands.Global.Register(
                ObjectExplorerContextMenuBuilder.DesignTableCommandName,
                async () => await OpenExistingTableDesignerAsync(),
                CanOpenExistingTableDesigner);
            Commands.Global.Register(ObjectExplorerContextMenuBuilder.NewForeignKeyCommandName,
                async () => await OpenExistingTableDesignerAsync(document => document.OpenRelationshipsAsync(addNew: true)),
                CanOpenExistingTableDesigner);
            Commands.Global.Register("ViewErrorLog", () => _ = ViewSelectedErrorLogAsync(), CanViewSelectedErrorLog);
            // P2-014: XEvent Profiler Launch / Start / Stop Session and the live viewer tabs.
            _ = new XEventProfilerCommands(this, language, Explorer, Commands, factory, () => layout,
                () => GetTargetDocumentDock() != null, InsertNewDocument, ActivateDocumentWindow);
            Commands.Global.RegisterParameterized(ObjectExplorerContextMenuBuilder.OpenStandardReportCommandName,
                parameter => _ = OpenStandardReportAsync(parameter as string),
                parameter => FindStandardReportTarget(parameter as string) != null);
            // P2-015 §4, §6: Query Store ▸ <report> ▸ Open opens the report document for the database.
            Commands.Global.Register(QueryStore.OpenReportCommandName, () => _ = OpenQueryStoreReportAsync(),
                () => GetTargetDocumentDock() != null &&
                    Explorer.SelectedNode is { ServerRoot.Connection: IServerSession } node && QueryStore.CanOpen(node));
            Commands.Global.Register("ActivityMonitor", () => _ = OpenActivityMonitorAsync(), () => GetTargetDocumentDock() != null);
            // P2-013 §4, §6: Job Activity Monitor ▸ View Job Activity opens the monitor tab for the server.
            Commands.Global.Register(ObjectExplorerContextMenuBuilder.ViewJobActivityCommandName, () => OpenJobActivityMonitor(),
                () => GetTargetDocumentDock() != null &&
                    Explorer.SelectedNode is { FolderKind: ObjectExplorerFolderKind.JobActivityMonitor, ServerRoot.Connection: not null });
            // P2-013 §4, §6: View History on a job or the Jobs folder opens the Log File Viewer.
            Commands.Global.Register(ObjectExplorerContextMenuBuilder.AgentJobHistoryCommandName, () => _ = OpenJobHistoryAsync(),
                () => GetTargetDocumentDock() != null && JobHistoryTarget() is not null);
            // P2-013 §4, §6: View Agent Log on an Agent error log entry opens the Log File Viewer.
            Commands.Global.Register(ObjectExplorerContextMenuBuilder.ViewAgentLogCommandName, () => _ = OpenAgentErrorLogAsync(),
                () => GetTargetDocumentDock() != null &&
                    Explorer.SelectedNode is { ServerRoot.Connection: not null } node &&
                    AgentProperties.IsAgentErrorLog(node));
            Commands.Global.Register("DisconnectAllQueries", async () => await DisconnectAllQueriesAsync(),
                HasDisconnectableQueryEditor);
            // SH-003 control 7: always asks for the connection; Cancel opens no editor †.
            Commands.Global.Register("DatabaseEngineQuery", async () =>
            {
                if (await ConnectQuery() is { } connected)
                    OpenQuery(connected);
            });
            Commands.Global.RegisterParameterized("OpenRecentFile", async value =>
            {
                if (value is string path)
                    await OpenRecentFileAsync(path);
            }, value => value is string);
            Commands.Global.Register("OpenFile", async () => await OpenFilesFromPickerAsync(OpenConnectionMode.Auto));
            Commands.Global.Register("OpenFileNewConnection", async () => await OpenFilesFromPickerAsync(OpenConnectionMode.NewConnection));
            Commands.Global.Register("OpenFileDisconnected", async () => await OpenFilesFromPickerAsync(OpenConnectionMode.Disconnected));
            Commands.Global.Register("SaveAll", async () => await SaveAllAsync(),
                () => factory.GetOpenDocuments(layout).Count > 0);
            Commands.Global.Register("NewFile", async () => await OpenNewFileDialogAsync());
            Commands.Global.Register("PresenterSettings", async () => await UpdatePresenterSettingsAsync(restoreDefaults: false));
            Commands.Global.Register("ResetPresenterFonts", async () => await UpdatePresenterSettingsAsync(restoreDefaults: true));
            Commands.Global.Register("CloseDocument", () =>
            {
                if (GetActiveDocument() is { } current)
                    factory.CloseDockable(current);
            }, () => GetActiveDocument() != null);
            Commands.Global.Register("NextDocument", () => CycleActiveDocument(1),
                () => factory.GetOpenDocuments(layout).Count > 1);
            Commands.Global.Register("PreviousDocument", () => CycleActiveDocument(-1),
                () => factory.GetOpenDocuments(layout).Count > 1);
            Commands.Global.Register("DocumentNavigatorForward", () => StepDocumentNavigator(1),
                () => factory.GetOpenDocuments(layout).Count > 0);
            Commands.Global.Register("DocumentNavigatorBackward", () => StepDocumentNavigator(-1),
                () => factory.GetOpenDocuments(layout).Count > 0);
            Commands.Global.Register("OpenDocumentsList", OpenActiveFilesDropDown,
                () => factory.GetOpenDocuments(layout).Count > 0 || (GetTargetDocumentDock()?.VisibleDockables?.Count ?? 0) > 0);
            Commands.Global.RegisterParameterized("NewHorizontalTabGroup",
                parameter =>
                {
                    if (ResolveTabGroupTarget(parameter) is { } target && factory.NewHorizontalTabGroup(target))
                        ActivateMovedTab(target);
                },
                parameter => ResolveTabGroupTarget(parameter) is { } target &&
                    factory.GetTabGroupCapabilities(target).CanNewHorizontalTabGroup);
            Commands.Global.RegisterParameterized("NewVerticalTabGroup",
                parameter =>
                {
                    if (ResolveTabGroupTarget(parameter) is { } target && factory.NewVerticalTabGroup(target))
                        ActivateMovedTab(target);
                },
                parameter => ResolveTabGroupTarget(parameter) is { } target &&
                    factory.GetTabGroupCapabilities(target).CanNewVerticalTabGroup);
            Commands.Global.RegisterParameterized("MoveToNextTabGroup",
                parameter =>
                {
                    if (ResolveTabGroupTarget(parameter) is { } target && factory.MoveToNextTabGroup(target))
                        ActivateMovedTab(target);
                },
                parameter => ResolveTabGroupTarget(parameter) is { } target &&
                    factory.GetTabGroupCapabilities(target).CanMoveToNextTabGroup);
            Commands.Global.RegisterParameterized("MoveToPreviousTabGroup",
                parameter =>
                {
                    if (ResolveTabGroupTarget(parameter) is { } target && factory.MoveToPreviousTabGroup(target))
                        ActivateMovedTab(target);
                },
                parameter => ResolveTabGroupTarget(parameter) is { } target &&
                    factory.GetTabGroupCapabilities(target).CanMoveToPreviousTabGroup);
            Commands.Global.RegisterParameterized("RenameTab",
                parameter =>
                {
                    if (ResolveTabGroupTarget(parameter) is { } target)
                        _ = RenameDocumentTabAsync(target);
                },
                parameter => ResolveTabGroupTarget(parameter) is { } target &&
                    target.GetValue(QueryDocument.StateProperty) is { CanRename: true });
            Commands.Global.RegisterParameterized("PinTab",
                parameter =>
                {
                    if (ResolveTabGroupTarget(parameter) is { } target && factory.TogglePinDocument(target))
                    {
                        menuBar.SyncWindowDocuments();
                        Commands.Refresh();
                    }
                },
                parameter => ResolveTabGroupTarget(parameter) is { } target && factory.CanPinDocument(target));
            Commands.Global.Register("CloseAllTabs",
                () => _ = factory.CloseDocumentsAsync(factory.GetOpenDocuments(layout)),
                () => factory.GetOpenDocuments(layout).Count > 0);
            Commands.Global.Register("RestoreClosedTab", () => _ = RestoreClosedTabAsync(),
                () => closedTabs.Count > 0 && !restoringClosedTab);
            Commands.Global.RegisterParameterized("CloseAllButPinned",
                parameter =>
                {
                    if (ResolveTabGroupTarget(parameter)?.Owner is not DocumentDock targetDock ||
                        targetDock.VisibleDockables is not { } visible)
                        return;
                    var indices = DocumentTabPolicy.GetCloseAllButPinnedIndices(ShellDockFactory.GetPinnedStates(visible));
                    var toClose = indices
                        .Where(i => i < visible.Count)
                        .Select(i => visible[i])
                        .OfType<Document>()
                        .ToArray();
                    _ = factory.CloseDocumentsAsync(toClose);
                },
                parameter =>
                {
                    if (ResolveTabGroupTarget(parameter)?.Owner is not DocumentDock targetDock ||
                        targetDock.VisibleDockables is not { } visible)
                        return false;
                    var states = ShellDockFactory.GetPinnedStates(visible);
                    return DocumentTabPolicy.HasAnyPinned(states) &&
                        DocumentTabPolicy.GetCloseAllButPinnedIndices(states).Length > 0;
                });
            Commands.Global.RegisterParameterized("CopyFullPath",
                parameter =>
                {
                    if (ResolveTabGroupTarget(parameter) is { } target)
                        _ = CopyDocumentFullPathAsync(target);
                },
                parameter => ResolveTabGroupTarget(parameter) is { } target &&
                    DocumentTabPolicy.HasFilePath(GetDocumentFilePath(target)));
            Commands.Global.RegisterParameterized("OpenContainingFolder",
                parameter =>
                {
                    if (ResolveTabGroupTarget(parameter) is { } target)
                        _ = OpenDocumentContainingFolderAsync(target);
                },
                parameter => ResolveTabGroupTarget(parameter) is { } target &&
                    DocumentTabPolicy.HasFilePath(GetDocumentFilePath(target)));
            factory.ResolveDocumentFilePath = GetDocumentFilePath;
            factory.ResolveDocumentFileName = GetDocumentFileName;
            factory.CanSaveDocument = CanSaveDocument;
            factory.SaveDocumentAsync = SaveDocumentItemAsync;
            Commands.Global.RegisterParameterized("ActivateWindowDocument",
                parameter =>
                {
                    if (parameter is Document target)
                        ActivateDocumentWindow(target);
                },
                parameter => parameter is Document);
            Commands.Global.Register("Windows", () => _ = OpenWindowsDialogAsync());
            menuBar.OpenWindowDocuments = BuildWindowMenuDocuments;
            menuBar.IsActiveDocumentPinned = () => GetActiveDocument() is { } doc && ShellDockFactory.IsDocumentPinned(doc);

            Commands.Global.Register("NextErrorListEntry", NavigateToNextDiagnostic, () => errorEntries.Count != 0);
            factory.DiagnosticNavigateRequested += NavigateToDiagnostic;

            // QE-002 §7 Bookmarks (Q-24)
            factory.BookmarkNavigateRequested += entry => _ = NavigateToBookmarkAsync(entry);
            factory.BookmarkSelectionChanged += (_, _) => Commands.Refresh();
            Bookmarks.Changed += (_, _) => Commands.Refresh();

            Commands.Global.Register("ToggleBookmark", ToggleActiveBookmark,
                () => GetActiveEditorInfo() != null);
            Commands.Global.Register("EnableBookmark", ToggleActiveBookmarkEnabled,
                () => GetActiveEditorInfo() is { } info && Bookmarks.FindBookmarkAt(info.Key, info.Line) != null);
            Commands.Global.Register("EnableAllBookmarks", () => Bookmarks.ToggleAllEnabled(),
                () => Bookmarks.HasBookmarks);
            Commands.Global.Register("NextBookmark", () => _ = NavigateAdjacentBookmarkAsync(forward: true, documentOnly: false, folderOnly: false),
                () => Bookmarks.HasEnabledBookmarks);
            Commands.Global.Register("PreviousBookmark", () => _ = NavigateAdjacentBookmarkAsync(forward: false, documentOnly: false, folderOnly: false),
                () => Bookmarks.HasEnabledBookmarks);
            Commands.Global.Register("NextBookmarkInFolder", () => _ = NavigateAdjacentBookmarkAsync(forward: true, documentOnly: false, folderOnly: true),
                () => factory.BookmarksView?.ActiveFolderId is { } fid && Bookmarks.HasEnabledBookmarksInFolder(fid));
            Commands.Global.Register("PreviousBookmarkInFolder", () => _ = NavigateAdjacentBookmarkAsync(forward: false, documentOnly: false, folderOnly: true),
                () => factory.BookmarksView?.ActiveFolderId is { } fid && Bookmarks.HasEnabledBookmarksInFolder(fid));
            Commands.Global.Register("NextDocumentBookmark", () => _ = NavigateAdjacentBookmarkAsync(forward: true, documentOnly: true, folderOnly: false),
                () => GetActiveEditorInfo() is { } info && Bookmarks.HasEnabledDocumentBookmarks(info.Key));
            Commands.Global.Register("PreviousDocumentBookmark", () => _ = NavigateAdjacentBookmarkAsync(forward: false, documentOnly: true, folderOnly: false),
                () => GetActiveEditorInfo() is { } info && Bookmarks.HasEnabledDocumentBookmarks(info.Key));
            Commands.Global.Register("ClearBookmarks", async () => await ClearActiveDocumentBookmarksAsync(),
                () => GetActiveEditorInfo() is { } info && Bookmarks.HasDocumentBookmarks(info.Key));
            Commands.Global.Register("ClearDocumentBookmarks", async () => await ClearActiveDocumentBookmarksAsync(),
                () => GetActiveEditorInfo() is { } info && Bookmarks.HasDocumentBookmarks(info.Key));

            // QE-002 §7 Navigation & SH-003 §5 Navigate Backward/Forward (Q-26)
            NavigationHistory.Changed += (_, _) => Commands.Refresh();
            toolbar.BackwardNavigationEntries = () =>
                NavigationHistory.GetBackwardEntries(canNavigate: IsNavigationLocationReachable);
            Commands.Global.RegisterParameterized("NavigateBackward",
                steps => _ = NavigateHistoryAsync(forward: false, steps),
                _ => NavigationHistory.HasReachableBackward(IsNavigationLocationReachable));
            Commands.Global.RegisterParameterized("NavigateForward",
                steps => _ = NavigateHistoryAsync(forward: true, steps),
                _ => NavigationHistory.HasReachableForward(IsNavigationLocationReachable));
            Commands.Global.Register("SelectToLastNavigation",
                SelectToLastNavigationLocation,
                CanSelectToLastNavigation);

            (Document Doc, SqlEditor Editor, string Key, string FileName, string? FilePath, int Line)? GetActiveEditorInfo()
            {
                if (GetActiveDocument() is not Document doc)
                    return null;
                var editor = doc.Content switch
                {
                    QueryDocumentView view => view.ActiveEditor,
                    SqlEditor textEditor => textEditor,
                    _ => null
                };
                if (editor == null)
                    return null;
                var key = GetBookmarkDocumentKey(doc);
                if (string.IsNullOrEmpty(key))
                    return null;
                var queryState = doc.GetValue(QueryDocument.StateProperty);
                var textState = doc.GetValue(PlainTextDocument.StateProperty);
                var fileName = queryState?.FileName ?? textState?.FileName ?? doc.Title ?? key;
                var filePath = queryState?.FilePath ?? textState?.FilePath;
                var line = Math.Max(1, editor.TextArea.Caret.Line);
                return (doc, editor, key, fileName, filePath, line);
            }

            void ToggleActiveBookmark()
            {
                if (GetActiveEditorInfo() is not { } info)
                    return;
                Bookmarks.Toggle(info.Key, info.FileName, info.FilePath, info.Line,
                    n => language.Format("BookmarkDefaultName", n));
            }

            void ToggleActiveBookmarkEnabled()
            {
                if (GetActiveEditorInfo() is not { } info)
                    return;
                Bookmarks.ToggleEnabledAt(info.Key, info.Line);
            }

            async Task ClearActiveDocumentBookmarksAsync()
            {
                if (GetActiveEditorInfo() is not { } info || !Bookmarks.HasDocumentBookmarks(info.Key))
                    return;
                var confirmed = ConfirmClearBookmarks != null
                    ? await ConfirmClearBookmarks()
                    : await new ConfirmClearBookmarksDialog(language).ShowDialog<bool>(this);
                if (confirmed)
                    Bookmarks.ClearDocument(info.Key);
            }

            async Task NavigateAdjacentBookmarkAsync(bool forward, bool documentOnly, bool folderOnly)
            {
                var activeInfo = GetActiveEditorInfo();
                var openOrder = factory.GetOpenDocuments(layout)
                    .Select(GetBookmarkDocumentKey)
                    .Where(k => !string.IsNullOrEmpty(k))
                    .Cast<string>()
                    .ToArray();
                Guid? folderId = folderOnly ? factory.BookmarksView?.ActiveFolderId : null;
                if (folderOnly && folderId == null)
                    return;

                var openKeys = new HashSet<string>(openOrder, StringComparer.Ordinal);
                var target = forward
                    ? Bookmarks.FindNext(activeInfo?.Key, activeInfo?.Line ?? 0, openOrder, folderId, documentOnly, canNavigate: IsBookmarkReachable)
                    : Bookmarks.FindPrevious(activeInfo?.Key, activeInfo?.Line ?? 0, openOrder, folderId, documentOnly, canNavigate: IsBookmarkReachable);
                if (target != null)
                    await NavigateToBookmarkAsync(target);

                bool IsBookmarkReachable(BookmarkEntry entry) =>
                    openKeys.Contains(entry.DocumentKey) ||
                    (!string.IsNullOrWhiteSpace(entry.FilePath) && File.Exists(entry.FilePath));
            }

            async Task NavigateToBookmarkAsync(BookmarkEntry entry)
            {
                var targetDoc = FindDocumentByBookmarkKey(entry.DocumentKey);
                if (targetDoc == null && !string.IsNullOrWhiteSpace(entry.FilePath) && File.Exists(entry.FilePath))
                {
                    var storageFile = await StorageProvider.TryGetFileFromPathAsync(entry.FilePath);
                    if (storageFile != null)
                    {
                        await OpenStorageFilesAsync([storageFile], OpenConnectionMode.Disconnected);
                        targetDoc = FindDocumentByBookmarkKey(entry.DocumentKey)
                            ?? FindDocumentByBookmarkKey(CanonicalFilePath.Resolve(entry.FilePath));
                    }
                }
                if (targetDoc == null)
                    return;

                factory.SetActiveDockable(targetDoc);
                var editor = targetDoc.Content switch
                {
                    QueryDocumentView view => view.ActiveEditor,
                    SqlEditor textEditor => textEditor,
                    _ => null
                };
                editor?.GoToLine(entry.LineNumber);
                factory.BookmarksView?.SelectBookmark(entry.Id);
            }

            Document? FindDocumentByBookmarkKey(string key) =>
                factory.GetOpenDocuments(layout)
                    .FirstOrDefault(doc => string.Equals(GetBookmarkDocumentKey(doc), key, StringComparison.Ordinal));

            bool IsNavigationLocationReachable(NavigationLocation location) =>
                FindDocumentByBookmarkKey(location.DocumentKey) != null ||
                (!string.IsNullOrWhiteSpace(location.FilePath) && File.Exists(location.FilePath));

            async Task NavigateHistoryAsync(bool forward, object? stepsParameter)
            {
                var steps = stepsParameter is int requested and > 0 ? requested : 1;
                var liveLocation = GetActiveDocument() is Document currentDoc &&
                    GetDocumentEditor(currentDoc) is { } currentEditor
                    ? BuildNavigationLocation(currentDoc, currentEditor)
                    : null;

                var destination = forward
                    ? NavigationHistory.NavigateForward(steps, liveLocation, IsNavigationLocationReachable)
                    : NavigationHistory.NavigateBackward(steps, liveLocation, IsNavigationLocationReachable);
                if (destination == null)
                    return;

                EndActiveIncrementalSearch();
                isNavigatingHistory = true;
                try
                {
                    var targetDoc = FindDocumentByBookmarkKey(destination.DocumentKey);
                    if (targetDoc == null && !string.IsNullOrWhiteSpace(destination.FilePath) && File.Exists(destination.FilePath))
                    {
                        var storageFile = await StorageProvider.TryGetFileFromPathAsync(destination.FilePath);
                        if (storageFile != null)
                        {
                            await OpenStorageFilesAsync([storageFile], OpenConnectionMode.Disconnected);
                            targetDoc = FindDocumentByBookmarkKey(destination.DocumentKey)
                                ?? FindDocumentByBookmarkKey(CanonicalFilePath.Resolve(destination.FilePath));
                        }
                    }

                    if (targetDoc == null)
                        return;

                    factory.SetActiveDockable(targetDoc);
                    GetDocumentEditor(targetDoc)?.GoToLocation(destination.Line, destination.Column);
                }
                finally
                {
                    isNavigatingHistory = false;
                    Commands.Refresh();
                }
            }

            bool CanSelectToLastNavigation() =>
                GetActiveEditorInfo() is { } info &&
                NavigationHistory.Previous is { } previous &&
                string.Equals(previous.DocumentKey, info.Key, StringComparison.Ordinal);

            void SelectToLastNavigationLocation()
            {
                if (GetActiveEditorInfo() is not { } info ||
                    NavigationHistory.Previous is not { } previous ||
                    !string.Equals(previous.DocumentKey, info.Key, StringComparison.Ordinal) ||
                    info.Editor.Document is not { LineCount: > 0 } document)
                    return;

                var targetLine = Math.Clamp(previous.Line, 1, document.LineCount);
                var docLine = document.GetLineByNumber(targetLine);
                var targetColumn = Math.Clamp(previous.Column, 1, docLine.Length + 1);
                var targetOffset = docLine.Offset + targetColumn - 1;
                var anchor = info.Editor.CaretOffset;
                isNavigatingHistory = true;
                try
                {
                    info.Editor.TextArea.Selection = AvaloniaEdit.Editing.Selection.Create(info.Editor.TextArea, anchor, targetOffset);
                    info.Editor.CaretOffset = targetOffset;
                    info.Editor.TextArea.Caret.BringCaretToView();
                }
                finally
                {
                    isNavigatingHistory = false;
                }
            }
            menuBar.ActiveDestination = () =>
                GetActiveDocument()?.GetValue(QueryDocument.StateProperty)?.Destination;
            menuBar.ActiveFormatState = command =>
                GetActiveDocument() is Document formatDoc
                && (formatDoc.GetValue(QueryDocument.StateProperty)?.IsFormatChecked(command)
                    ?? formatDoc.GetValue(PlainTextDocument.StateProperty)?.IsFormatChecked(command)
                    ?? false);
            menuBar.ActivePrimaryKeyRemoves = () =>
                GetActiveDocument()?.GetValue(TableDesignerDocument.StateProperty)?.Model
                .ActiveRowIsPrimaryKey == true;
            Commands["PrimaryKey"].CanExecuteChanged += (_, _) =>
                designerBar.SetPrimaryKeyState(menuBar.ActivePrimaryKeyRemoves());
            menuBar.ActiveToggleState = command =>
            {
                if (GetActiveDocument() is not Document activeDoc)
                    return false;
                if (activeDoc.GetValue(QueryDocument.StateProperty) is { } queryDoc)
                    return queryDoc.IsToggled(command);
                if (command == "WordWrap" && activeDoc.GetValue(SettingsJsonEditor.StateProperty) is { } jsonEditor)
                    return jsonEditor.WordWrap;
                return false;
            };
            DragDrop.SetAllowDrop(this, true);
            AddHandler(DragDrop.DropEvent, async (_, args) =>
            {
                var dropped = args.DataTransfer.TryGetFiles()?.OfType<IStorageFile>().ToArray();
                if (dropped is { Length: > 0 })
                {
                    args.Handled = true;
                    await OpenStorageFilesAsync(dropped, OpenConnectionMode.Auto);
                }
            });
            host.AddHandler(PointerPressedEvent, (_, args) =>
            {
                if (args.GetCurrentPoint(host).Properties.PointerUpdateKind == PointerUpdateKind.MiddleButtonPressed &&
                    args.Source is Control source &&
                    source.FindAncestorOfType<DocumentTabStripItem>(includeSelf: true)?.DataContext is Document tab)
                {
                    args.Handled = true;
                    factory.CloseDockable(tab);
                }
            }, RoutingStrategies.Tunnel);
        }

        void RefreshErrorList()
        {
            errorEntries = factory.GetOpenDocuments(layout)
                .Select(document => document.GetValue(QueryDocument.StateProperty))
                .OfType<QueryDocument>()
                .SelectMany(query => query.Diagnostics.Select(diagnostic => new ErrorListEntry(query, diagnostic)))
                .ToArray();
            factory.ErrorListView?.SetEntries(errorEntries);
            Commands.Refresh();
        }

        void NavigateToDiagnostic(ErrorListEntry entry)
        {
            var target = factory.GetOpenDocuments(layout)
                .FirstOrDefault(document => ReferenceEquals(document.GetValue(QueryDocument.StateProperty), entry.Query));
            if (target is null || !entry.Query.Diagnostics.Contains(entry.Diagnostic))
                return;
            factory.ActivateWindow(target);
            ActivateDocumentWindow(target);
            entry.Query.GoToDiagnostic(entry.Diagnostic);
        }

        void NavigateToNextDiagnostic()
        {
            if (errorEntries.Count == 0)
                return;

            var query = GetActiveDocument()?.GetValue(QueryDocument.StateProperty);
            var next = query is null ? null : errorEntries.FirstOrDefault(entry => entry.Query == query &&
                entry.Diagnostic.Offset > query.DiagnosticCaretOffset);
            if (next is null)
            {
                var afterCurrent = errorEntries.SkipWhile(entry => entry.Query != query)
                    .SkipWhile(entry => entry.Query == query);
                next = afterCurrent.FirstOrDefault() ?? errorEntries[0];
            }
            NavigateToDiagnostic(next);
        }

        QueryDocument OpenQuery(IQuerySession? session, IStorageFile? file = null, DecodedTextFile? decoded = null,
            string? initialText = null, LineEndingStyle? normalizeLineEndings = null, int? restoredNumber = null,
            string? restoredName = null)
        {
            var number = file == null ? restoredNumber ?? ++queryNumber : 0;
            var view = new QueryDocumentView(language, optionsSettings);
            var editor = view.Editor;
            view.ResultsPane.LinkActivated += (_, request) => OpenValueViewer(request);
            var query = new Document
            {
                Id = file == null
                    ? FormattableString.Invariant($"query-{number}")
                    : FormattableString.Invariant($"query-file-{++openedFileNumber}"),
                Content = view
            };
            var fallbackBookmarkKey = $"doc:{Guid.NewGuid():N}";
            query.SetValue(BookmarkDocumentKeyProperty, fallbackBookmarkKey);
            var commands = new CommandScope();
            query.SetValue(CommandScopeProperty, commands);
            var queryDoc = new QueryDocument(this, language, query, view, session, optionsSettings, KeyMap)
            {
                PickFile = options => (PickSaveFile ?? StorageProvider.SaveFilePickerAsync)(options),
                GetInitialFolder = GetInitialFolderAsync,
                FileSaved = path =>
                {
                    RememberFileDirectory(path);
                    UpdateRecentFiles(path);
                    if (!string.IsNullOrWhiteSpace(path))
                    {
                        var previousKey = query.GetValue(BookmarkDocumentKeyProperty) ?? fallbackBookmarkKey;
                        var canonical = CanonicalFilePath.Resolve(path);
                        query.SetValue(BookmarkDocumentKeyProperty, canonical);
                        Bookmarks.UpdateDocumentIdentity(previousKey, canonical, Path.GetFileName(path), path);
                        NavigationHistory.UpdateDocumentIdentity(previousKey, canonical, Path.GetFileName(path), path);
                    }
                }
            };
            foreach (var planView in new[] { view.ResultsPane.ExecutionPlan, view.ResultsPane.LiveStatistics })
            {
                planView.SaveAsRequested += (_, _) =>
                {
                    if (planView.Plan is { } plan)
                        _ = SaveExecutionPlanAsAsync(plan, queryDoc.FileName ?? query.Title ?? "ExecutionPlan");
                };
                planView.ShowXmlRequested += (_, _) =>
                {
                    if (planView.Plan is { } plan)
                        OpenExecutionPlanXml(plan, queryDoc.FileName ?? query.Title ?? "ExecutionPlan");
                };
                planView.CompareRequested += (_, _) =>
                {
                    if (planView.Plan is { } plan)
                        _ = CompareShowplanAsync(plan, queryDoc.FileName ?? query.Title ?? "ExecutionPlan");
                };
            }
            queryDoc.Initialize(number, commands, Commands, ConnectQuery);
            query.PropertyChanged += (_, args) =>
            {
                if (args.Property == Document.IsModifiedProperty && !query.IsModified)
                    recovery.Forget(queryDoc.RecoveryId);
            };
            queryDoc.DiagnosticsChanged += (_, _) => RefreshErrorList();
            view.MarginBar.ErrorListRequested += (_, _) => Commands["ErrorList"].Execute(null);
            commands.Register("OpenServerInExplorer", () => _ = OpenServerInExplorerAsync(queryDoc),
                () => queryDoc.Session != null && !queryDoc.IsClosed);
            commands.Register("FocusAvailableDatabases", databaseSelector.FocusInput,
                () => queryDoc.CanSelectDatabase && databaseSelector.IsEffectivelyVisible);
            if (file != null && decoded != null)
            {
                queryDoc.LoadFile(file, decoded, normalizeLineEndings);
                if (query.GetValue(CanonicalPathProperty) is { Length: > 0 } loadedCanonical)
                    query.SetValue(BookmarkDocumentKeyProperty, loadedCanonical);
            }
            else if (initialText != null)
            {
                queryDoc.LoadScript(initialText);
            }
            if (restoredName != null)
                queryDoc.TrySetCustomName(restoredName);
            WireQueryEditor(query, editor);
            view.SecondaryEditorCreated += (_, secondary) => WireQueryEditor(query, secondary);
            editor.Loaded += FocusEditor;

            void WireQueryEditor(Document targetTab, SqlEditor targetEditor)
            {
                targetEditor.AttachBookmarks(Bookmarks, () => GetBookmarkDocumentKey(targetTab));
                targetEditor.IncrementalSearch.Attach(Status, SearchState);
                targetEditor.QuickFind.Attach(Status, SearchState);
                targetEditor.ShellStatus = Status;
                targetEditor.IncrementalSearch.Ended += (_, _) => RecordEditorLocation(targetTab, targetEditor);
                targetEditor.TextArea.Caret.PositionChanged += (_, _) =>
                {
                    if (Bookmarks.HasDocumentBookmarks(GetBookmarkDocumentKey(targetTab)))
                        Commands.Refresh();
                    RecordEditorLocation(targetTab, targetEditor);
                };
                targetEditor.KeyDown += async (_, args) =>
                {
                    if (args.Key != Key.F1 || args.KeyModifiers != KeyModifiers.None
                        || targetEditor.SelectedText.Trim() is not { Length: > 0 and <= 128 } keyword
                        || keyword.Any(character => !char.IsAsciiLetterOrDigit(character) && character != '_'))
                        return;

                    args.Handled = true;
                    var search = Uri.EscapeDataString($"Transact-SQL {keyword}");
                    await Launcher.LaunchUriAsync(new Uri($"https://learn.microsoft.com/search/?terms={search}"));
                };
            }
            InsertNewDocument(query);

            void FocusEditor(object? sender, Avalonia.Interactivity.RoutedEventArgs args)
            {
                editor.Loaded -= FocusEditor;
                editor.TextArea.Focus();
            }

            return queryDoc;
        }

        // RS-001 §5 Hyperlink cell, P2-001 §7.7: open showplan XML as a graphical plan, or XML/JSON in a read-only viewer tab.
        void OpenValueViewer(CellLinkRequest request, int? restoredNumber = null)
        {
            if (request.Kind == CellLinkKind.ExecutionPlan && ExecutionPlan.TryParse(request.Value, out var cellPlan))
            {
                var planTitle = CellLink.Title(CellLinkKind.ExecutionPlan, request.ColumnName, ++executionPlanNumber);
                OpenExecutionPlanDocument(cellPlan!, title: planTitle);
                return;
            }
            var kind = request.Kind == CellLinkKind.ExecutionPlan ? CellLinkKind.Xml : request.Kind;
            var number = restoredNumber ?? ++viewerNumber;
            var tab = new Document
            {
                Id = FormattableString.Invariant($"value-{number}"),
                Title = CellLink.Title(kind, request.ColumnName, number)
            };
            var viewer = new ValueViewer(this, language, tab, kind, request.Value)
            {
                PickFile = options => (PickSaveFile ?? StorageProvider.SaveFilePickerAsync)(options)
            };
            tab.Content = viewer;
            tab.SetValue(CaptureTabReopenProperty, () => () => ReopenSynchronousTab(() => OpenValueViewer(request, number)));
            var commands = new CommandScope();
            tab.SetValue(CommandScopeProperty, commands);
            viewer.RegisterCommands(commands, Commands.Refresh);
            InsertNewDocument(tab);
            viewer.Loaded += FocusViewer;

            void FocusViewer(object? sender, Avalonia.Interactivity.RoutedEventArgs args)
            {
                viewer.Loaded -= FocusViewer;
                viewer.TextArea.Focus();
            }
        }

        // P2-001 §7.5: save a plan from a results-pane Execution plan tab as .sqlplan.
        async Task SaveExecutionPlanAsAsync(ExecutionPlan plan, string suggestedStem)
        {
            await ExecutionPlanDocument.SavePlanAsAsync(
                this,
                language,
                plan,
                options => (PickSaveFile ?? StorageProvider.SaveFilePickerAsync)(options),
                suggestedStem,
                await GetInitialFolderAsync(),
                path =>
                {
                    RememberFileDirectory(path);
                    if (!string.IsNullOrWhiteSpace(path))
                        UpdateRecentFiles(path);
                });
        }

        // P2-001 §7.6: Show Execution Plan XML opens the plan XML in a read-only text tab.
        void OpenExecutionPlanXml(ExecutionPlan plan, string stem) =>
            OpenValueViewer(new CellLinkRequest(Path.GetFileNameWithoutExtension(stem), CellLinkKind.Xml, plan.ToXml()));

        // P2-001 §4, §7.5: standalone graphical execution plan document tab (no connection needed).
        ExecutionPlanDocument OpenExecutionPlanDocument(ExecutionPlan plan, IStorageFile? file = null,
            string? title = null, string? canonical = null, string? localPath = null)
        {
            var number = ++executionPlanNumber;
            var planView = new ExecutionPlanView(language);
            planView.ShowPlan(plan);
            var tab = new Document
            {
                Id = file != null
                    ? FormattableString.Invariant($"sqlplan-file-{++openedFileNumber}")
                    : FormattableString.Invariant($"sqlplan-{number}"),
                Title = title ?? file?.Name ?? language.Format("ExecutionPlanDocumentTitle", number),
                Content = planView
            };
            var planDoc = new ExecutionPlanDocument(this, language, tab, planView, plan, file, path =>
            {
                RememberFileDirectory(path);
                if (!string.IsNullOrWhiteSpace(path))
                    UpdateRecentFiles(path);
            })
            {
                PickSaveFile = options => (PickSaveFile ?? StorageProvider.SaveFilePickerAsync)(options),
                GetSuggestedFolder = GetInitialFolderAsync
            };
            tab.SetValue(ExecutionPlanDocument.StateProperty, planDoc);
            if (!string.IsNullOrWhiteSpace(canonical))
                tab.SetValue(CanonicalPathProperty, canonical);
            if (!string.IsNullOrWhiteSpace(localPath))
                tab.SetValue(DocumentTooltipProperty, localPath);

            planView.PropertiesRequested += (_, _) => Commands["PropertiesWindow"].Execute(null);
            planView.SaveAsRequested += (_, _) => _ = planDoc.SaveAsync(saveAs: true);
            planView.ShowXmlRequested += (_, _) =>
                OpenExecutionPlanXml(planDoc.Plan, planDoc.FileName ?? tab.Title ?? "ExecutionPlan");
            planView.CompareRequested += (_, _) =>
                _ = CompareShowplanAsync(planDoc.Plan, planDoc.FileName ?? tab.Title ?? "ExecutionPlan");

            var commands = new CommandScope();
            tab.SetValue(CommandScopeProperty, commands);
            planDoc.RegisterCommands(commands, Commands.Refresh);
            tab.SetValue(CaptureTabReopenProperty, () => file is { } opened
                ? () => OpenStorageFilesAsync([opened], OpenConnectionMode.Disconnected)
                : () => ReopenSynchronousTab(() => OpenExecutionPlanDocument(plan, title: tab.Title)));

            InsertNewDocument(tab);
            planView.Loaded += FocusPlanView;
            return planDoc;

            void FocusPlanView(object? sender, Avalonia.Interactivity.RoutedEventArgs args)
            {
                planView.Loaded -= FocusPlanView;
                planView.Focus();
            }
        }

        // P2-001 §7.8: Compare Showplan chooses a second .sqlplan file and opens both plans in a comparison tab.
        async Task CompareShowplanAsync(ExecutionPlan plan, string name)
        {
            var files = await PickOpenFiles(new FilePickerOpenOptions
            {
                Title = language["ExecutionPlanCompareOpenTitle"],
                AllowMultiple = false,
                SuggestedStartLocation = await GetOpenFolderAsync(),
                FileTypeFilter =
                [
                    new FilePickerFileType(language["ExecutionPlanFiles"]) { Patterns = ["*.sqlplan"] },
                    new FilePickerFileType(language["AllFiles"]) { Patterns = ["*"] }
                ]
            });
            if (files.Count == 0)
                return;
            var file = files[0];
            ExecutionPlan other;
            try
            {
                await using var stream = await file.OpenReadAsync();
                other = ExecutionPlan.Parse((await TextFileCodec.ReadAsync(stream, settings)).Text);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                await new ErrorDialog(language["ExecutionPlanCompareOpenTitle"], language["OpenFileFailed"],
                    [new OperationError(ex.Message)]).ShowDialog(this);
                return;
            }
            catch (FormatException ex)
            {
                await new ErrorDialog(language["ExecutionPlanCompareOpenTitle"],
                    language.Format("ExecutionPlanUnreadable", ex.Message),
                    [new OperationError(ex.Message)]).ShowDialog(this);
                return;
            }
            RememberFileDirectory(file.TryGetLocalPath());
            OpenPlanComparison(plan, Path.GetFileName(name), other, file.Name);
        }

        ExecutionPlanComparisonView OpenPlanComparison(ExecutionPlan top, string topName, ExecutionPlan bottom, string bottomName)
        {
            var view = new ExecutionPlanComparisonView(language, ExecutionPlanComparison.Compare(top, bottom), topName, bottomName);
            var tab = new Document
            {
                Id = FormattableString.Invariant($"sqlplan-compare-{++planComparisonNumber}"),
                Title = language.Format("ExecutionPlanCompareTitle", topName, bottomName),
                Content = view
            };
            tab.SetValue(ExecutionPlanComparisonDocument.StateProperty, new ExecutionPlanComparisonDocument(view));
            foreach (var side in new[] { view.Top, view.Bottom })
                side.PropertiesRequested += (_, _) => Commands["PropertiesWindow"].Execute(null);
            tab.SetValue(CaptureTabReopenProperty,
                () => () => ReopenSynchronousTab(() => OpenPlanComparison(top, topName, bottom, bottomName)));
            InsertNewDocument(tab);
            return view;
        }

        // DLG-010 §4, §7: Tools ▸ Options opens or activates a single Options document tab on the last category.
        void OpenOptions()
        {
            if (GetTargetDocumentDock() == null)
                return;

            if (factory.GetOpenDocuments(layout).FirstOrDefault(doc => doc.Id == "options") is { } existing)
            {
                ActivateDocumentWindow(existing);
                return;
            }

            if (GetActiveDocument() is Document current && current.Id != "options")
                previousDocument = current;

            var optionsView = new OptionsDocumentView(
                this,
                language,
                optionsSettings,
                KeyMap,
                Commands,
                lastOptionsCategoryId,
                OpenSettingsJson,
                () => _ = Launcher.LaunchUriAsync(new Uri(project + "/blob/main/docs/dialogs/DLG-010-options.md")),
                ReturnFromOptions);
            var tab = new Document
            {
                Id = "options",
                Content = optionsView
            };
            tab.SetValue(CaptureTabReopenProperty, () => () => ReopenSynchronousTab(OpenOptions));
            factory.BindTitle(tab, "OptionsTabTitle");
            InsertNewDocument(tab);
        }

        // OE-008 §4, §8: F7 opens or activates the single Object Explorer Details tab and focuses its list.
        void OpenObjectExplorerDetails()
        {
            if (GetTargetDocumentDock() == null)
                return;

            if (factory.GetOpenDocuments(layout).FirstOrDefault(doc => doc.Id == ObjectExplorerDetailsDocumentId) is { } existing)
            {
                ActivateDocumentWindow(existing);
                (existing.Content as ObjectExplorerDetailsView)?.FocusList();
                return;
            }

            var view = new ObjectExplorerDetailsView(language, Commands, new ObjectExplorerDetailsModel(Explorer, optionsSettings, key => language[key]), optionsSettings);
            view.ScriptRequested += ExecuteScriptAsMultipleAsync;
            view.DeleteRequested += nodes => OpenDeleteObjectDialog(nodes);
            var tab = new Document
            {
                Id = ObjectExplorerDetailsDocumentId,
                Content = view
            };
            tab.SetValue(CaptureTabReopenProperty, () => () => ReopenSynchronousTab(OpenObjectExplorerDetails));
            factory.BindTitle(tab, "ObjectExplorerDetailsTabTitle");
            InsertNewDocument(tab);
            view.FocusList();
        }

        void OpenSettingsJson() => OpenJsonSettingsDocument("settings-json", optionsSettings);

        void OpenJsonSettingsDocument(string id, SettingsStore documentSettings)
        {
            if (GetTargetDocumentDock() == null)
                return;

            if (factory.GetOpenDocuments(layout).FirstOrDefault(doc => doc.Id == id) is { } existing)
            {
                ActivateDocumentWindow(existing);
                if (existing.Content is SettingsJsonEditor existingEditor)
                    existingEditor.TextArea.Focus();
                return;
            }

            var tab = new Document
            {
                Id = id,
                Title = Path.GetFileName(documentSettings.FilePath)
            };
            tab.SetValue(CaptureTabReopenProperty, () => () => ReopenSynchronousTab(
                () => OpenJsonSettingsDocument(id, documentSettings)));
            var jsonEditor = new SettingsJsonEditor(this, language, tab, documentSettings);
            jsonEditor.PropertyChanged += (_, args) =>
            {
                if (args.Property == SettingsJsonEditor.WordWrapProperty)
                    menuBar.SyncQueryState();
            };
            tab.Content = jsonEditor;
            var docCommands = new CommandScope();
            tab.SetValue(CommandScopeProperty, docCommands);
            jsonEditor.RegisterCommands(docCommands, Commands.Refresh);
            InsertNewDocument(tab);
            jsonEditor.Loaded += FocusJsonEditor;

            void FocusJsonEditor(object? sender, RoutedEventArgs args)
            {
                jsonEditor.Loaded -= FocusJsonEditor;
                jsonEditor.TextArea.Focus();
            }
        }

        void ReturnFromOptions()
        {
            if (GetTargetDocumentDock() == null)
                return;
            if (previousDocument != null && factory.GetOpenDocuments(layout).Contains(previousDocument))
            {
                ActivateDocumentWindow(previousDocument);
            }
        }

        AddHandler(GotFocusEvent, (_, args) =>
        {
            if (args.Source is Control control && control is not MenuItem and not MenuBase
                && control.FindAncestorOfType<MenuItem>() == null
                && control.FindAncestorOfType<ContextMenu>() == null
                && control.FindAncestorOfType<ShellMenu>() == null
                && !FeatureSearch.IsSearchControl(control))
            {
                focusedControl = control;
                UpdateMenu();
            }
        }, handledEventsToo: true);
        void FactoryActiveOrFocusedChanged(object? sender, EventArgs args)
        {
            var dockable = args switch
            {
                ActiveDockableChangedEventArgs activeArgs => activeArgs.Dockable,
                FocusedDockableChangedEventArgs focusedArgs => focusedArgs.Dockable,
                _ => null
            };
            SyncTrackedDocumentDocks();
            if (dockable is Document doc && doc.Owner is DocumentDock ownerDock && factory.FindRoot(ownerDock) == layout)
            {
                documents = ownerDock;
                UpdateTitle();
                Commands.Refresh();
            }
            else if (dockable is DocumentDock group && factory.FindRoot(group) == layout)
            {
                documents = group;
                UpdateTitle();
                Commands.Refresh();
            }
        }

        void FactoryDocumentGroupsChanged()
        {
            SyncTrackedDocumentDocks();
            UpdateTitle();
            Commands.Refresh();
        }

        SyncTrackedDocumentDocks();
        factory.ActiveDockableChanged += FactoryActiveOrFocusedChanged;
        factory.FocusedDockableChanged += FactoryActiveOrFocusedChanged;
        factory.DocumentGroupsChanged += FactoryDocumentGroupsChanged;
        language.PropertyChanged += LanguageChanged;
        UpdateTitle();

        Closed += (_, _) =>
        {
            chordFallbackTimer.Stop();
            KeyEngine.StatusChanged -= KeyStatusChanged;
            language.PropertyChanged -= LanguageChanged;
            factory.ActiveDockableChanged -= FactoryActiveOrFocusedChanged;
            factory.FocusedDockableChanged -= FactoryActiveOrFocusedChanged;
            factory.DocumentGroupsChanged -= FactoryDocumentGroupsChanged;
            foreach (var tracked in trackedDocumentDocks.ToArray())
                tracked.PropertyChanged -= DocumentSelectionChanged;
            trackedDocumentDocks.Clear();
            if (activeDocument != null)
                activeDocument.PropertyChanged -= DocumentTitleChanged;
            if (activeQuery != null)
            {
                activeQuery.DestinationChanged -= QueryDestinationChanged;
                activeQuery.ToggleStateChanged -= QueryDestinationChanged;
                activeQuery.DatabaseSelectorRequested -= OpenDatabaseSelector;
                activeQuery.PropertiesChanged -= QueryPropertiesChanged;
            }
            sqlEditorBar.BindDocument(null, hasActiveDocument: false);
        };

        if (settings != null)
            TrackPlacement(settings, language);

        recoveryTimer.Tick += (_, _) => BackupQueries();
        var startupComplete = false;
        Opened += async (_, _) =>
        {
            if (startupComplete || !runStartup)
                return;
            startupComplete = true;
            if (app?.UpdateCheck is { } updateCheck)
                _ = CheckForUpdatesAsync(updateCheck, StartupUpdateCheck.StartupDelay);
            RestoreQueries();
            await RunStartupAsync();
        };

        void ConfigureAutoRecover()
        {
            recoveryTimer.Stop();
            if (optionsSettings.Get(SettingsStore.AutoRecoverEnabled))
            {
                recoveryTimer.Interval = TimeSpan.FromMinutes(Math.Clamp(optionsSettings.Get(SettingsStore.AutoRecoverIntervalMinutes), 1, 120));
                if (runStartup)
                    recoveryTimer.Start();
            }
            else
                recovery.ClearCurrent();
        }

        void BackupQueries()
        {
            if (!optionsSettings.Get(SettingsStore.AutoRecoverEnabled))
                return;

            var now = DateTimeOffset.UtcNow;
            foreach (var document in factory.GetOpenDocuments(layout))
            {
                if (document.GetValue(QueryDocument.StateProperty) is { } query && query.GetRecoverySnapshot(now) is { } snapshot)
                    recovery.Write(query.RecoveryId, snapshot);
            }
        }

        void RestoreQueries()
        {
            if (documents == null || !optionsSettings.Get(SettingsStore.AutoRecoverEnabled))
                return;

            var now = DateTimeOffset.UtcNow;
            var lifetime = TimeSpan.FromDays(Math.Clamp(optionsSettings.Get(SettingsStore.AutoRecoverLifetimeDays), 1, 365));
            recovery.Recover(now, lifetime, snapshot =>
            {
                var query = OpenQuery(null, restoredName: snapshot.Name);
                query.LoadRecovery(snapshot);
                return recovery.Write(query.RecoveryId, snapshot);
            });
        }

        bool CanOpenNewTableDesignerFromExplorer()
        {
            if (documents == null || Explorer.SelectedNode is not { } node || node.ServerRoot.Connection == null)
                return false;

            for (var current = node; current is not null; current = current.Parent)
            {
                if (!string.IsNullOrWhiteSpace(current.DatabaseName))
                    return true;
            }

            return false;
        }

        void OpenNewTableDesignerFromExplorer()
        {
            if (documents == null || Explorer.SelectedNode is not { } node || node.ServerRoot.Connection is not { } connection)
                return;

            string? databaseName = null;
            for (var current = node; current is not null; current = current.Parent)
            {
                if (!string.IsNullOrWhiteSpace(current.DatabaseName))
                {
                    databaseName = current.DatabaseName;
                    break;
                }
            }

            if (string.IsNullOrWhiteSpace(databaseName))
                return;

            var serverName = !string.IsNullOrWhiteSpace(connection.Facts.Server)
                ? connection.Facts.Server
                : node.ServerRoot.BaseText;
            var model = new TableDesignerModel(serverName, databaseName,
                TableDesignerModel.DefaultNewTableName(++newTableNumber));
            OpenTableDesigner(node.ServerRoot, connection, model);
        }

        ObjectExplorerNode? SelectedDesignTable()
        {
            for (var node = Explorer.SelectedNode; node != null; node = node.Parent)
            {
                if (node is
                    {
                        FolderKind: ObjectExplorerFolderKind.Table, DatabaseName: not null,
                        SchemaName: not null, ObjectName: not null
                    } && !ObjectExplorerContextMenuBuilder.IsSystemTable(node))
                    return node;
            }
            return null;
        }

        bool CanOpenExistingTableDesigner() =>
            SelectedDesignTable() is { ServerRoot.Connection: { } connection } &&
            (connection is IServerSession || OpenTableDesignerSession != null);

        async Task OpenExistingTableDesignerAsync(Func<TableDesignerDocument, Task>? onOpened = null)
        {
            if (SelectedDesignTable() is not
                {
                    DatabaseName: { } databaseName, SchemaName: { } schemaName,
                    ObjectName: { } tableName, ServerRoot: { Connection: { } connection } serverRoot
                })
                return;

            await OpenExistingTableDesignerForAsync(serverRoot, connection, databaseName, schemaName, tableName, onOpened);
        }

        async Task<bool> OpenExistingTableDesignerForAsync(ObjectExplorerNode serverRoot, IObjectExplorerConnection connection,
            string databaseName, string schemaName, string tableName, Func<TableDesignerDocument, Task>? onOpened = null)
        {
            var name = ObjectExplorerTablesAndViews.FormatSchemaQualifiedName(schemaName, tableName);
            var serverName = !string.IsNullOrWhiteSpace(connection.Facts.Server)
                ? connection.Facts.Server : serverRoot.BaseText;
            var designer = CreateTableDesignerTab();
            designer.Title = $"{serverName}.{databaseName} - {name}";
            var tabContent = new Border { Child = TableDesignerView.CreateLoadingSpinner(language) };
            designer.Content = tabContent;
            designer.SetValue(IsTableDesignerProperty, true);

            using var loading = new CancellationTokenSource();
            factory.DockableClosed += OnTabClosed;
            Closed += OnWindowClosed;
            try
            {
                ShowTableDesignerTab(designer);
                TableDesignerTable? table;
                await using (var session = await OpenDesignerSession(serverRoot, connection, databaseName, loading.Token))
                    table = await session.LoadTableAsync(schemaName, tableName, loading.Token);

                if (loading.IsCancellationRequested)
                    return false;
                if (table == null)
                {
                    factory.CloseDockable(designer);
                    await new ErrorDialog(language["TableDesignerOpenTitle"], language.Format("TableDesignerTableUnavailable", name), [])
                        .ShowDialog(this);
                    return false;
                }

                tabContent.Child = InitializeTableDesigner(designer, serverRoot, connection,
                    TableDesignerModel.OpenExisting(serverName, databaseName, schemaName, tableName, table));
                if (onOpened != null && designer.GetValue(TableDesignerDocument.StateProperty) is { } document)
                    await onOpened(document);
                return true;
            }
            catch (OperationCanceledException) when (loading.IsCancellationRequested)
            {
            }
            catch (Exception error) when (error is DbException or InvalidOperationException or NotSupportedException or CertificateValidationException)
            {
                if (!loading.IsCancellationRequested)
                {
                    factory.CloseDockable(designer);
                    await new ErrorDialog(language["TableDesignerOpenTitle"], language.Format("TableDesignerOpenFailed", name),
                        OperationErrors.Capture(error)).ShowDialog(this);
                }
            }
            finally
            {
                factory.DockableClosed -= OnTabClosed;
                Closed -= OnWindowClosed;
            }
            return false;

            void OnTabClosed(object? sender, DockableClosedEventArgs args)
            {
                if (args.Dockable == designer)
                    loading.Cancel();
            }

            void OnWindowClosed(object? sender, EventArgs args) => loading.Cancel();
        }

        Task<ITableDesignerSession> OpenDesignerSession(ObjectExplorerNode serverRoot, IObjectExplorerConnection connection,
            string database, CancellationToken token)
        {
            if (OpenTableDesignerSession is { } customOpen)
                return customOpen(serverRoot, database, token);
            if (connection is IServerSession serverSession)
                return serverSession.OpenTableDesignerSessionAsync(database, token);
            throw new NotSupportedException(language["NewQueryConnectError"]);
        }

        void OpenTableDesigner(
            ObjectExplorerNode serverRoot, IObjectExplorerConnection connection, TableDesignerModel model)
        {
            var designer = CreateTableDesignerTab();
            designer.Content = InitializeTableDesigner(designer, serverRoot, connection, model);
            ShowTableDesignerTab(designer);
        }

        Document CreateTableDesignerTab() => new()
        {
            Id = FormattableString.Invariant($"table-designer-{++tableDesignerNumber}")
        };

        TableDesignerView InitializeTableDesigner(Document designer,
            ObjectExplorerNode serverRoot, IObjectExplorerConnection connection, TableDesignerModel model)
        {
            var view = new TableDesignerView(language, model, settings ?? app?.Settings);
            var commands = new CommandScope();
            var designerDoc = new TableDesignerDocument(this, language, designer, view, optionsSettings,
                openSession: (database, token) => OpenDesignerSession(serverRoot, connection, database, token),
                onTableCreated: created => RefreshTablesFolder(serverRoot, created.DatabaseName));
            designerDoc.Initialize(commands, Commands.Refresh);
            view.ContextMenu = new ContextMenu();
            foreach (var item in TableDesignerToolbar.CreateContextItems(language, Commands))
                view.ContextMenu.Items.Add(item);
            view.AddHandler(KeyDownEvent, (_, args) =>
            {
                if (args.Key == Key.Enter && args.KeyModifiers == KeyModifiers.Alt)
                {
                    Commands["PropertiesWindow"].Execute(null);
                    args.Handled = true;
                }
            }, RoutingStrategies.Tunnel);
            view.ContextMenu.Opening += (_, _) =>
            {
                var primaryKey = (MenuItem)view.ContextMenu.Items[0]!;
                primaryKey.Bind(MenuItem.HeaderProperty, LocExtension.Bind(language,
                    model.ActiveRowIsPrimaryKey ? "RemovePrimaryKey" : "PrimaryKey"));
            };
            designer.SetValue(CaptureTabReopenProperty, () => CaptureDesignerReopen(connection.Facts, model));
            view.Loaded += FocusFirstCell;
            designer.SetValue(CommandScopeProperty, commands);
            return view;

            void FocusFirstCell(object? sender, RoutedEventArgs args)
            {
                view.Loaded -= FocusFirstCell;
                if (designer.Owner is IDocumentDock dock && dock.ActiveDockable == designer)
                    view.FocusFirstCell();
            }
        }

        void ShowTableDesignerTab(Document designer)
        {
            InsertNewDocument(designer);
        }

        Func<Task<bool>> CaptureDesignerReopen(ServerFacts facts, TableDesignerModel model)
        {
            var serverName = model.ServerName;
            var databaseName = model.DatabaseName;
            var schemaName = model.SchemaName;
            var tableName = model.TableName;
            var isNewTable = model.IsNewTable;
            return async () =>
            {
                if (Explorer.FindServerRoot(facts.Server, facts.Login) is not { Connection: { } connection } serverRoot)
                    return await ShowRestoreDisconnectedAsync(serverName);
                if (!isNewTable)
                    return await OpenExistingTableDesignerForAsync(serverRoot, connection, databaseName, schemaName, tableName);

                OpenTableDesigner(serverRoot, connection, new TableDesignerModel(serverName, databaseName, tableName, schemaName));
                return true;
            };
        }

        // DLG-008 §7 New table 4: the Tables folder of the database refreshes after a new table is saved.
        void RefreshTablesFolder(ObjectExplorerNode serverRoot, string databaseName)
        {
            var tables = ObjectExplorerContextMenuBuilder.FindTablesFolder(serverRoot, databaseName);
            if (tables != null && (tables.IsExpanded || tables.HasCompletedLoad || tables.HasPartialLoad))
                _ = Explorer.RefreshNodeAsync(tables);
        }

        async Task OpenNewQueryFromExplorerAsync()
        {
            if (documents == null || Explorer.SelectedServer is not IServerSession explorerServer)
                return;

            var database = Explorer.SelectedNode?.DatabaseName;
            IQuerySession session;
            try
            {
                session = !string.IsNullOrEmpty(database)
                    ? await explorerServer.OpenQuerySessionAsync(database, CancellationToken.None)
                    : await explorerServer.OpenQuerySessionAsync(CancellationToken.None);
            }
            catch (Exception error) when (error is DbException or CertificateValidationException
                or EntraSignInException or KerberosAuthenticationException or InvalidOperationException or IOException)
            {
                await new ErrorDialog(language["NewQuery"], language["NewQueryConnectError"],
                    OperationErrors.Capture(error)).ShowDialog(this);
                return;
            }
            OpenQuery(session);
        }

        // QE-005 §7 Open Server in Object Explorer (Alt+F8): reuse the Object Explorer node for the
        // editor's server + login, or connect one with the editor's parameters (DLG-001 only when its
        // credentials cannot be reused), then select the editor's current database and focus the tree.
        async Task OpenServerInExplorerAsync(QueryDocument query)
        {
            if (query.Session is not { } session)
                return;

            var root = Explorer.FindServerRoot(session.Server, session.Login);
            if (root == null)
            {
                IServerSession? server = null;
                try
                {
                    server = await session.OpenServerSessionAsync(outputLog: OutputLog);
                }
                catch (NotSupportedException)
                {
                    // Fall back to DLG-001 pre-filled with the editor's parameters.
                }
                catch (Exception error) when (error is DbException or CertificateValidationException
                    or EntraSignInException or KerberosAuthenticationException or InvalidOperationException or IOException)
                {
                    await new ErrorDialog(language["OpenServerInExplorer"], language["OpenServerInExplorerConnectError"],
                        OperationErrors.Capture(error)).ShowDialog(this);
                    return;
                }

                if (server != null)
                {
                    (root, var added) = Explorer.ConnectServer(server, key => language[key], language["ObjectExplorerServerNode"]);
                    if (!added)
                        await DisposeQuietlyAsync(server);
                }
                else if (!await ShowConnectDialog(session.Profile ?? query.LastProfile) || Explorer.SelectedServerRoot is not { } connected)
                {
                    return;
                }
                else
                {
                    root = connected;
                }
            }

            factory.ShowObjectExplorer(layout);
            await Explorer.SelectDatabaseAsync(root, session.Database);
            Commands.Refresh();
        }

        async Task OpenNewQueryAsync(string? initialText = null)
        {
            if (documents == null)
                return;

            // SH-003 control 6 / QE-005 §7: when invoked from Object Explorer (e.g. a server or
            // database node), use that OE server and database; otherwise use the active editor's
            // connection, then the selected OE server, then DLG-001.
            var explorerFocused = CurrentFocusTarget()?.FindAncestorOfType<ObjectExplorerView>(includeSelf: true) != null;
            var source = GetActiveDocument()?.GetValue(QueryDocument.StateProperty)?.Session;
            var explorerServer = Explorer.SelectedServer as IServerSession;
            var database = Explorer.SelectedNode?.DatabaseName;
            IQuerySession? session;
            if (source == null && explorerServer == null && ServerConnection == null)
            {
                if (OpenDisconnectedNewQuery)
                    OpenQuery(null, initialText: initialText);
                // SH-003 §7 Behavior 5: canceling DLG-001 opens no editor.
                else if (await ConnectQuery() is { } connected)
                    OpenQuery(connected, initialText: initialText);
                return;
            }

            try
            {
                if (explorerFocused && explorerServer != null)
                {
                    session = !string.IsNullOrEmpty(database)
                        ? await explorerServer.OpenQuerySessionAsync(database, CancellationToken.None)
                        : await explorerServer.OpenQuerySessionAsync(CancellationToken.None);
                }
                else
                {
                    session = source != null ? await source.OpenSiblingAsync()
                        : explorerServer == null ? await ServerConnection!(CancellationToken.None)
                        : !string.IsNullOrEmpty(database) ? await explorerServer.OpenQuerySessionAsync(database, CancellationToken.None)
                        : await explorerServer.OpenQuerySessionAsync(CancellationToken.None);
                }
            }
            catch (Exception error) when (error is DbException or CertificateValidationException
                or EntraSignInException or KerberosAuthenticationException or InvalidOperationException or IOException)
            {
                await new ErrorDialog(language["NewQuery"], language["NewQueryConnectError"],
                    OperationErrors.Capture(error)).ShowDialog(this);
                return;
            }
            OpenQuery(session, initialText: initialText);
        }

        _openScriptQuery = async (sql, session) =>
        {
            if (documents == null)
                return;
            if (session == null && !OpenDisconnectedNewQuery)
            {
                var source = GetActiveDocument()?.GetValue(QueryDocument.StateProperty)?.Session;
                var explorerServer = Explorer.SelectedServer as IServerSession;
                var database = Explorer.SelectedNode?.DatabaseName;
                try
                {
                    if (source != null)
                        session = await source.OpenSiblingAsync();
                    else if (explorerServer != null)
                        session = !string.IsNullOrEmpty(database)
                            ? await explorerServer.OpenQuerySessionAsync(database, CancellationToken.None)
                            : await explorerServer.OpenQuerySessionAsync(CancellationToken.None);
                    else if (ServerConnection != null)
                        session = await ServerConnection(CancellationToken.None);
                }
                catch (Exception error) when (error is DbException or CertificateValidationException
                    or EntraSignInException or KerberosAuthenticationException or InvalidOperationException or IOException)
                {
                    await new ErrorDialog(language["TaskScript"], language["NewQueryConnectError"],
                        OperationErrors.Capture(error)).ShowDialog(this);
                    return;
                }
            }
            OpenQuery(session, initialText: sql);
        };
        factory.ScriptRequested = ExecuteScriptAsAsync;
        Commands.Global.Register("SelectTopRows", () => _ = SelectTopRowsForSelectedNodeAsync(), CanSelectTopRows);
        Commands.Global.Register("EditTopRows", () => _ = EditTopRowsForSelectedNodeAsync(),
            () => GetTargetDocumentDock() != null && CanSelectTopRows() &&
                Explorer.SelectedNode is { DatabaseName.Length: > 0, ServerRoot.Connection: IServerSession });
        Commands.Global.Register("ModifyObject", () => _ = ModifySelectedObjectAsync(), CanModifySelectedObject);
        Commands.Global.Register("ExecuteStoredProcedure", () => _ = ExecuteSelectedStoredProcedureAsync(), CanExecuteSelectedStoredProcedure);
        foreach (var templateCommandName in ObjectExplorerNewObjectTemplates.CommandNames)
            RegisterNewObjectTemplateCommand(templateCommandName);

        // An editor that lost its connection counts too, so Disconnect All can forget it (QE-003 §7).
        bool HasDisconnectableQueryEditor() =>
            factory.GetOpenDocuments(layout)
                .Any(doc => doc.GetValue(QueryDocument.StateProperty) is { } query &&
                    (query.Session != null || query.HasLostConnection));

        // QE-005 §5, §7: disconnects every idle query editor; executing editors are skipped †; Object Explorer stays connected.
        async Task DisconnectAllQueriesAsync()
        {
            foreach (var document in factory.GetOpenDocuments(layout).ToArray())
            {
                // A lost connection is forgotten too, so no editor reconnects silently afterwards (QE-003 §7).
                if (document.GetValue(QueryDocument.StateProperty) is { IsExecuting: false, IsPreparing: false, IsClosed: false } query &&
                    (query.Session != null || query.HasLostConnection))
                    await query.DisconnectAsync();
            }
            Commands.Refresh();
        }

        // SH-002 File ▸ Save All: saves every modified document; stops if one save is canceled.
        async Task SaveAllAsync()
        {
            foreach (var document in factory.GetOpenDocuments(layout).ToArray())
            {
                if (!document.IsModified)
                    continue;
                var saved = document.GetValue(QueryDocument.StateProperty) is { } query ? await query.SaveAsync()
                    : document.GetValue(PlainTextDocument.StateProperty) is { } textDoc ? await textDoc.SaveAsync()
                    : document.GetValue(SettingsJsonEditor.StateProperty) is { } jsonEditor ? await jsonEditor.SaveAsync()
                    : document.GetValue(TableDesignerDocument.StateProperty) is { } tableDesigner ? await tableDesigner.SaveAsync()
                    : document.Content is not ValueViewer viewer || await viewer.SaveAsync();
                if (!saved)
                    return;
            }
        }

        async Task<IStorageFolder?> GetInitialFolderAsync() =>
            !string.IsNullOrWhiteSpace(lastFileDirectory) && Directory.Exists(lastFileDirectory)
                ? await StorageProvider.TryGetFolderFromPathAsync(lastFileDirectory)
                : null;

        // DLG-010 Environment ▸ Documents "Open file using directory of currently active document".
        async Task<IStorageFolder?> GetOpenFolderAsync()
        {
            var active = GetActiveDocument();
            var activePath = active?.GetValue(QueryDocument.StateProperty)?.FilePath
                ?? active?.GetValue(PlainTextDocument.StateProperty)?.FilePath
                ?? active?.GetValue(ExecutionPlanDocument.StateProperty)?.FilePath;
            var folder = DocumentFileOptions.FromSettings(optionsSettings).ResolveOpenDirectory(activePath, lastFileDirectory);
            return !string.IsNullOrWhiteSpace(folder) && Directory.Exists(folder)
                ? await StorageProvider.TryGetFolderFromPathAsync(folder)
                : null;
        }

        void RememberFileDirectory(string? filePath)
        {
            if (Path.GetDirectoryName(filePath) is { Length: > 0 } directory)
                lastFileDirectory = directory;
        }

        async Task OpenFilesFromPickerAsync(OpenConnectionMode mode)
        {
            if (documents == null)
                return;
            var files = await PickOpenFiles(new FilePickerOpenOptions
            {
                Title = language["OpenFileTitle"],
                AllowMultiple = true,
                SuggestedStartLocation = await GetOpenFolderAsync(),
                FileTypeFilter =
                [
                    new FilePickerFileType(language["SqlFiles"]) { Patterns = ["*.sql"] },
                    new FilePickerFileType(language["ExecutionPlanFiles"]) { Patterns = ["*.sqlplan"] },
                    new FilePickerFileType(language["AllFiles"]) { Patterns = ["*"] }
                ]
            });
            if (files.Count == 0)
                return;
            await OpenStorageFilesAsync(files, mode);
        }

        void UpdateRecentFiles(string path, bool remove = false)
        {
            try
            {
                if (remove)
                    RecentFileHistory.Remove(optionsSettings, path);
                else
                    RecentFileHistory.Record(optionsSettings, path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                System.Diagnostics.Trace.TraceWarning(ex.ToString());
            }
        }

        async Task OpenRecentFileAsync(string path)
        {
            try
            {
                if ((File.GetAttributes(path) & FileAttributes.Directory) == 0 &&
                    await StorageProvider.TryGetFileFromPathAsync(path) is { } file)
                {
                    await OpenStorageFilesAsync([file], OpenConnectionMode.Auto, onMissing: ConfirmRemovalAsync);
                    return;
                }

                // A provider may decline access even though the path still exists.
                if (File.Exists(path))
                {
                    await new ErrorDialog(language["OpenFileTitle"], language["OpenFileFailed"],
                        [new OperationError(path)]).ShowDialog(this);
                    return;
                }
            }
            catch (IOException ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
            {
                await ConfirmRemovalAsync();
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                await new ErrorDialog(language["OpenFileTitle"], language["OpenFileFailed"],
                    [new OperationError(ex.Message)]).ShowDialog(this);
                return;
            }

            await ConfirmRemovalAsync();

            async Task ConfirmRemovalAsync()
            {
                if (OwnedWindows.Any(window => window.Name == "MissingRecentFileDialog"))
                    return;
                if (await ConfirmYesNoAsync("MissingRecentFileDialog", "OpenFileTitle",
                    "MissingRecentFilePrompt", "DialogYes", "DialogNo", path))
                    UpdateRecentFiles(path, remove: true);
            }
        }

        async Task RestoreClosedTabAsync()
        {
            if (restoringClosedTab || GetTargetDocumentDock() == null || closedTabs.Last is not { } entry)
                return;
            restoringClosedTab = true;
            Commands.Refresh();
            try
            {
                // Other tabs can close while the reopen is awaiting I/O.
                if (await entry.Value())
                    closedTabs.Remove(entry);
            }
            finally
            {
                restoringClosedTab = false;
                Commands.Refresh();
            }
        }

        async Task<bool> RestoreClosedEditorAsync(ClosedEditorTab closed)
        {
            if (closed.File is { } file)
                return await OpenStorageFilesAsync([file], OpenConnectionMode.Disconnected, openAsQuery: closed.IsQuery);
            if (closed.IsQuery)
                OpenQuery(null, initialText: closed.InitialText, restoredNumber: closed.Number,
                    restoredName: closed.CustomName);
            else
                OpenTextFile(restoredNumber: closed.Number);
            return true;
        }

        static Task<bool> ReopenSynchronousTab(Action open)
        {
            open();
            return Task.FromResult(true);
        }

        async Task<bool> ShowRestoreDisconnectedAsync(string serverName)
        {
            await new ErrorDialog(language["RestoreClosedTab"], language.Format("RestoreTabDisconnected", serverName), [])
                .ShowDialog(this);
            return false;
        }

        async Task<bool> OpenStorageFilesAsync(IReadOnlyList<IStorageFile> files, OpenConnectionMode mode,
            Func<Task<IQuerySession?>>? connect = null, Func<Task>? onMissing = null, bool? openAsQuery = null)
        {
            if (documents == null)
                return false;

            var openedAny = false;
            foreach (var file in files)
            {
                var localPath = file.TryGetLocalPath();
                var canonical = !string.IsNullOrWhiteSpace(localPath)
                    ? CanonicalFilePath.Resolve(localPath)
                    : file.Path.AbsoluteUri;

                var existing = factory.GetOpenDocuments(layout)
                    .FirstOrDefault(doc => CanonicalFilePath.Comparer.Equals(doc.GetValue(CanonicalPathProperty), canonical));
                if (existing != null)
                {
                    ActivateDocumentWindow(existing);
                    if (!string.IsNullOrWhiteSpace(localPath))
                        UpdateRecentFiles(localPath);
                    openedAny = true;
                    continue;
                }

                DecodedTextFile decoded;
                long fileSize;
                try
                {
                    await using var stream = await file.OpenReadAsync();
                    fileSize = stream.CanSeek ? stream.Length : 0;
                    decoded = await TextFileCodec.ReadAsync(stream, settings);
                }
                catch (IOException ex) when (onMissing != null && ex is FileNotFoundException or DirectoryNotFoundException)
                {
                    await onMissing();
                    continue;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    await new ErrorDialog(language["OpenFileTitle"], language["OpenFileFailed"],
                        [new OperationError(ex.Message)]).ShowDialog(this);
                    continue;
                }

                if (fileSize > TextFileCodec.LargeFileWarningBytes)
                    Notifications.Add(language["OpenFileTitle"], language.Format("LargeFileWarning", file.Name));

                RememberFileDirectory(localPath);

                // P2-001 §4, §7.5: .sqlplan files open as standalone graphical plans without a connection.
                if (openAsQuery != true && Path.GetExtension(file.Name).Equals(".sqlplan", StringComparison.OrdinalIgnoreCase))
                {
                    ExecutionPlan parsedPlan;
                    try
                    {
                        parsedPlan = ExecutionPlan.Parse(decoded.Text);
                    }
                    catch (FormatException ex)
                    {
                        await new ErrorDialog(language["OpenFileTitle"],
                            language.Format("ExecutionPlanUnreadable", ex.Message),
                            [new OperationError(ex.Message)]).ShowDialog(this);
                        continue;
                    }
                    OpenExecutionPlanDocument(parsedPlan, file, canonical: canonical, localPath: localPath);
                    if (!string.IsNullOrWhiteSpace(localPath))
                        UpdateRecentFiles(localPath);
                    openedAny = true;
                    continue;
                }

                var normalizeLineEndings = await DocumentSaveGuard.AskNormalizeLineEndingsAsync(this, language,
                    DocumentFileOptions.FromSettings(optionsSettings), decoded.Format, localPath ?? file.Name);

                if (openAsQuery ?? Path.GetExtension(file.Name).Equals(".sql", StringComparison.OrdinalIgnoreCase))
                {
                    var session = connect != null ? await connect() : await ResolveOpenSqlConnectionAsync(mode);
                    OpenQuery(session, file, decoded, normalizeLineEndings: normalizeLineEndings);
                }
                else
                {
                    OpenTextFile(file, decoded, normalizeLineEndings);
                }
                if (!string.IsNullOrWhiteSpace(localPath))
                    UpdateRecentFiles(localPath);
                openedAny = true;
            }
            return openedAny;
        }

        async Task<IQuerySession?> ResolveOpenSqlConnectionAsync(OpenConnectionMode mode)
        {
            if (mode == OpenConnectionMode.Disconnected)
                return null;
            if (mode == OpenConnectionMode.NewConnection)
                return await ConnectQuery();

            // QE-001 §7 Opening files 2: reuse active editor or OE-selected server; else show DLG-001;
            // if canceled, open disconnected †.
            var source = GetActiveDocument()?.GetValue(QueryDocument.StateProperty)?.Session;
            var explorerServer = Explorer.SelectedServer as IServerSession;
            var database = Explorer.SelectedNode?.DatabaseName;
            if (source == null && explorerServer == null && ServerConnection == null)
                return OpenDisconnectedNewQuery ? null : await ConnectQuery();

            try
            {
                return source != null ? await source.OpenSiblingAsync()
                    : explorerServer == null ? await ServerConnection!(CancellationToken.None)
                    : !string.IsNullOrEmpty(database) ? await explorerServer.OpenQuerySessionAsync(database, CancellationToken.None)
                    : await explorerServer.OpenQuerySessionAsync(CancellationToken.None);
            }
            catch (Exception error) when (error is DbException or CertificateValidationException
                or EntraSignInException or KerberosAuthenticationException or InvalidOperationException or IOException)
            {
                await new ErrorDialog(language["OpenFileTitle"], language["NewQueryConnectError"],
                    OperationErrors.Capture(error)).ShowDialog(this);
                return null;
            }
        }

        async Task OpenNewFileDialogAsync()
        {
            if (documents == null || OwnedWindows.OfType<NewFileDialog>().Any())
                return;

            var chosen = await new NewFileDialog(language).ShowDialog<NewFileKind?>(this);
            if (chosen == NewFileKind.SqlQuery)
                await OpenNewQueryAsync();
            else if (chosen == NewFileKind.TextFile)
                OpenTextFile();
        }

        void OpenTextFile(IStorageFile? file = null, DecodedTextFile? decoded = null,
            LineEndingStyle? normalizeLineEndings = null, int? restoredNumber = null)
        {
            if (documents == null)
                return;

            var number = file == null ? restoredNumber ?? ++textFileNumber : 0;
            var editor = new SqlEditor(language, settings ?? app?.Settings) { SyntaxHighlighting = null };
            editor.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "TextEditorName"));
            var tab = new Document
            {
                Id = file == null
                    ? FormattableString.Invariant($"text-{number}")
                    : FormattableString.Invariant($"text-file-{++openedFileNumber}"),
                Content = editor
            };
            var fallbackBookmarkKey = $"doc:{Guid.NewGuid():N}";
            tab.SetValue(BookmarkDocumentKeyProperty, fallbackBookmarkKey);
            var docCommands = new CommandScope();
            tab.SetValue(CommandScopeProperty, docCommands);
            var textDoc = new PlainTextDocument(this, language, tab, editor, settings)
            {
                PickFile = options => (PickSaveFile ?? StorageProvider.SaveFilePickerAsync)(options),
                GetInitialFolder = GetInitialFolderAsync,
                DocumentOptions = () => DocumentFileOptions.FromSettings(optionsSettings),
                FileSaved = path =>
                {
                    RememberFileDirectory(path);
                    UpdateRecentFiles(path);
                    if (!string.IsNullOrWhiteSpace(path))
                    {
                        var previousKey = tab.GetValue(BookmarkDocumentKeyProperty) ?? fallbackBookmarkKey;
                        var canonical = CanonicalFilePath.Resolve(path);
                        tab.SetValue(BookmarkDocumentKeyProperty, canonical);
                        Bookmarks.UpdateDocumentIdentity(previousKey, canonical, Path.GetFileName(path), path);
                        NavigationHistory.UpdateDocumentIdentity(previousKey, canonical, Path.GetFileName(path), path);
                    }
                }
            };
            textDoc.Initialize(number, docCommands, Commands.Refresh);
            if (file != null && decoded != null)
            {
                textDoc.LoadFile(file, decoded, normalizeLineEndings);
                if (tab.GetValue(CanonicalPathProperty) is { Length: > 0 } loadedCanonical)
                    tab.SetValue(BookmarkDocumentKeyProperty, loadedCanonical);
            }
            editor.AttachBookmarks(Bookmarks, () => GetBookmarkDocumentKey(tab));
            editor.IncrementalSearch.Attach(Status, SearchState);
            editor.QuickFind.Attach(Status, SearchState);
            editor.IncrementalSearch.Ended += (_, _) => RecordEditorLocation(tab, editor);
            editor.TextArea.Caret.PositionChanged += (_, _) =>
            {
                if (Bookmarks.HasDocumentBookmarks(GetBookmarkDocumentKey(tab)))
                    Commands.Refresh();
                RecordEditorLocation(tab, editor);
            };
            InsertNewDocument(tab);
            editor.Loaded += FocusTextEditor;

            void FocusTextEditor(object? sender, RoutedEventArgs args)
            {
                editor.Loaded -= FocusTextEditor;
                editor.TextArea.Focus();
            }
        }

        void CycleActiveDocument(int delta)
        {
            var openDocs = factory.GetOpenDocuments(layout);
            if (openDocs.Count <= 1)
                return;

            var active = GetActiveDocument();
            var current = -1;
            for (var i = 0; i < openDocs.Count; i++)
            {
                if (ReferenceEquals(openDocs[i], active))
                {
                    current = i;
                    break;
                }
            }
            var next = current < 0 ? 0 : (current + delta + openDocs.Count) % openDocs.Count;
            var target = openDocs[next];
            if (target.Owner is DocumentDock targetGroup && factory.FindRoot(targetGroup) == layout)
                documents = targetGroup;
            factory.SetActiveDockable(target);
            if (target.Owner is IDock owner)
                factory.SetFocusedDockable(owner, target);
            UpdateTitle();
            if (target.Content is QueryDocumentView { ActiveEditor: var nextEditor })
                nextEditor.TextArea.Focus();
            else if (target.Content is AvaloniaEdit.TextEditor plainEditor)
                plainEditor.TextArea.Focus();
        }

        void StepDocumentNavigator(int delta)
        {
            var files = factory.GetOpenDocuments(layout);
            if (files.Count == 0)
                return;

            var window = shortcutWindow ?? this;
            if (!navigator.TryAttach(window, target => ActivateNavigatorSelection(window, target)))
                return;

            var active = window == this ? GetActiveDocument() : window.GetVisualDescendants()
                .OfType<DockControl>().Select(dock => (dock.Layout?.ActiveDockable as IDock)?.ActiveDockable)
                .OfType<Document>().FirstOrDefault();
            navigator.Step(files, factory.GetOpenTools(layout), active, delta, shortcutUsesControl);
        }

        void ActivateNavigatorSelection(Window source, Document target)
        {
            if (!factory.GetOpenDocuments(layout).Contains(target))
                return;

            if (target.Owner is { } owner && factory.FindRoot(owner) is IRootDock root)
            {
                var targetWindow = root == layout ? this
                    : layout.Windows?.FirstOrDefault(window => window.Layout == root)?.Host as Window;
                if (targetWindow != source)
                    targetWindow?.Activate();
            }
            ActivateDocumentWindow(target);
            var editor = target.Content switch
            {
                QueryDocumentView query => query.ActiveEditor,
                AvaloniaEdit.TextEditor text => text,
                _ => null
            };
            if (editor is { IsLoaded: false })
                editor.Loaded += FocusLoadedEditor;

            void FocusLoadedEditor(object? sender, RoutedEventArgs args)
            {
                editor!.Loaded -= FocusLoadedEditor;
                if (ReferenceEquals((target.Owner as IDock)?.ActiveDockable, target))
                    editor.TextArea.Focus();
            }
        }

        void OpenActiveFilesDropDown()
        {
            var targetDock = GetTargetDocumentDock();
            var buttons = this.GetVisualDescendants().OfType<Button>()
                .Where(b => AutomationProperties.GetName(b) == language["ActiveFiles"] && b.Flyout != null && b.IsEffectivelyEnabled)
                .ToArray();
            var button = buttons.FirstOrDefault(b => ReferenceEquals(b.DataContext, targetDock))
                ?? buttons.FirstOrDefault();
            if (button?.Flyout != null)
                button.Flyout.ShowAt(button);
        }

        IReadOnlyList<WindowMenuDocumentEntry> BuildWindowMenuDocuments()
        {
            var openDocs = factory.GetOpenDocuments(layout);
            if (openDocs.Count == 0)
                return [];
            var active = GetActiveDocument() ?? activeDocument as Document;
            var entries = new WindowMenuDocumentEntry[openDocs.Count];
            for (var i = 0; i < openDocs.Count; i++)
            {
                var doc = openDocs[i];
                var title = doc.Title ?? string.Empty;
                var path = GetDocumentPath(doc);
                var tooltip = !string.IsNullOrEmpty(path) ? path : title;
                entries[i] = new WindowMenuDocumentEntry(doc, title, tooltip, ReferenceEquals(doc, active));
            }
            return entries;
        }

        string GetDocumentPath(Document doc) =>
            GetDocumentFilePath(doc)
            ?? GetDocumentTooltip(doc)
            ?? string.Empty;

        string? GetDocumentFilePath(Document doc)
        {
            var path = doc.GetValue(QueryDocument.StateProperty)?.FilePath
                ?? doc.GetValue(PlainTextDocument.StateProperty)?.FilePath
                ?? doc.GetValue(ExecutionPlanDocument.StateProperty)?.FilePath
                ?? (doc.Content is ValueViewer viewer ? viewer.FilePath : null)
                ?? (doc.GetValue(SettingsJsonEditor.StateProperty) != null ? optionsSettings.FilePath : null);
            if (!string.IsNullOrWhiteSpace(path))
                return path;
            var tooltip = GetDocumentTooltip(doc);
            return !string.IsNullOrWhiteSpace(tooltip) && Path.IsPathRooted(tooltip) ? tooltip : null;
        }

        string? GetDocumentFileName(Document doc) =>
            doc.GetValue(QueryDocument.StateProperty)?.FileName
            ?? doc.GetValue(PlainTextDocument.StateProperty)?.FileName
            ?? doc.GetValue(ExecutionPlanDocument.StateProperty)?.FileName
            ?? doc.Title;

        async Task RenameDocumentTabAsync(Document doc)
        {
            if (doc.GetValue(QueryDocument.StateProperty) is not { CanRename: true } query)
                return;

            var dialogOwner = factory.FindRoot(doc)?.Window?.Host as Window;
            if (dialogOwner is not { IsVisible: true })
                dialogOwner = this;

            if (await query.RenameTabAsync(dialogOwner))
            {
                menuBar.SyncWindowDocuments();
                Commands.Refresh();
            }
        }

        async Task CopyDocumentFullPathAsync(Document doc)
        {
            var path = GetDocumentFilePath(doc);
            if (!DocumentTabPolicy.HasFilePath(path))
                return;
            if (CopyToClipboard != null)
                await CopyToClipboard(path!);
            else if (Clipboard is { } clipboard)
                await clipboard.SetTextAsync(path!);
        }

        async Task OpenDocumentContainingFolderAsync(Document doc)
        {
            var path = GetDocumentFilePath(doc);
            if (!DocumentTabPolicy.TryGetContainingFolder(path, out var folder))
                return;

            if (OpenContainingFolderHandler is { } handler)
            {
                if (!await handler(path!))
                {
                    await new ErrorDialog(language["OpenContainingFolder"], language["OpenContainingFolderFailed"],
                        [new OperationError(folder)]).ShowDialog(this);
                }
                return;
            }

            if (!File.Exists(path) && !Directory.Exists(folder))
            {
                await new ErrorDialog(language["OpenContainingFolder"], language["OpenContainingFolderMissing"],
                    [new OperationError(folder)]).ShowDialog(this);
                return;
            }

            if (!await ContainingFolderHost.OpenAsync(path!))
            {
                await new ErrorDialog(language["OpenContainingFolder"], language["OpenContainingFolderFailed"],
                    [new OperationError(folder)]).ShowDialog(this);
            }
        }

        bool CanSaveDocument(Document doc)
        {
            if (doc.GetValue(QueryDocument.StateProperty) != null
                || doc.GetValue(PlainTextDocument.StateProperty) != null
                || doc.GetValue(ExecutionPlanDocument.StateProperty) != null
                || doc.GetValue(SettingsJsonEditor.StateProperty) != null
                || doc.GetValue(TableDesignerDocument.StateProperty) != null
                || doc.Content is ValueViewer)
                return true;
            return doc.GetValue(CommandScopeProperty) is { } scope && scope.CanExecute("SaveDocument");
        }

        async Task<bool> SaveDocumentItemAsync(Document doc)
        {
            if (doc.GetValue(QueryDocument.StateProperty) is { } query)
                return await query.SaveAsync();
            if (doc.GetValue(PlainTextDocument.StateProperty) is { } textDoc)
                return await textDoc.SaveAsync();
            if (doc.GetValue(ExecutionPlanDocument.StateProperty) is { } planDoc)
                return await planDoc.SaveAsync();
            if (doc.GetValue(SettingsJsonEditor.StateProperty) is { } jsonEditor)
                return await jsonEditor.SaveAsync();
            if (doc.GetValue(TableDesignerDocument.StateProperty) is { } tableDesigner)
                return await tableDesigner.SaveAsync();
            if (doc.Content is ValueViewer viewer)
                return await viewer.SaveAsync();
            if (doc.GetValue(CommandScopeProperty) is { } scope)
                return scope.TryExecute("SaveDocument");
            return false;
        }

        void ActivateDocumentWindow(Document target)
        {
            if (target.Owner is not IDock owner)
                return;
            if (owner is DocumentDock group && factory.FindRoot(group) == layout)
                documents = group;
            factory.SetActiveDockable(target);
            factory.SetFocusedDockable(owner, target);
            UpdateTitle();
            Commands.Refresh();
            if (target.Content is QueryDocumentView { ActiveEditor: var editor })
                Dispatcher.UIThread.Post(() => editor.TextArea.Focus());
            else if (target.Content is AvaloniaEdit.TextEditor plainEditor)
                Dispatcher.UIThread.Post(() => plainEditor.TextArea.Focus());
            else if (target.GetValue(TableDesignerDocument.StateProperty)?.View is { } designerView)
                Dispatcher.UIThread.Post(() => designerView.FocusFirstCell());
        }

        IReadOnlyList<WindowsDialogEntry> BuildWindowsDialogEntries()
        {
            var openDocs = factory.GetOpenDocuments(layout);
            var active = GetActiveDocument() ?? activeDocument as Document;
            var entries = new WindowsDialogEntry[openDocs.Count];
            for (var i = 0; i < openDocs.Count; i++)
            {
                var doc = openDocs[i];
                var id = string.IsNullOrEmpty(doc.Id) ? $"doc-{i}" : doc.Id;
                var name = doc.Title ?? string.Empty;
                var path = GetDocumentPath(doc);
                var item = new WindowDocumentItem(
                    id,
                    name,
                    path,
                    IsActive: ReferenceEquals(doc, active),
                    IsModified: doc.IsModified,
                    CanSave: CanSaveDocument(doc),
                    OriginalIndex: i);
                entries[i] = new WindowsDialogEntry(doc, item);
            }
            return entries;
        }

        async Task OpenWindowsDialogAsync()
        {
            var dialog = new WindowsDialog(
                language,
                BuildWindowsDialogEntries,
                ActivateDocumentWindow,
                SaveDocumentItemAsync,
                factory.CloseDocumentAsync);
            await dialog.ShowDialog(this);
            menuBar.SyncWindowDocuments();
        }

        void TogglePresenterMode()
        {
            IsPresenterMode = !IsPresenterMode;
            Classes.Set("presenterMode", IsPresenterMode);
            if (IsPresenterMode)
                _ = ReloadPresenterSettingsAsync();
            else
                ApplyPresenterTypography();
        }

        void ApplyPresenterTypography() => presenterTypography?.Apply(
            IsPresenterMode ? PresenterSettings.Read(presenterSettings) : null);

        void PresenterSettingsChanged(object? sender, string? key)
        {
            if (IsPresenterMode)
                ApplyPresenterTypography();
        }

        async Task ReloadPresenterSettingsAsync()
        {
            try
            {
                presenterSettings.Reload();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                ApplyPresenterTypography();
                await ShowPresenterSettingsErrorAsync(ex);
            }
        }

        async Task UpdatePresenterSettingsAsync(bool restoreDefaults)
        {
            try
            {
                if (restoreDefaults || !File.Exists(presenterSettings.FilePath))
                    presenterSettings.SaveRawJson(PresenterSettings.DefaultJson + "\n");
                if (!restoreDefaults)
                    OpenJsonSettingsDocument("presenter-settings-json", presenterSettings);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                await ShowPresenterSettingsErrorAsync(ex);
            }
        }

        Task ShowPresenterSettingsErrorAsync(Exception error) => new ErrorDialog(language["PresenterSettings"],
            language["PresenterSettingsFileError"], [new OperationError(error.Message)]).ShowDialog(this);

        Control? CurrentFocusTarget() =>
            FocusManager?.GetFocusedElement() as Control ?? focusedControl;

        bool CanCloseFocusedToolWindow() =>
            CurrentFocusTarget() is { } control && ToolPositionMenu.CanHandleTool(control);

        void CloseFocusedToolWindow()
        {
            if (CurrentFocusTarget() is { } control)
                ToolPositionMenu.CloseTool(control);
        }

        void OpenFocusedToolDockMenu()
        {
            if (CurrentFocusTarget() is { } control)
                ToolPositionMenu.OpenMenu(control);
        }

        ITool? FocusedDockedTool() =>
            CurrentFocusTarget() is { } control &&
            ToolPositionMenu.FindFocusedTool(control) is { CanPin: true } tool &&
            factory.FindRoot(tool) == layout &&
            tool.Owner is IToolDock &&
            !factory.IsDockablePinned(tool)
                ? tool
                : null;

        bool CanAutoHideFocusedToolWindow() => FocusedDockedTool() != null;

        void AutoHideFocusedToolWindow()
        {
            if (FocusedDockedTool() is { } tool)
                factory.AutoHideTool(tool);
        }

        void OpenFocusedContextMenu()
        {
            if (CurrentFocusTarget() is not { } target)
                return;

            foreach (var control in target.GetSelfAndVisualAncestors().OfType<Control>())
            {
                if (control is ObjectExplorerView explorerView && explorerView.ShowContextMenuForSelectedNode())
                    return;
                if (control.ContextFlyout != null)
                {
                    control.ContextFlyout.ShowAt(control);
                    return;
                }
                if (control.ContextMenu != null)
                {
                    control.ContextMenu.Open(control);
                    return;
                }
            }
        }

        async Task RunStartupAsync()
        {
            var profile = startupArguments?.Connection;
            if (startupArguments?.Files is { Count: > 0 } files)
            {
                foreach (var path in files)
                {
                    var extension = Path.GetExtension(path);
                    if (Solutions is { } solutions &&
                        (extension.Equals(SqlSolutionFiles.SolutionExtension, StringComparison.OrdinalIgnoreCase) ||
                         extension.Equals(SqlSolutionFiles.ProjectExtension, StringComparison.OrdinalIgnoreCase)))
                    {
                        await solutions.OpenAsync(path);
                        continue;
                    }

                    await OpenFilePathAsync(Path.GetFullPath(path), OpenConnectionMode.NewConnection,
                        profile == null ? null : () => ConnectAssociatedAsync(profile));
                }
                return;
            }

            // SH-001 §7 Startup 1: the recent solution loads first, then one Connect dialog serves
            // Object Explorer and the Query Window, then the previous session's files reopen (OQ-048 †).
            var startupSettings = settings ?? app?.Settings;
            var plan = startupSettings == null ? StartupPlan.Default : StartupPlan.From(startupSettings);
            if (plan.OpenMostRecentSolution && startupSettings != null && Solutions is { } recent &&
                startupSettings.Get(SettingsStore.LastSessionSolution) is { Length: > 0 } solutionPath &&
                File.Exists(solutionPath))
                await recent.OpenAsync(solutionPath);

            // Open Activity Monitor falls back to Object Explorer only until P2-002 exists.
            if (plan.OpenObjectExplorer)
            {
                if (await ShowConnectDialog(profile) && plan.OpenQueryWindow)
                    await OpenNewQueryAsync();
            }
            else if (plan.OpenQueryWindow)
            {
                if (documents != null && await ConnectQuery(profile) is { } session)
                    OpenQuery(session);
            }
            else if (profile != null && documents != null && await ConnectAssociatedAsync(profile) is { } requested)
            {
                OpenQuery(requested);
            }

            if (plan.OpenMostRecentSolution && startupSettings != null)
            {
                foreach (var path in startupSettings.Get(SettingsStore.LastSessionFiles))
                {
                    if (!File.Exists(path))
                        continue;
                    var associated = Solutions?.Workspace.Current?.Projects
                        .Where(project => project.ItemPaths.Any(item => CanonicalFilePath.Equals(item, path)))
                        .Select(project => SqlSolutionItems.ProfileFor(project, path))
                        .FirstOrDefault(found => found != null) ?? profile;
                    await OpenFilePathAsync(path, OpenConnectionMode.NewConnection,
                        associated == null ? null : () => ConnectAssociatedAsync(associated));
                }
            }
        }

        // SH-001 §7 Startup: remember the open solution and .sql files for Open most recent solution.
        void SaveSession()
        {
            if ((settings ?? app?.Settings) is not { } sessionSettings)
                return;
            var solution = Solutions?.Workspace.Current;
            var solutionPath = solution?.FilePath ?? (solution?.Projects.Count == 1 ? solution.Projects[0].FilePath : null);
            var files = factory.GetOpenDocuments(layout)
                .Select(document => document.GetValue(CanonicalPathProperty))
                .OfType<string>()
                .Where(path => path.EndsWith(".sql", StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.Ordinal)
                .ToArray();
            try
            {
                sessionSettings.Set(SettingsStore.LastSessionSolution, solutionPath ?? string.Empty);
                sessionSettings.Set(SettingsStore.LastSessionFiles, files);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine(ex.Message);
            }
        }

        void TrackFallbackControlRelease(object? sender, KeyEventArgs e)
        {
            if (e.Key is Key.LeftCtrl or Key.RightCtrl)
                fallbackUsesControl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        }

        void CancelChordOnWindowExit(object? sender, EventArgs e) => CancelPendingChord();

        void StopChordFallback()
        {
            chordFallbackTimer.Stop();
            if (fallbackWindow is { } window)
            {
                window.RemoveHandler(KeyUpEvent, TrackFallbackControlRelease);
                window.Deactivated -= CancelChordOnWindowExit;
                window.Closed -= CancelChordOnWindowExit;
            }
            fallbackWindow = null;
            fallbackUsesControl = false;
        }

        void CancelPendingChord()
        {
            StopChordFallback();
            _suppressNextTextInput = false;
            _suppressedTextSymbol = null;
            KeyEngine.CancelPendingChord();
        }

        bool HandleShortcutKeyDown(KeyEventArgs e)
        {
            if (e.Handled)
                return true;

            if (navigator.IsVisible)
            {
                if (e.Key == Key.Escape)
                {
                    navigator.Dismiss();
                    CancelPendingChord();
                    return true;
                }

                if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None && navigator.ConfirmOnEnter())
                {
                    CancelPendingChord();
                    return true;
                }
            }

            if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None && CancelGridExport is { } cancelExport)
            {
                cancelExport();
                return true;
            }

            _suppressNextTextInput = false;
            _suppressedTextSymbol = null;
            var source = e.Source as Control;
            if (source is Menu or MenuItem || source?.FindAncestorOfType<MenuItem>() != null)
            {
                CancelPendingChord();
                return false;
            }

            if (source != null && source.GetSelfAndVisualAncestors().OfType<Control>()
                .Any(control => control.GetValue(IsShortcutCaptureProperty)))
            {
                CancelPendingChord();
                return false;
            }

            if (source?.FindAncestorOfType<ObjectExplorerDetailsView>(includeSelf: true) is { } details &&
                details.TryHandleSearchKey(e))
            {
                CancelPendingChord();
                return true;
            }

            if (source?.FindAncestorOfType<SqlEditor>() is { } completionEditor &&
                (completionEditor.TryHandleCompletionKeyDown(e) ||
                 (!KeyEngine.IsWaitingForChord && completionEditor.TryHandleSnippetKeyDown(e))))
            {
                CancelPendingChord();
                return true;
            }

            if (source?.FindAncestorOfType<SqlEditor>(includeSelf: true) is { } searchEditor &&
                searchEditor.IncrementalSearch.TryHandleKeyDown(e, KeyEngine.IsWaitingForChord))
            {
                return true;
            }

            if (!KeyEngine.IsWaitingForChord &&
                source?.FindAncestorOfType<ActivityMonitorView>(includeSelf: true) is { } monitorView &&
                monitorView.TryHandleShortcut(e))
            {
                return true;
            }

            if (!KeyEngine.IsWaitingForChord && databaseSelector.TryToggleDropDown(e))
                return true;

            if (KeyStrokeAdapter.FromKeyEvent(e) is not { } stroke)
                return false;

            var target = source ?? FocusManager?.GetFocusedElement() as Control ?? focusedControl;
            if (target != null && TopLevel.GetTopLevel(target) != this)
            {
                var floatingFocusScope = target.GetSelfAndVisualAncestors().OfType<Control>()
                    .Select(control => control.GetValue(CommandScopeProperty))
                    .FirstOrDefault(scope => scope != null);
                Commands.SetContext(floatingFocusScope, activeDocument?.GetValue(CommandScopeProperty));
            }

            var scopes = ResolveActiveKeyScopes(target);
            var wasWaiting = KeyEngine.IsWaitingForChord;
            StopChordFallback();
            var sourceWindow = (target == null ? null : TopLevel.GetTopLevel(target) as Window) ?? this;
            var usesControl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
            shortcutWindow = sourceWindow;
            shortcutUsesControl = usesControl;
            KeyBindingResult result;
            try
            {
                result = KeyEngine.HandleKey(stroke, scopes);
            }
            finally
            {
                shortcutWindow = null;
                shortcutUsesControl = false;
            }
            if (result.FallbackDelay is { } delay)
            {
                fallbackWindow = sourceWindow;
                fallbackUsesControl = usesControl;
                sourceWindow.AddHandler(KeyUpEvent, TrackFallbackControlRelease, RoutingStrategies.Tunnel, handledEventsToo: true);
                sourceWindow.Deactivated += CancelChordOnWindowExit;
                sourceWindow.Closed += CancelChordOnWindowExit;
                chordFallbackTimer.Interval = delay;
                chordFallbackTimer.Start();
            }

            if (result.Handled)
            {
                if (wasWaiting)
                {
                    _suppressNextTextInput = true;
                    _suppressedTextSymbol = e.KeySymbol;
                }
                return true;
            }

            return false;
        }

        IReadOnlyList<string> ResolveActiveKeyScopes(Control? target)
        {
            var scopes = new List<string>(4);
            if (target != null)
            {
                foreach (var control in target.GetSelfAndVisualAncestors().OfType<Control>())
                {
                    if (control.GetValue(KeyScopeProperty) is { Length: > 0 } scope &&
                        !scopes.Contains(scope, StringComparer.Ordinal))
                        scopes.Add(scope);
                }
            }

            if (activeDocument != null)
            {
                if (activeDocument.GetValue(KeyScopeProperty) is { Length: > 0 } docScope &&
                    !scopes.Contains(docScope, StringComparer.Ordinal))
                    scopes.Add(docScope);
                if (!scopes.Contains(KeyBindingScopes.Document, StringComparer.Ordinal))
                    scopes.Add(KeyBindingScopes.Document);
            }

            if (!scopes.Contains(KeyBindingScopes.Global, StringComparer.Ordinal))
                scopes.Add(KeyBindingScopes.Global);
            return scopes;
        }

        void DocumentSelectionChanged(object? sender, AvaloniaPropertyChangedEventArgs args)
        {
            if (args.Property == DocumentDock.ActiveDockableProperty)
            {
                if (sender is DocumentDock changedDock && changedDock.ActiveDockable is Document &&
                    factory.FindRoot(changedDock) == layout)
                    documents = changedDock;
                UpdateTitle();
                Commands.Refresh();
            }
        }

        void DocumentTitleChanged(object? sender, AvaloniaPropertyChangedEventArgs args)
        {
            if (args.Property == QueryTitleProperty || args.Property == IsTableDesignerProperty
                || args.Property == CommandScopeProperty || args.Property == Document.TitleProperty
                || args.Property == Document.IsModifiedProperty)
                UpdateTitle();
        }

        void LanguageChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
        {
            if (args.PropertyName == "Item[]")
            {
                UpdateTitle();
                UpdateStatus();
                UpdateProperties();
            }
        }

        void QueryPropertiesChanged(object? sender, EventArgs args)
        {
            if (ReferenceEquals(sender, activeQuery))
                UpdateProperties();
        }

        void PlanPropertiesChanged(object? sender, EventArgs args)
        {
            if (ReferenceEquals(sender, activePlanDocument?.View) || ReferenceEquals(sender, activePlanComparison?.View))
                UpdateProperties();
        }

        // SH-008 §7, P2-001 §5: the Properties window follows the active document (selected plan operator or query connection).
        void UpdateProperties() =>
            factory.SetProperties(
                activeQuery?.GetProperties(key => language[key], language.Culture)
                ?? activePlanDocument?.GetProperties(key => language[key], language.Culture)
                ?? activePlanComparison?.GetProperties(key => language[key], language.Culture)
                ?? []);

        void QueryDestinationChanged(object? sender, EventArgs args) => menuBar.SyncQueryState();

        void OpenDatabaseSelector(object? sender, EventArgs args)
        {
            if (sqlEditorBar.IsVisible)
                databaseSelector.FocusAndOpen();
        }

        SqlEditor? GetDocumentEditor(AvaloniaObject? doc) => doc switch
        {
            Document { Content: QueryDocumentView view } => view.ActiveEditor,
            Document { Content: SqlEditor textEditor } => textEditor,
            _ => null
        };

        NavigationLocation? BuildNavigationLocation(Document doc, SqlEditor editor)
        {
            var key = GetBookmarkDocumentKey(doc);
            if (string.IsNullOrEmpty(key))
                return null;
            var queryState = doc.GetValue(QueryDocument.StateProperty);
            var textState = doc.GetValue(PlainTextDocument.StateProperty);
            var fileName = queryState?.FileName ?? textState?.FileName ?? doc.Title ?? key;
            var filePath = queryState?.FilePath ?? textState?.FilePath;
            var line = Math.Max(1, editor.TextArea.Caret.Line);
            var column = Math.Max(1, editor.TextArea.Caret.Column);
            var preview = string.Empty;
            if (editor.Document is { LineCount: > 0 } document && line <= document.LineCount)
            {
                var docLine = document.GetLineByNumber(line);
                preview = document.GetText(docLine.Offset, docLine.Length);
            }
            return new NavigationLocation(key, fileName, filePath, line, column, preview);
        }

        void RecordEditorLocation(Document doc, SqlEditor editor)
        {
            if (isNavigatingHistory || editor.IncrementalSearch.IsActive || GetActiveDocument() != doc)
                return;
            if (BuildNavigationLocation(doc, editor) is { } location)
                NavigationHistory.Record(location);
        }

        void EndActiveIncrementalSearch()
        {
            if (activeDocument is Document { Content: QueryDocumentView queryView })
            {
                if (queryView.Editor.IncrementalSearch.IsActive)
                    queryView.Editor.IncrementalSearch.End(restoreStatus: true);
                if (queryView.SecondaryEditor is { IncrementalSearch.IsActive: true } secondary)
                    secondary.IncrementalSearch.End(restoreStatus: true);
            }
            else if (GetDocumentEditor(activeDocument) is { IncrementalSearch.IsActive: true } activeEditor)
            {
                activeEditor.IncrementalSearch.End(restoreStatus: true);
            }
        }

        void UpdateTitle()
        {
            var currentDock = GetTargetDocumentDock();
            var selected = (GetActiveDocument() ?? currentDock?.ActiveDockable) as AvaloniaObject;
            if (selected != activeDocument)
            {
                EndActiveIncrementalSearch();
                if (activeDocument is Document prevDoc && prevDoc.Id != "options")
                    previousDocument = prevDoc;
                if (activeDocument is Document { Content: OptionsDocumentView prevOptions })
                    lastOptionsCategoryId = prevOptions.SelectedCategoryId;
                if (activeDocument != null)
                    activeDocument.PropertyChanged -= DocumentTitleChanged;
                if (activeQuery != null)
                {
                    activeQuery.DestinationChanged -= QueryDestinationChanged;
                    activeQuery.ToggleStateChanged -= QueryDestinationChanged;
                    activeQuery.DatabaseSelectorRequested -= OpenDatabaseSelector;
                    activeQuery.PropertiesChanged -= QueryPropertiesChanged;
                }
                if (activePlanDocument != null)
                    activePlanDocument.View.SelectedOperatorChanged -= PlanPropertiesChanged;
                if (activePlanComparison != null)
                    activePlanComparison.View.SelectedOperatorChanged -= PlanPropertiesChanged;
                activeDocument = selected;
                activeQuery = (activeDocument as Document)?.GetValue(QueryDocument.StateProperty);
                activePlanDocument = (activeDocument as Document)?.GetValue(ExecutionPlanDocument.StateProperty);
                activePlanComparison = (activeDocument as Document)?.GetValue(ExecutionPlanComparisonDocument.StateProperty);
                if (activeDocument != null)
                    activeDocument.PropertyChanged += DocumentTitleChanged;
                if (activeQuery != null)
                {
                    activeQuery.DestinationChanged += QueryDestinationChanged;
                    activeQuery.ToggleStateChanged += QueryDestinationChanged;
                    activeQuery.DatabaseSelectorRequested += OpenDatabaseSelector;
                    activeQuery.PropertiesChanged += QueryPropertiesChanged;
                }
                if (activePlanDocument != null)
                    activePlanDocument.View.SelectedOperatorChanged += PlanPropertiesChanged;
                if (activePlanComparison != null)
                    activePlanComparison.View.SelectedOperatorChanged += PlanPropertiesChanged;
                sqlEditorBar.BindDocument(activeQuery, hasActiveDocument: activeDocument != null);
                UpdateProperties();
                if (activeDocument is Document newDoc && GetDocumentEditor(newDoc) is { } newEditor)
                    RecordEditorLocation(newDoc, newEditor);
            }

            UpdateMenu();
            var product = language[title];
            var documentTitle = (activeDocument as IDockable)?.Title ?? currentDock?.ActiveDockable?.Title;
            Title = activeDocument is Document document && document.GetValue(QueryTitleProperty) is { } query
                ? language.Format(query.Modified || document.IsModified ? "ModifiedQueryWindowTitle" : "QueryWindowTitle",
                    query.FileName ?? documentTitle!, query.Server, query.Database, product)
                : string.IsNullOrEmpty(documentTitle) ? product : language.Format("DocumentWindowTitle",
                    activeDocument is Document { IsModified: true }
                        ? language.Format("ModifiedDocumentName", documentTitle) : documentTitle, product);
        }

        void UpdateMenu()
        {
            var document = activeDocument as Document;
            var designer = document?.GetValue(IsTableDesignerProperty) == true;
            var query = !designer && (document?.GetValue(QueryDocument.StateProperty) != null
                || document?.GetValue(QueryTitleProperty) != null);
            var focusPath = TopLevel.GetTopLevel(focusedControl) == this
                ? focusedControl!.GetSelfAndVisualAncestors().OfType<Control>().ToArray()
                : [];
            var editorFocused = focusPath.Any(control => control is TextBox || control.GetValue(IsTextEditorProperty));
            var editorActive = query || editorFocused ||
                document?.Content is Control editor && (editor is TextBox || editor.GetValue(IsTextEditorProperty));
            var focusScope = focusPath.Select(control => control.GetValue(CommandScopeProperty))
                .FirstOrDefault(scope => scope != null);
            Commands.SetContext(focusScope, document?.GetValue(CommandScopeProperty));
            var documentName = document?.GetValue(QueryDocument.StateProperty)?.FileName
                ?? document?.GetValue(PlainTextDocument.StateProperty)?.FileName
                ?? document?.Title;
            menuBar.UpdateContext(documentName, query, designer, editorActive, editorFocused,
                focusPath.Any(control => control is ResultGrid));
            toolbar.UpdateContext(documentName);
            designerBar.IsVisible = designer;
            sqlEditorBar.IsEnabled = !designer;
        }

        Control? documentFocus = null;
        host.AddHandler(GotFocusEvent, (_, e) =>
        {
            if (e.Source is Control control &&
                control.FindAncestorOfType<DocumentDockControl>(includeSelf: true) is { } dockControl)
            {
                documentFocus = control;
                if (dockControl.DataContext is DocumentDock focusedDock &&
                    factory.FindRoot(focusedDock) == layout &&
                    !ReferenceEquals(documents, focusedDock))
                {
                    documents = focusedDock;
                    if (focusedDock.ActiveDockable is { } activeTab)
                        factory.SetFocusedDockable(focusedDock, activeTab);
                    UpdateTitle();
                    Commands.Refresh();
                }
            }
        }, handledEventsToo: true);
        host.AddHandler(PointerPressedEvent, (_, e) =>
        {
            if (e.Source is Control control &&
                control.FindAncestorOfType<DocumentTabStripItem>(includeSelf: true) is { DataContext: Document clickedDoc } &&
                clickedDoc.Owner is DocumentDock clickedDock &&
                factory.FindRoot(clickedDock) == layout &&
                !ReferenceEquals(documents, clickedDock))
            {
                documents = clickedDock;
                factory.SetFocusedDockable(clickedDock, clickedDoc);
                UpdateTitle();
                Commands.Refresh();
            }
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
        void FocusDocument()
        {
            if (documentFocus?.Focus() == true)
                return;
            var currentDoc = GetActiveDocument();
            if (currentDoc is Document { Content: QueryDocumentView { Editor: var editor } } &&
                editor.TextArea.Focus())
                return;
            if (currentDoc?.GetValue(TableDesignerDocument.StateProperty)?.View is { } designerView)
            {
                designerView.FocusFirstCell();
                return;
            }
            host.Focus();
        }

        var restoreFocusAfterTool = false;
        void RestoreToolReturnFocus()
        {
            if (restoreFocusAfterTool && IsVisible && IsActive)
            {
                restoreFocusAfterTool = false;
                FocusDocument();
            }
        }

        void RequestToolReturnFocus()
        {
            if (restoreFocusAfterTool)
                return;
            restoreFocusAfterTool = true;
            Dispatcher.UIThread.Post(() =>
            {
                if (IsVisible)
                {
                    Activate();
                    RestoreToolReturnFocus();
                }
            }, DispatcherPriority.Input);
        }

        _checkExternalChanges = CheckOpenDocumentsForExternalChangesAsync;
        Activated += (_, _) =>
        {
            Dispatcher.UIThread.Post(RestoreToolReturnFocus, DispatcherPriority.Input);
            if (_externalChangeCheckTask is not { IsCompleted: false })
                Dispatcher.UIThread.Post(() => _ = CheckOpenDocumentsForExternalChangesAsync(), DispatcherPriority.Background);
        };

        Task CheckOpenDocumentsForExternalChangesAsync()
        {
            if (_externalChangeCheckTask is { IsCompleted: false } inFlight)
                return inFlight;
            if (!IsVisible || documents == null)
                return Task.CompletedTask;

            var task = RunExternalChangeCheckAsync();
            _externalChangeCheckTask = task.IsCompleted ? null : task;
            return task;
        }

        async Task RunExternalChangeCheckAsync()
        {
            try
            {
                // DLG-010 Environment ▸ Documents: detection can be off, and unmodified documents reload silently.
                var documentOptions = DocumentFileOptions.FromSettings(optionsSettings);
                if (!documentOptions.DetectExternalChanges)
                    return;
                var changed = new List<(string DisplayPath, Func<Task<bool>> Reload, Action Acknowledge)>();
                foreach (var doc in factory.GetOpenDocuments(layout).ToArray())
                {
                    (string DisplayPath, Func<Task<bool>> Reload, Action Acknowledge)? item =
                        doc.GetValue(QueryDocument.StateProperty) is { HasExternalFileChange: true } query
                            ? (query.ExternalFileDisplayPath, query.ReloadFromDiskAsync, query.AcknowledgeExternalFileChange)
                        : doc.GetValue(PlainTextDocument.StateProperty) is { HasExternalFileChange: true } textDoc
                            ? (textDoc.ExternalFileDisplayPath, textDoc.ReloadFromDiskAsync, textDoc.AcknowledgeExternalFileChange)
                        : null;
                    if (item is not { } change)
                        continue;
                    if (documentOptions.GetExternalChangeHandling(doc is Document { IsModified: true }) == ExternalChangeHandling.Reload)
                        await change.Reload();
                    else
                        changed.Add(change);
                }

                var yesToAll = false;
                var noToAll = false;
                foreach (var item in changed)
                {
                    if (yesToAll)
                    {
                        await item.Reload();
                        continue;
                    }
                    if (noToAll)
                    {
                        item.Acknowledge();
                        continue;
                    }

                    var choice = await new ExternalFileReloadDialog(language, item.DisplayPath)
                        .ShowDialog<ExternalFileReloadChoice>(this);
                    switch (choice)
                    {
                        case ExternalFileReloadChoice.Yes:
                            await item.Reload();
                            break;
                        case ExternalFileReloadChoice.YesToAll:
                            yesToAll = true;
                            await item.Reload();
                            break;
                        case ExternalFileReloadChoice.NoToAll:
                            noToAll = true;
                            item.Acknowledge();
                            break;
                        default:
                            item.Acknowledge();
                            break;
                    }
                }
            }
            finally
            {
                _externalChangeCheckTask = null;
            }
        }
        factory.ToolReturned += RequestToolReturnFocus;
        factory.WindowRemoved += (_, e) =>
        {
            if (e.Window?.Id == ShellDockFactory.NativeToolWindowId)
                RequestToolReturnFocus();
        };
        void RefreshDockCommands(object? sender, EventArgs e) => Commands.Refresh();
        factory.DockablePinned += RefreshDockCommands;
        factory.DockableUnpinned += RefreshDockCommands;
        factory.DockableAdded += RefreshDockCommands;
        factory.DockableRemoved += RefreshDockCommands;
        factory.DockableMoved += RefreshDockCommands;
        factory.DockableHidden += RefreshDockCommands;
        factory.DockableRestored += RefreshDockCommands;
        factory.WindowOpened += RefreshDockCommands;
        factory.WindowRemoved += RefreshDockCommands;
        factory.DockablePinned += (_, _) => Dispatcher.UIThread.Post(FocusDocument, DispatcherPriority.Input);
        IDockable? hoveredTool = null;
        var pointerOverAutoHide = false;
        AddHandler(PointerMovedEvent, (_, e) =>
        {
            if (e.Pointer.Type != PointerType.Mouse || e.GetCurrentPoint(host).Properties.IsLeftButtonPressed)
                return;
            var source = e.Source as Visual;
            var edgeTab = source?.FindAncestorOfType<ToolPinItemControl>(includeSelf: true);
            var tool = edgeTab?.DataContext as IDockable;
            pointerOverAutoHide = edgeTab != null ||
                source?.FindAncestorOfType<PinnedDockControl>(includeSelf: true) != null;
            if (tool != hoveredTool && tool?.Owner?.Factory is { } ownerFactory)
                ownerFactory.PreviewPinnedDockable(tool);
            hoveredTool = tool;
            HideUnfocusedPreview();
        }, RoutingStrategies.Tunnel);
        PointerExited += (_, _) =>
        {
            hoveredTool = null;
            pointerOverAutoHide = false;
            HideUnfocusedPreview();
        };
        AddHandler(GotFocusEvent, (_, _) => HideUnfocusedPreview());

        void HideUnfocusedPreview()
        {
            if (!pointerOverAutoHide && layout.PinnedDock != null &&
                (FocusManager?.GetFocusedElement() is not Visual focused ||
                focused.FindAncestorOfType<PinnedDockControl>(includeSelf: true) == null))
                factory.HidePreviewingDockables(layout);
        }

        host.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None && !host.IsDraggingDock)
            {
                hoveredTool = null;
                factory.HidePreviewingDockables(layout);
                FocusDocument();
                e.Handled = true;
            }
        };
        factory.DockableAdded += (_, e) =>
        {
            if (e.Dockable is Document)
                menuBar.SyncWindowDocuments();
        };
        factory.DockableRemoved += (_, e) =>
        {
            if (e.Dockable is Document)
                menuBar.SyncWindowDocuments();
        };
        factory.DockableClosed += (_, e) =>
        {
            if (e.Dockable is Document { Content: OptionsDocumentView closedOptions })
                lastOptionsCategoryId = closedOptions.SelectedCategoryId;
            if (e.Dockable is Document closedDoc)
            {
                if (closedDoc.GetValue(QueryDocument.StateProperty) is { } closedQuery)
                    recovery.Forget(closedQuery.RecoveryId);
                if (closedDoc.Content is EditRowsDocumentView editRows)
                    editRows.Close();
                var closed = closedDoc.GetValue(QueryDocument.StateProperty)?.CaptureClosedTab()
                    ?? closedDoc.GetValue(PlainTextDocument.StateProperty)?.CaptureClosedTab();
                if (closed != null)
                    closedTabs.AddLast(() => RestoreClosedEditorAsync(closed));
                else if (closedDoc.GetValue(CaptureTabReopenProperty)?.Invoke() is { } reopen)
                    closedTabs.AddLast(reopen);
                GetDocumentEditor(closedDoc)?.IncrementalSearch.Detach();
                var closedKey = GetBookmarkDocumentKey(closedDoc);
                var closedFilePath = closedDoc.GetValue(QueryDocument.StateProperty)?.FilePath
                    ?? closedDoc.GetValue(PlainTextDocument.StateProperty)?.FilePath;
                if (!string.IsNullOrEmpty(closedKey) && string.IsNullOrWhiteSpace(closedFilePath))
                    NavigationHistory.RemoveDocument(closedKey);
                Commands.Refresh();
                menuBar.SyncWindowDocuments();
            }
        };
        _requestClose = RequestCloseInternalAsync;
        _handleUserClosing = HandleUserClosing;

        Closed += (_, _) =>
        {
            Explorer.PropertyChanged -= ExplorerStateChanged;
            Explorer.LoadFailed -= ExplorerLoadFailed;
            Explorer.StopAll();
            recoveryTimer.Stop();
            recovery.Dispose();
            var openDocuments = factory.GetOpenDocuments(layout);
            layout.ExitWindows.Execute(null);
            foreach (var document in openDocuments)
            {
                GetDocumentEditor(document)?.IncrementalSearch.Detach();
                _ = document.GetValue(QueryDocument.StateProperty)?.CloseAsync();
                document.GetValue(PlainTextDocument.StateProperty)?.Close();
                document.GetValue(SettingsJsonEditor.StateProperty)?.Close();
                document.GetValue(TableDesignerDocument.StateProperty)?.Close();
                if (document.Content is OptionsDocumentView optionsView)
                    optionsView.Close();
                if (document.Content is ObjectExplorerDetailsView detailsView)
                    detailsView.Close();
                if (document.Content is EditRowsDocumentView editRows)
                    editRows.Close();
            }
            foreach (var root in Explorer.Roots.ToArray())
            {
                if (root.Connection is { } connection)
                    _ = DisposeQuietlyAsync(connection);
            }
            if (ephemeralSettingsDirectory != null)
            {
                try
                {
                    ephemeralSettingsDirectory.Delete(recursive: true);
                }
                catch (IOException)
                {
                }
            }
        };
        Closing += (_, e) =>
        {
            if (e.Cancel)
                return;
            if (!e.IsProgrammatic && HandleUserClosing())
            {
                e.Cancel = true;
                return;
            }
            SaveLayout();
            SaveSession();
        };

        bool HandleUserClosing()
        {
            if (_closeApproved)
                return false;
            if (_closingInProgress || HasBusyDocument())
                return true;
            if (!ShellCloseCoordinator.NeedsConfirmation(BuildCloseEntries()))
                return false;

            Dispatcher.UIThread.Post(() => _ = RequestCloseInternalAsync());
            return true;
        }

        bool HasBusyDocument() =>
            factory.GetOpenDocuments(layout).Any(doc =>
                doc.GetValue(QueryDocument.StateProperty) is { IsSaving: true } or { IsPreparing: true }
                || doc.GetValue(PlainTextDocument.StateProperty) is { IsSaving: true }
                || doc.GetValue(SettingsJsonEditor.StateProperty) is { IsSaving: true }
                || doc.GetValue(TableDesignerDocument.StateProperty) is { IsSaving: true }
                || doc.Content is EditRowsDocumentView { IsCommitting: true });

        IReadOnlyList<CloseDocumentEntry> BuildCloseEntries(Predicate<Document>? include = null)
        {
            var entries = new List<CloseDocumentEntry>();
            if (include == null && Solutions?.UnsavedSolutionEntry() is { } unsavedSolution)
                entries.Add(unsavedSolution);
            foreach (var doc in factory.GetOpenDocuments(layout))
            {
                if (include != null && !include(doc))
                    continue;
                if (doc.GetValue(QueryDocument.StateProperty) is { } query)
                {
                    entries.Add(new CloseDocumentEntry(
                        language.Format("ModifiedDocumentName", query.FileName),
                        query.RequiresSavePrompt,
                        query.IsExecuting,
                        query.ShouldCheckOpenTransactions,
                        SaveAsync: () => query.SaveAsync(),
                        ConfirmCancelExecutionAsync: () => query.ConfirmCancelExecutionForExitAsync(() => factory.SetActiveDockable(doc)),
                        ResolveOpenTransactionsAsync: () => query.ResolveOpenTransactionsForExitAsync(() => factory.SetActiveDockable(doc))));
                }
                else if (doc.GetValue(PlainTextDocument.StateProperty) is { } textDoc)
                {
                    entries.Add(new CloseDocumentEntry(
                        language.Format("ModifiedDocumentName", textDoc.FileName),
                        doc.IsModified,
                        IsExecuting: false,
                        ShouldCheckOpenTransactions: false,
                        SaveAsync: () => textDoc.SaveAsync()));
                }
                else if (doc.GetValue(TableDesignerDocument.StateProperty) is { } tableDesigner)
                {
                    entries.Add(new CloseDocumentEntry(
                        tableDesigner.SavePromptItem,
                        doc.IsModified,
                        IsExecuting: false,
                        ShouldCheckOpenTransactions: false,
                        SaveAsync: () => tableDesigner.SaveAsync()));
                }
                else if (doc.GetValue(SettingsJsonEditor.StateProperty) is { } jsonEditor)
                {
                    entries.Add(new CloseDocumentEntry(
                        language.Format("ModifiedDocumentName", doc.Title ?? Path.GetFileName(optionsSettings.FilePath)),
                        doc.IsModified,
                        IsExecuting: false,
                        ShouldCheckOpenTransactions: false,
                        SaveAsync: () => jsonEditor.SaveAsync()));
                }
                else if (doc.Content is EditRowsDocumentView editRows)
                {
                    entries.Add(new CloseDocumentEntry(
                        language.Format("ModifiedDocumentName", doc.Title ?? language["EditRowsCommitErrorTitle"]),
                        editRows.PrepareToClose(),
                        IsExecuting: false,
                        ShouldCheckOpenTransactions: false,
                        SaveAsync: () => editRows.CommitPendingEditAsync()));
                }
            }
            return entries;
        }

        async Task<bool> RequestCloseInternalAsync()
        {
            if (_closeApproved)
                return true;
            if (_closingInProgress || HasBusyDocument())
                return false;

            var entries = BuildCloseEntries();
            if (!ShellCloseCoordinator.NeedsConfirmation(entries))
            {
                _closeApproved = true;
                Close();
                return true;
            }

            _closingInProgress = true;
            try
            {
                var confirmed = await ShellCloseCoordinator.ConfirmCloseAsync(entries, async modifiedItems =>
                {
                    var choice = await new SaveChangesDialog(language, modifiedItems)
                        .ShowDialog<SaveChangesChoice>(this);
                    return choice switch
                    {
                        SaveChangesChoice.Save => SaveChangesDecision.Save,
                        SaveChangesChoice.Discard => SaveChangesDecision.Discard,
                        _ => SaveChangesDecision.Cancel
                    };
                });
                if (!confirmed)
                    return false;

                _closeApproved = true;
                Close();
                return true;
            }
            finally
            {
                _closingInProgress = false;
            }
        }

        void SaveLayout()
        {
            if (store == null)
                return;
            try
            {
                store.Save(CaptureDockLayout());
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine(language.Format("LayoutSaveError", ex.Message));
            }
        }

        string CaptureDockLayout()
        {
            factory.HidePreviewingDockables(layout);
            foreach (var floating in layout.Windows ?? [])
                floating.Save();
            return factory.Serialize(layout);
        }

        async Task ShowNamedLayoutDialogAsync(bool manage)
        {
            try
            {
                var original = namedLayouts.Read();
                var dialog = manage
                    ? NamedLayoutDialogs.CreateManage(language, original, SaveCollection)
                    : NamedLayoutDialogs.CreateSave(language, SaveCurrentLayout);
                dialog.RequestedThemeVariant = ActualThemeVariant;
                await dialog.ShowDialog(this);

                string? SaveCurrentLayout(string name)
                {
                    if (NamedWindowLayouts.ValidateName(name, original) is { } validation)
                        return validation;
                    var toolbars = new WindowToolbarLayout(toolbar.Placement, toolbar.ToolbarVisible,
                        sqlEditorBar.Placement, sqlEditorBar.VisibilityOverride, textEditorBar.IsVisible);
                    try
                    {
                        return SaveCollection([.. original, new NamedWindowLayout(name, CaptureDockLayout(), toolbars)]);
                    }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
                    {
                        Console.Error.WriteLine(language.Format("LayoutSaveError", error.Message));
                        return "NamedLayoutWriteError";
                    }
                }

                string? SaveCollection(IReadOnlyList<NamedWindowLayout> updated)
                {
                    try
                    {
                        if (!namedLayouts.TryReplace(original, updated))
                            return "NamedLayoutConcurrentChange";
                        menuBar.SetSavedWindowLayouts(updated);
                        return null;
                    }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                    {
                        Console.Error.WriteLine(language.Format("LayoutSaveError", error.Message));
                        return "NamedLayoutWriteError";
                    }
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                await new ErrorDialog(language[manage ? "ManageWindowLayouts" : "SaveWindowLayout"],
                    language["NamedLayoutReadError"], [new OperationError(error.Message)]).ShowDialog(this);
            }
        }

        async Task ApplySavedWindowLayoutAsync(string name)
        {
            try
            {
                var layoutToApply = namedLayouts.Read().FirstOrDefault(
                    entry => string.Equals(entry.Name, name, StringComparison.OrdinalIgnoreCase));
                if (layoutToApply != null)
                    await ChangeWindowLayoutAsync(layoutToApply);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException
                or InvalidDataException or InvalidOperationException)
            {
                await new ErrorDialog(language["ApplyWindowLayoutMenu"], language["NamedLayoutApplyError"],
                    [new OperationError(error.Message)]).ShowDialog(this);
            }
        }

        async Task ChangeWindowLayoutAsync(NamedWindowLayout? saved)
        {
            if (changingLayout)
                return;

            changingLayout = true;
            try
            {
                var confirmed = optionsSettings.Get(SettingsStore.SkipLayoutConfirmation) ||
                    (saved == null ? await ConfirmResetWindowLayoutAsync()
                        : await ConfirmYesNoAsync("ApplyWindowLayoutDialog", "ApplyWindowLayoutMenu", "NamedLayoutApplyConfirm",
                            "ResetWindowLayoutYes", "ResetWindowLayoutNo", saved.Name));
                if (!confirmed)
                    return;

                var preferredActive = GetActiveDocument();
                (layout, documents) = saved == null
                    ? factory.ResetLayout(layout, host.Bounds.Width, DetachLayout, preferredActive)
                    : factory.ApplySavedLayout(layout, saved.Dock, DetachLayout, preferredActive);
                SyncTrackedDocumentDocks();
                host.Layout = layout;
                if (saved is { Toolbars: { } toolbars })
                {
                    toolbar.ApplyLayout(toolbars.StandardPlacement, toolbars.StandardVisible);
                    sqlEditorBar.ApplyLayout(toolbars.SqlEditorPlacement, toolbars.SqlEditorVisibilityOverride);
                    textEditorBar.ApplyLayout(toolbars.TextEditorVisible);
                }
                else
                {
                    toolbar.ResetLayout();
                    sqlEditorBar.ResetLayout();
                    textEditorBar.ResetLayout();
                    store?.Reset();
                }
                UpdateTitle();
                Commands.Refresh();
                SaveLayout();
            }
            finally
            {
                changingLayout = false;
            }

            void DetachLayout()
            {
                foreach (var tracked in trackedDocumentDocks.ToArray())
                    tracked.PropertyChanged -= DocumentSelectionChanged;
                trackedDocumentDocks.Clear();
                host.Layout = null;
            }
        }

        Task<bool> ConfirmResetWindowLayoutAsync() =>
            ConfirmYesNoAsync("ResetWindowLayoutDialog", "ResetWindowLayout", "ResetWindowLayoutConfirm",
                "ResetWindowLayoutYes", "ResetWindowLayoutNo");

        Task<bool> ConfirmYesNoAsync(string name, string titleKey, string messageKey,
            string yesKey, string noKey, string? path = null)
        {
            var message = new TextBlock { TextWrapping = Avalonia.Media.TextWrapping.Wrap };
            var messageBinding = LocExtension.Bind(language, messageKey);
            if (path != null)
                messageBinding.Converter = new FuncValueConverter<string, string>(template =>
                    string.Format(CultureInfo.InvariantCulture, template!, path));
            message.Bind(TextBlock.TextProperty, messageBinding);
            var yes = new Button
            {
                Name = "Yes",
                MinWidth = 80,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                IsDefault = true
            };
            yes.Classes.Add("accent");
            yes.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, yesKey));
            var no = new Button
            {
                Name = "No",
                MinWidth = 80,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                IsCancel = true
            };
            no.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, noKey));
            var dialog = new Window
            {
                Name = name,
                Width = 420,
                SizeToContent = SizeToContent.Height,
                CanResize = false,
                ShowInTaskbar = false,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Content = new StackPanel
                {
                    Margin = new Thickness(16),
                    Spacing = 16,
                    Children =
                    {
                        message,
                        new StackPanel
                        {
                            Orientation = Avalonia.Layout.Orientation.Horizontal,
                            HorizontalAlignment = HorizontalAlignment.Right,
                            Spacing = 8,
                            Children = { yes, no }
                        }
                    }
                }
            };
            dialog.Bind(TitleProperty, LocExtension.Bind(language, titleKey));
            yes.Click += (_, _) => dialog.Close(true);
            no.Click += (_, _) => dialog.Close(false);
            return dialog.ShowDialog<bool>(this);
        }

        void RegisterHelpLink(string command, string address)
        {
            var uri = new Uri(address);
            Commands.Global.Register(command, async () =>
            {
                if (OpenHelpLink is { } open)
                    await open(uri);
                else
                    await Launcher.LaunchUriAsync(uri);
            });
        }

        async void OpenConnectMenu() => await ShowConnectDialog();

        async void ClearEntraCache()
        {
            try
            {
                await entra.ClearAsync();
            }
            catch (EntraSignInException error)
            {
                var failure = new ErrorDialog(language["ClearEntraCache"],
                    language["ConnectionEntraCacheError"], OperationErrors.Capture(error));
                await failure.ShowDialog(this);
            }
        }

        void ExplorerStateChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args) =>
            Commands.Refresh();

        void DisconnectExplorerServer()
        {
            var disconnected = Explorer.DisconnectSelected();
            if (disconnected != null)
                _ = DisposeQuietlyAsync(disconnected);
            Commands.Refresh();
        }

        async void RefreshExplorerNode()
        {
            if (Explorer.SelectedNode is not { } node)
                return;
            await Explorer.RefreshNodeAsync(node);
        }

        async void OpenFilterSettingsDialog()
        {
            if (Explorer.SelectedNode is not { SupportsFiltering: true } node)
                return;

            var serverName = node.ServerRoot.Connection?.Facts.Server ?? string.Empty;
            var dialog = new FilterSettingsDialog(language, serverName, node.DatabaseName, node.FolderKind, node.Filter);
            var filter = ShowFilterSettingsDialog != null
                ? await ShowFilterSettingsDialog(dialog)
                : await dialog.ShowDialog<ObjectExplorerFolderFilter?>(this);
            if (filter is null)
                return;

            await Explorer.ApplyFilterAsync(node, filter);
            Commands.Refresh();
        }

        async void RemoveExplorerFilter()
        {
            if (Explorer.SelectedNode is not { SupportsFiltering: true, IsFiltered: true } node)
                return;

            await Explorer.ClearFilterAsync(node);
            Commands.Refresh();
        }

        bool CanSelectTopRows() =>
            Explorer.SelectedNode is { FolderKind: ObjectExplorerFolderKind.Table or ObjectExplorerFolderKind.View, ObjectName: { Length: > 0 } };

        bool CanOpenNewDatabase() =>
            Explorer.SelectedNode is { FolderKind: ObjectExplorerFolderKind.Databases or ObjectExplorerFolderKind.Database } node &&
            node.ServerRoot.Connection is not null;

        void OpenNewDatabaseDialog()
        {
            if (Explorer.SelectedNode is not { FolderKind: ObjectExplorerFolderKind.Databases or ObjectExplorerFolderKind.Database } node ||
                node.ServerRoot.Connection is not { } serverConnection)
                return;

            var serverRoot = node.ServerRoot;
            var facts = serverConnection.Facts;

            var dialog = NewDatabaseDialog.Create(
                language,
                facts.Server,
                facts.Login,
                openSession: token =>
                {
                    if (OpenNewDatabaseSession is { } customOpen)
                        return customOpen(serverRoot, token);
                    if (serverConnection is IServerSession serverSession)
                        return serverSession.OpenNewDatabaseSessionAsync(token);
                    throw new NotSupportedException(language["NewQueryConnectError"]);
                },
                onCreated: databaseName => _ = Explorer.RefreshAndSelectDatabaseAsync(serverRoot, databaseName),
                settings: optionsSettings);

            dialog.OpenScriptInQueryWindow = async (sql, token) =>
            {
                IQuerySession? session = null;
                if (serverConnection is IServerSession serverSession)
                    session = await serverSession.OpenQuerySessionAsync(token);
                await OpenScriptQueryAsync(sql, session);
            };

            dialog.Show(this);
        }

        bool CanOpenNewLogin() => Explorer.SelectedNode?.ServerRoot.Connection is not null;

        // DLG-007 §7.1: Logins ▸ New Login..., Security ▸ New ▸ Login..., or login ▸ Properties.
        void OpenLoginDialog(string? loginName)
        {
            if (Explorer.SelectedNode is not { } node ||
                node.ServerRoot.Connection is not { } serverConnection)
                return;

            var serverRoot = node.ServerRoot;
            var facts = serverConnection.Facts;
            var serverName = !string.IsNullOrWhiteSpace(facts.Server) ? facts.Server : serverRoot.BaseText;
            var dialog = LoginDialog.Create(
                language,
                serverName,
                facts.Login,
                loginName,
                openSession: token =>
                {
                    if (OpenLoginSession is { } customOpen)
                        return customOpen(serverRoot, loginName, token);
                    if (serverConnection is IServerSession serverSession)
                        return serverSession.OpenLoginSessionAsync(loginName, token);
                    throw new NotSupportedException(language["NewQueryConnectError"]);
                },
                onApplied: name => _ = Explorer.RefreshAndSelectLoginAsync(serverRoot, name));

            dialog.OpenScriptInQueryWindow = async (sql, token) =>
            {
                IQuerySession? session = null;
                if (serverConnection is IServerSession serverSession)
                    session = await serverSession.OpenQuerySessionAsync(token);
                await OpenScriptQueryAsync(sql, session);
            };

            dialog.Show(this);
        }

        void RegisterMaintenance(string commandName, string labelKey, ObjectExplorerMaintenanceAction action, bool allIndexes = false)
        {
            Commands.Global.Register(commandName,
                () => _ = OpenMaintenanceDialogAsync(labelKey, action, allIndexes),
                () => !maintenanceDialogOpen && Explorer.SelectedNode?.ServerRoot.Connection != null &&
                    ObjectExplorerMaintenanceTarget.TryResolve(Explorer.SelectedNode, action, allIndexes) != null);
        }

        async Task OpenMaintenanceDialogAsync(string labelKey, ObjectExplorerMaintenanceAction action, bool allIndexes)
        {
            if (maintenanceDialogOpen || Explorer.SelectedNode is not { } node ||
                ObjectExplorerMaintenanceTarget.TryResolve(node, action, allIndexes) is not { } target)
            {
                return;
            }

            maintenanceDialogOpen = true;
            Commands.Refresh();
            try
            {
                Exception? failure = null;
                var label = language[labelKey];
                var dialog = new ObjectExplorerMaintenanceDialog(language, label, target,
                    confirm: target.TriggerSchema is null, async token =>
                    {
                        try
                        {
                            await Explorer.MaintainObjectAsync(node, action, allIndexes, token);
                        }
                        catch (OperationCanceledException) when (token.IsCancellationRequested)
                        {
                        }
                        catch (Exception error) when (error is DbException or InvalidOperationException
                            or NotSupportedException or CertificateValidationException
                            or EntraSignInException or KerberosAuthenticationException or IOException)
                        {
                            failure = error;
                        }
                    })
                {
                    RequestedThemeVariant = RequestedThemeVariant
                };
                await dialog.ShowDialog(this);
                if (failure is not null)
                {
                    await new ErrorDialog(label, language["ObjectExplorerMaintenanceError"],
                        OperationErrors.Capture(failure)).ShowDialog(this);
                }
            }
            finally
            {
                maintenanceDialogOpen = false;
                Commands.Refresh();
            }
        }

        bool CanTakeSelectedDatabaseOffline() =>
            !_changingDatabaseAvailability &&
            ObjectExplorerDatabaseAvailability.CanTakeOffline(Explorer.SelectedNode);

        async Task TakeSelectedDatabaseOfflineAsync()
        {
            if (_changingDatabaseAvailability ||
                Explorer.SelectedNode is not { } node ||
                !ObjectExplorerDatabaseAvailability.CanTakeOffline(node) ||
                ObjectExplorerDatabaseAvailability.ResolveDatabaseName(node) is not { } databaseName)
            {
                return;
            }

            var confirmDialog = new TakeOfflineConfirmDialog(language, databaseName)
            {
                RequestedThemeVariant = RequestedThemeVariant
            };
            var confirmation = await confirmDialog.ShowDialog<TakeOfflineConfirmation?>(this);
            if (confirmation is null)
                return;

            _changingDatabaseAvailability = true;
            Commands.Refresh();
            try
            {
                await Explorer.TakeDatabaseOfflineAsync(node, confirmation.DropActiveConnections);
            }
            catch (Exception error) when (error is DbException or InvalidOperationException
                or NotSupportedException or CertificateValidationException
                or EntraSignInException or KerberosAuthenticationException or IOException)
            {
                await new ErrorDialog(
                    language["ObjectExplorerTakeOfflineErrorTitle"],
                    language.Format("ObjectExplorerTakeOfflineErrorHeading", databaseName),
                    OperationErrors.Capture(error)).ShowDialog(this);
            }
            finally
            {
                _changingDatabaseAvailability = false;
                Commands.Refresh();
            }
        }

        bool CanBringSelectedDatabaseOnline() =>
            !_changingDatabaseAvailability &&
            ObjectExplorerDatabaseAvailability.CanBringOnline(Explorer.SelectedNode);

        async Task BringSelectedDatabaseOnlineAsync()
        {
            if (_changingDatabaseAvailability ||
                Explorer.SelectedNode is not { } node ||
                !ObjectExplorerDatabaseAvailability.CanBringOnline(node) ||
                ObjectExplorerDatabaseAvailability.ResolveDatabaseName(node) is not { } databaseName)
            {
                return;
            }

            _changingDatabaseAvailability = true;
            Commands.Refresh();
            try
            {
                await Explorer.BringDatabaseOnlineAsync(node);
            }
            catch (Exception error) when (error is DbException or InvalidOperationException
                or NotSupportedException or CertificateValidationException
                or EntraSignInException or KerberosAuthenticationException or IOException)
            {
                await new ErrorDialog(
                    language["ObjectExplorerBringOnlineErrorTitle"],
                    language.Format("ObjectExplorerBringOnlineErrorHeading", databaseName),
                    OperationErrors.Capture(error)).ShowDialog(this);
            }
            finally
            {
                _changingDatabaseAvailability = false;
                Commands.Refresh();
            }
        }

        bool CanOpenFlatFileImport() =>
            FlatFileImport.CanOpen(Explorer.SelectedNode) &&
            Explorer.SelectedNode?.ServerRoot.Connection is IServerSession;

        void OpenFlatFileImport()
        {
            if (Explorer.SelectedNode is not { } node || !CanOpenFlatFileImport() ||
                node.ServerRoot.Connection is not IServerSession session ||
                ObjectExplorerDatabaseAvailability.ResolveDatabaseName(node) is not { } database)
                return;

            var wizard = FlatFileImportWizard.Create(language, session.Facts.Server, database,
                session.CreateFlatFileCatalog(database), optionsSettings, PickFlatFile,
                () => RefreshTablesFolder(node.ServerRoot, database));
            wizard.RequestedThemeVariant = RequestedThemeVariant;
            _ = wizard.ShowDialog(this);
        }

        // P2-012 §6: Databases / System Databases ▸ Restore Database...; database ▸ Tasks ▸ Restore ▸ Database....
        bool CanOpenRestoreDatabase() =>
            Explorer.SelectedNode is { } node &&
            node.FolderKind is ObjectExplorerFolderKind.Databases or ObjectExplorerFolderKind.SystemDatabases
                or ObjectExplorerFolderKind.Database &&
            (OpenRestoreDatabaseSession is not null || node.ServerRoot.Connection is ObjectExplorerSession);

        void OpenRestoreDatabaseDialog()
        {
            if (!CanOpenRestoreDatabase() || Explorer.SelectedNode is not { } node ||
                node.ServerRoot.Connection is not { } serverConnection)
                return;

            var serverRoot = node.ServerRoot;
            var facts = serverConnection.Facts;
            var databaseName = node.FolderKind == ObjectExplorerFolderKind.Database
                ? ObjectExplorerDatabaseAvailability.ResolveDatabaseName(node)
                : null;
            var dialog = RestoreDatabaseDialog.Create(
                language,
                facts.Server,
                facts.Login,
                databaseName,
                openSession: token =>
                {
                    if (OpenRestoreDatabaseSession is { } customOpen)
                        return customOpen(serverRoot, token);
                    if (serverConnection is ObjectExplorerSession explorerSession)
                        return SqlRestoreDatabaseSession.OpenAsync(explorerSession, token);
                    throw new NotSupportedException(language["NewQueryConnectError"]);
                },
                onRestored: restored => _ = Explorer.RefreshAndSelectDatabaseAsync(serverRoot, restored));
            dialog.OpenScriptInQueryWindow = async (sql, token) =>
            {
                IQuerySession? session = null;
                if (serverConnection is IServerSession serverSession)
                    session = await serverSession.OpenQuerySessionAsync(token);
                await OpenScriptQueryAsync(sql, session);
            };
            dialog.Show(this);
        }

        bool CanOpenImportExportWizard(ImportExportDirection direction) =>
            (direction == ImportExportDirection.Import
                ? ImportExportWizard.CanImport(Explorer.SelectedNode)
                : ImportExportWizard.CanExport(Explorer.SelectedNode)) &&
            Explorer.SelectedNode?.ServerRoot.Connection is not null;

        void OpenImportExportWizard(ImportExportDirection direction)
        {
            if (Explorer.SelectedNode is not { } node || !CanOpenImportExportWizard(direction) ||
                node.ServerRoot.Connection is not { } connection ||
                ObjectExplorerDatabaseAvailability.ResolveDatabaseName(node) is not { } database)
                return;

            var server = !string.IsNullOrWhiteSpace(connection.Profile.Server)
                ? connection.Profile.Server
                : connection.Facts.Server;
            var origin = new ImportExportOrigin(direction, connection.Profile, server, database);
            var wizard = ImportExportDataWizard.Create(language, optionsSettings, origin,
                ListImportExportDatabases ?? ((options, password, token) =>
                    SqlConnections.BrowseDatabasesAsync(ImportExportOpener(connection, options, password), token)),
                OpenImportExportCatalog ?? ((options, password) =>
                    new SqlImportExportCatalog(options.Database, ImportExportOpener(connection, options, password))),
                PickFlatFile, PickSaveFile);
            wizard.RequestedThemeVariant = RequestedThemeVariant;
            _ = wizard.ShowDialog(this);
        }

        Func<CancellationToken, Task<Microsoft.Data.SqlClient.SqlConnection>> ImportExportOpener(IObjectExplorerConnection connection,
            ImportExportServerOptions options, string password)
        {
            // P2-010 §4: the preselected server reuses the Object Explorer session's credentials.
            if (connection is IServerSession session && options.MatchesProfile(connection.Profile) && password.Length == 0)
                return session.OpenScriptingConnectionAsync;

            var origin = connection.Profile;
            var profile = new ConnectionProfile(options.Server, options.Login)
            {
                Authentication = options.Authentication,
                Encryption = origin.Encryption,
                TrustServerCertificate = origin.TrustServerCertificate,
                NetworkProtocol = origin.NetworkProtocol,
                ConnectionTimeoutSeconds = origin.ConnectionTimeoutSeconds
            };
            return Opener(profile, password, _ => Task.CompletedTask);
        }

        bool CanGenerateScripts() =>
            Explorer.SelectedNode is { FolderKind: ObjectExplorerFolderKind.Database } node &&
            node.ServerRoot.Connection is not null &&
            !ObjectExplorerContextMenuBuilder.IsOfflineDatabase(node);

        void OpenGenerateScriptsWizard()
        {
            if (Explorer.SelectedNode is not { FolderKind: ObjectExplorerFolderKind.Database } node ||
                node.ServerRoot.Connection is not { } serverConnection ||
                ObjectExplorerContextMenuBuilder.IsOfflineDatabase(node))
                return;

            var databaseName = !string.IsNullOrWhiteSpace(node.DatabaseName)
                ? node.DatabaseName
                : !string.IsNullOrWhiteSpace(node.ObjectName)
                    ? node.ObjectName
                    : node.BaseText;
            var serverName = !string.IsNullOrWhiteSpace(serverConnection.Facts.Server)
                ? serverConnection.Facts.Server
                : node.ServerRoot.BaseText;

            IGenerateScriptsObjectCatalog catalog;
            IGenerateScriptsGenerator generator;
            if (CreateGenerateScriptsCatalog is { } customCatalog)
            {
                catalog = customCatalog(node, databaseName);
                generator = CreateGenerateScriptsGenerator?.Invoke(node, databaseName)
                    ?? new SmoGenerateScriptsGenerator(_ => throw new NotSupportedException(language["NewQueryConnectError"]));
            }
            else if (serverConnection is IServerSession serverSession)
            {
                catalog = new SmoGenerateScriptsObjectCatalog(
                    serverSession.OpenScriptingConnectionAsync,
                    databaseName);
                generator = CreateGenerateScriptsGenerator?.Invoke(node, databaseName)
                    ?? new SmoGenerateScriptsGenerator(token => serverSession.OpenScriptingConnectionAsync(databaseName, token));
            }
            else
            {
                return;
            }

            var wizard = GenerateScriptsWizard.Create(
                language,
                optionsSettings,
                serverName,
                databaseName,
                catalog,
                serverConnection.Facts,
                generator,
                // DLG-009 §7 rule 10: a new editor connected to the same server.
                openInQueryWindow: async (sql, token) =>
                {
                    IQuerySession? session = null;
                    if (serverConnection is IServerSession scriptSession)
                        session = await scriptSession.OpenQuerySessionAsync(token);
                    await OpenScriptQueryAsync(sql, session);
                });
            _ = wizard.ShowDialog(this);
        }

        bool CanOpenNodeProperties() => Explorer.SelectedNode != null;

        void OpenServerProperties(ObjectExplorerNode serverRoot, IObjectExplorerConnection serverConnection, bool permissions = false)
        {
            if (_openServerPropertiesDialogs.TryGetValue(serverRoot, out var existing) && existing.IsVisible)
            {
                if (permissions)
                    existing.SelectPage(ServerPropertiesDialog.PermissionsPageIndex);
                existing.Activate();
                return;
            }

            var facts = serverConnection.Facts;
            var serverName = !string.IsNullOrWhiteSpace(facts.Server) ? facts.Server : serverRoot.BaseText;
            var dialog = ServerPropertiesDialog.Create(
                language,
                serverName,
                facts.Login,
                openSession: token =>
                {
                    if (OpenServerPropertiesSession is { } customOpen)
                        return customOpen(serverRoot, token);
                    if (serverConnection is IServerSession serverSession)
                        return serverSession.OpenServerPropertiesSessionAsync(token);
                    throw new NotSupportedException(language["NewQueryConnectError"]);
                },
                optionsSettings);

            _openServerPropertiesDialogs[serverRoot] = dialog;
            dialog.Closed += (_, _) => _openServerPropertiesDialogs.Remove(serverRoot);
            if (permissions)
                dialog.SelectPage(ServerPropertiesDialog.PermissionsPageIndex);
            dialog.Show(this);
        }

        void OpenNodePropertiesDialog()
        {
            if (Explorer.SelectedNode is not { } node)
                return;

            if (node.FolderKind == ObjectExplorerFolderKind.Server && node.ServerRoot.Connection is { } serverConnection)
            {
                OpenServerProperties(node.ServerRoot, serverConnection);
                return;
            }

            if (node.FolderKind == ObjectExplorerFolderKind.Database &&
                node.ServerRoot.Connection is { } dbServerConnection)
            {
                var databaseName = !string.IsNullOrWhiteSpace(node.DatabaseName)
                    ? node.DatabaseName
                    : !string.IsNullOrWhiteSpace(node.ObjectName)
                        ? node.ObjectName
                        : node.BaseText;
                if (!string.IsNullOrWhiteSpace(databaseName))
                {
                    if (_openDatabasePropertiesDialogs.TryGetValue(node, out var existingDb) && existingDb.IsVisible)
                    {
                        existingDb.Activate();
                        return;
                    }

                    var serverRoot = node.ServerRoot;
                    var facts = dbServerConnection.Facts;
                    var serverName = !string.IsNullOrWhiteSpace(facts.Server) ? facts.Server : serverRoot.BaseText;
                    var dialog = DatabasePropertiesDialog.Create(
                        language,
                        serverName,
                        facts.Login,
                        databaseName,
                        openSession: token =>
                        {
                            if (OpenDatabasePropertiesSession is { } customOpen)
                                return customOpen(node, databaseName, token);
                            if (dbServerConnection is IServerSession serverSession)
                                return serverSession.OpenDatabasePropertiesSessionAsync(databaseName, token);
                            throw new NotSupportedException(language["NewQueryConnectError"]);
                        },
                        optionsSettings,
                        onApplied: () => _ = Explorer.RefreshAndSelectDatabaseAsync(serverRoot, databaseName),
                        showServerPermissions: () => OpenServerProperties(serverRoot, dbServerConnection, permissions: true));

                    dialog.OpenScriptInQueryWindow = async (sql, token) =>
                    {
                        IQuerySession? session = null;
                        if (dbServerConnection is IServerSession serverSession)
                            session = await serverSession.OpenQuerySessionAsync(token);
                        await OpenScriptQueryAsync(sql, session);
                    };

                    _openDatabasePropertiesDialogs[node] = dialog;
                    dialog.Closed += (_, _) => _openDatabasePropertiesDialogs.Remove(node);
                    dialog.Show(this);
                    return;
                }
            }

            if (TablePropertiesModel.IsTableNode(node.Kind) &&
                node.ServerRoot.Connection is { } tableServerConnection)
            {
                string? databaseName = null;
                for (var current = node; current is not null; current = current.Parent)
                {
                    if (!string.IsNullOrWhiteSpace(current.DatabaseName))
                    {
                        databaseName = current.DatabaseName;
                        break;
                    }
                }

                var tableName = !string.IsNullOrWhiteSpace(node.ObjectName) ? node.ObjectName : node.BaseText;
                var schemaName = !string.IsNullOrWhiteSpace(node.SchemaName) ? node.SchemaName : "dbo";
                if (!string.IsNullOrWhiteSpace(databaseName) && !string.IsNullOrWhiteSpace(tableName))
                {
                    if (_openTablePropertiesDialogs.TryGetValue(node, out var existingTable) && existingTable.IsVisible)
                    {
                        existingTable.Activate();
                        return;
                    }

                    var serverRoot = node.ServerRoot;
                    var facts = tableServerConnection.Facts;
                    var serverName = !string.IsNullOrWhiteSpace(facts.Server) ? facts.Server : serverRoot.BaseText;
                    var dialog = TablePropertiesDialog.Create(
                        language,
                        serverName,
                        facts.Login,
                        tableName,
                        openSession: token =>
                        {
                            if (OpenTablePropertiesSession is { } customOpen)
                                return customOpen(node, databaseName, schemaName, tableName, token);
                            if (tableServerConnection is IServerSession serverSession)
                                return serverSession.OpenTablePropertiesSessionAsync(databaseName, schemaName, tableName, token);
                            throw new NotSupportedException(language["NewQueryConnectError"]);
                        },
                        optionsSettings);

                    dialog.OpenScriptInQueryWindow = async (sql, token) =>
                    {
                        IQuerySession? session = null;
                        if (tableServerConnection is IServerSession serverSession)
                            session = await serverSession.OpenQuerySessionAsync(databaseName, token);
                        await OpenScriptQueryAsync(sql, session);
                    };

                    _openTablePropertiesDialogs[node] = dialog;
                    dialog.Closed += (_, _) => _openTablePropertiesDialogs.Remove(node);
                    dialog.Show(this);
                    return;
                }
            }

            if (node.Kind is ObjectExplorerNodeKind.Login or ObjectExplorerNodeKind.DisabledLogin &&
                node.ServerRoot.Connection is not null &&
                !string.IsNullOrWhiteSpace(node.ObjectName))
            {
                OpenLoginDialog(node.ObjectName);
                return;
            }

            var fallbackDialog = ObjectPropertiesDialog.Create(language, node, optionsSettings);
            fallbackDialog.Show(this);
        }

        bool CanDeleteSelectedNode() =>
            Explorer.SelectedNode is { } node &&
            node.ServerRoot.Connection is not null &&
            DeleteObjectModel.CanDelete(node);

        void OpenDeleteObjectDialogForSelectedNode()
        {
            if (Explorer.SelectedNode is { } node)
                OpenDeleteObjectDialog([node]);
        }

        bool CanViewDependenciesForSelectedNode() =>
            Explorer.SelectedNode is { } node &&
            node.ServerRoot.Connection is not null &&
            DeleteObjectModel.TryFromNode(node) is { SupportsDependencies: true };

        void OpenViewDependenciesForSelectedNode()
        {
            if (Explorer.SelectedNode is not { } node ||
                node.ServerRoot.Connection is not { } serverConnection ||
                DeleteObjectModel.TryFromNode(node) is not { SupportsDependencies: true } target)
                return;

            var serverRoot = node.ServerRoot;
            var dependenciesDialog = new ObjectDependenciesDialog(
                language,
                target,
                async (direction, token) =>
                {
                    var taskSession = OpenDeleteObjectSession is { } customOpen
                        ? await customOpen(serverRoot, token)
                        : serverConnection is IServerSession serverSession
                            ? await serverSession.OpenDeleteObjectSessionAsync(token)
                            : throw new NotSupportedException(language["NewQueryConnectError"]);
                    await using var session = taskSession.Connection;
                    return await session.LoadDependenciesAsync(target, direction, token);
                });
            dependenciesDialog.Show(this);
        }

        bool CanViewSelectedErrorLog() =>
            GetTargetDocumentDock() != null &&
            Explorer.SelectedNode is { } node &&
            ErrorLogViewer.GetArchiveNumber(node) is not null &&
            node.ServerRoot.Connection is IServerSession;

        // OE-004 §6.11: View Log opens the selected error log read-only in a document tab with a filter box.
        async Task ViewSelectedErrorLogAsync()
        {
            if (!CanViewSelectedErrorLog() ||
                Explorer.SelectedNode is not { ServerRoot: { Connection: IServerSession session } serverRoot } node ||
                ErrorLogViewer.GetArchiveNumber(node) is not { } archiveNumber)
                return;

            await ViewErrorLogAsync(serverRoot, session, archiveNumber, node.Text);
        }

        async Task ViewErrorLogAsync(ObjectExplorerNode serverRoot, IServerSession session, int archiveNumber, string logName)
        {
            if (factory.GetOpenDocuments(layout).FirstOrDefault(doc =>
                    doc.Content is ErrorLogView open && open.ServerRoot == serverRoot &&
                    open.ArchiveNumber == archiveNumber) is { } existing)
            {
                ActivateDocumentWindow(existing);
                return;
            }

            var serverName = !string.IsNullOrWhiteSpace(session.Facts.Server)
                ? session.Facts.Server : serverRoot.BaseText;
            var view = new ErrorLogView(language, serverRoot, archiveNumber);
            var tab = new Document
            {
                Id = FormattableString.Invariant($"error-log-{++errorLogNumber}"),
                Title = language.Format("ErrorLogTabTitle", serverName, logName),
                Content = view
            };
            tab.SetValue(CaptureTabReopenProperty,
                () => CaptureErrorLogReopen(session.Facts, serverName, archiveNumber, logName));

            using var loading = new CancellationTokenSource();
            factory.DockableClosed += OnTabClosed;
            Closed += OnWindowClosed;
            try
            {
                InsertNewDocument(tab);
                var entries = await session.ReadErrorLogAsync(archiveNumber, loading.Token);
                if (!loading.IsCancellationRequested)
                    view.ShowEntries(entries);
            }
            catch (OperationCanceledException) when (loading.IsCancellationRequested)
            {
            }
            catch (Exception error) when (error is DbException or InvalidOperationException or NotSupportedException
                or CertificateValidationException or IOException)
            {
                if (!loading.IsCancellationRequested)
                    view.ShowError(error.Message);
            }
            finally
            {
                factory.DockableClosed -= OnTabClosed;
                Closed -= OnWindowClosed;
            }

            void OnTabClosed(object? sender, DockableClosedEventArgs args)
            {
                if (args.Dockable == tab)
                    loading.Cancel();
            }

            void OnWindowClosed(object? sender, EventArgs args) => loading.Cancel();
        }

        (ReportDefinition Definition, ObjectExplorerNode Node, IServerSession Session)? FindStandardReportTarget(string? id)
        {
            if (GetTargetDocumentDock() == null || id == null || StandardReportCatalog.Find(id) is not { } definition ||
                Explorer.SelectedNode is not { ServerRoot.Connection: IServerSession session } node)
                return null;
            var matches = definition.Scope == ReportScope.Server
                ? node.FolderKind == ObjectExplorerFolderKind.Server
                : node.FolderKind == ObjectExplorerFolderKind.Database && !string.IsNullOrEmpty(node.DatabaseName);
            return matches ? (definition, node, session) : null;
        }

        // P2-016 §4, §7: each report opens its own document tab and runs on a dedicated connection.
        async Task OpenStandardReportAsync(string? id)
        {
            if (FindStandardReportTarget(id) is not var (definition, node, session))
                return;

            var server = !string.IsNullOrWhiteSpace(session.Facts.Server) ? session.Facts.Server : node.ServerRoot.BaseText;
            var context = new ReportContext(server, definition.Scope == ReportScope.Database ? node.DatabaseName : null);
            var run = RunStandardReport;
            var view = new ReportDocumentView(language, definition, context, token => run != null
                ? run(node, definition, context, token)
                : SqlReportRunner.RunAsync(definition, context, connectionToken => context.Database is { } database
                    ? session.OpenScriptingConnectionAsync(database, connectionToken)
                    : session.OpenScriptingConnectionAsync(connectionToken), token))
            {
                PickSaveFile = options => (PickSaveFile ?? StorageProvider.SaveFilePickerAsync)(options),
                CommandsChanged = Commands.Refresh
            };
            var tab = new Document
            {
                Id = FormattableString.Invariant($"report-{++reportNumber}"),
                Title = view.TabTitle,
                Content = view
            };
            tab.SetValue(CommandScopeProperty, view.Commands);
            tab.SetValue(KeyScopeProperty, KeyBindingScopes.Report);
            view.Updated += () => tab.Title = view.TabTitle;
            factory.DockableClosed += OnTabClosed;
            Closed += OnWindowClosed;
            InsertNewDocument(tab);
            await view.RefreshAsync();

            void OnTabClosed(object? sender, DockableClosedEventArgs args)
            {
                if (args.Dockable != tab)
                    return;
                view.Close();
                factory.DockableClosed -= OnTabClosed;
                Closed -= OnWindowClosed;
            }

            void OnWindowClosed(object? sender, EventArgs args) => view.Close();
        }

        // P2-015 §4, §7.2: one tab per report and database; the report reads Query Store on its own connections.
        async Task OpenQueryStoreReportAsync()
        {
            if (GetTargetDocumentDock() == null ||
                Explorer.SelectedNode is not { ServerRoot.Connection: IServerSession session } node ||
                !QueryStore.CanOpen(node) || QueryStore.GetReport(node) is not { } report)
                return;
            var database = node.DatabaseName!;
            var serverRoot = node.ServerRoot;
            if (factory.GetOpenDocuments(layout).FirstOrDefault(doc =>
                    doc.Content is QueryStoreReportView open && open.ServerRoot == serverRoot &&
                    open.Report.Kind == report.Kind &&
                    string.Equals(open.Database, database, StringComparison.Ordinal)) is { } existing)
            {
                ActivateDocumentWindow(existing);
                return;
            }

            IQueryStoreReportSource source;
            try
            {
                source = session.OpenQueryStoreReportSource(database);
            }
            catch (Exception error) when (error is NotSupportedException or ObjectDisposedException)
            {
                await new ErrorDialog(language[report.LabelKey], language.Format("QueryStoreFailed", error.Message),
                    OperationErrors.Capture(error)).ShowDialog(this);
                return;
            }
            var server = !string.IsNullOrWhiteSpace(session.Facts.Server) ? session.Facts.Server : serverRoot.BaseText;
            var view = new QueryStoreReportView(language, serverRoot, server, database, report, source)
            {
                CommandsChanged = Commands.Refresh
            };
            view.QueryTextRequested += text => _ = OpenQueryStoreTextAsync(session, database, text);
            var tab = new Document
            {
                Id = FormattableString.Invariant($"query-store-report-{++queryStoreReportNumber}"),
                Title = view.TabTitle,
                Content = view
            };
            view.TitleChanged += () => tab.Title = view.TabTitle;
            tab.SetValue(CommandScopeProperty, view.Commands);
            tab.SetValue(KeyScopeProperty, KeyBindingScopes.Report);
            factory.DockableClosed += OnTabClosed;
            Closed += OnWindowClosed;
            InsertNewDocument(tab);
            await view.RefreshAsync();

            void OnTabClosed(object? sender, DockableClosedEventArgs args)
            {
                if (args.Dockable != tab)
                    return;
                view.Close();
                factory.DockableClosed -= OnTabClosed;
                Closed -= OnWindowClosed;
            }

            void OnWindowClosed(object? sender, EventArgs args) => view.Close();
        }

        // P2-015 §5 View query text: a new editor connected to the report's database holds the statement text.
        async Task OpenQueryStoreTextAsync(IServerSession targetSession, string database, string text)
        {
            IQuerySession? querySession = null;
            try
            {
                querySession = await targetSession.OpenQuerySessionAsync(database, CancellationToken.None);
            }
            catch (Exception error) when (error is DbException or InvalidOperationException or NotSupportedException
                or CertificateValidationException or IOException)
            {
                // Fall back to a disconnected editor so the text is still available.
            }
            OpenQuery(querySession, initialText: text);
        }

        Func<Task<bool>> CaptureErrorLogReopen(ServerFacts facts, string serverName, int archiveNumber, string logName) =>
            async () =>
            {
                if (Explorer.FindServerRoot(facts.Server, facts.Login) is not { Connection: IServerSession session } serverRoot)
                    return await ShowRestoreDisconnectedAsync(serverName);

                // The tab opens immediately and displays any read error in its view.
                await ViewErrorLogAsync(serverRoot, session, archiveNumber, logName);
                return true;
            };

        ObjectExplorerNode? ActivityMonitorTarget() =>
            Explorer.SelectedNode?.ServerRoot is { Connection: IActivityMonitorSource } selected ? selected
            : Explorer.Roots.Count(root => root.Connection is IActivityMonitorSource) == 1
                ? Explorer.Roots.Single(root => root.Connection is IActivityMonitorSource) : null;

        // P2-002 §7.1: Ctrl+Alt+A or server ▸ Activity Monitor opens a monitor tab on its own connection.
        // The Jobs folder for View History: the selected Jobs folder, or the parent of the selected job.
        ObjectExplorerNode? JobHistoryTarget() => Explorer.SelectedNode switch
        {
            { ServerRoot.Connection: null } => null,
            { FolderKind: ObjectExplorerFolderKind.Jobs } folder => folder,
            { } job when ObjectExplorerAgent.IsJob(job) => job.Parent,
            _ => null
        };

        async Task<IReadOnlyList<int>> LoadAgentLogArchivesAsync(ObjectExplorerNode serverRoot, IObjectExplorerConnection connection)
        {
            if (ObjectExplorerModel.FindAgentNode(serverRoot) is { } agent &&
                agent.Children.FirstOrDefault(child => child.FolderKind == ObjectExplorerFolderKind.AgentErrorLogs) is { HasCompletedLoad: true } logsFolder)
            {
                return AgentProperties.NormalizeArchiveNumbers(
                    logsFolder.Children.Select(AgentProperties.GetErrorLogArchiveNumber).OfType<int>());
            }
            try
            {
                return await connection.LoadAgentErrorLogArchivesAsync();
            }
            catch (Exception error) when (error is DbException or NotSupportedException or InvalidOperationException)
            {
                return [0];
            }
        }

        async Task<IReadOnlyList<string>> LoadAgentJobNamesAsync(ObjectExplorerNode serverRoot)
        {
            if (ObjectExplorerModel.FindAgentNode(serverRoot) is not { } agent)
                return [];
            if (!agent.HasCompletedLoad)
                await Explorer.ExpandNodeAsync(agent);
            if (agent.Children.FirstOrDefault(child => child.FolderKind == ObjectExplorerFolderKind.Jobs) is not { } jobsFolder)
                return [];
            if (!jobsFolder.HasCompletedLoad)
                await Explorer.ExpandNodeAsync(jobsFolder);
            return jobsFolder.Children.Where(ObjectExplorerAgent.IsJob).Select(job => job.ObjectName!).ToList();
        }

        // P2-013 §4: one Log File Viewer tab per server, titled "Log File Viewer - <server>"; View History on a job
        // checks that job, on the Jobs folder every job.
        async Task OpenJobHistoryAsync()
        {
            var selectedNode = Explorer.SelectedNode;
            if (JobHistoryTarget() is not { } folder || folder.ServerRoot.Connection is not { } connection)
                return;
            if (!folder.HasCompletedLoad)
                await Explorer.ExpandNodeAsync(folder);
            var jobs = folder.Children.Where(ObjectExplorerAgent.IsJob).Select(job => job.ObjectName!).ToList();
            var job = selectedNode is { ObjectName: { } name } && ObjectExplorerAgent.IsJob(selectedNode) ? name : null;
            var serverRoot = folder.ServerRoot;
            if (factory.GetOpenDocuments(layout).FirstOrDefault(doc =>
                    doc.Content is LogFileViewerView open && open.ServerRoot == serverRoot) is { } existing)
            {
                ActivateDocumentWindow(existing);
                var open = (LogFileViewerView)existing.Content!;
                if (job is null)
                {
                    open.SetJobs(jobs, null);
                    await open.RefreshAsync();
                }
                else
                {
                    await open.ShowJobAsync(job);
                }
                return;
            }

            var serverName = !string.IsNullOrWhiteSpace(connection.Facts.Server) ? connection.Facts.Server : serverRoot.BaseText;
            var archives = await LoadAgentLogArchivesAsync(serverRoot, connection);
            var view = new LogFileViewerView(
                language,
                serverRoot,
                (names, token) => connection.LoadAgentJobHistoryAsync(names, token),
                (archive, token) => connection.ReadAgentErrorLogAsync(archive, token),
                serverName);
            view.SetJobs(jobs, job is null ? null : [job]);
            view.SetAgentLogs(archives, []);
            InsertNewDocument(new Document
            {
                Id = FormattableString.Invariant($"log-file-viewer-{++activityMonitorNumber}"),
                Title = language.Format("JobHistoryTabTitle", serverName),
                Content = view
            });
            await view.RefreshAsync();
        }

        // P2-013 §4, §6: View Agent Log on SQL Server Agent ▸ Error Logs ▸ Current / Archive #n opens or reuses
        // the server's Log File Viewer tab with that archive checked.
        async Task OpenAgentErrorLogAsync()
        {
            var selectedNode = Explorer.SelectedNode;
            if (selectedNode is not { ServerRoot.Connection: { } connection } ||
                AgentProperties.GetErrorLogArchiveNumber(selectedNode) is not { } archiveNumber)
                return;
            var serverRoot = selectedNode.ServerRoot;
            var archives = await LoadAgentLogArchivesAsync(serverRoot, connection);
            if (!archives.Contains(archiveNumber))
                archives = AgentProperties.NormalizeArchiveNumbers(archives.Append(archiveNumber));

            if (factory.GetOpenDocuments(layout).FirstOrDefault(doc =>
                    doc.Content is LogFileViewerView open && open.ServerRoot == serverRoot) is { } existing)
            {
                ActivateDocumentWindow(existing);
                var open = (LogFileViewerView)existing.Content!;
                if (!open.AgentLogBoxes.Any(box => Equals(box.Tag, archiveNumber)))
                    open.SetAgentLogs(archives, open.SelectedAgentLogs.Append(archiveNumber).ToArray());
                await open.ShowAgentLogAsync(archiveNumber);
                return;
            }

            var serverName = !string.IsNullOrWhiteSpace(connection.Facts.Server) ? connection.Facts.Server : serverRoot.BaseText;
            var jobs = await LoadAgentJobNamesAsync(serverRoot);
            var view = new LogFileViewerView(
                language,
                serverRoot,
                (names, token) => connection.LoadAgentJobHistoryAsync(names, token),
                (archive, token) => connection.ReadAgentErrorLogAsync(archive, token),
                serverName);
            view.SetJobs(jobs, []);
            view.SetAgentLogs(archives, [archiveNumber]);
            InsertNewDocument(new Document
            {
                Id = FormattableString.Invariant($"log-file-viewer-{++activityMonitorNumber}"),
                Title = language.Format("JobHistoryTabTitle", serverName),
                Content = view
            });
            await view.RefreshAsync();
        }

        async Task OpenActivityMonitorAsync()
        {
            if (GetTargetDocumentDock() == null)
                return;
            if (ActivityMonitorTarget() is null)
            {
                if (!await ShowConnectDialog())
                    return;
            }
            if ((ActivityMonitorTarget() ?? Explorer.Roots.LastOrDefault(root => root.Connection is IActivityMonitorSource))
                is not { Connection: IServerSession session } serverRoot || session is not IActivityMonitorSource source)
                return;

            if (factory.GetOpenDocuments(layout).FirstOrDefault(doc =>
                    doc.Content is ActivityMonitorView open && open.ServerRoot == serverRoot) is { } existing)
            {
                ActivateDocumentWindow(existing);
                return;
            }

            var serverName = !string.IsNullOrWhiteSpace(session.Facts.Server)
                ? session.Facts.Server : serverRoot.BaseText;
            var view = new ActivityMonitorView(language, serverRoot, ActivityMonitorTime);
            var channel = OutputLog.RegisterChannel("activityMonitor", "ActivityMonitorOutputChannel",
                ActivityMonitorLayout.OutputChannel);
            view.Logged += line => OutputLog.WriteLine(channel.Id, line, OutputLogLevelOption.Error);
            view.EditQueryTextRequested += (sql, database) => _ = OpenActivityMonitorQueryAsync(session, sql, database);
            view.ExecutionPlanRequested += plan =>
                OpenExecutionPlanDocument(plan, title: language.Format("ActivityMonitorExecutionPlanTabTitle", serverName));
            var tab = new Document
            {
                Id = FormattableString.Invariant($"activity-monitor-{++activityMonitorNumber}"),
                Title = language.Format("ActivityMonitorTabTitle", serverName),
                Content = view
            };
            factory.DockableClosed += OnTabClosed;
            Closed += OnWindowClosed;
            InsertNewDocument(tab);
            try
            {
                await view.StartAsync(await source.OpenActivityMonitorSessionAsync());
            }
            catch (Exception error) when (error is DbException or InvalidOperationException or NotSupportedException
                or CertificateValidationException or IOException)
            {
                view.ShowError(error.Message);
            }

            void OnTabClosed(object? sender, DockableClosedEventArgs args)
            {
                if (args.Dockable != tab)
                    return;
                factory.DockableClosed -= OnTabClosed;
                Closed -= OnWindowClosed;
                _ = view.CloseAsync().AsTask();
            }

            void OnWindowClosed(object? sender, EventArgs args)
            {
                factory.DockableClosed -= OnTabClosed;
                Closed -= OnWindowClosed;
                _ = view.CloseAsync().AsTask();
            }

            async Task OpenActivityMonitorQueryAsync(IServerSession targetSession, string sql, string database)
            {
                IQuerySession? querySession = null;
                try
                {
                    querySession = !string.IsNullOrWhiteSpace(database)
                        ? await targetSession.OpenQuerySessionAsync(database, CancellationToken.None)
                        : await targetSession.OpenQuerySessionAsync(CancellationToken.None);
                }
                catch (Exception error) when (error is DbException or InvalidOperationException or NotSupportedException
                    or CertificateValidationException or IOException)
                {
                    // Fall back to a disconnected query tab so the SQL text is still editable.
                }
                OpenQuery(querySession, initialText: sql);
            }
        }

        // P2-013 §4: one Job Activity Monitor tab per server, titled "Job Activity Monitor - <server>".
        void OpenJobActivityMonitor()
        {
            if (Explorer.SelectedNode is not { FolderKind: ObjectExplorerFolderKind.JobActivityMonitor } node ||
                node.ServerRoot.Connection is not { } connection)
                return;
            var serverRoot = node.ServerRoot;
            if (factory.GetOpenDocuments(layout).FirstOrDefault(doc =>
                    doc.Content is JobActivityMonitorView open && open.ServerRoot == serverRoot) is { } existing)
            {
                ActivateDocumentWindow(existing);
                return;
            }

            var serverName = AgentServerName(connection, serverRoot);
            var view = new JobActivityMonitorView(language, serverRoot, token => connection.LoadAgentJobActivityAsync(token));
            view.ActionRequested += (action, row) => RunJobActivityActionAsync(language, view, connection, serverName, action, row);
            InsertNewDocument(new Document
            {
                Id = FormattableString.Invariant($"job-activity-monitor-{++activityMonitorNumber}"),
                Title = language.Format("JobActivityTabTitle", serverName),
                Content = view
            });
            _ = view.RefreshAsync();
        }

        bool CanModifySelectedObject() =>
            Explorer.SelectedNode is { } node && ObjectExplorerContextMenuBuilder.CanModifyViaAlterScript(node);

        async Task ModifySelectedObjectAsync()
        {
            if (Explorer.SelectedNode is not { } node ||
                !ObjectExplorerContextMenuBuilder.CanModifyViaAlterScript(node) ||
                ScriptAsMenuBuilder.TryCreateRequest(node) is not { } request)
            {
                return;
            }

            await ExecuteScriptAsAsync(node, request, ScriptAsAction.Alter, ScriptAsTarget.NewQueryEditorWindow);
        }

        void RegisterNewObjectTemplateCommand(string commandName)
        {
            Commands.Global.Register(
                commandName,
                () => _ = OpenNewObjectTemplateAsync(commandName),
                () => Explorer.SelectedNode?.ServerRoot.Connection != null);
        }

        async Task OpenNewObjectTemplateAsync(string commandName)
        {
            if (Explorer.SelectedNode is not { } node || documents == null)
                return;

            var scriptSettings = ScriptingSettings.FromSettings(optionsSettings);
            var request = ObjectExplorerNewObjectTemplates.TryCreateOpenRequest(commandName, node, scriptSettings);
            if (request == null)
                return;

            IQuerySession? session = null;
            if (node.ServerRoot.Connection is IServerSession serverSession)
            {
                try
                {
                    session = !request.IsServerScoped && !string.IsNullOrWhiteSpace(request.DatabaseName)
                        ? await serverSession.OpenQuerySessionAsync(request.DatabaseName, CancellationToken.None)
                        : await serverSession.OpenQuerySessionAsync(CancellationToken.None);
                }
                catch (Exception error) when (error is DbException or CertificateValidationException
                    or EntraSignInException or KerberosAuthenticationException or InvalidOperationException or IOException)
                {
                    await new ErrorDialog(
                        language["ObjectExplorer"],
                        language["NewQueryConnectError"],
                        OperationErrors.Capture(error)).ShowDialog(this);
                    return;
                }
            }
            else if (!OpenDisconnectedNewQuery)
            {
                await new ErrorDialog(
                    language["ObjectExplorer"],
                    language["NewQueryConnectError"],
                    [new OperationError(language["NewQueryConnectError"])]).ShowDialog(this);
                return;
            }

            OpenQuery(session, initialText: request.Sql);
        }

        // OE-007 §4, §7, §9: opens a new connected editor on the object's server and database,
        // inserts the generated SELECT script (unsaved, not marked modified), and executes it at once.
        async Task SelectTopRowsForSelectedNodeAsync()
        {
            if (documents == null
                || Explorer.SelectedNode is not { FolderKind: ObjectExplorerFolderKind.Table or ObjectExplorerFolderKind.View, ObjectName: { Length: > 0 } } node)
                return;

            IReadOnlyList<string>? columns = null;
            var connection = node.ServerRoot.Connection;
            if (connection != null)
            {
                try
                {
                    columns = await connection.LoadColumnNamesAsync(node, CancellationToken.None);
                }
                catch (Exception error) when (error is DbException or CertificateValidationException
                    or EntraSignInException or KerberosAuthenticationException or InvalidOperationException or IOException)
                {
                    // Fall back to any cached column nodes or wildcard so SQL Server reports object errors in Messages.
                }
            }

            if (columns is not { Count: > 0 })
            {
                columns = node.Children
                    .FirstOrDefault(child => child.FolderKind == ObjectExplorerFolderKind.Columns)?
                    .Children
                    .Select(column => !string.IsNullOrWhiteSpace(column.ObjectName) ? column.ObjectName : column.NodeKey)
                    .Where(name => !string.IsNullOrWhiteSpace(name))
                    .Cast<string>()
                    .ToArray();
            }

            var rowLimit = optionsSettings.Get(SettingsStore.ObjectExplorerSelectTopRows);
            var sql = ObjectExplorerCommands.BuildSelectTopScript(
                node.DatabaseName,
                node.SchemaName,
                node.ObjectName,
                columns,
                rowLimit);

            await OpenAndExecuteNodeScriptAsync(node, sql);
        }

        async Task EditTopRowsForSelectedNodeAsync()
        {
            if (GetTargetDocumentDock() == null ||
                Explorer.SelectedNode is not
                {
                    FolderKind: ObjectExplorerFolderKind.Table or ObjectExplorerFolderKind.View,
                    DatabaseName: { Length: > 0 } database,
                    ObjectName: { Length: > 0 } objectName,
                    ServerRoot.Connection: IServerSession server
                } node)
                return;

            var schema = node.SchemaName ?? "dbo";
            var view = new EditRowsDocumentView(language, optionsSettings);
            var tab = new Document { Id = $"edit-rows-{Guid.NewGuid():N}", Content = view };
            view.ModifiedChanged += (_, _) => tab.IsModified = view.HasPendingRowEdit;
            var serverName = string.IsNullOrWhiteSpace(server.Facts.Server) ? server.Profile.Server : server.Facts.Server;
            var titleBinding = LocExtension.Bind(language, "EditRowsTabTitle");
            titleBinding.Converter = new Avalonia.Data.Converters.FuncValueConverter<string, string>(format =>
                string.Format(CultureInfo.CurrentCulture, format ?? "{0}.{1} - {2}.{3}", serverName, database, schema, objectName));
            tab.Bind(Document.TitleProperty, titleBinding);
            InsertNewDocument(tab);
            var sql = ObjectExplorerCommands.BuildEditTopQuery(schema, objectName, optionsSettings.Get(SettingsStore.ObjectExplorerEditTopRows));
            await view.LoadAsync(server, database, schema, objectName, sql);
        }

        // Opens a new connected editor on the node's server and database with the generated script
        // (unsaved, not marked modified) and executes it at once (OE-007 §4, OE-004 §6.8).
        async Task OpenAndExecuteNodeScriptAsync(ObjectExplorerNode node, string sql)
        {
            IQuerySession? session = null;
            if (!OpenDisconnectedNewQuery)
            {
                try
                {
                    if (node.ServerRoot.Connection is IServerSession serverSession)
                    {
                        session = !string.IsNullOrEmpty(node.DatabaseName)
                            ? await serverSession.OpenQuerySessionAsync(node.DatabaseName, CancellationToken.None)
                            : await serverSession.OpenQuerySessionAsync(CancellationToken.None);
                    }
                    else if (ServerConnection != null)
                    {
                        session = await ServerConnection(CancellationToken.None);
                    }
                }
                catch (Exception error) when (error is DbException or CertificateValidationException
                    or EntraSignInException or KerberosAuthenticationException or InvalidOperationException or IOException)
                {
                    await new ErrorDialog(language["NewQuery"], language["NewQueryConnectError"],
                        OperationErrors.Capture(error)).ShowDialog(this);
                    return;
                }
            }

            var queryDoc = OpenQuery(session, initialText: sql);
            if (session != null)
                await queryDoc.ExecuteAsync();
        }

        bool CanExecuteSelectedStoredProcedure() =>
            documents != null &&
            Explorer.SelectedNode is { FolderKind: ObjectExplorerFolderKind.StoredProcedure, ObjectName: { Length: > 0 } } node &&
            node.ServerRoot.Connection is not null;

        // OE-004 §6.8: Execute Stored Procedure... collects parameter values in a dialog, then opens an
        // editor with the generated EXEC batch and runs it.
        async Task ExecuteSelectedStoredProcedureAsync()
        {
            if (!CanExecuteSelectedStoredProcedure() ||
                Explorer.SelectedNode is not { ObjectName: { } procedureName, ServerRoot.Connection: { } connection } node)
                return;

            var displayName = string.IsNullOrWhiteSpace(node.SchemaName) ? procedureName : $"{node.SchemaName}.{procedureName}";
            IReadOnlyList<ExecuteProcedureParameter> parameters;
            try
            {
                parameters = await connection.LoadProcedureParametersAsync(node, CancellationToken.None);
            }
            catch (Exception error) when (error is DbException or CertificateValidationException
                or EntraSignInException or KerberosAuthenticationException or InvalidOperationException or IOException
                or NotSupportedException)
            {
                await new ErrorDialog(language["ObjectExplorerExecuteStoredProcedure"],
                    language.Format("ExecuteProcedureLoadError", displayName),
                    OperationErrors.Capture(error)).ShowDialog(this);
                return;
            }

            var dialog = new ExecuteProcedureDialog(language, displayName, parameters);
            var rows = await dialog.ShowDialog<IReadOnlyList<ExecuteProcedureParameterValue>?>(this);
            if (rows == null)
                return;

            var sql = ExecuteProcedureScript.Build(node.DatabaseName, node.SchemaName, procedureName, rows);
            await OpenAndExecuteNodeScriptAsync(node, sql);
        }

        Task ExecuteScriptAsAsync(
            ObjectExplorerNode node,
            ScriptAsRequest request,
            ScriptAsAction action,
            ScriptAsTarget target) =>
            ExecuteScriptAsMultipleAsync([node], [request], action, target);

        async Task ExecuteScriptAsMultipleAsync(
            IReadOnlyList<ObjectExplorerNode> nodes,
            IReadOnlyList<ScriptAsRequest> requests,
            ScriptAsAction action,
            ScriptAsTarget target)
        {
            if (nodes.Count == 0 || requests.Count == 0 || nodes.Count != requests.Count)
                return;

            var primaryNode = nodes[0];
            var primaryRequest = requests[0];
            var currentRequest = primaryRequest;
            Status.ShowScriptingObject(primaryRequest.DisplayName);
            string sql;
            try
            {
                var scriptSettings = ScriptingSettings.FromSettings(optionsSettings);
                if (GenerateObjectScript != null)
                {
                    if (nodes.Count == 1)
                    {
                        sql = await GenerateObjectScript(primaryNode, primaryRequest, action, scriptSettings, CancellationToken.None);
                    }
                    else
                    {
                        var scripts = new List<string>(nodes.Count);
                        for (var i = 0; i < nodes.Count; i++)
                        {
                            currentRequest = requests[i];
                            Status.ShowScriptingObject(currentRequest.DisplayName);
                            scripts.Add(await GenerateObjectScript(nodes[i], currentRequest, action, scriptSettings, CancellationToken.None));
                        }
                        sql = ScriptAssembler.Concatenate(scripts, scriptSettings);
                    }
                }
                else
                {
                    if (primaryNode.ServerRoot.Connection is not IServerSession serverSession)
                        throw new InvalidOperationException(language["NewQueryConnectError"]);

                    sql = await ObjectExplorerScriptRunner.GenerateAsync(
                        serverSession.OpenScriptingConnectionAsync,
                        requests,
                        action,
                        scriptSettings,
                        onScriptingObject: req =>
                        {
                            currentRequest = req;
                            Dispatcher.UIThread.Post(() => Status.ShowScriptingObject(req.DisplayName));
                        },
                        CancellationToken.None);
                }
            }
            catch (SmoScriptingException error)
            {
                Status.Reset();
                await new ErrorDialog(
                    language["ScriptAsErrorTitle"],
                    error.Header,
                    [new OperationError(error.Reason)]).ShowDialog(this);
                return;
            }
            catch (Exception error) when (error is DbException or CertificateValidationException
                or EntraSignInException or KerberosAuthenticationException or InvalidOperationException
                or NotSupportedException or IOException)
            {
                Status.Reset();
                var header = Localizer.CoreText(
                    "ScriptFailedHeader",
                    language[ScriptAsMenuBuilder.GetTypeLabelKey(currentRequest.ObjectType)],
                    currentRequest.DisplayName);
                await new ErrorDialog(
                    language["ScriptAsErrorTitle"],
                    header,
                    OperationErrors.Capture(error)).ShowDialog(this);
                return;
            }

            switch (target)
            {
                case ScriptAsTarget.NewQueryEditorWindow:
                    {
                        Status.Reset();
                        if (documents == null)
                            return;

                        IQuerySession? session = null;
                        if (primaryNode.ServerRoot.Connection is IServerSession serverSession)
                        {
                            try
                            {
                                session = !string.IsNullOrWhiteSpace(primaryRequest.DatabaseName)
                                    ? await serverSession.OpenQuerySessionAsync(primaryRequest.DatabaseName, CancellationToken.None)
                                    : await serverSession.OpenQuerySessionAsync(CancellationToken.None);
                            }
                            catch (Exception error) when (error is DbException or CertificateValidationException
                                or EntraSignInException or KerberosAuthenticationException or InvalidOperationException or IOException)
                            {
                                await new ErrorDialog(
                                    language["ScriptAsErrorTitle"],
                                    language["NewQueryConnectError"],
                                    OperationErrors.Capture(error)).ShowDialog(this);
                                return;
                            }
                        }
                        else if (!OpenDisconnectedNewQuery)
                        {
                            await new ErrorDialog(
                                language["ScriptAsErrorTitle"],
                                language["NewQueryConnectError"],
                                [new OperationError(language["NewQueryConnectError"])]).ShowDialog(this);
                            return;
                        }

                        OpenQuery(session, initialText: sql);
                        break;
                    }

                case ScriptAsTarget.File:
                    {
                        Status.Reset();
                        var picker = PickSaveFile ?? StorageProvider.SaveFilePickerAsync;
                        var file = await picker(new FilePickerSaveOptions
                        {
                            Title = language["ScriptAsSaveTitle"],
                            SuggestedFileName = ScriptAsMenuBuilder.SuggestFileName(requests),
                            DefaultExtension = "sql",
                            SuggestedStartLocation = await GetInitialFolderAsync(),
                            FileTypeChoices =
                            [
                                new FilePickerFileType(language["SqlFiles"]) { Patterns = ["*.sql"] }
                            ]
                        });
                        if (file is null)
                            return;

                        try
                        {
                            await using var stream = await file.OpenWriteAsync();
                            await TextFileCodec.WriteAsync(stream, sql, TextFileDefaults.GetDefaultFormat(settings), preserveExistingLineEndings: false);
                            RememberFileDirectory(file.TryGetLocalPath());
                        }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                        {
                            await new ErrorDialog(
                                language["ScriptAsSaveTitle"],
                                language["SaveFileFailed"],
                                [new OperationError(ex.Message)]).ShowDialog(this);
                        }
                        break;
                    }

                case ScriptAsTarget.Clipboard:
                    {
                        if (CopyToClipboard != null)
                            await CopyToClipboard(sql);
                        else if (Clipboard is { } clipboard)
                            await clipboard.SetTextAsync(sql);
                        Status.ShowScriptCopied();
                        break;
                    }
            }
        }

        async void ExplorerLoadFailed(ObjectExplorerNode node, Exception error)
        {
            if (error is not (DbException or CertificateValidationException
                or EntraSignInException or KerberosAuthenticationException or InvalidOperationException or IOException))
                return;

            await new ErrorDialog(language["ObjectExplorer"], language["ObjectExplorerQueryFailed"],
                OperationErrors.Capture(error)).ShowDialog(this);
        }

        static async Task DisposeQuietlyAsync(IAsyncDisposable resource)
        {
            try
            {
                await resource.DisposeAsync();
            }
            catch (Exception error) when (error is DbException or InvalidOperationException or IOException)
            {
                // Disconnect must not block or fail on a broken connection.
            }
        }

        OpenExplorerSessionHandler CreateExplorerOpener() =>
            OpenExplorerSession ?? (OpenExplorerSessionHandler)(async (candidate, secret, deviceCode, token) =>
                await ObjectExplorerSession.OpenAsync(
                    candidate,
                    Opener(candidate, secret, deviceCode, pooled: true),
                    Opener(candidate, secret, deviceCode, pooled: false),
                    token,
                    ScriptingOpener(candidate, secret, deviceCode),
                    OutputLog));

        async Task AttachExplorerSession(IServerSession session)
        {
            var (_, added) = Explorer.ConnectServer(session, key => language[key], language["ObjectExplorerServerNode"]);
            if (!added)
                await DisposeQuietlyAsync(session);
            factory.ShowObjectExplorer(layout);
            Commands.Refresh();
        }

        async Task<bool> ShowConnectDialog(ConnectionProfile? initialProfile = null)
        {
            IServerSession? pending = null;
            var open = CreateExplorerOpener();
            var connected = await CreateConnectDialog(async (profile, password, showDeviceCode, token) =>
            {
                if (pending is not null)
                {
                    await DisposeQuietlyAsync(pending);
                    pending = null;
                }

                var session = await open(profile, password, showDeviceCode, token);
                if (token.IsCancellationRequested)
                {
                    await DisposeQuietlyAsync(session);
                    return false;
                }
                pending = session;
                return true;
            }, initialProfile).ShowDialog<bool>(this);
            if (pending is null)
                return false;
            if (!connected)
            {
                await DisposeQuietlyAsync(pending);
                return false;
            }

            await AttachExplorerSession(pending);
            return true;
        }

        Func<CancellationToken, Task<Microsoft.Data.SqlClient.SqlConnection>> Opener(ConnectionProfile profile,
            string password, Func<EntraDeviceCode, Task> showDeviceCode, bool pooled = false) => token =>
            profile.Authentication == ConnectionAuthentication.EntraMfa
                ? SqlConnections.OpenEntraAsync(profile, entra, showDeviceCode, token, pooled)
                : SqlConnections.OpenAsync(profile, password, token, pooled);

        Func<string, CancellationToken, Task<Microsoft.Data.SqlClient.SqlConnection>> ScriptingOpener(
            ConnectionProfile profile, string password, Func<EntraDeviceCode, Task> showDeviceCode) =>
            (database, token) =>
            {
                var scoped = profile with { Database = database };
                return scoped.Authentication == ConnectionAuthentication.EntraMfa
                    ? SqlConnections.OpenEntraAsync(scoped, entra, showDeviceCode, token)
                    : SqlConnections.OpenScriptingAsync(scoped, password, token);
            };

        OpenQuerySessionHandler CreateQueryOpener() =>
            OpenQuerySession ?? (OpenExplorerSession != null
                ? (OpenQuerySessionHandler)(async (profile, password, showDeviceCode, token) =>
                {
                    await using var explorerSession = await OpenExplorerSession(profile, password, showDeviceCode, token);
                    return await explorerSession.OpenQuerySessionAsync(token);
                })
                : async (profile, password, showDeviceCode, token) =>
                    await QuerySession.OpenAsync(profile.Server, Opener(profile, password, showDeviceCode), token, profile,
                        ScriptingOpener(profile, password, showDeviceCode)));

        // The remembered password, an empty one for methods without a password, or null when none is remembered.
        async Task<string?> ReadRememberedPasswordAsync(ConnectionProfile profile)
        {
            if (profile.Authentication is not (ConnectionAuthentication.SqlLogin or ConnectionAuthentication.EntraPassword
                or ConnectionAuthentication.EntraServicePrincipal))
                return string.Empty;
            try
            {
                return await PasswordStore.ReadAsync(
                    ConnectionPasswordKey.Create(profile.Server, profile.Authentication, profile.Login), CancellationToken.None);
            }
            catch (Exception error) when (error is InvalidOperationException or DllNotFoundException or EntryPointNotFoundException)
            {
                return null;
            }
        }

        // P2-005 §7.3: a project query connects with its associated connection. A remembered password
        // (or a method without one) connects directly; otherwise DLG-001 opens pre-filled to ask for it.
        async Task<IQuerySession?> ConnectAssociatedAsync(ConnectionProfile profile)
        {
            if (profile.Authentication != ConnectionAuthentication.EntraMfa)
            {
                var password = await ReadRememberedPasswordAsync(profile);
                if (password != null)
                {
                    try
                    {
                        return await CreateQueryOpener()(profile, password, _ => Task.CompletedTask, CancellationToken.None);
                    }
                    catch (Exception error) when (error is DbException or CertificateValidationException or EntraSignInException
                        or KerberosAuthenticationException or InvalidOperationException or IOException or ArgumentException)
                    {
                        // Fall back to the Connect dialog, which shows the error and asks again.
                    }
                }
            }
            return await ConnectQuery(profile);
        }

        async Task OpenFilePathAsync(string path, OpenConnectionMode mode, Func<Task<IQuerySession?>>? connect)
        {
            if (await StorageProvider.TryGetFileFromPathAsync(path) is not { } file)
            {
                await new ErrorDialog(language["OpenFileTitle"], language["OpenFileFailed"],
                    [new OperationError(path)]).ShowDialog(this);
                return;
            }
            await OpenStorageFilesAsync([file], mode, connect);
        }

        // P2-004 §6, AC 3: New Query on a registered server connects with the remembered password and opens
        // the editor without DLG-001; without one, DLG-001 opens pre-filled to ask for it.
        OpenRegisteredQuery = async profile =>
        {
            if (await ConnectAssociatedAsync(profile) is { } session)
                OpenQuery(session);
        };
        // P2-004 §7.7: New Query on a group connects every server like New Query on one (servers whose connection is
        // canceled or fails are left out) and opens one editor that runs each batch on all of them.
        OpenRegisteredGroupQuery = async (groupName, servers) =>
        {
            var members = new List<MultiServerMember>();
            foreach (var server in servers)
            {
                if (await ConnectAssociatedAsync(server.Profile) is { } session)
                    members.Add(new MultiServerMember(server.Name, session));
            }
            if (members.Count > 0)
                OpenQuery(new MultiServerQuerySession(groupName, members));
        };
        // P2-004 §6: Object Explorer on a registered server connects it the same way.
        ConnectRegisteredExplorer = async profile =>
        {
            if (profile.Authentication != ConnectionAuthentication.EntraMfa &&
                await ReadRememberedPasswordAsync(profile) is { } password)
            {
                try
                {
                    await AttachExplorerSession(await CreateExplorerOpener()(profile, password, _ => Task.CompletedTask,
                        CancellationToken.None));
                    return;
                }
                catch (Exception error) when (error is DbException or CertificateValidationException or EntraSignInException
                    or KerberosAuthenticationException or InvalidOperationException or IOException or ArgumentException)
                {
                    // Fall back to the Connect dialog, which shows the error and asks again.
                }
            }
            await ShowConnectDialog(profile);
        };
        // P2-004 §4: New Server Registration is DLG-001 with Test / Save; Test opens and closes a query session.
        CreateRegistrationDialog = (profile, registration) =>
            new ConnectDialog(language, async (candidate, password, showDeviceCode, token) =>
                {
                    var session = await CreateQueryOpener()(candidate, password, showDeviceCode, token);
                    await DisposeQuietlyAsync(session);
                    return true;
                }, history: history, passwordStore: PasswordStore, kerberosTicketCache: KerberosTicketCache,
                initialProfile: profile,
                browseDatabases: (candidate, password, showDeviceCode, token) =>
                    SqlConnections.BrowseDatabasesAsync(Opener(candidate, password, showDeviceCode), token),
                registration: registration);

        OpenProjectFile = (path, profile) => OpenFilePathAsync(path, OpenConnectionMode.Disconnected,
            profile == null ? null : () => ConnectAssociatedAsync(profile));
        // P2-003 §7.1–§7.2: Open copies a template into a new query editor; Edit opens the template file.
        Templates = new TemplateBrowserCommands(this, factory, () => layout, language,
            text => OpenNewQueryAsync(text), path => OpenFilePathAsync(path, OpenConnectionMode.Disconnected, null));
        Templates.Register(Commands.Global);
        RegisterFindInFiles(factory, () => layout, language,
            () => GetActiveDocument(),
            OpenFilePathAsync,
            doc => factory.SaveDocumentAsync?.Invoke(doc) ?? Task.FromResult(false));
        DefineConnection = async () =>
        {
            if (await ConnectQuery() is not { } session)
                return null;
            var profile = session.Profile;
            await DisposeQuietlyAsync(session);
            return profile;
        };

        // DLG-001 §7 Connecting 4: an editor attaches the connection; Object Explorer is unchanged.
        async Task<IQuerySession?> ConnectQuery(ConnectionProfile? initialProfile = null)
        {
            IQuerySession? attached = null;
            var open = CreateQueryOpener();
            var connected = await CreateConnectDialog(async (profile, password, showDeviceCode, token) =>
            {
                if (attached is not null)
                {
                    await DisposeQuietlyAsync(attached);
                    attached = null;
                }

                var session = await open(profile, password, showDeviceCode, token);
                if (token.IsCancellationRequested)
                {
                    await DisposeQuietlyAsync(session);
                    return false;
                }
                attached = session;
                return true;
            }, initialProfile).ShowDialog<bool>(this);
            if (!connected && attached is not null)
            {
                await DisposeQuietlyAsync(attached);
                return null;
            }
            return connected ? attached : null;
        }

        Window CreateConnectDialog(
            Func<ConnectionProfile, string, Func<EntraDeviceCode, Task>, CancellationToken, Task<bool>> openConnection,
            ConnectionProfile? initialProfile)
        {
            var dialogSettings = settings ?? app?.Settings;
            var experience = ConnectionExperienceOverride ?? (dialogSettings ?? optionsSettings).Get(SettingsStore.ConnectionExperience);
            return experience == ConnectionExperienceOption.Modern
                ? new ModernConnectDialog(language, openConnection, history: history, passwordStore: PasswordStore,
                    settings: dialogSettings ?? optionsSettings, kerberosTicketCache: KerberosTicketCache, initialProfile: initialProfile,
                    nativeTitleBar: useNativeTitleBar)
                : new ConnectDialog(language, openConnection, history: history, passwordStore: PasswordStore,
                    settings: dialogSettings, kerberosTicketCache: KerberosTicketCache, initialProfile: initialProfile,
                    browseDatabases: (profile, password, showDeviceCode, token) =>
                        SqlConnections.BrowseDatabasesAsync(Opener(profile, password, showDeviceCode), token));
        }
    }

    internal TaskDialogWindow<IDeleteObjectSession>? OpenDeleteObjectDialog(IReadOnlyList<ObjectExplorerNode> nodes)
    {
        ArgumentNullException.ThrowIfNull(nodes);

        var targets = new List<DeleteObjectTarget>(nodes.Count);
        ObjectExplorerNode? serverRoot = null;
        IObjectExplorerConnection? serverConnection = null;

        foreach (var node in nodes)
        {
            if (node.ServerRoot.Connection is not { } connection)
                continue;
            if (DeleteObjectModel.TryFromNode(node) is not { } target)
                continue;

            serverRoot ??= node.ServerRoot;
            serverConnection ??= connection;
            if (!ReferenceEquals(serverRoot, node.ServerRoot))
                continue;

            targets.Add(target);
        }

        if (targets.Count == 0 || serverRoot is null || serverConnection is null)
            return null;

        var facts = serverConnection.Facts;
        var serverName = !string.IsNullOrWhiteSpace(facts.Server) ? facts.Server : serverRoot.BaseText;
        var language = ((DesktopApp)Application.Current!).Language;
        var root = serverRoot;
        var connectionRef = serverConnection;

        var dialog = DeleteObjectDialog.Create(
            language,
            serverName,
            facts.Login,
            targets,
            openSession: token =>
            {
                if (OpenDeleteObjectSession is { } customOpen)
                    return customOpen(root, token);
                if (connectionRef is IServerSession serverSession)
                    return serverSession.OpenDeleteObjectSessionAsync(token);
                throw new NotSupportedException(language["NewQueryConnectError"]);
            },
            onObjectsDeleted: folders =>
            {
                foreach (var folder in folders)
                    _ = Explorer.RefreshNodeAsync(folder);
            });

        dialog.OpenScriptInQueryWindow = async (sql, token) =>
        {
            IQuerySession? session = null;
            if (connectionRef is IServerSession serverSession)
                session = await serverSession.OpenQuerySessionAsync(token);
            await OpenScriptQueryAsync(sql, session);
        };

        dialog.Show(this);
        return dialog;
    }

    private void TrackPlacement(SettingsStore settings, Localizer language)
    {
        var saved = settings.Get(SettingsStore.MainWindowPlacement);
        var position = saved == null ? default : new PixelPoint(saved.X, saved.Y);
        if (saved is { Width: > 0, Height: > 0 })
        {
            Width = saved.Width;
            Height = saved.Height;
            if (Screens.All.Any(screen => screen.WorkingArea.Contains(position)))
                Position = position;
        }

        WindowPlacement? normal = null;
        var maximized = false;
        Opened += (_, _) =>
        {
            RememberNormalBounds();
            if (saved?.Maximized == true)
                WindowState = WindowState.Maximized;
        };
        Resized += (_, _) => RememberNormalBounds();
        PositionChanged += (_, _) => RememberNormalBounds();
        PropertyChanged += (_, args) =>
        {
            if (args.Property == WindowStateProperty && WindowState is WindowState.Normal or WindowState.Maximized)
                maximized = WindowState == WindowState.Maximized;
        };
        Closed += (_, _) =>
        {
            if (normal == null)
                return;
            try
            {
                settings.Set(SettingsStore.MainWindowPlacement, normal with { Maximized = maximized });
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine(language.Format("PlacementSaveError", ex.Message));
            }
        };

        void RememberNormalBounds()
        {
            var size = ClientSize;
            if (WindowState == WindowState.Normal && size.Width >= MinWidth && size.Height >= MinHeight)
                normal = new WindowPlacement(size.Width, size.Height, Position.X, Position.Y, false);
        }
    }

    private enum OpenConnectionMode
    {
        Auto,
        NewConnection,
        Disconnected
    }
}
