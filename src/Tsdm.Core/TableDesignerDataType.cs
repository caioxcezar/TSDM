using System.Globalization;

namespace Tsdm.Core;

/// <summary>Parsed SQL Server column data type specification used by Table Designer (DLG-008 §5).</summary>
public sealed record TableDesignerDataTypeSpec(
    string BaseType,
    int? Length = null,
    bool IsMax = false,
    int? Precision = null,
    int? Scale = null,
    bool IsUserDefined = false,
    string? CondensedText = null)
{
    public string FormattedText => CondensedText ?? BaseType;
}

/// <summary>Type argument edited separately in Column Properties (DLG-008 §5).</summary>
public enum TableDesignerTypeArgument
{
    Length,
    Precision,
    Scale
}

/// <summary>Standard SQL Server data types with default sizes, user-defined type formatting, and
/// parser/validator for typed column data-type specifications (DLG-008 §5, §7, §11).</summary>
public static class TableDesignerDataTypeCatalog
{
    /// <summary>Default data type assigned when a new column name is committed (DLG-008 §5, §11 #2).</summary>
    public const string DefaultDataType = "nchar(10)";

    /// <summary>Separator used when displaying user-defined types as <c>name:schema</c> † (DLG-008 §5).</summary>
    public const string UserDefinedTypeSeparator = ":";

    /// <summary>Standard SQL Server data types with default length/precision in alphabetical order
    /// (DLG-008 §5).</summary>
    public static IReadOnlyList<string> StandardTypes { get; } =
    [
        "bigint",
        "binary(50)",
        "bit",
        "char(10)",
        "date",
        "datetime",
        "datetime2(7)",
        "datetimeoffset(7)",
        "decimal(18, 0)",
        "float",
        "geography",
        "geometry",
        "hierarchyid",
        "image",
        "int",
        "money",
        "nchar(10)",
        "ntext",
        "numeric(18, 0)",
        "nvarchar(50)",
        "nvarchar(MAX)",
        "real",
        "smalldatetime",
        "smallint",
        "smallmoney",
        "sql_variant",
        "text",
        "time(7)",
        "timestamp",
        "tinyint",
        "uniqueidentifier",
        "varbinary(50)",
        "varbinary(MAX)",
        "varchar(50)",
        "varchar(MAX)",
        "xml"
    ];

    private static readonly HashSet<string> NoArgumentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "bigint",
        "bit",
        "date",
        "datetime",
        "geography",
        "geometry",
        "hierarchyid",
        "image",
        "int",
        "money",
        "ntext",
        "real",
        "rowversion",
        "smalldatetime",
        "smallint",
        "smallmoney",
        "sql_variant",
        "sysname",
        "text",
        "timestamp",
        "tinyint",
        "uniqueidentifier",
        "xml"
    };

    /// <summary>Formats a user-defined type as <c>name:schema</c> † (DLG-008 §5).</summary>
    public static string FormatUserDefinedType(string name, string schema)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(schema);
        return $"{name.Trim()}{UserDefinedTypeSeparator}{schema.Trim()}";
    }

    /// <summary>Builds the full Data Type drop-down list: standard types followed by any user-defined
    /// types (DLG-008 §5).</summary>
    public static IReadOnlyList<string> BuildTypeList(IEnumerable<string>? userDefinedTypes = null)
    {
        if (userDefinedTypes == null)
            return StandardTypes;

        var list = new List<string>(StandardTypes);
        var seen = new HashSet<string>(StandardTypes, StringComparer.OrdinalIgnoreCase);
        foreach (var udt in userDefinedTypes)
        {
            var trimmed = udt?.Trim();
            if (!string.IsNullOrEmpty(trimmed) && seen.Add(trimmed))
                list.Add(trimmed);
        }

        return list;
    }

    /// <summary>Parses and validates a typed or selected data-type string such as <c>nchar(10)</c>,
    /// <c>varchar(120)</c>, <c>nvarchar(MAX)</c>, or <c>decimal(10, 2)</c>.</summary>
    public static bool TryParse(
        string? text,
        out TableDesignerDataTypeSpec spec,
        IReadOnlyCollection<string>? userDefinedTypes = null)
    {
        spec = null!;
        if (string.IsNullOrWhiteSpace(text))
            return false;

        var trimmed = text.Trim();

        if (userDefinedTypes is { Count: > 0 })
        {
            foreach (var udt in userDefinedTypes)
            {
                if (string.Equals(udt, trimmed, StringComparison.OrdinalIgnoreCase))
                {
                    spec = new TableDesignerDataTypeSpec(udt, IsUserDefined: true, CondensedText: udt);
                    return true;
                }
            }
        }

        string baseName;
        string? argsText = null;
        var openParen = trimmed.IndexOf('(', StringComparison.Ordinal);
        if (openParen >= 0)
        {
            if (!trimmed.EndsWith(')') || trimmed.IndexOf('(', openParen + 1) >= 0)
                return false;

            baseName = trimmed[..openParen].Trim();
            argsText = trimmed[(openParen + 1)..^1].Trim();
            if (argsText.Length == 0)
                return false;
        }
        else
        {
            if (trimmed.Contains(')', StringComparison.Ordinal))
                return false;
            baseName = trimmed;
        }

        if (baseName.Length == 0)
            return false;

        var normalizedBase = baseName.ToLowerInvariant();
        if (normalizedBase == "dec")
            normalizedBase = "decimal";

        if (NoArgumentTypes.Contains(normalizedBase))
        {
            if (argsText != null)
                return false;
            spec = new TableDesignerDataTypeSpec(normalizedBase, CondensedText: normalizedBase);
            return true;
        }

        return normalizedBase switch
        {
            "float" => TryParseFloat(argsText, out spec),
            "char" => TryParseLengthType("char", argsText, defaultLength: 10, maxLength: 8000, allowMax: false, out spec),
            "binary" => TryParseLengthType("binary", argsText, defaultLength: 50, maxLength: 8000, allowMax: false, out spec),
            "nchar" => TryParseLengthType("nchar", argsText, defaultLength: 10, maxLength: 4000, allowMax: false, out spec),
            "varchar" => TryParseLengthType("varchar", argsText, defaultLength: 50, maxLength: 8000, allowMax: true, out spec),
            "varbinary" => TryParseLengthType("varbinary", argsText, defaultLength: 50, maxLength: 8000, allowMax: true, out spec),
            "nvarchar" => TryParseLengthType("nvarchar", argsText, defaultLength: 50, maxLength: 4000, allowMax: true, out spec),
            "decimal" or "numeric" => TryParseDecimal(normalizedBase, argsText, out spec),
            "time" or "datetime2" or "datetimeoffset" => TryParseTemporalScale(normalizedBase, argsText, out spec),
            _ => false
        };
    }

    /// <summary>Base type names offered by the (General) Data Type drop-down, without sizes (DLG-008 §5).</summary>
    public static IReadOnlyList<string> BaseTypeNames { get; } = StandardTypes
        .Select(type => type.Split('(')[0])
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToArray();

    private static readonly HashSet<string> IdentityIntegerTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "bigint", "int", "smallint", "tinyint"
    };

    private static readonly HashSet<string> CharacterTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "char", "nchar", "varchar", "nvarchar", "text", "ntext"
    };

    private static readonly HashSet<string> LengthTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "char", "nchar", "varchar", "nvarchar", "binary", "varbinary"
    };

    private static readonly HashSet<string> TemporalScaleTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "time", "datetime2", "datetimeoffset"
    };

    /// <summary>Identity is allowed on integer types and zero-scale decimal/numeric (DLG-008 §5).</summary>
    public static bool SupportsIdentity(TableDesignerDataTypeSpec? spec) =>
        spec is { IsUserDefined: false } &&
        (IdentityIntegerTypes.Contains(spec.BaseType) || (IsDecimal(spec) && spec.Scale.GetValueOrDefault() == 0));

    /// <summary>RowGuid applies to uniqueidentifier only (DLG-008 §5).</summary>
    public static bool SupportsRowGuid(TableDesignerDataTypeSpec? spec) =>
        spec is { IsUserDefined: false } && string.Equals(spec.BaseType, "uniqueidentifier", StringComparison.OrdinalIgnoreCase);

    /// <summary>Collation applies to character types only (DLG-008 §5).</summary>
    public static bool SupportsCollation(TableDesignerDataTypeSpec? spec) =>
        spec is { IsUserDefined: false } && CharacterTypes.Contains(spec.BaseType);

    public static bool SupportsArgument(TableDesignerDataTypeSpec? spec, TableDesignerTypeArgument argument) =>
        spec is { IsUserDefined: false } && argument switch
        {
            TableDesignerTypeArgument.Length => LengthTypes.Contains(spec.BaseType),
            TableDesignerTypeArgument.Precision => IsDecimal(spec),
            _ => IsDecimal(spec) || TemporalScaleTypes.Contains(spec.BaseType)
        };

    /// <summary>Rebuilds the type text with one argument replaced, or null when the value is not a number
    /// (or <c>MAX</c> for Length) or the argument does not apply.</summary>
    public static string? WithArgument(TableDesignerDataTypeSpec spec, TableDesignerTypeArgument argument, string? value)
    {
        ArgumentNullException.ThrowIfNull(spec);
        var text = value?.Trim() ?? string.Empty;
        if (!SupportsArgument(spec, argument))
            return null;
        if (argument == TableDesignerTypeArgument.Length && string.Equals(text, "max", StringComparison.OrdinalIgnoreCase))
            return $"{spec.BaseType}(MAX)";
        if (!TryParseNonNegativeInt(text, out var number))
            return null;

        return argument switch
        {
            TableDesignerTypeArgument.Length => string.Create(CultureInfo.InvariantCulture, $"{spec.BaseType}({number})"),
            TableDesignerTypeArgument.Precision => string.Create(CultureInfo.InvariantCulture,
                $"{spec.BaseType}({number}, {spec.Scale.GetValueOrDefault()})"),
            _ when IsDecimal(spec) => string.Create(CultureInfo.InvariantCulture,
                $"{spec.BaseType}({spec.Precision.GetValueOrDefault(18)}, {number})"),
            _ => string.Create(CultureInfo.InvariantCulture, $"{spec.BaseType}({number})")
        };
    }

    /// <summary>Storage size in bytes as reported by <c>sys.columns.max_length</c>; -1 for MAX and
    /// large-value types (DLG-008 §5: <c>varchar(max)</c> shows -1). Null for user-defined types.</summary>
    public static int? ByteSize(TableDesignerDataTypeSpec? spec)
    {
        if (spec is null || spec.IsUserDefined)
            return null;
        if (spec.IsMax)
            return -1;

        var scale = spec.Scale.GetValueOrDefault(7);
        return spec.BaseType.ToLowerInvariant() switch
        {
            "bit" or "tinyint" => 1,
            "smallint" => 2,
            "int" or "real" or "smallmoney" or "smalldatetime" => 4,
            "bigint" or "money" or "datetime" or "timestamp" or "rowversion" => 8,
            "float" => spec.Precision.GetValueOrDefault(53) <= 24 ? 4 : 8,
            "date" => 3,
            "time" => scale <= 2 ? 3 : scale <= 4 ? 4 : 5,
            "datetime2" => scale <= 2 ? 6 : scale <= 4 ? 7 : 8,
            "datetimeoffset" => scale <= 2 ? 8 : scale <= 4 ? 9 : 10,
            "decimal" or "numeric" => spec.Precision.GetValueOrDefault(18) switch
            {
                <= 9 => 5,
                <= 19 => 9,
                <= 28 => 13,
                _ => 17
            },
            "char" or "varchar" or "binary" or "varbinary" => spec.Length.GetValueOrDefault(),
            "nchar" or "nvarchar" => spec.Length.GetValueOrDefault() * 2,
            "uniqueidentifier" => 16,
            "text" or "ntext" or "image" => 16,
            "sysname" => 256,
            "hierarchyid" => 892,
            "sql_variant" => 8016,
            _ => -1
        };
    }

    /// <summary>Whether the type can be an index key column (large-value and spatial types cannot).</summary>
    public static bool IsIndexable(TableDesignerDataTypeSpec? spec) =>
        spec is not null && !spec.IsMax &&
        !(spec.BaseType.ToLowerInvariant() is "text" or "ntext" or "image" or "xml" or "geography" or "geometry");

    private static bool IsDecimal(TableDesignerDataTypeSpec spec) =>
        spec.BaseType.Equals("decimal", StringComparison.OrdinalIgnoreCase) ||
        spec.BaseType.Equals("numeric", StringComparison.OrdinalIgnoreCase);

    private static bool TryParseFloat(string? argsText, out TableDesignerDataTypeSpec spec)
    {
        spec = null!;
        if (argsText == null)
        {
            spec = new TableDesignerDataTypeSpec("float", Precision: 53, CondensedText: "float");
            return true;
        }

        if (!TryParsePositiveInt(argsText, out var precision) || precision is < 1 or > 53)
            return false;

        spec = new TableDesignerDataTypeSpec("float", Precision: precision,
            CondensedText: string.Create(CultureInfo.InvariantCulture, $"float({precision})"));
        return true;
    }

    private static bool TryParseLengthType(
        string baseType,
        string? argsText,
        int defaultLength,
        int maxLength,
        bool allowMax,
        out TableDesignerDataTypeSpec spec)
    {
        spec = null!;
        if (argsText == null)
        {
            spec = new TableDesignerDataTypeSpec(baseType, Length: defaultLength,
                CondensedText: string.Create(CultureInfo.InvariantCulture, $"{baseType}({defaultLength})"));
            return true;
        }

        if (allowMax && string.Equals(argsText, "max", StringComparison.OrdinalIgnoreCase))
        {
            spec = new TableDesignerDataTypeSpec(baseType, IsMax: true, CondensedText: $"{baseType}(MAX)");
            return true;
        }

        if (!TryParsePositiveInt(argsText, out var length) || length < 1 || length > maxLength)
            return false;

        spec = new TableDesignerDataTypeSpec(baseType, Length: length,
            CondensedText: string.Create(CultureInfo.InvariantCulture, $"{baseType}({length})"));
        return true;
    }

    private static bool TryParseDecimal(string baseType, string? argsText, out TableDesignerDataTypeSpec spec)
    {
        spec = null!;
        if (argsText == null)
        {
            spec = new TableDesignerDataTypeSpec(baseType, Precision: 18, Scale: 0,
                CondensedText: $"{baseType}(18, 0)");
            return true;
        }

        var parts = argsText.Split(',');
        if (parts.Length is < 1 or > 2)
            return false;

        if (!TryParsePositiveInt(parts[0].Trim(), out var precision) || precision is < 1 or > 38)
            return false;

        var scale = 0;
        if (parts.Length == 2)
        {
            if (!TryParseNonNegativeInt(parts[1].Trim(), out scale) || scale > precision)
                return false;
        }

        spec = new TableDesignerDataTypeSpec(baseType, Precision: precision, Scale: scale,
            CondensedText: string.Create(CultureInfo.InvariantCulture, $"{baseType}({precision}, {scale})"));
        return true;
    }

    private static bool TryParseTemporalScale(string baseType, string? argsText, out TableDesignerDataTypeSpec spec)
    {
        spec = null!;
        if (argsText == null)
        {
            spec = new TableDesignerDataTypeSpec(baseType, Scale: 7, CondensedText: $"{baseType}(7)");
            return true;
        }

        if (!TryParseNonNegativeInt(argsText, out var scale) || scale > 7)
            return false;

        spec = new TableDesignerDataTypeSpec(baseType, Scale: scale,
            CondensedText: string.Create(CultureInfo.InvariantCulture, $"{baseType}({scale})"));
        return true;
    }

    private static bool TryParsePositiveInt(string text, out int value) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value > 0;

    private static bool TryParseNonNegativeInt(string text, out int value) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value >= 0;
}
