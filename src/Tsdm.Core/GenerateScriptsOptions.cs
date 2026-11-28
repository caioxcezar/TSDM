using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace Tsdm.Core;

/// <summary>Output destination on the Generate Scripts Set Scripting Options page (DLG-009 §4, §5).
/// "Save as notebook" is intentionally omitted (DLG-009 #13, OQ-039).</summary>
public enum GenerateScriptsTargetKind
{
    ScriptFile,
    Clipboard,
    NewQueryWindow
}

/// <summary>File output granularity when <see cref="GenerateScriptsTargetKind.ScriptFile"/> is selected
/// (DLG-009 §4, §5).</summary>
public enum GenerateScriptsFileMode
{
    SingleFile,
    OneFilePerObject
}

/// <summary>Text encoding for generated script files (DLG-009 §5, §10).</summary>
public enum GenerateScriptsFileEncoding
{
    Utf8,
    Unicode,
    Ansi
}

/// <summary>DROP / CREATE scripting mode in Advanced Scripting Options (DLG-009 §5).</summary>
public enum GenerateScriptsDropAndCreate
{
    ScriptCreate,
    ScriptDrop,
    ScriptDropAndCreate
}

/// <summary>Statistics scripting mode in Advanced Scripting Options (DLG-009 §5).</summary>
public enum GenerateScriptsStatisticsMode
{
    DoNotScriptStatistics,
    ScriptStatistics,
    ScriptStatisticsAndHistograms
}

/// <summary>Schema / data scripting mode in Advanced Scripting Options (DLG-009 §5).</summary>
public enum GenerateScriptsDataTypes
{
    SchemaOnly,
    DataOnly,
    SchemaAndData
}

/// <summary>Read-only source server target metadata displayed in Advanced Scripting Options
/// (DLG-009 §5, OE-006 §7.7).</summary>
public sealed record GenerateScriptsSourceTargetInfo(
    string ServerVersion,
    string DatabaseEngineEdition,
    string DatabaseEngineType)
{
    public const string DefaultServerVersion = "SQL Server 2022";
    public const string DefaultDatabaseEngineEdition = "Microsoft SQL Server Standard Edition";
    public const string StandaloneEngineType = "Stand-alone instance";
    public const string CloudEngineType = "Cloud database";

    public static GenerateScriptsSourceTargetInfo Default { get; } = new(
        DefaultServerVersion,
        DefaultDatabaseEngineEdition,
        StandaloneEngineType);

    public static GenerateScriptsSourceTargetInfo FromServerFacts(ServerFacts? facts)
    {
        if (facts is null)
            return Default;

        var version = FormatServerVersion(facts.ProductVersion);
        var edition = !string.IsNullOrWhiteSpace(facts.Edition)
            ? FormatEdition(facts.Edition)
            : DefaultDatabaseEngineEdition;
        var engineType = facts.EngineEdition is 5 or 8
            ? CloudEngineType
            : StandaloneEngineType;

        return new GenerateScriptsSourceTargetInfo(version, edition, engineType);
    }

    internal static string FormatServerVersion(string? productVersion)
    {
        var major = ServerFacts.ParseEngineMajorVersion(productVersion);
        return major switch
        {
            17 => "SQL Server 2025",
            16 => "SQL Server 2022",
            15 => "SQL Server 2019",
            14 => "SQL Server 2017",
            > 17 => $"SQL Server ({major})",
            > 0 => $"SQL Server ({major})",
            _ => !string.IsNullOrWhiteSpace(productVersion)
                ? $"SQL Server {productVersion}"
                : DefaultServerVersion
        };
    }

    private static string FormatEdition(string edition)
    {
        var trimmed = edition.Trim();
        return trimmed.StartsWith("Microsoft SQL Server", StringComparison.OrdinalIgnoreCase)
            ? trimmed
            : $"Microsoft SQL Server {trimmed}";
    }
}

/// <summary>Advanced Scripting Options for the Generate Scripts wizard (DLG-009 §4, §5).
/// Defaults are wizard-specific and differ from DLG-010 Object Explorer ▸ Scripting.</summary>
public sealed record GenerateScriptsAdvancedOptions
{
    // General (DLG-009 §5)
    public bool AnsiPadding { get; init; }
    public bool AppendToFile { get; init; }
    public bool CheckForObjectExistence { get; init; }
    public bool ContinueScriptingOnError { get; init; }
    public bool ConvertUddtsToBaseTypes { get; init; }
    public bool GenerateScriptForDependentObjects { get; init; } = true;
    public bool IncludeDescriptiveHeaders { get; init; } = true;
    public bool IncludeScriptingParametersHeader { get; init; }
    public bool IncludeSystemConstraintNames { get; init; }
    public bool IncludeUnsupportedStatements { get; init; }
    public bool SchemaQualifyObjectNames { get; init; } = true;
    public bool ScriptBindings { get; init; }
    public bool ScriptCollation { get; init; }
    public bool ScriptDefaults { get; init; } = true;
    public GenerateScriptsDropAndCreate ScriptDropAndCreate { get; init; } = GenerateScriptsDropAndCreate.ScriptCreate;
    public bool ScriptExtendedProperties { get; init; } = true;
    public bool ScriptLogins { get; init; }
    public bool ScriptObjectLevelPermissions { get; init; }
    public bool ScriptOwner { get; init; }
    public GenerateScriptsStatisticsMode ScriptStatistics { get; init; } = GenerateScriptsStatisticsMode.DoNotScriptStatistics;
    public bool ScriptUseDatabase { get; init; } = true;
    public GenerateScriptsDataTypes TypesOfDataToScript { get; init; } = GenerateScriptsDataTypes.SchemaOnly;

    // Table/View Options (DLG-009 §5)
    public bool ScriptChangeTracking { get; init; }
    public bool ScriptCheckConstraints { get; init; } = true;
    public bool ScriptDataCompressionOptions { get; init; } = true;
    public bool ScriptForeignKeys { get; init; } = true;
    public bool ScriptFullTextIndexes { get; init; }
    public bool ScriptIndexes { get; init; } = true;
    public bool ScriptPrimaryKeys { get; init; } = true;
    public bool ScriptTriggers { get; init; }
    public bool ScriptUniqueKeys { get; init; } = true;
    public bool ScriptXmlCompressionOptions { get; init; } = true;

    public static GenerateScriptsAdvancedOptions CreateDefault(GenerateScriptsSelectionMode selectionMode) =>
        selectionMode == GenerateScriptsSelectionMode.EntireDatabase
            ? new GenerateScriptsAdvancedOptions
            {
                GenerateScriptForDependentObjects = true,
                ScriptIndexes = true
            }
            : new GenerateScriptsAdvancedOptions
            {
                GenerateScriptForDependentObjects = false,
                ScriptIndexes = false
            };
}

/// <summary>Immutable snapshot of Set Scripting Options and Advanced choices, preserved through Summary
/// and consumed by SMO generation and target writers (DLG-009 §4, §5, §7).</summary>
public sealed record GenerateScriptsOptionsSnapshot(
    GenerateScriptsTargetKind Target,
    GenerateScriptsFileMode FileMode,
    string OutputPath,
    bool OverwriteExistingFile,
    GenerateScriptsFileEncoding Encoding,
    GenerateScriptsAdvancedOptions Advanced,
    GenerateScriptsSourceTargetInfo SourceTarget)
{
    public TextFileEncoding GetTextFileEncoding() => Encoding switch
    {
        GenerateScriptsFileEncoding.Utf8 => TextFileEncoding.Utf8,
        GenerateScriptsFileEncoding.Unicode => TextFileEncoding.Utf16Le,
        GenerateScriptsFileEncoding.Ansi => TextFileEncoding.Windows1252,
        _ => TextFileEncoding.Utf8
    };
}

/// <summary>UI-independent state for the Generate Scripts Set Scripting Options page and Advanced
/// Scripting Options dialog (DLG-009 §4, §5, §7, §10).</summary>
public sealed class GenerateScriptsOptionsModel : INotifyPropertyChanged
{
    public const string DefaultScriptFileName = "script.sql";

    public const string GeneralCategoryId = "General";
    public const string TableViewCategoryId = "TableViewOptions";

    // Stable PropertyGrid entry IDs for all 25 General + 10 Table/View Options (DLG-009 §5).
    public const string OptionAnsiPadding = "AnsiPadding";
    public const string OptionAppendToFile = "AppendToFile";
    public const string OptionCheckForObjectExistence = "CheckForObjectExistence";
    public const string OptionContinueScriptingOnError = "ContinueScriptingOnError";
    public const string OptionConvertUddtsToBaseTypes = "ConvertUddtsToBaseTypes";
    public const string OptionGenerateScriptForDependentObjects = "GenerateScriptForDependentObjects";
    public const string OptionIncludeDescriptiveHeaders = "IncludeDescriptiveHeaders";
    public const string OptionIncludeScriptingParametersHeader = "IncludeScriptingParametersHeader";
    public const string OptionIncludeSystemConstraintNames = "IncludeSystemConstraintNames";
    public const string OptionIncludeUnsupportedStatements = "IncludeUnsupportedStatements";
    public const string OptionSchemaQualifyObjectNames = "SchemaQualifyObjectNames";
    public const string OptionScriptBindings = "ScriptBindings";
    public const string OptionScriptCollation = "ScriptCollation";
    public const string OptionScriptDefaults = "ScriptDefaults";
    public const string OptionScriptDropAndCreate = "ScriptDropAndCreate";
    public const string OptionScriptExtendedProperties = "ScriptExtendedProperties";
    public const string OptionScriptForServerVersion = "ScriptForServerVersion";
    public const string OptionScriptForDatabaseEngineEdition = "ScriptForDatabaseEngineEdition";
    public const string OptionScriptForDatabaseEngineType = "ScriptForDatabaseEngineType";
    public const string OptionScriptLogins = "ScriptLogins";
    public const string OptionScriptObjectLevelPermissions = "ScriptObjectLevelPermissions";
    public const string OptionScriptOwner = "ScriptOwner";
    public const string OptionScriptStatistics = "ScriptStatistics";
    public const string OptionScriptUseDatabase = "ScriptUseDatabase";
    public const string OptionTypesOfDataToScript = "TypesOfDataToScript";

    public const string OptionScriptChangeTracking = "ScriptChangeTracking";
    public const string OptionScriptCheckConstraints = "ScriptCheckConstraints";
    public const string OptionScriptDataCompressionOptions = "ScriptDataCompressionOptions";
    public const string OptionScriptForeignKeys = "ScriptForeignKeys";
    public const string OptionScriptFullTextIndexes = "ScriptFullTextIndexes";
    public const string OptionScriptIndexes = "ScriptIndexes";
    public const string OptionScriptPrimaryKeys = "ScriptPrimaryKeys";
    public const string OptionScriptTriggers = "ScriptTriggers";
    public const string OptionScriptUniqueKeys = "ScriptUniqueKeys";
    public const string OptionScriptXmlCompressionOptions = "ScriptXmlCompressionOptions";

    private GenerateScriptsTargetKind _target = GenerateScriptsTargetKind.ScriptFile;
    private GenerateScriptsFileMode _fileMode = GenerateScriptsFileMode.SingleFile;
    private string _singleFilePath;
    private string _directoryPath;
    private bool _overwriteExistingFile = true;
    private GenerateScriptsFileEncoding _encoding = GenerateScriptsFileEncoding.Utf8;
    private GenerateScriptsSelectionMode _selectionMode;
    private GenerateScriptsAdvancedOptions _advanced;
    private bool _advancedCustomized;

    public GenerateScriptsOptionsModel(
        GenerateScriptsSelectionMode selectionMode = GenerateScriptsSelectionMode.EntireDatabase,
        GenerateScriptsSourceTargetInfo? sourceTarget = null,
        string? defaultDocumentsDirectory = null)
    {
        _selectionMode = selectionMode;
        SourceTarget = sourceTarget ?? GenerateScriptsSourceTargetInfo.Default;
        var documentsDir = !string.IsNullOrWhiteSpace(defaultDocumentsDirectory)
            ? defaultDocumentsDirectory
            : ResolveDefaultDocumentsDirectory();
        _directoryPath = documentsDir;
        _singleFilePath = Path.Combine(documentsDir, DefaultScriptFileName);
        _advanced = GenerateScriptsAdvancedOptions.CreateDefault(selectionMode);
    }

    public GenerateScriptsSourceTargetInfo SourceTarget { get; }

    public GenerateScriptsSelectionMode SelectionMode => _selectionMode;

    public GenerateScriptsTargetKind Target
    {
        get => _target;
        set
        {
            if (_target == value)
                return;
            _target = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsFileTarget));
            OnPropertyChanged(nameof(CanProceed));
            OptionsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public bool IsFileTarget => _target == GenerateScriptsTargetKind.ScriptFile;

    public GenerateScriptsFileMode FileMode
    {
        get => _fileMode;
        set
        {
            if (_fileMode == value)
                return;
            _fileMode = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsOneFilePerObject));
            OnPropertyChanged(nameof(CurrentPath));
            OnPropertyChanged(nameof(CanProceed));
            OptionsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public bool IsOneFilePerObject => _fileMode == GenerateScriptsFileMode.OneFilePerObject;

    public string SingleFilePath
    {
        get => _singleFilePath;
        set
        {
            var next = value ?? string.Empty;
            if (string.Equals(_singleFilePath, next, StringComparison.Ordinal))
                return;
            _singleFilePath = next;
            OnPropertyChanged();
            if (_fileMode == GenerateScriptsFileMode.SingleFile)
            {
                OnPropertyChanged(nameof(CurrentPath));
                OnPropertyChanged(nameof(CanProceed));
            }
            OptionsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public string DirectoryPath
    {
        get => _directoryPath;
        set
        {
            var next = value ?? string.Empty;
            if (string.Equals(_directoryPath, next, StringComparison.Ordinal))
                return;
            _directoryPath = next;
            OnPropertyChanged();
            if (_fileMode == GenerateScriptsFileMode.OneFilePerObject)
            {
                OnPropertyChanged(nameof(CurrentPath));
                OnPropertyChanged(nameof(CanProceed));
            }
            OptionsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public string CurrentPath
    {
        get => _fileMode == GenerateScriptsFileMode.SingleFile ? _singleFilePath : _directoryPath;
        set
        {
            if (_fileMode == GenerateScriptsFileMode.SingleFile)
                SingleFilePath = value;
            else
                DirectoryPath = value;
        }
    }

    public bool OverwriteExistingFile
    {
        get => _overwriteExistingFile;
        set
        {
            if (_overwriteExistingFile == value)
                return;
            _overwriteExistingFile = value;
            OnPropertyChanged();
            OptionsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public GenerateScriptsFileEncoding Encoding
    {
        get => _encoding;
        set
        {
            if (_encoding == value)
                return;
            _encoding = value;
            OnPropertyChanged();
            OptionsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public GenerateScriptsAdvancedOptions Advanced
    {
        get => _advanced;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            _advancedCustomized = true;
            if (_advanced == value)
                return;
            _advanced = value;
            OnPropertyChanged();
            OptionsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public bool CanProceed =>
        _target != GenerateScriptsTargetKind.ScriptFile ||
        !string.IsNullOrWhiteSpace(CurrentPath);

    public event PropertyChangedEventHandler? PropertyChanged;
    public event EventHandler? OptionsChanged;

    /// <summary>Updates mode-dependent Advanced defaults (<c>Generate Script for Dependent Objects</c>
    /// and <c>Script Indexes</c>) when the user changes between EntireDatabase and SpecificObjects
    /// before explicitly saving Advanced options (DLG-009 §5).</summary>
    public void UpdateSelectionMode(GenerateScriptsSelectionMode mode)
    {
        if (_selectionMode == mode)
            return;

        _selectionMode = mode;
        OnPropertyChanged(nameof(SelectionMode));

        if (!_advancedCustomized)
        {
            var defaults = GenerateScriptsAdvancedOptions.CreateDefault(mode);
            if (_advanced != defaults)
            {
                _advanced = defaults;
                OnPropertyChanged(nameof(Advanced));
                OptionsChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    public GenerateScriptsOptionsSnapshot CreateSnapshot() =>
        new(
            _target,
            _fileMode,
            CurrentPath.Trim(),
            _overwriteExistingFile,
            _encoding,
            _advanced,
            SourceTarget);

    /// <summary>Builds the 25 General and 10 Table/View Options entries for the Advanced Scripting
    /// Options <see cref="PropertyGridEntry"/> list (DLG-009 §4, §5).</summary>
    public IReadOnlyList<PropertyGridEntry> BuildAdvancedEntries(
        Func<string, string> localize,
        GenerateScriptsAdvancedOptions? source = null)
    {
        ArgumentNullException.ThrowIfNull(localize);
        var current = source ?? _advanced;
        var defaults = GenerateScriptsAdvancedOptions.CreateDefault(_selectionMode);

        var general = new PropertyCategory(GeneralCategoryId, localize("GenerateScriptsAdvCategoryGeneral"));
        var tableView = new PropertyCategory(TableViewCategoryId, localize("GenerateScriptsAdvCategoryTableView"));

        var dropAndCreateChoices = new PropertyChoice[]
        {
            new(nameof(GenerateScriptsDropAndCreate.ScriptCreate), localize("GenerateScriptsAdvDropCreate_Create")),
            new(nameof(GenerateScriptsDropAndCreate.ScriptDrop), localize("GenerateScriptsAdvDropCreate_Drop")),
            new(nameof(GenerateScriptsDropAndCreate.ScriptDropAndCreate), localize("GenerateScriptsAdvDropCreate_DropAndCreate"))
        };

        var statisticsChoices = new PropertyChoice[]
        {
            new(nameof(GenerateScriptsStatisticsMode.DoNotScriptStatistics), localize("GenerateScriptsAdvStats_None")),
            new(nameof(GenerateScriptsStatisticsMode.ScriptStatistics), localize("GenerateScriptsAdvStats_Statistics")),
            new(nameof(GenerateScriptsStatisticsMode.ScriptStatisticsAndHistograms), localize("GenerateScriptsAdvStats_Histograms"))
        };

        var dataTypeChoices = new PropertyChoice[]
        {
            new(nameof(GenerateScriptsDataTypes.SchemaOnly), localize("GenerateScriptsAdvDataTypes_SchemaOnly")),
            new(nameof(GenerateScriptsDataTypes.DataOnly), localize("GenerateScriptsAdvDataTypes_DataOnly")),
            new(nameof(GenerateScriptsDataTypes.SchemaAndData), localize("GenerateScriptsAdvDataTypes_SchemaAndData"))
        };

        PropertyGridEntry BoolEntry(string id, string labelKey, string descKey, PropertyCategory category, bool value, bool defaultValue) =>
            new(
                id,
                localize(labelKey),
                category,
                localize(descKey),
                FormatBool(value),
                PropertyEditorKind.Boolean,
                FormatBool(defaultValue));

        PropertyGridEntry ChoiceEntry(
            string id,
            string labelKey,
            string descKey,
            PropertyCategory category,
            string value,
            string defaultValue,
            IReadOnlyList<PropertyChoice> choices) =>
            new(
                id,
                localize(labelKey),
                category,
                localize(descKey),
                value,
                PropertyEditorKind.Choice,
                defaultValue,
                choices);

        PropertyGridEntry ReadOnlyEntry(string id, string labelKey, string descKey, PropertyCategory category, string value) =>
            new(
                id,
                localize(labelKey),
                category,
                localize(descKey),
                value,
                PropertyEditorKind.ReadOnly);

        return
        [
            // General (25 options, DLG-009 §5)
            BoolEntry(OptionAnsiPadding, "GenerateScriptsAdv_AnsiPadding", "GenerateScriptsAdvDesc_AnsiPadding", general, current.AnsiPadding, defaults.AnsiPadding),
            BoolEntry(OptionAppendToFile, "GenerateScriptsAdv_AppendToFile", "GenerateScriptsAdvDesc_AppendToFile", general, current.AppendToFile, defaults.AppendToFile),
            BoolEntry(OptionCheckForObjectExistence, "GenerateScriptsAdv_CheckForObjectExistence", "GenerateScriptsAdvDesc_CheckForObjectExistence", general, current.CheckForObjectExistence, defaults.CheckForObjectExistence),
            BoolEntry(OptionContinueScriptingOnError, "GenerateScriptsAdv_ContinueScriptingOnError", "GenerateScriptsAdvDesc_ContinueScriptingOnError", general, current.ContinueScriptingOnError, defaults.ContinueScriptingOnError),
            BoolEntry(OptionConvertUddtsToBaseTypes, "GenerateScriptsAdv_ConvertUddtsToBaseTypes", "GenerateScriptsAdvDesc_ConvertUddtsToBaseTypes", general, current.ConvertUddtsToBaseTypes, defaults.ConvertUddtsToBaseTypes),
            BoolEntry(OptionGenerateScriptForDependentObjects, "GenerateScriptsAdv_GenerateScriptForDependentObjects", "GenerateScriptsAdvDesc_GenerateScriptForDependentObjects", general, current.GenerateScriptForDependentObjects, defaults.GenerateScriptForDependentObjects),
            BoolEntry(OptionIncludeDescriptiveHeaders, "GenerateScriptsAdv_IncludeDescriptiveHeaders", "GenerateScriptsAdvDesc_IncludeDescriptiveHeaders", general, current.IncludeDescriptiveHeaders, defaults.IncludeDescriptiveHeaders),
            BoolEntry(OptionIncludeScriptingParametersHeader, "GenerateScriptsAdv_IncludeScriptingParametersHeader", "GenerateScriptsAdvDesc_IncludeScriptingParametersHeader", general, current.IncludeScriptingParametersHeader, defaults.IncludeScriptingParametersHeader),
            BoolEntry(OptionIncludeSystemConstraintNames, "GenerateScriptsAdv_IncludeSystemConstraintNames", "GenerateScriptsAdvDesc_IncludeSystemConstraintNames", general, current.IncludeSystemConstraintNames, defaults.IncludeSystemConstraintNames),
            BoolEntry(OptionIncludeUnsupportedStatements, "GenerateScriptsAdv_IncludeUnsupportedStatements", "GenerateScriptsAdvDesc_IncludeUnsupportedStatements", general, current.IncludeUnsupportedStatements, defaults.IncludeUnsupportedStatements),
            BoolEntry(OptionSchemaQualifyObjectNames, "GenerateScriptsAdv_SchemaQualifyObjectNames", "GenerateScriptsAdvDesc_SchemaQualifyObjectNames", general, current.SchemaQualifyObjectNames, defaults.SchemaQualifyObjectNames),
            BoolEntry(OptionScriptBindings, "GenerateScriptsAdv_ScriptBindings", "GenerateScriptsAdvDesc_ScriptBindings", general, current.ScriptBindings, defaults.ScriptBindings),
            BoolEntry(OptionScriptCollation, "GenerateScriptsAdv_ScriptCollation", "GenerateScriptsAdvDesc_ScriptCollation", general, current.ScriptCollation, defaults.ScriptCollation),
            BoolEntry(OptionScriptDefaults, "GenerateScriptsAdv_ScriptDefaults", "GenerateScriptsAdvDesc_ScriptDefaults", general, current.ScriptDefaults, defaults.ScriptDefaults),
            ChoiceEntry(OptionScriptDropAndCreate, "GenerateScriptsAdv_ScriptDropAndCreate", "GenerateScriptsAdvDesc_ScriptDropAndCreate", general, current.ScriptDropAndCreate.ToString(), defaults.ScriptDropAndCreate.ToString(), dropAndCreateChoices),
            BoolEntry(OptionScriptExtendedProperties, "GenerateScriptsAdv_ScriptExtendedProperties", "GenerateScriptsAdvDesc_ScriptExtendedProperties", general, current.ScriptExtendedProperties, defaults.ScriptExtendedProperties),
            ReadOnlyEntry(OptionScriptForServerVersion, "GenerateScriptsAdv_ScriptForServerVersion", "GenerateScriptsAdvDesc_ScriptForServerVersion", general, SourceTarget.ServerVersion),
            ReadOnlyEntry(OptionScriptForDatabaseEngineEdition, "GenerateScriptsAdv_ScriptForDatabaseEngineEdition", "GenerateScriptsAdvDesc_ScriptForDatabaseEngineEdition", general, SourceTarget.DatabaseEngineEdition),
            ReadOnlyEntry(OptionScriptForDatabaseEngineType, "GenerateScriptsAdv_ScriptForDatabaseEngineType", "GenerateScriptsAdvDesc_ScriptForDatabaseEngineType", general, SourceTarget.DatabaseEngineType),
            BoolEntry(OptionScriptLogins, "GenerateScriptsAdv_ScriptLogins", "GenerateScriptsAdvDesc_ScriptLogins", general, current.ScriptLogins, defaults.ScriptLogins),
            BoolEntry(OptionScriptObjectLevelPermissions, "GenerateScriptsAdv_ScriptObjectLevelPermissions", "GenerateScriptsAdvDesc_ScriptObjectLevelPermissions", general, current.ScriptObjectLevelPermissions, defaults.ScriptObjectLevelPermissions),
            BoolEntry(OptionScriptOwner, "GenerateScriptsAdv_ScriptOwner", "GenerateScriptsAdvDesc_ScriptOwner", general, current.ScriptOwner, defaults.ScriptOwner),
            ChoiceEntry(OptionScriptStatistics, "GenerateScriptsAdv_ScriptStatistics", "GenerateScriptsAdvDesc_ScriptStatistics", general, current.ScriptStatistics.ToString(), defaults.ScriptStatistics.ToString(), statisticsChoices),
            BoolEntry(OptionScriptUseDatabase, "GenerateScriptsAdv_ScriptUseDatabase", "GenerateScriptsAdvDesc_ScriptUseDatabase", general, current.ScriptUseDatabase, defaults.ScriptUseDatabase),
            ChoiceEntry(OptionTypesOfDataToScript, "GenerateScriptsAdv_TypesOfDataToScript", "GenerateScriptsAdvDesc_TypesOfDataToScript", general, current.TypesOfDataToScript.ToString(), defaults.TypesOfDataToScript.ToString(), dataTypeChoices),

            // Table/View Options (10 options, DLG-009 §5)
            BoolEntry(OptionScriptChangeTracking, "GenerateScriptsAdv_ScriptChangeTracking", "GenerateScriptsAdvDesc_ScriptChangeTracking", tableView, current.ScriptChangeTracking, defaults.ScriptChangeTracking),
            BoolEntry(OptionScriptCheckConstraints, "GenerateScriptsAdv_ScriptCheckConstraints", "GenerateScriptsAdvDesc_ScriptCheckConstraints", tableView, current.ScriptCheckConstraints, defaults.ScriptCheckConstraints),
            BoolEntry(OptionScriptDataCompressionOptions, "GenerateScriptsAdv_ScriptDataCompressionOptions", "GenerateScriptsAdvDesc_ScriptDataCompressionOptions", tableView, current.ScriptDataCompressionOptions, defaults.ScriptDataCompressionOptions),
            BoolEntry(OptionScriptForeignKeys, "GenerateScriptsAdv_ScriptForeignKeys", "GenerateScriptsAdvDesc_ScriptForeignKeys", tableView, current.ScriptForeignKeys, defaults.ScriptForeignKeys),
            BoolEntry(OptionScriptFullTextIndexes, "GenerateScriptsAdv_ScriptFullTextIndexes", "GenerateScriptsAdvDesc_ScriptFullTextIndexes", tableView, current.ScriptFullTextIndexes, defaults.ScriptFullTextIndexes),
            BoolEntry(OptionScriptIndexes, "GenerateScriptsAdv_ScriptIndexes", "GenerateScriptsAdvDesc_ScriptIndexes", tableView, current.ScriptIndexes, defaults.ScriptIndexes),
            BoolEntry(OptionScriptPrimaryKeys, "GenerateScriptsAdv_ScriptPrimaryKeys", "GenerateScriptsAdvDesc_ScriptPrimaryKeys", tableView, current.ScriptPrimaryKeys, defaults.ScriptPrimaryKeys),
            BoolEntry(OptionScriptTriggers, "GenerateScriptsAdv_ScriptTriggers", "GenerateScriptsAdvDesc_ScriptTriggers", tableView, current.ScriptTriggers, defaults.ScriptTriggers),
            BoolEntry(OptionScriptUniqueKeys, "GenerateScriptsAdv_ScriptUniqueKeys", "GenerateScriptsAdvDesc_ScriptUniqueKeys", tableView, current.ScriptUniqueKeys, defaults.ScriptUniqueKeys),
            BoolEntry(OptionScriptXmlCompressionOptions, "GenerateScriptsAdv_ScriptXmlCompressionOptions", "GenerateScriptsAdvDesc_ScriptXmlCompressionOptions", tableView, current.ScriptXmlCompressionOptions, defaults.ScriptXmlCompressionOptions)
        ];
    }

    /// <summary>Parses edited <see cref="PropertyGridEntry"/> values back into a
    /// <see cref="GenerateScriptsAdvancedOptions"/> record.</summary>
    public static GenerateScriptsAdvancedOptions FromAdvancedEntries(
        IEnumerable<PropertyGridEntry> entries,
        GenerateScriptsAdvancedOptions baseline)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(baseline);

        var values = entries.ToDictionary(e => e.Id, e => e.Value, StringComparer.Ordinal);

        bool ReadBool(string id, bool fallback) =>
            values.TryGetValue(id, out var raw) && bool.TryParse(raw, out var parsed)
                ? parsed
                : fallback;

        TEnum ReadEnum<TEnum>(string id, TEnum fallback) where TEnum : struct, Enum =>
            values.TryGetValue(id, out var raw) && Enum.TryParse<TEnum>(raw, ignoreCase: true, out var parsed)
                ? parsed
                : fallback;

        return baseline with
        {
            AnsiPadding = ReadBool(OptionAnsiPadding, baseline.AnsiPadding),
            AppendToFile = ReadBool(OptionAppendToFile, baseline.AppendToFile),
            CheckForObjectExistence = ReadBool(OptionCheckForObjectExistence, baseline.CheckForObjectExistence),
            ContinueScriptingOnError = ReadBool(OptionContinueScriptingOnError, baseline.ContinueScriptingOnError),
            ConvertUddtsToBaseTypes = ReadBool(OptionConvertUddtsToBaseTypes, baseline.ConvertUddtsToBaseTypes),
            GenerateScriptForDependentObjects = ReadBool(OptionGenerateScriptForDependentObjects, baseline.GenerateScriptForDependentObjects),
            IncludeDescriptiveHeaders = ReadBool(OptionIncludeDescriptiveHeaders, baseline.IncludeDescriptiveHeaders),
            IncludeScriptingParametersHeader = ReadBool(OptionIncludeScriptingParametersHeader, baseline.IncludeScriptingParametersHeader),
            IncludeSystemConstraintNames = ReadBool(OptionIncludeSystemConstraintNames, baseline.IncludeSystemConstraintNames),
            IncludeUnsupportedStatements = ReadBool(OptionIncludeUnsupportedStatements, baseline.IncludeUnsupportedStatements),
            SchemaQualifyObjectNames = ReadBool(OptionSchemaQualifyObjectNames, baseline.SchemaQualifyObjectNames),
            ScriptBindings = ReadBool(OptionScriptBindings, baseline.ScriptBindings),
            ScriptCollation = ReadBool(OptionScriptCollation, baseline.ScriptCollation),
            ScriptDefaults = ReadBool(OptionScriptDefaults, baseline.ScriptDefaults),
            ScriptDropAndCreate = ReadEnum(OptionScriptDropAndCreate, baseline.ScriptDropAndCreate),
            ScriptExtendedProperties = ReadBool(OptionScriptExtendedProperties, baseline.ScriptExtendedProperties),
            ScriptLogins = ReadBool(OptionScriptLogins, baseline.ScriptLogins),
            ScriptObjectLevelPermissions = ReadBool(OptionScriptObjectLevelPermissions, baseline.ScriptObjectLevelPermissions),
            ScriptOwner = ReadBool(OptionScriptOwner, baseline.ScriptOwner),
            ScriptStatistics = ReadEnum(OptionScriptStatistics, baseline.ScriptStatistics),
            ScriptUseDatabase = ReadBool(OptionScriptUseDatabase, baseline.ScriptUseDatabase),
            TypesOfDataToScript = ReadEnum(OptionTypesOfDataToScript, baseline.TypesOfDataToScript),
            ScriptChangeTracking = ReadBool(OptionScriptChangeTracking, baseline.ScriptChangeTracking),
            ScriptCheckConstraints = ReadBool(OptionScriptCheckConstraints, baseline.ScriptCheckConstraints),
            ScriptDataCompressionOptions = ReadBool(OptionScriptDataCompressionOptions, baseline.ScriptDataCompressionOptions),
            ScriptForeignKeys = ReadBool(OptionScriptForeignKeys, baseline.ScriptForeignKeys),
            ScriptFullTextIndexes = ReadBool(OptionScriptFullTextIndexes, baseline.ScriptFullTextIndexes),
            ScriptIndexes = ReadBool(OptionScriptIndexes, baseline.ScriptIndexes),
            ScriptPrimaryKeys = ReadBool(OptionScriptPrimaryKeys, baseline.ScriptPrimaryKeys),
            ScriptTriggers = ReadBool(OptionScriptTriggers, baseline.ScriptTriggers),
            ScriptUniqueKeys = ReadBool(OptionScriptUniqueKeys, baseline.ScriptUniqueKeys),
            ScriptXmlCompressionOptions = ReadBool(OptionScriptXmlCompressionOptions, baseline.ScriptXmlCompressionOptions)
        };
    }

    public static string FormatEntryDisplayValue(PropertyGridEntry entry, Func<string, string> localize)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(localize);

        if (entry.Editor == PropertyEditorKind.Boolean)
        {
            return string.Equals(entry.Value, "True", StringComparison.OrdinalIgnoreCase)
                ? localize("PropertyGridTrue")
                : localize("PropertyGridFalse");
        }

        if (entry.Editor == PropertyEditorKind.Choice)
        {
            foreach (var choice in entry.Choices)
            {
                if (string.Equals(choice.Value, entry.Value, StringComparison.Ordinal))
                    return choice.Label;
            }
        }

        return entry.Value;
    }

    public static string ResolveDefaultDocumentsDirectory()
    {
        var documents = Environment.GetFolderPath(
            Environment.SpecialFolder.MyDocuments,
            Environment.SpecialFolderOption.DoNotVerify);
        if (string.IsNullOrWhiteSpace(documents))
            documents = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Documents");
        return documents;
    }

    private static string FormatBool(bool value) => value ? "True" : "False";

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
