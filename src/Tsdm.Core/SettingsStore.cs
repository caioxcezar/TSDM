using System.Text.Json;
using System.Text.Json.Nodes;

namespace Tsdm.Core;

public sealed record Setting<T>(string Key, T DefaultValue);

public sealed class SettingsStore
{
    private readonly AppPaths _paths;
    private readonly Action<string> _reportRecovery;
    private readonly string _file;

    public SettingsStore(AppPaths paths, Action<string> reportRecovery)
        : this(paths, reportRecovery, "settings.json") { }

    internal SettingsStore(AppPaths paths, Action<string> reportRecovery, string fileName)
    {
        _paths = paths;
        _reportRecovery = reportRecovery;
        _file = Path.Combine(paths.Config, fileName);
    }

    /// <summary>P2-009 Import Flat File Introduction "Do not show this starting page again" (default off).</summary>
    public static readonly Setting<bool> FlatFileImportSkipIntroduction =
        new("importFlatFile.skipIntroduction", false);

    /// <summary>P2-010 Welcome to the Import and Export Wizard "Do not show this starting page again" (default off).</summary>
    public static readonly Setting<bool> ImportExportSkipWelcome =
        new("importExport.skipWelcome", false);

    /// <summary>DLG-009 Generate Scripts Introduction "Do not show this page again" (default off).</summary>
    public static readonly Setting<bool> GenerateScriptsSkipIntroduction =
        new("generateScripts.skipIntroduction", false);

    public static readonly Setting<bool> InsertNewTabsToRight = new("environment.tabs.insertNewTabsToRight", false);

    /// <summary>DLG-010 Environment ▸ General "Items to show in Window menu" (default 10).</summary>
    public static readonly Setting<int> WindowMenuItemsCount = new("environment.general.windowMenuItems", 10);

    public NamedWindowLayouts CreateNamedWindowLayouts() =>
        new(new SettingsStore(_paths, _reportRecovery, "named-window-layouts.json"));

    public static readonly Setting<string[]> RecentFilePaths = new("session.recentFilePaths", []);

    /// <summary>DLG-010 Environment ▸ General "Items to show in recently used files list" (default 10).</summary>
    public static readonly Setting<int> RecentFilesCount = new("environment.general.recentFilesCount", 10);

    /// <summary>DLG-010 Environment ▸ General "Close button affects active tool window only" (SH-006 §7, default on).</summary>
    public static readonly Setting<bool> CloseAffectsActiveToolOnly = new("environment.general.closeAffectsActiveToolOnly", true);

    /// <summary>DLG-010 Environment ▸ General "Auto Hide button affects active tool window only" (SH-006 §7, default off).</summary>
    public static readonly Setting<bool> AutoHideAffectsActiveToolOnly = new("environment.general.autoHideAffectsActiveToolOnly", false);

    /// <summary>The legacy single-choice startup key; <see cref="MigrateLegacyStartup"/> maps it to the
    /// four "On startup, open" check boxes.</summary>
    internal const string LegacyStartupKey = "environment.startup";

    /// <summary>DLG-010 Environment ▸ General ▸ Startup "Open most recent solution" (SH-001 §7, default off).</summary>
    public static readonly Setting<bool> StartupOpenMostRecentSolution = new("environment.startup.openMostRecentSolution", false);

    /// <summary>DLG-010 Environment ▸ General ▸ Startup "Open Query Window" (SH-001 §7, default off).</summary>
    public static readonly Setting<bool> StartupOpenQueryWindow = new("environment.startup.openQueryWindow", false);

    /// <summary>DLG-010 Environment ▸ General ▸ Startup "Open Object Explorer" (SH-001 §7, default on).</summary>
    public static readonly Setting<bool> StartupOpenObjectExplorer = new("environment.startup.openObjectExplorer", true);

    /// <summary>DLG-010 Environment ▸ General ▸ Startup "Open Activity Monitor", under Open Object Explorer
    /// (SH-001 §7, default off).</summary>
    public static readonly Setting<bool> StartupOpenActivityMonitor = new("environment.startup.openActivityMonitor", false);

    /// <summary>The solution or project file open when TSDM last exited (SH-001 §7, Open most recent solution).</summary>
    public static readonly Setting<string> LastSessionSolution = new("session.lastSolution", string.Empty);

    /// <summary>The <c>.sql</c> files open when TSDM last exited (SH-001 §7, Open most recent solution).</summary>
    public static readonly Setting<string[]> LastSessionFiles = new("session.lastFiles", []);

    public static readonly Setting<bool> ShowStatusBar = new("environment.showStatusBar", true);

    /// <summary>DLG-010 Environment ▸ General "Check for updates on startup" (S-38 rule 5, default on).
    /// Shown and used only by AppImage and Windows portable builds.</summary>
    public static readonly Setting<bool> CheckForUpdatesOnStartup = new("environment.checkForUpdatesOnStartup", true);

    /// <summary>The release the user chose to skip in the update notice (S-38, Skip this version).</summary>
    public static readonly Setting<string> SkippedUpdateVersion = new("environment.skippedUpdateVersion", string.Empty);

    /// <summary>DLG-010 Environment ▸ Visual Experience "Color theme" (empty = Use system setting, SH-001 §7).</summary>
    public static readonly Setting<string> Theme = new("environment.theme", string.Empty);

    /// <summary>DLG-010 Environment ▸ Visual Experience "System light theme" (default Light, SH-001 §7).</summary>
    public static readonly Setting<string> SystemLightTheme = new("environment.visualExperience.systemLightTheme", "Light");

    /// <summary>DLG-010 Environment ▸ Visual Experience "System dark theme" (default Dark, SH-001 §7).</summary>
    public static readonly Setting<string> SystemDarkTheme = new("environment.visualExperience.systemDarkTheme", "Dark");

    /// <summary>DLG-010 Environment ▸ Visual Experience "Editor appearance" (default Match Theme, SH-001 §7).</summary>
    public static readonly Setting<EditorAppearanceOption> EditorAppearance =
        new("environment.visualExperience.editorAppearance", EditorAppearanceOption.MatchTheme);

    /// <summary>DLG-010 Environment ▸ Visual Experience "Use system high contrast settings" (default on).</summary>
    public static readonly Setting<bool> UseHighContrast = new("environment.visualExperience.useHighContrast", true);

    /// <summary>DLG-010 Environment ▸ Visual Experience "Apply title case styling to menu bar" (default on).</summary>
    public static readonly Setting<bool> TitleCaseMenuBar = new("environment.visualExperience.titleCaseMenuBar", true);

    /// <summary>DLG-010 Connection Dialog "Connection Experience" (default Classic until P2-017).</summary>
    public static readonly Setting<ConnectionExperienceOption> ConnectionExperience =
        new("connectionDialog.experience", ConnectionExperienceOption.Modern);

    /// <summary>DLG-010 Connection Dialog "Layout" (P2-017, default Vertical).</summary>
    public static readonly Setting<ConnectionDialogLayoutOption> ConnectionDialogLayout =
        new("connectionDialog.layout", ConnectionDialogLayoutOption.Vertical);

    /// <summary>DLG-010 Connection Dialog "Automatically select the most recent connection" (default on).</summary>
    public static readonly Setting<bool> AutoSelectMostRecentConnection =
        new("connectionDialog.autoSelectMostRecent", true);

    /// <summary>DLG-010 Environment ▸ Tabs ▸ Document Tabs "Tab layout" (default Top).</summary>
    public static readonly Setting<DocumentTabLayoutOption> DocumentTabLayout =
        new("environment.tabs.tabLayout", DocumentTabLayoutOption.Top);

    /// <summary>DLG-010 Environment ▸ Tabs ▸ Document Tabs "Tab sorting" (default Alphabetical).</summary>
    public static readonly Setting<DocumentTabSortingOption> DocumentTabSorting =
        new("environment.tabs.tabSorting", DocumentTabSortingOption.Alphabetical);

    /// <summary>DLG-010 Environment ▸ Tabs ▸ Document Tabs "Show tabs in multiple rows" (default off).</summary>
    public static readonly Setting<bool> ShowTabsInMultipleRows = new("environment.tabs.showInMultipleRows", false);

    /// <summary>DLG-010 Environment ▸ Tabs ▸ Document Tabs "Toggle multiple rows with mouse wheel" (default on).</summary>
    public static readonly Setting<bool> ToggleMultipleRowsWithMouseWheel = new("environment.tabs.toggleMultipleRowsWithWheel", true);

    /// <summary>DLG-010 Environment ▸ Tabs ▸ Document Tabs "Show invisible tabs in italic in tab dropdown menu" (default off).</summary>
    public static readonly Setting<bool> ItalicInvisibleTabs = new("environment.tabs.italicInvisibleTabs", false);

    /// <summary>DLG-010 Environment ▸ Tabs ▸ Document Tabs "Show pinned tabs in a separate row" (default off).</summary>
    public static readonly Setting<bool> PinnedTabsSeparateRow = new("environment.tabs.pinnedTabsSeparateRow", false);

    /// <summary>DLG-010 Environment ▸ Tabs ▸ Document Tabs "Bold text on selected tabs" (default on).</summary>
    public static readonly Setting<bool> BoldSelectedTab = new("environment.tabs.boldSelectedTab", true);

    /// <summary>DLG-010 Environment ▸ Tabs ▸ Document Tabs "Minimum tab width" (default 60).</summary>
    public static readonly Setting<int> MinimumTabWidth = new("environment.tabs.minTabWidth", 60);

    /// <summary>DLG-010 Environment ▸ Tabs ▸ Document Tabs "Maximum tab width" (default 215).</summary>
    public static readonly Setting<int> MaximumTabWidth = new("environment.tabs.maxTabWidth", 215);

    /// <summary>DLG-010 Environment ▸ Tabs ▸ Document Tabs "Show Close button on document tabs" (default on).</summary>
    public static readonly Setting<bool> ShowCloseButtonOnTabs = new("environment.tabs.showCloseButtonOnTabs", true);

    /// <summary>DLG-010 Environment ▸ Tabs ▸ Document Tabs "Show Close button in the document well" (default off).</summary>
    public static readonly Setting<bool> ShowCloseButtonInWell = new("environment.tabs.showCloseButtonInWell", false);

    /// <summary>DLG-010 Environment ▸ Tabs ▸ Document Tabs "Dirty indicator" (default Default).</summary>
    public static readonly Setting<DocumentDirtyIndicatorOption> DirtyIndicator =
        new("environment.tabs.dirtyIndicator", DocumentDirtyIndicatorOption.Default);

    /// <summary>DLG-010 Environment ▸ Tabs ▸ Document Tabs "Tab colorization method" (default None).</summary>
    public static readonly Setting<DocumentTabColorizationOption> TabColorizationMethod =
        new("environment.tabs.colorizationMethod", DocumentTabColorizationOption.None);

    /// <summary>DLG-010 Environment ▸ Tabs ▸ Pinned Tabs "Show Pin button on unpinned tabs" (default on).</summary>
    public static readonly Setting<bool> ShowPinButtonOnUnpinnedTabs = new("environment.tabs.showPinButtonOnUnpinned", true);

    /// <summary>DLG-010 Environment ▸ Tabs ▸ Pinned Tabs "Maintain pin status if document is removed from well" (default off).</summary>
    public static readonly Setting<bool> MaintainPinStatus = new("environment.tabs.maintainPinStatus", false);

    /// <summary>DLG-010 Environment ▸ Tabs ▸ Tool Window Tabs "Minimum tab width" (default 60).</summary>
    public static readonly Setting<int> ToolWindowMinTabWidth = new("environment.tabs.toolWindowMinTabWidth", 60);

    /// <summary>DLG-010 Environment ▸ Tabs ▸ Tool Window Tabs "Maximum tab width" (default 215).</summary>
    public static readonly Setting<int> ToolWindowMaxTabWidth = new("environment.tabs.toolWindowMaxTabWidth", 215);

    /// <summary>DLG-010 Environment ▸ Windows "These floating windows are owned by the main window" (default Tool Windows).</summary>
    public static readonly Setting<FloatingWindowOwnerOption> FloatingWindowOwner =
        new("environment.windows.floatingWindowOwner", FloatingWindowOwnerOption.ToolWindows);

    /// <summary>DLG-010 Environment ▸ Windows "Keep the auto-hide flyout open when it loses focus" (default off).</summary>
    public static readonly Setting<bool> KeepAutoHideFlyoutOpen = new("environment.windows.keepAutoHideFlyoutOpen", false);

    /// <summary>DLG-010 Environment ▸ Windows "Show auto-hidden windows on mouse over" (default off).</summary>
    public static readonly Setting<bool> ShowAutoHiddenOnMouseOver = new("environment.windows.showAutoHiddenOnMouseOver", false);

    /// <summary>DLG-010 Environment ▸ Windows "Skip confirmation when applying custom window layout" (default off).</summary>
    public static readonly Setting<bool> SkipLayoutConfirmation = new("environment.windows.skipLayoutConfirmation", false);

    /// <summary>DLG-010 Environment ▸ Keyboard custom key-binding overrides (null = Default scheme).</summary>
    public static readonly Setting<KeyBindingOverrides?> KeyboardBindings =
        new("environment.keyboard.bindings", null);

    /// <summary>DLG-010 Environment ▸ Keyboard ▸ Query Shortcuts overrides keyed by shortcut text (e.g. <c>Ctrl+3</c>).</summary>
    public static readonly Setting<Dictionary<string, string>> QueryShortcuts =
        new("environment.keyboard.queryShortcuts", []);

    /// <summary>DLG-010 Environment ▸ Keyboard ▸ Query Shortcuts "Execute stored procedure shortcuts without additional execution options" (default off).</summary>
    public static readonly Setting<bool> ExecuteQueryShortcutsWithoutAdditionalOptions =
        new("environment.keyboard.executeQueryShortcutsWithoutAdditionalOptions", false);

    public static readonly Setting<WindowPlacement?> MainWindowPlacement = new("environment.mainWindowPlacement", null);

    public static readonly Setting<bool> ShowStandardToolbar = new("environment.showStandardToolbar", true);

    public static readonly Setting<ToolbarPlacement?> StandardToolbarPlacement = new("environment.standardToolbarPlacement", null);

    /// <summary>Standard toolbar buttons unchecked in Add or Remove Buttons (SH-003 §5 control 12),
    /// as command names.</summary>
    public static readonly Setting<string[]> StandardToolbarRemovedButtons = new("environment.standardToolbarRemovedButtons", []);

    public static readonly Setting<ToolbarPlacement?> SqlEditorToolbarPlacement = new("environment.sqlEditorToolbarPlacement", null);

    /// <summary>SQL Editor toolbar controls unchecked in Add or Remove Buttons (SH-004 §6),
    /// as command names.</summary>
    public static readonly Setting<string[]> SqlEditorToolbarRemovedButtons = new("environment.sqlEditorToolbarRemovedButtons", []);

    /// <summary>QE-002 §7 Bookmarks 5 / SH-001 §5: Text Editor toolbar visibility (unchecked by default).</summary>
    public static readonly Setting<bool> ShowTextEditorToolbar = new("environment.showTextEditorToolbar", false);

    public static readonly Setting<string> Language = new("environment.language", "system");

    public static readonly Setting<bool> ConnectDialogOptionsExpanded = new("connection.connectDialog.optionsExpanded", false);

    /// <summary>DLG-010 Query Results ▸ Results to Grid "Display JSON as hyperlink" (RS-001 §5).</summary>
    public static readonly Setting<bool> DisplayJsonAsHyperlink = new("queryResults.grid.displayJsonAsHyperlink", true);

    public static readonly Setting<bool> GridExportIncludeHeaders = new("queryResults.grid.includeHeadersWhenSaving", false);
    public static readonly Setting<bool> GridExportRetainLineBreaks = new("queryResults.grid.retainLineBreaks", false);
    public static readonly Setting<bool> GridExportQuoteCsv = new("queryResults.grid.quoteCsv", true);
    public static readonly Setting<ResultDestination> QueryResultsDestination = new("queryResults.destination", ResultDestination.Grid);

    /// <summary>Folder of the last created, opened or saved solution or project (P2-005 §7.8); empty means
    /// <c>~/Documents/TSDM/Projects</c>. Not shown in Options: the reference has no such setting.</summary>
    public static readonly Setting<string> ProjectsLocation = new("environment.projects.location", string.Empty);

    public static readonly Setting<string> QueryResultsDirectory = new("queryResults.directory", GetDefaultQueryResultsDirectory());

    private static string GetDefaultQueryResultsDirectory()
    {
        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments, Environment.SpecialFolderOption.DoNotVerify);
        if (string.IsNullOrEmpty(documents))
            documents = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Documents");
        return Path.Combine(documents, "TSDM");
    }
    public static readonly Setting<GridResultSaveLocation> GridExportLastLocation =
        new("queryResults.grid.lastSaveLocation", new GridResultSaveLocation());

    /// <summary>DLG-010 Query Results ▸ Results to Text "Scroll as results are received" (RS-003 §5, §7).</summary>
    public static readonly Setting<bool> ResultsToTextScrollAsReceived = new("queryResults.text.scrollAsReceived", true);

    /// <summary>DLG-010 Query Results ▸ Results to Text "Maximum number of characters displayed in each column" (RS-003 §5; default 256).</summary>
    public static readonly Setting<int> ResultsToTextMaxCharsPerColumn =
        new("queryResults.text.maxCharsPerColumn", TextResultFormatter.DefaultMaxCharsPerColumn);

    public static readonly Setting<bool> ShowCompletionTime = new("queryResults.showCompletionTime", true);

    public static readonly Setting<bool> SuppressProviderMessageHeaders = new("queryResults.suppressProviderMessageHeaders", true);

    /// <summary>QE-008 Execution ▸ General "SET ROWCOUNT" default (0 = all rows).</summary>
    public static readonly Setting<int> QueryExecutionRowCount =
        new("queryExecution.general.rowCount", QueryExecutionOptions.DefaultRowCount);

    /// <summary>QE-008 Execution ▸ General "SET TEXTSIZE" default (2147483647 bytes).</summary>
    public static readonly Setting<int> QueryExecutionTextSize =
        new("queryExecution.general.textSize", QueryExecutionOptions.DefaultTextSize);

    /// <summary>QE-008 Execution ▸ General "Execution time-out" default (0 = unlimited wait).</summary>
    public static readonly Setting<int> QueryExecutionTimeoutSeconds =
        new("queryExecution.general.executionTimeoutSeconds", QueryExecutionOptions.DefaultExecutionTimeoutSeconds);

    /// <summary>QE-008 Execution ▸ General "Batch separator" default ("GO").</summary>
    public static readonly Setting<string> QueryExecutionBatchSeparator =
        new("queryExecution.general.batchSeparator", QueryExecutionOptions.DefaultBatchSeparator);

    /// <summary>QE-001 §7 Closing 2 / DLG-010: prompt to save unsaved T-SQL query windows on close (default on).</summary>
    public static readonly Setting<bool> PromptToSaveUnsavedQueries = new("queryExecution.promptToSaveUnsavedQueries", true);

    /// <summary>QE-001 §7 Closing 3 / QE-005 §7: check <c>@@TRANCOUNT</c> before closing or disconnecting a query connection (default on).</summary>
    public static readonly Setting<bool> CheckOpenTransactionsOnClose = new("queryExecution.checkOpenTransactionsOnClose", true);

    /// <summary>QE-004 §5 Enable IntelliSense: default for the IntelliSense Enabled toggle of new editors.</summary>
    public static readonly Setting<bool> IntelliSenseEnabled = new("textEditor.transactSql.intelliSense.enable", true);

    /// <summary>DLG-010 / QE-004 §5 Text Editor ▸ Transact-SQL ▸ IntelliSense "Underline errors" (default on).</summary>
    public static readonly Setting<bool> IntelliSenseUnderlineErrors = new("textEditor.transactSql.intelliSense.underlineErrors", true);

    /// <summary>DLG-010 / QE-004 §5 Text Editor ▸ Transact-SQL ▸ IntelliSense "Outline statements" (default on).</summary>
    public static readonly Setting<bool> IntelliSenseOutlineStatements = new("textEditor.transactSql.intelliSense.outlineStatements", true);

    /// <summary>QE-004 §5 Maximum script size; above it IntelliSense is off for that script.</summary>
    public static readonly Setting<IntelliSenseMaximumScriptSize> IntelliSenseMaxScriptSize =
        new("textEditor.transactSql.intelliSense.maximumScriptSize", IntelliSenseMaximumScriptSize.Size1MB);

    /// <summary>DLG-010 / QE-004 §5 Text Editor ▸ Transact-SQL ▸ IntelliSense "Casing for built-in function names" (default Upper case).</summary>
    public static readonly Setting<BuiltInFunctionCasingOption> IntelliSenseBuiltInFunctionCasing =
        new("textEditor.transactSql.intelliSense.builtInFunctionCasing", BuiltInFunctionCasingOption.UpperCase);

    public static readonly Setting<bool> QueryOpenSqlCmdMode = new("queryExecution.general.openSqlCmdMode", false);
    public static readonly Setting<bool> QueryIncludeActualExecutionPlan = new("queryExecution.general.includeActualExecutionPlan", false);
    public static readonly Setting<bool> QueryIncludeClientStatistics = new("queryExecution.general.includeClientStatistics", false);
    public static readonly Setting<bool> QueryIncludeLiveQueryStatistics = new("queryExecution.general.includeLiveQueryStatistics", false);

    public static readonly Setting<bool> QuerySetNoCount =
        new("queryExecution.advanced.setNoCount", QueryExecutionOptions.DefaultSetNoCount);
    public static readonly Setting<bool> QuerySetNoExec =
        new("queryExecution.advanced.setNoExec", QueryExecutionOptions.DefaultSetNoExec);
    public static readonly Setting<bool> QuerySetParseOnly =
        new("queryExecution.advanced.setParseOnly", QueryExecutionOptions.DefaultSetParseOnly);
    public static readonly Setting<bool> QuerySetConcatNullYieldsNull =
        new("queryExecution.advanced.setConcatNullYieldsNull", QueryExecutionOptions.DefaultSetConcatNullYieldsNull);
    public static readonly Setting<bool> QuerySetXactAbort =
        new("queryExecution.advanced.setXactAbort", QueryExecutionOptions.DefaultSetXactAbort);
    public static readonly Setting<bool> QuerySetArithAbort =
        new("queryExecution.advanced.setArithAbort", QueryExecutionOptions.DefaultSetArithAbort);
    public static readonly Setting<bool> QuerySetShowplanText =
        new("queryExecution.advanced.setShowplanText", QueryExecutionOptions.DefaultSetShowplanText);
    public static readonly Setting<bool> QuerySetStatisticsTime =
        new("queryExecution.advanced.setStatisticsTime", QueryExecutionOptions.DefaultSetStatisticsTime);
    public static readonly Setting<bool> QuerySetStatisticsIo =
        new("queryExecution.advanced.setStatisticsIo", QueryExecutionOptions.DefaultSetStatisticsIo);
    public static readonly Setting<TransactionIsolationLevelOption> QueryTransactionIsolationLevel =
        new("queryExecution.advanced.transactionIsolationLevel", QueryExecutionOptions.DefaultTransactionIsolationLevel);
    public static readonly Setting<DeadlockPriorityOption> QueryDeadlockPriority =
        new("queryExecution.advanced.deadlockPriority", QueryExecutionOptions.DefaultDeadlockPriority);
    public static readonly Setting<int> QueryLockTimeoutMilliseconds =
        new("queryExecution.advanced.lockTimeoutMilliseconds", QueryExecutionOptions.DefaultLockTimeoutMilliseconds);
    public static readonly Setting<int> QueryGovernorCostLimit =
        new("queryExecution.advanced.queryGovernorCostLimit", QueryExecutionOptions.DefaultQueryGovernorCostLimit);
    public static readonly Setting<bool> QueryDisconnectAfterExecution =
        new("queryExecution.advanced.disconnectAfterExecution", QueryExecutionOptions.DefaultDisconnectAfterExecution);
    public static readonly Setting<bool> QuerySuppressUnsupportedSettingErrors =
        new("queryExecution.advanced.suppressUnsupportedSettingErrors", QueryExecutionOptions.DefaultSuppressUnsupportedSettingErrors);

    public static readonly Setting<bool> QuerySetQuotedIdentifier =
        new("queryExecution.ansi.setQuotedIdentifier", QueryExecutionOptions.DefaultSetQuotedIdentifier);
    public static readonly Setting<bool> QuerySetAnsiNullDfltOn =
        new("queryExecution.ansi.setAnsiNullDfltOn", QueryExecutionOptions.DefaultSetAnsiNullDfltOn);
    public static readonly Setting<bool> QuerySetImplicitTransactions =
        new("queryExecution.ansi.setImplicitTransactions", QueryExecutionOptions.DefaultSetImplicitTransactions);
    public static readonly Setting<bool> QuerySetCursorCloseOnCommit =
        new("queryExecution.ansi.setCursorCloseOnCommit", QueryExecutionOptions.DefaultSetCursorCloseOnCommit);
    public static readonly Setting<bool> QuerySetAnsiPadding =
        new("queryExecution.ansi.setAnsiPadding", QueryExecutionOptions.DefaultSetAnsiPadding);
    public static readonly Setting<bool> QuerySetAnsiWarnings =
        new("queryExecution.ansi.setAnsiWarnings", QueryExecutionOptions.DefaultSetAnsiWarnings);
    public static readonly Setting<bool> QuerySetAnsiNulls =
        new("queryExecution.ansi.setAnsiNulls", QueryExecutionOptions.DefaultSetAnsiNulls);

    public static readonly Setting<bool> QueryResultsGridIncludeQuery = new("queryResults.grid.includeQuery", false);
    public static readonly Setting<bool> QueryResultsGridIncludeHeadersWhenDragging = new("queryResults.grid.includeHeadersWhenDragging", false);
    public static readonly Setting<bool> QueryResultsGridDiscardResults = new("queryResults.grid.discardResults", false);
    public static readonly Setting<bool> QueryResultsGridSeparateTab = new("queryResults.grid.separateTab", false);
    public static readonly Setting<bool> QueryResultsGridSwitchToResultsTab = new("queryResults.grid.switchToResultsTab", false);
    public static readonly Setting<int> QueryResultsGridMaxNonXmlCharacters = new("queryResults.grid.maxNonXmlCharacters", 65535);
    public static readonly Setting<GridXmlSize> QueryResultsGridMaxXmlSize = new("queryResults.grid.maxXmlSize", GridXmlSize.TwoMegabytes);
    public static readonly Setting<QueryTextOutputFormat> QueryResultsTextOutputFormat = new("queryResults.text.outputFormat", QueryTextOutputFormat.ColumnAligned);
    public static readonly Setting<string> QueryResultsTextCustomDelimiter = new("queryResults.text.customDelimiter", string.Empty);
    public static readonly Setting<bool> QueryResultsTextRightAlignNumeric = new("queryResults.text.rightAlignNumeric", false);
    public static readonly Setting<bool> QueryResultsTextIncludeHeaders = new("queryResults.text.includeHeaders", true);
    public static readonly Setting<bool> QueryResultsTextIncludeQuery = new("queryResults.text.includeQuery", false);
    public static readonly Setting<bool> QueryResultsTextDiscardResults = new("queryResults.text.discardResults", false);
    public static readonly Setting<bool> QueryResultsTextSeparateMessagesTab = new("queryResults.text.separateMessagesTab", false);
    public static readonly Setting<bool> QueryResultsTextSeparateTab = new("queryResults.text.separateTab", false);
    public static readonly Setting<bool> QueryResultsTextSwitchToResultsTab = new("queryResults.text.switchToResultsTab", false);
    public static readonly Setting<bool> QueryResultsMultiserverAddLoginName = new("queryResults.multiserver.addLoginName", false);
    public static readonly Setting<bool> QueryResultsMultiserverAddServerName = new("queryResults.multiserver.addServerName", true);
    public static readonly Setting<bool> QueryResultsMultiserverMergeResults = new("queryResults.multiserver.mergeResults", true);

    public static readonly Setting<bool> PropertyGridDescription = new("propertyGrid.showDescription", true);

    public static readonly Setting<bool> PropertyGridCategorized = new("propertyGrid.categorized", true);

    /// <summary>Object Explorer Details columns and sort for one folder type (OE-008 §5 Columns, §7.3).
    /// Null means the default view.</summary>
    public static Setting<ObjectExplorerDetailsViewState?> ObjectExplorerDetailsView(ObjectExplorerDetailsFolderType type) =>
        new("objectExplorer.details." + ObjectExplorerDetailsColumns.SettingsKey(type), null);

    public static Setting<string[]> CollapsedPropertyCategories(string scope) =>
        new("propertyGrid." + scope + ".collapsedCategories", []);

    /// <summary>Per-theme Text Editor syntax color overrides keyed by category name
    /// (for example <c>Keyword</c>, <c>Comment</c>, <c>LineNumber</c>; DLG-010 §5).</summary>
    public static Setting<Dictionary<string, SyntaxColorOverride>> EditorColors(string themeName) =>
        FontsAndColorsColors(FontsAndColorsCatalog.TextEditorId, themeName);

    /// <summary>Per-category font family override for Environment ▸ Fonts and Colors (DLG-010 §5).
    /// Empty string means the category's default font.</summary>
    public static Setting<string> FontsAndColorsFontFamily(string categoryId) =>
        new(FontsAndColorsCatalog.SettingPrefix + categoryId + ".fontFamily", string.Empty);

    /// <summary>Per-category font size in points (6–24) for Environment ▸ Fonts and Colors (DLG-010 §5).</summary>
    public static Setting<int> FontsAndColorsFontSize(string categoryId, int defaultSize) =>
        new(FontsAndColorsCatalog.SettingPrefix + categoryId + ".fontSize", defaultSize);

    /// <summary>Per-category, per-theme display item color/style overrides for Environment ▸ Fonts and Colors (DLG-010 §5).</summary>
    public static Setting<Dictionary<string, SyntaxColorOverride>> FontsAndColorsColors(string categoryId, string themeName) =>
        new(FontsAndColorsCatalog.SettingPrefix + categoryId + "." + themeName, []);

    /// <summary>DLG-010 Text Editor ▸ General "Drag and drop text editing" (default on).</summary>
    public static readonly Setting<bool> EditorDragDropEditing = new("textEditor.general.dragDropEditing", true);

    /// <summary>DLG-010 Text Editor ▸ General "Cut or Copy the current line without selection" (default on).</summary>
    public static readonly Setting<bool> EditorCutCopyWholeLine = new("textEditor.general.cutCopyWholeLine", true);

    /// <summary>DLG-010 Text Editor ▸ General "Automatic delimiter highlighting" (default on).</summary>
    public static readonly Setting<bool> EditorAutomaticDelimiterHighlighting = new("textEditor.general.automaticDelimiterHighlighting", true);

    /// <summary>DLG-010 Text Editor ▸ General "Track changes" (default on).</summary>
    public static readonly Setting<bool> EditorTrackChanges = new("textEditor.general.trackChanges", true);

    /// <summary>DLG-010 Text Editor ▸ General "Auto-detect UTF-8 encoding without signature" (default on).</summary>
    public static readonly Setting<bool> EditorAutoDetectUtf8WithoutSignature = new("textEditor.general.autoDetectUtf8WithoutSignature", true);

    /// <summary>DLG-010 Text Editor ▸ General ▸ Display "Show whitespace" (QE-002 §7, default off).</summary>
    public static readonly Setting<bool> EditorShowWhitespace = new("textEditor.showWhitespace", false);

    /// <summary>DLG-010 Text Editor ▸ General ▸ Display "Highlight current line" (default on).</summary>
    public static readonly Setting<bool> EditorHighlightCurrentLine = new("textEditor.display.highlightCurrentLine", true);

    /// <summary>DLG-010 Text Editor ▸ General ▸ Display "Show error squiggles" (default on).</summary>
    public static readonly Setting<bool> EditorShowErrorSquiggles = new("textEditor.display.showErrorSquiggles", true);

    /// <summary>DLG-010 Text Editor ▸ General ▸ Display "Show selection matches" (default on).</summary>
    public static readonly Setting<bool> EditorShowSelectionMatches = new("textEditor.display.showSelectionMatches", true);

    /// <summary>DLG-010 Text Editor ▸ General ▸ Display "Line spacing" (default 1.0).</summary>
    public static readonly Setting<EditorLineSpacingOption> EditorLineSpacing =
        new("textEditor.display.lineSpacing", EditorLineSpacingOption.Single);

    /// <summary>DLG-010 Text Editor ▸ General ▸ Display "Show editing context in the editor" (default on).</summary>
    public static readonly Setting<bool> EditorShowEditingContext = new("textEditor.display.showEditingContext", true);
    public static readonly Setting<bool> EditorShowZoomControl = new("textEditor.display.editingContext.zoomControl", true);
    public static readonly Setting<bool> EditorShowFileHealthIndicator = new("textEditor.display.editingContext.fileHealthIndicator", true);
    public static readonly Setting<bool> EditorShowLineCol = new("textEditor.display.editingContext.lineCol", true);
    public static readonly Setting<bool> EditorShowSelectionInfo = new("textEditor.display.editingContext.selection", true);
    public static readonly Setting<bool> EditorShowSelectionState = new("textEditor.display.editingContext.selectionState", true);
    public static readonly Setting<bool> EditorShowInsertOverwrite = new("textEditor.display.editingContext.insertOverwrite", true);
    public static readonly Setting<bool> EditorShowTabSpace = new("textEditor.display.editingContext.tabSpace", true);
    public static readonly Setting<bool> EditorShowLineEndings = new("textEditor.display.editingContext.lineEndings", true);
    public static readonly Setting<bool> EditorShowEncoding = new("textEditor.display.editingContext.encoding", true);

    /// <summary>DLG-010 Languages ▸ Transact-SQL ▸ General "Enable virtual space" (default off).</summary>
    public static readonly Setting<bool> EditorVirtualSpace = new("textEditor.transactSql.virtualSpace", false);

    /// <summary>DLG-010 Languages ▸ Transact-SQL ▸ General "Line numbers" (QE-002 §5, default on).</summary>
    public static readonly Setting<bool> EditorLineNumbers = new("textEditor.transactSql.lineNumbers", true);

    /// <summary>DLG-010 Languages ▸ Transact-SQL ▸ General "Word wrap" (QE-002 §5, default off).</summary>
    public static readonly Setting<bool> EditorWordWrap = new("textEditor.transactSql.wordWrap", false);

    /// <summary>DLG-010 Languages ▸ Transact-SQL ▸ General "Show visual glyphs for word wrap" (default off).</summary>
    public static readonly Setting<bool> EditorWordWrapGlyphs = new("textEditor.transactSql.wordWrapGlyphs", false);

    /// <summary>DLG-010 Languages ▸ Transact-SQL ▸ General "Enable single-click URL navigation" (default on).</summary>
    public static readonly Setting<bool> EditorSingleClickUrlNavigation = new("textEditor.transactSql.singleClickUrlNavigation", true);

    /// <summary>DLG-010 Languages ▸ Transact-SQL ▸ General "Show Quick Info on hover" (default on).</summary>
    public static readonly Setting<bool> EditorShowQuickInfoOnHover = new("textEditor.transactSql.showQuickInfoOnHover", true);

    /// <summary>DLG-010 Languages ▸ Transact-SQL ▸ General "Apply Cut or Copy to blank lines when there is no selection" (default on).</summary>
    public static readonly Setting<bool> EditorCutCopyBlankLines = new("textEditor.transactSql.cutCopyBlankLines", true);

    /// <summary>DLG-010 Languages ▸ Transact-SQL ▸ General ▸ Statement Completion "Auto list members" (default on).</summary>
    public static readonly Setting<bool> EditorAutoListMembers = new("textEditor.transactSql.autoListMembers", true);

    /// <summary>DLG-010 Languages ▸ Transact-SQL ▸ General ▸ Statement Completion "Parameter information" (default on).</summary>
    public static readonly Setting<bool> EditorParameterInformation = new("textEditor.transactSql.parameterInformation", true);

    /// <summary>DLG-010 Languages ▸ Transact-SQL ▸ Scroll Bars settings.</summary>
    public static readonly Setting<bool> EditorShowHorizontalScrollBar = new("textEditor.transactSql.scrollBars.showHorizontal", true);
    public static readonly Setting<bool> EditorShowVerticalScrollBar = new("textEditor.transactSql.scrollBars.showVertical", true);
    public static readonly Setting<bool> EditorShowScrollBarAnnotations = new("textEditor.transactSql.scrollBars.showAnnotations", true);
    public static readonly Setting<bool> EditorShowScrollBarChanges = new("textEditor.transactSql.scrollBars.showChanges", true);
    public static readonly Setting<bool> EditorShowScrollBarMarks = new("textEditor.transactSql.scrollBars.showMarks", true);
    public static readonly Setting<bool> EditorShowScrollBarErrors = new("textEditor.transactSql.scrollBars.showErrors", true);
    public static readonly Setting<bool> EditorShowScrollBarCaretPosition = new("textEditor.transactSql.scrollBars.showCaretPosition", true);
    public static readonly Setting<VerticalScrollBarModeOption> EditorVerticalScrollBarMode =
        new("textEditor.transactSql.scrollBars.verticalMode", VerticalScrollBarModeOption.BarMode);
    public static readonly Setting<bool> EditorShowScrollBarPreviewTooltip = new("textEditor.transactSql.scrollBars.showPreviewTooltip", true);
    public static readonly Setting<SourceOverviewWidthOption> EditorSourceOverviewWidth =
        new("textEditor.transactSql.scrollBars.sourceOverviewWidth", SourceOverviewWidthOption.Medium);

    /// <summary>DLG-010 Languages ▸ Transact-SQL ▸ Tabs settings.</summary>
    public static readonly Setting<EditorIndentingOption> EditorIndenting =
        new("textEditor.transactSql.tabs.indenting", EditorIndentingOption.Block);
    public static readonly Setting<int> EditorTabSize = new("textEditor.transactSql.tabs.tabSize", 4);
    public static readonly Setting<int> EditorIndentSize = new("textEditor.transactSql.tabs.indentSize", 4);
    public static readonly Setting<EditorTabCharacterOption> EditorTabCharacter =
        new("textEditor.transactSql.tabs.tabCharacter", EditorTabCharacterOption.KeepTabs);

    /// <summary>DLG-010 Text Editor ▸ Editor Tab and Status Bar settings.</summary>
    public static readonly Setting<StatusBarExecutionTimeOption> EditorStatusBarExecutionTime =
        new("textEditor.statusBar.displayExecutionTime", StatusBarExecutionTimeOption.Elapsed);
    public static readonly Setting<bool> EditorStatusBarIncludeDatabaseName = new("textEditor.statusBar.includeDatabaseName", true);
    public static readonly Setting<bool> EditorStatusBarIncludeLoginName = new("textEditor.statusBar.includeLoginName", true);
    public static readonly Setting<bool> EditorStatusBarIncludeRowCount = new("textEditor.statusBar.includeRowCount", true);
    public static readonly Setting<bool> EditorStatusBarIncludeSelectedRowAndColumn = new("textEditor.statusBar.includeSelectedRowAndColumn", true);
    public static readonly Setting<bool> EditorStatusBarIncludeServerName = new("textEditor.statusBar.includeServerName", true);
    public static readonly Setting<string> EditorStatusBarGroupConnectionsColor =
        new("textEditor.statusBar.groupConnectionsColor", StatusBarColorPalette.DefaultGroupConnectionsColor);
    public static readonly Setting<string> EditorStatusBarSingleServerColor =
        new("textEditor.statusBar.singleServerConnectionsColor", StatusBarColorPalette.DefaultSingleServerColor);
    public static readonly Setting<StatusBarLocationOption> EditorStatusBarLocation =
        new("textEditor.statusBar.location", StatusBarLocationOption.Bottom);

    public static readonly Setting<bool> EditorTabIncludeDatabaseName = new("textEditor.tabText.includeDatabaseName", true);
    public static readonly Setting<bool> EditorTabIncludeFileName = new("textEditor.tabText.includeFileName", true);
    public static readonly Setting<bool> EditorTabIncludeLoginName = new("textEditor.tabText.includeLoginName", true);
    public static readonly Setting<bool> EditorTabIncludeServerName = new("textEditor.tabText.includeServerName", true);

    /// <summary>DLG-010 Text Editor ▸ File Defaults settings (Linux addition).</summary>
    public static readonly Setting<DefaultFileEncodingOption> EditorDefaultFileEncoding =
        new("textEditor.fileDefaults.defaultEncoding", DefaultFileEncodingOption.Utf8Bom);
    public static readonly Setting<DefaultLineEndingOption> EditorDefaultLineEndings =
        new("textEditor.fileDefaults.defaultLineEndings", DefaultLineEndingOption.Lf);
    public static readonly Setting<FallbackFileEncodingOption> EditorFallbackFileEncoding =
        new("textEditor.fileDefaults.fallbackEncoding", FallbackFileEncodingOption.Windows1252);

    /// <summary>DLG-010 Environment ▸ Documents "Detect when file is changed outside the environment" (default on).</summary>
    public static readonly Setting<bool> AutoRecoverEnabled = new("environment.autoRecover.enabled", true);
    public static readonly Setting<int> AutoRecoverIntervalMinutes = new("environment.autoRecover.intervalMinutes", 5);
    public static readonly Setting<int> AutoRecoverLifetimeDays = new("environment.autoRecover.lifetimeDays", 7);

    public static readonly Setting<bool> DocumentsDetectExternalChanges =
        new("environment.documents.detectExternalChanges", true);

    /// <summary>DLG-010 Environment ▸ Documents "Reload modified files unless there are unsaved changes" (default on).</summary>
    public static readonly Setting<bool> DocumentsAutoReloadUnmodified =
        new("environment.documents.autoReloadUnmodified", true);

    /// <summary>DLG-010 Environment ▸ Documents "Allow editing of read-only files; warn when attempting to save" (default on).</summary>
    public static readonly Setting<bool> DocumentsAllowEditingReadOnly =
        new("environment.documents.allowEditingReadOnly", true);

    /// <summary>DLG-010 Environment ▸ Documents "Open file using directory of currently active document" (default on).</summary>
    public static readonly Setting<bool> DocumentsOpenUsingActiveDirectory =
        new("environment.documents.openUsingActiveDirectory", true);

    /// <summary>DLG-010 Environment ▸ Documents "Check for consistent line endings on load" (default on).</summary>
    public static readonly Setting<bool> DocumentsCheckLineEndings =
        new("environment.documents.checkLineEndings", true);

    /// <summary>DLG-010 Environment ▸ Documents "Save documents as Unicode when data cannot be saved in codepage" (default off).</summary>
    public static readonly Setting<bool> DocumentsSaveAsUnicodeWhenNeeded =
        new("environment.documents.saveAsUnicodeWhenNeeded", false);

    /// <summary>DLG-010 Environment ▸ Documents "Save files with a specific encoding" (default off).</summary>
    public static readonly Setting<bool> DocumentsSaveWithSpecificEncoding =
        new("environment.documents.saveWithSpecificEncoding", false);

    /// <summary>DLG-010 Environment ▸ Documents "Save encoding" (default Windows-1252; see <see cref="TextEncodingCatalog.ToSettingValue"/>).</summary>
    public static readonly Setting<string> DocumentsSaveEncoding =
        new("environment.documents.saveEncoding", "1252");

    /// <summary>DLG-010 Object Explorer ▸ General "Group objects by schema" (default off).</summary>
    public static readonly Setting<bool> ObjectExplorerGroupBySchema =
        new("objectExplorer.general.groupBySchema", false);

    /// <summary>DLG-010 Object Explorer ▸ General "Hide system objects in Object Explorer" (default off).</summary>
    public static readonly Setting<bool> ObjectExplorerHideSystemObjects =
        new("objectExplorer.general.hideSystemObjects", false);

    /// <summary>DLG-010 Object Explorer ▸ Commands ▸ Drag/Drop "Prepend dragged object name with schema and period" (default on).</summary>
    public static readonly Setting<bool> ObjectExplorerDragPrependSchema =
        new("objectExplorer.commands.dragDrop.prependSchema", true);

    /// <summary>DLG-010 Object Explorer ▸ Commands ▸ Drag/Drop "Surround object names with brackets when dragged" (default on).</summary>
    public static readonly Setting<bool> ObjectExplorerDragSurroundBrackets =
        new("objectExplorer.commands.dragDrop.surroundWithBrackets", true);

    /// <summary>DLG-010 Object Explorer ▸ Commands ▸ Rename Options "Prompt to confirm the renaming of schema objects" (default on).</summary>
    public static readonly Setting<bool> ObjectExplorerPromptRenameSchemaObjects =
        new("objectExplorer.commands.rename.promptConfirm", true);

    /// <summary>DLG-010 Object Explorer ▸ Commands ▸ Table and View Options "Value for Edit Top &lt;n&gt; Rows command" (default 200).</summary>
    public static readonly Setting<int> ObjectExplorerEditTopRows =
        new("objectExplorer.commands.editTopRows", 200);

    /// <summary>DLG-010 Object Explorer ▸ Commands ▸ Table and View Options "Value for Select Top &lt;n&gt; Rows command" (default 1000).</summary>
    public static readonly Setting<int> ObjectExplorerSelectTopRows =
        new("objectExplorer.commands.selectTopRows", 1000);

    /// <summary>DLG-010 Object Explorer ▸ Commands ▸ Task Dialogs "Remember task dialog position" (default off).</summary>
    public static readonly Setting<bool> ObjectExplorerRememberTaskDialogPosition =
        new("objectExplorer.commands.rememberTaskDialogPosition", false);

    /// <summary>DLG-010 Object Explorer ▸ Scripting ▸ Version options "Match script settings to source" (fixed true in TSDM).</summary>
    public static readonly Setting<bool> ScriptingMatchSourceVersion =
        new("objectExplorer.scripting.matchSourceVersion", true);

    /// <summary>DLG-010 Object Explorer ▸ Scripting ▸ Version options "Script for database engine type" (disabled in TSDM).</summary>
    public static readonly Setting<string> ScriptingDatabaseEngineType =
        new("objectExplorer.scripting.databaseEngineType", "Standalone SQL Server");

    /// <summary>DLG-010 Object Explorer ▸ Scripting ▸ Version options "Script for database engine edition" (disabled in TSDM).</summary>
    public static readonly Setting<string> ScriptingDatabaseEngineEdition =
        new("objectExplorer.scripting.databaseEngineEdition", "SQL Server Standard Edition");

    /// <summary>DLG-010 Object Explorer ▸ Scripting ▸ Version options "Script for server version" (disabled in TSDM).</summary>
    public static readonly Setting<string> ScriptingServerVersion =
        new("objectExplorer.scripting.serverVersion", "SQL Server 2025");

    /// <summary>DLG-010 Designers ▸ Table Options "Override connection string time-out value for table designer updates" (default on).</summary>
    public static readonly Setting<bool> DesignerOverrideConnectionTimeout =
        new("designers.tableOptions.overrideConnectionTimeout", true);

    /// <summary>DLG-010 Designers ▸ Table Options "Transaction time-out after (seconds)" (default 30).</summary>
    public static readonly Setting<int> DesignerTransactionTimeoutSeconds =
        new("designers.tableOptions.transactionTimeoutSeconds", 30);

    /// <summary>DLG-010 Designers ▸ Table Options "Auto generate change scripts" (default off).</summary>
    public static readonly Setting<bool> DesignerAutoGenerateChangeScripts =
        new("designers.tableOptions.autoGenerateChangeScripts", false);

    /// <summary>DLG-010 Designers ▸ Table Options "Warn on null primary keys" (default off).</summary>
    public static readonly Setting<bool> DesignerWarnOnNullPrimaryKeys =
        new("designers.tableOptions.warnOnNullPrimaryKeys", false);

    /// <summary>DLG-010 Designers ▸ Table Options "Warn about difference detection" (default on).</summary>
    public static readonly Setting<bool> DesignerWarnAboutDifferenceDetection =
        new("designers.tableOptions.warnAboutDifferenceDetection", true);

    /// <summary>DLG-010 Designers ▸ Table Options "Warn about tables affected" (default on).</summary>
    public static readonly Setting<bool> DesignerWarnAboutTablesAffected =
        new("designers.tableOptions.warnAboutTablesAffected", true);

    /// <summary>DLG-010 Designers ▸ Table Options "Prevent saving changes that require table re-creation" (default on).</summary>
    public static readonly Setting<bool> DesignerPreventSavingChangesRequiringTableRecreation =
        new("designers.tableOptions.preventSavingChangesRequiringTableRecreation", true);

    /// <summary>DLG-010 Output Window "Object Explorer" logging channel (default on).</summary>
    public static readonly Setting<bool> OutputWindowObjectExplorer =
        new("outputWindow.objectExplorer", true);

    /// <summary>DLG-010 Output Window "SQL Client" logging channel (default off; takes effect after restart).</summary>
    public static readonly Setting<bool> OutputWindowSqlClient =
        new("outputWindow.sqlClient", false);

    /// <summary>DLG-010 Output Window "Microsoft Entra Interactive authentication" logging channel (default off).</summary>
    public static readonly Setting<bool> OutputWindowEntraInteractive =
        new("outputWindow.entraInteractive", false);

    /// <summary>DLG-010 Output Window "Metadata queries" (SMO) trace level (default None).</summary>
    public static readonly Setting<OutputLogLevelOption> OutputWindowMetadataQueries =
        new("outputWindow.metadataQueries", OutputLogLevelOption.None);

    /// <summary>DLG-010 Output Window "SQL Parser" trace level (default None).</summary>
    public static readonly Setting<OutputLogLevelOption> OutputWindowSqlParser =
        new("outputWindow.sqlParser", OutputLogLevelOption.None);

    private static readonly JsonSerializerOptions Format = new() { WriteIndented = true };
    private JsonObject _values = new();

    /// <summary>Full path to the backing settings JSON file.</summary>
    public string FilePath => _file;
    public string StateDirectory => _paths.State;
    public string DataDirectory => _paths.Data;

    /// <summary>Raised after a setting is updated (with the setting key) or after <see cref="Reload"/>
    /// (with null) so open editors and tool windows apply changes immediately.</summary>
    public event EventHandler<string?>? Changed;

    public SettingsStore CreatePresenterStore() => new(_paths, _reportRecovery, "presenter-settings.json");

    public void Reload()
    {
        using var lease = OpenLock();
        _values = ReadOverrides();
        Changed?.Invoke(this, null);
    }

    /// <summary>Reads the raw JSON text of <see cref="FilePath"/>, or an empty JSON object if the
    /// file does not exist yet.</summary>
    public string ReadRawJson()
    {
        using var lease = OpenLock();
        return File.Exists(_file) ? File.ReadAllText(_file) : "{}\n";
    }

    /// <summary>Validates that <paramref name="json"/> is a valid JSON object without duplicate
    /// properties.</summary>
    public static bool TryValidateJsonObject(string json, out string? error)
    {
        try
        {
            if (JsonNode.Parse(json, documentOptions: new() { AllowDuplicateProperties = false }) is JsonObject)
            {
                error = null;
                return true;
            }

            error = Localizer.CoreText("SettingsObject");
            return false;
        }
        catch (JsonException ex)
        {
            error = ex.Message;
            return false;
        }
    }

    /// <summary>Validates and writes raw JSON text to <see cref="FilePath"/>, then updates the
    /// in-memory values and notifies listeners.</summary>
    public void SaveRawJson(string json)
    {
        var parsed = JsonNode.Parse(json, documentOptions: new() { AllowDuplicateProperties = false }) as JsonObject
            ?? throw new JsonException(Localizer.CoreText("SettingsObject"));

        using var lease = OpenLock();
        var temporary = _file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, json);
            File.Move(temporary, _file, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }

        _values = MigrateLegacyStartup(parsed);
        Changed?.Invoke(this, null);
    }

    /// <summary>Deletes the user settings file and restores all settings to their defaults
    /// (DLG-010 §7).</summary>
    public void ResetAll()
    {
        using var lease = OpenLock();
        if (File.Exists(_file))
            File.Delete(_file);
        _values = new JsonObject();
        Changed?.Invoke(this, null);
    }

    public T Get<T>(Setting<T> setting) => Get(_values, setting);

    /// <summary>Returns true if any persisted non-default setting key starts with <paramref name="prefix"/>.</summary>
    public bool HasKeyPrefix(string prefix)
    {
        foreach (var entry in _values)
        {
            if (entry.Key.StartsWith(prefix, StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    private static T Get<T>(JsonObject values, Setting<T> setting)
    {
        if (!values.TryGetPropertyValue(setting.Key, out var value))
            return setting.DefaultValue;

        if (value is null)
            return default(T) is null ? default! : setting.DefaultValue;

        try
        {
            return value.Deserialize<T>()!;
        }
        catch (JsonException)
        {
            return setting.DefaultValue;
        }
    }

    public void Set<T>(Setting<T> setting, T value) => Update(setting, _ => value);

    internal void Update<T>(Setting<T> setting, Func<T, T> update) =>
        UpdateOverrides(overrides => WriteOverride(overrides, setting, update(Get(overrides, setting))), setting.Key);

    internal void Update<T>(Setting<T> first, Setting<T> second, Func<T, T, (T First, T Second)> update) =>
        UpdateOverrides(overrides =>
        {
            var (firstValue, secondValue) = update(Get(overrides, first), Get(overrides, second));
            WriteOverride(overrides, first, firstValue);
            WriteOverride(overrides, second, secondValue);
        }, changedKey: null);

    internal void SetBooleans(IReadOnlyList<Setting<bool>> settings, bool? value) =>
        UpdateOverrides(overrides =>
        {
            foreach (var setting in settings)
                WriteOverride(overrides, setting, value ?? setting.DefaultValue);
        }, changedKey: null);

    private static void WriteOverride<T>(JsonObject overrides, Setting<T> setting, T value)
    {
        var node = JsonSerializer.SerializeToNode(value);
        if (JsonNode.DeepEquals(node, JsonSerializer.SerializeToNode(setting.DefaultValue)))
            overrides.Remove(setting.Key);
        else
            overrides[setting.Key] = node;
    }

    private void UpdateOverrides(Action<JsonObject> update, string? changedKey)
    {
        using var lease = OpenLock();
        var overrides = ReadOverrides();
        update(overrides);

        var temporary = _file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                JsonSerializer.Serialize(output, overrides, Format);
            File.Move(temporary, _file, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
        _values = overrides;
        Changed?.Invoke(this, changedKey);
    }

    private FileStream OpenLock()
    {
        Directory.CreateDirectory(_paths.Config);
        return new FileStream(_file + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }

    private JsonObject ReadOverrides()
    {
        try
        {
            using var input = File.OpenRead(_file);
            return MigrateLegacyStartup(JsonNode.Parse(input, documentOptions: new() { AllowDuplicateProperties = false }) as JsonObject
                ?? throw new JsonException(Localizer.CoreText("SettingsObject")));
        }
        catch (FileNotFoundException)
        {
            return new JsonObject();
        }
        catch (JsonException)
        {
            var backup = _file + ".bad";
            if (File.Exists(backup))
                backup = _file + "." + Guid.NewGuid().ToString("N") + ".bad";
            File.Move(_file, backup);
            _reportRecovery(Localizer.CoreText("SettingsRecovery", backup));
            return new JsonObject();
        }
    }

    /// <summary>Replaces a legacy <c>environment.startup</c> value with the equivalent check boxes
    /// (<c>EmptyEnvironment</c> → all unchecked). A check box already present in
    /// <paramref name="values"/> wins; an unrecognized legacy value is dropped.</summary>
    private static JsonObject MigrateLegacyStartup(JsonObject values)
    {
        if (!values.TryGetPropertyValue(LegacyStartupKey, out var node))
            return values;
        values.Remove(LegacyStartupKey);
        StartupPlan plan;
        try
        {
            if (node is null)
                return values;
            plan = StartupPlan.FromLegacy(node.Deserialize<StartupOption>());
        }
        catch (JsonException)
        {
            return values;
        }

        foreach (var (setting, value) in new[]
        {
            (StartupOpenMostRecentSolution, plan.OpenMostRecentSolution),
            (StartupOpenQueryWindow, plan.OpenQueryWindow),
            (StartupOpenObjectExplorer, plan.OpenObjectExplorer),
            (StartupOpenActivityMonitor, plan.OpenActivityMonitor)
        })
        {
            if (!values.ContainsKey(setting.Key))
                WriteOverride(values, setting, value);
        }
        return values;
    }
}
