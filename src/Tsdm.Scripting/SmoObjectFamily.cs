namespace Tsdm.Scripting;

/// <summary>Object families for Script As action mapping (OE-006 §5).</summary>
public enum SmoObjectFamily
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

/// <summary>Identifies a server or database object to script through <see cref="SmoScripter"/>.</summary>
public sealed record SmoObjectTarget(
    SmoObjectFamily Family,
    string DatabaseName,
    string ObjectName,
    string? SchemaName = null,
    string? ParentSchemaName = null,
    string? ParentObjectName = null)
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

/// <summary>Action availability and display names for <see cref="SmoObjectFamily"/> (OE-006 §5).</summary>
public static class SmoObjectFamilyMetadata
{
    /// <summary>Returns true for SQL module object families (view, procedure, function, trigger).</summary>
    public static bool IsModule(SmoObjectFamily family) => family is
        SmoObjectFamily.View or
        SmoObjectFamily.StoredProcedure or
        SmoObjectFamily.ScalarFunction or
        SmoObjectFamily.TableValuedFunction or
        SmoObjectFamily.Trigger or
        SmoObjectFamily.DatabaseTrigger;

    /// <summary>Returns whether <paramref name="action"/> is enabled for <paramref name="family"/>
    /// according to the OE-006 §5 availability matrix.</summary>
    public static bool IsDdlActionSupported(
        SmoObjectFamily family,
        SmoDdlAction action,
        bool isSystemObject = false,
        bool isIndexStatistic = false)
    {
        if (isSystemObject)
            return false;
        if (family == SmoObjectFamily.Statistics && isIndexStatistic)
            return false;

        return action switch
        {
            SmoDdlAction.Create or SmoDdlAction.Drop or SmoDdlAction.DropAndCreate => true,
            SmoDdlAction.Alter or SmoDdlAction.CreateOrAlter => IsModule(family),
            _ => false
        };
    }

    /// <summary>Returns whether <paramref name="action"/> is enabled for <paramref name="family"/>
    /// according to the OE-006 §5 availability matrix.</summary>
    public static bool IsTemplateActionSupported(
        SmoObjectFamily family,
        SmoTemplateAction action,
        bool isSystemObject = false,
        bool isIndexStatistic = false)
    {
        if (family == SmoObjectFamily.Statistics && isIndexStatistic)
            return false;

        if (isSystemObject)
        {
            return action switch
            {
                SmoTemplateAction.Select => family is
                    SmoObjectFamily.Table or
                    SmoObjectFamily.View or
                    SmoObjectFamily.ScalarFunction or
                    SmoObjectFamily.TableValuedFunction,
                SmoTemplateAction.Execute => family == SmoObjectFamily.StoredProcedure,
                _ => false
            };
        }

        return action switch
        {
            SmoTemplateAction.Select => family is
                SmoObjectFamily.Table or
                SmoObjectFamily.View or
                SmoObjectFamily.ScalarFunction or
                SmoObjectFamily.TableValuedFunction,
            SmoTemplateAction.Insert or SmoTemplateAction.Update or SmoTemplateAction.Delete => family is
                SmoObjectFamily.Table or
                SmoObjectFamily.View,
            SmoTemplateAction.Execute => family == SmoObjectFamily.StoredProcedure,
            _ => false
        };
    }

    /// <summary>Returns the OE-006 §5 display type name used in menus and error headers.</summary>
    public static string GetDisplayTypeName(SmoObjectFamily family) => family switch
    {
        SmoObjectFamily.Database => "Database",
        SmoObjectFamily.Table => "Table",
        SmoObjectFamily.View => "View",
        SmoObjectFamily.StoredProcedure => "Stored Procedure",
        SmoObjectFamily.ScalarFunction or SmoObjectFamily.TableValuedFunction => "Function",
        SmoObjectFamily.Trigger or SmoObjectFamily.DatabaseTrigger => "Trigger",
        SmoObjectFamily.Login => "Login",
        SmoObjectFamily.Index => "Index",
        SmoObjectFamily.Key => "Key",
        SmoObjectFamily.Constraint => "Constraint",
        SmoObjectFamily.Statistics => "Statistics",
        SmoObjectFamily.Synonym => "Synonym",
        SmoObjectFamily.Sequence => "Sequence",
        SmoObjectFamily.Type => "Type",
        SmoObjectFamily.Schema => "Schema",
        SmoObjectFamily.DatabaseRole => "Database Role",
        SmoObjectFamily.ServerRole => "Server Role",
        SmoObjectFamily.User => "User",
        SmoObjectFamily.Session => "Session",
        _ => "Object"
    };
}
