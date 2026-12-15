using Microsoft.SqlServer.Management.Smo;
using Tsdm.Core;

namespace Tsdm.Scripting;

/// <summary>Translated SMO scripting configuration produced from a Generate Scripts wizard
/// <see cref="GenerateScriptsOptionsSnapshot"/> (DLG-009 §4, §5, §7).</summary>
public sealed record GenerateScriptsSmoConfiguration(
    ScriptingOptions PrimaryOptions,
    ScriptingOptions? DropOptions,
    GenerateScriptsTargetKind Target,
    GenerateScriptsFileMode FileMode,
    string OutputPath,
    bool OverwriteExistingFile,
    bool AppendToFile,
    TextFileEncoding FileEncoding,
    bool ContinueScriptingOnError,
    bool IncludeUnsupportedStatements,
    bool ScriptLogins,
    GenerateScriptsDropAndCreate DropAndCreate,
    GenerateScriptsStatisticsMode StatisticsMode,
    GenerateScriptsDataTypes DataTypes);

/// <summary>Translates Generate Scripts Set Scripting Options and Advanced Scripting Options choices
/// into SMO <see cref="ScriptingOptions"/> (DLG-009 §4, §5, §7; OE-006 §7.7).</summary>
public static class GenerateScriptsOptionsMapper
{
    /// <summary>Builds a <see cref="GenerateScriptsSmoConfiguration"/> from <paramref name="snapshot"/>.
    /// When <paramref name="source"/> is provided, SMO targets the source server's version, edition,
    /// and engine type (OE-006 §7.7).</summary>
    public static GenerateScriptsSmoConfiguration ToSmo(
        GenerateScriptsOptionsSnapshot snapshot,
        Server? source = null)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        var advanced = snapshot.Advanced;
        var primary = CreateBaseOptions(snapshot, source);
        ScriptingOptions? dropOptions = null;

        switch (advanced.ScriptDropAndCreate)
        {
            case GenerateScriptsDropAndCreate.ScriptCreate:
                primary.ScriptDrops = false;
                primary.ScriptForCreateDrop = false;
                break;

            case GenerateScriptsDropAndCreate.ScriptDrop:
                primary.ScriptDrops = true;
                primary.ScriptForCreateDrop = false;
                primary.ScriptData = !primary.ScriptSchema;
                break;

            case GenerateScriptsDropAndCreate.ScriptDropAndCreate:
                primary.ScriptDrops = false;
                primary.ScriptForCreateDrop = false;
                dropOptions = CreateBaseOptions(snapshot, source);
                dropOptions.ScriptDrops = true;
                dropOptions.ScriptForCreateDrop = false;
                dropOptions.ScriptData = !dropOptions.ScriptSchema;
                break;
        }

        return new GenerateScriptsSmoConfiguration(
            PrimaryOptions: primary,
            DropOptions: dropOptions,
            Target: snapshot.Target,
            FileMode: snapshot.FileMode,
            OutputPath: snapshot.OutputPath,
            OverwriteExistingFile: snapshot.OverwriteExistingFile,
            AppendToFile: advanced.AppendToFile,
            FileEncoding: snapshot.GetTextFileEncoding(),
            ContinueScriptingOnError: advanced.ContinueScriptingOnError,
            IncludeUnsupportedStatements: advanced.IncludeUnsupportedStatements,
            ScriptLogins: advanced.ScriptLogins,
            DropAndCreate: advanced.ScriptDropAndCreate,
            StatisticsMode: advanced.ScriptStatistics,
            DataTypes: advanced.TypesOfDataToScript);
    }

    private static ScriptingOptions CreateBaseOptions(
        GenerateScriptsOptionsSnapshot snapshot,
        Server? source)
    {
        var options = source is not null
            ? new ScriptingOptions(source)
            : new ScriptingOptions();

        var advanced = snapshot.Advanced;

        // General options (DLG-009 §5)
        options.AnsiPadding = advanced.AnsiPadding;
        options.AppendToFile = advanced.AppendToFile;
        options.IncludeIfNotExists = advanced.CheckForObjectExistence;
        options.ContinueScriptingOnError = advanced.ContinueScriptingOnError;
        options.ConvertUserDefinedDataTypesToBaseType = advanced.ConvertUddtsToBaseTypes;
        options.WithDependencies = advanced.GenerateScriptForDependentObjects;
        options.IncludeHeaders = advanced.IncludeDescriptiveHeaders;
        options.IncludeScriptingParametersHeader = advanced.IncludeScriptingParametersHeader;
        options.DriIncludeSystemNames = advanced.IncludeSystemConstraintNames;
        options.SchemaQualify = advanced.SchemaQualifyObjectNames;
        options.SchemaQualifyForeignKeysReferences = advanced.SchemaQualifyObjectNames;
        options.Bindings = advanced.ScriptBindings;
        options.NoCollation = !advanced.ScriptCollation;
        options.DriDefaults = advanced.ScriptDefaults;
        options.ExtendedProperties = advanced.ScriptExtendedProperties;
        options.LoginSid = advanced.ScriptLogins;
        options.Permissions = advanced.ScriptObjectLevelPermissions;
        options.IncludeDatabaseRoleMemberships = true;
        options.ScriptOwner = advanced.ScriptOwner;
        options.Statistics = advanced.ScriptStatistics != GenerateScriptsStatisticsMode.DoNotScriptStatistics;
        options.OptimizerData = advanced.ScriptStatistics == GenerateScriptsStatisticsMode.ScriptStatisticsAndHistograms;
        options.IncludeDatabaseContext = advanced.ScriptUseDatabase;
        options.ScriptSchema = advanced.TypesOfDataToScript is GenerateScriptsDataTypes.SchemaOnly or GenerateScriptsDataTypes.SchemaAndData;
        options.ScriptData = advanced.TypesOfDataToScript is GenerateScriptsDataTypes.DataOnly or GenerateScriptsDataTypes.SchemaAndData;

        // Table/View Options (DLG-009 §5)
        options.ChangeTracking = advanced.ScriptChangeTracking;
        options.DriChecks = advanced.ScriptCheckConstraints;
        options.ScriptDataCompression = advanced.ScriptDataCompressionOptions;
        options.DriForeignKeys = advanced.ScriptForeignKeys;
        options.FullTextIndexes = advanced.ScriptFullTextIndexes;
        options.Indexes = advanced.ScriptIndexes;
        options.DriPrimaryKey = advanced.ScriptPrimaryKeys;
        options.Triggers = advanced.ScriptTriggers;
        options.DriUniqueKeys = advanced.ScriptUniqueKeys;
        options.ScriptXmlCompression = advanced.ScriptXmlCompressionOptions;

        // Output encoding & batch terminator (DLG-009 §5, §10; D-36/D-37 handle batch separators & file writing)
        // Resolve encoding first so TextFileEncoding's static constructor registers CodePagesEncodingProvider
        // before SMO's AnsiFile setter looks up code page 1252.
        var fileEncoding = snapshot.GetTextFileEncoding().CreateEncoding();
        options.AnsiFile = snapshot.Encoding == GenerateScriptsFileEncoding.Ansi;
        options.Encoding = fileEncoding;
        options.ToFileOnly = false;
        options.ScriptBatchTerminator = false;

        return options;
    }
}
