namespace Tsdm.Core;

/// <summary>Script As submenu actions in OE-006 §5 order.</summary>
public enum ScriptAsAction
{
    Create,
    Alter,
    CreateOrAlter,
    Drop,
    DropAndCreate,
    Select,
    Insert,
    Update,
    Delete,
    Execute
}

/// <summary>Script As output destinations (OE-006 §4, §6).</summary>
public enum ScriptAsTarget
{
    NewQueryEditorWindow,
    File,
    Clipboard
}

/// <summary>Object types participating in Script As menus and SMO routing (OE-006 §5).</summary>
public enum ScriptAsObjectType
{
    Database,
    Table,
    View,
    StoredProcedure,
    ScalarFunction,
    TableValuedFunction,
    Trigger,
    DatabaseTrigger,
    Login,
    Index,
    Key,
    Constraint,
    Statistics,
    Synonym,
    Sequence,
    Type,
    Schema,
    DatabaseRole,
    ServerRole,
    User,
    Session,
    Other
}

/// <summary>Identifies a tree object targeted by Script As (OE-006 §5, §6).</summary>
public sealed record ScriptAsRequest(
    ScriptAsObjectType ObjectType,
    string DatabaseName,
    string ObjectName,
    string? SchemaName = null,
    string? ParentSchemaName = null,
    string? ParentObjectName = null,
    bool IsSystemObject = false,
    bool IsIndexStatistic = false)
{
    public string DisplayName =>
        !string.IsNullOrWhiteSpace(ParentObjectName)
            ? string.IsNullOrWhiteSpace(ParentSchemaName)
                ? $"{ParentObjectName}.{ObjectName}"
                : $"{ParentSchemaName}.{ParentObjectName}.{ObjectName}"
            : string.IsNullOrWhiteSpace(SchemaName)
                ? ObjectName
                : $"{SchemaName}.{ObjectName}";
}

/// <summary>One row in the Script &lt;Type&gt; as submenu (OE-006 §5).</summary>
public sealed record ScriptAsMenuEntry(
    ScriptAsAction Action,
    string LabelKey,
    bool IsEnabled,
    bool SeparatorAfter = false);

/// <summary>Complete Script &lt;Type&gt; as submenu definition for one Object Explorer node (OE-006 §4, §5).</summary>
public sealed record ScriptAsMenu(
    ScriptAsRequest Request,
    string TypeLabelKey,
    string DefaultTypeDisplayName,
    bool IsEnabled,
    IReadOnlyList<ScriptAsMenuEntry> Entries);

/// <summary>Builds Script As requests, 10-row action menus, and default filenames (OE-006 §4–§6).</summary>
public static class ScriptAsMenuBuilder
{
    private static readonly char[] InvalidFileNameChars = Path.GetInvalidFileNameChars();

    private static readonly (ScriptAsAction Action, string LabelKey, bool SeparatorAfter)[] OrderedActions =
    [
        (ScriptAsAction.Create, "ScriptAsCreateTo", false),
        (ScriptAsAction.Alter, "ScriptAsAlterTo", false),
        (ScriptAsAction.CreateOrAlter, "ScriptAsCreateOrAlterTo", false),
        (ScriptAsAction.Drop, "ScriptAsDropTo", false),
        (ScriptAsAction.DropAndCreate, "ScriptAsDropAndCreateTo", true),
        (ScriptAsAction.Select, "ScriptAsSelectTo", false),
        (ScriptAsAction.Insert, "ScriptAsInsertTo", false),
        (ScriptAsAction.Update, "ScriptAsUpdateTo", false),
        (ScriptAsAction.Delete, "ScriptAsDeleteTo", true),
        (ScriptAsAction.Execute, "ScriptAsExecuteTo", false)
    ];

    public static bool IsModule(ScriptAsObjectType objectType) => objectType is
        ScriptAsObjectType.View or
        ScriptAsObjectType.StoredProcedure or
        ScriptAsObjectType.ScalarFunction or
        ScriptAsObjectType.TableValuedFunction or
        ScriptAsObjectType.Trigger or
        ScriptAsObjectType.DatabaseTrigger;

    /// <summary>Returns whether <paramref name="action"/> is enabled for <paramref name="objectType"/>
    /// according to the OE-006 §5 availability matrix.</summary>
    public static bool IsActionSupported(
        ScriptAsObjectType objectType,
        ScriptAsAction action,
        bool isSystemObject = false,
        bool isIndexStatistic = false)
    {
        if (objectType == ScriptAsObjectType.Statistics && isIndexStatistic)
            return false;

        if (isSystemObject)
        {
            return action switch
            {
                ScriptAsAction.Select => objectType is
                    ScriptAsObjectType.Table or
                    ScriptAsObjectType.View or
                    ScriptAsObjectType.ScalarFunction or
                    ScriptAsObjectType.TableValuedFunction,
                ScriptAsAction.Execute => objectType == ScriptAsObjectType.StoredProcedure,
                _ => false
            };
        }

        return action switch
        {
            ScriptAsAction.Create or ScriptAsAction.Drop or ScriptAsAction.DropAndCreate => true,
            ScriptAsAction.Alter or ScriptAsAction.CreateOrAlter => IsModule(objectType),
            ScriptAsAction.Select => objectType is
                ScriptAsObjectType.Table or
                ScriptAsObjectType.View or
                ScriptAsObjectType.ScalarFunction or
                ScriptAsObjectType.TableValuedFunction,
            ScriptAsAction.Insert or ScriptAsAction.Update or ScriptAsAction.Delete => objectType is
                ScriptAsObjectType.Table or
                ScriptAsObjectType.View,
            ScriptAsAction.Execute => objectType == ScriptAsObjectType.StoredProcedure,
            _ => false
        };
    }

    /// <summary>Builds a <see cref="ScriptAsRequest"/> for a scriptable Object Explorer node, or returns null
    /// for folders, servers, columns and parameters.</summary>
    public static ScriptAsRequest? TryCreateRequest(ObjectExplorerNode node)
    {
        ArgumentNullException.ThrowIfNull(node);

        if (ObjectExplorerSystemCatalog.IsStaticSystemNode(node))
            return null;

        if (node.FolderKind == ObjectExplorerFolderKind.Database)
        {
            var dbName = !string.IsNullOrWhiteSpace(node.DatabaseName)
                ? node.DatabaseName
                : !string.IsNullOrWhiteSpace(node.ObjectName)
                    ? node.ObjectName
                    : node.BaseText;
            if (string.IsNullOrWhiteSpace(dbName))
                return null;

            return new ScriptAsRequest(
                ScriptAsObjectType.Database,
                DatabaseName: dbName,
                ObjectName: dbName,
                IsSystemObject: node.Kind == ObjectExplorerNodeKind.SystemDatabase);
        }

        if (node.FolderKind == ObjectExplorerFolderKind.Table)
        {
            var name = ResolveObjectName(node);
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(node.DatabaseName))
                return null;

            var isSystem = node.Kind == ObjectExplorerNodeKind.SystemTable ||
                node.Parent?.FolderKind == ObjectExplorerFolderKind.SystemTables;
            return new ScriptAsRequest(
                ScriptAsObjectType.Table,
                DatabaseName: node.DatabaseName,
                ObjectName: name,
                SchemaName: node.SchemaName,
                IsSystemObject: isSystem);
        }

        if (node.FolderKind == ObjectExplorerFolderKind.View)
        {
            var name = ResolveObjectName(node);
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(node.DatabaseName))
                return null;

            var isSystem = node.Parent?.FolderKind == ObjectExplorerFolderKind.SystemViews;
            return new ScriptAsRequest(
                ScriptAsObjectType.View,
                DatabaseName: node.DatabaseName,
                ObjectName: name,
                SchemaName: node.SchemaName,
                IsSystemObject: isSystem);
        }

        // Other scriptable object nodes (by ObjectExplorerNodeKind).
        var mapped = MapNodeKind(node);
        if (mapped is null)
            return null;

        var objectName = ResolveObjectName(node);
        if (string.IsNullOrWhiteSpace(objectName))
            return null;

        var databaseName = ResolveDatabaseName(node);
        var (parentSchema, parentObject) = ResolveParentTableOrView(node);
        var isSystemObject = node.Parent?.FolderKind == ObjectExplorerFolderKind.SystemStoredProcedures;

        return new ScriptAsRequest(
            mapped.Value,
            DatabaseName: databaseName ?? string.Empty,
            ObjectName: objectName,
            SchemaName: node.SchemaName,
            ParentSchemaName: parentSchema,
            ParentObjectName: parentObject,
            IsSystemObject: isSystemObject,
            IsIndexStatistic: mapped.Value == ScriptAsObjectType.Statistics && node.IsIndexStatistic);
    }

    public static ScriptAsMenu? BuildMenu(ObjectExplorerNode node) =>
        TryCreateRequest(node) is { } request ? BuildMenu(request) : null;

    public static ScriptAsMenu BuildMenu(ScriptAsRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        var entries = new ScriptAsMenuEntry[OrderedActions.Length];
        var anyEnabled = false;
        for (var i = 0; i < OrderedActions.Length; i++)
        {
            var (action, labelKey, separatorAfter) = OrderedActions[i];
            var enabled = IsActionSupported(request.ObjectType, action, request.IsSystemObject, request.IsIndexStatistic);
            if (enabled)
                anyEnabled = true;
            entries[i] = new ScriptAsMenuEntry(action, labelKey, enabled, separatorAfter);
        }

        var menuEnabled = !(request.ObjectType == ScriptAsObjectType.Statistics && request.IsIndexStatistic) && anyEnabled;
        return new ScriptAsMenu(
            request,
            GetTypeLabelKey(request.ObjectType),
            GetDefaultTypeDisplayName(request.ObjectType),
            menuEnabled,
            entries);
    }

    /// <summary>Suggests the default save filename <c>&lt;schema&gt;.&lt;object&gt;.&lt;Type&gt;.sql</c>
    /// (or <c>&lt;object&gt;.&lt;Type&gt;.sql</c> when unscoped by schema) per OE-006 §6 †.</summary>
    public static string SuggestFileName(ScriptAsRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        var typeName = GetDefaultTypeDisplayName(request.ObjectType);
        var baseName = !string.IsNullOrWhiteSpace(request.SchemaName)
            ? $"{request.SchemaName}.{request.ObjectName}.{typeName}"
            : $"{request.ObjectName}.{typeName}";

        var sanitized = new string(baseName.Trim().Select(c =>
            c == '/' || c == '\\' || Array.IndexOf(InvalidFileNameChars, c) >= 0 ? '_' : c).ToArray()).Trim();

        if (string.IsNullOrEmpty(sanitized))
            return "script.sql";

        return sanitized.EndsWith(".sql", StringComparison.OrdinalIgnoreCase)
            ? sanitized
            : sanitized + ".sql";
    }

    public static string GetTypeLabelKey(ScriptAsObjectType objectType) => objectType switch
    {
        ScriptAsObjectType.Database => "ScriptObjectTypeDatabase",
        ScriptAsObjectType.Table => "ScriptObjectTypeTable",
        ScriptAsObjectType.View => "ScriptObjectTypeView",
        ScriptAsObjectType.StoredProcedure => "ScriptObjectTypeStoredProcedure",
        ScriptAsObjectType.ScalarFunction or ScriptAsObjectType.TableValuedFunction => "ScriptObjectTypeFunction",
        ScriptAsObjectType.Trigger or ScriptAsObjectType.DatabaseTrigger => "ScriptObjectTypeTrigger",
        ScriptAsObjectType.Login => "ScriptObjectTypeLogin",
        ScriptAsObjectType.Index => "ScriptObjectTypeIndex",
        ScriptAsObjectType.Key => "ScriptObjectTypeKey",
        ScriptAsObjectType.Constraint => "ScriptObjectTypeConstraint",
        ScriptAsObjectType.Statistics => "ScriptObjectTypeStatistics",
        ScriptAsObjectType.Synonym => "ScriptObjectTypeSynonym",
        ScriptAsObjectType.Sequence => "ScriptObjectTypeSequence",
        ScriptAsObjectType.Type => "ScriptObjectTypeType",
        ScriptAsObjectType.Schema => "ScriptObjectTypeSchema",
        ScriptAsObjectType.DatabaseRole => "ScriptObjectTypeDatabaseRole",
        ScriptAsObjectType.ServerRole => "ScriptObjectTypeServerRole",
        ScriptAsObjectType.User => "ScriptObjectTypeUser",
        ScriptAsObjectType.Session => "ScriptObjectTypeSession",
        _ => "ScriptObjectTypeObject"
    };

    public static string GetDefaultTypeDisplayName(ScriptAsObjectType objectType) => objectType switch
    {
        ScriptAsObjectType.Database => "Database",
        ScriptAsObjectType.Table => "Table",
        ScriptAsObjectType.View => "View",
        ScriptAsObjectType.StoredProcedure => "Stored Procedure",
        ScriptAsObjectType.ScalarFunction or ScriptAsObjectType.TableValuedFunction => "Function",
        ScriptAsObjectType.Trigger or ScriptAsObjectType.DatabaseTrigger => "Trigger",
        ScriptAsObjectType.Login => "Login",
        ScriptAsObjectType.Index => "Index",
        ScriptAsObjectType.Key => "Key",
        ScriptAsObjectType.Constraint => "Constraint",
        ScriptAsObjectType.Statistics => "Statistic",
        ScriptAsObjectType.Synonym => "Synonym",
        ScriptAsObjectType.Sequence => "Sequence",
        ScriptAsObjectType.Type => "Type",
        ScriptAsObjectType.Schema => "Schema",
        ScriptAsObjectType.DatabaseRole => "Database Role",
        ScriptAsObjectType.ServerRole => "Server Role",
        ScriptAsObjectType.User => "User",
        ScriptAsObjectType.Session => "Session",
        _ => "Object"
    };

    private static ScriptAsObjectType? MapNodeKind(ObjectExplorerNode node) => node.Kind switch
    {
        ObjectExplorerNodeKind.StoredProcedure => ScriptAsObjectType.StoredProcedure,
        ObjectExplorerNodeKind.ScalarFunction => ScriptAsObjectType.ScalarFunction,
        ObjectExplorerNodeKind.TableValuedFunction => ScriptAsObjectType.TableValuedFunction,
        ObjectExplorerNodeKind.Trigger or ObjectExplorerNodeKind.DisabledTrigger
            when node.Parent?.FolderKind == ObjectExplorerFolderKind.ServerTriggers => null,
        ObjectExplorerNodeKind.Trigger or ObjectExplorerNodeKind.DisabledTrigger =>
            node.Parent?.Parent?.FolderKind is ObjectExplorerFolderKind.Table or ObjectExplorerFolderKind.View
                ? ScriptAsObjectType.Trigger
                : ScriptAsObjectType.DatabaseTrigger,
        ObjectExplorerNodeKind.Login or ObjectExplorerNodeKind.DisabledLogin => ScriptAsObjectType.Login,
        ObjectExplorerNodeKind.User or ObjectExplorerNodeKind.DisabledUser => ScriptAsObjectType.User,
        ObjectExplorerNodeKind.Role or ObjectExplorerNodeKind.ApplicationRole =>
            string.IsNullOrWhiteSpace(ResolveDatabaseName(node))
                ? ScriptAsObjectType.ServerRole
                : ScriptAsObjectType.DatabaseRole,
        ObjectExplorerNodeKind.Schema => ScriptAsObjectType.Schema,
        ObjectExplorerNodeKind.Index or ObjectExplorerNodeKind.ClusteredIndex
            or ObjectExplorerNodeKind.ColumnStoreIndex or ObjectExplorerNodeKind.DisabledIndex => ScriptAsObjectType.Index,
        ObjectExplorerNodeKind.PrimaryKey or ObjectExplorerNodeKind.ForeignKey => ScriptAsObjectType.Key,
        ObjectExplorerNodeKind.UniqueKey or ObjectExplorerNodeKind.CheckConstraint
            or ObjectExplorerNodeKind.DefaultConstraint => ScriptAsObjectType.Constraint,
        ObjectExplorerNodeKind.Statistics => ScriptAsObjectType.Statistics,
        ObjectExplorerNodeKind.Synonym => ScriptAsObjectType.Synonym,
        ObjectExplorerNodeKind.Sequence => ScriptAsObjectType.Sequence,
        ObjectExplorerNodeKind.DataType or ObjectExplorerNodeKind.TableType => ScriptAsObjectType.Type,
        ObjectExplorerNodeKind.RunningEventSession or ObjectExplorerNodeKind.StoppedEventSession
            or ObjectExplorerNodeKind.EventSession => ScriptAsObjectType.Session,
        _ => null
    };

    private static string ResolveObjectName(ObjectExplorerNode node) =>
        !string.IsNullOrWhiteSpace(node.ObjectName) ? node.ObjectName : node.BaseText;

    private static string? ResolveDatabaseName(ObjectExplorerNode node)
    {
        for (var current = node; current != null; current = current.Parent)
        {
            if (!string.IsNullOrWhiteSpace(current.DatabaseName))
                return current.DatabaseName;
        }
        return null;
    }

    private static (string? ParentSchema, string? ParentObject) ResolveParentTableOrView(ObjectExplorerNode node)
    {
        for (var current = node.Parent; current != null; current = current.Parent)
        {
            if (current.FolderKind is ObjectExplorerFolderKind.Table or ObjectExplorerFolderKind.View)
                return (current.SchemaName, ResolveObjectName(current));
        }
        return (null, null);
    }
}
