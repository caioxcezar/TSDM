using Microsoft.SqlServer.Management.Smo;
using Tsdm.Core;
using Xunit;

namespace Tsdm.Scripting.Tests;

public class ScriptingOptionsMapperTests
{
    // Each TSDM option, how to turn it on, and the SMO flag it drives (inverted SMO flags read negated).
    public static TheoryData<string, Func<ScriptingSettings, bool, ScriptingSettings>, Func<ScriptingOptions, bool>> Mappings => new()
    {
        { "IncludeHeaders", (s, v) => s with { IncludeHeaders = v }, o => o.IncludeHeaders },
        { "IncludeVarDecimal", (s, v) => s with { IncludeVarDecimal = v }, o => !o.NoVardecimal },
        { "IncludeScriptingParametersHeader", (s, v) => s with { IncludeScriptingParametersHeader = v }, o => o.IncludeScriptingParametersHeader },
        { "ScriptChangeTracking", (s, v) => s with { ScriptChangeTracking = v }, o => o.ChangeTracking },
        { "ScriptFullTextCatalogs", (s, v) => s with { ScriptFullTextCatalogs = v }, o => o.FullTextCatalogs },
        { "ScriptUseDatabase", (s, v) => s with { ScriptUseDatabase = v }, o => o.IncludeDatabaseContext },
        { "CheckObjectExistence", (s, v) => s with { CheckObjectExistence = v }, o => o.IncludeIfNotExists },
        { "ScriptDependentObjects", (s, v) => s with { ScriptDependentObjects = v }, o => o.WithDependencies },
        { "SchemaQualify", (s, v) => s with { SchemaQualify = v }, o => o.SchemaQualify },
        { "ScriptDataCompression", (s, v) => s with { ScriptDataCompression = v }, o => o.ScriptDataCompression },
        { "ScriptExtendedProperties", (s, v) => s with { ScriptExtendedProperties = v }, o => o.ExtendedProperties },
        { "ScriptOwner", (s, v) => s with { ScriptOwner = v }, o => o.ScriptOwner },
        { "ScriptPermissions", (s, v) => s with { ScriptPermissions = v }, o => o.Permissions },
        { "ScriptXmlCompression", (s, v) => s with { ScriptXmlCompression = v }, o => o.ScriptXmlCompression },
        { "ConvertUserDefinedTypesToBaseTypes", (s, v) => s with { ConvertUserDefinedTypesToBaseTypes = v }, o => o.ConvertUserDefinedDataTypesToBaseType },
        { "GenerateAnsiPadding", (s, v) => s with { GenerateAnsiPadding = v }, o => o.AnsiPadding },
        { "IncludeCollation", (s, v) => s with { IncludeCollation = v }, o => !o.NoCollation },
        { "IncludeDriSystemNames", (s, v) => s with { IncludeDriSystemNames = v }, o => o.DriIncludeSystemNames },
        { "IncludeIdentity", (s, v) => s with { IncludeIdentity = v }, o => !o.NoIdentities },
        { "SchemaQualifyForeignKeyReferences", (s, v) => s with { SchemaQualifyForeignKeyReferences = v }, o => o.SchemaQualifyForeignKeysReferences },
        { "ScriptBoundDefaultsAndRules", (s, v) => s with { ScriptBoundDefaultsAndRules = v }, o => o.Bindings },
        { "ScriptCheckConstraints", (s, v) => s with { ScriptCheckConstraints = v }, o => o.DriChecks },
        { "ScriptDefaults", (s, v) => s with { ScriptDefaults = v }, o => o.DriDefaults },
        { "ScriptFileGroups", (s, v) => s with { ScriptFileGroups = v }, o => !o.NoFileGroup },
        { "ScriptForeignKeys", (s, v) => s with { ScriptForeignKeys = v }, o => o.DriForeignKeys },
        { "ScriptFullTextIndexes", (s, v) => s with { ScriptFullTextIndexes = v }, o => o.FullTextIndexes },
        { "ScriptIndexes", (s, v) => s with { ScriptIndexes = v }, o => o.Indexes },
        { "ScriptPartitionSchemes", (s, v) => s with { ScriptPartitionSchemes = v }, o => !o.NoTablePartitioningSchemes && !o.NoIndexPartitioningSchemes },
        { "ScriptPrimaryKeys", (s, v) => s with { ScriptPrimaryKeys = v }, o => o.DriPrimaryKey },
        { "ScriptStatistics", (s, v) => s with { ScriptStatistics = v }, o => o.Statistics },
        { "ScriptTriggers", (s, v) => s with { ScriptTriggers = v }, o => o.Triggers },
        { "ScriptUniqueKeys", (s, v) => s with { ScriptUniqueKeys = v }, o => o.DriUniqueKeys },
        { "ScriptViewColumns", (s, v) => s with { ScriptViewColumns = v }, o => !o.NoViewColumns },
    };

    [Theory]
    [MemberData(nameof(Mappings))]
    public void O26_EachScriptingOptionDrivesItsSmoFlag(string name, Func<ScriptingSettings, bool, ScriptingSettings> with, Func<ScriptingOptions, bool> read)
    {
        Assert.True(read(ScriptingOptionsMapper.ToSmo(with(ScriptingSettings.Default, true))), name + " on");
        Assert.False(read(ScriptingOptionsMapper.ToSmo(with(ScriptingSettings.Default, false))), name + " off");
    }

    [Fact]
    public void O26_EveryScriptingOptionIsMapped()
    {
        // Delimit individual statements is applied by ScriptAssembler, not by an SMO flag.
        Assert.Equal(ScriptingSettings.Settings.Count - 1, Mappings.Count);
    }

    [Fact]
    public void O26_DefaultsMapToCapturedSmoOptions()
    {
        var options = ScriptingOptionsMapper.ToSmo(ScriptingSettings.Default);
        Assert.True(options.IncludeDatabaseContext);
        Assert.True(options.IncludeHeaders);
        Assert.True(options.SchemaQualify);
        Assert.True(options.DriPrimaryKey);
        Assert.False(options.Indexes);
        Assert.False(options.AnsiPadding);
        Assert.False(options.IncludeIfNotExists);
        Assert.False(options.ScriptBatchTerminator);
    }

    [Fact]
    public void O26_TurningOffScriptUseDatabaseClearsDatabaseContext()
    {
        var options = ScriptingOptionsMapper.ToSmo(ScriptingSettings.Default with { ScriptUseDatabase = false });
        Assert.False(options.IncludeDatabaseContext);
    }

    [Fact]
    public void O27_CreateOptionsDisableDropsAndDropOptionsEnableDrops()
    {
        var create = ScriptingOptionsMapper.ToSmo(ScriptingSettings.Default);
        Assert.False(create.ScriptDrops);
        Assert.True(create.ScriptSchema);

        var drop = ScriptingOptionsMapper.ToSmoDrop(ScriptingSettings.Default);
        Assert.True(drop.ScriptDrops);
        Assert.True(drop.ScriptSchema);
        Assert.False(drop.IncludeIfNotExists);
        Assert.True(drop.IncludeDatabaseContext);

        var guardedDrop = ScriptingOptionsMapper.ToSmoDrop(ScriptingSettings.Default with
        {
            CheckObjectExistence = true,
            ScriptUseDatabase = false
        });
        Assert.True(guardedDrop.ScriptDrops);
        Assert.True(guardedDrop.IncludeIfNotExists);
        Assert.False(guardedDrop.IncludeDatabaseContext);
    }

    [Fact]
    public void O28_TableExtrasDefaultsAndExplicitTogglesMapToSmoFlags()
    {
        var defaults = ScriptingOptionsMapper.ToSmo(ScriptingSettings.Default);
        Assert.False(defaults.Indexes);
        Assert.True(defaults.DriForeignKeys);
        Assert.True(defaults.SchemaQualifyForeignKeysReferences);
        Assert.False(defaults.Triggers);
        Assert.True(defaults.ExtendedProperties);

        var enabledAll = ScriptingOptionsMapper.ToSmo(ScriptingSettings.Default with
        {
            ScriptIndexes = true,
            ScriptForeignKeys = true,
            ScriptTriggers = true,
            ScriptExtendedProperties = true
        });
        Assert.True(enabledAll.Indexes);
        Assert.True(enabledAll.DriForeignKeys);
        Assert.True(enabledAll.Triggers);
        Assert.True(enabledAll.ExtendedProperties);

        var disabledAll = ScriptingOptionsMapper.ToSmo(ScriptingSettings.Default with
        {
            ScriptIndexes = false,
            ScriptForeignKeys = false,
            ScriptTriggers = false,
            ScriptExtendedProperties = false
        });
        Assert.False(disabledAll.Indexes);
        Assert.False(disabledAll.DriForeignKeys);
        Assert.False(disabledAll.Triggers);
        Assert.False(disabledAll.ExtendedProperties);
    }
}
