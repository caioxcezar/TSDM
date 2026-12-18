namespace Tsdm.Core;

/// <summary>A catalog match and the identity needed to locate it in Object Explorer.</summary>
public sealed record ObjectExplorerSearchResult(
    string Name,
    string? Schema,
    string Type,
    string TypeDescription,
    int ObjectId,
    bool IsSystem,
    string? ParentName,
    string? ParentType,
    string Database)
{
    public string QualifiedName => Qualify(Name);

    public string? TypeLabelKey => Type switch
    {
        "INDEX" => "ObjectExplorerDetailsSearchIndex",
        "U" or "S" or "ET" => "ObjectExplorerDetailsSearchTable",
        "V" => "ObjectExplorerDetailsSearchView",
        "P" or "PC" or "RF" or "X" => "ObjectExplorerDetailsSearchProcedure",
        "IF" or "TF" or "FT" or "FN" or "FS" or "AF" => "ObjectExplorerDetailsSearchFunction",
        _ => null
    };

    internal ObjectExplorerNodeKind NodeKind => Type switch
    {
        "INDEX" => ObjectExplorerNodeKind.Index,
        "S" => ObjectExplorerNodeKind.SystemTable,
        "U" or "ET" => ObjectExplorerNodeKind.Table,
        "V" => ObjectExplorerNodeKind.View,
        "P" or "PC" or "RF" or "X" => ObjectExplorerNodeKind.StoredProcedure,
        "IF" or "TF" or "FT" => ObjectExplorerNodeKind.TableValuedFunction,
        "FN" or "FS" => ObjectExplorerNodeKind.ScalarFunction,
        "AF" => ObjectExplorerNodeKind.AggregateFunction,
        "SN" => ObjectExplorerNodeKind.Synonym,
        "SO" => ObjectExplorerNodeKind.Sequence,
        _ => ObjectExplorerNodeKind.Unknown
    };

    internal ObjectExplorerFolderKind[] Folders => (ParentType ?? Type) switch
    {
        "S" => [ObjectExplorerFolderKind.Tables, ObjectExplorerFolderKind.SystemTables],
        "U" when IsSystem => [ObjectExplorerFolderKind.Tables, ObjectExplorerFolderKind.SystemTables],
        "U" => [ObjectExplorerFolderKind.Tables],
        "ET" => [ObjectExplorerFolderKind.Tables, ObjectExplorerFolderKind.ExternalTables],
        "V" when IsSystem => [ObjectExplorerFolderKind.Views, ObjectExplorerFolderKind.SystemViews],
        "V" => [ObjectExplorerFolderKind.Views],
        "P" or "PC" or "RF" or "X" when IsSystem =>
            [ObjectExplorerFolderKind.Programmability, ObjectExplorerFolderKind.StoredProcedures, ObjectExplorerFolderKind.SystemStoredProcedures],
        "P" or "PC" or "RF" or "X" => [ObjectExplorerFolderKind.Programmability, ObjectExplorerFolderKind.StoredProcedures],
        "IF" or "TF" or "FT" => [ObjectExplorerFolderKind.Programmability, ObjectExplorerFolderKind.Functions, ObjectExplorerFolderKind.TableValuedFunctions],
        "FN" or "FS" => [ObjectExplorerFolderKind.Programmability, ObjectExplorerFolderKind.Functions, ObjectExplorerFolderKind.ScalarValuedFunctions],
        "AF" => [ObjectExplorerFolderKind.Programmability, ObjectExplorerFolderKind.Functions, ObjectExplorerFolderKind.AggregateFunctions],
        "SN" => [ObjectExplorerFolderKind.Synonyms],
        "SO" => [ObjectExplorerFolderKind.Programmability, ObjectExplorerFolderKind.Sequences],
        _ => []
    };

    internal string Qualify(string name) => Schema == null ? name : Schema + "." + name;
}
