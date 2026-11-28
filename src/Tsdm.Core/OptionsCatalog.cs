using System.Globalization;

namespace Tsdm.Core;

/// <summary>Filter drop-down modes in the unified Options tab (DLG-010 §4).</summary>
public enum OptionsFilterMode
{
    AllSettings,
    Modified
}

/// <summary>Editor control kind for an Options setting row.</summary>
public enum OptionsEditorKind
{
    Boolean,
    Integer,
    Choice,
    Text,
    Directory
}

/// <summary>An option in a choice (drop-down) setting. When <see cref="LabelKey"/> is null,
/// <see cref="Value"/> is displayed directly.</summary>
public sealed record OptionsChoiceOption(string Value, string? LabelKey)
{
    public string DisplayValue { get; init; } = Value;
}

/// <summary>Describes a single setting displayed in the unified Options tab (DLG-010).</summary>
public sealed class OptionsSettingDescriptor
{
    private readonly Func<SettingsStore, object?> _read;
    private readonly Func<SettingsStore, object?, string?> _write;
    private readonly Func<SettingsStore, bool> _isModified;
    private readonly Action<SettingsStore> _reset;
    private readonly Func<SettingsStore, bool>? _isEnabled;

    private OptionsSettingDescriptor(
        string key,
        string labelKey,
        string? descriptionKey,
        OptionsEditorKind kind,
        IReadOnlyList<OptionsChoiceOption> choices,
        int? minValue,
        int? maxValue,
        bool isIndented,
        Func<SettingsStore, object?> read,
        Func<SettingsStore, object?, string?> write,
        Func<SettingsStore, bool> isModified,
        Action<SettingsStore> reset,
        Func<SettingsStore, bool>? isEnabled)
    {
        Key = key;
        LabelKey = labelKey;
        DescriptionKey = descriptionKey;
        Kind = kind;
        Choices = choices;
        MinValue = minValue;
        MaxValue = maxValue;
        IsIndented = isIndented;
        _read = read;
        _write = write;
        _isModified = isModified;
        _reset = reset;
        _isEnabled = isEnabled;
    }

    public string Key { get; }
    public string LabelKey { get; }
    public string? DescriptionKey { get; }
    public OptionsEditorKind Kind { get; }
    public IReadOnlyList<OptionsChoiceOption> Choices { get; }
    public int? MinValue { get; }
    public int? MaxValue { get; }
    public bool IsIndented { get; }

    public object? ReadValue(SettingsStore settings) => _read(settings);

    /// <summary>Validates and writes <paramref name="value"/> to <paramref name="settings"/>.
    /// Returns a localization key for a validation error, or null on success.</summary>
    public string? WriteValue(SettingsStore settings, object? value) => _write(settings, value);

    public bool IsModified(SettingsStore settings) => _isModified(settings);

    public bool IsEnabled(SettingsStore settings) => _isEnabled?.Invoke(settings) ?? true;

    public void ResetToDefault(SettingsStore settings) => _reset(settings);

    public static OptionsSettingDescriptor Boolean(
        Setting<bool> setting,
        string labelKey,
        string? descriptionKey = null,
        bool isIndented = false,
        Func<SettingsStore, bool>? isEnabled = null) =>
        new(
            setting.Key,
            labelKey,
            descriptionKey,
            OptionsEditorKind.Boolean,
            [],
            null,
            null,
            isIndented,
            store => store.Get(setting),
            (store, value) =>
            {
                if (value is not bool flag)
                    return "OptionsInvalidBoolean";
                store.Set(setting, flag);
                return null;
            },
            store => store.Get(setting) != setting.DefaultValue,
            store => store.Set(setting, setting.DefaultValue),
            isEnabled);

    internal static OptionsSettingDescriptor BooleanGroup(string key, string labelKey, IReadOnlyList<Setting<bool>> settings) =>
        new(
            key,
            labelKey,
            null,
            OptionsEditorKind.Boolean,
            [],
            null,
            null,
            false,
            store =>
            {
                var count = settings.Count(store.Get);
                return count == settings.Count ? true : count == 0 ? false : null;
            },
            (store, value) =>
            {
                if (value is not bool flag)
                    return "OptionsInvalidBoolean";
                store.SetBooleans(settings, flag);
                return null;
            },
            store => settings.Any(setting => store.Get(setting) != setting.DefaultValue),
            store => store.SetBooleans(settings, value: null),
            null);

    public static OptionsSettingDescriptor Integer(
        Setting<int> setting,
        string labelKey,
        int minValue,
        int maxValue,
        string? descriptionKey = null,
        bool isIndented = false,
        Func<SettingsStore, bool>? isEnabled = null) =>
        new(
            setting.Key,
            labelKey,
            descriptionKey,
            OptionsEditorKind.Integer,
            [],
            minValue,
            maxValue,
            isIndented,
            store => store.Get(setting),
            (store, value) =>
            {
                int parsed;
                if (value is int number)
                    parsed = number;
                else if (value is string text && int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var fromText))
                    parsed = fromText;
                else
                    return "OptionsInvalidInteger";

                if (parsed < minValue || parsed > maxValue)
                    return "OptionsIntegerOutOfRange";

                store.Set(setting, parsed);
                return null;
            },
            store => store.Get(setting) != setting.DefaultValue,
            store => store.Set(setting, setting.DefaultValue),
            isEnabled);

    public static OptionsSettingDescriptor Choice<TEnum>(
        Setting<TEnum> setting,
        string labelKey,
        IReadOnlyList<OptionsChoiceOption> choices,
        string? descriptionKey = null,
        bool isIndented = false,
        Func<SettingsStore, bool>? isEnabled = null) where TEnum : struct, Enum =>
        new(
            setting.Key,
            labelKey,
            descriptionKey,
            OptionsEditorKind.Choice,
            choices,
            null,
            null,
            isIndented,
            store => store.Get(setting).ToString(),
            (store, value) =>
            {
                if (value is not string text || !Enum.TryParse<TEnum>(text, ignoreCase: true, out var parsed) || !Enum.IsDefined(parsed))
                    return "OptionsInvalidChoice";
                store.Set(setting, parsed);
                return null;
            },
            store => !EqualityComparer<TEnum>.Default.Equals(store.Get(setting), setting.DefaultValue),
            store => store.Set(setting, setting.DefaultValue),
            isEnabled);

    public static OptionsSettingDescriptor StringChoice(
        Setting<string> setting,
        string labelKey,
        IReadOnlyList<OptionsChoiceOption> choices,
        string? descriptionKey = null,
        bool isIndented = false,
        Func<SettingsStore, bool>? isEnabled = null) =>
        new(
            setting.Key,
            labelKey,
            descriptionKey,
            OptionsEditorKind.Choice,
            choices,
            null,
            null,
            isIndented,
            store => store.Get(setting),
            (store, value) =>
            {
                if (value is not string text || !choices.Any(c => string.Equals(c.Value, text, StringComparison.OrdinalIgnoreCase)))
                    return "OptionsInvalidChoice";
                var canonical = choices.First(c => string.Equals(c.Value, text, StringComparison.OrdinalIgnoreCase)).Value;
                store.Set(setting, canonical);
                return null;
            },
            store => !string.Equals(store.Get(setting), setting.DefaultValue, StringComparison.OrdinalIgnoreCase),
            store => store.Set(setting, setting.DefaultValue),
            isEnabled);

    public static OptionsSettingDescriptor Text(
        Setting<string> setting,
        string labelKey,
        string? descriptionKey = null,
        bool isIndented = false,
        Func<SettingsStore, bool>? isEnabled = null,
        Func<string, string?>? validate = null,
        bool browseForDirectory = false) =>
        new(
            setting.Key,
            labelKey,
            descriptionKey,
            browseForDirectory ? OptionsEditorKind.Directory : OptionsEditorKind.Text,
            [],
            null,
            null,
            isIndented,
            store => store.Get(setting) ?? setting.DefaultValue,
            (store, value) =>
            {
                if (value is not string text)
                    return "OptionsInvalidText";
                if (validate?.Invoke(text) is { } error)
                    return error;
                store.Set(setting, text);
                return null;
            },
            store => !string.Equals(store.Get(setting) ?? setting.DefaultValue, setting.DefaultValue, StringComparison.Ordinal),
            store => store.Set(setting, setting.DefaultValue),
            isEnabled);
}

/// <summary>A category node in the Options tree (DLG-010 §4).</summary>
public sealed class OptionsCategory(
    string id,
    string titleKey,
    IReadOnlyList<OptionsCategory>? children = null,
    IReadOnlyList<OptionsSettingDescriptor>? settings = null,
    Func<SettingsStore, bool>? hasCustomModifications = null,
    IReadOnlyList<string>? searchTermKeys = null)
{
    public string Id { get; } = id;
    public string TitleKey { get; } = titleKey;
    public IReadOnlyList<OptionsCategory> Children { get; } = children ?? [];
    public IReadOnlyList<OptionsSettingDescriptor> Settings { get; } = settings ?? [];
    public Func<SettingsStore, bool>? HasCustomModifications { get; } = hasCustomModifications;
    public IReadOnlyList<string> SearchTermKeys { get; } = searchTermKeys ?? [];
}

/// <summary>A filtered view of an <see cref="OptionsCategory"/> tree produced by search or filter mode.</summary>
public sealed record OptionsFilteredCategory(
    OptionsCategory Category,
    IReadOnlyList<OptionsFilteredCategory> Children,
    IReadOnlyList<OptionsSettingDescriptor> Settings);

/// <summary>A section rendered on the right-hand scrolling Options page.</summary>
public sealed record OptionsPageSection(
    OptionsCategory Category,
    string Breadcrumb,
    IReadOnlyList<OptionsSettingDescriptor> Settings);

/// <summary>Builds and searches the unified Options category tree (DLG-010 §4, §7).</summary>
public static partial class OptionsCatalog
{
    public const string AllSettingsId = "all";
    public const string EnvironmentId = "environment";
    public const string EnvironmentGeneralId = "environment.general";
    public const string EnvironmentStartupId = "environment.general.startup";
    public const string EnvironmentVisualExperienceId = "environment.visualExperience";
    public const string EnvironmentFontsAndColorsId = "environment.fontsAndColors";
    public const string EnvironmentKeyboardId = "environment.keyboard";
    public const string EnvironmentTabsId = "environment.tabs";
    public const string EnvironmentWindowsId = "environment.windows";
    public const string ObjectExplorerId = "objectExplorer";
    public const string ObjectExplorerGeneralId = "objectExplorer.general";
    public const string ObjectExplorerCommandsId = "objectExplorer.commands";
    public const string ObjectExplorerCommandsDragDropId = "objectExplorer.commands.dragDrop";
    public const string ObjectExplorerCommandsRenameId = "objectExplorer.commands.renameOptions";
    public const string ObjectExplorerCommandsTableAndViewId = "objectExplorer.commands.tableAndViewOptions";
    public const string ObjectExplorerCommandsTaskDialogsId = "objectExplorer.commands.taskDialogs";
    public const string ObjectExplorerScriptingId = "objectExplorer.scripting";
    public const string ObjectExplorerScriptingGeneralId = "objectExplorer.scripting.general";
    public const string ObjectExplorerScriptingObjectId = "objectExplorer.scripting.object";
    public const string ObjectExplorerScriptingTableAndViewId = "objectExplorer.scripting.tableAndView";
    public const string ObjectExplorerScriptingVersionId = "objectExplorer.scripting.version";
    public const string DesignersId = "designers";
    public const string DesignersTableOptionsId = "designers.tableOptions";
    public const string ConnectionDialogId = "connectionDialog";
    public const string OutputWindowId = "outputWindow";

    private static readonly OptionsChoiceOption[] OutputLogLevelChoices =
    [
        new(nameof(OutputLogLevelOption.None), "OptionsOutputLevelNone"),
        new(nameof(OutputLogLevelOption.Critical), "OptionsOutputLevelCritical"),
        new(nameof(OutputLogLevelOption.Error), "OptionsOutputLevelError"),
        new(nameof(OutputLogLevelOption.Warning), "OptionsOutputLevelWarning"),
        new(nameof(OutputLogLevelOption.Information), "OptionsOutputLevelInformation"),
        new(nameof(OutputLogLevelOption.Verbose), "OptionsOutputLevelVerbose")
    ];

    private static readonly string[] DefaultThemeNames = ["Light", "Dark"];

    public static OptionsCategory BuildDefault(IReadOnlyList<string>? availableThemes = null)
    {
        var themeNames = availableThemes is { Count: > 0 } ? availableThemes : DefaultThemeNames;
        var namedThemeChoices = themeNames
            .Select(name => new OptionsChoiceOption(name, name is "Light" or "Dark" ? "Theme" + name : null))
            .ToArray();
        var colorThemeChoices = new[] { new OptionsChoiceOption(string.Empty, "SystemTheme") }
            .Concat(namedThemeChoices)
            .ToArray();

        return new(
            AllSettingsId,
            "OptionsAllSettings",
            [
                new OptionsCategory(
                    EnvironmentId,
                    "OptionsGroupEnvironment",
                    [
                        new OptionsCategory(
                            EnvironmentGeneralId,
                            "OptionsPageGeneral",
                            [
                                new OptionsCategory(
                                    EnvironmentStartupId,
                                    "OptionsPageStartup",
                                    settings:
                                    [
                                        OptionsSettingDescriptor.Choice(
                                            SettingsStore.Startup,
                                            "OptionsSettingStartup",
                                            [
                                                new OptionsChoiceOption(nameof(StartupOption.OpenObjectExplorer), "OptionsStartupOpenObjectExplorer"),
                                                new OptionsChoiceOption(nameof(StartupOption.OpenNewQueryWindow), "OptionsStartupOpenNewQueryWindow"),
                                                new OptionsChoiceOption(nameof(StartupOption.OpenObjectExplorerAndQueryWindow), "OptionsStartupOpenObjectExplorerAndQueryWindow"),
                                                new OptionsChoiceOption(nameof(StartupOption.OpenObjectExplorerAndActivityMonitor), "OptionsStartupOpenObjectExplorerAndActivityMonitor"),
                                                new OptionsChoiceOption(nameof(StartupOption.EmptyEnvironment), "OptionsStartupEmptyEnvironment")
                                            ],
                                            "OptionsSettingStartupDescription")
                                    ])
                            ],
                            [
                                OptionsSettingDescriptor.Integer(
                                    SettingsStore.WindowMenuItemsCount,
                                    "OptionsSettingWindowMenuItems",
                                    1,
                                    24),
                                OptionsSettingDescriptor.Integer(
                                    SettingsStore.RecentFilesCount,
                                    "OptionsSettingRecentFilesCount",
                                    1,
                                    24),
                                OptionsSettingDescriptor.Boolean(
                                    SettingsStore.ShowStatusBar,
                                    "OptionsSettingShowStatusBar",
                                    "OptionsSettingShowStatusBarDescription"),
                                OptionsSettingDescriptor.Boolean(
                                    SettingsStore.CloseAffectsActiveToolOnly,
                                    "OptionsSettingCloseActiveOnly",
                                    "OptionsSettingCloseActiveOnlyDescription"),
                                OptionsSettingDescriptor.Boolean(
                                    SettingsStore.AutoHideAffectsActiveToolOnly,
                                    "OptionsSettingAutoHideActiveOnly",
                                    "OptionsSettingAutoHideActiveOnlyDescription")
                            ]),
                        new OptionsCategory(
                            EnvironmentVisualExperienceId,
                            "OptionsPageVisualExperience",
                            settings:
                            [
                                OptionsSettingDescriptor.StringChoice(
                                    SettingsStore.Theme,
                                    "OptionsSettingColorTheme",
                                    colorThemeChoices),
                                OptionsSettingDescriptor.StringChoice(
                                    SettingsStore.SystemLightTheme,
                                    "OptionsSettingSystemLightTheme",
                                    namedThemeChoices),
                                OptionsSettingDescriptor.StringChoice(
                                    SettingsStore.SystemDarkTheme,
                                    "OptionsSettingSystemDarkTheme",
                                    namedThemeChoices),
                                OptionsSettingDescriptor.Choice(
                                    SettingsStore.EditorAppearance,
                                    "OptionsSettingEditorAppearance",
                                    [
                                        new OptionsChoiceOption(nameof(EditorAppearanceOption.MatchTheme), "MatchTheme"),
                                        new OptionsChoiceOption(nameof(EditorAppearanceOption.Light), "EditorLight"),
                                        new OptionsChoiceOption(nameof(EditorAppearanceOption.Dark), "EditorDark"),
                                        new OptionsChoiceOption(nameof(EditorAppearanceOption.LightHighContrast), "EditorLightContrast"),
                                        new OptionsChoiceOption(nameof(EditorAppearanceOption.DarkHighContrast), "EditorDarkContrast")
                                    ]),
                                OptionsSettingDescriptor.Boolean(
                                    SettingsStore.UseHighContrast,
                                    "OptionsSettingUseHighContrast",
                                    "OptionsSettingUseHighContrastDescription"),
                                OptionsSettingDescriptor.Boolean(
                                    SettingsStore.TitleCaseMenuBar,
                                    "OptionsSettingTitleCaseMenuBar")
                            ]),
                        new OptionsCategory("environment.autoRecover", "OptionsPageAutoRecover"),
                        new OptionsCategory("environment.documents", "OptionsPageDocuments"),
                        new OptionsCategory(
                            EnvironmentFontsAndColorsId,
                            "OptionsPageFontsAndColors",
                            hasCustomModifications: FontsAndColorsCatalog.HasAnyModification),
                        new OptionsCategory(
                            EnvironmentKeyboardId,
                            "OptionsPageKeyboard",
                            hasCustomModifications: KeyboardOptions.HasAnyModification,
                            searchTermKeys:
                            [
                                "KeyboardQueryShortcutsHeading",
                                "KeyboardExecuteWithoutAdditionalOptions",
                                "KeyboardSchemeLabel"
                            ]),
                        new OptionsCategory(
                            EnvironmentTabsId,
                            "OptionsPageTabs",
                            [
                                new OptionsCategory(
                                    "environment.tabs.documentTabs",
                                    "OptionsPageDocumentTabs",
                                    settings:
                                    [
                                        OptionsSettingDescriptor.Choice(
                                            SettingsStore.DocumentTabLayout,
                                            "OptionsSettingTabLayout",
                                            [
                                                new OptionsChoiceOption(nameof(DocumentTabLayoutOption.Top), "OptionsTabLayoutTop"),
                                                new OptionsChoiceOption(nameof(DocumentTabLayoutOption.Left), "OptionsTabLayoutLeft"),
                                                new OptionsChoiceOption(nameof(DocumentTabLayoutOption.Right), "OptionsTabLayoutRight")
                                            ]),
                                        OptionsSettingDescriptor.Choice(
                                            SettingsStore.DocumentTabSorting,
                                            "OptionsSettingTabSorting",
                                            [
                                                new OptionsChoiceOption(nameof(DocumentTabSortingOption.Alphabetical), "OptionsTabSortingAlphabetical"),
                                                new OptionsChoiceOption(nameof(DocumentTabSortingOption.None), "OptionsTabSortingNone")
                                            ],
                                            isIndented: true,
                                            isEnabled: store => store.Get(SettingsStore.DocumentTabLayout) != DocumentTabLayoutOption.Top),
                                        OptionsSettingDescriptor.Boolean(
                                            SettingsStore.InsertNewTabsToRight,
                                            "OptionsSettingInsertNewTabsToRight",
                                            "OptionsSettingInsertNewTabsToRightDescription",
                                            isIndented: true),
                                        OptionsSettingDescriptor.Boolean(
                                            SettingsStore.ShowTabsInMultipleRows,
                                            "OptionsSettingShowTabsInMultipleRows",
                                            isIndented: true),
                                        OptionsSettingDescriptor.Boolean(
                                            SettingsStore.ToggleMultipleRowsWithMouseWheel,
                                            "OptionsSettingToggleMultipleRowsWithWheel",
                                            isIndented: true),
                                        OptionsSettingDescriptor.Boolean(
                                            SettingsStore.ItalicInvisibleTabs,
                                            "OptionsSettingItalicInvisibleTabs",
                                            isIndented: true),
                                        OptionsSettingDescriptor.Boolean(
                                            SettingsStore.PinnedTabsSeparateRow,
                                            "OptionsSettingPinnedTabsSeparateRow",
                                            isIndented: true),
                                        OptionsSettingDescriptor.Boolean(
                                            SettingsStore.BoldSelectedTab,
                                            "OptionsSettingBoldSelectedTab"),
                                        OptionsSettingDescriptor.Integer(
                                            SettingsStore.MinimumTabWidth,
                                            "OptionsSettingMinimumTabWidth",
                                            20,
                                            500),
                                        OptionsSettingDescriptor.Integer(
                                            SettingsStore.MaximumTabWidth,
                                            "OptionsSettingMaximumTabWidth",
                                            40,
                                            600),
                                        OptionsSettingDescriptor.Boolean(
                                            SettingsStore.ShowCloseButtonOnTabs,
                                            "OptionsSettingShowCloseButtonOnTabs"),
                                        OptionsSettingDescriptor.Boolean(
                                            SettingsStore.ShowCloseButtonInWell,
                                            "OptionsSettingShowCloseButtonInWell"),
                                        OptionsSettingDescriptor.Choice(
                                            SettingsStore.DirtyIndicator,
                                            "OptionsSettingDirtyIndicator",
                                            [
                                                new OptionsChoiceOption(nameof(DocumentDirtyIndicatorOption.Default), "OptionsDirtyIndicatorDefault"),
                                                new OptionsChoiceOption(nameof(DocumentDirtyIndicatorOption.Dot), "OptionsDirtyIndicatorDot"),
                                                new OptionsChoiceOption(nameof(DocumentDirtyIndicatorOption.None), "OptionsDirtyIndicatorNone")
                                            ]),
                                        OptionsSettingDescriptor.Choice(
                                            SettingsStore.TabColorizationMethod,
                                            "OptionsSettingTabColorization",
                                            [
                                                new OptionsChoiceOption(nameof(DocumentTabColorizationOption.None), "OptionsTabColorizationNone"),
                                                new OptionsChoiceOption(nameof(DocumentTabColorizationOption.ByConnection), "OptionsTabColorizationByConnection"),
                                                new OptionsChoiceOption(nameof(DocumentTabColorizationOption.ByDatabase), "OptionsTabColorizationByDatabase")
                                            ])
                                    ]),
                                new OptionsCategory(
                                    "environment.tabs.pinnedTabs",
                                    "OptionsPagePinnedTabs",
                                    settings:
                                    [
                                        OptionsSettingDescriptor.Boolean(
                                            SettingsStore.ShowPinButtonOnUnpinnedTabs,
                                            "OptionsSettingShowPinButtonOnUnpinned"),
                                        OptionsSettingDescriptor.Boolean(
                                            SettingsStore.MaintainPinStatus,
                                            "OptionsSettingMaintainPinStatus")
                                    ]),
                                new OptionsCategory(
                                    "environment.tabs.toolWindowTabs",
                                    "OptionsPageToolWindowTabs",
                                    settings:
                                    [
                                        OptionsSettingDescriptor.Integer(
                                            SettingsStore.ToolWindowMinTabWidth,
                                            "OptionsSettingMinimumTabWidth",
                                            20,
                                            500),
                                        OptionsSettingDescriptor.Integer(
                                            SettingsStore.ToolWindowMaxTabWidth,
                                            "OptionsSettingMaximumTabWidth",
                                            40,
                                            600)
                                    ])
                            ]),
                        new OptionsCategory(
                            EnvironmentWindowsId,
                            "OptionsPageWindows",
                            settings:
                            [
                                OptionsSettingDescriptor.Choice(
                                    SettingsStore.FloatingWindowOwner,
                                    "OptionsSettingFloatingWindowOwner",
                                    [
                                        new OptionsChoiceOption(nameof(FloatingWindowOwnerOption.ToolWindows), "OptionsFloatingOwnerToolWindows"),
                                        new OptionsChoiceOption(nameof(FloatingWindowOwnerOption.All), "OptionsFloatingOwnerAll"),
                                        new OptionsChoiceOption(nameof(FloatingWindowOwnerOption.None), "OptionsFloatingOwnerNone")
                                    ],
                                    "OptionsSettingFloatingWindowOwnerDescription"),
                                OptionsSettingDescriptor.Boolean(
                                    SettingsStore.KeepAutoHideFlyoutOpen,
                                    "OptionsSettingKeepAutoHideFlyoutOpen"),
                                OptionsSettingDescriptor.Boolean(
                                    SettingsStore.ShowAutoHiddenOnMouseOver,
                                    "OptionsSettingShowAutoHiddenOnMouseOver"),
                                OptionsSettingDescriptor.Boolean(
                                    SettingsStore.SkipLayoutConfirmation,
                                    "OptionsSettingSkipLayoutConfirmation")
                            ])
                    ]),
                new OptionsCategory(
                    "textEditor",
                    "OptionsGroupTextEditor",
                    [
                        new OptionsCategory(
                            "textEditor.general",
                            "OptionsPageGeneral",
                            settings:
                            [
                                OptionsSettingDescriptor.Boolean(
                                    SettingsStore.EditorShowWhitespace,
                                    "OptionsSettingShowWhitespace",
                                    "OptionsSettingShowWhitespaceDescription")
                            ]),
                        new OptionsCategory(
                            "textEditor.transactSql",
                            "OptionsPageTransactSql",
                            [
                                new OptionsCategory(
                                    "textEditor.transactSql.general",
                                    "OptionsPageGeneral",
                                    settings:
                                    [
                                        OptionsSettingDescriptor.Boolean(
                                            SettingsStore.EditorLineNumbers,
                                            "OptionsSettingLineNumbers",
                                            "OptionsSettingLineNumbersDescription"),
                                        OptionsSettingDescriptor.Boolean(
                                            SettingsStore.EditorWordWrap,
                                            "OptionsSettingWordWrap",
                                            "OptionsSettingWordWrapDescription")
                                    ]),
                                new OptionsCategory("textEditor.transactSql.scrollBars", "OptionsPageScrollBars"),
                                new OptionsCategory("textEditor.transactSql.tabs", "OptionsPageTabs"),
                                new OptionsCategory(
                                    "textEditor.transactSql.intelliSense",
                                    "OptionsPageIntelliSense",
                                    settings:
                                    [
                                        OptionsSettingDescriptor.Boolean(
                                            SettingsStore.IntelliSenseEnabled,
                                            "OptionsSettingEnableIntelliSense",
                                            "OptionsSettingEnableIntelliSenseDescription"),
                                        OptionsSettingDescriptor.Choice(
                                            SettingsStore.IntelliSenseMaxScriptSize,
                                            "OptionsSettingIntelliSenseMaxScriptSize",
                                            [
                                                new(nameof(IntelliSenseMaximumScriptSize.Size100KB), "OptionsIntelliSenseSize100KB"),
                                                new(nameof(IntelliSenseMaximumScriptSize.Size500KB), "OptionsIntelliSenseSize500KB"),
                                                new(nameof(IntelliSenseMaximumScriptSize.Size1MB), "OptionsIntelliSenseSize1MB"),
                                                new(nameof(IntelliSenseMaximumScriptSize.Size2MB), "OptionsIntelliSenseSize2MB"),
                                                new(nameof(IntelliSenseMaximumScriptSize.Size5MB), "OptionsIntelliSenseSize5MB"),
                                                new(nameof(IntelliSenseMaximumScriptSize.Unlimited), "OptionsIntelliSenseSizeUnlimited")
                                            ],
                                            "OptionsSettingIntelliSenseMaxScriptSizeDescription",
                                            isIndented: true,
                                            isEnabled: store => store.Get(SettingsStore.IntelliSenseEnabled))
                                    ])
                            ]),
                        new OptionsCategory("textEditor.editorTabAndStatusBar", "OptionsPageEditorTabAndStatusBar"),
                        new OptionsCategory("textEditor.fileDefaults", "OptionsPageFileDefaults")
                    ]),
                BuildQueryExecutionCategory(),
                BuildQueryResultsCategory(),
                new OptionsCategory(
                    ObjectExplorerId,
                    "OptionsGroupObjectExplorer",
                    [
                        new OptionsCategory(
                            ObjectExplorerGeneralId,
                            "OptionsPageGeneral",
                            settings:
                            [
                                OptionsSettingDescriptor.Boolean(
                                    SettingsStore.ObjectExplorerGroupBySchema,
                                    "OptionsSettingOeGroupBySchema",
                                    "OptionsSettingOeGroupBySchemaDescription"),
                                OptionsSettingDescriptor.Boolean(
                                    SettingsStore.ObjectExplorerHideSystemObjects,
                                    "OptionsSettingOeHideSystemObjects",
                                    "OptionsSettingOeHideSystemObjectsDescription")
                            ]),
                        new OptionsCategory(
                            ObjectExplorerCommandsId,
                            "OptionsPageCommands",
                            [
                                new OptionsCategory(
                                    ObjectExplorerCommandsDragDropId,
                                    "OptionsPageOeDragDrop",
                                    settings:
                                    [
                                        OptionsSettingDescriptor.Boolean(
                                            SettingsStore.ObjectExplorerDragPrependSchema,
                                            "OptionsSettingOeDragPrependSchema",
                                            "OptionsSettingOeDragPrependSchemaDescription"),
                                        OptionsSettingDescriptor.Boolean(
                                            SettingsStore.ObjectExplorerDragSurroundBrackets,
                                            "OptionsSettingOeDragSurroundBrackets",
                                            "OptionsSettingOeDragSurroundBracketsDescription")
                                    ]),
                                new OptionsCategory(
                                    ObjectExplorerCommandsRenameId,
                                    "OptionsPageOeRenameOptions",
                                    settings:
                                    [
                                        OptionsSettingDescriptor.Boolean(
                                            SettingsStore.ObjectExplorerPromptRenameSchemaObjects,
                                            "OptionsSettingOePromptRenameSchemaObjects",
                                            "OptionsSettingOePromptRenameSchemaObjectsDescription")
                                    ]),
                                new OptionsCategory(
                                    ObjectExplorerCommandsTableAndViewId,
                                    "OptionsPageOeTableAndViewOptions",
                                    settings:
                                    [
                                        OptionsSettingDescriptor.Integer(
                                            SettingsStore.ObjectExplorerEditTopRows,
                                            "OptionsSettingOeEditTopRows",
                                            0,
                                            ObjectExplorerCommands.MaxTopRowsLimit,
                                            "OptionsSettingOeEditTopRowsDescription"),
                                        OptionsSettingDescriptor.Integer(
                                            SettingsStore.ObjectExplorerSelectTopRows,
                                            "OptionsSettingOeSelectTopRows",
                                            0,
                                            ObjectExplorerCommands.MaxTopRowsLimit,
                                            "OptionsSettingOeSelectTopRowsDescription")
                                    ]),
                                new OptionsCategory(
                                    ObjectExplorerCommandsTaskDialogsId,
                                    "OptionsPageOeTaskDialogs",
                                    settings:
                                    [
                                        OptionsSettingDescriptor.Boolean(
                                            SettingsStore.ObjectExplorerRememberTaskDialogPosition,
                                            "OptionsSettingOeRememberTaskDialogPosition",
                                            "OptionsSettingOeRememberTaskDialogPositionDescription")
                                    ])
                            ]),
                        new OptionsCategory(
                            ObjectExplorerScriptingId,
                            "OptionsPageScripting",
                            [
                                new OptionsCategory(
                                    ObjectExplorerScriptingGeneralId,
                                    "OptionsPageOeScriptingGeneral",
                                    settings:
                                    [
                                        OptionsSettingDescriptor.Boolean(
                                            ScriptingSettings.SettingFor("delimitStatements"),
                                            "OptionsSettingScriptDelimitStatements",
                                            "OptionsSettingScriptDelimitStatementsDescription"),
                                        OptionsSettingDescriptor.Boolean(
                                            ScriptingSettings.SettingFor("includeHeaders"),
                                            "OptionsSettingScriptIncludeHeaders",
                                            "OptionsSettingScriptIncludeHeadersDescription"),
                                        OptionsSettingDescriptor.Boolean(
                                            ScriptingSettings.SettingFor("includeVarDecimal"),
                                            "OptionsSettingScriptIncludeVarDecimal",
                                            "OptionsSettingScriptIncludeVarDecimalDescription"),
                                        OptionsSettingDescriptor.Boolean(
                                            ScriptingSettings.SettingFor("includeScriptingParametersHeader"),
                                            "OptionsSettingScriptIncludeParametersHeader",
                                            "OptionsSettingScriptIncludeParametersHeaderDescription"),
                                        OptionsSettingDescriptor.Boolean(
                                            ScriptingSettings.SettingFor("scriptChangeTracking"),
                                            "OptionsSettingScriptChangeTracking",
                                            "OptionsSettingScriptChangeTrackingDescription"),
                                        OptionsSettingDescriptor.Boolean(
                                            ScriptingSettings.SettingFor("scriptFullTextCatalogs"),
                                            "OptionsSettingScriptFullTextCatalogs",
                                            "OptionsSettingScriptFullTextCatalogsDescription"),
                                        OptionsSettingDescriptor.Boolean(
                                            ScriptingSettings.SettingFor("scriptUseDatabase"),
                                            "OptionsSettingScriptUseDatabase",
                                            "OptionsSettingScriptUseDatabaseDescription")
                                    ]),
                                new OptionsCategory(
                                    ObjectExplorerScriptingObjectId,
                                    "OptionsPageOeScriptingObject",
                                    settings:
                                    [
                                        OptionsSettingDescriptor.Boolean(
                                            ScriptingSettings.SettingFor("checkObjectExistence"),
                                            "OptionsSettingScriptCheckObjectExistence",
                                            "OptionsSettingScriptCheckObjectExistenceDescription"),
                                        OptionsSettingDescriptor.Boolean(
                                            ScriptingSettings.SettingFor("scriptDependentObjects"),
                                            "OptionsSettingScriptDependentObjects",
                                            "OptionsSettingScriptDependentObjectsDescription"),
                                        OptionsSettingDescriptor.Boolean(
                                            ScriptingSettings.SettingFor("schemaQualify"),
                                            "OptionsSettingScriptSchemaQualify",
                                            "OptionsSettingScriptSchemaQualifyDescription"),
                                        OptionsSettingDescriptor.Boolean(
                                            ScriptingSettings.SettingFor("scriptDataCompression"),
                                            "OptionsSettingScriptDataCompression",
                                            "OptionsSettingScriptDataCompressionDescription"),
                                        OptionsSettingDescriptor.Boolean(
                                            ScriptingSettings.SettingFor("scriptExtendedProperties"),
                                            "OptionsSettingScriptExtendedProperties",
                                            "OptionsSettingScriptExtendedPropertiesDescription"),
                                        OptionsSettingDescriptor.Boolean(
                                            ScriptingSettings.SettingFor("scriptOwner"),
                                            "OptionsSettingScriptOwner",
                                            "OptionsSettingScriptOwnerDescription"),
                                        OptionsSettingDescriptor.Boolean(
                                            ScriptingSettings.SettingFor("scriptPermissions"),
                                            "OptionsSettingScriptPermissions",
                                            "OptionsSettingScriptPermissionsDescription"),
                                        OptionsSettingDescriptor.Boolean(
                                            ScriptingSettings.SettingFor("scriptXmlCompression"),
                                            "OptionsSettingScriptXmlCompression",
                                            "OptionsSettingScriptXmlCompressionDescription")
                                    ]),
                                new OptionsCategory(
                                    ObjectExplorerScriptingTableAndViewId,
                                    "OptionsPageOeScriptingTableAndView",
                                    settings:
                                    [
                                        OptionsSettingDescriptor.Boolean(
                                            ScriptingSettings.SettingFor("convertUserDefinedTypesToBaseTypes"),
                                            "OptionsSettingScriptConvertUdt",
                                            "OptionsSettingScriptConvertUdtDescription"),
                                        OptionsSettingDescriptor.Boolean(
                                            ScriptingSettings.SettingFor("generateAnsiPadding"),
                                            "OptionsSettingScriptGenerateAnsiPadding",
                                            "OptionsSettingScriptGenerateAnsiPaddingDescription"),
                                        OptionsSettingDescriptor.Boolean(
                                            ScriptingSettings.SettingFor("includeCollation"),
                                            "OptionsSettingScriptIncludeCollation",
                                            "OptionsSettingScriptIncludeCollationDescription"),
                                        OptionsSettingDescriptor.Boolean(
                                            ScriptingSettings.SettingFor("includeDriSystemNames"),
                                            "OptionsSettingScriptIncludeDriSystemNames",
                                            "OptionsSettingScriptIncludeDriSystemNamesDescription"),
                                        OptionsSettingDescriptor.Boolean(
                                            ScriptingSettings.SettingFor("includeIdentity"),
                                            "OptionsSettingScriptIncludeIdentity",
                                            "OptionsSettingScriptIncludeIdentityDescription"),
                                        OptionsSettingDescriptor.Boolean(
                                            ScriptingSettings.SettingFor("schemaQualifyForeignKeyReferences"),
                                            "OptionsSettingScriptSchemaQualifyFk",
                                            "OptionsSettingScriptSchemaQualifyFkDescription"),
                                        OptionsSettingDescriptor.Boolean(
                                            ScriptingSettings.SettingFor("scriptBoundDefaultsAndRules"),
                                            "OptionsSettingScriptBoundDefaultsAndRules",
                                            "OptionsSettingScriptBoundDefaultsAndRulesDescription"),
                                        OptionsSettingDescriptor.Boolean(
                                            ScriptingSettings.SettingFor("scriptCheckConstraints"),
                                            "OptionsSettingScriptCheckConstraints",
                                            "OptionsSettingScriptCheckConstraintsDescription"),
                                        OptionsSettingDescriptor.Boolean(
                                            ScriptingSettings.SettingFor("scriptDefaults"),
                                            "OptionsSettingScriptDefaults",
                                            "OptionsSettingScriptDefaultsDescription"),
                                        OptionsSettingDescriptor.Boolean(
                                            ScriptingSettings.SettingFor("scriptFileGroups"),
                                            "OptionsSettingScriptFileGroups",
                                            "OptionsSettingScriptFileGroupsDescription"),
                                        OptionsSettingDescriptor.Boolean(
                                            ScriptingSettings.SettingFor("scriptForeignKeys"),
                                            "OptionsSettingScriptForeignKeys",
                                            "OptionsSettingScriptForeignKeysDescription"),
                                        OptionsSettingDescriptor.Boolean(
                                            ScriptingSettings.SettingFor("scriptFullTextIndexes"),
                                            "OptionsSettingScriptFullTextIndexes",
                                            "OptionsSettingScriptFullTextIndexesDescription"),
                                        OptionsSettingDescriptor.Boolean(
                                            ScriptingSettings.SettingFor("scriptIndexes"),
                                            "OptionsSettingScriptIndexes",
                                            "OptionsSettingScriptIndexesDescription"),
                                        OptionsSettingDescriptor.Boolean(
                                            ScriptingSettings.SettingFor("scriptPartitionSchemes"),
                                            "OptionsSettingScriptPartitionSchemes",
                                            "OptionsSettingScriptPartitionSchemesDescription"),
                                        OptionsSettingDescriptor.Boolean(
                                            ScriptingSettings.SettingFor("scriptPrimaryKeys"),
                                            "OptionsSettingScriptPrimaryKeys",
                                            "OptionsSettingScriptPrimaryKeysDescription"),
                                        OptionsSettingDescriptor.Boolean(
                                            ScriptingSettings.SettingFor("scriptStatistics"),
                                            "OptionsSettingScriptStatistics",
                                            "OptionsSettingScriptStatisticsDescription"),
                                        OptionsSettingDescriptor.Boolean(
                                            ScriptingSettings.SettingFor("scriptTriggers"),
                                            "OptionsSettingScriptTriggers",
                                            "OptionsSettingScriptTriggersDescription"),
                                        OptionsSettingDescriptor.Boolean(
                                            ScriptingSettings.SettingFor("scriptUniqueKeys"),
                                            "OptionsSettingScriptUniqueKeys",
                                            "OptionsSettingScriptUniqueKeysDescription"),
                                        OptionsSettingDescriptor.Boolean(
                                            ScriptingSettings.SettingFor("scriptViewColumns"),
                                            "OptionsSettingScriptViewColumns",
                                            "OptionsSettingScriptViewColumnsDescription")
                                    ]),
                                new OptionsCategory(
                                    ObjectExplorerScriptingVersionId,
                                    "OptionsPageOeScriptingVersion",
                                    settings:
                                    [
                                        OptionsSettingDescriptor.Boolean(
                                            SettingsStore.ScriptingMatchSourceVersion,
                                            "OptionsSettingScriptMatchSourceVersion",
                                            "OptionsSettingScriptMatchSourceVersionDescription",
                                            isEnabled: _ => false),
                                        OptionsSettingDescriptor.StringChoice(
                                            SettingsStore.ScriptingDatabaseEngineType,
                                            "OptionsSettingScriptEngineType",
                                            [new OptionsChoiceOption("Standalone SQL Server", null)],
                                            "OptionsSettingScriptEngineTypeDescription",
                                            isIndented: true,
                                            isEnabled: _ => false),
                                        OptionsSettingDescriptor.StringChoice(
                                            SettingsStore.ScriptingDatabaseEngineEdition,
                                            "OptionsSettingScriptEngineEdition",
                                            [new OptionsChoiceOption("SQL Server Standard Edition", null)],
                                            "OptionsSettingScriptEngineEditionDescription",
                                            isIndented: true,
                                            isEnabled: _ => false),
                                        OptionsSettingDescriptor.StringChoice(
                                            SettingsStore.ScriptingServerVersion,
                                            "OptionsSettingScriptServerVersion",
                                            [new OptionsChoiceOption("SQL Server 2025", null)],
                                            "OptionsSettingScriptServerVersionDescription",
                                            isIndented: true,
                                            isEnabled: _ => false)
                                    ])
                            ])
                    ]),
                new OptionsCategory(
                    DesignersId,
                    "OptionsGroupDesigners",
                    [
                        new OptionsCategory(
                            DesignersTableOptionsId,
                            "OptionsPageTableOptions",
                            settings:
                            [
                                OptionsSettingDescriptor.Boolean(
                                    SettingsStore.DesignerOverrideConnectionTimeout,
                                    "OptionsSettingDesignerOverrideTimeout"),
                                OptionsSettingDescriptor.Integer(
                                    SettingsStore.DesignerTransactionTimeoutSeconds,
                                    "OptionsSettingDesignerTransactionTimeout",
                                    0,
                                    65535,
                                    isIndented: true,
                                    isEnabled: store => store.Get(SettingsStore.DesignerOverrideConnectionTimeout)),
                                OptionsSettingDescriptor.Boolean(
                                    SettingsStore.DesignerAutoGenerateChangeScripts,
                                    "OptionsSettingDesignerAutoGenerateChangeScripts"),
                                OptionsSettingDescriptor.Boolean(
                                    SettingsStore.DesignerWarnOnNullPrimaryKeys,
                                    "OptionsSettingDesignerWarnNullPk"),
                                OptionsSettingDescriptor.Boolean(
                                    SettingsStore.DesignerWarnAboutDifferenceDetection,
                                    "OptionsSettingDesignerWarnDifferenceDetection"),
                                OptionsSettingDescriptor.Boolean(
                                    SettingsStore.DesignerWarnAboutTablesAffected,
                                    "OptionsSettingDesignerWarnTablesAffected"),
                                OptionsSettingDescriptor.Boolean(
                                    SettingsStore.DesignerPreventSavingChangesRequiringTableRecreation,
                                    "OptionsSettingDesignerPreventTableRecreation")
                            ])
                    ]),
                new OptionsCategory(
                    ConnectionDialogId,
                    "OptionsGroupConnectionDialog",
                    settings:
                    [
                        OptionsSettingDescriptor.Choice(
                            SettingsStore.ConnectionExperience,
                            "OptionsSettingConnectionExperience",
                            [
                                new OptionsChoiceOption(nameof(ConnectionExperienceOption.Classic), "OptionsConnectionExperienceClassic"),
                                new OptionsChoiceOption(nameof(ConnectionExperienceOption.Modern), "OptionsConnectionExperienceModern")
                            ],
                            "OptionsSettingConnectionExperienceDescription"),
                        OptionsSettingDescriptor.Choice(
                            SettingsStore.ConnectionDialogLayout,
                            "OptionsSettingConnectionDialogLayout",
                            [
                                new OptionsChoiceOption(nameof(ConnectionDialogLayoutOption.Vertical), "OptionsConnectionLayoutVertical"),
                                new OptionsChoiceOption(nameof(ConnectionDialogLayoutOption.Horizontal), "OptionsConnectionLayoutHorizontal")
                            ],
                            isEnabled: store => store.Get(SettingsStore.ConnectionExperience) == ConnectionExperienceOption.Modern),
                        OptionsSettingDescriptor.Boolean(
                            SettingsStore.AutoSelectMostRecentConnection,
                            "OptionsSettingAutoSelectMostRecent")
                    ]),
                new OptionsCategory(
                    OutputWindowId,
                    "OptionsGroupOutputWindow",
                    settings:
                    [
                        OptionsSettingDescriptor.Boolean(
                            SettingsStore.OutputWindowObjectExplorer,
                            "OptionsSettingOutputObjectExplorer",
                            "OptionsSettingOutputObjectExplorerDescription"),
                        OptionsSettingDescriptor.Boolean(
                            SettingsStore.OutputWindowSqlClient,
                            "OptionsSettingOutputSqlClient",
                            "OptionsSettingOutputSqlClientDescription"),
                        OptionsSettingDescriptor.Boolean(
                            SettingsStore.OutputWindowEntraInteractive,
                            "OptionsSettingOutputEntraInteractive",
                            "OptionsSettingOutputEntraInteractiveDescription"),
                        OptionsSettingDescriptor.Choice(
                            SettingsStore.OutputWindowMetadataQueries,
                            "OptionsSettingOutputMetadataQueries",
                            OutputLogLevelChoices,
                            "OptionsSettingOutputMetadataQueriesDescription"),
                        OptionsSettingDescriptor.Choice(
                            SettingsStore.OutputWindowSqlParser,
                            "OptionsSettingOutputSqlParser",
                            OutputLogLevelChoices,
                            "OptionsSettingOutputSqlParserDescription")
                    ]),
                new OptionsCategory(
                    "sqlFormatter",
                    "OptionsGroupSqlFormatter",
                    [
                        new OptionsCategory("sqlFormatter.alignment", "OptionsPageAlignment"),
                        new OptionsCategory("sqlFormatter.formatting", "OptionsPageFormatting"),
                        new OptionsCategory("sqlFormatter.general", "OptionsPageGeneral"),
                        new OptionsCategory("sqlFormatter.indentation", "OptionsPageIndentation"),
                        new OptionsCategory("sqlFormatter.multiline", "OptionsPageMultiline"),
                        new OptionsCategory("sqlFormatter.newLine", "OptionsPageNewLine"),
                        new OptionsCategory("sqlFormatter.spacing", "OptionsPageSpacing")
                    ])
            ]);
    }

    public static OptionsCategory? FindCategory(OptionsCategory root, string id)
    {
        if (string.Equals(root.Id, id, StringComparison.Ordinal))
            return root;
        foreach (var child in root.Children)
        {
            if (FindCategory(child, id) is { } found)
                return found;
        }
        return null;
    }

    public static OptionsFilteredCategory? FindFilteredCategory(OptionsFilteredCategory root, string id)
    {
        if (string.Equals(root.Category.Id, id, StringComparison.Ordinal))
            return root;
        foreach (var child in root.Children)
        {
            if (FindFilteredCategory(child, id) is { } found)
                return found;
        }
        return null;
    }

    public static OptionsFilteredCategory FilterTree(
        OptionsCategory root,
        string? query,
        OptionsFilterMode mode,
        SettingsStore? settings,
        Func<string, string> localize)
    {
        var term = query?.Trim() ?? string.Empty;
        return FilterNode(root, term, mode, settings, localize, ancestorMatchedTitle: false)
            ?? new OptionsFilteredCategory(root, [], []);
    }

    private static OptionsFilteredCategory? FilterNode(
        OptionsCategory category,
        string term,
        OptionsFilterMode mode,
        SettingsStore? settings,
        Func<string, string> localize,
        bool ancestorMatchedTitle)
    {
        var hasTerm = term.Length > 0;
        var titleMatches = hasTerm &&
            category.Id != AllSettingsId &&
            (localize(category.TitleKey).Contains(term, StringComparison.OrdinalIgnoreCase) ||
             category.SearchTermKeys.Any(key => localize(key).Contains(term, StringComparison.OrdinalIgnoreCase)));
        var includeByTitle = ancestorMatchedTitle || titleMatches;

        var matchedSettings = new List<OptionsSettingDescriptor>();
        foreach (var setting in category.Settings)
        {
            if (mode == OptionsFilterMode.Modified && (settings == null || !setting.IsModified(settings)))
                continue;
            if (!hasTerm || includeByTitle || SettingMatches(setting, term, localize))
                matchedSettings.Add(setting);
        }

        var matchedChildren = new List<OptionsFilteredCategory>();
        foreach (var child in category.Children)
        {
            if (FilterNode(child, term, mode, settings, localize, includeByTitle) is { } filteredChild)
                matchedChildren.Add(filteredChild);
        }

        if (category.Id == AllSettingsId)
            return new OptionsFilteredCategory(category, matchedChildren, matchedSettings);

        if (mode == OptionsFilterMode.Modified)
        {
            var customModified = category.HasCustomModifications != null && settings != null &&
                category.HasCustomModifications(settings) && (!hasTerm || includeByTitle);
            return customModified || matchedSettings.Count > 0 || matchedChildren.Count > 0
                ? new OptionsFilteredCategory(category, matchedChildren, matchedSettings)
                : null;
        }

        if (!hasTerm || includeByTitle || matchedSettings.Count > 0 || matchedChildren.Count > 0)
            return new OptionsFilteredCategory(category, matchedChildren, matchedSettings);

        return null;
    }

    private static bool SettingMatches(OptionsSettingDescriptor setting, string term, Func<string, string> localize)
    {
        if (localize(setting.LabelKey).Contains(term, StringComparison.OrdinalIgnoreCase))
            return true;
        return setting.DescriptionKey != null &&
            localize(setting.DescriptionKey).Contains(term, StringComparison.OrdinalIgnoreCase);
    }

    public static string GetBreadcrumb(OptionsCategory root, string categoryId, Func<string, string> localize)
    {
        var path = new List<string>();
        if (!TryBuildPath(root, categoryId, localize, path))
            return localize(root.TitleKey);
        return string.Join(" > ", path);
    }

    private static bool TryBuildPath(OptionsCategory current, string targetId, Func<string, string> localize, List<string> path)
    {
        path.Add(localize(current.TitleKey));
        if (string.Equals(current.Id, targetId, StringComparison.Ordinal))
            return true;
        foreach (var child in current.Children)
        {
            if (TryBuildPath(child, targetId, localize, path))
                return true;
        }
        path.RemoveAt(path.Count - 1);
        return false;
    }

    public static IReadOnlyList<OptionsPageSection> FlattenSections(
        OptionsCategory fullRoot,
        OptionsFilteredCategory selected,
        Func<string, string> localize)
    {
        var sections = new List<OptionsPageSection>();
        CollectSections(fullRoot, selected, localize, sections);
        return sections;
    }

    private static void CollectSections(
        OptionsCategory fullRoot,
        OptionsFilteredCategory node,
        Func<string, string> localize,
        List<OptionsPageSection> sections)
    {
        if (node.Category.Id != AllSettingsId && (node.Settings.Count > 0 || node.Children.Count == 0))
            sections.Add(new OptionsPageSection(node.Category, GetBreadcrumb(fullRoot, node.Category.Id, localize), node.Settings));

        foreach (var child in node.Children)
            CollectSections(fullRoot, child, localize, sections);
    }

    public static IEnumerable<OptionsCategory> EnumerateAllCategories(OptionsCategory root)
    {
        yield return root;
        foreach (var child in root.Children)
        {
            foreach (var descendant in EnumerateAllCategories(child))
                yield return descendant;
        }
    }
}
