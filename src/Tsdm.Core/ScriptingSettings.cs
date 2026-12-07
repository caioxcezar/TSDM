namespace Tsdm.Core;

/// <summary>DLG-010 Object Explorer ▸ Scripting options with the captured 22.12 defaults
/// (OE-006 §7.2). Script As, Modify and the Script button read them through
/// <see cref="FromSettings"/>; the scripting layer maps them to SMO.</summary>
public sealed record ScriptingSettings
{
    public static ScriptingSettings Default { get; } = new();

    // General scripting options
    public bool DelimitStatements { get; init; } = true;
    public bool IncludeHeaders { get; init; } = true;
    public bool IncludeVarDecimal { get; init; }
    public bool IncludeScriptingParametersHeader { get; init; }
    public bool ScriptChangeTracking { get; init; }
    public bool ScriptFullTextCatalogs { get; init; }
    public bool ScriptUseDatabase { get; init; } = true;

    // Object scripting options
    public bool CheckObjectExistence { get; init; }
    public bool ScriptDependentObjects { get; init; }
    public bool SchemaQualify { get; init; } = true;
    public bool ScriptDataCompression { get; init; } = true;
    public bool ScriptExtendedProperties { get; init; } = true;
    public bool ScriptOwner { get; init; }
    public bool ScriptPermissions { get; init; }
    public bool ScriptXmlCompression { get; init; } = true;

    // Table and view options
    public bool ConvertUserDefinedTypesToBaseTypes { get; init; }
    public bool GenerateAnsiPadding { get; init; }
    public bool IncludeCollation { get; init; }
    public bool IncludeDriSystemNames { get; init; }
    public bool IncludeIdentity { get; init; } = true;
    public bool SchemaQualifyForeignKeyReferences { get; init; } = true;
    public bool ScriptBoundDefaultsAndRules { get; init; }
    public bool ScriptCheckConstraints { get; init; } = true;
    public bool ScriptDefaults { get; init; } = true;
    public bool ScriptFileGroups { get; init; } = true;
    public bool ScriptForeignKeys { get; init; } = true;
    public bool ScriptFullTextIndexes { get; init; }
    public bool ScriptIndexes { get; init; }
    public bool ScriptPartitionSchemes { get; init; } = true;
    public bool ScriptPrimaryKeys { get; init; } = true;
    public bool ScriptStatistics { get; init; }
    public bool ScriptTriggers { get; init; }
    public bool ScriptUniqueKeys { get; init; } = true;
    public bool ScriptViewColumns { get; init; } = true;

    /// <summary>Version options ▸ Match script settings to source. Fixed to true in TSDM
    /// (OE-006 §7.7), so it has no setting key.</summary>
    public bool MatchSourceVersion => true;

    /// <summary>The batch separator written between batches when <see cref="DelimitStatements"/>
    /// is on, sourced from Query Execution ▸ Batch separator (QE-008, default <c>GO</c>).</summary>
    public string BatchSeparator { get; init; } = BatchSplitter.DefaultSeparator;

    /// <summary>The settings.json key prefix for every option above.</summary>
    public const string KeyPrefix = "objectExplorer.scripting.";

    private static readonly (string Name, Func<ScriptingSettings, bool> Get, Func<ScriptingSettings, bool, ScriptingSettings> With)[] Options =
    [
        ("delimitStatements", p => p.DelimitStatements, (p, v) => p with { DelimitStatements = v }),
        ("includeHeaders", p => p.IncludeHeaders, (p, v) => p with { IncludeHeaders = v }),
        ("includeVarDecimal", p => p.IncludeVarDecimal, (p, v) => p with { IncludeVarDecimal = v }),
        ("includeScriptingParametersHeader", p => p.IncludeScriptingParametersHeader, (p, v) => p with { IncludeScriptingParametersHeader = v }),
        ("scriptChangeTracking", p => p.ScriptChangeTracking, (p, v) => p with { ScriptChangeTracking = v }),
        ("scriptFullTextCatalogs", p => p.ScriptFullTextCatalogs, (p, v) => p with { ScriptFullTextCatalogs = v }),
        ("scriptUseDatabase", p => p.ScriptUseDatabase, (p, v) => p with { ScriptUseDatabase = v }),
        ("checkObjectExistence", p => p.CheckObjectExistence, (p, v) => p with { CheckObjectExistence = v }),
        ("scriptDependentObjects", p => p.ScriptDependentObjects, (p, v) => p with { ScriptDependentObjects = v }),
        ("schemaQualify", p => p.SchemaQualify, (p, v) => p with { SchemaQualify = v }),
        ("scriptDataCompression", p => p.ScriptDataCompression, (p, v) => p with { ScriptDataCompression = v }),
        ("scriptExtendedProperties", p => p.ScriptExtendedProperties, (p, v) => p with { ScriptExtendedProperties = v }),
        ("scriptOwner", p => p.ScriptOwner, (p, v) => p with { ScriptOwner = v }),
        ("scriptPermissions", p => p.ScriptPermissions, (p, v) => p with { ScriptPermissions = v }),
        ("scriptXmlCompression", p => p.ScriptXmlCompression, (p, v) => p with { ScriptXmlCompression = v }),
        ("convertUserDefinedTypesToBaseTypes", p => p.ConvertUserDefinedTypesToBaseTypes, (p, v) => p with { ConvertUserDefinedTypesToBaseTypes = v }),
        ("generateAnsiPadding", p => p.GenerateAnsiPadding, (p, v) => p with { GenerateAnsiPadding = v }),
        ("includeCollation", p => p.IncludeCollation, (p, v) => p with { IncludeCollation = v }),
        ("includeDriSystemNames", p => p.IncludeDriSystemNames, (p, v) => p with { IncludeDriSystemNames = v }),
        ("includeIdentity", p => p.IncludeIdentity, (p, v) => p with { IncludeIdentity = v }),
        ("schemaQualifyForeignKeyReferences", p => p.SchemaQualifyForeignKeyReferences, (p, v) => p with { SchemaQualifyForeignKeyReferences = v }),
        ("scriptBoundDefaultsAndRules", p => p.ScriptBoundDefaultsAndRules, (p, v) => p with { ScriptBoundDefaultsAndRules = v }),
        ("scriptCheckConstraints", p => p.ScriptCheckConstraints, (p, v) => p with { ScriptCheckConstraints = v }),
        ("scriptDefaults", p => p.ScriptDefaults, (p, v) => p with { ScriptDefaults = v }),
        ("scriptFileGroups", p => p.ScriptFileGroups, (p, v) => p with { ScriptFileGroups = v }),
        ("scriptForeignKeys", p => p.ScriptForeignKeys, (p, v) => p with { ScriptForeignKeys = v }),
        ("scriptFullTextIndexes", p => p.ScriptFullTextIndexes, (p, v) => p with { ScriptFullTextIndexes = v }),
        ("scriptIndexes", p => p.ScriptIndexes, (p, v) => p with { ScriptIndexes = v }),
        ("scriptPartitionSchemes", p => p.ScriptPartitionSchemes, (p, v) => p with { ScriptPartitionSchemes = v }),
        ("scriptPrimaryKeys", p => p.ScriptPrimaryKeys, (p, v) => p with { ScriptPrimaryKeys = v }),
        ("scriptStatistics", p => p.ScriptStatistics, (p, v) => p with { ScriptStatistics = v }),
        ("scriptTriggers", p => p.ScriptTriggers, (p, v) => p with { ScriptTriggers = v }),
        ("scriptUniqueKeys", p => p.ScriptUniqueKeys, (p, v) => p with { ScriptUniqueKeys = v }),
        ("scriptViewColumns", p => p.ScriptViewColumns, (p, v) => p with { ScriptViewColumns = v })
    ];

    /// <summary>One boolean setting per option, keyed <c>objectExplorer.scripting.&lt;name&gt;</c>,
    /// with the captured default.</summary>
    public static IReadOnlyList<Setting<bool>> Settings { get; } =
        Array.ConvertAll(Options, o => new Setting<bool>(KeyPrefix + o.Name, o.Get(Default)));

    private static readonly Dictionary<string, Setting<bool>> SettingsByName =
        Options.Select((option, index) => (option.Name, Setting: Settings[index]))
            .ToDictionary(pair => pair.Name, pair => pair.Setting, StringComparer.Ordinal);

    /// <summary>Returns the <see cref="Setting{T}"/> for the given option suffix name.</summary>
    public static Setting<bool> SettingFor(string name) => SettingsByName[name];

    public static ScriptingSettings FromSettings(SettingsStore? settings)
    {
        if (settings == null)
            return Default;

        var preferences = Default;
        for (int i = 0; i < Options.Length; i++)
            preferences = Options[i].With(preferences, settings.Get(Settings[i]));

        var batchSeparator = settings.Get(SettingsStore.QueryExecutionBatchSeparator);
        if (!string.IsNullOrWhiteSpace(batchSeparator))
            preferences = preferences with { BatchSeparator = batchSeparator.Trim() };

        return preferences;
    }

    /// <summary>Writes every option that differs from the stored value (the Options page uses this).</summary>
    public void Save(SettingsStore settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        for (int i = 0; i < Options.Length; i++)
        {
            bool value = Options[i].Get(this);
            if (settings.Get(Settings[i]) != value)
                settings.Set(Settings[i], value);
        }
    }
}
