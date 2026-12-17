using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Tsdm.Core;

namespace Tsdm.App;

internal sealed record WindowMenuDocumentEntry(object Document, string Title, string? Tooltip, bool IsActive);

internal sealed partial class ShellMenu : Border
{
    // Original stroke icons on a 14x14 grid for Query menu items (SH-002 §5, §6).
    private static readonly Dictionary<string, string> QueryIconGeometry = new(StringComparer.Ordinal)
    {
        ["ConnectQuery"] = "M2,7 H5 M9,7 H12 M5,4.5 V9.5 M5,5.5 H8.5 V8.5 H5",
        ["DisconnectQuery"] = "M2,7 H4.5 M9.5,7 H12 M4.5,4.5 V9.5 M9.5,4.5 V9.5 M5.5,3 L8.5,11",
        ["ChangeConnection"] = "M2,5 H10.5 M8,2.5 L10.5,5 L8,7.5 M12,9 H3.5 M6,6.5 L3.5,9 L6,11.5",
        ["ExecuteQuery"] = "M3.5,2.5 L11.5,7 L3.5,11.5 Z",
        ["CancelQuery"] = "M3.5,3.5 H10.5 V10.5 H3.5 Z",
        ["ParseQuery"] = "M2.5,7.5 L5.5,10.5 L11.5,3.5",
        ["IntelliSenseEnabled"] = "M7,2 A3.5,3.5 0 1 0 7,9 V11 M5.5,12.5 H8.5",
        ["ActualPlan"] = "M2,2.5 H5 V5.5 H2 Z M9,2.5 H12 V5.5 H9 Z M5.5,8.5 H8.5 V11.5 H5.5 Z M5,4 H9 M7,4 V8.5",
        ["LiveStatistics"] = "M1.5,7.5 H4 L5.5,3.5 L8,11 L10,6 L12.5,7.5",
        ["ClientStatistics"] = "M2.5,11.5 V7 M6.5,11.5 V3.5 M10.5,11.5 V5.5 M1.5,11.5 H12.5",
        ["SqlCmdMode"] = "M2.5,4 L6,7 L2.5,10 M7.5,10 H12",
        ["ResultsText"] = "M2,3 H12 M2,6.5 H10 M2,10 H12 M2,13 H8",
        ["ResultsGrid"] = "M2,2 H12 V12 H2 Z M2,5.5 H12 M2,9 H12 M5.5,2 V12 M9,2 V12",
        ["ResultsFile"] = "M3,1.5 H9 L12,4.5 V12.5 H3 Z M9,1.5 V4.5 H12 M5,7.5 H10 M5,10 H8.5",
        ["WordWrap"] = "M2,3.5 H12 M2,7 H10.5 A1.5,1.5 0 0 1 10.5,10 H6.5 M8,8.5 L6.5,10 L8,11.5 M2,10.5 H4.5"
    };

    private readonly Localizer _language;
    private readonly MenuItem _query;
    private readonly MenuItem _resultsTo;
    private readonly List<MenuItem> _toggleItems = [];
    private readonly List<MenuItem> _formatItems = [];
    private readonly MenuItem _designer;
    private readonly MenuItem _primaryKey;
    private bool _primaryKeyRemoves;
    private readonly MenuItem _save;
    private readonly MenuItem _saveAs;
    private readonly MenuItem _advancedSaveOptions;
    private readonly MenuItem _goToLine;
    private readonly MenuItem _insertFileAsText;
    private readonly MenuItem _saveGridResults;
    private readonly MenuItem _refresh;
    private readonly Separator _refreshSeparator;
    private readonly MenuItem _recent;
    private readonly Separator _recentSeparator;
    private readonly MenuItem _editorAppearanceMenu;
    private readonly MenuItem _windowMenu;
    private readonly MenuItem _applyWindowLayout;
    private readonly MenuItem _noSavedLayouts;
    private readonly Control[] _windowPaneItems;
    private readonly MenuItem _restoreClosedTab;
    private readonly MenuItem _pinTab;
    private readonly MenuItem _windowsItem;
    private readonly List<MenuItem> _windowDocumentItems = [];
    private readonly (MenuItem Item, string Key)[] _topLevelMenus;
    private readonly List<(MenuItem Item, string Command, KeyGesture? FallbackGesture)> _shortcutItems = [];
    private readonly CommandRegistry _commands;
    private readonly KeyBindingMap? _keyMap;
    private IReadOnlyList<string> _recentPaths = [];
    private int _maxRecentFiles = SettingsStore.RecentFilesCount.DefaultValue;
    private int _maxWindowMenuItems = SettingsStore.WindowMenuItemsCount.DefaultValue;
    private bool _useTitleCaseMenuBar = SettingsStore.TitleCaseMenuBar.DefaultValue;

    internal ShellMenu(Localizer language, DesktopApp? app, CommandRegistry commands, ShellToolbar toolbar,
        KeyBindingMap? keyMap = null)
    {
        _language = language;
        _commands = commands;
        _keyMap = keyMap;
        Classes.Add("menuBar");
        var save = Action("SaveDocument", "Ctrl+S");
        var saveAs = Action("SaveDocumentAs");
        var advancedSaveOptions = Action("AdvancedSaveOptions");
        advancedSaveOptions.IsVisible = false;
        var goToLine = Action("GoToLine", "Ctrl+G");
        var insertFileAsText = Action("InsertFileAsText");
        var saveGridResults = Action("SaveResultsAs");
        saveGridResults.IsVisible = false;
        var refresh = Action("Refresh", "F5");
        var refreshSeparator = new Separator();
        var recent = Branch("RecentFiles");
        var recentSeparator = new Separator();
        var fileMenu = Branch("FileMenu",
            Action("ConnectObjectExplorer"),
            Action("DisconnectObjectExplorer"),
            new Separator(),
            Branch("NewMenu",
                Action("NewProject", "Ctrl+Shift+N"),
                new Separator(),
                Action("NewFile", "Ctrl+Alt+N"),
                new Separator(),
                Action("NewQuery", "Ctrl+N"),
                Action("DatabaseEngineQuery")),
            Branch("OpenMenu",
                Action("OpenProject", "Ctrl+Shift+O"),
                Action("MergeExtendedEvents"),
                new Separator(),
                Action("OpenFile", "Ctrl+O"),
                new Separator(),
                Action("OpenFileNewConnection"),
                Action("OpenFileDisconnected")),
            new Separator(),
            Action("CloseDocument"),
            Action("CloseSolution"),
            new Separator(),
            save,
            saveAs,
            advancedSaveOptions,
            Action("SaveAll", "Ctrl+Shift+S"),
            new Separator(),
            Action("PageSetup"),
            Action("Print"),
            new Separator(),
            recent,
            recentSeparator,
            Action("Exit", "Alt+F4"));
        var editMenu = Branch("EditMenu",
            Branch("GoToMenu",
                goToLine,
                Action("NextIssue", "Alt+PageDown"),
                Action("PreviousIssue", "Alt+PageUp"),
                new Separator(),
                Action("LastEdit", "Ctrl+Shift+Back")),
            Branch("FindMenu",
                Action("QuickFind", "Ctrl+F"),
                Action("QuickReplace", "Ctrl+H"),
                Action("FindInFiles"),
                Action("ReplaceInFiles", "Ctrl+Shift+H")),
            new Separator(),
            Action("Undo", "Ctrl+Z"),
            Action("Redo", "Ctrl+Y"),
            new Separator(),
            Action("Cut", "Ctrl+X"),
            Action("Copy", "Ctrl+C"),
            Action("Paste", "Ctrl+V"),
            Action("Duplicate"),
            Action("Delete", "Delete"),
            new Separator(),
            Action("SelectAll", "Ctrl+A"),
            saveGridResults,
            new Separator(),
            insertFileAsText,
            Branch("AdvancedMenu",
                Action("FormatSql"),
                Action("Tabify"),
                Action("Untabify"),
                Action("Uppercase", "Ctrl+Shift+U"),
                Action("Lowercase", "Ctrl+Shift+L"),
                Action("MoveLinesUp", "Alt+Up"),
                Action("MoveLinesDown", "Alt+Down"),
                Action("DeleteWhitespace"),
                Action("ExpandSelection"),
                Action("ViewWhitespace"),
                ToggleAction("WordWrap"),
                Action("IncrementalSearch", "Ctrl+I"),
                Action("ToggleLineComment", "Ctrl+OemQuestion"),
                Action("ToggleBlockComment", "Ctrl+Shift+OemQuestion"),
                Action("SortLines"),
                Action("JoinLines"),
                Action("NextSubword", "Ctrl+Alt+Right"),
                Action("PreviousSubword", "Ctrl+Alt+Left"),
                Action("ExpandToLine", "Shift+Alt+E"),
                Action("CommentSelection"),
                Action("UncommentSelection"),
                Action("IncreaseIndent"),
                Action("DecreaseIndent"),
                FormatBranch("EndOfLineMenu", FileFormatCommands.CrLf, FileFormatCommands.Lf),
                FormatBranch("IndentationMenu", FileFormatCommands.Tabs, FileFormatCommands.Spaces),
                FormatBranch("EncodingMenu", FileFormatCommands.Utf8Bom, FileFormatCommands.Utf8,
                    FileFormatCommands.Utf16Le, FileFormatCommands.Utf16Be, FileFormatCommands.Windows1252)),
            Branch("BookmarksMenu",
                Action("ToggleBookmark"),
                Action("EnableAllBookmarks"),
                Action("EnableBookmark"),
                Action("PreviousBookmark"),
                Action("NextBookmark"),
                Action("ClearBookmarks"),
                new Separator(),
                Action("PreviousDocumentBookmark"),
                Action("NextDocumentBookmark"),
                Action("ClearDocumentBookmarks")),
            Branch("OutliningMenu",
                Action("ToggleOutlining"),
                Action("ToggleAllOutlining"),
                Action("StopOutlining"),
                Action("StartOutlining"),
                Action("StopHiding")),
            Branch("IntelliSenseMenu",
                Action("ListMembers", "Ctrl+J"),
                Action("ParameterInfo", "Ctrl+Shift+Space"),
                Action("QuickInfo"),
                Action("CompleteWord", "Ctrl+Space"),
                Action("SwitchCompletion", "Ctrl+Alt+Space"),
                Action("RefreshCache", "Ctrl+Shift+R"),
                new Separator(),
                Action("SurroundWith"),
                Action("InsertSnippet")),
            Branch("MultipleCaretsMenu",
                Action("NextCaret", "Shift+Alt+OemPeriod"),
                Action("AllCarets", "Shift+Alt+OemSemicolon"),
                Action("RemoveCaret", "Shift+Alt+OemComma"),
                Action("MoveCaret", "Shift+Alt+OemQuestion"),
                Action("RotateCaretDown"),
                Action("RotateCaretUp")));
        var viewMenu = Branch("ViewMenu",
            Action("ObjectExplorer", "F8"),
            Action("ObjectExplorerDetails", "F7"),
            Action("RegisteredServers", "Ctrl+Alt+G"),
            Action("TemplateExplorer", "Ctrl+Alt+T"),
            new Separator(),
            Action("SolutionExplorer", "Ctrl+Alt+L"),
            new Separator(),
            Action("BookmarksWindow"),
            new Separator(),
            Action("ErrorList"),
            Action("Output", "Ctrl+Alt+O"),
            new Separator(),
            Branch("PresenterMenu",
                Action("PresenterMode", "Ctrl+Shift+F5"),
                Action("PresenterSettings"),
                Action("ResetPresenterFonts")),
            Branch("ToolbarsMenu", toolbar.CreateVisibilityItems()),
            Action("FullScreen", "Shift+Alt+Enter"),
            new Separator(),
            Action("NavigateBackward", "Ctrl+OemMinus"),
            Action("NavigateForward", "Ctrl+Shift+OemMinus"),
            new Separator(),
            Action("PropertiesWindow", "F4"),
            refreshSeparator,
            refresh);
        var resultsTo = Branch("ResultsToMenu",
            Destination("ResultsText", "Ctrl+T", ResultDestination.Text),
            Destination("ResultsGrid", "Ctrl+D", ResultDestination.Grid),
            Destination("ResultsFile", "Ctrl+Shift+F", ResultDestination.File));
        _resultsTo = resultsTo;
        // QE-006 §6 / SH-002 §6: the active editor's destination is marked.
        resultsTo.SubmenuOpened += (_, _) => SyncQueryState();
        var queryMenu = Branch("QueryMenu",
            Branch("QueryConnectionMenu",
                Action("ConnectQuery"),
                Action("DisconnectQuery"),
                Action("DisconnectAllQueries"),
                Action("ChangeConnection")),
            new Separator(),
            Action("OpenServerInExplorer", "Alt+F8"),
            Action("TemplateParameters", "Ctrl+Shift+M"),
            new Separator(),
            Action("ExecuteQuery", "F5"),
            Action("CancelQuery", "Alt+Pause"),
            Action("ParseQuery", "Ctrl+F5"),
            Action("EstimatedPlan", "Ctrl+L"),
            ToggleAction("IntelliSenseEnabled"),
            new Separator(),
            ToggleAction("ActualPlan", "Ctrl+M"),
            ToggleAction("LiveStatistics"),
            ToggleAction("ClientStatistics", "Shift+Alt+S"),
            Action("ResetClientStatistics"),
            new Separator(),
            ToggleAction("SqlCmdMode"),
            new Separator(),
            resultsTo,
            new Separator(),
            Action("QueryOptions"));
        var primaryKey = Action("PrimaryKey");
        var tableDesignerMenu = Branch("TableDesignerMenu",
            primaryKey,
            Action("InsertColumn"),
            Action("DeleteColumn"),
            new Separator(),
            Action("Relationships"),
            Action("IndexesKeys"),
            Action("CheckConstraints"),
            new Separator(),
            Action("GenerateChangeScript"));
        var editorAppearanceMenu = Branch("EditorAppearanceMenu",
            EditorAppearanceItem("MatchTheme", EditorAppearanceOption.MatchTheme),
            EditorAppearanceItem("EditorLight", EditorAppearanceOption.Light),
            EditorAppearanceItem("EditorDark", EditorAppearanceOption.Dark),
            EditorAppearanceItem("EditorLightContrast", EditorAppearanceOption.LightHighContrast),
            EditorAppearanceItem("EditorDarkContrast", EditorAppearanceOption.DarkHighContrast));
        _editorAppearanceMenu = editorAppearanceMenu;
        editorAppearanceMenu.SubmenuOpened += (_, _) => SyncEditorAppearance();
        var toolsMenu = Branch("ToolsMenu",
            Action("SnippetsManager"),
            new Separator(),
            CreateThemeMenu(app, commands),
            editorAppearanceMenu,
            Action("Options"));
        var windowsItem = Action("Windows");
        var pinTab = Action("PinTab");
        var nextPane = Action("NextPane", "F6");
        var previousPane = Action("PreviousPane", "Shift+F6");
        var showResultsPane = Action("ShowResultsPane", "Ctrl+R");
        var paneSeparator = new Separator();
        _windowPaneItems = [nextPane, previousPane, showResultsPane, paneSeparator];
        foreach (var item in _windowPaneItems)
            item.IsVisible = false;
        _restoreClosedTab = new MenuItem { Name = "RestoreClosedTab", Command = commands["RestoreClosedTab"] };
        _noSavedLayouts = Action("NoSavedLayouts");
        _applyWindowLayout = Branch("ApplyWindowLayoutMenu", _noSavedLayouts);
        var windowMenu = Branch("WindowMenu",
            nextPane,
            previousPane,
            showResultsPane,
            paneSeparator,
            Action("SplitTab"),
            new Separator(),
            Action("Dock"),
            Action("DockInTabGroup"),
            Action("AutoHide"),
            Action("MoveToNewWindow"),
            new Separator(),
            pinTab,
            new Separator(),
            Action("SaveWindowLayout"),
            _applyWindowLayout,
            Action("ManageWindowLayouts"),
            Action("ResetWindowLayout"),
            new Separator(),
            Action("AutoHideAll"),
            Action("CloseAllTabs"),
            _restoreClosedTab,
            new Separator(),
            Action("ResetExplorerDetails"),
            new Separator(),
            windowsItem);
        _windowMenu = windowMenu;
        _pinTab = pinTab;
        _windowsItem = windowsItem;
        windowMenu.SubmenuOpened += (_, _) => SyncWindowDocuments();
        var helpMenu = Branch("HelpMenu",
            Action("ViewHelp", "Ctrl+F1"),
            Action("GettingStarted"),
            Action("TipsAndTricks"),
            new Separator(),
            Action("ReleaseNotes"),
            new Separator(),
            Action("CloseIdleConnections"),
            Action("ClearEntraCache"),
            new Separator(),
            Action("About"));

        _query = queryMenu;
        queryMenu.SubmenuOpened += (_, _) => SyncQueryState();
        _designer = tableDesignerMenu;
        _primaryKey = primaryKey;
        tableDesignerMenu.SubmenuOpened += (_, _) => SyncDesignerState();
        _save = save;
        _saveAs = saveAs;
        _advancedSaveOptions = advancedSaveOptions;
        _goToLine = goToLine;
        _insertFileAsText = insertFileAsText;
        _saveGridResults = saveGridResults;
        _refresh = refresh;
        _refreshSeparator = refreshSeparator;
        _recent = recent;
        _recentSeparator = recentSeparator;
        _topLevelMenus =
        [
            (fileMenu, "FileMenu"),
            (editMenu, "EditMenu"),
            (viewMenu, "ViewMenu"),
            (queryMenu, "QueryMenu"),
            (tableDesignerMenu, "TableDesignerMenu"),
            (toolsMenu, "ToolsMenu"),
            (windowMenu, "WindowMenu"),
            (helpMenu, "HelpMenu")
        ];
        _language.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == "Item[]")
                ApplyMenuBarCasing();
        };
        var menu = new Menu
        {
            Classes = { "shell" },
            Items = { fileMenu, editMenu, viewMenu, queryMenu, tableDesignerMenu, toolsMenu, windowMenu, helpMenu }
        };
        var search = new FeatureSearch(language, SearchEntries)
        {
            Margin = new Thickness(8, 0),
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
        };
        DockPanel.SetDock(menu, Avalonia.Controls.Dock.Left);
        Child = new DockPanel { LastChildFill = false, Children = { menu, search } };
        SetRecentFiles([]);
        SyncShortcuts();
        if (_keyMap != null)
        {
            _keyMap.Changed += OnKeyMapChanged;
            DetachedFromVisualTree += (_, _) => _keyMap.Changed -= OnKeyMapChanged;
        }

        MenuItem EditorAppearanceItem(string key, EditorAppearanceOption option)
        {
            var item = Action(key);
            item.ToggleType = MenuItemToggleType.Radio;
            item.GroupName = "EditorAppearance";
            item.Tag = option;
            return item;
        }

        MenuItem Branch(string key, params Control[] children)
        {
            var item = new MenuItem { Name = key };
            item.Bind(MenuItem.HeaderProperty, LocExtension.Bind(language, key));
            foreach (var child in children)
                item.Items.Add(child);
            return item;
        }

        // SH-002 §6: Set End of Line Sequence, Set Indentation and Set Encoding mark the active document's choice.
        MenuItem FormatBranch(string key, params string[] commandKeys)
        {
            var branch = Branch(key);
            foreach (var commandKey in commandKeys)
            {
                var item = Action(commandKey);
                item.ToggleType = MenuItemToggleType.Radio;
                item.GroupName = key;
                _formatItems.Add(item);
                branch.Items.Add(item);
            }
            branch.SubmenuOpened += (_, _) => SyncFormatState();
            return branch;
        }

        MenuItem Destination(string key, string gesture, ResultDestination destination)
        {
            var item = Action(key, gesture);
            item.ToggleType = MenuItemToggleType.Radio;
            item.GroupName = "ResultsTo";
            item.Tag = destination;
            item.Icon = CreateFramedQueryIcon(key);
            return item;
        }

        MenuItem ToggleAction(string key, string? gesture = null)
        {
            var item = Action(key, gesture);
            item.ToggleType = MenuItemToggleType.CheckBox;
            item.Icon = CreateFramedQueryIcon(key);
            _toggleItems.Add(item);
            return item;
        }

        MenuItem Action(string key, string? gesture = null)
        {
            var item = new MenuItem { Name = key, Command = commands[key] };
            if (key is not ("SaveDocument" or "SaveDocumentAs" or "GoToLine"))
                item.Bind(MenuItem.HeaderProperty, LocExtension.Bind(language, key));
            var fallback = gesture == null ? null : KeyGesture.Parse(gesture);
            item.InputGesture = fallback;
            // SH-002 keeps Ctrl+P active without displaying it in the File menu.
            if (key != "Print")
                _shortcutItems.Add((item, key, fallback));
            if (TryCreateQueryIcon(key) is { } icon)
                item.Icon = icon;
            else
                item.Icon = TableDesignerToolbar.CreateIcon(key);
            return item;
        }
    }

    internal Action RestoreSearchFocus { get; set; } = () => { };
    internal Action<string> OpenSetting { get; set; } = _ => { };

    private IEnumerable<FeatureSearchEntry> SearchEntries()
    {
        foreach (var (item, _) in _topLevelMenus)
        {
            foreach (var entry in MenuEntries(item, string.Empty))
                yield return entry;
        }

        foreach (var entry in SettingsEntries(OptionsCatalog.BuildDefault(showUpdateCheck: DesktopApp.ShowsUpdateSetting), _language["Options"].TrimEnd('.')))
            yield return entry;
    }

    private IEnumerable<FeatureSearchEntry> MenuEntries(MenuItem item, string path)
    {
        if (!item.IsVisible || item.Header is not string header)
            yield break;
        var label = header.Replace("__", "\0", StringComparison.Ordinal)
            .Replace("_", "", StringComparison.Ordinal).Replace('\0', '_');
        if (item.Command is { } command && item.IsEnabled && command.CanExecute(item.CommandParameter))
        {
            yield return new FeatureSearchEntry(label, path, () =>
            {
                RestoreSearchFocus();
                if (command.CanExecute(item.CommandParameter))
                    command.Execute(item.CommandParameter);
            });
        }

        var childPath = string.IsNullOrEmpty(path) ? label : $"{path} ▸ {label}";
        foreach (var child in item.Items.OfType<MenuItem>())
        {
            foreach (var entry in MenuEntries(child, childPath))
                yield return entry;
        }
    }

    private IEnumerable<FeatureSearchEntry> SettingsEntries(OptionsCategory category, string path)
    {
        var categoryPath = category.Id == OptionsCatalog.AllSettingsId
            ? path : $"{path} ▸ {_language[category.TitleKey]}";
        foreach (var setting in category.Settings)
        {
            var label = _language[setting.LabelKey];
            yield return new FeatureSearchEntry(label, categoryPath, () => OpenSetting(label));
        }
        foreach (var child in category.Children)
        {
            foreach (var entry in SettingsEntries(child, categoryPath))
                yield return entry;
        }
    }

    private void OnKeyMapChanged(object? sender, EventArgs e) => SyncShortcuts();

    /// <summary>Synchronizes menu item shortcut displays with the current <see cref="KeyBindingMap"/> (SH-007 #7).</summary>
    internal void SyncShortcuts()
    {
        var restoreShortcut = _keyMap == null
            ? KeyChord.Parse("Ctrl+K, Ctrl+Z")
            : _keyMap.GetPrimaryBinding("RestoreClosedTab")?.Chord;
        MenuShortcut.Set(_restoreClosedTab, _language, "RestoreClosedTab", restoreShortcut);
        if (_keyMap == null)
            return;
        foreach (var (item, command, fallback) in _shortcutItems)
            item.InputGesture = KeyStrokeAdapter.ResolveMenuGesture(_keyMap, command, fallback);
    }

    internal static Control? TryCreateQueryIcon(string key)
    {
        if (!QueryIconGeometry.TryGetValue(key, out var data))
            return null;
        var path = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse(data),
            Classes = { "menuIcon" }
        };
        if (key == "ExecuteQuery")
            path.Classes.Add("accent");
        return path;
    }

    internal static Border CreateFramedQueryIcon(string key) => new()
    {
        Classes = { "menuIconFrame" },
        Child = TryCreateQueryIcon(key)
    };

    /// <summary>Destination of the active query editor, or null without one.</summary>
    internal Func<ResultDestination?> ActiveDestination { get; set; } = () => null;

    /// <summary>Toggle state of the active query editor for a command name; false without one.</summary>
    internal Func<string, bool> ActiveToggleState { get; set; } = _ => false;

    /// <summary>Synchronizes Query menu toggle and Results To states with the active editor.</summary>
    internal void SyncQueryState()
    {
        foreach (var item in _toggleItems)
        {
            var on = item.Name is { } name && ActiveToggleState(name);
            item.IsChecked = on;
            if (item.Icon is Border toggleFrame)
                toggleFrame.Classes.Set("selected", on);
        }
        var current = ActiveDestination();
        foreach (var item in _resultsTo.Items.OfType<MenuItem>())
        {
            var selected = item.Tag is ResultDestination destination && destination == current;
            item.IsChecked = selected;
            if (item.Icon is Border frame)
                frame.Classes.Set("selected", selected);
        }
    }

    /// <summary>Whether the active document's line endings, indentation or encoding match a
    /// <see cref="FileFormatCommands"/> item; false without a text document.</summary>
    internal Func<string, bool> ActiveFormatState { get; set; } = _ => false;

    /// <summary>Marks the active document's choice in Edit ▸ Advanced ▸ Set End of Line Sequence,
    /// Set Indentation and Set Encoding (SH-002 §6).</summary>
    internal void SyncFormatState()
    {
        foreach (var item in _formatItems)
            item.IsChecked = item.Name is { } name && ActiveFormatState(name);
    }

    /// <summary>True when the active Table Designer row is part of the key (DLG-008 §6 item 1).</summary>
    internal Func<bool> ActivePrimaryKeyRemoves { get; set; } = () => false;

    /// <summary>Reads <c>Remove Primary Key</c> instead of <c>Set Primary Key</c> when the current row is
    /// part of the key (DLG-008 §6 item 1, M-TABLEDESIGNER).</summary>
    internal void SyncDesignerState()
    {
        var removes = ActivePrimaryKeyRemoves();
        if (removes == _primaryKeyRemoves)
            return;
        _primaryKeyRemoves = removes;
        _primaryKey.Bind(MenuItem.HeaderProperty, LocExtension.Bind(_language, removes ? "RemovePrimaryKey" : "PrimaryKey"));
    }

    internal void UpdateContext(string? documentName, bool query, bool designer, bool editorActive, bool editorFocused,
        bool gridFocused = false)
    {
        _query.IsVisible = query;
        foreach (var item in _windowPaneItems)
            item.IsVisible = query;
        _designer.IsVisible = designer;
        SyncDesignerState();
        _refresh.IsVisible = _refreshSeparator.IsVisible = !editorFocused;
        _insertFileAsText.IsVisible = editorActive;
        _saveGridResults.IsVisible = gridFocused;
        _advancedSaveOptions.IsVisible = editorActive;
        _goToLine.Header = _language[editorFocused ? "GoToLineWithEditor" : "GoToLine"];
        _save.Header = string.IsNullOrEmpty(documentName)
            ? _language["SaveDocument"] : _language.Format("SaveDocumentNamed", EscapeAccessKey(documentName));
        _saveAs.Header = string.IsNullOrEmpty(documentName)
            ? _language["SaveDocumentAs"] : _language.Format("SaveDocumentAsNamed", EscapeAccessKey(documentName));
        SyncQueryState();
        SyncWindowDocuments();
    }

    internal void SetSavedWindowLayouts(IEnumerable<NamedWindowLayout> layouts)
    {
        _applyWindowLayout.Items.Clear();
        foreach (var layout in layouts)
        {
            _applyWindowLayout.Items.Add(new MenuItem
            {
                Header = EscapeAccessKey(layout.Name),
                Command = _commands["ApplySavedWindowLayout"],
                CommandParameter = layout.Name
            });
        }
        if (_applyWindowLayout.Items.Count == 0)
            _applyWindowLayout.Items.Add(_noSavedLayouts);
    }

    /// <summary>Open documents listed above Window ▸ Windows... (SH-002 §6).</summary>
    internal Func<IReadOnlyList<WindowMenuDocumentEntry>> OpenWindowDocuments { get; set; } = () => [];

    /// <summary>True when the active document is currently pinned (SH-002 §6, SH-006 §6).</summary>
    internal Func<bool> IsActiveDocumentPinned { get; set; } = () => false;

    /// <summary>Synchronizes the Window menu document entries and Pin Tab label with currently open documents.</summary>
    internal void SyncWindowDocuments()
    {
        _pinTab.Bind(MenuItem.HeaderProperty,
            LocExtension.Bind(_language, IsActiveDocumentPinned() ? "UnpinTab" : "PinTab"));

        foreach (var existing in _windowDocumentItems)
            _windowMenu.Items.Remove(existing);
        _windowDocumentItems.Clear();

        var insertIndex = _windowMenu.Items.IndexOf(_windowsItem);
        if (insertIndex < 0)
            insertIndex = _windowMenu.Items.Count;

        var entries = WindowDocumentList.SelectMenuItems(OpenWindowDocuments(), _maxWindowMenuItems);
        for (var i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            var oneBased = i + 1;
            var item = new MenuItem
            {
                Name = $"WindowDocument_{oneBased}",
                Header = WindowDocumentList.FormatMenuHeader(oneBased, entry.Title),
                ToggleType = MenuItemToggleType.Radio,
                GroupName = "WindowDocuments",
                IsChecked = entry.IsActive,
                Command = _commands["ActivateWindowDocument"],
                CommandParameter = entry.Document
            };
            if (!string.IsNullOrEmpty(entry.Tooltip))
                ToolTip.SetTip(item, entry.Tooltip);

            _windowMenu.Items.Insert(insertIndex++, item);
            _windowDocumentItems.Add(item);
        }
    }

    /// <summary>Active Editor appearance option for Tools ▸ Editor Appearance radio marks.</summary>
    internal Func<EditorAppearanceOption> ActiveEditorAppearance { get; set; } =
        () => SettingsStore.EditorAppearance.DefaultValue;

    /// <summary>Maximum items shown in File ▸ Recent Files (DLG-010 Environment ▸ General).</summary>
    internal int MaxRecentFiles
    {
        get => _maxRecentFiles;
        set
        {
            var clamped = Math.Clamp(value, 1, RecentFileHistory.Capacity);
            if (_maxRecentFiles == clamped)
                return;
            _maxRecentFiles = clamped;
            SetRecentFiles(_recentPaths);
        }
    }

    /// <summary>Maximum items shown in Window menu (DLG-010 Environment ▸ General).</summary>
    internal int MaxWindowMenuItems
    {
        get => _maxWindowMenuItems;
        set
        {
            var clamped = WindowDocumentList.ClampMenuItemCount(value);
            if (_maxWindowMenuItems == clamped)
                return;
            _maxWindowMenuItems = clamped;
            SyncWindowDocuments();
        }
    }

    /// <summary>Whether top-level menu bar headers use title case or all-caps (DLG-010 Visual Experience).</summary>
    internal bool UseTitleCaseMenuBar
    {
        get => _useTitleCaseMenuBar;
        set
        {
            if (_useTitleCaseMenuBar == value)
                return;
            _useTitleCaseMenuBar = value;
            ApplyMenuBarCasing();
        }
    }

    internal void SyncEditorAppearance()
    {
        var current = ActiveEditorAppearance();
        foreach (var item in _editorAppearanceMenu.Items.OfType<MenuItem>())
            item.IsChecked = item.Tag is EditorAppearanceOption option && option == current;
    }

    private void ApplyMenuBarCasing()
    {
        foreach (var (item, key) in _topLevelMenus)
        {
            if (_useTitleCaseMenuBar)
                item.Bind(MenuItem.HeaderProperty, LocExtension.Bind(_language, key));
            else
                item.Header = _language[key].ToUpper(System.Globalization.CultureInfo.CurrentUICulture);
        }
    }

    internal void SetRecentFiles(IEnumerable<string> paths)
    {
        _recentPaths = paths as IReadOnlyList<string> ?? paths.ToArray();
        _recent.Items.Clear();
        foreach (var path in _recentPaths.Take(_maxRecentFiles))
        {
            _recent.Items.Add(new MenuItem
            {
                Header = EscapeAccessKey(path),
                Command = _commands["OpenRecentFile"],
                CommandParameter = path
            });
        }

        _recent.IsVisible = _recentSeparator.IsVisible = _recent.Items.Count != 0;
    }

    private static string EscapeAccessKey(string text) => text.Replace("_", "__", StringComparison.Ordinal);
}
