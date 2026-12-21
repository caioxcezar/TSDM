using System.Data.Common;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Model.Avalonia.Controls;
using Tsdm.Core;
using Tsdm.Data;

namespace Tsdm.App;

internal sealed partial class QueryDocument(Window owner, Localizer language, Document tab, QueryDocumentView view,
    IQuerySession? session, SettingsStore? settings = null, KeyBindingMap? keyMap = null)
{
    private readonly SqlEditor editor = view.Editor;
    /// <summary>Grids show streamed rows at least this often (QE-006 §7 Streaming †)…</summary>
    internal static readonly TimeSpan GridRefreshInterval = TimeSpan.FromMilliseconds(200);

    /// <summary>…and after this many rows (QE-006 §7 Streaming †).</summary>
    internal const int GridRefreshRows = 500;

    private static readonly AppPaths Paths = AppPaths.Resolve(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Environment.GetEnvironmentVariable);

    private readonly QueryRunGate _gate = new();
    private readonly DocumentFileWatcher _fileWatcher = new();
    private readonly ResultsPane _pane = view.ResultsPane;
    private readonly DispatcherTimer _gridRefresh = new() { Interval = GridRefreshInterval };
    private readonly Stopwatch _elapsed = new();
    private DateTimeOffset? _lastCompletedAt;
    private DateTimeOffset? _lastStartedAt;
    private long _returnedRows;
    private bool _isRecovered;
    internal Guid RecoveryId { get; } = Guid.NewGuid();

    private string _savedText = string.Empty;
    private IStorageFile? _file;
    private string? _filePath;
    private string? _customName;
    private TextFileFormat _format = TextFileDefaults.GetDefaultFormat(settings);
    private TextFileFormat _savedFormat = TextFileDefaults.GetDefaultFormat(settings);
    private int _number;
    private bool _hasRun;
    private bool _preparing;
    private ResultDestination _destination =
        settings?.Get(SettingsStore.QueryResultsDestination) ?? SettingsStore.QueryResultsDestination.DefaultValue;
    private ResultDestination _runDestination;
    private int _resultSets;
    private bool _runErrors;
    private bool _userCancellationRequested;
    private bool _reportFailed;
    private Exception? _reportError;
    private string? _reportDisplayPath;
    private bool _afterResultSet;
    private bool _resultSetHasText;
    private bool _batchHasOutput;
    private bool _showCompletionTime;
    private bool _suppressProviderHeaders;
    private QueryGridResultOptions _runGridOptions = QueryGridResultOptions.Default;
    private QueryTextResultOptions _runTextOptions = QueryTextResultOptions.Default;
    private string[] _gridColumnTypes = [];
    private readonly bool _promptToSaveUnsavedQueries =
        settings?.Get(SettingsStore.PromptToSaveUnsavedQueries) ?? SettingsStore.PromptToSaveUnsavedQueries.DefaultValue;
    private int _rowsSinceRefresh;
    private int _textTrailingBreaks;
    private ResultGrid? _grid;
    private TextResultFormatter? _formatter;
    private ResultsFileWriter? _report;
    private Func<ConnectionProfile?, Task<IQuerySession?>> _connect = _ => Task.FromResult<IQuerySession?>(null);
    private ConnectionProfile? _lastProfile;
    private readonly AvailableDatabaseCache _databaseCache = new();
    private Task? _databaseRefresh;
    private IQuerySession? _databaseRefreshSession;
    private string? _lastObservedDatabase;
    // QE-003 §7 Connection loss during execution: the lost session's stored parameters and the
    // database it was using, kept so the next Execute can reconnect without DLG-001.
    private IQuerySession? _reconnectSource;
    private string? _reconnectDatabase;
    // The run's session switched databases but closed before reporting which one, so a silent
    // reconnect cannot restore it and Execute falls back to DLG-001 (QE-003 §7).
    private bool _runDatabaseUnknown;
    private bool _reconnectDatabaseUnknown;
    // The silently reopened session whose first run has not yet written the
    // `Connection was re-established.` notice. Canceling the Save Results chooser keeps it pending.
    private IQuerySession? _reestablishedSession;
    private bool _isChangingDatabase;
    private CancellationTokenSource? _execution;
    private Task? _cancelRequest;
    private Task _running = Task.CompletedTask;
    private Action _refreshCommands = () => { };
    private QueryEditorContextMenu? _contextMenu;
    private QueryEditorContextMenu? _secondaryContextMenu;
    private CommandScope? _documentCommands;
    private CommandRegistry? _commandRegistry;
    private IReadOnlyDictionary<string, string> _queryShortcuts = new Dictionary<string, string>(StringComparer.Ordinal);
    private QueryExecutionOptions _queryOptions = QueryExecutionOptions.FromDefaults(settings);
    private bool _sessionOptionsPending;
    private IntelliSenseMetadataCache? _metadataCache;
    // QE-004 §5: per-editor toggle, defaulted from Options at creation.
    private bool _intelliSenseEnabled =
        settings?.Get(SettingsStore.IntelliSenseEnabled) ?? SettingsStore.IntelliSenseEnabled.DefaultValue;
    // P2-008: per-editor SQLCMD Mode; drives command shading, preprocessing and IntelliSense (QE-004 §7).
    private bool _sqlCmdMode =
        settings?.Get(SettingsStore.QueryOpenSqlCmdMode) ?? SettingsStore.QueryOpenSqlCmdMode.DefaultValue;
    private bool _includeClientStatistics = settings?.Get(SettingsStore.QueryIncludeClientStatistics)
        ?? SettingsStore.QueryIncludeClientStatistics.DefaultValue;
    private readonly ClientStatisticsHistory _clientStatistics = new();
    // P2-001 §7.2: per-editor Include Actual Execution Plan toggle, defaulted from Options at creation.
    private bool _includeActualPlan = settings?.Get(SettingsStore.QueryIncludeActualExecutionPlan)
        ?? SettingsStore.QueryIncludeActualExecutionPlan.DefaultValue;
    // P2-001 §7.3: per-editor Include Live Query Statistics toggle, defaulted from Options at creation.
    private bool _includeLiveStatistics = settings?.Get(SettingsStore.QueryIncludeLiveQueryStatistics)
        ?? SettingsStore.QueryIncludeLiveQueryStatistics.DefaultValue;
    // The current run's choices: plans for the Execution plan tab, and live statistics samples.
    private bool _runActualPlan;
    private LiveQueryStatisticsTracker? _liveTracker;
    private bool _liveShown;
    /// <summary>How often a run with Include Live Query Statistics samples the session (P2-001 §9).</summary>
    internal TimeSpan LiveStatisticsPollInterval { get; set; } = LiveQueryStatistics.PollInterval;
    // Showplan documents of the current run, grouped by the batch that returned them.
    private readonly List<IReadOnlyList<string>> _planBatches = [];
    private List<string> _planBatch = [];

    /// <summary>What a run sends: the script itself, a syntax check, or an estimated plan request.</summary>
    private enum RunKind { Execute, Parse, EstimatedPlan }
    internal bool IsSaving { get; private set; }

    internal static readonly AttachedProperty<QueryDocument?> StateProperty =
        AvaloniaProperty.RegisterAttached<QueryDocument, Document, QueryDocument?>("State");

    internal Func<IStorageFile, Task<Stream>> OpenReportStream { get; set; } = file => file.OpenWriteAsync();
    internal Func<FilePickerSaveOptions, Task<IStorageFile?>> PickFile { get; set; } =
        owner.StorageProvider.SaveFilePickerAsync;
    internal Func<Task<IStorageFolder?>> GetInitialFolder { get; set; } =
        () => Task.FromResult<IStorageFolder?>(null);
    internal Action<string>? FileSaved { get; set; }

    /// <summary>DLG-010 Environment ▸ Documents preferences, read at each open and save.</summary>
    internal Func<DocumentFileOptions> DocumentOptions { get; set; } = () => DocumentFileOptions.FromSettings(settings);
    internal Action<Func<Task>> PostRunCompletion { get; set; } =
        static complete => Dispatcher.UIThread.Post(async () => await complete());

    internal TextFileFormat FileFormat => _format;
    internal bool HasFile => _file != null;
    internal string? FilePath => _filePath;
    internal ClosedEditorTab CaptureClosedTab() => new(_file, IsQuery: true, _number, _customName,
        InitialText: _file == null ? _savedText : null);
    internal bool HasExternalFileChange => !IsClosed && !IsSaving && _fileWatcher.HasExternalChange();
    internal string ExternalFileDisplayPath => _filePath ?? FileName;

    /// <summary>True when closing this tab should show the Save Changes prompt (QE-001 §7 Closing 2).</summary>
    internal bool RequiresSavePrompt => tab.IsModified
        && (_file != null || _promptToSaveUnsavedQueries);

    internal bool ShouldCheckOpenTransactions => Session != null && CheckOpenTransactions;

    internal bool RequiresCloseConfirmation => IsExecuting || RequiresSavePrompt || ShouldCheckOpenTransactions;

    private bool CheckOpenTransactions => _queryOptions.CheckOpenTransactionsOnClose;

    internal QueryExecutionOptions QueryOptions => _queryOptions;

    internal IQuerySession? Session { get; private set; } = session;
    internal IntelliSenseMetadataCache? MetadataCache => _metadataCache;

    /// <summary>The editor's IntelliSense Enabled toggle (QE-004 §5). Off hides every QE-004 feature for this
    /// editor only.</summary>
    internal bool IsIntelliSenseEnabled
    {
        get => _intelliSenseEnabled;
        set
        {
            if (_intelliSenseEnabled == value)
                return;
            _intelliSenseEnabled = value;
            OnIntelliSenseStateChanged();
        }
    }

    /// <summary>The editor's SQLCMD Mode toggle state. IntelliSense is inactive while it is on (QE-004 §7).</summary>
    internal bool IsSqlCmdMode
    {
        get => _sqlCmdMode;
        set
        {
            if (_sqlCmdMode == value)
                return;
            _sqlCmdMode = value;
            SetSqlCmdHighlighting(value);
            OnIntelliSenseStateChanged();
        }
    }

    /// <summary>True when completion, quick info, parameter info and squiggles may run for this editor: the
    /// toggle is on, the editor is connected, not in SQLCMD mode and the script is within the maximum size
    /// (QE-004 §7 When it is active). Later IntelliSense features gate on this too.</summary>
    internal bool IsIntelliSenseActive => !IsClosed && IntelliSenseAvailability.IsActive(
        _intelliSenseEnabled,
        Session != null,
        _sqlCmdMode,
        editor.Text,
        settings?.Get(SettingsStore.IntelliSenseMaxScriptSize) ?? SettingsStore.IntelliSenseMaxScriptSize.DefaultValue);

    /// <summary>Whether Edit ▸ Advanced marks <paramref name="command"/> for this document (SH-002 §6).</summary>
    internal bool IsFormatChecked(string command) =>
        FileFormatCommands.IsChecked(command, _format, ActiveEditor.UsesSpaceIndentation);

    /// <summary>Reports the toggle state shown by menus and toolbars for <paramref name="command"/>.</summary>
    internal bool IsToggled(string command) => command switch
    {
        "IntelliSenseEnabled" => _intelliSenseEnabled,
        "SqlCmdMode" => _sqlCmdMode,
        "ClientStatistics" => _includeClientStatistics,
        "ActualPlan" => _includeActualPlan,
        "LiveStatistics" => _includeLiveStatistics,
        "WordWrap" => ActiveEditor.WordWrap,
        _ => false
    };
    internal ConnectionProfile? LastProfile => _lastProfile;
    internal bool IsExecuting { get; private set; }
    internal bool IsPreparing => _preparing;
    /// <summary>The last run lost the connection; the next Execute reconnects silently (QE-003 §7).</summary>
    internal bool HasLostConnection => _reconnectSource != null;
    internal bool IsClosed => _gate.IsClosed;
    /// <summary>True when the Available Databases selector may fetch or change databases (QE-005 §5, §7.4).</summary>
    internal bool CanSelectDatabase => Session != null && !IsExecuting && !_preparing && !_isChangingDatabase && !IsClosed;
    /// <summary>Selected database shown by the Available Databases selector, or null when disconnected (QE-005 §7).</summary>
    internal string? SelectedDatabase => Session?.Database;
    /// <summary>Databases cached for this editor's Available Databases selector; empty when disconnected (QE-005 §7).</summary>
    internal IReadOnlyList<string> AvailableDatabases => _databaseCache.Items;

    /// <summary>True while the Available Databases list is being fetched from the server
    /// (QE-005 §7 Available Databases 1 †: drives the selector's loading bar).</summary>
    internal bool IsLoadingDatabases => _databaseRefresh is { IsCompleted: false } && ReferenceEquals(_databaseRefreshSession, Session);
    /// <summary>Messages tab text.</summary>
    internal string Output => _pane.MessagesText;

    internal event EventHandler? DestinationChanged;
    internal event EventHandler? ConnectionChanged;
    /// <summary>Raised when connection or execution values shown by the Properties window change.</summary>
    internal event EventHandler? PropertiesChanged;
    /// <summary>Raised when the IntelliSense Enabled or SQLCMD Mode toggle changes.</summary>
    internal event EventHandler? ToggleStateChanged;
    internal event EventHandler? DatabaseSelectorRequested;

    /// <summary>Destination the next execution uses (QE-006 §5 Result destination).</summary>
    internal ResultDestination Destination
    {
        get => _destination;
        set
        {
            if (_destination == value)
                return;
            _destination = value;
            DestinationChanged?.Invoke(this, EventArgs.Empty);
        }
    }
    internal string? Status => view.Status.Text;

    /// <summary>True when this query tab is unsaved and can be renamed via Rename Tab (QE-001 §4).</summary>
    internal bool CanRename => !HasFile && !IsClosed && !IsSaving;

    /// <summary>File-name part of the tab title (QE-001 §4).</summary>
    internal string FileName => _file?.Name ?? _customName ?? language.Format("SqlEditorTab", _number);

    /// <summary>Sets a validated custom display name on an unsaved query tab (QE-001 §4 Rename tab).</summary>
    internal bool TrySetCustomName(string? name)
    {
        if (!CanRename || !QueryTabNamePolicy.TryNormalize(name, out var normalized, out _))
            return false;

        _customName = normalized;
        UpdateTitle();
        return true;
    }

    /// <summary>Opens the Rename Tab dialog for an unsaved query tab and applies the validated name (QE-001 §4).</summary>
    internal async Task<bool> RenameTabAsync(Window? dialogOwner = null)
    {
        if (!CanRename)
            return false;

        var dialog = new RenameTabDialog(language, FileName);
        var proposed = await dialog.ShowDialog<string?>(dialogOwner ?? owner);
        if (proposed == null || !CanRename)
            return false;

        return TrySetCustomName(proposed);
    }

    /// <param name="connect">Shows DLG-001 pre-filled with the editor's current or last profile and returns
    /// the attached session, or null when the user cancels.</param>
    internal void Initialize(int number, CommandScope commands, CommandRegistry registry,
        Func<ConnectionProfile?, Task<IQuerySession?>>? connect = null)
    {
        _number = number;
        if (!Enum.IsDefined(_destination))
            _destination = SettingsStore.QueryResultsDestination.DefaultValue;
        _documentCommands = commands;
        _commandRegistry = registry;
        _refreshCommands = registry.Refresh;
        if (connect != null)
            _connect = connect;
        tab.SetValue(StateProperty, this);
        tab.SetValue(MainWindow.KeyScopeProperty, KeyBindingScopes.QueryEditor);
        if (Session is { } initial)
        {
            RememberProfile(initial);
            initial.CommandTimeoutSeconds = _queryOptions.ExecutionTimeoutSeconds;
            _sessionOptionsPending = true;
            _lastObservedDatabase = initial.Database;
            _databaseCache.Reset(initial.Database);
            StartMetadataCache(initial);
        }
        view.DatabaseStatus.DoubleTapped += (_, _) => DatabaseSelectorRequested?.Invoke(this, EventArgs.Empty);
        view.SecondaryEditorCreated += OnSecondaryEditorCreated;
        view.SplitChanged += (_, _) => _refreshCommands();
        SetEngineMajorVersion(Session?.EngineMajorVersion);
        SetBatchSeparator(_queryOptions.BatchSeparator);
        SetSqlCmdHighlighting(_sqlCmdMode);
        ApplyIntelliSenseOptions();
        view.MarginBar.SetFileFormat(_format);
        if (settings != null)
            settings.Changed += OnSettingsChanged;
        language.PropertyChanged += LanguageChanged;
        UpdateTitle();
        UpdateConnectionStatusBar(Session != null ? "QueryConnectedStatus" : "QueryDisconnectedStatus");
        editor.TextChanged += (_, _) =>
        {
            UpdateModified();
            ScheduleDiagnostics();
        };
        editor.PropertyChanged += OnEditorPropertyChanged;
        editor.CompletionProvider = ProvideCompletion;
        editor.QuickInfoProvider = ProvideQuickInfo;
        editor.ParameterInfoProvider = ProvideParameterInfo;
        editor.ParameterInfoRefreshProvider = TryRefreshParameterInfo;
        editor.FormatsSql = true;
        editor.FormatterOptionsProvider = ResolveFormatterOptions;
        editor.RegisterCommands(new CommandScope(), commands, registry.Refresh);
        RegisterEditorPrinting(editor);
        commands.Register("PageSetup", async () => await ShowPageSetupAsync(), CanPrint);
        _contextMenu = new QueryEditorContextMenu(language, registry, editor, () => Destination, keyMap, IsToggled);
        editor.ContextMenu = _contextMenu;
        DestinationChanged += SyncContextMenuDestination;
        ToggleStateChanged += SyncContextMenuDestination;
        // DLG-010 §5 / SH-007 §7 rule 4: snapshot Query Shortcuts at editor creation so changes
        // apply only to newly opened editors.
        _queryShortcuts = QueryShortcutCatalog.Snapshot(settings);
        commands.Register("SaveDocument", async () => await SaveAsync());
        commands.Register("SaveDocumentAs", async () => await SaveAsync(saveAs: true));
        commands.Register("AdvancedSaveOptions", async () => await ShowAdvancedSaveOptionsAsync(), CanChangeFormat);
        commands.Register("CrLf", () => ApplyFormat(TextEncodingCatalog.Apply(_format, _format.Encoding, LineEndingOption.CrLf)),
            CanChangeFormat);
        commands.Register("Lf", () => ApplyFormat(TextEncodingCatalog.Apply(_format, _format.Encoding, LineEndingOption.Lf)),
            CanChangeFormat);
        commands.Register("Utf8Bom", () => ApplyFormat(_format with { Encoding = TextFileEncoding.Utf8Bom }), CanChangeFormat);
        commands.Register("Utf8", () => ApplyFormat(_format with { Encoding = TextFileEncoding.Utf8 }), CanChangeFormat);
        commands.Register("Utf16Le", () => ApplyFormat(_format with { Encoding = TextFileEncoding.Utf16Le }), CanChangeFormat);
        commands.Register("Utf16Be", () => ApplyFormat(_format with { Encoding = TextFileEncoding.Utf16Be }), CanChangeFormat);
        commands.Register("Windows1252", () => ApplyFormat(_format with { Encoding = TextFileEncoding.Windows1252 }), CanChangeFormat);
        view.MarginBar.BindFileCommands(registry);
        commands.Register("ConnectQuery", async () => await ConnectFromMenuAsync(),
            () => Session == null && !IsExecuting && !_preparing && !IsClosed);
        commands.Register("DisconnectQuery", async () => await DisconnectAsync(),
            () => Session != null && !IsExecuting && !_preparing && !IsClosed);
        commands.Register("ChangeConnection", async () => await ChangeConnectionAsync(),
            () => !IsExecuting && !_preparing && !IsClosed);
        commands.Register("ExecuteQuery", async () => await ExecuteAsync(), () => !IsExecuting && !_preparing && !IsClosed);
        commands.Register("ParseQuery", async () => await ParseAsync(),
            () => Session != null && !IsExecuting && !_preparing && !IsClosed);
        commands.Register("EstimatedPlan", async () => await DisplayEstimatedPlanAsync(),
            () => !IsExecuting && !_preparing && !IsClosed);
        commands.Register("ActualPlan", () =>
        {
            _includeActualPlan = !_includeActualPlan;
            ToggleStateChanged?.Invoke(this, EventArgs.Empty);
        }, () => !IsExecuting && !_preparing && !IsClosed);
        commands.Register("LiveStatistics", () =>
        {
            _includeLiveStatistics = !_includeLiveStatistics;
            ToggleStateChanged?.Invoke(this, EventArgs.Empty);
        }, () => !IsExecuting && !_preparing && !IsClosed);
        commands.Register("ListMembers", () => ActiveEditor.TriggerCompletion(), () => IsIntelliSenseActive);
        commands.Register("CompleteWord", () => ActiveEditor.TriggerCompletion(completeWord: true), () => IsIntelliSenseActive);
        commands.Register("QuickInfo", () => ActiveEditor.ShowQuickInfoAtCaret(), () => IsIntelliSenseActive);
        commands.Register("ParameterInfo", () => ActiveEditor.ShowParameterInfo(), () => IsIntelliSenseActive);
        commands.Register("RefreshCache", RefreshLocalCache, () => IsIntelliSenseActive && _metadataCache != null);
        commands.Register("IntelliSenseEnabled", () => IsIntelliSenseEnabled = !IsIntelliSenseEnabled, () => !IsClosed);
        commands.Register("SqlCmdMode", () => IsSqlCmdMode = !IsSqlCmdMode, () => !IsExecuting && !_preparing && !IsClosed);
        commands.Register("ClientStatistics", () =>
        {
            _includeClientStatistics = !_includeClientStatistics;
            ToggleStateChanged?.Invoke(this, EventArgs.Empty);
        }, () => !IsExecuting && !_preparing && !IsClosed);
        commands.Register("ResetClientStatistics", () =>
        {
            _clientStatistics.Reset();
            _pane.ShowClientStatistics(_clientStatistics.Trials);
            _refreshCommands();
        }, () => !IsExecuting && !_preparing && !IsClosed);
        commands.Register("TemplateParameters", async () => await SpecifyTemplateParametersAsync(),
            () => !IsClosed && !ActiveEditor.IsReadOnly);
        commands.Register("QueryOptions", async () => await ShowQueryOptionsAsync(),
            () => !IsExecuting && !_preparing && !IsClosed);
        // SH-007 §7 rule 4: only slots with text in this editor's snapshot get a handler, so an
        // unassigned slot (Ctrl+F1 by default) yields its key to outer scopes such as ViewHelp.
        foreach (var slot in QueryShortcutCatalog.Slots)
        {
            var commandName = slot.CommandName;
            if (string.IsNullOrWhiteSpace(_queryShortcuts.GetValueOrDefault(commandName)))
                continue;
            commands.Register(commandName, async () => await ExecuteQueryShortcutAsync(commandName),
                () => !IsExecuting && !_preparing && !IsClosed);
        }
        var resultsLastFocused = false;
        view.AddHandler(InputElement.GotFocusEvent, (_, args) =>
            resultsLastFocused = args.Source is Visual source &&
                source.FindAncestorOfType<ResultsPane>(includeSelf: true) == _pane,
            RoutingStrategies.Bubble, handledEventsToo: true);
        commands.Register("ShowResultsPane", ToggleResultsPane, () => !IsClosed);
        commands.Register("SplitTab", () => view.ToggleSplit(), () => !IsClosed);
        commands.Register("NextPane", () => CyclePane(1), CanCyclePane);
        commands.Register("PreviousPane", () => CyclePane(-1), CanCyclePane);
        commands.Register("NextResultTab", () => _pane.SelectAdjacentTab(1), () => view.ResultsVisible);
        commands.Register("PreviousResultTab", () => _pane.SelectAdjacentTab(-1), () => view.ResultsVisible);
        RegisterDestination("ResultsText", ResultDestination.Text);
        RegisterDestination("ResultsGrid", ResultDestination.Grid);
        RegisterDestination("ResultsFile", ResultDestination.File);
        _pane.Messages.EditorRequested += NavigateToEditor;
        _pane.RegisterTextViewCommands(registry.Refresh);
        _pane.RegisterPrinting(PrintAsync, ShowPageSetupAsync, CanPrint);
        RegisterPrintCommands(_pane.TextView, () => new QueryPrintSource(_pane.ResultsText));
        RegisterPrintCommands(_pane.Messages, () => new QueryPrintSource(_pane.MessagesText));
        _pane.SaveTextResultsRequested += OnSaveTextResultsRequested;
        _pane.ExportGrid = SaveGridResultsAsAsync;
        _pane.CanExportGrid = CanSaveGridResults;
        _pane.JsonInTextAsLink = _queryOptions.Grid.DisplayJsonAsHyperlink;
        _pane.RetainLineBreaksOnCopy = _queryOptions.Grid.RetainLineBreaksOnCopyOrSave;
        _pane.QuoteCsvOnSave = _queryOptions.Grid.QuoteCsvStrings;
        _pane.ScrollTextAsReceived = _queryOptions.Text.ScrollAsReceived;
        _pane.GridSelectionChanged += (_, _) => _refreshCommands();
        _pane.PlanSelectionChanged += (_, _) => PropertiesChanged?.Invoke(this, EventArgs.Empty);
        _pane.ExecutionPlan.PropertiesRequested += (_, _) => registry["PropertiesWindow"].Execute(null);
        _pane.LiveStatistics.PropertiesRequested += (_, _) => registry["PropertiesWindow"].Execute(null);
        commands.Register("CancelQuery", CancelExecution,
            () => _execution != null && !_userCancellationRequested && !IsClosed);
        _gridRefresh.Tick += (_, _) =>
        {
            RefreshGrids();
            RefreshStatusMetrics();
        };

        // A change applies to the next execution; results on screen stay as they are (QE-006 §7).
        void RegisterDestination(string name, ResultDestination destination) =>
            commands.Register(name, () => Destination = destination, () => !IsExecuting && !_preparing && !IsClosed);

        void ToggleResultsPane()
        {
            var show = !view.ResultsVisible;
            if (!show && (_pane.IsKeyboardFocusWithin || resultsLastFocused))
            {
                view.SelectQueryTab();
                ActiveEditor.TextArea.Focus();
            }
            view.ResultsVisible = show;
            _refreshCommands();
            PropertiesChanged?.Invoke(this, EventArgs.Empty);
        }

        bool CanCyclePane() => !IsClosed && (view.IsSplit || _hasRun && view.ResultsVisible);

        void CyclePane(int delta)
        {
            var panes = new List<Action>(3)
            {
                () =>
                {
                    view.SelectQueryTab();
                    editor.TextArea.Focus();
                }
            };
            var current = -1;

            if (editor.IsKeyboardFocusWithin || editor.TextArea.IsFocused)
                current = 0;

            if (view.IsSplit && view.SecondaryEditor is { } secondary)
            {
                if (secondary.IsKeyboardFocusWithin || secondary.TextArea.IsFocused)
                    current = panes.Count;
                panes.Add(() =>
                {
                    view.SelectQueryTab();
                    secondary.TextArea.Focus();
                });
            }

            if (_hasRun && view.ResultsVisible)
            {
                if (_pane.IsKeyboardFocusWithin || current < 0 && resultsLastFocused)
                    current = panes.Count;
                panes.Add(() =>
                {
                    view.SelectResultsTab();
                    _pane.FocusActiveTabContent();
                });
            }

            if (panes.Count < 2)
                return;

            if (current < 0)
                current = view.IsSplit && ReferenceEquals(view.ActiveEditor, view.SecondaryEditor) ? 1 : 0;

            var next = EditorSplitLayout.CyclePaneIndex(current, panes.Count, delta);
            panes[next]();
        }
    }

    private SqlEditor ActiveEditor => view.ActiveEditor;

    private void OnEditorPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == SqlEditor.WordWrapProperty)
            ToggleStateChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OnSecondaryEditorCreated(object? sender, SqlEditor secondary)
    {
        secondary.EngineMajorVersion = Session?.EngineMajorVersion;
        secondary.BatchSeparator = _queryOptions.BatchSeparator;
        secondary.SqlCmdMode = _sqlCmdMode;
        secondary.CompletionProvider = ProvideCompletion;
        secondary.QuickInfoProvider = ProvideQuickInfo;
        secondary.ShowDiagnostics(ShowSquiggles ? Diagnostics : []);
        secondary.ParameterInfoProvider = ProvideParameterInfo;
        secondary.ParameterInfoRefreshProvider = TryRefreshParameterInfo;
        secondary.PropertyChanged += OnEditorPropertyChanged;
        if (_documentCommands != null && _commandRegistry != null)
        {
            secondary.FormatsSql = true;
            secondary.FormatterOptionsProvider = ResolveFormatterOptions;
            secondary.RegisterCommands(new CommandScope(), _documentCommands, _commandRegistry.Refresh,
                registerDocumentCommands: false);
            RegisterEditorPrinting(secondary);
            _secondaryContextMenu = new QueryEditorContextMenu(
                language, _commandRegistry, secondary, () => Destination, keyMap, IsToggled);
            secondary.ContextMenu = _secondaryContextMenu;
        }
    }

    private void SetEngineMajorVersion(int? version)
    {
        editor.EngineMajorVersion = version;
        if (view.SecondaryEditor is { } secondary)
            secondary.EngineMajorVersion = version;
        ScheduleDiagnostics();
    }

    private void SetSqlCmdHighlighting(bool enabled)
    {
        editor.SqlCmdMode = enabled;
        if (view.SecondaryEditor is { } secondary)
            secondary.SqlCmdMode = enabled;
    }

    private void SetBatchSeparator(string separator)
    {
        editor.BatchSeparator = separator;
        if (view.SecondaryEditor is { } secondary)
            secondary.BatchSeparator = separator;
    }

    private void DismissCompletionAll()
    {
        editor.DismissCompletion();
        editor.DismissQuickInfo();
        editor.DismissParameterInfo();
        view.SecondaryEditor?.DismissCompletion();
        view.SecondaryEditor?.DismissQuickInfo();
        view.SecondaryEditor?.DismissParameterInfo();
    }

    /// <summary>Runs the selection, or the whole text when nothing is selected, batch by batch
    /// (QE-003 §7). A disconnected editor shows DLG-001 first; canceling it runs nothing. The
    /// editor stays editable while the batches run; they keep the text captured here (QE-002 §7).
    /// With Results to File the Save Results chooser opens first; canceling it runs nothing and
    /// keeps the previous results (RS-003 §7).
    /// The returned task completes when the execution has finished.</summary>
    internal async Task ExecuteAsync()
    {
        var (sql, firstLine) = CaptureText();
        await ExecuteSqlAsync(sql, firstLine);
    }

    private Task ParseAsync()
    {
        var (sql, firstLine) = CaptureText();
        return ExecuteSqlAsync(sql, firstLine, RunKind.Parse);
    }

    /// <summary>Sends the selection, or the whole text, with plan-only mode on: nothing executes and
    /// the Execution plan tab becomes active (P2-001 §7.1). Errors go to Messages.</summary>
    internal Task DisplayEstimatedPlanAsync()
    {
        var (sql, firstLine) = CaptureText();
        return ExecuteSqlAsync(sql, firstLine, RunKind.EstimatedPlan);
    }

    internal async Task ExecuteQueryShortcutAsync(string commandName)
    {
        if (!_queryShortcuts.TryGetValue(commandName, out var configured) || string.IsNullOrWhiteSpace(configured))
            return;
        var active = ActiveEditor;
        var selected = active.TextArea.Selection.IsEmpty
            ? null
            : active.TextArea.Selection is AvaloniaEdit.Editing.RectangleSelection rectSelection
                ? EditorRectangularSelection.GetRectangularText(active, rectSelection, "\n")
                : active.TextArea.Selection.GetText();
        var batch = QueryShortcutCatalog.BuildBatch(configured, selected);
        if (string.IsNullOrWhiteSpace(batch))
            return;
        await ExecuteSqlAsync(batch, 1);
    }

    private async Task ExecuteSqlAsync(string sql, int firstLine, RunKind kind = RunKind.Execute)
    {
        if (IsExecuting || _preparing || IsClosed)
            return;
        var parseOnly = kind == RunKind.Parse;
        // A parse or an estimated plan returns no result sets, so the pane shows only Messages and the plan.
        var destination = kind == RunKind.Execute ? Destination : ResultDestination.Grid;
        ReportTarget? reportTarget = null;
        if (Session == null && !parseOnly && _reconnectSource != null)
        {
            // A pending silent reconnect waits for the Save Results chooser, so canceling it leaves
            // the editor, its status bar and the previous results unchanged (RS-003 §7, QE-003 §7).
            if (destination == ResultDestination.File && (reportTarget = await PickReportTargetAsync()) == null)
                return;
            if (IsClosed)
            {
                reportTarget?.File.Dispose();
                return;
            }
            await ReconnectAsync();
        }
        if (IsClosed)
        {
            reportTarget?.File.Dispose();
            return;
        }
        if (Session == null && (parseOnly || !await ConnectAsync()))
        {
            reportTarget?.File.Dispose();
            return;
        }
        ResultsFileWriter? report = null;
        string? reportDisplayPath = null;
        if (destination == ResultDestination.File)
        {
            reportTarget ??= await PickReportTargetAsync();
            if (reportTarget == null)
                return;
            try
            {
                reportDisplayPath = reportTarget.File.TryGetLocalPath() ?? reportTarget.File.Name;
                report = await OpenReportAsync(reportTarget);
            }
            finally
            {
                reportTarget.File.Dispose();
            }
            if (report == null)
                return;
        }
        if (IsClosed)
        {
            report?.Dispose();
            return;
        }
        var run = _gate.Begin();
        var execution = _execution = new CancellationTokenSource();
        _cancelRequest = null;
        IsExecuting = true;
        _hasRun = true;
        _runDestination = destination;
        _resultSets = 0;
        _runErrors = false;
        _userCancellationRequested = false;
        _reportFailed = false;
        _reportError = null;
        _reportDisplayPath = reportDisplayPath;
        _batchHasOutput = false;
        _runDatabaseUnknown = false;
        _showCompletionTime = _queryOptions.ShowCompletionTime;
        _suppressProviderHeaders = _queryOptions.SuppressProviderMessageHeaders;
        _runGridOptions = _queryOptions.Grid;
        _runTextOptions = _queryOptions.Text;
        if (Session is { } multiserverTarget)
            multiserverTarget.MultiserverOptions = _queryOptions.Multiserver;
        _gridColumnTypes = [];
        _planBatches.Clear();
        _planBatch = [];
        _runActualPlan = kind == RunKind.Execute && _includeActualPlan;
        _liveTracker = null;
        _liveShown = false;
        _pane.JsonInTextAsLink = _runGridOptions.DisplayJsonAsHyperlink;
        _pane.RetainLineBreaksOnCopy = _runGridOptions.RetainLineBreaksOnCopyOrSave;
        _pane.QuoteCsvOnSave = _runGridOptions.QuoteCsvStrings;
        _pane.ScrollTextAsReceived = _runTextOptions.ScrollAsReceived;
        _afterResultSet = false;
        _resultSetHasText = false;
        _rowsSinceRefresh = 0;
        _textTrailingBreaks = 3;
        _grid = null;
        _formatter = null;
        _report = report;
        _pane.Clear(destination);
        var separateTab = destination == ResultDestination.Grid
            ? _runGridOptions.DisplayResultsInSeparateTab
            : destination == ResultDestination.Text && _runTextOptions.DisplayResultsInSeparateTab;
        view.SetResultsPresentation(separateTab);
        _pane.ShowTabs(ResultTabs.For(destination, ResultRunState.Executing, 0, TextMessagesSeparated));
        view.ResultsVisible = true;
        if (_reestablishedSession != null && ReferenceEquals(_reestablishedSession, Session))
            Message(language["ConnectionReestablishedMessage"]);
        _reestablishedSession = null;
        if (kind == RunKind.Execute && !string.IsNullOrEmpty(sql))
        {
            if (destination == ResultDestination.Grid && _runGridOptions.IncludeQuery)
                _pane.AppendMessage(sql);
            else if (destination != ResultDestination.Grid && _runTextOptions.IncludeQuery)
                WriteText(sql.ReplaceLineEndings("\n") + "\n");
        }
        _returnedRows = 0;
        _lastCompletedAt = null;
        _lastStartedAt = DateTimeOffset.Now;
        _elapsed.Restart();
        RefreshStatusMetrics();
        view.SetStatus("QueryExecutingStatus");
        _gridRefresh.Start();
        UpdateTitle();
        ConnectionChanged?.Invoke(this, EventArgs.Empty);
        _refreshCommands();
        await (_running = RunAsync(Session!, sql, firstLine, run, execution, kind));
    }

    /// <summary>The text Execute sends and the editor line it starts on (QE-003 §7 What text is
    /// executed). A box selection yields its fragments joined by line breaks.</summary>
    private (string Text, int FirstLine) CaptureText()
    {
        var active = ActiveEditor;
        var selection = active.TextArea.Selection;
        if (selection.IsEmpty)
            return (active.Text, 1);

        var text = selection is AvaloniaEdit.Editing.RectangleSelection rectSelection
            ? EditorRectangularSelection.GetRectangularText(active, rectSelection, "\n")
            : selection.GetText();
        return (text, Math.Min(selection.StartPosition.Line, selection.EndPosition.Line));
    }

    internal void SetAvailableDatabases(IReadOnlyList<string> databases)
    {
        _databaseCache.SetManual(databases);
        ConnectionChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Fetches accessible, online databases from the server when the 30 s cache is empty
    /// or expired (QE-005 §7 Available Databases 1).</summary>
    internal async Task RefreshAvailableDatabasesAsync(bool force = false)
    {
        if (!CanSelectDatabase || Session is not { } current)
            return;
        if (!force && _databaseCache.IsFresh)
            return;
        // Share a refresh already in flight (for example the drop-down reopened before it finished).
        if (_databaseRefresh is { IsCompleted: false } pending && ReferenceEquals(_databaseRefreshSession, current))
        {
            await pending;
            return;
        }

        _databaseRefreshSession = current;
        var fetch = FetchAvailableDatabasesAsync(current);
        _databaseRefresh = fetch;
        // The selector shows its loading bar while the fetch is pending (QE-005 §7.1 †).
        if (!fetch.IsCompleted)
            ConnectionChanged?.Invoke(this, EventArgs.Empty);
        var error = await fetch;
        if (IsClosed || !ReferenceEquals(Session, current))
            return;
        ConnectionChanged?.Invoke(this, EventArgs.Empty);
        if (error != null)
        {
            await new ErrorDialog(language["AvailableDatabases"], language["ListDatabasesFailed"],
                OperationErrors.Capture(error)).ShowDialog(owner);
        }
    }

    /// <summary>Fetches the list and updates the cache. Returns the failure instead of showing it,
    /// so the loading state ends before any error dialog opens.</summary>
    private async Task<Exception?> FetchAvailableDatabasesAsync(IQuerySession current)
    {
        try
        {
            var databases = await current.ListDatabasesAsync();
            if (!IsClosed && ReferenceEquals(Session, current))
                _databaseCache.Update(databases, current.Database);
            return null;
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException or IOException)
        {
            return ex;
        }
    }

    /// <summary>Runs <c>USE [&lt;database&gt;];</c> on the editor's session. On success updates the
    /// selector, tab title and status bar; on failure shows the server error and reverts (QE-005 §7.2).</summary>
    internal async Task<bool> SelectDatabaseAsync(string database)
    {
        if (!CanSelectDatabase || Session is not { } current || string.IsNullOrWhiteSpace(database))
            return false;
        if (string.Equals(database, current.Database, StringComparison.Ordinal))
            return true;

        _isChangingDatabase = true;
        _refreshCommands();
        ConnectionChanged?.Invoke(this, EventArgs.Empty);
        try
        {
            await current.ChangeDatabaseAsync(database);
            if (IsClosed || !ReferenceEquals(Session, current))
                return false;

            SyncDatabaseFromSession(current.Database, notifyEvenIfUnchanged: true);
            return true;
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException or IOException)
        {
            if (IsClosed || !ReferenceEquals(Session, current))
                return false;

            ConnectionChanged?.Invoke(this, EventArgs.Empty);
            await new ErrorDialog(language["AvailableDatabases"], language["ChangeDatabaseFailed"],
                OperationErrors.Capture(ex)).ShowDialog(owner);
            return false;
        }
        finally
        {
            _isChangingDatabase = false;
            _refreshCommands();
            ConnectionChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void SyncDatabaseFromSession(string? database, bool notifyEvenIfUnchanged = false)
    {
        var changed = !string.Equals(database, _lastObservedDatabase, StringComparison.Ordinal);
        if (changed)
        {
            _lastObservedDatabase = database;
            if (Session is { } active)
                RememberProfile(active);
            _databaseCache.EnsureContains(database);
            _metadataCache?.RequestDatabase(database);
            UpdateTitle();
            UpdateConnectionStatusBar();
            ConnectionChanged?.Invoke(this, EventArgs.Empty);
            return;
        }

        if (notifyEvenIfUnchanged)
            ConnectionChanged?.Invoke(this, EventArgs.Empty);
    }

    internal async Task<bool> ConnectFromMenuAsync()
    {
        if (Session != null || IsExecuting || _preparing || IsClosed)
            return false;
        return await ConnectAsync();
    }

    /// <summary>Disconnects this editor's connection (QE-005 §7 Disconnect). Prompts when
    /// <c>@@TRANCOUNT &gt; 0</c> and leaves the editor connected if the user cancels.</summary>
    internal async Task<bool> DisconnectAsync()
    {
        if (IsExecuting || _preparing || IsClosed)
            return false;
        // A user disconnect also forgets a lost connection, so the next Execute shows DLG-001.
        ForgetLostConnection();
        if (Session is not { } current)
            return false;

        _preparing = true;
        _refreshCommands();
        try
        {
            if (!await ResolveOpenTransactionsAsync(current))
                return false;
            if (IsClosed)
                return false;

            Session = null;
            SetEngineMajorVersion(null);
            DismissCompletionAll();
            _lastObservedDatabase = null;
            _databaseCache.Clear();
            await DisposeMetadataCacheAsync();
            await DisposeSessionQuietlyAsync(current);
            UpdateTitle();
            UpdateConnectionStatusBar("QueryDisconnectedStatus");
            ConnectionChanged?.Invoke(this, EventArgs.Empty);
            return true;
        }
        finally
        {
            _preparing = false;
            _refreshCommands();
        }
    }

    /// <summary>Opens DLG-001 pre-filled with this editor's current or last parameters and replaces
    /// the connection on success while preserving editor text and results (QE-005 §7 Change Connection).</summary>
    internal async Task<bool> ChangeConnectionAsync()
    {
        if (IsExecuting || _preparing || IsClosed)
            return false;

        _preparing = true;
        _refreshCommands();
        try
        {
            var initial = CurrentProfile();
            var replacement = await _connect(initial);
            if (replacement == null)
                return false;
            if (IsClosed)
            {
                await DisposeSessionQuietlyAsync(replacement);
                return false;
            }

            if (Session is { } existing)
            {
                if (!await ResolveOpenTransactionsAsync(existing))
                {
                    await DisposeSessionQuietlyAsync(replacement);
                    return false;
                }
                if (IsClosed)
                {
                    await DisposeSessionQuietlyAsync(replacement);
                    return false;
                }
                await DisposeSessionQuietlyAsync(existing);
            }

            await AttachSessionAsync(replacement);
            return true;
        }
        finally
        {
            EndConnectionPreparation();
        }
    }

    private async Task<bool> ConnectAsync()
    {
        _preparing = true;
        _refreshCommands();
        view.SetStatus("QueryConnectingStatus");
        try
        {
            var connected = await _connect(CurrentProfile());
            if (connected == null)
                return false;
            if (IsClosed)
            {
                await DisposeSessionQuietlyAsync(connected);
                return false;
            }
            await AttachSessionAsync(connected);
            return true;
        }
        finally
        {
            if (!IsClosed && Session == null)
                view.SetStatus("QueryDisconnectedStatus");
            EndConnectionPreparation();
        }
    }

    /// <summary>Ends a Connect, Change Connection or reconnect: the editor is idle again, so commands
    /// and the Available Databases selector re-evaluate their state. <see cref="AttachSessionAsync"/>
    /// raised <see cref="ConnectionChanged"/> while the editor was still preparing, which left the
    /// selector disabled (QE-005 §5, §7).</summary>
    private void EndConnectionPreparation()
    {
        _preparing = false;
        _refreshCommands();
        ConnectionChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Reopens a session with the lost connection's stored parameters and restores its
    /// database and Query Options, without showing DLG-001 (QE-003 §7 Connection loss during
    /// execution). Returns false when that fails, so the caller falls back to DLG-001.</summary>
    private async Task<bool> ReconnectAsync()
    {
        if (_reconnectSource is not { } source)
            return false;
        var database = _reconnectDatabase;
        var databaseUnknown = _reconnectDatabaseUnknown;
        ForgetLostConnection();
        // The lost session changed databases before it could report which one; never guess.
        if (databaseUnknown)
            return false;
        _preparing = true;
        _refreshCommands();
        view.SetStatus("QueryConnectingStatus");
        IQuerySession? reopened = null;
        try
        {
            // A silent reconnect never prompts; Entra sign-in that needs interaction falls back to DLG-001.
            using (EntraSignIn.SuppressInteraction())
                reopened = await source.OpenSiblingAsync();
            // Run in the database the lost session was using, never silently in another one. Names
            // compare ordinally: on a case-sensitive instance, Sales and sales are different databases.
            if (!string.IsNullOrEmpty(database) &&
                !string.Equals(reopened.Database, database, StringComparison.Ordinal))
                await reopened.ChangeDatabaseAsync(database);
            // Restore Query Options before attaching. A replacement that drops here counts as a
            // failed reconnect; an option the server rejects stays pending and the run reports it.
            reopened.CommandTimeoutSeconds = _queryOptions.ExecutionTimeoutSeconds;
            var optionsApplied = false;
            try
            {
                await ApplySessionOptionBatchesAsync(reopened, _queryOptions.BuildFullSessionBatches(),
                    _queryOptions.SuppressUnsupportedSettingErrors);
                optionsApplied = true;
            }
            catch (Exception error) when ((error is DbException or InvalidOperationException or IOException) &&
                reopened.IsOpen)
            {
                // Still connected: keep the options pending so the run retries and reports them.
            }
            // Suppressed option errors can hide a drop, so check the connection itself.
            if (IsClosed || !reopened.IsOpen)
            {
                await DisposeSessionQuietlyAsync(reopened);
                return false;
            }
            await AttachSessionAsync(reopened, optionsPending: !optionsApplied);
            _reestablishedSession = reopened;
            return true;
        }
        catch (Exception error) when (error is DbException or CertificateValidationException
            or EntraSignInException or KerberosAuthenticationException or InvalidOperationException
            or IOException or NotSupportedException or TimeoutException)
        {
            if (reopened != null)
                await DisposeSessionQuietlyAsync(reopened);
            return false;
        }
        finally
        {
            if (!IsClosed && Session == null)
                view.SetStatus("QueryDisconnectedStatus");
            EndConnectionPreparation();
        }
    }

    private void ForgetLostConnection()
    {
        _reconnectSource = null;
        _reconnectDatabase = null;
        _reconnectDatabaseUnknown = false;
    }

    /// <summary>Makes <paramref name="connected"/> the editor's session. Without
    /// <paramref name="optionsPending"/> the Query Options are applied quietly here; otherwise the
    /// caller already tried and reports whether they still need to be applied.</summary>
    private async Task AttachSessionAsync(IQuerySession connected, bool? optionsPending = null)
    {
        ForgetLostConnection();
        _reestablishedSession = null;
        await DisposeMetadataCacheAsync();
        Session = connected;
        RememberProfile(connected);
        connected.CommandTimeoutSeconds = _queryOptions.ExecutionTimeoutSeconds;
        _sessionOptionsPending = true;
        SetEngineMajorVersion(connected.EngineMajorVersion);
        _lastObservedDatabase = connected.Database;
        _databaseCache.Reset(connected.Database);
        StartMetadataCache(connected);
        UpdateTitle();
        _elapsed.Reset();
        _lastCompletedAt = null;
        _lastStartedAt = null;
        _returnedRows = 0;
        UpdateConnectionStatusBar("QueryConnectedStatus");
        ConnectionChanged?.Invoke(this, EventArgs.Empty);
        if (optionsPending is { } pending)
        {
            _sessionOptionsPending = pending;
            return;
        }
        await ApplySessionOptionsQuietlyAsync(connected, _queryOptions.BuildFullSessionBatches(),
            _queryOptions.SuppressUnsupportedSettingErrors);
    }

    private void StartMetadataCache(IQuerySession session)
    {
        if (session.CreateMetadataSource() is not { } source)
            return;
        _metadataCache = new IntelliSenseMetadataCache(source);
        _metadataCache.RequestDatabase(session.Database);
    }

    /// <summary>Rebuilds the local cache for the current database (Ctrl+Shift+R; QE-004 §7 Metadata cache 2).</summary>
    internal void RefreshLocalCache()
    {
        if (!IsIntelliSenseActive || _metadataCache is not { } cache)
            return;
        DismissCompletionAll();
        cache.Refresh(Session?.Database);
    }

    private void OnIntelliSenseStateChanged()
    {
        if (!IsIntelliSenseActive)
            DismissCompletionAll();
        ScheduleDiagnostics();
        ToggleStateChanged?.Invoke(this, EventArgs.Empty);
        _refreshCommands();
    }

    private SqlCompletionResult ProvideCompletion(string text, int caretOffset)
    {
        if (Session is not { } session || !IsIntelliSenseActive)
            return SqlCompletionResult.Empty(caretOffset);

        return SqlCompletionEngine.Complete(
            text,
            caretOffset,
            _metadataCache?.Snapshot,
            SqlVocabulary.ForEngineVersion(session.EngineMajorVersion),
            editor.CompletionPolicy,
            _queryOptions.BatchSeparator,
            session.EngineMajorVersion);
    }

    private SqlParameterInfo? ProvideParameterInfo(string text, int offset, bool proceduresOnly)
    {
        if (Session is not { } session || !IsIntelliSenseActive)
            return null;

        return SqlCompletionEngine.GetParameterInfo(
            text,
            offset,
            _metadataCache?.Snapshot,
            _queryOptions.BatchSeparator,
            session.EngineMajorVersion,
            proceduresOnly);
    }

    private bool TryRefreshParameterInfo(
        SqlParameterInfo current,
        string callText,
        int caretOffset,
        Func<string> fullScriptProvider,
        out SqlParameterInfo? refreshed)
    {
        if (Session is not { } session || !IsIntelliSenseActive)
        {
            refreshed = null;
            return true;
        }

        return SqlCompletionEngine.TryRefreshParameterInfo(
            current,
            callText,
            caretOffset,
            _metadataCache?.Snapshot,
            out refreshed,
            fullScriptProvider,
            _queryOptions.BatchSeparator,
            session.EngineMajorVersion);
    }

    private SqlQuickInfo? ProvideQuickInfo(string text, int offset)
    {
        if (Session is not { } session || !IsIntelliSenseActive)
            return null;

        return SqlCompletionEngine.GetQuickInfo(
            text,
            offset,
            _metadataCache?.Snapshot,
            _queryOptions.BatchSeparator,
            session.EngineMajorVersion);
    }

    private async Task DisposeMetadataCacheAsync()
    {
        var cache = _metadataCache;
        _metadataCache = null;
        if (cache != null)
            await cache.DisposeAsync();
    }

    /// <summary>P2-003 §7.4 (Ctrl+Shift+M): collects values for the active editor's template
    /// parameters and replaces every occurrence on OK as one undo step. Cancel changes nothing.</summary>
    internal async Task<bool> SpecifyTemplateParametersAsync()
    {
        var editor = ActiveEditor;
        if (IsClosed || editor.IsReadOnly || editor.Document is not { } document)
            return false;

        var dialog = new TemplateParametersDialog(language, TemplateParameters.Find(document.Text));
        var values = await dialog.ShowDialog<IReadOnlyDictionary<string, string>?>(owner);
        if (values == null || IsClosed || !ReferenceEquals(editor.Document, document))
            return false;
        var replaced = editor.ReplaceTemplateParameters(values);
        editor.TextArea.Focus();
        return replaced;
    }

    internal async Task<bool> ShowQueryOptionsAsync()
    {
        if (IsExecuting || _preparing || IsClosed)
            return false;

        _preparing = true;
        _refreshCommands();
        try
        {
            var dialog = new QueryOptionsDialog(language, _queryOptions, QueryExecutionOptions.FromDefaults(settings));
            var updated = await dialog.ShowDialog<QueryExecutionOptions?>(owner);
            if (updated == null || IsClosed)
                return false;
            return await ApplyQueryOptionsAsync(updated);
        }
        finally
        {
            _preparing = false;
            _refreshCommands();
        }
    }

    internal async Task<bool> ApplyQueryOptionsAsync(QueryExecutionOptions next)
    {
        var normalized = QueryExecutionOptions.Normalize(next);
        var batches = _sessionOptionsPending
            ? normalized.BuildFullSessionBatches()
            : normalized.BuildChangedSessionBatches(_queryOptions);

        if (Session is { } current)
        {
            if (batches.Count > 0)
            {
                try
                {
                    await ApplySessionOptionBatchesAsync(current, batches, normalized.SuppressUnsupportedSettingErrors);
                    if (IsClosed || !ReferenceEquals(Session, current))
                        return false;
                }
                catch (Exception ex) when (ex is DbException or InvalidOperationException or IOException)
                {
                    if (IsClosed || !ReferenceEquals(Session, current))
                        return false;
                    await new ErrorDialog(language["QueryOptionsDialogTitle"], language["QueryOptionsApplyFailed"],
                        OperationErrors.Capture(ex)).ShowDialog(owner);
                    return false;
                }
            }

            _sessionOptionsPending = false;
            current.CommandTimeoutSeconds = normalized.ExecutionTimeoutSeconds;
        }

        _queryOptions = normalized;
        SetBatchSeparator(normalized.BatchSeparator);
        ScheduleDiagnostics();
        return true;
    }

    private async Task ApplySessionOptionsQuietlyAsync(IQuerySession current, IReadOnlyList<string> batches,
        bool suppressUnsupportedErrors)
    {
        if (batches.Count == 0)
        {
            _sessionOptionsPending = false;
            return;
        }
        try
        {
            await ApplySessionOptionBatchesAsync(current, batches, suppressUnsupportedErrors);
            if (!IsClosed && ReferenceEquals(Session, current))
                _sessionOptionsPending = false;
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException or IOException)
        {
            // Keep pending so the next execution retries or reports connection failure normally.
        }
    }

    private static async Task ApplySessionOptionBatchesAsync(IQuerySession current, IReadOnlyList<string> batches,
        bool suppressUnsupportedErrors, CancellationToken cancellationToken = default)
    {
        foreach (var batch in batches)
        {
            if (string.IsNullOrWhiteSpace(batch))
                continue;
            if (!suppressUnsupportedErrors)
            {
                await current.ApplyOptionsAsync(batch, cancellationToken);
                continue;
            }
            try
            {
                await current.ApplyOptionsAsync(batch, cancellationToken);
            }
            catch (DbException)
            {
                foreach (var statement in batch.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    try
                    {
                        await current.ApplyOptionsAsync(statement, cancellationToken);
                    }
                    catch (DbException)
                    {
                        // Suppressed per "Suppress error messages from unsupported settings" (QE-008 §5).
                    }
                }
            }
        }
    }

    private ConnectionProfile? CurrentProfile()
    {
        if (Session is { } current)
        {
            if (current.Profile is { } profile)
                return string.IsNullOrEmpty(current.Database) ? profile : profile with { Database = current.Database };
            return new ConnectionProfile(current.Server, current.Login)
            {
                Database = current.Database,
                CustomColor = current.CustomColor
            };
        }
        return _lastProfile;
    }

    private void RememberProfile(IQuerySession current)
    {
        _lastProfile = current.Profile is { } profile
            ? (string.IsNullOrEmpty(current.Database) ? profile : profile with { Database = current.Database })
            : new ConnectionProfile(current.Server, current.Login)
            {
                Database = current.Database,
                CustomColor = current.CustomColor
            };
    }

    private void UpdateConnectionStatusBar(string? statusKey = null)
    {
        if (statusKey != null)
            view.SetStatus(statusKey);
        if (Session is { } current)
        {
            var loginDisplay = language.Format("QueryStatusLoginFormat", current.Login, current.Spid);
            var isEncrypted = EditorStatusBarOptions.IsConnectionEncrypted(current.IsEncrypted, current.Profile?.Encryption);
            view.UpdateConnectionStatus(current.Server, current.EngineVersion, current.EngineProductLevel,
                loginDisplay, _lastObservedDatabase, current.CustomColor, isEncrypted);
        }
        else
        {
            view.UpdateConnectionStatus(null, null, null, null, null, null, isEncrypted: false);
        }
        RefreshStatusMetrics();
    }

    private void RefreshStatusMetrics()
    {
        view.UpdateStatusMetrics(Session != null, _elapsed.Elapsed, _returnedRows, _lastCompletedAt);
        PropertiesChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Properties window entries for the active query document (SH-008 §7, P2-001 §5):
    /// the selected execution plan operator while the Execution plan tab is visible and active,
    /// otherwise the current query connection properties.</summary>
    internal IReadOnlyList<PropertyGridEntry> GetProperties(Func<string, string> localize, CultureInfo culture)
    {
        if (IsClosed)
            return [];
        if (view.ResultsVisible && _pane.SelectedPlanOperator is { } selectedOperator)
            return ExecutionPlanOperatorProperties.Build(selectedOperator, localize, culture);
        return QueryConnectionProperties.Build(GetPropertiesSnapshot(), localize, culture);
    }

    /// <summary>Connection and last-run state for the Properties window (SH-008 §4, §7), or null when the
    /// editor has never been connected.</summary>
    internal QueryConnectionSnapshot? GetPropertiesSnapshot()
    {
        if (IsClosed)
            return null;
        var started = _lastStartedAt;
        if (Session is { } current)
        {
            return new QueryConnectionSnapshot(current.Server, current.Login)
            {
                IsOpen = true,
                Spid = current.Spid,
                ServerVersion = current.EngineVersion,
                IsEncrypted = current.IsEncrypted,
                TdsProtocolVersion = current.TdsProtocolVersion,
                SessionTracingId = current.SessionTracingId,
                StartTime = started,
                FinishTime = _lastCompletedAt,
                Elapsed = started is null ? null : _elapsed.Elapsed,
                RowsReturned = _returnedRows
            };
        }
        return _lastProfile is { } profile
            ? new QueryConnectionSnapshot(profile.Server, profile.Login)
            {
                StartTime = started,
                FinishTime = _lastCompletedAt,
                Elapsed = started is null ? null : _elapsed.Elapsed,
                RowsReturned = _returnedRows
            }
            : null;
    }

    private async Task<bool> ResolveOpenTransactionsAsync(IQuerySession current, Action? beforePrompt = null)
    {
        if (!CheckOpenTransactions)
            return true;

        int? openCount;
        try
        {
            openCount = await current.GetOpenTransactionCountAsync();
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException or IOException)
        {
            // A broken connection cannot report or commit transactions; allow disconnecting.
            return true;
        }

        if (openCount is <= 0)
            return true;

        beforePrompt?.Invoke();
        var choice = await PromptUncommittedTransactionsAsync();
        if (choice == UncommittedTransactionChoice.Cancel)
            return false;

        if (choice == UncommittedTransactionChoice.Commit)
        {
            try
            {
                await current.CommitTransactionsAsync();
            }
            catch (Exception ex) when (ex is DbException or InvalidOperationException or IOException)
            {
                await new ErrorDialog(language["ProductName"], language["CommitTransactionsFailed"],
                    OperationErrors.Capture(ex)).ShowDialog(owner);
                return false;
            }
        }

        return true;
    }

    private Task<UncommittedTransactionChoice> PromptUncommittedTransactionsAsync()
    {
        var message = new TextBlock { TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        message.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "UncommittedTransactionsPrompt"));
        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8
        };
        var dialog = new Window
        {
            Name = "UncommittedTransactionsDialog",
            Width = 440,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Thickness(16),
                Spacing = 16,
                Children = { message, actions }
            }
        };
        dialog.Bind(Window.TitleProperty, LocExtension.Bind(language, "ProductName"));
        dialog.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "UncommittedTransactionsPrompt"));

        var yes = AddButton("Yes", "UncommittedTransactionsYes", UncommittedTransactionChoice.Commit);
        yes.IsDefault = true;
        yes.Classes.Add("accent");
        AddButton("No", "UncommittedTransactionsNo", UncommittedTransactionChoice.Rollback);
        AddButton("Cancel", "ConnectionCancel", UncommittedTransactionChoice.Cancel).IsCancel = true;

        return dialog.ShowDialog<UncommittedTransactionChoice>(owner);

        Button AddButton(string name, string key, UncommittedTransactionChoice choice)
        {
            var button = new Button
            {
                Name = name,
                MinWidth = 80,
                HorizontalContentAlignment = HorizontalAlignment.Center
            };
            button.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, key));
            button.Click += (_, _) => dialog.Close(choice);
            actions.Children.Add(button);
            return button;
        }
    }

    private static async Task DisposeSessionQuietlyAsync(IQuerySession session)
    {
        try
        {
            await session.DisposeAsync();
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException or IOException)
        {
            // Disconnecting must not fail on a broken connection.
        }
    }

    private async Task RunAsync(IQuerySession current, string sql, int firstLine, long run,
        CancellationTokenSource execution, RunKind kind)
    {
        var parseOnly = kind == RunKind.Parse;
        BatchResult result;
        var sqlCmdMode = _sqlCmdMode;
        SqlCmdRunState? sqlCmdRun = null;
        var actualPlan = _runActualPlan;
        // P2-001 §7.3, §9: a live run executes with STATISTICS XML ON, which also turns on the server's operator
        // profiling, and samples the session from a second connection until the run ends.
        var liveSource = kind == RunKind.Execute && _includeLiveStatistics
            ? current.CreateLiveQueryStatisticsSource()
            : null;
        using var liveStop = liveSource is null
            ? null
            : CancellationTokenSource.CreateLinkedTokenSource(execution.Token);
        var livePoll = Task.CompletedTask;
        if (liveSource is not null)
        {
            var tracker = _liveTracker = new LiveQueryStatisticsTracker();
            livePoll = PollLiveStatisticsAsync(liveSource, tracker, current.Spid, run, liveStop!.Token);
        }
        try
        {
            var cancellationToken = execution.Token;
            if (_sessionOptionsPending)
            {
                await ApplySessionOptionBatchesAsync(current, _queryOptions.BuildFullSessionBatches(),
                    _queryOptions.SuppressUnsupportedSettingErrors, cancellationToken);
                _sessionOptionsPending = false;
            }
            current.CommandTimeoutSeconds = _queryOptions.ExecutionTimeoutSeconds;
            // P2-008 §7: SQLCMD mode applies commands and $(var) before batches are sent.
            var batches = sqlCmdMode
                ? SqlCmdScript.Split(sql, _queryOptions.BatchSeparator, options: SqlCmdScriptOptions())
                : BatchSplitter.Split(sql, _queryOptions.BatchSeparator);
            sqlCmdRun = batches.FirstOrDefault()?.SqlCmdRun;
            if (sqlCmdRun is not null)
                await PrepareSqlCmdRunAsync(batches);
            result = sqlCmdRun is not null && batches.Any(batch => batch.SqlCmdActions.OfType<SqlCmdConnect>().Any())
                ? await RunSqlCmdSegmentsAsync(current, batches, RunOn, PostEvent, cancellationToken)
                : await RunOn(current, batches, PostEvent);

            Task<BatchResult> RunOn(IQuerySession session, IReadOnlyList<ScriptBatch> segment, Action<BatchEvent> receive)
            {
                if (parseOnly)
                    return session.ParseAsync(segment, receive, firstLine, cancellationToken);
                if (kind == RunKind.EstimatedPlan)
                    return session.DisplayEstimatedPlanAsync(segment, receive, firstLine, cancellationToken);
                if (actualPlan || liveSource is not null)
                    return session.ExecuteWithActualPlanAsync(segment, receive, _includeClientStatistics, firstLine, cancellationToken);
                if (_includeClientStatistics)
                    return session.ExecuteWithStatisticsAsync(segment, receive, firstLine, cancellationToken);
                return BatchScriptRunner.RunAsync(session, segment, receive, firstLine, cancellationToken);
            }

            void PostEvent(BatchEvent item) =>
                Dispatcher.UIThread.Post(() => Receive(run, item, cancellationToken));
        }
        catch (OperationCanceledException) when (execution.IsCancellationRequested)
        {
            // The session exited without reporting whether the connection is reusable.
            result = new BatchResult(BatchOutcome.Canceled, false);
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException)
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (!_gate.Accepts(run) || execution.IsCancellationRequested)
                    return;
                _runErrors = true;
                Message(ex.Message, isError: true);
            });
            // A session whose connection closed under it is lost, not reusable (QE-003 §7).
            result = new BatchResult(BatchOutcome.Failed, !parseOnly && current.IsOpen);
        }
        finally
        {
            // P2-008 §7.3: :out and :error files close when the run ends.
            sqlCmdRun?.Dispose();
            if (liveStop is not null)
            {
                // Every sample is posted before the run's completion.
                await liveStop.CancelAsync();
                await livePoll;
            }
        }
        // Posted after every event of this run, so the status is applied last.
        PostRunCompletion(() => FinishRunAsync(run, execution, result, kind));
    }

    /// <summary>Samples <paramref name="spid"/> every poll interval and shows the live plan while the run lasts
    /// (P2-001 §7.3, §9). A failed sample is reported once in Messages and ends sampling for the run.</summary>
    private async Task PollLiveStatisticsAsync(ILiveQueryStatisticsSource source, LiveQueryStatisticsTracker tracker,
        int spid, long run, CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var sample = await source.SampleAsync(spid, cancellationToken);
                if (cancellationToken.IsCancellationRequested)
                    break;
                Dispatcher.UIThread.Post(() => ShowLiveSample(run, tracker, sample));
                await Task.Delay(LiveStatisticsPollInterval, cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        // Any sampling failure (permissions, sign-in, a lost sampling connection) must leave the run itself alone.
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (!cancellationToken.IsCancellationRequested)
            {
                Dispatcher.UIThread.Post(() =>
                {
                    if (_gate.Accepts(run) && ReferenceEquals(_liveTracker, tracker))
                        Message(language.Format("LiveQueryStatisticsUnavailable", ex.Message), isError: true);
                });
            }
        }
        finally
        {
            try
            {
                await source.DisposeAsync();
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // Closing the sampling connection must not fail the run.
            }
        }
    }

    private void ShowLiveSample(long run, LiveQueryStatisticsTracker tracker, LiveQuerySample? sample)
    {
        if (IsClosed || !_gate.Accepts(run) || !ReferenceEquals(_liveTracker, tracker) || !tracker.Apply(sample))
            return;
        // The plan appears when the statement starts and becomes the selected tab once per run.
        _pane.ShowLiveStatistics(tracker.Build(), activate: !_liveShown);
        _liveShown = true;
    }

    private void CancelExecution()
    {
        if (_execution is not { } execution || _userCancellationRequested || IsClosed)
            return;
        _userCancellationRequested = true;
        _gate.Cancel();
        _gridRefresh.Stop();
        _elapsed.Stop();
        RefreshStatusMetrics();
        _pane.DiscardPendingText();
        RequestExecutionStop(execution);
        view.SetStatus("QueryCancellingStatus");
        _refreshCommands();
    }

    private Task RequestExecutionStop(CancellationTokenSource execution) =>
        _cancelRequest ??= execution.CancelAsync();

    private sealed record ReportTarget(IStorageFile File, ResultsFileOptions Options);

    /// <summary>Shows the Save Results encoding/line-ending dialog and native chooser (RS-003 §4, §7).
    /// Returns null when the user cancels either dialog.</summary>
    private async Task<ReportTarget?> PickReportTargetAsync()
    {
        _preparing = true;
        _refreshCommands();
        try
        {
            var dialog = new ResultsFileSaveDialog(language, ResultsFileOptions.Default);
            var options = await dialog.ShowDialog<ResultsFileOptions?>(owner);
            if (options == null || IsClosed)
                return null;

            using var startFolder = await GetResultsFolderAsync();
            var file = await PickFile(ResultsFileSaveDialog.PickerOptions(language, _number, startFolder));
            if (file == null || IsClosed)
                return null;

            return new ReportTarget(file, options);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await ShowReportFileErrorAsync(ex);
            return null;
        }
        finally
        {
            _preparing = false;
            _refreshCommands();
        }
    }

    private async Task<ResultsFileWriter?> OpenReportAsync(ReportTarget target)
    {
        _preparing = true;
        _refreshCommands();
        try
        {
            var stream = await OpenReportStream(target.File);
            try
            {
                return new ResultsFileWriter(stream, target.Options);
            }
            catch
            {
                await stream.DisposeAsync();
                throw;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await ShowReportFileErrorAsync(ex);
            return null;
        }
        finally
        {
            _preparing = false;
            _refreshCommands();
        }
    }

    private Task ShowReportFileErrorAsync(Exception error) =>
        new ErrorDialog(language["ResultsFile"], language["ResultsFileFailed"],
            [new OperationError(error.Message)]).ShowDialog(owner);

    private Task ShowReportWriteErrorAsync(Exception error) =>
        new ErrorDialog(language["ResultsFile"], language["ResultsFileWriteFailed"],
            [new OperationError(error.Message)]).ShowDialog(owner);

    private async Task<IStorageFolder?> GetResultsFolderAsync(string? lastFolder = null)
    {
        var configured = settings?.Get(SettingsStore.QueryResultsDirectory);
        if (string.IsNullOrWhiteSpace(configured))
            configured = SettingsStore.QueryResultsDirectory.DefaultValue;
        foreach (var folder in new[] { lastFolder, configured })
        {
            if (Path.IsPathFullyQualified(folder ?? string.Empty) && Directory.Exists(folder) &&
                await owner.StorageProvider.TryGetFolderFromPathAsync(folder!) is { } location)
                return location;
        }
        return null;
    }

    private void Receive(long run, BatchEvent item, CancellationToken cancellationToken)
    {
        if (!_gate.Accepts(run) || cancellationToken.IsCancellationRequested)
            return;
        switch (item)
        {
            case BatchEvent.Columns columns:
                _batchHasOutput = true;
                StartResultSet(columns.Items);
                break;
            case BatchEvent.Row row when _runDestination == ResultDestination.Grid:
                _returnedRows++;
                if (_grid == null)
                    break;
                _grid.Store.Append(_runGridOptions.ApplyRowLimits(row.Cells, _gridColumnTypes));
                if (++_rowsSinceRefresh >= GridRefreshRows)
                    RefreshGrids();
                break;
            case BatchEvent.Row row:
                _returnedRows++;
                if (_formatter != null)
                {
                    WriteText(_formatter.Row(row.Cells));
                    _resultSetHasText = true;
                }
                break;
            case BatchEvent.SetEnd:
                if (_runDestination == ResultDestination.Grid)
                {
                    if (_grid != null)
                        RefreshGrids();
                }
                else if (_formatter != null && _resultSetHasText)
                {
                    WriteText("\n");
                }
                RefreshStatusMetrics();
                _afterResultSet = _grid != null || _formatter != null;
                break;
            case BatchEvent.RowCount { Count: >= 0 } count:
                _batchHasOutput = true;
                var rows = language.Format(count.Count == 1 ? "RowAffectedMessage" : "RowsAffectedMessage",
                    count.Count.ToString(CultureInfo.InvariantCulture));
                if (WritesToMessagesPane)
                    _pane.AppendMessage(rows, surroundWithBlankLines: true);
                if (WritesMessagesToTextStream)
                    WriteText(_afterResultSet ? rows + "\n\n" : rows + "\n");
                _afterResultSet = false;
                break;
            case BatchEvent.Diagnostic message:
                _batchHasOutput = true;
                ReportDiagnostic(message);
                break;
            case BatchEvent.DatabaseChanged changed:
                _runDatabaseUnknown = false;
                SyncDatabaseFromSession(changed.Database);
                break;
            case BatchEvent.DatabaseUnknown:
                _runDatabaseUnknown = true;
                break;
            case BatchEvent.Plan plan:
                _batchHasOutput = true;
                _planBatch.Add(plan.Xml);
                break;
            case BatchEvent.BatchEnd end:
                if (_planBatch.Count > 0)
                {
                    _planBatches.Add(_planBatch);
                    _planBatch = [];
                }
                if (end.Success && !_batchHasOutput)
                    Message(language["CommandsCompletedMessage"]);
                _batchHasOutput = false;
                // A lost connection is already closed here and reports its initial catalog, not the
                // database it last used; keep the last live value so a reconnect restores it (QE-003 §7).
                if (Session is { IsOpen: true } open)
                    SyncDatabaseFromSession(open.Database);
                break;
            case BatchEvent.LoopStart:
                Message(language["ExecutionLoopStartMessage"]);
                break;
            case BatchEvent.LoopEnd loop:
                Message(language.Format("ExecutionLoopEndMessage", loop.Count));
                break;
            case BatchEvent.ScriptIssue issue:
                ReportScriptIssue(issue);
                break;
            case BatchEvent.SqlCmdOutput output:
                _batchHasOutput = true;
                if (output.IsError)
                    _runErrors = true;
                Message(output.Text, output.IsError);
                break;
            case BatchEvent.SqlCmdNotice notice:
                ReportSqlCmdNotice(notice);
                break;
        }
    }

    /// <summary>Shows the plans this run captured in the Execution plan tab (P2-001 §4, §7). After a live run the
    /// Live Query Statistics tab shows the actual plan, or its last sample when the server returned no plan
    /// (P2-001 §7.3); the Execution plan tab appears only with Include Actual Execution Plan on.</summary>
    private void ShowCapturedPlan(bool activate)
    {
        if (_planBatch.Count > 0)
        {
            _planBatches.Add(_planBatch);
            _planBatch = [];
        }
        var live = _liveTracker;
        _liveTracker = null;
        ExecutionPlan? plan = null;
        if (_planBatches.Count > 0)
        {
            try
            {
                plan = ExecutionPlan.Parse(_planBatches);
            }
            catch (FormatException ex)
            {
                _pane.AppendMessage(language.Format("ExecutionPlanUnreadable", ex.Message), isError: true);
            }
        }
        if (live is not null)
        {
            live.CompleteAll();
            var final = plan is { Statements.Count: > 0 } ? plan : live.Build();
            _pane.ShowLiveStatistics(final, activate: false);
            if (!_runActualPlan)
                return;
        }
        if (plan is not null)
            _pane.ShowExecutionPlan(plan, activate);
    }

    /// <summary>Shows a SQLCMD-mode issue in Messages (P2-008 §7); errors link to their editor line.</summary>
    private void ReportScriptIssue(BatchEvent.ScriptIssue issue)
    {
        _batchHasOutput = true;
        var text = issue.Kind switch
        {
            SqlCmdIssueKind.UndefinedVariable => language.Format("SqlCmdVariableNotDefinedMessage", issue.Argument),
            SqlCmdIssueKind.SyntaxError => language.Format("SqlCmdSyntaxErrorMessage", issue.Argument),
            SqlCmdIssueKind.IncludeFailed => language.Format("SqlCmdIncludeFailedMessage", issue.Argument),
            SqlCmdIssueKind.IncludeTooDeep => language.Format("SqlCmdIncludeTooDeepMessage", issue.Argument, SqlCmdScript.MaxIncludeDepth),
            _ => language["SqlCmdCommandNotSupportedMessage"]
        };
        var isError = issue.Kind != SqlCmdIssueKind.UnsupportedCommand;
        if (isError)
            _runErrors = true;
        Message(text, isError, isError ? issue.Line : null);
    }

    private void ReportDiagnostic(BatchEvent.Diagnostic message)
    {
        string text = message.Text;
        bool isError = message.Severity > 10;
        int? editorLine = null;
        if (isError)
        {
            _runErrors = true;
            if (message.Line > 0 && message.Procedure is null or "")
                editorLine = message.Line;
            if (message.Number > 0)
            {
                string header = string.IsNullOrEmpty(message.Procedure)
                    ? language.Format("ErrorMessageHeader", message.Number, message.Severity, message.State, message.Line)
                    : language.Format("ProcedureErrorMessageHeader", message.Number, message.Severity,
                        message.State, message.Procedure, message.Line);
                text = header + "\n" + text;
            }
        }
        if (!_suppressProviderHeaders)
            text = language.Format("ProviderMessageHeader", "Microsoft.Data.SqlClient", text);
        Message(text, isError, editorLine);
    }

    private async void OnSaveTextResultsRequested(object? sender, EventArgs e) =>
        await SaveTextResultsAsAsync();

    /// <summary>Saves the entire Results to Text view to a file chosen by the user
    /// (.rpt default, or .txt; RS-003 §7 Save Results As from the text view).</summary>
    internal async Task<bool> SaveTextResultsAsAsync()
    {
        if (IsClosed)
            return false;
        var text = _pane.ResultsText;
        using var startFolder = await GetResultsFolderAsync() ?? await GetInitialFolder();
        var file = await PickFile(new FilePickerSaveOptions
        {
            Title = language["SaveResultsTitle"],
            SuggestedFileName = language.Format("ResultsFileName", _number),
            SuggestedStartLocation = startFolder,
            DefaultExtension = "rpt",
            FileTypeChoices =
            [
                new FilePickerFileType(language["ReportFiles"]) { Patterns = ["*.rpt"] },
                new FilePickerFileType(language["TextFiles"]) { Patterns = ["*.txt"] },
                new FilePickerFileType(language["AllFiles"]) { Patterns = ["*"] }
            ]
        });
        if (file == null)
            return false;
        try
        {
            await using var stream = await OpenReportStream(file);
            if (stream.CanSeek)
                stream.SetLength(0);
            await using var writer = new StreamWriter(stream, new UTF8Encoding(true), leaveOpen: true);
            await writer.WriteAsync(text.ReplaceLineEndings("\n"));
            (owner as MainWindow)?.Status.ShowItemsSaved();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await new ErrorDialog(language["SaveResultsTitle"], language["SaveResultsFailed"],
                [new OperationError(ex.Message)]).ShowDialog(owner);
            return false;
        }
    }

    private void NavigateToEditor(int? lineNumber)
    {
        view.SelectQueryTab();
        var active = ActiveEditor;
        if (lineNumber is int target)
        {
            var line = active.Document.GetLineByNumber(Math.Clamp(target, 1, active.Document.LineCount));
            active.Select(line.Offset, line.Length);
            active.ScrollToLine(line.LineNumber);
        }
        active.TextArea.Focus();
    }

    private bool TextMessagesSeparated =>
        _runDestination == ResultDestination.Text && _runTextOptions.DisplayStatusMessagesInSeparateTab;

    private bool WritesToMessagesPane => _runDestination != ResultDestination.Text || TextMessagesSeparated;

    private bool WritesMessagesToTextStream =>
        _runDestination == ResultDestination.File || (_runDestination == ResultDestination.Text && !TextMessagesSeparated);

    private void StartResultSet(IReadOnlyList<ResultColumn> columns)
    {
        if (_runDestination != ResultDestination.Grid)
        {
            if (_runDestination == ResultDestination.Text && _runTextOptions.DiscardResultsAfterExecution)
            {
                _formatter = null;
                return;
            }
            _resultSets++;
            _afterResultSet = false;
            _resultSetHasText = false;
            _formatter = new TextResultFormatter(
                [.. columns.Select(column => new TextResultColumn(
                    column.Name,
                    column.SqlType,
                    column.ColumnSize,
                    column.NumericPrecision,
                    column.NumericScale))],
                _runTextOptions with { MaxCharsPerColumn = Math.Max(1, _runTextOptions.MaxCharsPerColumn) });
            if (_formatter.Header.Length > 0)
            {
                WriteText(_formatter.Header);
                _resultSetHasText = true;
            }
            return;
        }
        if (_runGridOptions.DiscardResultsAfterExecution)
        {
            _grid = null;
            _gridColumnTypes = [];
            return;
        }
        _resultSets++;
        _afterResultSet = false;
        _gridColumnTypes = [.. columns.Select(column => column.SqlType)];
        RefreshGrids();
        try
        {
            _grid = _pane.AddGrid(columns, ResultRowStore.Create(Paths, columns.Count));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _grid = null;
            Message(ex.Message);
        }
        _pane.ShowTabs(ResultTabs.For(_runDestination, ResultRunState.Executing, _resultSets));
    }

    /// <summary>Messages go to the Messages tab in grid and file mode (and in text mode when
    /// "Display status messages in a separate tab" is on) and into the text stream in inline text
    /// and file mode (RS-003 §7 Messages placement, QE-008 §5).</summary>
    private void Message(string line, bool isError = false, int? editorLine = null)
    {
        if (WritesToMessagesPane)
            _pane.AppendMessage(line, isError, editorLine);
        if (WritesMessagesToTextStream)
            WriteText(line + "\n");
    }

    private void WriteText(string text)
    {
        var span = text.AsSpan();
        int trailingBreaks = span.Length - span.TrimEnd('\n').Length;
        _textTrailingBreaks = trailingBreaks == span.Length ? _textTrailingBreaks + trailingBreaks : trailingBreaks;
        if (_runDestination == ResultDestination.Text)
        {
            _pane.AppendText(text);
            return;
        }
        if (_report == null)
            return;
        try
        {
            _report.Write(text);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // RS-003 §7 Results to File 5: write errors abort the execution with an error box and cancel the query.
            RecordReportFailure(ex);
            CloseReport();
            if (_execution is { } execution)
                RequestExecutionStop(execution);
        }
    }

    private void RecordReportFailure(Exception ex)
    {
        if (_reportFailed)
            return;
        _reportFailed = true;
        _reportError = ex;
        _pane.AppendMessage(ex.Message, isError: true);
    }

    private void RefreshGrids()
    {
        _rowsSinceRefresh = 0;
        _pane.RefreshGrids();
    }

    private void CloseReport()
    {
        var report = _report;
        _report = null;
        try
        {
            report?.Dispose();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            RecordReportFailure(ex);
        }
    }

    private async Task FinishRunAsync(long run, CancellationTokenSource execution, BatchResult result, RunKind kind)
    {
        var parseOnly = kind == RunKind.Parse;
        var executes = kind == RunKind.Execute;
        if (IsClosed || !ReferenceEquals(_execution, execution) ||
            (!_gate.Accepts(run) && !_userCancellationRequested))
            return;
        _elapsed.Stop();
        _lastCompletedAt = DateTimeOffset.Now;
        _gridRefresh.Stop();
        if (_cancelRequest is { } request)
            await request;
        if (IsClosed)
            return;

        _gate.Cancel();
        _execution = null;
        execution.Dispose();
        // A run that finds its connection closed loses the session even when it sent nothing, for
        // example a run with no batches after a failed Available Databases refresh (QE-003 §7).
        if (Session is { } disconnected && (!result.CanReuseConnection || !disconnected.IsOpen))
        {
            // The result carries the database state even when Cancel discarded the run's queued
            // events, so a canceled run that loses its session never resumes in a stale database.
            var lastDatabase = string.IsNullOrEmpty(result.Database) ? _lastObservedDatabase : result.Database;
            _reconnectSource = disconnected;
            _reconnectDatabase = lastDatabase;
            _reconnectDatabaseUnknown = result.DatabaseUnknown || (result.Database is null && _runDatabaseUnknown);
            if (_lastProfile is { } lastProfile && !string.IsNullOrEmpty(lastDatabase))
                _lastProfile = lastProfile with { Database = lastDatabase };
            Session = null;
            SetEngineMajorVersion(null);
            DismissCompletionAll();
            _lastObservedDatabase = null;
            _databaseCache.Clear();
            await DisposeMetadataCacheAsync();
            await DisposeSessionQuietlyAsync(disconnected);
            if (IsClosed)
                return;
            ConnectionChanged?.Invoke(this, EventArgs.Empty);
        }

        IsExecuting = false;
        if (_userCancellationRequested && !_reportFailed)
        {
            string notice = language["QueryCanceledMessage"];
            if (_runDestination == ResultDestination.File)
            {
                WriteText(notice + "\n");
                CloseReport();
                if (!_reportFailed)
                    _pane.AppendMessage(notice);
            }
            else
                Message(notice);
        }
        else if (parseOnly)
        {
            if (result.Outcome == BatchOutcome.Succeeded && !_runErrors)
                Message(language["CommandsCompletedMessage"]);
        }
        else if (_showCompletionTime && !_reportFailed)
        {
            var completion = language.Format("QueryCompletionTimeMessage",
                DateTimeOffset.Now.ToString("O", CultureInfo.InvariantCulture));
            if (WritesToMessagesPane)
                _pane.AppendMessage(completion, separate: true);
            if (WritesMessagesToTextStream)
                WriteText(new string('\n', Math.Max(0, 3 - _textTrailingBreaks)) + completion + "\n");
        }
        CloseReport();
        if (_runDestination == ResultDestination.File && !_reportFailed && !string.IsNullOrEmpty(_reportDisplayPath))
            _pane.AppendMessage(language.Format("ResultsFileSavedMessage", _reportDisplayPath));
        _reportDisplayPath = null;
        var reportError = _reportError;
        _reportError = null;
        _pane.FlushTextOutput();
        // The canceled run keeps the grid's last published row count until its store is disposed.
        if (!_userCancellationRequested)
            RefreshGrids();
        var state = ResultRunState.Failed;
        if (!_reportFailed)
        {
            if (_userCancellationRequested)
                state = ResultRunState.Canceled;
            else if (result.Outcome == BatchOutcome.Succeeded && !_runErrors)
                state = ResultRunState.Succeeded;
        }
        if (!_userCancellationRequested && executes && result.Statistics is { } statistics)
        {
            _clientStatistics.Record(statistics);
            _pane.ShowClientStatistics(_clientStatistics.Trials);
        }
        _pane.ShowTabs(ResultTabs.For(_runDestination, state, _resultSets, TextMessagesSeparated));
        ShowCapturedPlan(activate: kind == RunKind.EstimatedPlan);
        if (view.ResultsInSeparateTab)
        {
            var switchToResults = _runDestination == ResultDestination.Grid
                ? _runGridOptions.SwitchToResultsTabAfterExecution
                : _runDestination == ResultDestination.Text && _runTextOptions.SwitchToResultsTabAfterExecution;
            if (switchToResults)
                view.SelectResultsTab();
        }
        var completionStatusKey = state switch
        {
            ResultRunState.Canceled => "QueryCanceledStatus",
            _ when Session == null => "QueryDisconnectedStatus",
            ResultRunState.Succeeded => "QuerySucceededStatus",
            _ => "QueryErrorsStatus"
        };
        // Cancel discards the run's queued DatabaseChanged; a reusable session still reports its database.
        if (_userCancellationRequested && Session is { IsOpen: true } reused)
            SyncDatabaseFromSession(reused.Database);
        if (Session is { } activeSession)
            RememberProfile(activeSession);
        // QE-008 Disconnect after the query executes: the next Execute shows DLG-001 even after a loss.
        if (executes && _queryOptions.DisconnectAfterExecution)
            ForgetLostConnection();
        if (executes && _queryOptions.DisconnectAfterExecution && Session is { } toDisconnect)
        {
            Session = null;
            SetEngineMajorVersion(null);
            DismissCompletionAll();
            _lastObservedDatabase = null;
            _databaseCache.Clear();
            await DisposeMetadataCacheAsync();
            await DisposeSessionQuietlyAsync(toDisconnect);
            if (IsClosed)
                return;
            ConnectionChanged?.Invoke(this, EventArgs.Empty);
        }
        UpdateConnectionStatusBar(completionStatusKey);
        UpdateTitle();
        SyncDatabaseFromSession(Session?.Database, notifyEvenIfUnchanged: true);
        _refreshCommands();
        if (reportError != null && !IsClosed)
        {
            _preparing = true;
            _refreshCommands();
            try
            {
                await ShowReportWriteErrorAsync(reportError);
            }
            finally
            {
                _preparing = false;
                _refreshCommands();
            }
        }
    }

    /// <summary>Drops pending output, cancels a running batch and closes the editor's
    /// connection (QE-001 §7 Closing 5).</summary>
    internal async Task CloseAsync()
    {
        if (IsClosed)
            return;
        _gate.Close();
        ScheduleDiagnostics();
        ForgetLostConnection();
        _gridExportCancellation?.Cancel();
        if (_gridExportWrite is { } exportWrite)
            await Task.WhenAny(exportWrite);
        _fileWatcher.Dispose();
        if (settings != null)
            settings.Changed -= OnSettingsChanged;
        language.PropertyChanged -= LanguageChanged;
        view.SecondaryEditorCreated -= OnSecondaryEditorCreated;
        DestinationChanged -= SyncContextMenuDestination;
        ToggleStateChanged -= SyncContextMenuDestination;
        _pane.SaveTextResultsRequested -= OnSaveTextResultsRequested;
        if (ReferenceEquals(editor.ContextMenu, _contextMenu))
            editor.ContextMenu = null;
        if (view.SecondaryEditor is { } secondary && ReferenceEquals(secondary.ContextMenu, _secondaryContextMenu))
            secondary.ContextMenu = null;
        _contextMenu = null;
        _secondaryContextMenu = null;
        _gridRefresh.Stop();
        _elapsed.Stop();
        _pane.DiscardPendingText();
        var execution = _execution;
        if (execution != null)
            await RequestExecutionStop(execution);
        await _running;
        _execution = null;
        execution?.Dispose();
        CloseReport();
        _reportDisplayPath = null;
        _reportError = null;
        _pane.Close();
        await DisposeMetadataCacheAsync();
        if (Session is { } current)
        {
            Session = null;
            await current.DisposeAsync();
        }
    }

    private void LanguageChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
    {
        if (args.PropertyName == "Item[]")
        {
            UpdateTitle();
            UpdateConnectionStatusBar();
        }
    }

    private void SyncContextMenuDestination(object? sender, EventArgs args)
    {
        _contextMenu?.SyncState();
        _secondaryContextMenu?.SyncState();
    }

    private void OnSettingsChanged(object? sender, string? key)
    {
        if (IsClosed)
            return;
        var refreshTitle = EditorTabTextOptions.IsTabTextSettingKey(key);
        var refreshIntelliSense = key == null || key == SettingsStore.IntelliSenseBuiltInFunctionCasing.Key;
        var refreshDiagnostics = key == null || key == SettingsStore.IntelliSenseMaxScriptSize.Key ||
            key == SettingsStore.IntelliSenseUnderlineErrors.Key || key == SettingsStore.EditorShowErrorSquiggles.Key;
        if (!refreshTitle && !refreshIntelliSense && !refreshDiagnostics)
            return;

        void Apply()
        {
            if (IsClosed)
                return;
            if (refreshTitle)
                UpdateTitle();
            if (refreshIntelliSense)
                ApplyIntelliSenseOptions();
            if (refreshDiagnostics)
            {
                if (key == null || key == SettingsStore.IntelliSenseMaxScriptSize.Key)
                    ScheduleDiagnostics();
                ApplyDiagnosticDecorations();
            }
        }

        if (Dispatcher.UIThread.CheckAccess())
            Apply();
        else
            Dispatcher.UIThread.Post(Apply);
    }

    private void ApplyIntelliSenseOptions()
    {
        var upper = (settings?.Get(SettingsStore.IntelliSenseBuiltInFunctionCasing) ?? BuiltInFunctionCasingOption.UpperCase)
            == BuiltInFunctionCasingOption.UpperCase;
        var next = editor.CompletionPolicy with { UpperCaseBuiltInFunctions = upper };
        editor.CompletionPolicy = next;
        if (view.SecondaryEditor is { } secondary)
            secondary.CompletionPolicy = next;
    }

    private void UpdateTitle()
    {
        var name = FileName;
        var tabOptions = EditorTabTextOptions.FromSettings(settings);
        if (IsExecuting)
            tab.Title = QueryTabTitleFormatter.FormatExecuting(name, tabOptions, k => language[k], language.Format);
        else if (Session is { } current)
            tab.Title = QueryTabTitleFormatter.FormatConnected(name, current.Server, current.Database,
                current.Login, current.Spid, tabOptions, language.Format);
        else
            tab.Title = QueryTabTitleFormatter.FormatDisconnected(name, tabOptions, k => language[k], language.Format);
        if (Diagnostics.Count != 0)
            DiagnosticsChanged?.Invoke(this, EventArgs.Empty);
        tab.SetValue(MainWindow.QueryTitleProperty, Session is { } connected
            ? new QueryWindowTitle(connected.Server, connected.Database, false, name)
            : null);
    }

    /// <summary>Loads an opened file into this query editor, preserving its detected encoding
    /// and line endings (QE-001 §7 Opening files 3).</summary>
    internal void LoadFile(IStorageFile file, DecodedTextFile decoded, LineEndingStyle? normalizeLineEndings = null)
    {
        _file = file;
        _filePath = file.TryGetLocalPath();
        _customName = null;
        _savedFormat = decoded.Format;
        SetFileFormat(normalizeLineEndings is { } style
            ? new TextFileFormat(decoded.Format.Encoding, style)
            : decoded.Format);
        editor.Text = normalizeLineEndings is not null
            ? TextFileCodec.NormalizeLineEndings(decoded.Text, _format.LineEnding)
            : decoded.Text;
        _savedText = normalizeLineEndings is not null ? decoded.Text : editor.Text;
        editor.IsReadOnly = DocumentOptions().ShouldOpenReadOnly(_filePath);
        editor.ChangeBar.Reset();
        editor.Document.UndoStack.ClearAll();
        _fileWatcher.Watch(_filePath);
        UpdateFileMetadata();
        UpdateTitle();
        UpdateModified();
    }

    /// <summary>Loads generated script text into a new unsaved editor without marking it modified
    /// (OE-006 §6, DLG-002 §7.4).</summary>
    internal void LoadScript(string sql)
    {
        editor.Text = sql;
        _savedText = editor.Text;
        _savedFormat = _format;
        editor.ChangeBar.Reset();
        editor.Document.UndoStack.ClearAll();
        UpdateTitle();
        UpdateModified();
    }

    internal QueryRecoverySnapshot? GetRecoverySnapshot(DateTimeOffset now) =>
        IsClosed || !tab.IsModified ? null : new(FileName, editor.Text, _format, now);

    internal void LoadRecovery(QueryRecoverySnapshot snapshot)
    {
        _isRecovered = true;
        _format = snapshot.Format;
        LoadScript(snapshot.Text);
        UpdateFileMetadata();
    }

    internal async Task<bool> ShowAdvancedSaveOptionsAsync()
    {
        if (!CanChangeFormat())
            return false;
        var result = await new AdvancedSaveOptionsDialog(language, _format)
            .ShowDialog<AdvancedSaveOptionsResult?>(owner);
        if (result == null)
            return false;
        ApplyFormat(TextEncodingCatalog.Apply(_format, result.Encoding, result.LineEnding));
        return true;
    }

    internal void AcknowledgeExternalFileChange() => _fileWatcher.AcknowledgeCurrentDiskState();

    internal async Task<bool> ReloadFromDiskAsync()
    {
        if (IsClosed || (_filePath == null && _file == null))
            return false;

        try
        {
            DecodedTextFile decoded;
            if (!string.IsNullOrWhiteSpace(_filePath) && File.Exists(_filePath))
            {
                await using var stream = new FileStream(_filePath, FileMode.Open, FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete);
                decoded = await TextFileCodec.ReadAsync(stream, settings);
            }
            else if (_file != null)
            {
                await using var stream = await _file.OpenReadAsync();
                decoded = await TextFileCodec.ReadAsync(stream, settings);
            }
            else
            {
                return false;
            }

            SetFileFormat(decoded.Format);
            _savedFormat = _format;
            editor.Text = decoded.Text;
            _savedText = editor.Text;
            editor.ChangeBar.Reset();
            _fileWatcher.AcknowledgeCurrentDiskState();
            UpdateTitle();
            UpdateModified();
            _refreshCommands();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await new ErrorDialog(language["ProductName"], language["ExternalReloadFailed"],
                [new OperationError(ex.Message)]).ShowDialog(owner);
            return false;
        }
    }

    /// <summary>P2-018 §7.5: SQL Formatter settings with the <c>.editorconfig</c> overrides for this file.</summary>
    private SqlFormatterOptions ResolveFormatterOptions() => SqlFormatterSettings.Resolve(settings, _filePath);

    /// <summary>P2-018 §7.4: with Format on save on (or <c>format_on_save = true</c>), a <c>.sql</c>
    /// file is formatted as one undo step before it is written. Text that does not parse is saved
    /// as it is.</summary>
    private void FormatBeforeSave(string targetPath)
    {
        if (!SqlFormatterSettings.IsFormatOnSaveTarget(targetPath))
            return;
        var options = SqlFormatterSettings.Resolve(settings, Path.IsPathRooted(targetPath) ? targetPath : null);
        if (options.FormatOnSave)
            editor.FormatDocument(options);
    }

    internal async Task<bool> SaveAsync(bool saveAs = false)
    {
        if (IsSaving)
            return false;
        IsSaving = true;
        _refreshCommands();
        var selfWriteStarted = false;
        string? writtenPath = _filePath;
        try
        {
            var file = _file;
            if (!saveAs && file != null)
            {
                switch (await DocumentSaveGuard.CheckReadOnlyAsync(owner, language, _filePath))
                {
                    case ReadOnlySaveOutcome.Cancel:
                        return false;
                    case ReadOnlySaveOutcome.SaveAs:
                        saveAs = true;
                        break;
                }
            }
            if (saveAs || file == null)
            {
                file = await PickFile(new FilePickerSaveOptions
                {
                    Title = language["SaveQueryAs"],
                    SuggestedFileName = FileName,
                    SuggestedStartLocation = await GetInitialFolder(),
                    DefaultExtension = "sql",
                    FileTypeChoices =
                    [
                        new FilePickerFileType(language["SqlFiles"]) { Patterns = ["*.sql"] },
                        new FilePickerFileType(language["AllFiles"]) { Patterns = ["*"] }
                    ]
                });
                if (file == null)
                    return false;
            }

            var targetPath = file.TryGetLocalPath() ?? file.Name;
            var text = editor.Text;
            var currentFormat = _format;
            if (await DocumentSaveGuard.ResolveFormatAsync(owner, language, DocumentOptions(), currentFormat, text,
                    targetPath) is not { } format)
                return false;
            FormatBeforeSave(targetPath);
            text = editor.Text;
            var preserveLineEndings = format.HasMixedLineEndings
                && string.Equals(text, _savedText, StringComparison.Ordinal);
            _fileWatcher.BeginSelfWrite();
            selfWriteStarted = true;
            await using (var stream = await file.OpenWriteAsync())
                await TextFileCodec.WriteAsync(stream, text, format, preserveLineEndings);

            _file = file;
            _filePath = file.TryGetLocalPath();
            _customName = null;
            writtenPath = _filePath;
            if (_filePath != null)
                FileSaved?.Invoke(_filePath);
            _isRecovered = false;
            _savedText = text;
            _savedFormat = format with { HasMixedLineEndings = preserveLineEndings };
            if (_format == currentFormat)
                SetFileFormat(_savedFormat);
            editor.ChangeBar.MarkSaved();
            UpdateFileMetadata();
            UpdateTitle();
            UpdateModified();
            (owner as MainWindow)?.Status.ShowItemsSaved();
            return !tab.IsModified;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await new ErrorDialog(language["SaveDocument"], language["SaveQueryFailed"],
                [new OperationError(ex.Message)]).ShowDialog(owner);
            return false;
        }
        finally
        {
            if (selfWriteStarted)
                _fileWatcher.EndSelfWrite(writtenPath);
            IsSaving = false;
            _refreshCommands();
        }
    }

    private void ApplyFormat(TextFileFormat nextFormat)
    {
        if (!CanChangeFormat())
            return;

        SetFileFormat(nextFormat);
        UpdateModified();
        _refreshCommands();
    }

    private bool CanChangeFormat() => !IsSaving && !IsClosed;

    private void SetFileFormat(TextFileFormat format)
    {
        if (_format == format)
            return;

        _format = format;
        view.MarginBar.SetFileFormat(format);
    }

    private void UpdateFileMetadata()
    {
        var canonical = !string.IsNullOrWhiteSpace(_filePath)
            ? CanonicalFilePath.Resolve(_filePath)
            : _file?.Path.AbsoluteUri;
        tab.SetValue(MainWindow.CanonicalPathProperty, canonical);
        tab.SetValue(MainWindow.DocumentTooltipProperty, _filePath);
    }

    private Task<bool> PromptCancelExecutingQueryAsync()
    {
        var message = new TextBlock { TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        message.Bind(TextBlock.TextProperty, LocExtension.Bind(language, "CloseExecutingQueryPrompt"));
        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8
        };
        var dialog = new Window
        {
            Name = "CancelExecutingQueryDialog",
            Width = 440,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Thickness(16),
                Spacing = 16,
                Children = { message, actions }
            }
        };
        dialog.Bind(Window.TitleProperty, LocExtension.Bind(language, "ProductName"));
        dialog.Bind(AutomationProperties.NameProperty, LocExtension.Bind(language, "CloseExecutingQueryPrompt"));

        var yes = AddButton("Yes", "CloseExecutingQueryYes", true);
        yes.IsDefault = true;
        yes.Classes.Add("accent");
        AddButton("No", "CloseExecutingQueryNo", false).IsCancel = true;

        return dialog.ShowDialog<bool>(owner);

        Button AddButton(string name, string key, bool choice)
        {
            var button = new Button
            {
                Name = name,
                MinWidth = 80,
                HorizontalContentAlignment = HorizontalAlignment.Center
            };
            button.Bind(ContentControl.ContentProperty, LocExtension.Bind(language, key));
            button.Click += (_, _) => dialog.Close(choice);
            actions.Children.Add(button);
            return button;
        }
    }

    internal async Task<bool> ConfirmCancelExecutionForExitAsync(Action? beforePrompt = null)
    {
        if (!IsExecuting || IsClosed)
            return true;

        _preparing = true;
        _refreshCommands();
        try
        {
            beforePrompt?.Invoke();
            if (!await PromptCancelExecutingQueryAsync())
                return false;
            if (IsExecuting)
                CancelExecution();
            return !IsClosed;
        }
        finally
        {
            _preparing = false;
            _refreshCommands();
        }
    }

    internal async Task<bool> ResolveOpenTransactionsForExitAsync(Action? beforePrompt = null)
    {
        if (IsClosed || !ShouldCheckOpenTransactions)
            return true;

        _preparing = true;
        _refreshCommands();
        try
        {
            if (IsExecuting)
                await _running;
            if (IsClosed || Session is not { } current)
                return true;
            return await ResolveOpenTransactionsAsync(current, beforePrompt);
        }
        finally
        {
            _preparing = false;
            _refreshCommands();
        }
    }

    internal async Task<bool> ConfirmCloseAsync()
    {
        _preparing = true;
        _refreshCommands();
        try
        {
            if (IsExecuting)
            {
                if (!await PromptCancelExecutingQueryAsync())
                    return false;
                if (IsExecuting)
                    CancelExecution();
            }

            if (RequiresSavePrompt)
            {
                var choice = await new SaveChangesDialog(language, [language.Format("ModifiedDocumentName", FileName)])
                    .ShowDialog<SaveChangesChoice>(owner);
                if (choice != SaveChangesChoice.Discard && (choice != SaveChangesChoice.Save || !await SaveAsync()))
                    return false;
            }

            if (CheckOpenTransactions && Session != null)
            {
                if (IsExecuting)
                    await _running;
                if (!IsClosed && Session is { } current)
                    return await ResolveOpenTransactionsAsync(current);
            }
            return !IsClosed;
        }
        finally
        {
            _preparing = false;
            _refreshCommands();
        }
    }

    private void UpdateModified() =>
        tab.IsModified = _isRecovered || !string.Equals(editor.Text, _savedText, StringComparison.Ordinal) || _format != _savedFormat;

    private enum UncommittedTransactionChoice { Cancel, Commit, Rollback }
}
