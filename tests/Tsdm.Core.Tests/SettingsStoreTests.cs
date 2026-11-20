using System.Globalization;
using System.Text.Json.Nodes;
using Xunit;

namespace Tsdm.Core.Tests;

public sealed class SettingsStoreTests : IDisposable
{
    private readonly DirectoryInfo _home = Directory.CreateTempSubdirectory();
    private readonly List<string> _notices = [];
    private AppPaths Paths => AppPaths.Resolve(_home.FullName, _ => null);
    private string SettingsFile => Path.Combine(_home.FullName, ".config", "tsdm", "settings.json");

    private SettingsStore Start()
    {
        var store = new SettingsStore(Paths, _notices.Add);
        store.Reload();
        return store;
    }

    [Fact]
    public void DLG010_SettingsPersistAcrossRestarts_DeletingFileRestoresDefaults()
    {
        var store = Start();
        Assert.True(store.Get(SettingsStore.ShowStatusBar));
        Assert.False(File.Exists(SettingsFile));
        store.Set(SettingsStore.ShowStatusBar, false);
        Assert.False(Start().Get(SettingsStore.ShowStatusBar));
        File.Delete(SettingsFile);
        Assert.True(Start().Get(SettingsStore.ShowStatusBar));
    }

    [Fact]
    public void DLG010_ResetOmitsDefaultAndPreservesUnknownValuesFromLatestFile()
    {
        var store = Start();
        var unknown = """{"future":{"values":[1,true,null]},"new":null}""";
        File.WriteAllText(SettingsFile, unknown);
        store.Set(SettingsStore.ShowStatusBar, false);
        store.Set(SettingsStore.ShowStatusBar, true);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(unknown), JsonNode.Parse(File.ReadAllText(SettingsFile))));
    }

    [Fact]
    public void F25_LanguageAndNumbersRoundTripWithoutRegionalFormatting()
    {
        var regional = CultureInfo.CurrentCulture;
        var ui = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("pt-BR");
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ar-SA");
            var store = Start();
            var number = new Setting<double>("example.number", 0);
            Assert.Equal("system", store.Get(SettingsStore.Language));
            store.Set(SettingsStore.Language, "ar-SA");
            store.Set(number, 12.5);
            Assert.Contains("12.5", File.ReadAllText(SettingsFile), StringComparison.Ordinal);
            Assert.Equal("ar-SA", Start().Get(SettingsStore.Language));
            Assert.Equal(12.5, Start().Get(number));
            store.Set(SettingsStore.Language, "system");
            Assert.False(JsonNode.Parse(File.ReadAllText(SettingsFile))!.AsObject()
                .ContainsKey(SettingsStore.Language.Key));
        }
        finally
        {
            CultureInfo.CurrentCulture = regional;
            CultureInfo.CurrentUICulture = ui;
        }
    }

    [Theory]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("""{"a":1,"a":2}""")]
    public void DLG010_CorruptionPreservesOriginalAndReportsRecoveryOnce(string content)
    {
        var store = Start();
        File.WriteAllText(SettingsFile, content);
        store.Reload();
        Assert.Equal(content, File.ReadAllText(SettingsFile + ".bad"));
        Assert.True(store.Get(SettingsStore.ShowStatusBar));
        Start().Set(SettingsStore.ShowStatusBar, false);
        Assert.False(Start().Get(SettingsStore.ShowStatusBar));
        Assert.Contains(SettingsFile + ".bad", Assert.Single(_notices), StringComparison.Ordinal);
    }

    public void Dispose() => _home.Delete(true);
}
