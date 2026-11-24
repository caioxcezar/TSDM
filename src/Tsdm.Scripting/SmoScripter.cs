using Microsoft.SqlServer.Management.Sdk.Sfc;
using Microsoft.SqlServer.Management.Smo;
using Tsdm.Core;

namespace Tsdm.Scripting;

public static class SmoScripter
{
    /// <summary>
    /// Generates batches from objects on the supplied server. Enumerate on a background thread
    /// for interactive workloads and keep the source connection available until enumeration ends.
    /// SMO may clone the connection for data reads, so initialize the server with a dedicated
    /// connection before its first open when scripting data.
    /// Script schema and role prerequisites separately when enabling dependency discovery.
    /// </summary>
    public static IEnumerable<string> ScriptBatches(Server server, Urn[] objects, ScriptingOptions options)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentNullException.ThrowIfNull(objects);
        ArgumentNullException.ThrowIfNull(options);

        // The caller owns output formatting. Keep batch separators out of executable SQL.
        var effective = new ScriptingOptions(options)
        {
            ScriptBatchTerminator = false,
            ToFileOnly = false,
            FileName = null
        };

        if (effective.ScriptForAlter || effective.ScriptForCreateOrAlter)
        {
            // When TextMode is true, SMO keeps the original CREATE header in TextHeader.
            // Switch each ITextObject's TextHeader via SMO's ScriptHeader(ScriptHeaderType),
            // pass the live SqlSmoObject instances to Scripter.EnumScript, and restore the
            // cached headers afterwards so subsequent calls on the same Server stay unaffected.
            var headerType = effective.ScriptForCreateOrAlter
                ? ScriptNameObjectBase.ScriptHeaderType.ScriptHeaderForCreateOrAlter
                : ScriptNameObjectBase.ScriptHeaderType.ScriptHeaderForAlter;

            var resolved = new SqlSmoObject[objects.Length];
            var originals = new List<(ITextObject TextObject, string Header)>();
            for (int i = 0; i < objects.Length; i++)
            {
                var smoObject = server.GetSmoObject(objects[i]);
                if (smoObject is ITextObject textObject)
                {
                    string originalHeader = textObject.TextHeader;
                    originals.Add((textObject, originalHeader));
                    textObject.TextHeader = textObject.ScriptHeader(headerType);
                }
                resolved[i] = smoObject;
            }

            try
            {
                var moduleScripter = new Scripter(server)
                {
                    Options = effective
                };
                return moduleScripter.EnumScript(resolved).ToList();
            }
            finally
            {
                foreach (var (textObject, originalHeader) in originals)
                    textObject.TextHeader = originalHeader;
            }
        }

        var scripter = new Scripter(server)
        {
            Options = effective
        };
        return scripter.EnumScript(objects);
    }

    /// <summary>Generates batches for <paramref name="objects"/> using the user's
    /// Object Explorer ▸ Scripting options and the requested DDL action (OE-006 §7.2, §9).</summary>
    public static IEnumerable<string> ScriptBatches(
        Server server,
        Urn[] objects,
        ScriptingSettings settings,
        SmoDdlAction action,
        bool forModify = false)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentNullException.ThrowIfNull(objects);
        ArgumentNullException.ThrowIfNull(settings);

        return action switch
        {
            SmoDdlAction.Create => ScriptBatches(server, objects, ScriptingOptionsMapper.ToSmo(settings, server)),
            SmoDdlAction.Alter => ScriptBatches(server, objects, ScriptingOptionsMapper.ToSmoAlter(settings, server, forModify)),
            SmoDdlAction.CreateOrAlter => ScriptBatches(server, objects, ScriptingOptionsMapper.ToSmoCreateOrAlter(settings, server)),
            SmoDdlAction.Drop => ScriptBatches(server, objects, ScriptingOptionsMapper.ToSmoDrop(settings, server)),
            SmoDdlAction.DropAndCreate => ScriptDropAndCreateBatches(server, objects, settings),
            _ => throw new ArgumentOutOfRangeException(nameof(action), action, "Unsupported DDL scripting action.")
        };
    }

    /// <summary>Scripts <paramref name="objects"/> with the user's Object Explorer ▸ Scripting
    /// options (OE-006 §7.2) and joins the batches with the batch separator.</summary>
    public static string Script(Server server, Urn[] objects, ScriptingSettings settings) =>
        Script(server, objects, settings, SmoDdlAction.Create);

    /// <summary>Scripts <paramref name="objects"/> with the requested DDL action and the user's
    /// Object Explorer ▸ Scripting options, joining batches with the batch separator.</summary>
    public static string Script(
        Server server,
        Urn[] objects,
        ScriptingSettings settings,
        SmoDdlAction action,
        bool forModify = false)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return ScriptAssembler.Join(ScriptBatches(server, objects, settings, action, forModify), settings);
    }

    /// <summary>Scripts an object identified by <paramref name="target"/> using the requested DDL
    /// action, validating action support for its object family and handling encrypted module errors
    /// (OE-006 §5, §7.4, §9).</summary>
    public static string ScriptObject(
        Server server,
        SmoObjectTarget target,
        ScriptingSettings settings,
        SmoDdlAction action = SmoDdlAction.Create,
        bool forModify = false)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(settings);

        EnsureActionSupported(target.Family, action);

        var (urn, isEncrypted) = ResolveTarget(server, target);
        if (isEncrypted && RequiresModuleDefinition(action))
            throw SmoScriptingException.Encrypted(target.Family, target.DisplayName);

        try
        {
            return Script(server, [urn], settings, action, forModify);
        }
        catch (Exception ex) when (ex is not SmoScriptingException and not ArgumentException and not NotSupportedException)
        {
            throw SmoScriptingException.FromException(target.Family, target.DisplayName, ex);
        }
    }

    /// <summary>Scripts a table by database, schema and table name using the requested DDL action.</summary>
    public static string ScriptTable(
        Server server,
        string databaseName,
        string schemaName,
        string tableName,
        ScriptingSettings settings,
        SmoDdlAction action = SmoDdlAction.Create)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentException.ThrowIfNullOrWhiteSpace(schemaName);
        ArgumentException.ThrowIfNullOrWhiteSpace(tableName);
        ArgumentNullException.ThrowIfNull(settings);

        return ScriptObject(
            server,
            new SmoObjectTarget(SmoObjectFamily.Table, databaseName, tableName, schemaName),
            settings,
            action);
    }

    /// <summary>Scripts a view by database, schema and name using the requested DDL action.</summary>
    public static string ScriptView(
        Server server,
        string databaseName,
        string schemaName,
        string viewName,
        ScriptingSettings settings,
        SmoDdlAction action = SmoDdlAction.Create,
        bool forModify = false)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentException.ThrowIfNullOrWhiteSpace(schemaName);
        ArgumentException.ThrowIfNullOrWhiteSpace(viewName);
        ArgumentNullException.ThrowIfNull(settings);

        return ScriptObject(
            server,
            new SmoObjectTarget(SmoObjectFamily.View, databaseName, viewName, schemaName),
            settings,
            action,
            forModify);
    }

    /// <summary>Scripts a stored procedure by database, schema and name using the requested DDL action.</summary>
    public static string ScriptStoredProcedure(
        Server server,
        string databaseName,
        string schemaName,
        string procedureName,
        ScriptingSettings settings,
        SmoDdlAction action = SmoDdlAction.Create,
        bool forModify = false)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentException.ThrowIfNullOrWhiteSpace(schemaName);
        ArgumentException.ThrowIfNullOrWhiteSpace(procedureName);
        ArgumentNullException.ThrowIfNull(settings);

        return ScriptObject(
            server,
            new SmoObjectTarget(SmoObjectFamily.StoredProcedure, databaseName, procedureName, schemaName),
            settings,
            action,
            forModify);
    }

    /// <summary>Scripts a scalar or table-valued user-defined function by database, schema and name.</summary>
    public static string ScriptFunction(
        Server server,
        string databaseName,
        string schemaName,
        string functionName,
        ScriptingSettings settings,
        SmoDdlAction action = SmoDdlAction.Create,
        bool forModify = false)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentException.ThrowIfNullOrWhiteSpace(schemaName);
        ArgumentException.ThrowIfNullOrWhiteSpace(functionName);
        ArgumentNullException.ThrowIfNull(settings);

        return ScriptObject(
            server,
            new SmoObjectTarget(SmoObjectFamily.ScalarFunction, databaseName, functionName, schemaName),
            settings,
            action,
            forModify);
    }

    /// <summary>Scripts a table DML trigger by database, parent table schema/name and trigger name.</summary>
    public static string ScriptTrigger(
        Server server,
        string databaseName,
        string tableSchemaName,
        string tableName,
        string triggerName,
        ScriptingSettings settings,
        SmoDdlAction action = SmoDdlAction.Create,
        bool forModify = false)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentException.ThrowIfNullOrWhiteSpace(tableSchemaName);
        ArgumentException.ThrowIfNullOrWhiteSpace(tableName);
        ArgumentException.ThrowIfNullOrWhiteSpace(triggerName);
        ArgumentNullException.ThrowIfNull(settings);

        return ScriptObject(
            server,
            new SmoObjectTarget(
                SmoObjectFamily.Trigger,
                databaseName,
                triggerName,
                ParentSchemaName: tableSchemaName,
                ParentObjectName: tableName),
            settings,
            action,
            forModify);
    }

    /// <summary>Scripts a database DDL trigger by database and trigger name.</summary>
    public static string ScriptDatabaseTrigger(
        Server server,
        string databaseName,
        string triggerName,
        ScriptingSettings settings,
        SmoDdlAction action = SmoDdlAction.Create,
        bool forModify = false)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentException.ThrowIfNullOrWhiteSpace(triggerName);
        ArgumentNullException.ThrowIfNull(settings);

        return ScriptObject(
            server,
            new SmoObjectTarget(SmoObjectFamily.DatabaseTrigger, databaseName, triggerName),
            settings,
            action,
            forModify);
    }

    private static void EnsureActionSupported(SmoObjectFamily family, SmoDdlAction action)
    {
        if (!SmoObjectFamilyMetadata.IsDdlActionSupported(family, action))
        {
            throw new NotSupportedException(Localizer.CoreText(
                "ScriptErrorActionNotSupported",
                action,
                SmoObjectFamilyMetadata.GetDisplayTypeName(family)));
        }
    }

    private static bool RequiresModuleDefinition(SmoDdlAction action) => action is
        SmoDdlAction.Create or
        SmoDdlAction.Alter or
        SmoDdlAction.CreateOrAlter or
        SmoDdlAction.DropAndCreate;

    private static (Urn Urn, bool IsEncrypted) ResolveTarget(Server server, SmoObjectTarget target)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(target.DatabaseName);
        ArgumentException.ThrowIfNullOrWhiteSpace(target.ObjectName);

        var database = server.Databases[target.DatabaseName]
            ?? throw SmoScriptingException.NotFound(target.Family, target.DisplayName);

        switch (target.Family)
        {
            case SmoObjectFamily.Table:
                {
                    ArgumentException.ThrowIfNullOrWhiteSpace(target.SchemaName);
                    var table = database.Tables[target.ObjectName, target.SchemaName]
                        ?? throw SmoScriptingException.NotFound(target.Family, target.DisplayName);
                    return (table.Urn, false);
                }
            case SmoObjectFamily.View:
                {
                    ArgumentException.ThrowIfNullOrWhiteSpace(target.SchemaName);
                    var view = database.Views[target.ObjectName, target.SchemaName]
                        ?? throw SmoScriptingException.NotFound(target.Family, target.DisplayName);
                    return (view.Urn, view.IsEncrypted);
                }
            case SmoObjectFamily.StoredProcedure:
                {
                    ArgumentException.ThrowIfNullOrWhiteSpace(target.SchemaName);
                    var proc = database.StoredProcedures[target.ObjectName, target.SchemaName]
                        ?? throw SmoScriptingException.NotFound(target.Family, target.DisplayName);
                    return (proc.Urn, proc.IsEncrypted);
                }
            case SmoObjectFamily.ScalarFunction:
            case SmoObjectFamily.TableValuedFunction:
                {
                    ArgumentException.ThrowIfNullOrWhiteSpace(target.SchemaName);
                    var func = database.UserDefinedFunctions[target.ObjectName, target.SchemaName]
                        ?? throw SmoScriptingException.NotFound(target.Family, target.DisplayName);
                    return (func.Urn, func.IsEncrypted);
                }
            case SmoObjectFamily.Trigger:
                {
                    ArgumentException.ThrowIfNullOrWhiteSpace(target.ParentSchemaName);
                    ArgumentException.ThrowIfNullOrWhiteSpace(target.ParentObjectName);
                    var table = database.Tables[target.ParentObjectName, target.ParentSchemaName];
                    var trigger = table?.Triggers[target.ObjectName]
                        ?? throw SmoScriptingException.NotFound(target.Family, target.DisplayName);
                    return (trigger.Urn, trigger.IsEncrypted);
                }
            case SmoObjectFamily.DatabaseTrigger:
                {
                    var trigger = database.Triggers[target.ObjectName]
                        ?? throw SmoScriptingException.NotFound(target.Family, target.DisplayName);
                    return (trigger.Urn, trigger.IsEncrypted);
                }
            default:
                throw new NotSupportedException(Localizer.CoreText(
                    "ScriptErrorActionNotSupported",
                    "ScriptObject",
                    SmoObjectFamilyMetadata.GetDisplayTypeName(target.Family)));
        }
    }

    private static IEnumerable<string> ScriptDropAndCreateBatches(
        Server server,
        Urn[] objects,
        ScriptingSettings settings)
    {
        var dropOptions = ScriptingOptionsMapper.ToSmoDrop(settings, server);
        var createOptions = ScriptingOptionsMapper.ToSmo(settings, server);
        // Emit USE [<database>] at most once, before the DROP batches.
        createOptions.IncludeDatabaseContext = false;
        return ScriptBatches(server, objects, dropOptions)
            .Concat(ScriptBatches(server, objects, createOptions));
    }
}
