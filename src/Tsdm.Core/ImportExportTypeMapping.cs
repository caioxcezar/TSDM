using System.Globalization;

namespace Tsdm.Core;

/// <summary>Conversion outcome shown on Review Data Type Mapping (P2-010 §4): green check = expected to succeed,
/// yellow warning = may fail, red error = will fail.</summary>
public enum ImportExportConversionSeverity
{
    Success,
    Warning,
    Error
}

/// <summary>Global On Error / On Truncation action (P2-010 §4).</summary>
public enum ImportExportErrorAction
{
    Fail,
    Ignore
}

/// <summary>Per-column On Error / On Truncation action (P2-010 §4).</summary>
public enum ImportExportColumnErrorAction
{
    UseGlobal,
    Fail,
    Ignore
}

/// <summary>Why a column conversion was given its <see cref="ImportExportConversionSeverity"/>.</summary>
public enum ImportExportConversionReason
{
    None,
    StringToTyped,
    NarrowingNumeric,
    PossibleTruncation,
    PrecisionOrScaleLoss,
    UnicodeToNonUnicode,
    NullableToNonNullable,
    DateTimeNarrowing,
    IncompatibleTypes
}

/// <summary>One row of the Data type mapping list on Review Data Type Mapping (P2-010 §4).</summary>
public sealed record ImportExportColumnConversion(
    int SourceOrdinal,
    string SourceColumn,
    string SourceType,
    string DestinationColumn,
    string DestinationType,
    bool DestinationNullable,
    ImportExportConversionSeverity Severity,
    ImportExportConversionReason Reason,
    bool Convert = true,
    ImportExportColumnErrorAction OnError = ImportExportColumnErrorAction.UseGlobal,
    ImportExportColumnErrorAction OnTruncation = ImportExportColumnErrorAction.UseGlobal);

/// <summary>One row of the upper Table list on Review Data Type Mapping (P2-010 §4).</summary>
public sealed record ImportExportTableConversion(
    string Source,
    string Destination,
    bool IsNewTable,
    bool IsFlatFileDestination,
    ImportExportColumnMappings Mappings,
    IReadOnlyList<ImportExportColumnConversion> Columns)
{
    public ImportExportConversionSeverity Severity
    {
        get
        {
            var worst = ImportExportConversionSeverity.Success;
            foreach (var column in Columns)
            {
                if (column.Severity == ImportExportConversionSeverity.Error)
                    return ImportExportConversionSeverity.Error;
                if (column.Severity == ImportExportConversionSeverity.Warning)
                    worst = ImportExportConversionSeverity.Warning;
            }
            return worst;
        }
    }
}

/// <summary>The state of Review Data Type Mapping across all selected tables (P2-010 §4).</summary>
public sealed record ImportExportTypeMappingReview(
    IReadOnlyList<ImportExportTableConversion> Tables,
    ImportExportErrorAction GlobalOnError = ImportExportErrorAction.Fail,
    ImportExportErrorAction GlobalOnTruncation = ImportExportErrorAction.Fail)
{
    /// <summary>True when at least one mapping may fail or will fail, so Review Data Type Mapping is shown.</summary>
    public bool NeedsReview => Tables.Any(table => table.Severity != ImportExportConversionSeverity.Success);

    public ImportExportErrorAction EffectiveOnError(ImportExportColumnConversion column) => column.OnError switch
    {
        ImportExportColumnErrorAction.Fail => ImportExportErrorAction.Fail,
        ImportExportColumnErrorAction.Ignore => ImportExportErrorAction.Ignore,
        _ => GlobalOnError
    };

    public ImportExportErrorAction EffectiveOnTruncation(ImportExportColumnConversion column) => column.OnTruncation switch
    {
        ImportExportColumnErrorAction.Fail => ImportExportErrorAction.Fail,
        ImportExportColumnErrorAction.Ignore => ImportExportErrorAction.Ignore,
        _ => GlobalOnTruncation
    };

    public ImportExportTypeMappingReview WithColumn(int tableIndex, int columnIndex,
        Func<ImportExportColumnConversion, ImportExportColumnConversion> update)
    {
        var tables = Tables.ToArray();
        var table = tables[tableIndex];
        var columns = table.Columns.ToArray();
        columns[columnIndex] = update(columns[columnIndex]);
        tables[tableIndex] = table with { Columns = columns };
        return this with { Tables = tables };
    }

    /// <summary>Evaluates every copied column in <paramref name="mappingsList"/> for conversion risks.</summary>
    public static ImportExportTypeMappingReview Assess(IReadOnlyList<ImportExportColumnMappings> mappingsList)
    {
        ArgumentNullException.ThrowIfNull(mappingsList);
        var tables = new ImportExportTableConversion[mappingsList.Count];
        for (var i = 0; i < mappingsList.Count; i++)
        {
            var mappings = mappingsList[i];
            var copied = mappings.Copied;
            var columns = new ImportExportColumnConversion[copied.Count];
            for (var c = 0; c < copied.Count; c++)
            {
                var mapping = copied[c];
                var (severity, reason) = mappings.IsFlatFileDestination
                    ? (ImportExportConversionSeverity.Success, ImportExportConversionReason.None)
                    : AssessColumn(mapping.SourceType, mapping.Type, sourceNullable: true, mapping.Nullable);
                columns[c] = new ImportExportColumnConversion(
                    SourceOrdinal: mapping.SourceOrdinal,
                    SourceColumn: mapping.Source,
                    SourceType: mapping.SourceType,
                    DestinationColumn: mapping.Destination!,
                    DestinationType: mappings.IsFlatFileDestination ? ImportExportColumnMappings.FlatFileColumnType : mapping.Type,
                    DestinationNullable: mapping.Nullable,
                    Severity: severity,
                    Reason: reason);
            }

            tables[i] = new ImportExportTableConversion(
                Source: mappings.Source,
                Destination: mappings.DestinationDisplayName,
                IsNewTable: mappings.IsNewTable,
                IsFlatFileDestination: mappings.IsFlatFileDestination,
                Mappings: mappings,
                Columns: columns);
        }

        return new ImportExportTypeMappingReview(tables);
    }

    /// <summary>Assesses a single source-type to destination-type mapping (P2-010 §4, §11 #7).</summary>
    public static (ImportExportConversionSeverity Severity, ImportExportConversionReason Reason) AssessColumn(
        string sourceType, string destinationType, bool sourceNullable = true, bool destinationNullable = true)
    {
        if (!TableDesignerDataTypeCatalog.TryParse(sourceType, out var src) ||
            !TableDesignerDataTypeCatalog.TryParse(destinationType, out var dst))
        {
            if (string.Equals(sourceType.Trim(), destinationType.Trim(), StringComparison.OrdinalIgnoreCase))
                return (ImportExportConversionSeverity.Success, ImportExportConversionReason.None);
            return (ImportExportConversionSeverity.Warning, ImportExportConversionReason.StringToTyped);
        }

        var srcKind = Classify(src.BaseType);
        var dstKind = Classify(dst.BaseType);

        // Identical base type: check size / precision / scale narrowing.
        if (string.Equals(src.BaseType, dst.BaseType, StringComparison.OrdinalIgnoreCase))
        {
            if (srcKind is TypeKind.AsciiString or TypeKind.UnicodeString or TypeKind.Binary)
            {
                if (IsNarrowerLength(src, dst))
                    return (ImportExportConversionSeverity.Warning, ImportExportConversionReason.PossibleTruncation);
            }
            else if (srcKind == TypeKind.ExactNumeric)
            {
                var srcPrec = src.Precision ?? 18;
                var dstPrec = dst.Precision ?? 18;
                var srcScale = src.Scale ?? 0;
                var dstScale = dst.Scale ?? 0;
                if (dstPrec - dstScale < srcPrec - srcScale || dstScale < srcScale)
                    return (ImportExportConversionSeverity.Warning, ImportExportConversionReason.PrecisionOrScaleLoss);
            }
            return (ImportExportConversionSeverity.Success, ImportExportConversionReason.None);
        }

        // String -> non-string (e.g., varchar(50) -> int): Warning (may fail on invalid values, P2-010 #7).
        if (srcKind is TypeKind.AsciiString or TypeKind.UnicodeString &&
            dstKind is not (TypeKind.AsciiString or TypeKind.UnicodeString))
        {
            return (ImportExportConversionSeverity.Warning, ImportExportConversionReason.StringToTyped);
        }

        // Non-string -> string: check if target string might be too short.
        if (dstKind is TypeKind.AsciiString or TypeKind.UnicodeString &&
            srcKind is not (TypeKind.AsciiString or TypeKind.UnicodeString))
        {
            if (srcKind == TypeKind.Binary)
                return (ImportExportConversionSeverity.Warning, ImportExportConversionReason.PossibleTruncation);
            if (!dst.IsMax && dst.Length is { } len && len < MinimumStringLength(src.BaseType))
                return (ImportExportConversionSeverity.Warning, ImportExportConversionReason.PossibleTruncation);
            return (ImportExportConversionSeverity.Success, ImportExportConversionReason.None);
        }

        // String -> String (Ascii <-> Unicode)
        if (srcKind is TypeKind.AsciiString or TypeKind.UnicodeString &&
            dstKind is TypeKind.AsciiString or TypeKind.UnicodeString)
        {
            if (IsNarrowerLength(src, dst))
                return (ImportExportConversionSeverity.Warning, ImportExportConversionReason.PossibleTruncation);
            if (srcKind == TypeKind.UnicodeString && dstKind == TypeKind.AsciiString)
                return (ImportExportConversionSeverity.Warning, ImportExportConversionReason.UnicodeToNonUnicode);
            return (ImportExportConversionSeverity.Success, ImportExportConversionReason.None);
        }

        // Integer -> Integer
        if (srcKind == TypeKind.Integer && dstKind == TypeKind.Integer)
        {
            return IntegerRank(dst.BaseType) >= IntegerRank(src.BaseType)
                ? (ImportExportConversionSeverity.Success, ImportExportConversionReason.None)
                : (ImportExportConversionSeverity.Warning, ImportExportConversionReason.NarrowingNumeric);
        }

        // Bit -> Integer / ExactNumeric / Float is lossless; reverse is narrowing.
        if (srcKind == TypeKind.Bit && dstKind is TypeKind.Integer or TypeKind.ExactNumeric or TypeKind.Float)
            return (ImportExportConversionSeverity.Success, ImportExportConversionReason.None);
        if (dstKind == TypeKind.Bit && srcKind is TypeKind.Integer or TypeKind.ExactNumeric or TypeKind.Float)
            return (ImportExportConversionSeverity.Warning, ImportExportConversionReason.NarrowingNumeric);

        // Integer -> ExactNumeric / Float
        if (srcKind == TypeKind.Integer && dstKind is TypeKind.ExactNumeric or TypeKind.Float)
            return (ImportExportConversionSeverity.Success, ImportExportConversionReason.None);

        // ExactNumeric / Float -> Integer or narrowing float/decimal
        if (srcKind is TypeKind.ExactNumeric or TypeKind.Float &&
            dstKind is TypeKind.Integer or TypeKind.ExactNumeric or TypeKind.Float)
        {
            if (srcKind == TypeKind.Float && dstKind == TypeKind.Float &&
                src.BaseType == "real" && dst.BaseType == "float")
                return (ImportExportConversionSeverity.Success, ImportExportConversionReason.None);
            return (ImportExportConversionSeverity.Warning, ImportExportConversionReason.NarrowingNumeric);
        }

        // Date/Time conversions
        if (srcKind == TypeKind.DateTime && dstKind == TypeKind.DateTime)
        {
            if (src.BaseType == "date" && dst.BaseType is "datetime" or "datetime2" or "datetimeoffset")
                return (ImportExportConversionSeverity.Success, ImportExportConversionReason.None);
            if (src.BaseType == "smalldatetime" && dst.BaseType is "datetime" or "datetime2" or "datetimeoffset")
                return (ImportExportConversionSeverity.Success, ImportExportConversionReason.None);
            if (src.BaseType == "datetime" && dst.BaseType is "datetime2" or "datetimeoffset")
                return (ImportExportConversionSeverity.Success, ImportExportConversionReason.None);
            return (ImportExportConversionSeverity.Warning, ImportExportConversionReason.DateTimeNarrowing);
        }

        // Binary -> Binary
        if (srcKind == TypeKind.Binary && dstKind == TypeKind.Binary)
        {
            return IsNarrowerLength(src, dst)
                ? (ImportExportConversionSeverity.Warning, ImportExportConversionReason.PossibleTruncation)
                : (ImportExportConversionSeverity.Success, ImportExportConversionReason.None);
        }

        // Incompatible cross-family conversions (e.g. uniqueidentifier -> int, binary -> datetime2, xml -> int)
        return (ImportExportConversionSeverity.Error, ImportExportConversionReason.IncompatibleTypes);
    }

    private enum TypeKind { AsciiString, UnicodeString, Integer, ExactNumeric, Float, Bit, DateTime, Binary, Guid, Xml, Other }

    private static TypeKind Classify(string baseType) => baseType switch
    {
        "char" or "varchar" or "text" => TypeKind.AsciiString,
        "nchar" or "nvarchar" or "ntext" or "sysname" => TypeKind.UnicodeString,
        "tinyint" or "smallint" or "int" or "bigint" => TypeKind.Integer,
        "decimal" or "numeric" or "money" or "smallmoney" => TypeKind.ExactNumeric,
        "float" or "real" => TypeKind.Float,
        "bit" => TypeKind.Bit,
        "date" or "time" or "smalldatetime" or "datetime" or "datetime2" or "datetimeoffset" => TypeKind.DateTime,
        "binary" or "varbinary" or "image" or "timestamp" or "rowversion" => TypeKind.Binary,
        "uniqueidentifier" => TypeKind.Guid,
        "xml" => TypeKind.Xml,
        _ => TypeKind.Other
    };

    private static int IntegerRank(string baseType) => baseType switch
    {
        "tinyint" => 1,
        "smallint" => 2,
        "int" => 3,
        "bigint" => 4,
        _ => 0
    };

    private static bool IsNarrowerLength(TableDesignerDataTypeSpec src, TableDesignerDataTypeSpec dst)
    {
        if (dst.IsMax || dst.BaseType is "text" or "ntext" or "image")
            return false;
        if (src.IsMax || src.BaseType is "text" or "ntext" or "image")
            return true;
        return src.Length is { } srcLen && dst.Length is { } dstLen && dstLen < srcLen;
    }

    private static int MinimumStringLength(string baseType) => baseType switch
    {
        "bit" => 5,
        "tinyint" => 3,
        "smallint" => 6,
        "int" => 11,
        "bigint" => 20,
        "uniqueidentifier" => 36,
        "date" => 10,
        "time" => 16,
        "smalldatetime" or "datetime" or "datetime2" => 27,
        "datetimeoffset" => 34,
        _ => 30
    };
}

/// <summary>Converts individual source values to the destination SQL type, distinguishing conversion errors
/// from truncation (P2-010 §7 rule 6).</summary>
public static class ImportExportValueConverter
{
    public readonly record struct Result(
        bool Succeeded,
        object? Value,
        bool IsTruncation,
        object? TruncatedValue,
        string? Error);

    public static Result Convert(object? rawValue, ImportExportColumnConversion column, CultureInfo culture,
        bool fromFlatFile)
    {
        var isNull = rawValue is null or DBNull;
        var text = rawValue as string;

        if (!TableDesignerDataTypeCatalog.TryParse(column.DestinationType, out var spec))
        {
            if (isNull && !column.DestinationNullable)
                return Fail("Cannot insert NULL into a non-nullable column.");
            return Ok(isNull ? null : rawValue);
        }

        var baseType = spec.BaseType;
        var isStringDest = baseType is "char" or "varchar" or "text" or "nchar" or "nvarchar" or "ntext" or "sysname" or "xml";

        // From a flat file, an empty cell for a non-string column is treated as NULL.
        if (fromFlatFile && !isStringDest && text is not null && string.IsNullOrWhiteSpace(text))
            isNull = true;

        if (isNull)
        {
            if (!column.DestinationNullable)
                return Fail("Cannot insert NULL into a non-nullable column.");
            return Ok(null);
        }

        if (!column.Convert && !IsDirectClrMatch(rawValue!, baseType))
            return Fail($"Conversion is disabled for column '{column.DestinationColumn}' ({column.SourceType} to {column.DestinationType}).");

        return baseType switch
        {
            "char" or "varchar" or "text" or "nchar" or "nvarchar" or "ntext" or "sysname" =>
                ConvertString(rawValue!, spec, culture),
            "xml" => Ok(FormatToString(rawValue!, culture)),
            "tinyint" => ConvertByte(rawValue!, culture),
            "smallint" => ConvertInt16(rawValue!, culture),
            "int" => ConvertInt32(rawValue!, culture),
            "bigint" => ConvertInt64(rawValue!, culture),
            "bit" => ConvertBit(rawValue!, culture),
            "decimal" or "numeric" or "money" or "smallmoney" => ConvertDecimal(rawValue!, spec, culture),
            "float" => ConvertDouble(rawValue!, culture),
            "real" => ConvertSingle(rawValue!, culture),
            "date" => ConvertDate(rawValue!, culture),
            "datetime" or "datetime2" or "smalldatetime" => ConvertDateTime(rawValue!, baseType, culture),
            "datetimeoffset" => ConvertDateTimeOffset(rawValue!, culture),
            "time" => ConvertTimeSpan(rawValue!, culture),
            "uniqueidentifier" => ConvertGuid(rawValue!),
            "binary" or "varbinary" or "image" => ConvertBinary(rawValue!, spec),
            _ => Ok(rawValue)
        };
    }

    private static Result Ok(object? value) => new(true, value, false, null, null);
    private static Result Fail(string error) => new(false, null, false, null, error);
    private static Result Truncate(object? truncated, string error) => new(false, null, true, truncated, error);

    private static bool IsDirectClrMatch(object value, string baseType) => baseType switch
    {
        "tinyint" => value is byte,
        "smallint" => value is short,
        "int" => value is int,
        "bigint" => value is long,
        "bit" => value is bool,
        "decimal" or "numeric" or "money" or "smallmoney" => value is decimal,
        "float" => value is double,
        "real" => value is float,
        "date" or "datetime" or "datetime2" or "smalldatetime" => value is DateTime,
        "datetimeoffset" => value is DateTimeOffset,
        "time" => value is TimeSpan,
        "uniqueidentifier" => value is Guid,
        "binary" or "varbinary" or "image" => value is byte[],
        "char" or "varchar" or "text" or "nchar" or "nvarchar" or "ntext" or "sysname" or "xml" => value is string,
        _ => true
    };

    private static string FormatToString(object value, CultureInfo culture) => value switch
    {
        string s => s,
        byte[] bytes => "0x" + System.Convert.ToHexString(bytes),
        IFormattable formattable => formattable.ToString(null, culture),
        _ => value.ToString() ?? string.Empty
    };

    private static Result ConvertString(object rawValue, TableDesignerDataTypeSpec spec, CultureInfo culture)
    {
        var str = FormatToString(rawValue, culture);
        var maxLen = spec.BaseType == "sysname" ? 128 : spec.IsMax ? (int?)null : spec.Length;
        if (maxLen is { } limit && str.Length > limit)
            return Truncate(str[..limit], $"Value length {str.Length} exceeds {spec.FormattedText} limit of {limit}.");
        return Ok(str);
    }

    private static Result ConvertByte(object rawValue, CultureInfo culture)
    {
        if (rawValue is byte b) return Ok(b);
        if (rawValue is string s)
        {
            if (byte.TryParse(s.Trim(), NumberStyles.Integer, culture, out var parsed) ||
                byte.TryParse(s.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
                return Ok(parsed);
            return Fail($"Cannot convert '{s}' to tinyint.");
        }
        try { return Ok(System.Convert.ToByte(rawValue, culture)); }
        catch (Exception ex) when (ex is FormatException or OverflowException or InvalidCastException)
        { return Fail($"Cannot convert '{rawValue}' to tinyint."); }
    }

    private static Result ConvertInt16(object rawValue, CultureInfo culture)
    {
        if (rawValue is short v) return Ok(v);
        if (rawValue is string s)
        {
            if (short.TryParse(s.Trim(), NumberStyles.Integer, culture, out var parsed) ||
                short.TryParse(s.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
                return Ok(parsed);
            return Fail($"Cannot convert '{s}' to smallint.");
        }
        try { return Ok(System.Convert.ToInt16(rawValue, culture)); }
        catch (Exception ex) when (ex is FormatException or OverflowException or InvalidCastException)
        { return Fail($"Cannot convert '{rawValue}' to smallint."); }
    }

    private static Result ConvertInt32(object rawValue, CultureInfo culture)
    {
        if (rawValue is int v) return Ok(v);
        if (rawValue is string s)
        {
            if (int.TryParse(s.Trim(), NumberStyles.Integer, culture, out var parsed) ||
                int.TryParse(s.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
                return Ok(parsed);
            return Fail($"Cannot convert '{s}' to int.");
        }
        try { return Ok(System.Convert.ToInt32(rawValue, culture)); }
        catch (Exception ex) when (ex is FormatException or OverflowException or InvalidCastException)
        { return Fail($"Cannot convert '{rawValue}' to int."); }
    }

    private static Result ConvertInt64(object rawValue, CultureInfo culture)
    {
        if (rawValue is long v) return Ok(v);
        if (rawValue is string s)
        {
            if (long.TryParse(s.Trim(), NumberStyles.Integer, culture, out var parsed) ||
                long.TryParse(s.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
                return Ok(parsed);
            return Fail($"Cannot convert '{s}' to bigint.");
        }
        try { return Ok(System.Convert.ToInt64(rawValue, culture)); }
        catch (Exception ex) when (ex is FormatException or OverflowException or InvalidCastException)
        { return Fail($"Cannot convert '{rawValue}' to bigint."); }
    }

    private static Result ConvertBit(object rawValue, CultureInfo culture)
    {
        if (rawValue is bool b) return Ok(b);
        if (rawValue is string s)
        {
            var trimmed = s.Trim();
            if (trimmed == "1" || string.Equals(trimmed, "true", StringComparison.OrdinalIgnoreCase)) return Ok(true);
            if (trimmed == "0" || string.Equals(trimmed, "false", StringComparison.OrdinalIgnoreCase)) return Ok(false);
            return Fail($"Cannot convert '{s}' to bit.");
        }
        try { return Ok(System.Convert.ToBoolean(rawValue, culture)); }
        catch (Exception ex) when (ex is FormatException or OverflowException or InvalidCastException)
        { return Fail($"Cannot convert '{rawValue}' to bit."); }
    }

    private static Result ConvertDecimal(object rawValue, TableDesignerDataTypeSpec spec, CultureInfo culture)
    {
        decimal value;
        if (rawValue is decimal d)
            value = d;
        else if (rawValue is string s)
        {
            if (!decimal.TryParse(s.Trim(), NumberStyles.Number, culture, out value) &&
                !decimal.TryParse(s.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out value))
                return Fail($"Cannot convert '{s}' to {spec.FormattedText}.");
        }
        else
        {
            try { value = System.Convert.ToDecimal(rawValue, culture); }
            catch (Exception ex) when (ex is FormatException or OverflowException or InvalidCastException)
            { return Fail($"Cannot convert '{rawValue}' to {spec.FormattedText}."); }
        }

        if (spec.BaseType == "smallmoney" && (value < -214748.3648m || value > 214748.3647m))
            return Fail($"Value {value} is out of range for smallmoney.");
        return Ok(value);
    }

    private static Result ConvertDouble(object rawValue, CultureInfo culture)
    {
        if (rawValue is double d) return double.IsFinite(d) ? Ok(d) : Fail("Non-finite float value.");
        if (rawValue is string s)
        {
            if ((double.TryParse(s.Trim(), NumberStyles.Float | NumberStyles.AllowThousands, culture, out var parsed) ||
                 double.TryParse(s.Trim(), NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out parsed)) &&
                double.IsFinite(parsed))
                return Ok(parsed);
            return Fail($"Cannot convert '{s}' to float.");
        }
        try
        {
            var v = System.Convert.ToDouble(rawValue, culture);
            return double.IsFinite(v) ? Ok(v) : Fail("Non-finite float value.");
        }
        catch (Exception ex) when (ex is FormatException or OverflowException or InvalidCastException)
        { return Fail($"Cannot convert '{rawValue}' to float."); }
    }

    private static Result ConvertSingle(object rawValue, CultureInfo culture)
    {
        if (rawValue is float f) return float.IsFinite(f) ? Ok(f) : Fail("Non-finite real value.");
        if (rawValue is string s)
        {
            if ((float.TryParse(s.Trim(), NumberStyles.Float | NumberStyles.AllowThousands, culture, out var parsed) ||
                 float.TryParse(s.Trim(), NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out parsed)) &&
                float.IsFinite(parsed))
                return Ok(parsed);
            return Fail($"Cannot convert '{s}' to real.");
        }
        try
        {
            var v = System.Convert.ToSingle(rawValue, culture);
            return float.IsFinite(v) ? Ok(v) : Fail("Non-finite real value.");
        }
        catch (Exception ex) when (ex is FormatException or OverflowException or InvalidCastException)
        { return Fail($"Cannot convert '{rawValue}' to real."); }
    }

    private static Result ConvertDate(object rawValue, CultureInfo culture)
    {
        if (rawValue is DateTime dt) return Ok(dt.Date);
        if (rawValue is DateOnly dateOnly) return Ok(dateOnly.ToDateTime(TimeOnly.MinValue));
        if (rawValue is string s)
        {
            if (DateTime.TryParse(s.Trim(), culture, DateTimeStyles.None, out var parsed) ||
                DateTime.TryParse(s.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.None, out parsed))
                return Ok(parsed.Date);
            return Fail($"Cannot convert '{s}' to date.");
        }
        return Fail($"Cannot convert '{rawValue}' to date.");
    }

    private static Result ConvertDateTime(object rawValue, string baseType, CultureInfo culture)
    {
        DateTime value;
        if (rawValue is DateTime dt) value = dt;
        else if (rawValue is DateTimeOffset dto) value = dto.DateTime;
        else if (rawValue is string s)
        {
            if (!DateTime.TryParse(s.Trim(), culture, DateTimeStyles.None, out value) &&
                !DateTime.TryParse(s.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.None, out value))
                return Fail($"Cannot convert '{s}' to {baseType}.");
        }
        else
            return Fail($"Cannot convert '{rawValue}' to {baseType}.");

        if (baseType == "datetime" && value < new DateTime(1753, 1, 1))
            return Fail($"Date '{value:O}' is out of range for datetime.");
        if (baseType == "smalldatetime" && (value < new DateTime(1900, 1, 1) || value > new DateTime(2079, 6, 6, 23, 59, 0)))
            return Fail($"Date '{value:O}' is out of range for smalldatetime.");
        return Ok(value);
    }

    private static Result ConvertDateTimeOffset(object rawValue, CultureInfo culture)
    {
        if (rawValue is DateTimeOffset dto) return Ok(dto);
        if (rawValue is DateTime dt) return Ok(new DateTimeOffset(dt));
        if (rawValue is string s)
        {
            if (DateTimeOffset.TryParse(s.Trim(), culture, DateTimeStyles.None, out var parsed) ||
                DateTimeOffset.TryParse(s.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.None, out parsed))
                return Ok(parsed);
            return Fail($"Cannot convert '{s}' to datetimeoffset.");
        }
        return Fail($"Cannot convert '{rawValue}' to datetimeoffset.");
    }

    private static Result ConvertTimeSpan(object rawValue, CultureInfo culture)
    {
        if (rawValue is TimeSpan ts) return Ok(ts);
        if (rawValue is string s)
        {
            if (TimeSpan.TryParse(s.Trim(), culture, out var parsed) ||
                TimeSpan.TryParse(s.Trim(), CultureInfo.InvariantCulture, out parsed))
                return Ok(parsed);
            return Fail($"Cannot convert '{s}' to time.");
        }
        return Fail($"Cannot convert '{rawValue}' to time.");
    }

    private static Result ConvertGuid(object rawValue)
    {
        if (rawValue is Guid g) return Ok(g);
        if (rawValue is string s && Guid.TryParse(s.Trim(), out var parsed)) return Ok(parsed);
        return Fail($"Cannot convert '{rawValue}' to uniqueidentifier.");
    }

    private static Result ConvertBinary(object rawValue, TableDesignerDataTypeSpec spec)
    {
        byte[] bytes;
        if (rawValue is byte[] b)
            bytes = b;
        else if (rawValue is string s)
        {
            var trimmed = s.Trim();
            if (trimmed.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                trimmed = trimmed[2..];
            try { bytes = System.Convert.FromHexString(trimmed); }
            catch (FormatException) { return Fail($"Cannot convert '{s}' to {spec.FormattedText}."); }
        }
        else
            return Fail($"Cannot convert '{rawValue}' to {spec.FormattedText}.");

        if (!spec.IsMax && spec.Length is { } limit && bytes.Length > limit)
            return Truncate(bytes[..limit], $"Binary length {bytes.Length} exceeds {spec.FormattedText} limit of {limit}.");
        return Ok(bytes);
    }
}
