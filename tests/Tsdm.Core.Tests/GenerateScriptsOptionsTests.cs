using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class GenerateScriptsOptionsTests
{
    [Fact]
    public void DLG009_5_SetScriptingOptionsDefaultsAndValidation()
    {
        var model = new GenerateScriptsOptionsModel(
            GenerateScriptsSelectionMode.EntireDatabase,
            defaultDocumentsDirectory: "/home/tester/Documents");

        Assert.Equal(GenerateScriptsTargetKind.ScriptFile, model.Target);
        Assert.Equal(GenerateScriptsFileMode.SingleFile, model.FileMode);
        Assert.Equal(Path.Combine("/home/tester/Documents", "script.sql"), model.CurrentPath);
        Assert.True(model.OverwriteExistingFile);
        Assert.Equal(GenerateScriptsFileEncoding.Utf8, model.Encoding);
        Assert.True(model.CanProceed);

        // Switching to per-object uses the directory path.
        model.FileMode = GenerateScriptsFileMode.OneFilePerObject;
        Assert.Equal("/home/tester/Documents", model.CurrentPath);
        Assert.True(model.CanProceed);

        // Blank path disables Next for file target, but not for clipboard or new query window.
        model.CurrentPath = "   ";
        Assert.False(model.CanProceed);

        model.Target = GenerateScriptsTargetKind.Clipboard;
        Assert.True(model.CanProceed);

        model.Target = GenerateScriptsTargetKind.NewQueryWindow;
        Assert.True(model.CanProceed);

        // DLG-009 #13: Only three targets exist; no Notebook target.
        Assert.Equal(
            [GenerateScriptsTargetKind.ScriptFile, GenerateScriptsTargetKind.Clipboard, GenerateScriptsTargetKind.NewQueryWindow],
            Enum.GetValues<GenerateScriptsTargetKind>());
    }

    [Fact]
    public void DLG009_6_AdvancedDefaultsDifferBetweenEntireDatabaseAndSpecificObjects()
    {
        var entire = GenerateScriptsAdvancedOptions.CreateDefault(GenerateScriptsSelectionMode.EntireDatabase);
        Assert.False(entire.AnsiPadding);
        Assert.False(entire.AppendToFile);
        Assert.False(entire.CheckForObjectExistence);
        Assert.False(entire.ContinueScriptingOnError);
        Assert.False(entire.ConvertUddtsToBaseTypes);
        Assert.True(entire.GenerateScriptForDependentObjects);
        Assert.True(entire.IncludeDescriptiveHeaders);
        Assert.False(entire.IncludeScriptingParametersHeader);
        Assert.False(entire.IncludeSystemConstraintNames);
        Assert.False(entire.IncludeUnsupportedStatements);
        Assert.True(entire.SchemaQualifyObjectNames);
        Assert.False(entire.ScriptBindings);
        Assert.False(entire.ScriptCollation);
        Assert.True(entire.ScriptDefaults);
        Assert.Equal(GenerateScriptsDropAndCreate.ScriptCreate, entire.ScriptDropAndCreate);
        Assert.True(entire.ScriptExtendedProperties);
        Assert.False(entire.ScriptLogins);
        Assert.False(entire.ScriptObjectLevelPermissions);
        Assert.False(entire.ScriptOwner);
        Assert.Equal(GenerateScriptsStatisticsMode.DoNotScriptStatistics, entire.ScriptStatistics);
        Assert.True(entire.ScriptUseDatabase);
        Assert.Equal(GenerateScriptsDataTypes.SchemaOnly, entire.TypesOfDataToScript);

        Assert.False(entire.ScriptChangeTracking);
        Assert.True(entire.ScriptCheckConstraints);
        Assert.True(entire.ScriptDataCompressionOptions);
        Assert.True(entire.ScriptForeignKeys);
        Assert.False(entire.ScriptFullTextIndexes);
        Assert.True(entire.ScriptIndexes);
        Assert.True(entire.ScriptPrimaryKeys);
        Assert.False(entire.ScriptTriggers);
        Assert.True(entire.ScriptUniqueKeys);
        Assert.True(entire.ScriptXmlCompressionOptions);

        var specific = GenerateScriptsAdvancedOptions.CreateDefault(GenerateScriptsSelectionMode.SpecificObjects);
        Assert.False(specific.GenerateScriptForDependentObjects);
        Assert.False(specific.ScriptIndexes);

        // Model updates mode-dependent defaults until the user customizes Advanced options.
        var model = new GenerateScriptsOptionsModel(GenerateScriptsSelectionMode.EntireDatabase);
        Assert.True(model.Advanced.GenerateScriptForDependentObjects);
        Assert.True(model.Advanced.ScriptIndexes);

        model.UpdateSelectionMode(GenerateScriptsSelectionMode.SpecificObjects);
        Assert.False(model.Advanced.GenerateScriptForDependentObjects);
        Assert.False(model.Advanced.ScriptIndexes);

        model.Advanced = model.Advanced with { ScriptIndexes = true, ScriptTriggers = true };
        model.UpdateSelectionMode(GenerateScriptsSelectionMode.EntireDatabase);
        Assert.False(model.Advanced.GenerateScriptForDependentObjects);
        Assert.True(model.Advanced.ScriptIndexes);
        Assert.True(model.Advanced.ScriptTriggers);
    }

    [Fact]
    public void DLG009_6_BuildAdvancedEntriesAndRoundTrip()
    {
        var model = new GenerateScriptsOptionsModel(
            GenerateScriptsSelectionMode.EntireDatabase,
            new GenerateScriptsSourceTargetInfo("SQL Server 2025", "Microsoft SQL Server Developer Edition", "Stand-alone instance"));

        var entries = model.BuildAdvancedEntries(key => key);

        var generalEntries = entries.Where(e => e.Category.Id == GenerateScriptsOptionsModel.GeneralCategoryId).ToArray();
        var tableViewEntries = entries.Where(e => e.Category.Id == GenerateScriptsOptionsModel.TableViewCategoryId).ToArray();
        Assert.Equal(25, generalEntries.Length);
        Assert.Equal(10, tableViewEntries.Length);

        // The three target server rows are read-only (OE-006 §7.7).
        Assert.Equal(PropertyEditorKind.ReadOnly, entries.Single(e => e.Id == GenerateScriptsOptionsModel.OptionScriptForServerVersion).Editor);
        Assert.Equal(PropertyEditorKind.ReadOnly, entries.Single(e => e.Id == GenerateScriptsOptionsModel.OptionScriptForDatabaseEngineEdition).Editor);
        Assert.Equal(PropertyEditorKind.ReadOnly, entries.Single(e => e.Id == GenerateScriptsOptionsModel.OptionScriptForDatabaseEngineType).Editor);
        Assert.Equal("SQL Server 2025", entries.Single(e => e.Id == GenerateScriptsOptionsModel.OptionScriptForServerVersion).Value);

        // Edit several General and Table/View entries and round-trip.
        entries.Single(e => e.Id == GenerateScriptsOptionsModel.OptionAnsiPadding).Value = "True";
        entries.Single(e => e.Id == GenerateScriptsOptionsModel.OptionContinueScriptingOnError).Value = "True";
        entries.Single(e => e.Id == GenerateScriptsOptionsModel.OptionScriptDropAndCreate).Value = nameof(GenerateScriptsDropAndCreate.ScriptDropAndCreate);
        entries.Single(e => e.Id == GenerateScriptsOptionsModel.OptionScriptStatistics).Value = nameof(GenerateScriptsStatisticsMode.ScriptStatisticsAndHistograms);
        entries.Single(e => e.Id == GenerateScriptsOptionsModel.OptionTypesOfDataToScript).Value = nameof(GenerateScriptsDataTypes.SchemaAndData);
        entries.Single(e => e.Id == GenerateScriptsOptionsModel.OptionScriptTriggers).Value = "True";
        entries.Single(e => e.Id == GenerateScriptsOptionsModel.OptionScriptForeignKeys).Value = "False";

        var parsed = GenerateScriptsOptionsModel.FromAdvancedEntries(entries, model.Advanced);
        Assert.True(parsed.AnsiPadding);
        Assert.True(parsed.ContinueScriptingOnError);
        Assert.Equal(GenerateScriptsDropAndCreate.ScriptDropAndCreate, parsed.ScriptDropAndCreate);
        Assert.Equal(GenerateScriptsStatisticsMode.ScriptStatisticsAndHistograms, parsed.ScriptStatistics);
        Assert.Equal(GenerateScriptsDataTypes.SchemaAndData, parsed.TypesOfDataToScript);
        Assert.True(parsed.ScriptTriggers);
        Assert.False(parsed.ScriptForeignKeys);
    }

    [Fact]
    public void DLG009_6_SourceTargetInfoFormatsServerFacts()
    {
        var sql2025 = GenerateScriptsSourceTargetInfo.FromServerFacts(
            new ServerFacts("srv", "17.0.1000.7", "sa", Edition: "Developer Edition", EngineEdition: 3));
        Assert.Equal("SQL Server 2025", sql2025.ServerVersion);
        Assert.Equal("Microsoft SQL Server Developer Edition", sql2025.DatabaseEngineEdition);
        Assert.Equal("Stand-alone instance", sql2025.DatabaseEngineType);

        var sql2017 = GenerateScriptsSourceTargetInfo.FromServerFacts(
            new ServerFacts("srv", "14.0.3456.2", "sa", Edition: "Microsoft SQL Server Standard Edition", EngineEdition: 2));
        Assert.Equal("SQL Server 2017", sql2017.ServerVersion);
        Assert.Equal("Microsoft SQL Server Standard Edition", sql2017.DatabaseEngineEdition);
        Assert.Equal("Stand-alone instance", sql2017.DatabaseEngineType);

        var cloud = GenerateScriptsSourceTargetInfo.FromServerFacts(
            new ServerFacts("srv", "16.0.4135.4", "sa", Edition: "SQL Azure", EngineEdition: 5));
        Assert.Equal("SQL Server 2022", cloud.ServerVersion);
        Assert.Equal("Cloud database", cloud.DatabaseEngineType);
    }
}
