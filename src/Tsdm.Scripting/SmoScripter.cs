using Microsoft.SqlServer.Management.Sdk.Sfc;
using Microsoft.SqlServer.Management.Smo;
using Microsoft.SqlServer.Management.XEvent;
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

        try
        {
            if (target.Family == SmoObjectFamily.Session)
                return ScriptEventSession(server, target, settings, action);

            var (urn, isEncrypted) = ResolveTarget(server, target);
            if (isEncrypted && RequiresModuleDefinition(action))
                throw SmoScriptingException.Encrypted(target.Family, target.DisplayName);

            return Script(server, [urn], settings, action, forModify);
        }
        catch (Exception ex) when (ex is not SmoScriptingException and not ArgumentException and not NotSupportedException)
        {
            throw SmoScriptingException.FromException(target.Family, target.DisplayName, ex);
        }
    }

    /// <summary>Scripts a database by name using the requested DDL action (OE-006 §5, §9).</summary>
    public static string ScriptDatabase(
        Server server,
        string databaseName,
        ScriptingSettings settings,
        SmoDdlAction action = SmoDdlAction.Create)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentNullException.ThrowIfNull(settings);

        return ScriptObject(
            server,
            new SmoObjectTarget(SmoObjectFamily.Database, databaseName, databaseName),
            settings,
            action);
    }

    /// <summary>Scripts a server login by name using the requested DDL action (OE-006 §5, §9).</summary>
    public static string ScriptLogin(
        Server server,
        string loginName,
        ScriptingSettings settings,
        SmoDdlAction action = SmoDdlAction.Create)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentException.ThrowIfNullOrWhiteSpace(loginName);
        ArgumentNullException.ThrowIfNull(settings);

        return ScriptObject(
            server,
            new SmoObjectTarget(SmoObjectFamily.Login, string.Empty, loginName),
            settings,
            action);
    }

    /// <summary>Scripts a user-defined server role by name using the requested DDL action (OE-006 §5, §9).</summary>
    public static string ScriptServerRole(
        Server server,
        string roleName,
        ScriptingSettings settings,
        SmoDdlAction action = SmoDdlAction.Create)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentException.ThrowIfNullOrWhiteSpace(roleName);
        ArgumentNullException.ThrowIfNull(settings);

        return ScriptObject(
            server,
            new SmoObjectTarget(SmoObjectFamily.ServerRole, string.Empty, roleName),
            settings,
            action);
    }

    /// <summary>Scripts a database user by database and user name using the requested DDL action (OE-006 §5, §9).</summary>
    public static string ScriptUser(
        Server server,
        string databaseName,
        string userName,
        ScriptingSettings settings,
        SmoDdlAction action = SmoDdlAction.Create)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentException.ThrowIfNullOrWhiteSpace(userName);
        ArgumentNullException.ThrowIfNull(settings);

        return ScriptObject(
            server,
            new SmoObjectTarget(SmoObjectFamily.User, databaseName, userName),
            settings,
            action);
    }

    /// <summary>Scripts a database role by database and role name using the requested DDL action (OE-006 §5, §9).</summary>
    public static string ScriptDatabaseRole(
        Server server,
        string databaseName,
        string roleName,
        ScriptingSettings settings,
        SmoDdlAction action = SmoDdlAction.Create)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentException.ThrowIfNullOrWhiteSpace(roleName);
        ArgumentNullException.ThrowIfNull(settings);

        return ScriptObject(
            server,
            new SmoObjectTarget(SmoObjectFamily.DatabaseRole, databaseName, roleName),
            settings,
            action);
    }

    /// <summary>Scripts a database schema by database and schema name using the requested DDL action (OE-006 §5, §9).</summary>
    public static string ScriptSchema(
        Server server,
        string databaseName,
        string schemaName,
        ScriptingSettings settings,
        SmoDdlAction action = SmoDdlAction.Create)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentException.ThrowIfNullOrWhiteSpace(schemaName);
        ArgumentNullException.ThrowIfNull(settings);

        return ScriptObject(
            server,
            new SmoObjectTarget(SmoObjectFamily.Schema, databaseName, schemaName),
            settings,
            action);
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

    /// <summary>Generates a DML or EXECUTE template for <paramref name="target"/> using SMO metadata
    /// (OE-006 §5, §7, §9, §11 #7–#9).</summary>
    public static string ScriptTemplate(
        Server server,
        SmoObjectTarget target,
        ScriptingSettings settings,
        SmoTemplateAction action)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(settings);

        EnsureTemplateActionSupported(target.Family, action);
        ArgumentException.ThrowIfNullOrWhiteSpace(target.DatabaseName);
        ArgumentException.ThrowIfNullOrWhiteSpace(target.ObjectName);

        var database = server.Databases[target.DatabaseName]
            ?? throw SmoScriptingException.NotFound(target.Family, target.DisplayName);

        try
        {
            return target.Family switch
            {
                SmoObjectFamily.Table => ScriptTableTemplateCore(database, target, settings, action),
                SmoObjectFamily.View => ScriptViewTemplateCore(database, target, settings, action),
                SmoObjectFamily.StoredProcedure => ScriptProcedureExecuteCore(database, target, settings),
                SmoObjectFamily.ScalarFunction or SmoObjectFamily.TableValuedFunction =>
                    ScriptFunctionSelectCore(database, target, settings),
                _ => throw new NotSupportedException(Localizer.CoreText(
                    "ScriptErrorActionNotSupported",
                    action,
                    SmoObjectFamilyMetadata.GetDisplayTypeName(target.Family)))
            };
        }
        catch (Exception ex) when (ex is not SmoScriptingException and not ArgumentException and not NotSupportedException)
        {
            throw SmoScriptingException.FromException(target.Family, target.DisplayName, ex);
        }
    }

    /// <summary>Generates a SELECT, INSERT, UPDATE or DELETE template for a table from SMO metadata.</summary>
    public static string ScriptTableTemplate(
        Server server,
        string databaseName,
        string schemaName,
        string tableName,
        ScriptingSettings settings,
        SmoTemplateAction action)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentException.ThrowIfNullOrWhiteSpace(schemaName);
        ArgumentException.ThrowIfNullOrWhiteSpace(tableName);
        ArgumentNullException.ThrowIfNull(settings);

        return ScriptTemplate(
            server,
            new SmoObjectTarget(SmoObjectFamily.Table, databaseName, tableName, schemaName),
            settings,
            action);
    }

    /// <summary>Generates a SELECT, INSERT, UPDATE or DELETE template for a view from SMO metadata.</summary>
    public static string ScriptViewTemplate(
        Server server,
        string databaseName,
        string schemaName,
        string viewName,
        ScriptingSettings settings,
        SmoTemplateAction action)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentException.ThrowIfNullOrWhiteSpace(schemaName);
        ArgumentException.ThrowIfNullOrWhiteSpace(viewName);
        ArgumentNullException.ThrowIfNull(settings);

        return ScriptTemplate(
            server,
            new SmoObjectTarget(SmoObjectFamily.View, databaseName, viewName, schemaName),
            settings,
            action);
    }

    /// <summary>Generates an EXECUTE template for a stored procedure from SMO metadata.</summary>
    public static string ScriptStoredProcedureExecute(
        Server server,
        string databaseName,
        string schemaName,
        string procedureName,
        ScriptingSettings settings)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentException.ThrowIfNullOrWhiteSpace(schemaName);
        ArgumentException.ThrowIfNullOrWhiteSpace(procedureName);
        ArgumentNullException.ThrowIfNull(settings);

        return ScriptTemplate(
            server,
            new SmoObjectTarget(SmoObjectFamily.StoredProcedure, databaseName, procedureName, schemaName),
            settings,
            SmoTemplateAction.Execute);
    }

    /// <summary>Generates a SELECT template for a scalar or table-valued function from SMO metadata.</summary>
    public static string ScriptFunctionSelect(
        Server server,
        string databaseName,
        string schemaName,
        string functionName,
        ScriptingSettings settings)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentException.ThrowIfNullOrWhiteSpace(schemaName);
        ArgumentException.ThrowIfNullOrWhiteSpace(functionName);
        ArgumentNullException.ThrowIfNull(settings);

        return ScriptTemplate(
            server,
            new SmoObjectTarget(SmoObjectFamily.ScalarFunction, databaseName, functionName, schemaName),
            settings,
            SmoTemplateAction.Select);
    }

    private static string ScriptTableTemplateCore(
        Database database,
        SmoObjectTarget target,
        ScriptingSettings settings,
        SmoTemplateAction action)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(target.SchemaName);
        var table = database.Tables[target.ObjectName, target.SchemaName]
            ?? throw SmoScriptingException.NotFound(target.Family, target.DisplayName);

        return ScriptTabularTemplate(database.Name, table.Schema, table.Name, table.Columns, settings, action);
    }

    private static string ScriptViewTemplateCore(
        Database database,
        SmoObjectTarget target,
        ScriptingSettings settings,
        SmoTemplateAction action)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(target.SchemaName);
        var view = database.Views[target.ObjectName, target.SchemaName]
            ?? throw SmoScriptingException.NotFound(target.Family, target.DisplayName);

        return ScriptTabularTemplate(database.Name, view.Schema, view.Name, view.Columns, settings, action);
    }

    private static string ScriptTabularTemplate(
        string databaseName,
        string schemaName,
        string objectName,
        ColumnCollection columns,
        ScriptingSettings settings,
        SmoTemplateAction action)
    {
        if (action == SmoTemplateAction.Delete)
            return SmoTemplateGenerator.GenerateDelete(databaseName, schemaName, objectName, settings);

        var extracted = ExtractColumns(columns);
        return action switch
        {
            SmoTemplateAction.Select => SmoTemplateGenerator.GenerateSelect(databaseName, schemaName, objectName, extracted, settings),
            SmoTemplateAction.Insert => SmoTemplateGenerator.GenerateInsert(databaseName, schemaName, objectName, extracted, settings),
            SmoTemplateAction.Update => SmoTemplateGenerator.GenerateUpdate(databaseName, schemaName, objectName, extracted, settings),
            _ => throw new ArgumentOutOfRangeException(nameof(action), action, "Unsupported tabular template action.")
        };
    }

    private static string ScriptProcedureExecuteCore(
        Database database,
        SmoObjectTarget target,
        ScriptingSettings settings)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(target.SchemaName);
        var proc = database.StoredProcedures[target.ObjectName, target.SchemaName]
            ?? throw SmoScriptingException.NotFound(target.Family, target.DisplayName);

        var parameters = new List<SmoTemplateParameter>(proc.Parameters.Count);
        foreach (StoredProcedureParameter parameter in proc.Parameters)
            parameters.Add(SmoTemplateGenerator.ExtractParameter(parameter));

        return SmoTemplateGenerator.GenerateExecute(database.Name, proc.Schema, proc.Name, parameters, settings);
    }

    private static string ScriptFunctionSelectCore(
        Database database,
        SmoObjectTarget target,
        ScriptingSettings settings)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(target.SchemaName);
        var func = database.UserDefinedFunctions[target.ObjectName, target.SchemaName]
            ?? throw SmoScriptingException.NotFound(target.Family, target.DisplayName);

        var parameters = new List<SmoTemplateParameter>(func.Parameters.Count);
        foreach (UserDefinedFunctionParameter parameter in func.Parameters)
            parameters.Add(SmoTemplateGenerator.ExtractParameter(parameter));

        if (func.FunctionType == UserDefinedFunctionType.Scalar)
            return SmoTemplateGenerator.GenerateSelectScalarFunction(database.Name, func.Schema, func.Name, parameters, settings);

        var columns = ExtractColumns(func.Columns);
        return SmoTemplateGenerator.GenerateSelectTableValuedFunction(database.Name, func.Schema, func.Name, columns, parameters, settings);
    }

    private static List<SmoTemplateColumn> ExtractColumns(ColumnCollection columns)
    {
        var extracted = new List<SmoTemplateColumn>(columns.Count);
        foreach (Column column in columns)
            extracted.Add(SmoTemplateGenerator.ExtractColumn(column));
        return extracted;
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

    private static void EnsureTemplateActionSupported(SmoObjectFamily family, SmoTemplateAction action)
    {
        if (!SmoObjectFamilyMetadata.IsTemplateActionSupported(family, action))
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
        ArgumentException.ThrowIfNullOrWhiteSpace(target.ObjectName);

        switch (target.Family)
        {
            case SmoObjectFamily.Database:
                {
                    var db = server.Databases[target.ObjectName]
                        ?? throw SmoScriptingException.NotFound(target.Family, target.DisplayName);
                    return (db.Urn, false);
                }
            case SmoObjectFamily.Login:
                {
                    var login = server.Logins[target.ObjectName]
                        ?? throw SmoScriptingException.NotFound(target.Family, target.DisplayName);
                    return (login.Urn, false);
                }
            case SmoObjectFamily.ServerRole:
                {
                    var role = server.Roles[target.ObjectName]
                        ?? throw SmoScriptingException.NotFound(target.Family, target.DisplayName);
                    return (role.Urn, false);
                }
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(target.DatabaseName);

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
                    var trigger = ResolveTabularParent(database, target).Triggers[target.ObjectName]
                        ?? throw SmoScriptingException.NotFound(target.Family, target.DisplayName);
                    return (trigger.Urn, trigger.IsEncrypted);
                }
            case SmoObjectFamily.DatabaseTrigger:
                {
                    var trigger = database.Triggers[target.ObjectName]
                        ?? throw SmoScriptingException.NotFound(target.Family, target.DisplayName);
                    return (trigger.Urn, trigger.IsEncrypted);
                }
            case SmoObjectFamily.User:
                {
                    var user = database.Users[target.ObjectName]
                        ?? throw SmoScriptingException.NotFound(target.Family, target.DisplayName);
                    return (user.Urn, false);
                }
            case SmoObjectFamily.DatabaseRole:
                {
                    var role = database.Roles[target.ObjectName]
                        ?? throw SmoScriptingException.NotFound(target.Family, target.DisplayName);
                    return (role.Urn, false);
                }
            case SmoObjectFamily.Schema:
                {
                    var schema = database.Schemas[target.ObjectName]
                        ?? throw SmoScriptingException.NotFound(target.Family, target.DisplayName);
                    return (schema.Urn, false);
                }
            case SmoObjectFamily.Index:
            case SmoObjectFamily.Key:
            case SmoObjectFamily.Constraint:
            case SmoObjectFamily.Statistics:
                return (ResolveTabularChild(database, target).Urn, false);
            case SmoObjectFamily.Synonym:
            case SmoObjectFamily.Sequence:
            case SmoObjectFamily.Type:
                return (ResolveSchemaObject(database, target).Urn, false);
            default:
                throw new NotSupportedException(Localizer.CoreText(
                    "ScriptErrorActionNotSupported",
                    "ScriptObject",
                    SmoObjectFamilyMetadata.GetDisplayTypeName(target.Family)));
        }
    }

    private static TableViewBase ResolveTabularParent(Database database, SmoObjectTarget target)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(target.ParentSchemaName);
        ArgumentException.ThrowIfNullOrWhiteSpace(target.ParentObjectName);

        return (TableViewBase?)database.Tables[target.ParentObjectName, target.ParentSchemaName]
            ?? database.Views[target.ParentObjectName, target.ParentSchemaName]
            ?? throw SmoScriptingException.NotFound(target.Family, target.DisplayName);
    }

    private static SqlSmoObject ResolveTabularChild(Database database, SmoObjectTarget target)
    {
        var parent = ResolveTabularParent(database, target);
        string name = target.ObjectName;
        SqlSmoObject? child = target.Family switch
        {
            SmoObjectFamily.Index => parent.Indexes[name],
            SmoObjectFamily.Key when parent is Table table =>
                (SqlSmoObject?)table.ForeignKeys[name] ??
                (table.Indexes[name] is { IndexKeyType: IndexKeyType.DriPrimaryKey } primaryKey ? primaryKey : null),
            SmoObjectFamily.Constraint when parent is Table table =>
                (SqlSmoObject?)table.Checks[name] ??
                (table.Indexes[name] is { IndexKeyType: IndexKeyType.DriUniqueKey } uniqueKey ? (SqlSmoObject)uniqueKey : null) ??
                table.Columns.Cast<Column>().Select(column => column.DefaultConstraint)
                    .FirstOrDefault(constraint => constraint != null
                        && database.GetStringComparer().Compare(constraint.Name, name) == 0),
            SmoObjectFamily.Statistics => parent.Statistics[name],
            _ => null
        };

        // SMO deliberately omits index and optimizer statistics from standalone scripts.
        if (child is Statistic { IsFromIndexCreation: true } or Statistic { IsAutoCreated: true })
        {
            throw new SmoScriptingException(
                SmoObjectFamilyMetadata.GetDisplayTypeName(target.Family),
                target.DisplayName,
                Localizer.CoreText("ScriptErrorAutomaticStatistic"));
        }

        return child ?? throw SmoScriptingException.NotFound(target.Family, target.DisplayName);
    }

    private static SqlSmoObject ResolveSchemaObject(Database database, SmoObjectTarget target)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(target.SchemaName);
        string name = target.ObjectName;
        string schema = target.SchemaName;
        SqlSmoObject? value = target.Family switch
        {
            SmoObjectFamily.Synonym => database.Synonyms[name, schema],
            SmoObjectFamily.Sequence => database.Sequences[name, schema],
            SmoObjectFamily.Type =>
                (SqlSmoObject?)database.UserDefinedDataTypes[name, schema] ??
                (SqlSmoObject?)database.UserDefinedTableTypes[name, schema] ??
                database.UserDefinedTypes[name, schema],
            _ => null
        };

        return value ?? throw SmoScriptingException.NotFound(target.Family, target.DisplayName);
    }

    private static string ScriptEventSession(
        Server server,
        SmoObjectTarget target,
        ScriptingSettings settings,
        SmoDdlAction action)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(target.ObjectName);

        // Server-scoped Extended Events use SMO's separate SFC object model.
        var store = new XEStore(new SqlStoreConnection(server.ConnectionContext.SqlConnectionObject));
        var session = store.Sessions[target.ObjectName]
            ?? throw SmoScriptingException.NotFound(target.Family, target.DisplayName);
        var batches = new List<string>();

        if (settings.ScriptUseDatabase)
            batches.Add("USE [master]");

        int firstSessionBatch = batches.Count;
        if (action is SmoDdlAction.Drop or SmoDdlAction.DropAndCreate)
            AddBatches(session.ScriptDrop(), "EXISTS");
        if (action is SmoDdlAction.Create or SmoDdlAction.DropAndCreate)
            AddBatches(session.ScriptCreate(), "NOT EXISTS");

        if (settings.IncludeHeaders && batches.Count > firstSessionBatch)
        {
            // SQL Server supports nested block comments. Keep either delimiter in the name inert.
            string name = SmoTemplateGenerator.QuoteIdentifier(session.Name)
                .ReplaceLineEndings(" ")
                .Replace("/*", "/ *", StringComparison.Ordinal)
                .Replace("*/", "* /", StringComparison.Ordinal);
            string header = Localizer.CoreText("ScriptEventSessionHeader", name, DateTime.Now);
            batches[firstSessionBatch] = header + "\n" + batches[firstSessionBatch];
        }

        if (settings.IncludeScriptingParametersHeader && batches.Count > firstSessionBatch)
        {
            string header = Localizer.CoreText(
                "ScriptEventSessionParametersHeader", settings.ScriptUseDatabase,
                settings.CheckObjectExistence, settings.DelimitStatements, settings.IncludeHeaders);
            batches[firstSessionBatch] = header + "\n" + batches[firstSessionBatch];
        }

        return ScriptAssembler.Join(batches, settings);

        void AddBatches(ISfcScript script, string existenceCheck)
        {
            var statements = ((SfcTSqlScript)script).GetScript().Cast<string>();
            if (settings.CheckObjectExistence)
            {
                string name = session.Name.Replace("'", "''", StringComparison.Ordinal);
                string condition = $"IF {existenceCheck} (SELECT 1 FROM sys.server_event_sessions WHERE name = N'{name}')";
                batches.Add(condition + "\nBEGIN\n" + string.Join("\n", statements) + "\nEND");
            }
            else
            {
                batches.AddRange(statements);
            }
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
