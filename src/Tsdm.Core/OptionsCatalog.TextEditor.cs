using static Tsdm.Core.OptionsSettingDescriptor;

namespace Tsdm.Core;

public static partial class OptionsCatalog
{
    public const string TextEditorId = "textEditor";
    public const string TextEditorGeneralId = "textEditor.general";
    public const string TextEditorGeneralDisplayId = "textEditor.general.display";
    public const string TextEditorTransactSqlId = "textEditor.transactSql";
    public const string TextEditorTransactSqlGeneralId = "textEditor.transactSql.general";
    public const string TextEditorTransactSqlStatementCompletionId = "textEditor.transactSql.general.statementCompletion";
    public const string TextEditorTransactSqlScrollBarsId = "textEditor.transactSql.scrollBars";
    public const string TextEditorTransactSqlTabsId = "textEditor.transactSql.tabs";
    public const string TextEditorTransactSqlIntelliSenseId = "textEditor.transactSql.intelliSense";
    public const string TextEditorTabAndStatusBarId = "textEditor.editorTabAndStatusBar";
    public const string TextEditorStatusBarContentId = "textEditor.editorTabAndStatusBar.statusBarContent";
    public const string TextEditorStatusBarLayoutAndColorsId = "textEditor.editorTabAndStatusBar.statusBarLayoutAndColors";
    public const string TextEditorTabTextId = "textEditor.editorTabAndStatusBar.tabText";
    public const string TextEditorFileDefaultsId = "textEditor.fileDefaults";

    private static readonly OptionsChoiceOption[] LineSpacingChoices =
    [
        new(nameof(EditorLineSpacingOption.Single), null) { DisplayValue = "1.0" },
        new(nameof(EditorLineSpacingOption.OnePointOneFive), null) { DisplayValue = "1.15" },
        new(nameof(EditorLineSpacingOption.OnePointFive), null) { DisplayValue = "1.5" },
        new(nameof(EditorLineSpacingOption.Double), null) { DisplayValue = "2.0" },
        new(nameof(EditorLineSpacingOption.TwoPointFive), null) { DisplayValue = "2.5" },
        new(nameof(EditorLineSpacingOption.Triple), null) { DisplayValue = "3.0" }
    ];

    private static readonly OptionsChoiceOption[] StatusBarColorChoices = StatusBarColorPalette.Choices
        .Select(entry => new OptionsChoiceOption(entry.Name, "OptionsStatusBarColor" + entry.Name))
        .ToArray();

    private static OptionsCategory BuildTextEditorCategory() =>
        new(TextEditorId, "OptionsGroupTextEditor",
        [
            new OptionsCategory(
                TextEditorGeneralId,
                "OptionsPageGeneral",
                [
                    new OptionsCategory(
                        TextEditorGeneralDisplayId,
                        "OptionsPageDisplay",
                        settings:
                        [
                            Boolean(
                                SettingsStore.EditorShowWhitespace,
                                "OptionsSettingShowWhitespace",
                                "OptionsSettingShowWhitespaceDescription"),
                            Boolean(
                                SettingsStore.EditorHighlightCurrentLine,
                                "OptionsSettingHighlightCurrentLine"),
                            Boolean(
                                SettingsStore.EditorShowErrorSquiggles,
                                "OptionsSettingShowErrorSquiggles"),
                            Boolean(
                                SettingsStore.EditorShowSelectionMatches,
                                "OptionsSettingShowSelectionMatches"),
                            Choice(
                                SettingsStore.EditorLineSpacing,
                                "OptionsSettingLineSpacing",
                                LineSpacingChoices),
                            Boolean(
                                SettingsStore.EditorShowEditingContext,
                                "OptionsSettingShowEditingContext"),
                            Boolean(
                                SettingsStore.EditorShowZoomControl,
                                "OptionsSettingEditingContextZoomControl",
                                isIndented: true,
                                isEnabled: store => store.Get(SettingsStore.EditorShowEditingContext)),
                            Boolean(
                                SettingsStore.EditorShowFileHealthIndicator,
                                "OptionsSettingEditingContextFileHealth",
                                isIndented: true,
                                isEnabled: store => store.Get(SettingsStore.EditorShowEditingContext)),
                            Boolean(
                                SettingsStore.EditorShowLineCol,
                                "OptionsSettingEditingContextLineCol",
                                isIndented: true,
                                isEnabled: store => store.Get(SettingsStore.EditorShowEditingContext)),
                            Boolean(
                                SettingsStore.EditorShowSelectionInfo,
                                "OptionsSettingEditingContextSelection",
                                isIndented: true,
                                isEnabled: store => store.Get(SettingsStore.EditorShowEditingContext)),
                            Boolean(
                                SettingsStore.EditorShowSelectionState,
                                "OptionsSettingEditingContextSelectionState",
                                isIndented: true,
                                isEnabled: store => store.Get(SettingsStore.EditorShowEditingContext)),
                            Boolean(
                                SettingsStore.EditorShowInsertOverwrite,
                                "OptionsSettingEditingContextInsertOverwrite",
                                isIndented: true,
                                isEnabled: store => store.Get(SettingsStore.EditorShowEditingContext)),
                            Boolean(
                                SettingsStore.EditorShowTabSpace,
                                "OptionsSettingEditingContextTabSpace",
                                isIndented: true,
                                isEnabled: store => store.Get(SettingsStore.EditorShowEditingContext)),
                            Boolean(
                                SettingsStore.EditorShowLineEndings,
                                "OptionsSettingEditingContextLineEndings",
                                isIndented: true,
                                isEnabled: store => store.Get(SettingsStore.EditorShowEditingContext)),
                            Boolean(
                                SettingsStore.EditorShowEncoding,
                                "OptionsSettingEditingContextEncoding",
                                isIndented: true,
                                isEnabled: store => store.Get(SettingsStore.EditorShowEditingContext))
                        ])
                ],
                [
                    Boolean(
                        SettingsStore.EditorDragDropEditing,
                        "OptionsSettingDragDropTextEditing"),
                    Boolean(
                        SettingsStore.EditorCutCopyWholeLine,
                        "OptionsSettingCutCopyWholeLine"),
                    Boolean(
                        SettingsStore.EditorAutomaticDelimiterHighlighting,
                        "OptionsSettingAutomaticDelimiterHighlighting"),
                    Boolean(
                        SettingsStore.EditorTrackChanges,
                        "OptionsSettingTrackChanges"),
                    Boolean(
                        SettingsStore.EditorAutoDetectUtf8WithoutSignature,
                        "OptionsSettingAutoDetectUtf8")
                ]),
            new OptionsCategory(
                TextEditorTransactSqlId,
                "OptionsPageTransactSql",
                [
                    new OptionsCategory(
                        TextEditorTransactSqlGeneralId,
                        "OptionsPageGeneral",
                        [
                            new OptionsCategory(
                                TextEditorTransactSqlStatementCompletionId,
                                "OptionsPageStatementCompletion",
                                settings:
                                [
                                    Boolean(
                                        SettingsStore.EditorAutoListMembers,
                                        "OptionsSettingAutoListMembers"),
                                    Boolean(
                                        SettingsStore.EditorParameterInformation,
                                        "OptionsSettingParameterInformation")
                                ])
                        ],
                        [
                            Boolean(
                                SettingsStore.EditorVirtualSpace,
                                "OptionsSettingEnableVirtualSpace"),
                            Boolean(
                                SettingsStore.EditorWordWrap,
                                "OptionsSettingWordWrap",
                                "OptionsSettingWordWrapDescription"),
                            Boolean(
                                SettingsStore.EditorWordWrapGlyphs,
                                "OptionsSettingWordWrapGlyphs",
                                isIndented: true,
                                isEnabled: store => store.Get(SettingsStore.EditorWordWrap)),
                            Boolean(
                                SettingsStore.EditorLineNumbers,
                                "OptionsSettingLineNumbers",
                                "OptionsSettingLineNumbersDescription"),
                            Boolean(
                                SettingsStore.EditorSingleClickUrlNavigation,
                                "OptionsSettingSingleClickUrlNavigation"),
                            Boolean(
                                SettingsStore.EditorShowQuickInfoOnHover,
                                "OptionsSettingShowQuickInfoOnHover"),
                            Boolean(
                                SettingsStore.EditorCutCopyBlankLines,
                                "OptionsSettingCutCopyBlankLines")
                        ]),
                    new OptionsCategory(
                        TextEditorTransactSqlScrollBarsId,
                        "OptionsPageScrollBars",
                        settings:
                        [
                            Boolean(
                                SettingsStore.EditorShowHorizontalScrollBar,
                                "OptionsSettingShowHorizontalScrollBar"),
                            Boolean(
                                SettingsStore.EditorShowVerticalScrollBar,
                                "OptionsSettingShowVerticalScrollBar"),
                            Boolean(
                                SettingsStore.EditorShowScrollBarAnnotations,
                                "OptionsSettingShowScrollBarAnnotations"),
                            Boolean(
                                SettingsStore.EditorShowScrollBarChanges,
                                "OptionsSettingShowScrollBarChanges",
                                isIndented: true,
                                isEnabled: store => store.Get(SettingsStore.EditorShowScrollBarAnnotations)),
                            Boolean(
                                SettingsStore.EditorShowScrollBarMarks,
                                "OptionsSettingShowScrollBarMarks",
                                isIndented: true,
                                isEnabled: store => store.Get(SettingsStore.EditorShowScrollBarAnnotations)),
                            Boolean(
                                SettingsStore.EditorShowScrollBarErrors,
                                "OptionsSettingShowScrollBarErrors",
                                isIndented: true,
                                isEnabled: store => store.Get(SettingsStore.EditorShowScrollBarAnnotations)),
                            Boolean(
                                SettingsStore.EditorShowScrollBarCaretPosition,
                                "OptionsSettingShowScrollBarCaretPosition",
                                isIndented: true,
                                isEnabled: store => store.Get(SettingsStore.EditorShowScrollBarAnnotations)),
                            Choice(
                                SettingsStore.EditorVerticalScrollBarMode,
                                "OptionsSettingVerticalScrollBarMode",
                                [
                                    new(nameof(VerticalScrollBarModeOption.BarMode), "OptionsScrollBarBarMode"),
                                    new(nameof(VerticalScrollBarModeOption.MapMode), "OptionsScrollBarMapMode")
                                ]),
                            Boolean(
                                SettingsStore.EditorShowScrollBarPreviewTooltip,
                                "OptionsSettingShowPreviewTooltip",
                                isIndented: true,
                                isEnabled: store => store.Get(SettingsStore.EditorVerticalScrollBarMode) == VerticalScrollBarModeOption.MapMode),
                            Choice(
                                SettingsStore.EditorSourceOverviewWidth,
                                "OptionsSettingSourceOverviewWidth",
                                [
                                    new(nameof(SourceOverviewWidthOption.Off), "OptionsSourceOverviewOff"),
                                    new(nameof(SourceOverviewWidthOption.Narrow), "OptionsSourceOverviewNarrow"),
                                    new(nameof(SourceOverviewWidthOption.Medium), "OptionsSourceOverviewMedium"),
                                    new(nameof(SourceOverviewWidthOption.Wide), "OptionsSourceOverviewWide")
                                ],
                                isIndented: true,
                                isEnabled: store => store.Get(SettingsStore.EditorVerticalScrollBarMode) == VerticalScrollBarModeOption.MapMode)
                        ]),
                    new OptionsCategory(
                        TextEditorTransactSqlTabsId,
                        "OptionsPageTabs",
                        settings:
                        [
                            Choice(
                                SettingsStore.EditorIndenting,
                                "OptionsSettingIndenting",
                                [
                                    new(nameof(EditorIndentingOption.None), "OptionsIndentingNone"),
                                    new(nameof(EditorIndentingOption.Block), "OptionsIndentingBlock"),
                                    new(nameof(EditorIndentingOption.Smart), "OptionsIndentingSmart")
                                ],
                                "OptionsSettingTabsAdaptiveNote"),
                            Integer(
                                SettingsStore.EditorTabSize,
                                "OptionsSettingTabSize",
                                EditorOptions.MinTabSize,
                                EditorOptions.MaxTabSize),
                            Integer(
                                SettingsStore.EditorIndentSize,
                                "OptionsSettingIndentSize",
                                EditorOptions.MinTabSize,
                                EditorOptions.MaxTabSize),
                            Choice(
                                SettingsStore.EditorTabCharacter,
                                "OptionsSettingTabCharacter",
                                [
                                    new(nameof(EditorTabCharacterOption.KeepTabs), "OptionsTabCharacterKeepTabs"),
                                    new(nameof(EditorTabCharacterOption.InsertSpaces), "OptionsTabCharacterInsertSpaces")
                                ])
                        ]),
                    new OptionsCategory(
                        TextEditorTransactSqlIntelliSenseId,
                        "OptionsPageIntelliSense",
                        settings:
                        [
                            Boolean(
                                SettingsStore.IntelliSenseEnabled,
                                "OptionsSettingEnableIntelliSense",
                                "OptionsSettingEnableIntelliSenseDescription"),
                            Boolean(
                                SettingsStore.IntelliSenseUnderlineErrors,
                                "OptionsSettingIntelliSenseUnderlineErrors",
                                isIndented: true,
                                isEnabled: store => store.Get(SettingsStore.IntelliSenseEnabled)),
                            Boolean(
                                SettingsStore.IntelliSenseOutlineStatements,
                                "OptionsSettingIntelliSenseOutlineStatements",
                                isIndented: true,
                                isEnabled: store => store.Get(SettingsStore.IntelliSenseEnabled)),
                            Choice(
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
                                isEnabled: store => store.Get(SettingsStore.IntelliSenseEnabled)),
                            Choice(
                                SettingsStore.IntelliSenseBuiltInFunctionCasing,
                                "OptionsSettingIntelliSenseFunctionCasing",
                                [
                                    new(nameof(BuiltInFunctionCasingOption.UpperCase), "OptionsFunctionCasingUpper"),
                                    new(nameof(BuiltInFunctionCasingOption.LowerCase), "OptionsFunctionCasingLower")
                                ],
                                "OptionsSettingIntelliSenseFunctionCasingExample",
                                isIndented: true,
                                isEnabled: store => store.Get(SettingsStore.IntelliSenseEnabled))
                        ])
                ]),
            new OptionsCategory(
                TextEditorTabAndStatusBarId,
                "OptionsPageEditorTabAndStatusBar",
                [
                    new OptionsCategory(
                        TextEditorStatusBarContentId,
                        "OptionsPageStatusBarContent",
                        settings:
                        [
                            Choice(
                                SettingsStore.EditorStatusBarExecutionTime,
                                "OptionsSettingStatusBarExecutionTime",
                                [
                                    new(nameof(StatusBarExecutionTimeOption.Elapsed), "OptionsExecutionTimeElapsed"),
                                    new(nameof(StatusBarExecutionTimeOption.End), "OptionsExecutionTimeEnd")
                                ]),
                            Boolean(
                                SettingsStore.EditorStatusBarIncludeDatabaseName,
                                "OptionsSettingIncludeDatabaseName"),
                            Boolean(
                                SettingsStore.EditorStatusBarIncludeLoginName,
                                "OptionsSettingIncludeLoginName"),
                            Boolean(
                                SettingsStore.EditorStatusBarIncludeRowCount,
                                "OptionsSettingIncludeRowCount"),
                            Boolean(
                                SettingsStore.EditorStatusBarIncludeSelectedRowAndColumn,
                                "OptionsSettingIncludeSelectedRowAndColumn"),
                            Boolean(
                                SettingsStore.EditorStatusBarIncludeServerName,
                                "OptionsSettingIncludeServerName")
                        ]),
                    new OptionsCategory(
                        TextEditorStatusBarLayoutAndColorsId,
                        "OptionsPageStatusBarLayoutAndColors",
                        settings:
                        [
                            StringChoice(
                                SettingsStore.EditorStatusBarGroupConnectionsColor,
                                "OptionsSettingStatusBarGroupColor",
                                StatusBarColorChoices),
                            StringChoice(
                                SettingsStore.EditorStatusBarSingleServerColor,
                                "OptionsSettingStatusBarSingleServerColor",
                                StatusBarColorChoices),
                            Choice(
                                SettingsStore.EditorStatusBarLocation,
                                "OptionsSettingStatusBarLocation",
                                [
                                    new(nameof(StatusBarLocationOption.Bottom), "OptionsStatusBarLocationBottom"),
                                    new(nameof(StatusBarLocationOption.Top), "OptionsStatusBarLocationTop")
                                ])
                        ]),
                    new OptionsCategory(
                        TextEditorTabTextId,
                        "OptionsPageTabText",
                        settings:
                        [
                            Boolean(
                                SettingsStore.EditorTabIncludeDatabaseName,
                                "OptionsSettingIncludeDatabaseName"),
                            Boolean(
                                SettingsStore.EditorTabIncludeFileName,
                                "OptionsSettingIncludeFileName"),
                            Boolean(
                                SettingsStore.EditorTabIncludeLoginName,
                                "OptionsSettingIncludeLoginName"),
                            Boolean(
                                SettingsStore.EditorTabIncludeServerName,
                                "OptionsSettingIncludeServerName")
                        ])
                ]),
            new OptionsCategory(
                TextEditorFileDefaultsId,
                "OptionsPageFileDefaults",
                settings:
                [
                    Choice(
                        SettingsStore.EditorDefaultFileEncoding,
                        "OptionsSettingDefaultFileEncoding",
                        [
                            new(nameof(DefaultFileEncodingOption.Utf8Bom), "OptionsEncodingUtf8Bom"),
                            new(nameof(DefaultFileEncodingOption.Utf8), "OptionsEncodingUtf8"),
                            new(nameof(DefaultFileEncodingOption.Utf16Le), "OptionsEncodingUtf16Le"),
                            new(nameof(DefaultFileEncodingOption.Utf16Be), "OptionsEncodingUtf16Be"),
                            new(nameof(DefaultFileEncodingOption.Windows1252), "OptionsEncodingWindows1252")
                        ]),
                    Choice(
                        SettingsStore.EditorDefaultLineEndings,
                        "OptionsSettingDefaultLineEndings",
                        [
                            new(nameof(DefaultLineEndingOption.Lf), "OptionsLineEndingUnixLf"),
                            new(nameof(DefaultLineEndingOption.CrLf), "OptionsLineEndingWindowsCrLf")
                        ]),
                    Choice(
                        SettingsStore.EditorFallbackFileEncoding,
                        "OptionsSettingFallbackFileEncoding",
                        [
                            new(nameof(FallbackFileEncodingOption.Windows1252), "OptionsEncodingWindows1252"),
                            new(nameof(FallbackFileEncodingOption.Utf8), "OptionsEncodingUtf8"),
                            new(nameof(FallbackFileEncodingOption.Iso88591), "OptionsEncodingIso88591"),
                            new(nameof(FallbackFileEncodingOption.Utf16Le), "OptionsEncodingUtf16Le"),
                            new(nameof(FallbackFileEncodingOption.Utf16Be), "OptionsEncodingUtf16Be")
                        ])
                ])
        ]);
}
