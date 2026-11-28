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
