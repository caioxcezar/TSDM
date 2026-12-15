using Microsoft.SqlServer.Management.Smo;
using Tsdm.Core;
using Xunit;

namespace Tsdm.Scripting.Tests;

public class GenerateScriptsOptionsMapperTests
{
    public static TheoryData<string, Func<GenerateScriptsAdvancedOptions, bool, GenerateScriptsAdvancedOptions>, Func<GenerateScriptsSmoConfiguration, bool>> BooleanMappings => new()
    {
        // General options
        { "AnsiPadding", (o, v) => o with { AnsiPadding = v }, c => c.PrimaryOptions.AnsiPadding },
        { "AppendToFile", (o, v) => o with { AppendToFile = v }, c => c.PrimaryOptions.AppendToFile && c.AppendToFile },
        { "CheckForObjectExistence", (o, v) => o with { CheckForObjectExistence = v }, c => c.PrimaryOptions.IncludeIfNotExists },
        { "ContinueScriptingOnError", (o, v) => o with { ContinueScriptingOnError = v }, c => c.PrimaryOptions.ContinueScriptingOnError && c.ContinueScriptingOnError },
        { "ConvertUddtsToBaseTypes", (o, v) => o with { ConvertUddtsToBaseTypes = v }, c => c.PrimaryOptions.ConvertUserDefinedDataTypesToBaseType },
        { "GenerateScriptForDependentObjects", (o, v) => o with { GenerateScriptForDependentObjects = v }, c => c.PrimaryOptions.WithDependencies },
        { "IncludeDescriptiveHeaders", (o, v) => o with { IncludeDescriptiveHeaders = v }, c => c.PrimaryOptions.IncludeHeaders },
        { "IncludeScriptingParametersHeader", (o, v) => o with { IncludeScriptingParametersHeader = v }, c => c.PrimaryOptions.IncludeScriptingParametersHeader },
        { "IncludeSystemConstraintNames", (o, v) => o with { IncludeSystemConstraintNames = v }, c => c.PrimaryOptions.DriIncludeSystemNames },
        { "IncludeUnsupportedStatements", (o, v) => o with { IncludeUnsupportedStatements = v }, c => c.IncludeUnsupportedStatements },
        { "SchemaQualifyObjectNames", (o, v) => o with { SchemaQualifyObjectNames = v }, c => c.PrimaryOptions.SchemaQualify && c.PrimaryOptions.SchemaQualifyForeignKeysReferences },
        { "ScriptBindings", (o, v) => o with { ScriptBindings = v }, c => c.PrimaryOptions.Bindings },
        { "ScriptCollation", (o, v) => o with { ScriptCollation = v }, c => !c.PrimaryOptions.NoCollation },
        { "ScriptDefaults", (o, v) => o with { ScriptDefaults = v }, c => c.PrimaryOptions.DriDefaults },
        { "ScriptExtendedProperties", (o, v) => o with { ScriptExtendedProperties = v }, c => c.PrimaryOptions.ExtendedProperties },
        { "ScriptLogins", (o, v) => o with { ScriptLogins = v }, c => c.PrimaryOptions.LoginSid && c.ScriptLogins },
        { "ScriptObjectLevelPermissions", (o, v) => o with { ScriptObjectLevelPermissions = v }, c => c.PrimaryOptions.Permissions },
        { "ScriptOwner", (o, v) => o with { ScriptOwner = v }, c => c.PrimaryOptions.ScriptOwner },
        { "ScriptUseDatabase", (o, v) => o with { ScriptUseDatabase = v }, c => c.PrimaryOptions.IncludeDatabaseContext },

        // Table/View Options
        { "ScriptChangeTracking", (o, v) => o with { ScriptChangeTracking = v }, c => c.PrimaryOptions.ChangeTracking },
        { "ScriptCheckConstraints", (o, v) => o with { ScriptCheckConstraints = v }, c => c.PrimaryOptions.DriChecks },
        { "ScriptDataCompressionOptions", (o, v) => o with { ScriptDataCompressionOptions = v }, c => c.PrimaryOptions.ScriptDataCompression },
        { "ScriptForeignKeys", (o, v) => o with { ScriptForeignKeys = v }, c => c.PrimaryOptions.DriForeignKeys },
        { "ScriptFullTextIndexes", (o, v) => o with { ScriptFullTextIndexes = v }, c => c.PrimaryOptions.FullTextIndexes },
        { "ScriptIndexes", (o, v) => o with { ScriptIndexes = v }, c => c.PrimaryOptions.Indexes },
        { "ScriptPrimaryKeys", (o, v) => o with { ScriptPrimaryKeys = v }, c => c.PrimaryOptions.DriPrimaryKey },
        { "ScriptTriggers", (o, v) => o with { ScriptTriggers = v }, c => c.PrimaryOptions.Triggers },
        { "ScriptUniqueKeys", (o, v) => o with { ScriptUniqueKeys = v }, c => c.PrimaryOptions.DriUniqueKeys },
        { "ScriptXmlCompressionOptions", (o, v) => o with { ScriptXmlCompressionOptions = v }, c => c.PrimaryOptions.ScriptXmlCompression }
    };

    [Theory]
    [MemberData(nameof(BooleanMappings))]
    public void D35_EachBooleanAdvancedOptionMapsToSmoFlag(
        string name,
        Func<GenerateScriptsAdvancedOptions, bool, GenerateScriptsAdvancedOptions> with,
        Func<GenerateScriptsSmoConfiguration, bool> read)
    {
        var baseAdvanced = GenerateScriptsAdvancedOptions.CreateDefault(GenerateScriptsSelectionMode.EntireDatabase);

        var onConfig = GenerateScriptsOptionsMapper.ToSmo(CreateSnapshot(with(baseAdvanced, true)));
        var offConfig = GenerateScriptsOptionsMapper.ToSmo(CreateSnapshot(with(baseAdvanced, false)));

        Assert.True(read(onConfig), name + " on");
        Assert.False(read(offConfig), name + " off");
    }

    [Fact]
    public void D35_ScriptDropAndCreateModesMapToPrimaryAndDropOptions()
    {
        var baseAdvanced = GenerateScriptsAdvancedOptions.CreateDefault(GenerateScriptsSelectionMode.EntireDatabase);

        var createOnly = GenerateScriptsOptionsMapper.ToSmo(CreateSnapshot(baseAdvanced with
        {
            ScriptDropAndCreate = GenerateScriptsDropAndCreate.ScriptCreate
        }));
        Assert.False(createOnly.PrimaryOptions.ScriptDrops);
        Assert.Null(createOnly.DropOptions);

        var dropOnly = GenerateScriptsOptionsMapper.ToSmo(CreateSnapshot(baseAdvanced with
        {
            ScriptDropAndCreate = GenerateScriptsDropAndCreate.ScriptDrop
        }));
        Assert.True(dropOnly.PrimaryOptions.ScriptDrops);
        Assert.Null(dropOnly.DropOptions);

        var dropAndCreate = GenerateScriptsOptionsMapper.ToSmo(CreateSnapshot(baseAdvanced with
        {
            ScriptDropAndCreate = GenerateScriptsDropAndCreate.ScriptDropAndCreate,
            TypesOfDataToScript = GenerateScriptsDataTypes.SchemaAndData
        }));
        Assert.False(dropAndCreate.PrimaryOptions.ScriptDrops);
        Assert.True(dropAndCreate.PrimaryOptions.ScriptData);
        Assert.NotNull(dropAndCreate.DropOptions);
        Assert.True(dropAndCreate.DropOptions!.ScriptDrops);
        Assert.True(dropAndCreate.DropOptions.ScriptSchema);
        Assert.False(dropAndCreate.DropOptions.ScriptData);
    }

    [Fact]
    public void D35_ScriptStatisticsModesMapToStatisticsAndOptimizerData()
    {
        var baseAdvanced = GenerateScriptsAdvancedOptions.CreateDefault(GenerateScriptsSelectionMode.EntireDatabase);

        var none = GenerateScriptsOptionsMapper.ToSmo(CreateSnapshot(baseAdvanced with
        {
            ScriptStatistics = GenerateScriptsStatisticsMode.DoNotScriptStatistics
        }));
        Assert.False(none.PrimaryOptions.Statistics);
        Assert.False(none.PrimaryOptions.OptimizerData);

        var stats = GenerateScriptsOptionsMapper.ToSmo(CreateSnapshot(baseAdvanced with
        {
            ScriptStatistics = GenerateScriptsStatisticsMode.ScriptStatistics
        }));
        Assert.True(stats.PrimaryOptions.Statistics);
        Assert.False(stats.PrimaryOptions.OptimizerData);

        var histograms = GenerateScriptsOptionsMapper.ToSmo(CreateSnapshot(baseAdvanced with
        {
            ScriptStatistics = GenerateScriptsStatisticsMode.ScriptStatisticsAndHistograms
        }));
        Assert.True(histograms.PrimaryOptions.Statistics);
        Assert.True(histograms.PrimaryOptions.OptimizerData);
    }

    [Fact]
    public void D35_TypesOfDataToScriptMapsToScriptSchemaAndScriptData()
    {
        var baseAdvanced = GenerateScriptsAdvancedOptions.CreateDefault(GenerateScriptsSelectionMode.EntireDatabase);

        var schemaOnly = GenerateScriptsOptionsMapper.ToSmo(CreateSnapshot(baseAdvanced with
        {
            TypesOfDataToScript = GenerateScriptsDataTypes.SchemaOnly
        }));
        Assert.True(schemaOnly.PrimaryOptions.ScriptSchema);
        Assert.False(schemaOnly.PrimaryOptions.ScriptData);

        var dataOnly = GenerateScriptsOptionsMapper.ToSmo(CreateSnapshot(baseAdvanced with
        {
            TypesOfDataToScript = GenerateScriptsDataTypes.DataOnly
        }));
        Assert.False(dataOnly.PrimaryOptions.ScriptSchema);
        Assert.True(dataOnly.PrimaryOptions.ScriptData);

        var schemaAndData = GenerateScriptsOptionsMapper.ToSmo(CreateSnapshot(baseAdvanced with
        {
            TypesOfDataToScript = GenerateScriptsDataTypes.SchemaAndData
        }));
        Assert.True(schemaAndData.PrimaryOptions.ScriptSchema);
        Assert.True(schemaAndData.PrimaryOptions.ScriptData);
    }

    [Theory]
    [InlineData(GenerateScriptsDataTypes.SchemaOnly, true)]
    [InlineData(GenerateScriptsDataTypes.SchemaAndData, true)]
    [InlineData(GenerateScriptsDataTypes.DataOnly, false)]
    public void D38_DropPassUsesSchemaDropsOrDataDeletesAccordingToDataMode(
        GenerateScriptsDataTypes dataTypes,
        bool dropSchema)
    {
        var advanced = GenerateScriptsAdvancedOptions.CreateDefault(GenerateScriptsSelectionMode.EntireDatabase) with
        {
            TypesOfDataToScript = dataTypes,
            ScriptDropAndCreate = GenerateScriptsDropAndCreate.ScriptDrop
        };
        var drop = GenerateScriptsOptionsMapper.ToSmo(CreateSnapshot(advanced)).PrimaryOptions;
        var dropAndCreate = GenerateScriptsOptionsMapper.ToSmo(CreateSnapshot(advanced with
        {
            ScriptDropAndCreate = GenerateScriptsDropAndCreate.ScriptDropAndCreate
        })).DropOptions!;

        Assert.All(new[] { drop, dropAndCreate }, options =>
        {
            Assert.True(options.ScriptDrops);
            Assert.Equal(dropSchema, options.ScriptSchema);
            Assert.Equal(!dropSchema, options.ScriptData);
        });
    }

    [Fact]
    public void D35_FileTargetEncodingMapsToSmoAnsiFileAndEncoding()
    {
        var baseAdvanced = GenerateScriptsAdvancedOptions.CreateDefault(GenerateScriptsSelectionMode.EntireDatabase);

        var utf8 = GenerateScriptsOptionsMapper.ToSmo(CreateSnapshot(baseAdvanced, GenerateScriptsFileEncoding.Utf8));
        Assert.False(utf8.PrimaryOptions.AnsiFile);
        Assert.Equal(65001, utf8.PrimaryOptions.Encoding.CodePage);
        Assert.Equal(TextFileEncoding.Utf8, utf8.FileEncoding);

        var unicode = GenerateScriptsOptionsMapper.ToSmo(CreateSnapshot(baseAdvanced, GenerateScriptsFileEncoding.Unicode));
        Assert.False(unicode.PrimaryOptions.AnsiFile);
        Assert.Equal(1200, unicode.PrimaryOptions.Encoding.CodePage);
        Assert.Equal(TextFileEncoding.Utf16Le, unicode.FileEncoding);

        var ansi = GenerateScriptsOptionsMapper.ToSmo(CreateSnapshot(baseAdvanced, GenerateScriptsFileEncoding.Ansi));
        Assert.True(ansi.PrimaryOptions.AnsiFile);
        Assert.Equal(1252, ansi.PrimaryOptions.Encoding.CodePage);
        Assert.Equal(TextFileEncoding.Windows1252, ansi.FileEncoding);
    }

    [Fact]
    public void D35_EntireDatabaseVsSpecificObjectsDefaultsMapToSmo()
    {
        var entire = GenerateScriptsOptionsMapper.ToSmo(CreateSnapshot(
            GenerateScriptsAdvancedOptions.CreateDefault(GenerateScriptsSelectionMode.EntireDatabase)));
        Assert.True(entire.PrimaryOptions.WithDependencies);
        Assert.True(entire.PrimaryOptions.Indexes);
        Assert.False(entire.PrimaryOptions.ScriptBatchTerminator);
        Assert.False(entire.PrimaryOptions.ToFileOnly);

        var specific = GenerateScriptsOptionsMapper.ToSmo(CreateSnapshot(
            GenerateScriptsAdvancedOptions.CreateDefault(GenerateScriptsSelectionMode.SpecificObjects)));
        Assert.False(specific.PrimaryOptions.WithDependencies);
        Assert.False(specific.PrimaryOptions.Indexes);
    }

    private static GenerateScriptsOptionsSnapshot CreateSnapshot(
        GenerateScriptsAdvancedOptions advanced,
        GenerateScriptsFileEncoding encoding = GenerateScriptsFileEncoding.Utf8) =>
        new(
            Target: GenerateScriptsTargetKind.ScriptFile,
            FileMode: GenerateScriptsFileMode.SingleFile,
            OutputPath: "/tmp/script.sql",
            OverwriteExistingFile: true,
            Encoding: encoding,
            Advanced: advanced,
            SourceTarget: GenerateScriptsSourceTargetInfo.Default);
}
