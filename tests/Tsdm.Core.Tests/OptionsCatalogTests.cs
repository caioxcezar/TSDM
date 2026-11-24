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
        Assert.Equal(SettingsStore.Startup.Key, Assert.Single(startup.Settings).Key);
        Assert.Equal(StartupOption.OpenObjectExplorer, store.Get(SettingsStore.Startup));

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
        Assert.Equal(ConnectionExperienceOption.Classic, store.Get(SettingsStore.ConnectionExperience));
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

    public void Dispose() => _home.Delete(true);
}
