using System.Text.Json.Nodes;
using Xunit;

namespace Tsdm.Core.Tests;

public sealed class ScriptingSettingsTests : IDisposable
{
    private readonly DirectoryInfo _home = Directory.CreateTempSubdirectory();
    private string SettingsFile => Path.Combine(_home.FullName, ".config", "tsdm", "settings.json");

    private SettingsStore Start()
    {
        var store = new SettingsStore(AppPaths.Resolve(_home.FullName, _ => null), _ => { });
        store.Reload();
        return store;
    }

    [Fact]
    public void DLG010_ScriptingDefaultsMatchCaptured22_12Values()
    {
        var d = ScriptingSettings.Default;
        Assert.True(d.DelimitStatements);
        Assert.True(d.IncludeHeaders);
        Assert.False(d.IncludeVarDecimal);
        Assert.False(d.IncludeScriptingParametersHeader);
        Assert.False(d.ScriptChangeTracking);
        Assert.False(d.ScriptFullTextCatalogs);
        Assert.True(d.ScriptUseDatabase);
        Assert.False(d.CheckObjectExistence);
        Assert.False(d.ScriptDependentObjects);
        Assert.True(d.SchemaQualify);
        Assert.True(d.ScriptDataCompression);
        Assert.True(d.ScriptExtendedProperties);
        Assert.False(d.ScriptOwner);
        Assert.False(d.ScriptPermissions);
        Assert.True(d.ScriptXmlCompression);
        Assert.False(d.ConvertUserDefinedTypesToBaseTypes);
        Assert.False(d.GenerateAnsiPadding);
        Assert.False(d.IncludeCollation);
        Assert.False(d.IncludeDriSystemNames);
        Assert.True(d.IncludeIdentity);
        Assert.True(d.SchemaQualifyForeignKeyReferences);
        Assert.False(d.ScriptBoundDefaultsAndRules);
        Assert.True(d.ScriptCheckConstraints);
        Assert.True(d.ScriptDefaults);
        Assert.True(d.ScriptFileGroups);
        Assert.True(d.ScriptForeignKeys);
        Assert.False(d.ScriptFullTextIndexes);
        Assert.False(d.ScriptIndexes);
        Assert.True(d.ScriptPartitionSchemes);
        Assert.True(d.ScriptPrimaryKeys);
        Assert.False(d.ScriptStatistics);
        Assert.False(d.ScriptTriggers);
        Assert.True(d.ScriptUniqueKeys);
        Assert.True(d.ScriptViewColumns);
        Assert.True(d.MatchSourceVersion);
        Assert.Equal("GO", d.BatchSeparator);
    }

    [Fact]
    public void DLG010_EveryScriptingOptionHasOneDistinctSettingKey()
    {
        var keys = ScriptingSettings.Settings.Select(s => s.Key).ToArray();
        Assert.Equal(34, keys.Length);
        Assert.Equal(keys.Length, keys.Distinct(StringComparer.Ordinal).Count());
        Assert.All(keys, k => Assert.StartsWith(ScriptingSettings.KeyPrefix, k, StringComparison.Ordinal));
    }

    [Fact]
    public void OE006_FreshStoreYieldsDefaultSettings()
    {
        Assert.Equal(ScriptingSettings.Default, ScriptingSettings.FromSettings(Start()));
        Assert.Equal(ScriptingSettings.Default, ScriptingSettings.FromSettings(null));
    }

    [Fact]
    public void OE006_SavedOptionsPersistAndOnlyNonDefaultsAreWritten()
    {
        var changed = ScriptingSettings.Default with { ScriptUseDatabase = false, ScriptIndexes = true };
        changed.Save(Start());

        Assert.Equal(changed, ScriptingSettings.FromSettings(Start()));
        var json = JsonNode.Parse(File.ReadAllText(SettingsFile))!.AsObject();
        Assert.Equal(
            ["objectExplorer.scripting.scriptIndexes", "objectExplorer.scripting.scriptUseDatabase"],
            json.Select(p => p.Key).Order(StringComparer.Ordinal));
        Assert.False((bool)json["objectExplorer.scripting.scriptUseDatabase"]!);

        ScriptingSettings.Default.Save(Start());
        Assert.Equal(ScriptingSettings.Default, ScriptingSettings.FromSettings(Start()));
    }

    public void Dispose() => _home.Delete(recursive: true);
}
