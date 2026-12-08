using System.Globalization;

namespace Tsdm.Core;

/// <summary>Filterable property rows in the Object Explorer Filter Settings dialog (OE-005 §5).</summary>
public enum ObjectExplorerFilterProperty
{
    Name,
    Schema,
    Owner,
    CreationDate
}

/// <summary>Kind of value editor a Filter Settings row uses (OE-005 §5).</summary>
public enum ObjectExplorerFilterValueKind
{
    Text,
    Date
}

/// <summary>Comparison operators for Object Explorer folder filter criteria (OE-005 §5; D-FILTER-TABLES).</summary>
public enum ObjectExplorerFilterOperator
{
    Equals,
    Contains,
    DoesNotContain,
    DoesNotEqual,
    LessThan,
    LessThanOrEqual,
    GreaterThan,
    GreaterThanOrEqual,
    Between,
    NotBetween
}

/// <summary>One filter criterion row entered in Filter Settings (OE-005 §5, §7). Date values use
/// <see cref="ObjectExplorerFolderFilter.DateFormat"/>; <paramref name="SecondValue"/> is the upper
/// date for <c>Between</c> and <c>Not between</c>.</summary>
public sealed record ObjectExplorerFilterCriterion(
    ObjectExplorerFilterProperty Property,
    ObjectExplorerFilterOperator Operator,
    string Value,
    string? SecondValue = null)
{
    public bool IsActive => !string.IsNullOrEmpty(Value) || !string.IsNullOrEmpty(SecondValue);

    /// <summary>True when the operator takes two values (<c>Between</c>, <c>Not between</c>).</summary>
    public bool IsRange => ObjectExplorerFolderFilter.IsRangeOperator(Operator);
}

/// <summary>Half-open creation-date range produced by a date criterion: objects match when
/// <c>From &lt;= date &lt; Before</c> (either bound may be open); <see cref="Negate"/> inverts the
/// match for <c>Not between</c> (OE-005 §5, §9).</summary>
public readonly record struct ObjectExplorerFilterDateRange(DateTime? From, DateTime? Before, bool Negate)
{
    public bool Contains(DateTime value)
    {
        var inside = (From is not { } from || value >= from) && (Before is not { } before || value < before);
        return inside != Negate;
    }
}

/// <summary>Metadata describing one row in the Filter Settings criteria grid (OE-005 §5; D-FILTER-TABLES).</summary>
public sealed record ObjectExplorerFilterPropertyDefinition(
    ObjectExplorerFilterProperty Property,
    string LabelKey,
    string DefaultLabel,
    string DescriptionKey,
    string DefaultDescription,
    ObjectExplorerFilterOperator DefaultOperator,
    IReadOnlyList<ObjectExplorerFilterOperator> AllowedOperators,
    ObjectExplorerFilterValueKind ValueKind = ObjectExplorerFilterValueKind.Text);

/// <summary>Session-only filter criteria attached to one Object Explorer folder node (OE-005 §5, §7).</summary>
public sealed record ObjectExplorerFolderFilter
{
    private static readonly IReadOnlyList<ObjectExplorerFilterOperator> TextOperators =
    [
        ObjectExplorerFilterOperator.Equals,
        ObjectExplorerFilterOperator.Contains,
        ObjectExplorerFilterOperator.DoesNotContain
    ];

    /// <summary>Invariant text format of date criterion values.</summary>
    public const string DateFormat = "yyyy-MM-dd";

    private static readonly IReadOnlyList<ObjectExplorerFilterOperator> EqualityOperators =
    [
        ObjectExplorerFilterOperator.Equals,
        ObjectExplorerFilterOperator.DoesNotEqual
    ];

    private static readonly IReadOnlyList<ObjectExplorerFilterOperator> DateOperators =
    [
        ObjectExplorerFilterOperator.Equals,
        ObjectExplorerFilterOperator.LessThan,
        ObjectExplorerFilterOperator.LessThanOrEqual,
        ObjectExplorerFilterOperator.GreaterThan,
        ObjectExplorerFilterOperator.GreaterThanOrEqual,
        ObjectExplorerFilterOperator.Between,
        ObjectExplorerFilterOperator.NotBetween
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

    private static readonly ObjectExplorerFilterPropertyDefinition OwnerDefinition = new(
        Property: ObjectExplorerFilterProperty.Owner,
        LabelKey: "FilterPropertyOwner",
        DefaultLabel: "Owner",
        DescriptionKey: "FilterPropertyOwnerDescription",
        DefaultDescription: "Include or exclude objects based on the name of their owner.",
        DefaultOperator: ObjectExplorerFilterOperator.Equals,
        AllowedOperators: EqualityOperators);

    private static readonly ObjectExplorerFilterPropertyDefinition CreationDateDefinition = new(
        Property: ObjectExplorerFilterProperty.CreationDate,
        LabelKey: "FilterPropertyCreationDate",
        DefaultLabel: "Creation Date",
        DescriptionKey: "FilterPropertyCreationDateDescription",
        DefaultDescription: "Include or exclude objects based on the date they were created.",
        DefaultOperator: ObjectExplorerFilterOperator.Equals,
        AllowedOperators: DateOperators,
        ValueKind: ObjectExplorerFilterValueKind.Date);

    private static readonly IReadOnlyList<ObjectExplorerFilterPropertyDefinition> NameOnlyProperties =
    [
        NameDefinition
    ];

    private static readonly IReadOnlyList<ObjectExplorerFilterPropertyDefinition> NameAndSchemaProperties =
    [
        NameDefinition,
        SchemaDefinition
    ];

    private static readonly IReadOnlyList<ObjectExplorerFilterPropertyDefinition> SchemaObjectProperties =
    [
        NameDefinition,
        SchemaDefinition,
        OwnerDefinition,
        CreationDateDefinition
    ];

    // sys.types has no creation date, so user-defined data types offer Owner without Creation Date.
    private static readonly IReadOnlyList<ObjectExplorerFilterPropertyDefinition> NameSchemaOwnerProperties =
    [
        NameDefinition,
        SchemaDefinition,
        OwnerDefinition
    ];

    private static readonly IReadOnlyList<ObjectExplorerFilterPropertyDefinition> NameOwnerDateProperties =
    [
        NameDefinition,
        OwnerDefinition,
        CreationDateDefinition
    ];

    // sys.schemas has no creation date.
    private static readonly IReadOnlyList<ObjectExplorerFilterPropertyDefinition> NameOwnerProperties =
    [
        NameDefinition,
        OwnerDefinition
    ];

    private static readonly IReadOnlyList<ObjectExplorerFilterPropertyDefinition> NameDateProperties =
    [
        NameDefinition,
        CreationDateDefinition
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
                or ObjectExplorerFolderKind.UserDefinedTableTypes => SchemaObjectProperties,

            ObjectExplorerFolderKind.UserDefinedDataTypes => NameSchemaOwnerProperties,

            ObjectExplorerFolderKind.Types
                or ObjectExplorerFolderKind.SystemTables
                or ObjectExplorerFolderKind.SystemViews
                or ObjectExplorerFolderKind.SystemStoredProcedures => NameAndSchemaProperties,

            ObjectExplorerFolderKind.Databases
                or ObjectExplorerFolderKind.Users
                or ObjectExplorerFolderKind.DatabaseRoles
                or ObjectExplorerFolderKind.ApplicationRoles => NameOwnerDateProperties,

            ObjectExplorerFolderKind.Schemas => NameOwnerProperties,

            ObjectExplorerFolderKind.Logins => NameDateProperties,

            ObjectExplorerFolderKind.ServerRoles
                or ObjectExplorerFolderKind.Indexes => NameOnlyProperties,

            _ => []
        };

    public static bool SupportsFolder(ObjectExplorerFolderKind folderKind) =>
        GetPropertiesForFolder(folderKind).Count > 0;

    public static string GetOperatorLabelKey(ObjectExplorerFilterOperator op) => "FilterOperator" + op;

    public static string GetDefaultOperatorLabel(ObjectExplorerFilterOperator op) => op switch
    {
        ObjectExplorerFilterOperator.Equals => "Equals",
        ObjectExplorerFilterOperator.Contains => "Contains",
        ObjectExplorerFilterOperator.DoesNotContain => "Does not contain",
        ObjectExplorerFilterOperator.DoesNotEqual => "Does not equal",
        ObjectExplorerFilterOperator.LessThan => "Less than",
        ObjectExplorerFilterOperator.LessThanOrEqual => "Less than or equal",
        ObjectExplorerFilterOperator.GreaterThan => "Greater than",
        ObjectExplorerFilterOperator.GreaterThanOrEqual => "Greater than or equal",
        ObjectExplorerFilterOperator.Between => "Between",
        ObjectExplorerFilterOperator.NotBetween => "Not between",
        _ => op.ToString()
    };

    public static bool IsRangeOperator(ObjectExplorerFilterOperator op) =>
        op is ObjectExplorerFilterOperator.Between or ObjectExplorerFilterOperator.NotBetween;

    public static ObjectExplorerFilterValueKind GetValueKind(ObjectExplorerFilterProperty property) =>
        property == ObjectExplorerFilterProperty.CreationDate
            ? ObjectExplorerFilterValueKind.Date
            : ObjectExplorerFilterValueKind.Text;

    /// <summary>Formats a date criterion value in the invariant <see cref="DateFormat"/>.</summary>
    public static string FormatDate(DateOnly date) => date.ToString(DateFormat, CultureInfo.InvariantCulture);

    /// <summary>Parses a date criterion value: the invariant <see cref="DateFormat"/> first, then the
    /// current culture's date format (OE-005 §7.11).</summary>
    public static bool TryParseDate(string? text, out DateOnly date)
    {
        date = default;
        if (string.IsNullOrWhiteSpace(text))
            return false;

        var trimmed = text.Trim();
        return DateOnly.TryParseExact(trimmed, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out date)
            || DateOnly.TryParse(trimmed, CultureInfo.CurrentCulture, DateTimeStyles.None, out date);
    }

    /// <summary>True when an active criterion can be evaluated: date values parse and range
    /// operators have both dates (OE-005 §7.11).</summary>
    public static bool IsValid(ObjectExplorerFilterCriterion criterion) =>
        GetValueKind(criterion.Property) != ObjectExplorerFilterValueKind.Date || TryGetDateRange(criterion, out _);

    /// <summary>Converts a Creation Date criterion into a half-open range. Dates compare by whole
    /// day: <c>Equals d</c> matches any time on <c>d</c>, <c>Less than or equal d</c> includes all
    /// of <c>d</c>, and <c>Between a and b</c> includes all of both days (OE-005 §5, §9).</summary>
    public static bool TryGetDateRange(ObjectExplorerFilterCriterion criterion, out ObjectExplorerFilterDateRange range)
    {
        ArgumentNullException.ThrowIfNull(criterion);
        range = default;
        if (!TryParseDate(criterion.Value, out var first))
            return false;

        var day = first.ToDateTime(TimeOnly.MinValue);
        var nextDay = NextDay(first);
        switch (criterion.Operator)
        {
            case ObjectExplorerFilterOperator.Equals:
                range = new(day, nextDay, false);
                return true;
            case ObjectExplorerFilterOperator.LessThan:
                range = new(null, day, false);
                return true;
            case ObjectExplorerFilterOperator.LessThanOrEqual:
                range = new(null, nextDay, false);
                return true;
            case ObjectExplorerFilterOperator.GreaterThan:
                if (nextDay is null)
                    range = new(day, day, false);
                else
                    range = new(nextDay, null, false);
                return true;
            case ObjectExplorerFilterOperator.GreaterThanOrEqual:
                range = new(day, null, false);
                return true;
            case ObjectExplorerFilterOperator.Between:
            case ObjectExplorerFilterOperator.NotBetween:
                if (!TryParseDate(criterion.SecondValue, out var second))
                    return false;
                var (low, high) = first <= second ? (first, second) : (second, first);
                range = new(
                    low.ToDateTime(TimeOnly.MinValue),
                    NextDay(high),
                    criterion.Operator == ObjectExplorerFilterOperator.NotBetween);
                return true;
            default:
                return false;
        }
    }

    // The day after DateOnly.MaxValue is unrepresentable; an open upper bound covers it.
    private static DateTime? NextDay(DateOnly date) =>
        date == DateOnly.MaxValue ? null : date.AddDays(1).ToDateTime(TimeOnly.MinValue);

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

    /// <summary>Evaluates all active criteria against an object's name, schema, owner and creation
    /// date using case-insensitive literal text comparison combined with AND (OE-005 §7.5, §7.6).</summary>
    public bool Matches(string? name, string? schema = null, string? owner = null, DateTime? createDate = null)
    {
        foreach (var criterion in Criteria)
        {
            if (criterion.Property == ObjectExplorerFilterProperty.CreationDate)
            {
                if (!TryGetDateRange(criterion, out var range))
                    continue;
                if (createDate is not { } created || !range.Contains(created))
                    return false;
                continue;
            }

            var actual = criterion.Property switch
            {
                ObjectExplorerFilterProperty.Name => name,
                ObjectExplorerFilterProperty.Schema => schema,
                ObjectExplorerFilterProperty.Owner => owner,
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
            ObjectExplorerFilterOperator.DoesNotEqual =>
                !string.Equals(text, expected, StringComparison.OrdinalIgnoreCase),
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
