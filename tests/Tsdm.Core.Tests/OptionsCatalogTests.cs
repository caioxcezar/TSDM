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

    public void Dispose() => _home.Delete(true);
}
