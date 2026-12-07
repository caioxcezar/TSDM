namespace Tsdm.Core;

/// <summary>Filterable property rows in the Object Explorer Filter Settings dialog (OE-005 §5).</summary>
public enum ObjectExplorerFilterProperty
{
    Name,
    Schema
}

/// <summary>Comparison operators for Object Explorer folder filter criteria (OE-005 §5; D-FILTER-TABLES).</summary>
public enum ObjectExplorerFilterOperator
{
    Equals,
    Contains,
    DoesNotContain
}

/// <summary>One filter criterion row entered in Filter Settings (OE-005 §5, §7).</summary>
public sealed record ObjectExplorerFilterCriterion(
    ObjectExplorerFilterProperty Property,
    ObjectExplorerFilterOperator Operator,
    string Value)
{
    public bool IsActive => !string.IsNullOrEmpty(Value);
}

/// <summary>Metadata describing one row in the Filter Settings criteria grid (OE-005 §5; D-FILTER-TABLES).</summary>
public sealed record ObjectExplorerFilterPropertyDefinition(
    ObjectExplorerFilterProperty Property,
    string LabelKey,
    string DefaultLabel,
    string DescriptionKey,
    string DefaultDescription,
    ObjectExplorerFilterOperator DefaultOperator,
    IReadOnlyList<ObjectExplorerFilterOperator> AllowedOperators);

/// <summary>Session-only filter criteria attached to one Object Explorer folder node (OE-005 §5, §7).</summary>
public sealed record ObjectExplorerFolderFilter
{
    private static readonly IReadOnlyList<ObjectExplorerFilterOperator> TextOperators =
    [
        ObjectExplorerFilterOperator.Equals,
        ObjectExplorerFilterOperator.Contains,
        ObjectExplorerFilterOperator.DoesNotContain
    ];

    private static readonly ObjectExplorerFilterPropertyDefinition NameDefinition = new(
        Property: ObjectExplorerFilterProperty.Name,
        LabelKey: "FilterPropertyName",
        DefaultLabel: "Name",
        DescriptionKey: "FilterPropertyNameDescription",
        DefaultDescription: "Include or exclude objects based on the name or part of a name.",
        DefaultOperator: ObjectExplorerFilterOperator.Contains,
        AllowedOperators: TextOperators);

    private static readonly ObjectExplorerFilterPropertyDefinition SchemaDefinition = new(
        Property: ObjectExplorerFilterProperty.Schema,
        LabelKey: "FilterPropertySchema",
        DefaultLabel: "Schema",
        DescriptionKey: "FilterPropertySchemaDescription",
        DefaultDescription: "Include or exclude objects based on the schema or part of a schema name.",
        DefaultOperator: ObjectExplorerFilterOperator.Contains,
        AllowedOperators: TextOperators);

    private static readonly IReadOnlyList<ObjectExplorerFilterPropertyDefinition> NameOnlyProperties =
    [
        NameDefinition
    ];

    private static readonly IReadOnlyList<ObjectExplorerFilterPropertyDefinition> NameAndSchemaProperties =
    [
        NameDefinition,
        SchemaDefinition
    ];

    public static ObjectExplorerFolderFilter Empty { get; } = new([]);

    private ObjectExplorerFolderFilter(IReadOnlyList<ObjectExplorerFilterCriterion> criteria)
    {
        Criteria = criteria;
    }

    /// <summary>Active (non-empty) criteria combined with AND (OE-005 §7.5).</summary>
    public IReadOnlyList<ObjectExplorerFilterCriterion> Criteria { get; }

    public bool HasActiveCriteria => Criteria.Count > 0;

    public bool IsEmpty => Criteria.Count == 0;

    public static ObjectExplorerFolderFilter Create(IEnumerable<ObjectExplorerFilterCriterion> criteria)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        var active = criteria.Where(static criterion => criterion.IsActive).ToArray();
        return active.Length == 0 ? Empty : new ObjectExplorerFolderFilter(active);
    }

    public ObjectExplorerFilterCriterion? GetCriterion(ObjectExplorerFilterProperty property) =>
        Criteria.FirstOrDefault(criterion => criterion.Property == property);

    /// <summary>Returns the filterable property rows for <paramref name="folderKind"/> (OE-005 §5).</summary>
    public static IReadOnlyList<ObjectExplorerFilterPropertyDefinition> GetPropertiesForFolder(
        ObjectExplorerFolderKind folderKind) => folderKind switch
        {
            ObjectExplorerFolderKind.Tables
                or ObjectExplorerFolderKind.Views
                or ObjectExplorerFolderKind.StoredProcedures
                or ObjectExplorerFolderKind.TableValuedFunctions
                or ObjectExplorerFolderKind.ScalarValuedFunctions
                or ObjectExplorerFolderKind.AggregateFunctions
                or ObjectExplorerFolderKind.Synonyms
                or ObjectExplorerFolderKind.Sequences
                or ObjectExplorerFolderKind.Types
                or ObjectExplorerFolderKind.UserDefinedDataTypes
                or ObjectExplorerFolderKind.UserDefinedTableTypes
                or ObjectExplorerFolderKind.SystemTables
                or ObjectExplorerFolderKind.SystemViews
                or ObjectExplorerFolderKind.SystemStoredProcedures => NameAndSchemaProperties,

            ObjectExplorerFolderKind.Databases
                or ObjectExplorerFolderKind.Users
                or ObjectExplorerFolderKind.Schemas
                or ObjectExplorerFolderKind.DatabaseRoles
                or ObjectExplorerFolderKind.ApplicationRoles
                or ObjectExplorerFolderKind.Logins
                or ObjectExplorerFolderKind.ServerRoles
                or ObjectExplorerFolderKind.Indexes => NameOnlyProperties,

            _ => []
        };

    public static bool SupportsFolder(ObjectExplorerFolderKind folderKind) =>
        GetPropertiesForFolder(folderKind).Count > 0;

    public static string GetOperatorLabelKey(ObjectExplorerFilterOperator op) => op switch
    {
        ObjectExplorerFilterOperator.Equals => "FilterOperatorEquals",
        ObjectExplorerFilterOperator.Contains => "FilterOperatorContains",
        ObjectExplorerFilterOperator.DoesNotContain => "FilterOperatorDoesNotContain",
        _ => "FilterOperatorContains"
    };

    public static string GetDefaultOperatorLabel(ObjectExplorerFilterOperator op) => op switch
    {
        ObjectExplorerFilterOperator.Equals => "Equals",
        ObjectExplorerFilterOperator.Contains => "Contains",
        ObjectExplorerFilterOperator.DoesNotContain => "Does not contain",
        _ => "Contains"
    };

    /// <summary>Escapes SQL Server <c>LIKE</c> wildcard characters using backslash (<c>ESCAPE N'\'</c>)
    /// so user-entered <c>%</c>, <c>_</c>, <c>[</c>, and <c>\</c> match literally (OE-005 §7.6).</summary>
    public static string EscapeLikeLiteral(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return value
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal)
            .Replace("[", "\\[", StringComparison.Ordinal);
    }

    /// <summary>Evaluates all active criteria against an object's name and optional schema using
    /// case-insensitive literal comparison combined with AND (OE-005 §7.5, §7.6).</summary>
    public bool Matches(string? name, string? schema = null)
    {
        foreach (var criterion in Criteria)
        {
            var actual = criterion.Property switch
            {
                ObjectExplorerFilterProperty.Name => name,
                ObjectExplorerFilterProperty.Schema => schema,
                _ => null
            };

            if (!MatchesText(actual, criterion.Operator, criterion.Value))
                return false;
        }

        return true;
    }

    private static bool MatchesText(string? actual, ObjectExplorerFilterOperator op, string expected)
    {
        var text = actual ?? string.Empty;
        return op switch
        {
            ObjectExplorerFilterOperator.Equals =>
                string.Equals(text, expected, StringComparison.OrdinalIgnoreCase),
            ObjectExplorerFilterOperator.Contains =>
                text.Contains(expected, StringComparison.OrdinalIgnoreCase),
            ObjectExplorerFilterOperator.DoesNotContain =>
                !text.Contains(expected, StringComparison.OrdinalIgnoreCase),
            _ => true
        };
    }

    public bool Equals(ObjectExplorerFolderFilter? other) =>
        other is not null && Criteria.SequenceEqual(other.Criteria);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var criterion in Criteria)
            hash.Add(criterion);
        return hash.ToHashCode();
    }
}
