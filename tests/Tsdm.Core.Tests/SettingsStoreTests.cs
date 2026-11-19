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
        Assert.Contains(SettingsFile + ".bad", Assert.Single(_notices));
    }

    public void Dispose() => _home.Delete(true);
}
