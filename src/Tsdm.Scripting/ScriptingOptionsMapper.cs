using Microsoft.SqlServer.Management.Smo;
using Tsdm.Core;

namespace Tsdm.Scripting;

/// <summary>Translates DLG-010 Object Explorer ▸ Scripting options into SMO options (OE-006 §7.2).</summary>
public static class ScriptingOptionsMapper
{
    /// <summary>Builds SMO options for <paramref name="settings"/>. Batch separators are left to
    /// <see cref="ScriptAssembler"/>. When <paramref name="source"/> is given, the target engine
    /// version, edition and type match it (Match script settings to source, fixed on in TSDM).</summary>
    public static ScriptingOptions ToSmo(ScriptingSettings settings, Server? source = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        // The SqlSmoObject constructor targets the source's version, edition and engine type.
        var options = source != null && settings.MatchSourceVersion
            ? new ScriptingOptions(source)
            : new ScriptingOptions();
        Apply(settings, options);
        return options;
    }

    /// <summary>Builds SMO options for DROP scripts from <paramref name="settings"/>.</summary>
    public static ScriptingOptions ToSmoDrop(ScriptingSettings settings, Server? source = null)
    {
        var options = ToSmo(settings, source);
        options.ScriptDrops = true;
        return options;
    }

    /// <summary>Builds SMO options for ALTER scripts on SQL modules (OE-006 §7.5, §7.6, §9).
    /// When <paramref name="forModify"/> is true, "Check for object existence" is cleared so
    /// Modify targets in-place editing without existence guards or DROP statements.</summary>
    public static ScriptingOptions ToSmoAlter(
        ScriptingSettings settings,
        Server? source = null,
        bool forModify = false)
    {
        var options = ToSmo(settings, source);
        options.ScriptForAlter = true;
        if (forModify)
            options.IncludeIfNotExists = false;
        return options;
    }

    /// <summary>Builds SMO options for CREATE OR ALTER scripts on SQL modules (OE-006 §5).</summary>
    public static ScriptingOptions ToSmoCreateOrAlter(ScriptingSettings settings, Server? source = null)
    {
        var options = ToSmo(settings, source);
        options.ScriptForCreateOrAlter = true;
        return options;
    }

    private static void Apply(ScriptingSettings settings, ScriptingOptions options)
    {
        // General scripting options
        options.IncludeHeaders = settings.IncludeHeaders;
        options.NoVardecimal = !settings.IncludeVarDecimal;
        options.IncludeScriptingParametersHeader = settings.IncludeScriptingParametersHeader;
        options.ChangeTracking = settings.ScriptChangeTracking;
        options.FullTextCatalogs = settings.ScriptFullTextCatalogs;
        options.IncludeDatabaseContext = settings.ScriptUseDatabase;

        // Object scripting options
        options.IncludeIfNotExists = settings.CheckObjectExistence;
        options.WithDependencies = settings.ScriptDependentObjects;
        options.SchemaQualify = settings.SchemaQualify;
        options.ScriptDataCompression = settings.ScriptDataCompression;
        options.ExtendedProperties = settings.ScriptExtendedProperties;
        options.ScriptOwner = settings.ScriptOwner;
        options.Permissions = settings.ScriptPermissions;
        options.IncludeDatabaseRoleMemberships = true;
        options.ScriptXmlCompression = settings.ScriptXmlCompression;

        // Table and view options
        options.ConvertUserDefinedDataTypesToBaseType = settings.ConvertUserDefinedTypesToBaseTypes;
        options.AnsiPadding = settings.GenerateAnsiPadding;
        options.NoCollation = !settings.IncludeCollation;
        options.DriIncludeSystemNames = settings.IncludeDriSystemNames;
        options.NoIdentities = !settings.IncludeIdentity;
        options.SchemaQualifyForeignKeysReferences = settings.SchemaQualifyForeignKeyReferences;
        options.Bindings = settings.ScriptBoundDefaultsAndRules;
        options.DriChecks = settings.ScriptCheckConstraints;
        options.DriDefaults = settings.ScriptDefaults;
        options.NoFileGroup = !settings.ScriptFileGroups;
        options.DriForeignKeys = settings.ScriptForeignKeys;
        options.FullTextIndexes = settings.ScriptFullTextIndexes;
        options.Indexes = settings.ScriptIndexes;
        options.NoTablePartitioningSchemes = !settings.ScriptPartitionSchemes;
        options.NoIndexPartitioningSchemes = !settings.ScriptPartitionSchemes;
        options.DriPrimaryKey = settings.ScriptPrimaryKeys;
        options.Statistics = settings.ScriptStatistics;
        options.Triggers = settings.ScriptTriggers;
        options.DriUniqueKeys = settings.ScriptUniqueKeys;
        options.NoViewColumns = !settings.ScriptViewColumns;

        options.ScriptBatchTerminator = false;
    }
}
