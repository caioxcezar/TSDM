using System.Data;
using Microsoft.Data.SqlClient;
using Tsdm.Core;

namespace Tsdm.Data;

/// <summary>SQL expressions a folder query compares for each Filter Settings property (OE-005 §9).
/// A <see langword="null"/> expression means the folder does not filter on that property.</summary>
internal sealed record ObjectExplorerFilterColumns(
    string Name,
    string? Schema = null,
    string? Owner = null,
    string? CreateDate = null)
{
    /// <summary>Schema-scoped object in <c>sys.objects</c> aliased <paramref name="alias"/>, joined to
    /// <c>sys.schemas AS s</c>. Owner resolves the schema owner when the object has none (OE-005 §9).</summary>
    public static ObjectExplorerFilterColumns SchemaObject(string alias) => new(
        $"{alias}.name",
        "s.name",
        $"USER_NAME(OBJECTPROPERTY({alias}.object_id, 'OwnerId'))",
        $"{alias}.create_date");

    /// <summary><c>sys.types AS t</c>; the catalog has no creation date.</summary>
    public static ObjectExplorerFilterColumns UserDefinedDataType { get; } = new(
        "t.name",
        "s.name",
        "USER_NAME(COALESCE(t.principal_id, s.principal_id))");

    /// <summary><c>sys.table_types AS tt</c>; the creation date comes from the type's backing table object.</summary>
    public static ObjectExplorerFilterColumns UserDefinedTableType { get; } = new(
        "tt.name",
        "s.name",
        "USER_NAME(COALESCE(tt.principal_id, s.principal_id))",
        "(SELECT o.create_date FROM sys.objects AS o WHERE o.object_id = tt.type_table_object_id)");

    /// <summary>Unaliased <c>sys.database_principals</c> row (roles, application roles).</summary>
    public static ObjectExplorerFilterColumns DatabasePrincipal { get; } = new(
        "name",
        Owner: "USER_NAME(owning_principal_id)",
        CreateDate: "create_date");

    public string? For(ObjectExplorerFilterProperty property) => property switch
    {
        ObjectExplorerFilterProperty.Name => Name,
        ObjectExplorerFilterProperty.Schema => Schema,
        ObjectExplorerFilterProperty.Owner => Owner,
        ObjectExplorerFilterProperty.CreationDate => CreateDate,
        _ => null
    };
}

/// <summary>Typed parameter for a filter predicate built by <c>ApplyFilterToSql</c>.</summary>
internal readonly record struct ObjectExplorerFilterParameter(string Name, SqlDbType Type, object Value)
{
    public SqlParameter ToSqlParameter() => Type == SqlDbType.NVarChar
        ? new SqlParameter(Name, SqlDbType.NVarChar, 4000) { Value = Value }
        : new SqlParameter(Name, Type) { Value = Value };
}
