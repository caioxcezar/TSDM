using System.Text.Json;
using Xunit;

namespace Tsdm.Core.Tests;

public sealed class OptionsCatalogTests : IDisposable
{
    private readonly DirectoryInfo _home = Directory.CreateTempSubdirectory();
    private AppPaths Paths => AppPaths.Resolve(_home.FullName, _ => null);

    private SettingsStore CreateStore()
    {
        var store = new SettingsStore(Paths, _ => { });
        store.Reload();
        return store;
    }

    [Fact]
    public void DLG010_DefaultCatalogContainsAllNineRequiredTopLevelGroups()
    {
        var root = OptionsCatalog.BuildDefault();
        Assert.Equal(OptionsCatalog.AllSettingsId, root.Id);
        Assert.Equal(
            [
                "OptionsGroupEnvironment",
                "OptionsGroupTextEditor",
                "OptionsGroupQueryExecution",
                "OptionsGroupQueryResults",
                "OptionsGroupObjectExplorer",
                "OptionsGroupDesigners",
                "OptionsGroupConnectionDialog",
                "OptionsGroupOutputWindow",
                "OptionsGroupSqlFormatter"
            ],
            root.Children.Select(child => child.TitleKey).ToArray());
    }

    [Fact]
    public void DLG010_SearchForFontNarrowsTreeToFontsAndColors()
    {
        var root = OptionsCatalog.BuildDefault();
        var filtered = OptionsCatalog.FilterTree(root, "font", OptionsFilterMode.AllSettings, null,
            key => key switch
            {
                "OptionsPageFontsAndColors" => "Fonts and Colors",
                "OptionsGroupEnvironment" => "Environment",
                _ => key
            });

        var environment = Assert.Single(filtered.Children);
        Assert.Equal("environment", environment.Category.Id);
        var fonts = Assert.Single(environment.Children);
        Assert.Equal("environment.fontsAndColors", fonts.Category.Id);
    }

    [Fact]
    public void DLG010_ModifiedFilterShowsOnlyChangedSettings()
    {
        var store = CreateStore();
        var root = OptionsCatalog.BuildDefault();

        var empty = OptionsCatalog.FilterTree(root, string.Empty, OptionsFilterMode.Modified, store, key => key);
        Assert.Empty(empty.Children);

        store.Set(SettingsStore.ShowStatusBar, false);
        var filtered = OptionsCatalog.FilterTree(root, string.Empty, OptionsFilterMode.Modified, store, key => key);
        var environment = Assert.Single(filtered.Children);
        var general = Assert.Single(environment.Children);
        var setting = Assert.Single(general.Settings);
        Assert.Equal(SettingsStore.ShowStatusBar.Key, setting.Key);
    }

    [Fact]
    public void S41_LanguagePageListsSystemAndEachShippedLanguageUnderItsOwnName()
    {
        var page = OptionsCatalog.FindCategory(OptionsCatalog.BuildDefault(), OptionsCatalog.EnvironmentInternationalSettingsId)!;
        var language = Assert.Single(page.Settings);
        Assert.Equal(SettingsStore.Language.Key, language.Key);
        Assert.Equal(["system", "en", "pt-BR"], language.Choices.Select(choice => choice.Value));
        Assert.Equal("OptionsLanguageSystem", language.Choices[0].LabelKey);
        Assert.Equal(["English", "Português (Brasil)"], language.Choices.Skip(1).Select(choice => choice.DisplayValue));
    }

    [Theory]
    [InlineData("system", "system")]
    [InlineData("pt-br", "pt-BR")]
    [InlineData("en-US", "en")]
    [InlineData("fi-FI", "en")]
    [InlineData("invalid/setting", "en")]
    [InlineData("", "en")]
    public void S41_HandWrittenLanguageShowsTheLanguageInUse(string saved, string shown)
    {
        var store = CreateStore();
        store.Set(SettingsStore.Language, saved);
        var page = OptionsCatalog.FindCategory(OptionsCatalog.BuildDefault(), OptionsCatalog.EnvironmentInternationalSettingsId)!;
        Assert.Equal(shown, Assert.Single(page.Settings).ReadValue(store));
    }

    [Fact]
    public void DLG010_IntegerDescriptorValidatesRangeBeforeSaving()
    {
        var store = CreateStore();
        var setting = new Setting<int>("test.count", 10);
        var descriptor = OptionsSettingDescriptor.Integer(setting, "Label", 1, 24);

        Assert.Equal("OptionsInvalidInteger", descriptor.WriteValue(store, "abc"));
        Assert.Equal(10, store.Get(setting));

        Assert.Equal("OptionsIntegerOutOfRange", descriptor.WriteValue(store, "99"));
        Assert.Equal(10, store.Get(setting));

        Assert.Null(descriptor.WriteValue(store, "15"));
        Assert.Equal(15, store.Get(setting));
        Assert.True(descriptor.IsModified(store));

        descriptor.ResetToDefault(store);
        Assert.Equal(10, store.Get(setting));
        Assert.False(descriptor.IsModified(store));
    }

    [Fact]
    public void DLG010_SaveRawJsonAndResetAllNotifyListenersAndPersist()
    {
        var store = CreateStore();
        var notifications = 0;
        store.Changed += (_, _) => notifications++;

        Assert.False(SettingsStore.TryValidateJsonObject("{invalid", out _));
        Assert.False(SettingsStore.TryValidateJsonObject("[]", out _));
        Assert.Throws<JsonException>(() => store.SaveRawJson("[]"));

        store.SaveRawJson("""{"environment.showStatusBar": false}""");
        Assert.False(store.Get(SettingsStore.ShowStatusBar));
        Assert.Equal(1, notifications);

        var reloaded = CreateStore();
        Assert.False(reloaded.Get(SettingsStore.ShowStatusBar));

        store.ResetAll();
        Assert.True(store.Get(SettingsStore.ShowStatusBar));
        Assert.False(File.Exists(store.FilePath));
        Assert.Equal(2, notifications);
    }

    [Fact]
    public void DLG010_02_EnvironmentPagesContainExpectedSettingsAndDefaults()
    {
        var store = CreateStore();
        var root = OptionsCatalog.BuildDefault();

        var general = OptionsCatalog.FindCategory(root, OptionsCatalog.EnvironmentGeneralId)!;
        Assert.NotNull(general);
        Assert.Equal(
            [
                SettingsStore.WindowMenuItemsCount.Key,
                SettingsStore.RecentFilesCount.Key,
                SettingsStore.ShowStatusBar.Key,
                SettingsStore.CloseAffectsActiveToolOnly.Key,
                SettingsStore.AutoHideAffectsActiveToolOnly.Key
            ],
            general.Settings.Select(s => s.Key).ToArray());
        Assert.Equal(10, store.Get(SettingsStore.WindowMenuItemsCount));
        Assert.Equal(10, store.Get(SettingsStore.RecentFilesCount));
        Assert.True(store.Get(SettingsStore.ShowStatusBar));
        Assert.True(store.Get(SettingsStore.CloseAffectsActiveToolOnly));
        Assert.False(store.Get(SettingsStore.AutoHideAffectsActiveToolOnly));

        var startup = OptionsCatalog.FindCategory(root, OptionsCatalog.EnvironmentStartupId)!;
        Assert.NotNull(startup);
        Assert.Equal(
            [
                SettingsStore.StartupOpenMostRecentSolution.Key,
                SettingsStore.StartupOpenQueryWindow.Key,
                SettingsStore.StartupOpenObjectExplorer.Key,
                SettingsStore.StartupOpenActivityMonitor.Key
            ],
            startup.Settings.Select(s => s.Key).ToArray());
        Assert.Equal("OptionsStartupCaption", startup.CaptionKey);
        Assert.All(startup.Settings, s => Assert.Equal(OptionsEditorKind.Boolean, s.Kind));
        Assert.Equal([false, false, false, true], startup.Settings.Select(s => s.IsIndented).ToArray());
        Assert.Equal([false, false, true, false], startup.Settings.Select(s => (bool)s.ReadValue(store)!).ToArray());
        var monitor = startup.Settings[3];
        Assert.True(monitor.IsEnabled(store));
        store.Set(SettingsStore.StartupOpenObjectExplorer, false);
        Assert.False(monitor.IsEnabled(store));
        store.Set(SettingsStore.StartupOpenObjectExplorer, true);

        var visual = OptionsCatalog.FindCategory(root, OptionsCatalog.EnvironmentVisualExperienceId)!;
        Assert.NotNull(visual);
        Assert.Equal(
            [
                SettingsStore.Theme.Key,
                SettingsStore.SystemLightTheme.Key,
                SettingsStore.SystemDarkTheme.Key,
                SettingsStore.EditorAppearance.Key,
                SettingsStore.UseHighContrast.Key,
                SettingsStore.TitleCaseMenuBar.Key
            ],
            visual.Settings.Select(s => s.Key).ToArray());
        Assert.Equal(string.Empty, store.Get(SettingsStore.Theme));
        Assert.Equal("Light", store.Get(SettingsStore.SystemLightTheme));
        Assert.Equal("Dark", store.Get(SettingsStore.SystemDarkTheme));
        Assert.Equal(EditorAppearanceOption.MatchTheme, store.Get(SettingsStore.EditorAppearance));
        Assert.True(store.Get(SettingsStore.UseHighContrast));
        Assert.True(store.Get(SettingsStore.TitleCaseMenuBar));

        var connection = OptionsCatalog.FindCategory(root, OptionsCatalog.ConnectionDialogId)!;
        Assert.NotNull(connection);
        Assert.Equal(
            [
                SettingsStore.ConnectionExperience.Key,
                SettingsStore.ConnectionDialogLayout.Key,
                SettingsStore.AutoSelectMostRecentConnection.Key
            ],
            connection.Settings.Select(s => s.Key).ToArray());
        Assert.Equal(ConnectionExperienceOption.Modern, store.Get(SettingsStore.ConnectionExperience));
        Assert.Equal(ConnectionDialogLayoutOption.Vertical, store.Get(SettingsStore.ConnectionDialogLayout));
        Assert.True(store.Get(SettingsStore.AutoSelectMostRecentConnection));

        var tabs = OptionsCatalog.FindCategory(root, OptionsCatalog.EnvironmentTabsId)!;
        Assert.NotNull(tabs);
        Assert.Equal(
            ["environment.tabs.documentTabs", "environment.tabs.pinnedTabs", "environment.tabs.toolWindowTabs"],
            tabs.Children.Select(c => c.Id).ToArray());
        Assert.Equal(60, store.Get(SettingsStore.MinimumTabWidth));
        Assert.Equal(215, store.Get(SettingsStore.MaximumTabWidth));
        Assert.True(store.Get(SettingsStore.BoldSelectedTab));
        Assert.True(store.Get(SettingsStore.ShowCloseButtonOnTabs));

        var windows = OptionsCatalog.FindCategory(root, OptionsCatalog.EnvironmentWindowsId)!;
        Assert.NotNull(windows);
        Assert.Equal(
            [
                SettingsStore.FloatingWindowOwner.Key,
                SettingsStore.KeepAutoHideFlyoutOpen.Key,
                SettingsStore.ShowAutoHiddenOnMouseOver.Key,
                SettingsStore.SkipLayoutConfirmation.Key
            ],
            windows.Settings.Select(s => s.Key).ToArray());
        Assert.Equal(FloatingWindowOwnerOption.ToolWindows, store.Get(SettingsStore.FloatingWindowOwner));
        Assert.False(store.Get(SettingsStore.SkipLayoutConfirmation));
    }

    [Fact]
    public void DLG010_ConditionalEnablement_TabSortingAndConnectionLayout()
    {
        var store = CreateStore();
        var root = OptionsCatalog.BuildDefault();

        var docTabs = OptionsCatalog.FindCategory(root, "environment.tabs.documentTabs")!;
        Assert.NotNull(docTabs);
        var tabSorting = docTabs.Settings.Single(s => s.Key == SettingsStore.DocumentTabSorting.Key);
        Assert.False(tabSorting.IsEnabled(store));

        store.Set(SettingsStore.DocumentTabLayout, DocumentTabLayoutOption.Left);
        Assert.True(tabSorting.IsEnabled(store));

        var connection = OptionsCatalog.FindCategory(root, OptionsCatalog.ConnectionDialogId)!;
        Assert.NotNull(connection);
        var layout = connection.Settings.Single(s => s.Key == SettingsStore.ConnectionDialogLayout.Key);
        Assert.True(layout.IsEnabled(store));

        store.Set(SettingsStore.ConnectionExperience, ConnectionExperienceOption.Classic);
        Assert.False(layout.IsEnabled(store));

        store.Set(SettingsStore.ConnectionExperience, ConnectionExperienceOption.Modern);
        Assert.True(layout.IsEnabled(store));
    }

    [Fact]
    public void DLG010_CustomThemesAppearInVisualExperienceChoices()
    {
        var store = CreateStore();
        var root = OptionsCatalog.BuildDefault(["Light", "Dark", "Harbor"]);
        var visual = OptionsCatalog.FindCategory(root, OptionsCatalog.EnvironmentVisualExperienceId)!;
        Assert.NotNull(visual);
        var colorTheme = visual.Settings.Single(s => s.Key == SettingsStore.Theme.Key);

        Assert.Contains(colorTheme.Choices, c => c.Value == "Harbor" && c.LabelKey == null);
        Assert.Null(colorTheme.WriteValue(store, "Harbor"));
        Assert.Equal("Harbor", store.Get(SettingsStore.Theme));
    }

    [Fact]
    public void DLG010_05_SelectTopAndEditTopLabelsAndScriptsFollowConfiguredRowLimit()
    {
        static string Localize(string key) => key switch
        {
            "ObjectExplorerSelectAllRows" => "Select All Rows",
            "ObjectExplorerEditAllRows" => "Edit All Rows",
            _ => key
        };

        static string Format(string key, object[] args) => key switch
        {
            "ObjectExplorerSelectTopRows" => $"Select Top {args[0]} Rows",
            "ObjectExplorerEditTopRows" => $"Edit Top {args[0]} Rows",
            _ => key
        };

        Assert.Equal("Select Top 1000 Rows", ObjectExplorerCommands.FormatSelectTopMenuLabel(1000, Localize, Format));
        Assert.Equal("Select Top 500 Rows", ObjectExplorerCommands.FormatSelectTopMenuLabel(500, Localize, Format));
        Assert.Equal("Select All Rows", ObjectExplorerCommands.FormatSelectTopMenuLabel(0, Localize, Format));

        Assert.Equal("Edit Top 200 Rows", ObjectExplorerCommands.FormatEditTopMenuLabel(200, Localize, Format));
        Assert.Equal("Edit Top 50 Rows", ObjectExplorerCommands.FormatEditTopMenuLabel(50, Localize, Format));
        Assert.Equal("Edit All Rows", ObjectExplorerCommands.FormatEditTopMenuLabel(0, Localize, Format));

        var script500 = ObjectExplorerCommands.BuildSelectTopScript(
            "Sales",
            "dbo",
            "Customers",
            ["CustomerId", "Name"],
            500);
        Assert.Contains("SELECT TOP (500) [CustomerId]", script500, StringComparison.Ordinal);
        Assert.Contains(",[Name]", script500, StringComparison.Ordinal);
        Assert.Contains("FROM [Sales].[dbo].[Customers]", script500, StringComparison.Ordinal);

        var scriptAll = ObjectExplorerCommands.BuildSelectTopScript(
            "Sales",
            "dbo",
            "Customers",
            ["CustomerId"],
            0);
        Assert.DoesNotContain("TOP (", scriptAll, StringComparison.Ordinal);
        Assert.Contains("SELECT [CustomerId]", scriptAll, StringComparison.Ordinal);

        var scriptStar = ObjectExplorerCommands.BuildSelectTopScript("Sales", "dbo", "My]Table", [], 500);
        Assert.Contains("SELECT TOP (500) *", scriptStar, StringComparison.Ordinal);
        Assert.Contains("FROM [Sales].[dbo].[My]]Table]", scriptStar, StringComparison.Ordinal);

        Assert.Equal("[dbo].[Customers]", ObjectExplorerCommands.FormatDraggedObjectName("dbo", "Customers", true, true));
        Assert.Equal("dbo.Customers", ObjectExplorerCommands.FormatDraggedObjectName("dbo", "Customers", true, false));
        Assert.Equal("Customers", ObjectExplorerCommands.FormatDraggedObjectName("dbo", "Customers", false, false));
        Assert.Equal("[Order Details]", ObjectExplorerCommands.FormatDraggedObjectName("dbo", "Order Details", false, false));
    }

    [Fact]
    public void DLG010_10_ObjectExplorerScriptingListsAllDocumentedOptionsWithDefaults()
    {
        var store = CreateStore();
        var root = OptionsCatalog.BuildDefault();
        var scripting = OptionsCatalog.FindCategory(root, OptionsCatalog.ObjectExplorerScriptingId);
        Assert.NotNull(scripting);

        Assert.Equal(
            [
                OptionsCatalog.ObjectExplorerScriptingGeneralId,
                OptionsCatalog.ObjectExplorerScriptingObjectId,
                OptionsCatalog.ObjectExplorerScriptingTableAndViewId,
                OptionsCatalog.ObjectExplorerScriptingVersionId
            ],
            scripting.Children.Select(c => c.Id).ToArray());

        var general = scripting.Children[0];
        var objectOpts = scripting.Children[1];
        var tableView = scripting.Children[2];
        var version = scripting.Children[3];

        Assert.Equal(7, general.Settings.Count);
        Assert.Equal(8, objectOpts.Settings.Count);
        Assert.Equal(19, tableView.Settings.Count);
        Assert.Equal(4, version.Settings.Count);

        var catalogScriptingDescriptors = general.Settings
            .Concat(objectOpts.Settings)
            .Concat(tableView.Settings)
            .ToArray();
        Assert.Equal(34, catalogScriptingDescriptors.Length);
        Assert.Equal(
            ScriptingSettings.Settings.Select(s => s.Key).ToArray(),
            catalogScriptingDescriptors.Select(d => d.Key).ToArray());

        foreach (var setting in ScriptingSettings.Settings)
        {
            var descriptor = catalogScriptingDescriptors.Single(d => d.Key == setting.Key);
            Assert.Equal(setting.DefaultValue, descriptor.ReadValue(store));
            Assert.False(descriptor.IsModified(store));
        }

        // Changing a scripting descriptor propagates to ScriptingSettings.FromSettings.
        var scriptIndexes = tableView.Settings.Single(d => d.Key == "objectExplorer.scripting.scriptIndexes");
        Assert.Null(scriptIndexes.WriteValue(store, true));
        Assert.True(ScriptingSettings.FromSettings(store).ScriptIndexes);

        // Version options: Match script settings to source is true and all 4 are disabled in TSDM.
        Assert.Equal(true, version.Settings[0].ReadValue(store));
        Assert.All(version.Settings, descriptor => Assert.False(descriptor.IsEnabled(store)));
        Assert.True(version.Settings[1].IsIndented);
        Assert.True(version.Settings[2].IsIndented);
        Assert.True(version.Settings[3].IsIndented);
    }

    [Fact]
    public void DLG010_ObjectExplorerCommandsDesignersAndOutputWindowContainDocumentedSettingsAndDefaults()
    {
        var store = CreateStore();
        var root = OptionsCatalog.BuildDefault();

        var oeGeneral = OptionsCatalog.FindCategory(root, OptionsCatalog.ObjectExplorerGeneralId)!;
        Assert.Equal(
            [SettingsStore.ObjectExplorerGroupBySchema.Key, SettingsStore.ObjectExplorerHideSystemObjects.Key],
            oeGeneral.Settings.Select(s => s.Key).ToArray());
        Assert.False(store.Get(SettingsStore.ObjectExplorerGroupBySchema));
        Assert.False(store.Get(SettingsStore.ObjectExplorerHideSystemObjects));

        var oeCommands = OptionsCatalog.FindCategory(root, OptionsCatalog.ObjectExplorerCommandsId)!;
        Assert.Equal(
            [
                OptionsCatalog.ObjectExplorerCommandsDragDropId,
                OptionsCatalog.ObjectExplorerCommandsRenameId,
                OptionsCatalog.ObjectExplorerCommandsTableAndViewId,
                OptionsCatalog.ObjectExplorerCommandsTaskDialogsId
            ],
            oeCommands.Children.Select(c => c.Id).ToArray());
        Assert.True(store.Get(SettingsStore.ObjectExplorerDragPrependSchema));
        Assert.True(store.Get(SettingsStore.ObjectExplorerDragSurroundBrackets));
        Assert.True(store.Get(SettingsStore.ObjectExplorerPromptRenameSchemaObjects));
        Assert.Equal(200, store.Get(SettingsStore.ObjectExplorerEditTopRows));
        Assert.Equal(1000, store.Get(SettingsStore.ObjectExplorerSelectTopRows));
        Assert.False(store.Get(SettingsStore.ObjectExplorerRememberTaskDialogPosition));

        var tableViewOpts = OptionsCatalog.FindCategory(root, OptionsCatalog.ObjectExplorerCommandsTableAndViewId)!;
        var selectTopDescriptor = tableViewOpts.Settings.Single(s => s.Key == SettingsStore.ObjectExplorerSelectTopRows.Key);
        Assert.Equal("OptionsIntegerOutOfRange", selectTopDescriptor.WriteValue(store, "-1"));
        Assert.Null(selectTopDescriptor.WriteValue(store, "500"));
        Assert.Equal(500, store.Get(SettingsStore.ObjectExplorerSelectTopRows));

        var designersTable = OptionsCatalog.FindCategory(root, OptionsCatalog.DesignersTableOptionsId)!;
        Assert.Equal(7, designersTable.Settings.Count);
        var txTimeout = designersTable.Settings.Single(s => s.Key == SettingsStore.DesignerTransactionTimeoutSeconds.Key);
        Assert.True(txTimeout.IsIndented);
        Assert.True(txTimeout.IsEnabled(store));
        Assert.Equal(30, store.Get(SettingsStore.DesignerTransactionTimeoutSeconds));
        store.Set(SettingsStore.DesignerOverrideConnectionTimeout, false);
        Assert.False(txTimeout.IsEnabled(store));

        var outputWindow = OptionsCatalog.FindCategory(root, OptionsCatalog.OutputWindowId)!;
        Assert.Equal(
            [
                SettingsStore.OutputWindowObjectExplorer.Key,
                SettingsStore.OutputWindowSqlClient.Key,
                SettingsStore.OutputWindowEntraInteractive.Key,
                SettingsStore.OutputWindowMetadataQueries.Key,
                SettingsStore.OutputWindowSqlParser.Key
            ],
            outputWindow.Settings.Select(s => s.Key).ToArray());
        Assert.True(store.Get(SettingsStore.OutputWindowObjectExplorer));
        Assert.False(store.Get(SettingsStore.OutputWindowSqlClient));
        Assert.False(store.Get(SettingsStore.OutputWindowEntraInteractive));
        Assert.Equal(OutputLogLevelOption.None, store.Get(SettingsStore.OutputWindowMetadataQueries));
        Assert.Equal(OutputLogLevelOption.None, store.Get(SettingsStore.OutputWindowSqlParser));
    }

    [Fact]
    public void D23_TextEditorPagesContainAllDocumentedSettingsAndDefaults()
    {
        var store = CreateStore();
        var root = OptionsCatalog.BuildDefault();

        var textEditor = OptionsCatalog.FindCategory(root, OptionsCatalog.TextEditorId)!;
        Assert.NotNull(textEditor);
        Assert.Equal(
            [
                OptionsCatalog.TextEditorGeneralId,
                OptionsCatalog.TextEditorTransactSqlId,
                OptionsCatalog.TextEditorTabAndStatusBarId,
                OptionsCatalog.TextEditorFileDefaultsId
            ],
            textEditor.Children.Select(c => c.Id).ToArray());

        var general = OptionsCatalog.FindCategory(root, OptionsCatalog.TextEditorGeneralId)!;
        Assert.Equal(
            [
                SettingsStore.EditorDragDropEditing.Key,
                SettingsStore.EditorCutCopyWholeLine.Key,
                SettingsStore.EditorAutomaticDelimiterHighlighting.Key,
                SettingsStore.EditorTrackChanges.Key,
                SettingsStore.EditorAutoDetectUtf8WithoutSignature.Key
            ],
            general.Settings.Select(s => s.Key).ToArray());

        var display = OptionsCatalog.FindCategory(root, OptionsCatalog.TextEditorGeneralDisplayId)!;
        Assert.Equal(15, display.Settings.Count);
        Assert.False(store.Get(SettingsStore.EditorShowWhitespace));
        Assert.True(store.Get(SettingsStore.EditorHighlightCurrentLine));
        Assert.True(store.Get(SettingsStore.EditorShowErrorSquiggles));
        Assert.True(store.Get(SettingsStore.EditorShowSelectionMatches));
        Assert.Equal(EditorLineSpacingOption.Single, store.Get(SettingsStore.EditorLineSpacing));
        Assert.True(store.Get(SettingsStore.EditorShowEditingContext));

        var tsqlGeneral = OptionsCatalog.FindCategory(root, OptionsCatalog.TextEditorTransactSqlGeneralId)!;
        Assert.Equal(
            [
                SettingsStore.EditorVirtualSpace.Key,
                SettingsStore.EditorWordWrap.Key,
                SettingsStore.EditorWordWrapGlyphs.Key,
                SettingsStore.EditorLineNumbers.Key,
                SettingsStore.EditorSingleClickUrlNavigation.Key,
                SettingsStore.EditorShowQuickInfoOnHover.Key,
                SettingsStore.EditorCutCopyBlankLines.Key
            ],
            tsqlGeneral.Settings.Select(s => s.Key).ToArray());
        var completion = OptionsCatalog.FindCategory(root, OptionsCatalog.TextEditorTransactSqlStatementCompletionId)!;
        Assert.Equal(
            [SettingsStore.EditorAutoListMembers.Key, SettingsStore.EditorParameterInformation.Key],
            completion.Settings.Select(s => s.Key).ToArray());

        var scrollBars = OptionsCatalog.FindCategory(root, OptionsCatalog.TextEditorTransactSqlScrollBarsId)!;
        Assert.Equal(10, scrollBars.Settings.Count);
        Assert.Equal(VerticalScrollBarModeOption.BarMode, store.Get(SettingsStore.EditorVerticalScrollBarMode));
        Assert.Equal(SourceOverviewWidthOption.Medium, store.Get(SettingsStore.EditorSourceOverviewWidth));

        var tabs = OptionsCatalog.FindCategory(root, OptionsCatalog.TextEditorTransactSqlTabsId)!;
        Assert.Equal(
            [
                SettingsStore.EditorIndenting.Key,
                SettingsStore.EditorTabSize.Key,
                SettingsStore.EditorIndentSize.Key,
                SettingsStore.EditorTabCharacter.Key
            ],
            tabs.Settings.Select(s => s.Key).ToArray());
        Assert.Equal(EditorIndentingOption.Block, store.Get(SettingsStore.EditorIndenting));
        Assert.Equal(4, store.Get(SettingsStore.EditorTabSize));
        Assert.Equal(4, store.Get(SettingsStore.EditorIndentSize));
        Assert.Equal(EditorTabCharacterOption.KeepTabs, store.Get(SettingsStore.EditorTabCharacter));

        var intelliSense = OptionsCatalog.FindCategory(root, OptionsCatalog.TextEditorTransactSqlIntelliSenseId)!;
        Assert.Equal(5, intelliSense.Settings.Count);
        Assert.True(store.Get(SettingsStore.IntelliSenseEnabled));
        Assert.True(store.Get(SettingsStore.IntelliSenseUnderlineErrors));
        Assert.True(store.Get(SettingsStore.IntelliSenseOutlineStatements));
        Assert.Equal(IntelliSenseMaximumScriptSize.Size1MB, store.Get(SettingsStore.IntelliSenseMaxScriptSize));
        Assert.Equal(BuiltInFunctionCasingOption.UpperCase, store.Get(SettingsStore.IntelliSenseBuiltInFunctionCasing));

        var tabStatus = OptionsCatalog.FindCategory(root, OptionsCatalog.TextEditorTabAndStatusBarId)!;
        Assert.Equal(
            [
                OptionsCatalog.TextEditorStatusBarContentId,
                OptionsCatalog.TextEditorStatusBarLayoutAndColorsId,
                OptionsCatalog.TextEditorTabTextId
            ],
            tabStatus.Children.Select(c => c.Id).ToArray());
        Assert.Equal(StatusBarExecutionTimeOption.Elapsed, store.Get(SettingsStore.EditorStatusBarExecutionTime));
        Assert.Equal("Pink", store.Get(SettingsStore.EditorStatusBarGroupConnectionsColor));
        Assert.Equal("Khaki", store.Get(SettingsStore.EditorStatusBarSingleServerColor));
        Assert.Equal(StatusBarLocationOption.Bottom, store.Get(SettingsStore.EditorStatusBarLocation));

        var fileDefaults = OptionsCatalog.FindCategory(root, OptionsCatalog.TextEditorFileDefaultsId)!;
        Assert.Equal(
            [
                SettingsStore.EditorDefaultFileEncoding.Key,
                SettingsStore.EditorDefaultLineEndings.Key,
                SettingsStore.EditorFallbackFileEncoding.Key
            ],
            fileDefaults.Settings.Select(s => s.Key).ToArray());
        Assert.Equal(DefaultFileEncodingOption.Utf8Bom, store.Get(SettingsStore.EditorDefaultFileEncoding));
        Assert.Equal(DefaultLineEndingOption.Lf, store.Get(SettingsStore.EditorDefaultLineEndings));
        Assert.Equal(FallbackFileEncodingOption.Windows1252, store.Get(SettingsStore.EditorFallbackFileEncoding));
    }

    [Fact]
    public void D23_TextEditorConditionalEnablementAndValidationFollowParentSettings()
    {
        var store = CreateStore();
        var root = OptionsCatalog.BuildDefault();

        // Editing context children follow Show editing context.
        var display = OptionsCatalog.FindCategory(root, OptionsCatalog.TextEditorGeneralDisplayId)!;
        var editingContextChildren = display.Settings.Where(s => s.IsIndented).ToArray();
        Assert.Equal(9, editingContextChildren.Length);
        Assert.All(editingContextChildren, d => Assert.True(d.IsEnabled(store)));
        store.Set(SettingsStore.EditorShowEditingContext, false);
        Assert.All(editingContextChildren, d => Assert.False(d.IsEnabled(store)));

        // Word wrap glyphs follows Word wrap.
        var tsqlGeneral = OptionsCatalog.FindCategory(root, OptionsCatalog.TextEditorTransactSqlGeneralId)!;
        var wrapGlyphs = tsqlGeneral.Settings.Single(s => s.Key == SettingsStore.EditorWordWrapGlyphs.Key);
        Assert.True(wrapGlyphs.IsIndented);
        Assert.False(wrapGlyphs.IsEnabled(store));
        store.Set(SettingsStore.EditorWordWrap, true);
        Assert.True(wrapGlyphs.IsEnabled(store));

        // Scroll bar annotation & Map mode children.
        var scrollBars = OptionsCatalog.FindCategory(root, OptionsCatalog.TextEditorTransactSqlScrollBarsId)!;
        var showChanges = scrollBars.Settings.Single(s => s.Key == SettingsStore.EditorShowScrollBarChanges.Key);
        var previewTooltip = scrollBars.Settings.Single(s => s.Key == SettingsStore.EditorShowScrollBarPreviewTooltip.Key);
        var overviewWidth = scrollBars.Settings.Single(s => s.Key == SettingsStore.EditorSourceOverviewWidth.Key);
        Assert.True(showChanges.IsEnabled(store));
        Assert.False(previewTooltip.IsEnabled(store));
        Assert.False(overviewWidth.IsEnabled(store));
        store.Set(SettingsStore.EditorShowScrollBarAnnotations, false);
        store.Set(SettingsStore.EditorVerticalScrollBarMode, VerticalScrollBarModeOption.MapMode);
        Assert.False(showChanges.IsEnabled(store));
        Assert.True(previewTooltip.IsEnabled(store));
        Assert.True(overviewWidth.IsEnabled(store));

        // Tab size & Indent size validation (1..60).
        var tabs = OptionsCatalog.FindCategory(root, OptionsCatalog.TextEditorTransactSqlTabsId)!;
        var tabSize = tabs.Settings.Single(s => s.Key == SettingsStore.EditorTabSize.Key);
        Assert.Equal("OptionsIntegerOutOfRange", tabSize.WriteValue(store, "0"));
        Assert.Equal("OptionsIntegerOutOfRange", tabSize.WriteValue(store, "61"));
        Assert.Null(tabSize.WriteValue(store, "2"));
        Assert.Equal(2, store.Get(SettingsStore.EditorTabSize));

        // IntelliSense children follow Enable IntelliSense.
        var intelliSense = OptionsCatalog.FindCategory(root, OptionsCatalog.TextEditorTransactSqlIntelliSenseId)!;
        var intelliSenseChildren = intelliSense.Settings.Where(s => s.IsIndented).ToArray();
        Assert.Equal(4, intelliSenseChildren.Length);
        Assert.All(intelliSenseChildren, d => Assert.True(d.IsEnabled(store)));
        store.Set(SettingsStore.IntelliSenseEnabled, false);
        Assert.All(intelliSenseChildren, d => Assert.False(d.IsEnabled(store)));
    }

    public void Dispose() => _home.Delete(true);
}
