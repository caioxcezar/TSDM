using System.Globalization;
using System.Text;

namespace Tsdm.Core;

/// <summary>Documented row and column delimiters for flat-file sources and destinations (P2-010 §4).
/// No custom delimiter is offered.</summary>
public enum FlatFileDelimiter
{
    CrLf,
    Cr,
    Lf,
    Semicolon,
    Colon,
    Comma,
    Tab,
    VerticalBar
}

/// <summary>How one column of a flat-file source is delimited (P2-010 §4 Advanced).</summary>
public enum FlatFileColumnKind
{
    Delimited,
    FixedWidth
}

/// <summary>The documented fixed delimiter list and its values (P2-010 §4, §10).</summary>
public static class FlatFileDelimiters
{
    /// <summary>All eight documented delimiters in the exact spec order.</summary>
    public static readonly IReadOnlyList<FlatFileDelimiter> All =
    [
        FlatFileDelimiter.CrLf,
        FlatFileDelimiter.Cr,
        FlatFileDelimiter.Lf,
        FlatFileDelimiter.Semicolon,
        FlatFileDelimiter.Colon,
        FlatFileDelimiter.Comma,
        FlatFileDelimiter.Tab,
        FlatFileDelimiter.VerticalBar
    ];

    /// <summary>Default row delimiter for new destination files on Linux (P2-010 §10).</summary>
    public const FlatFileDelimiter DefaultDestinationRow = FlatFileDelimiter.Lf;

    /// <summary>Default column delimiter for new destination files (P2-010 §4).</summary>
    public const FlatFileDelimiter DefaultDestinationColumn = FlatFileDelimiter.Comma;

    /// <summary>The literal delimiter sequence read from or written to a flat file.</summary>
    public static string Value(FlatFileDelimiter delimiter) => delimiter switch
    {
        FlatFileDelimiter.CrLf => "\r\n",
        FlatFileDelimiter.Cr => "\r",
        FlatFileDelimiter.Lf => "\n",
        FlatFileDelimiter.Semicolon => ";",
        FlatFileDelimiter.Colon => ":",
        FlatFileDelimiter.Comma => ",",
        FlatFileDelimiter.Tab => "\t",
        FlatFileDelimiter.VerticalBar => "|",
        _ => throw new ArgumentOutOfRangeException(nameof(delimiter), delimiter, null)
    };

    /// <summary>ResX key for the documented display label of <paramref name="delimiter"/>.</summary>
    public static string LabelKey(FlatFileDelimiter delimiter) => delimiter switch
    {
        FlatFileDelimiter.CrLf => "ImportExportDelimiterCrLf",
        FlatFileDelimiter.Cr => "ImportExportDelimiterCr",
        FlatFileDelimiter.Lf => "ImportExportDelimiterLf",
        FlatFileDelimiter.Semicolon => "ImportExportDelimiterSemicolon",
        FlatFileDelimiter.Colon => "ImportExportDelimiterColon",
        FlatFileDelimiter.Comma => "ImportExportDelimiterComma",
        FlatFileDelimiter.Tab => "ImportExportDelimiterTab",
        FlatFileDelimiter.VerticalBar => "ImportExportDelimiterVerticalBar",
        _ => throw new ArgumentOutOfRangeException(nameof(delimiter), delimiter, null)
    };
}

/// <summary>One column of a Flat File Source on the Advanced tab (P2-010 §4, §7 rule 3): all nine documented
/// properties.</summary>
public sealed record FlatFileSourceColumn(
    string Name,
    FlatFileDelimiter ColumnDelimiter = FlatFileDelimiter.Comma,
    FlatFileColumnKind ColumnType = FlatFileColumnKind.Delimited,
    int InputColumnWidth = 0,
    int DataPrecision = 0,
    int DataScale = 0,
    string DataType = ImportExportColumnMappings.FlatFileColumnType,
    int OutputColumnWidth = 50,
    bool TextQualified = true)
{
    /// <summary>SQL Server data type used by Column Mappings and preview, combining <see cref="DataType"/> with
    /// <see cref="OutputColumnWidth"/>, <see cref="DataPrecision"/> and <see cref="DataScale"/>.</summary>
    public string ResolvedSqlType
    {
        get
        {
            var raw = string.IsNullOrWhiteSpace(DataType) ? ImportExportColumnMappings.FlatFileColumnType : DataType.Trim();
            if (!TableDesignerDataTypeCatalog.TryParse(raw, out var spec))
                return raw;

            if (TableDesignerDataTypeCatalog.SupportsArgument(spec, TableDesignerTypeArgument.Length) && !spec.IsMax &&
                OutputColumnWidth > 0 && spec.Length != OutputColumnWidth)
            {
                var updated = TableDesignerDataTypeCatalog.WithArgument(spec, TableDesignerTypeArgument.Length,
                    OutputColumnWidth.ToString(CultureInfo.InvariantCulture));
                if (updated is not null && TableDesignerDataTypeCatalog.TryParse(updated, out var resized))
                    spec = resized;
            }
            else if (TableDesignerDataTypeCatalog.SupportsArgument(spec, TableDesignerTypeArgument.Precision) &&
                     DataPrecision > 0)
            {
                var withPrecision = TableDesignerDataTypeCatalog.WithArgument(spec, TableDesignerTypeArgument.Precision,
                    DataPrecision.ToString(CultureInfo.InvariantCulture));
                if (withPrecision is not null && TableDesignerDataTypeCatalog.TryParse(withPrecision, out var pSpec))
                {
                    spec = pSpec;
                    if (TableDesignerDataTypeCatalog.SupportsArgument(spec, TableDesignerTypeArgument.Scale) &&
                        DataScale >= 0)
                    {
                        var withScale = TableDesignerDataTypeCatalog.WithArgument(spec, TableDesignerTypeArgument.Scale,
                            DataScale.ToString(CultureInfo.InvariantCulture));
                        if (withScale is not null && TableDesignerDataTypeCatalog.TryParse(withScale, out var sSpec))
                            spec = sSpec;
                    }
                }
            }

            return spec.FormattedText;
        }
    }

    public ImportExportColumn ToImportExportColumn() => new(Name, ResolvedSqlType, Nullable: true);
}

/// <summary>All Flat File Source settings across the General, Columns, Advanced and Preview tabs (P2-010 §4).</summary>
public sealed record FlatFileSourceOptions(
    string Path,
    string Locale = "en-US",
    bool Unicode = false,
    int CodePage = FlatFileDestinationOptions.DefaultCodePage,
    FlatFileLayout Format = FlatFileLayout.Delimited,
    string TextQualifier = "",
    FlatFileDelimiter HeaderRowDelimiter = FlatFileDelimiter.CrLf,
    int HeaderRowsToSkip = 0,
    bool ColumnNamesInFirstRow = true,
    FlatFileDelimiter RowDelimiter = FlatFileDelimiter.CrLf,
    FlatFileDelimiter ColumnDelimiter = FlatFileDelimiter.Comma,
    int DataRowsToSkip = 0,
    IReadOnlyList<FlatFileSourceColumn>? Columns = null)
{
    public IReadOnlyList<FlatFileSourceColumn> ConfiguredColumns => Columns ?? [];
}

/// <summary>Settings on Configure Flat File Destination (P2-010 §4, §10).</summary>
public sealed record FlatFileDestinationSettings(
    ImportExportSource Source,
    FlatFileDelimiter RowDelimiter = FlatFileDelimiters.DefaultDestinationRow,
    FlatFileDelimiter ColumnDelimiter = FlatFileDelimiters.DefaultDestinationColumn,
    ImportExportColumnMappings? ColumnMappings = null);

/// <summary>Reads flat-file sources using the options configured on the General, Columns, Advanced and Preview tabs
/// (P2-010 §4, §7 rule 3).</summary>
public static class FlatFileSourceReader
{
    /// <summary>Default rows sampled by Suggest Types... (P2-010 §7 rule 3 †).</summary>
    public const int DefaultSuggestTypesSampleRows = 200;

    /// <summary>Maximum rows returned by Preview grids.</summary>
    public const int PreviewRowLimit = ImportExportSource.PreviewRowLimit;

    /// <summary>Common SQL types offered on the Advanced tab DataType drop-down.</summary>
    public static readonly IReadOnlyList<string> AdvancedDataTypes =
    [
        "varchar",
        "nvarchar",
        "char",
        "nchar",
        "int",
        "bigint",
        "smallint",
        "tinyint",
        "bit",
        "decimal",
        "float",
        "date",
        "time",
        "datetime2",
        "uniqueidentifier"
    ];

    /// <summary>Resolves the text encoding for Unicode / Code page (P2-010 §4).</summary>
    public static Encoding ResolveEncoding(bool unicode, int codePage)
    {
        if (unicode)
            return Encoding.Unicode;
        return codePage switch
        {
            65001 => new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: false),
            1252 => Windows1252Encoding.Instance,
            28591 => Encoding.Latin1,
            20127 => Encoding.ASCII,
            _ => new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: false)
        };
    }

    /// <summary>Detects the file's first line ending (<c>{CR}{LF}</c>, <c>{LF}</c>, or <c>{CR}</c>) so the General
    /// and Columns tabs start with the file's actual row delimiter (P2-010 §4 †).</summary>
    public static FlatFileDelimiter DetectLineDelimiter(string path, bool unicode = false,
        int codePage = FlatFileDestinationOptions.DefaultCodePage)
    {
        if (!ImportExportWizard.IsReadableFile(path))
            return FlatFileDelimiters.DefaultDestinationRow;

        using var reader = OpenReader(path, unicode, codePage);
        var buffer = new char[4096];
        var read = reader.Read(buffer, 0, buffer.Length);
        for (var index = 0; index < read; index++)
        {
            if (buffer[index] == '\r')
                return index + 1 < read && buffer[index + 1] == '\n' ? FlatFileDelimiter.CrLf : FlatFileDelimiter.Cr;
            if (buffer[index] == '\n')
                return FlatFileDelimiter.Lf;
        }

        return FlatFileDelimiters.DefaultDestinationRow;
    }

    /// <summary>Detects columns for the file using the current General and Columns options (also used by
    /// Reset Columns). Every column starts as <c>varchar(50)</c> (P2-010 §7 rule 3).</summary>
    public static IReadOnlyList<FlatFileSourceColumn> DetectColumns(FlatFileSourceOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!ImportExportWizard.IsReadableFile(options.Path))
            return [];

        using var reader = OpenReader(options.Path, options.Unicode, options.CodePage);
        var text = ReadTextPrefix(reader, maxChars: 262_144, cancellationToken);
        var position = SkipHeaderRows(text, options.HeaderRowDelimiter, Math.Max(0, options.HeaderRowsToSkip));
        if (position >= text.Length)
            return [];

        if (options.Format == FlatFileLayout.Delimited)
            return DetectDelimitedColumns(text, position, options);

        return DetectFixedWidthColumns(text, position, options);
    }

    /// <summary>Reads up to <paramref name="maxRows"/> data rows as an <see cref="ImportExportPreview"/> using the
    /// configured General, Columns, Advanced and Preview options (P2-010 §4, §7 rule 3).</summary>
    public static ImportExportPreview ReadPreview(FlatFileSourceOptions options, int maxRows = PreviewRowLimit,
        bool applyDataRowsToSkip = true, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!ImportExportWizard.IsReadableFile(options.Path))
            return new([], []);

        var columns = options.ConfiguredColumns.Count > 0
            ? options.ConfiguredColumns
            : DetectColumns(options, cancellationToken);
        if (columns.Count == 0)
            return new([], []);

        var rows = ReadDataRows(options, columns, maxRows, applyDataRowsToSkip, cancellationToken);
        var previewColumns = columns.Select(column => column.ToImportExportColumn()).ToArray();
        return new(previewColumns, rows);
    }

    /// <summary>Samples up to <paramref name="sampleRows"/> data rows (default 200 †) and proposes data types,
    /// widths, precision and scale for each column (P2-010 §7 rule 3), reusing <see cref="FlatFileTypeInference"/>.</summary>
    public static IReadOnlyList<FlatFileSourceColumn> SuggestTypes(FlatFileSourceOptions options,
        int sampleRows = DefaultSuggestTypesSampleRows, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        var columns = options.ConfiguredColumns.Count > 0
            ? options.ConfiguredColumns
            : DetectColumns(options, cancellationToken);
        if (columns.Count == 0 || !ImportExportWizard.IsReadableFile(options.Path))
            return columns;

        var rows = ReadDataRows(options, columns, Math.Max(1, sampleRows), applyDataRowsToSkip: false, cancellationToken);
        if (rows.Count == 0)
            return columns;

        var suggested = new FlatFileSourceColumn[columns.Count];
        for (var col = 0; col < columns.Count; col++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var values = new string[rows.Count];
            var maxLen = 0;
            for (var row = 0; row < rows.Count; row++)
            {
                var cell = col < rows[row].Count ? rows[row][col] ?? string.Empty : string.Empty;
                values[row] = cell;
                if (cell.Length > maxLen)
                    maxLen = cell.Length;
            }

            var inferred = FlatFileTypeInference.Infer(values);
            suggested[col] = ApplyInferredType(columns[col], inferred, options.Unicode, maxLen);
        }

        return suggested;
    }

    /// <summary>Returns the configured columns as <see cref="ImportExportColumn"/>s for Column Mappings.</summary>
    public static IReadOnlyList<ImportExportColumn> DescribeColumns(FlatFileSourceOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        var columns = options.ConfiguredColumns.Count > 0
            ? options.ConfiguredColumns
            : DetectColumns(options, cancellationToken);
        return columns.Select(column => column.ToImportExportColumn()).ToArray();
    }

    /// <summary>Streams every data row from the flat file without the preview size limit, applying
    /// <see cref="FlatFileSourceOptions.HeaderRowsToSkip"/> and <see cref="FlatFileSourceOptions.ColumnNamesInFirstRow"/>
    /// (P2-010 §7 rule 5).</summary>
    public static IEnumerable<string?[]> StreamRows(FlatFileSourceOptions options,
        IReadOnlyList<FlatFileSourceColumn>? columns = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        var resolvedColumns = columns is { Count: > 0 }
            ? columns
            : options.ConfiguredColumns.Count > 0
                ? options.ConfiguredColumns
                : DetectColumns(options, cancellationToken);
        if (resolvedColumns.Count == 0)
            yield break;

        using var reader = OpenReader(options.Path, options.Unicode, options.CodePage);
        var text = reader.ReadToEnd();
        cancellationToken.ThrowIfCancellationRequested();
        var pos = SkipHeaderRows(text, options.HeaderRowDelimiter, Math.Max(0, options.HeaderRowsToSkip));
        if (pos >= text.Length)
            yield break;

        var rowDelim = FlatFileDelimiters.Value(options.RowDelimiter);
        var colDelim = FlatFileDelimiters.Value(options.ColumnDelimiter);
        var qualifier = options.TextQualifier ?? string.Empty;

        if (options.ColumnNamesInFirstRow)
            SkipOneDataRecord(text, ref pos, options.Format, resolvedColumns, colDelim, rowDelim, qualifier);

        while (pos < text.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var startPos = pos;
            var values = ReadOneDataRecord(text, ref pos, options.Format, resolvedColumns, colDelim, rowDelim, qualifier);
            if (values is null)
                yield break;
            yield return values;
            if (pos == startPos)
                yield break;
        }
    }

    private static FlatFileSourceColumn ApplyInferredType(FlatFileSourceColumn column, string inferred, bool unicode,
        int maxObservedLength)
    {
        if (!TableDesignerDataTypeCatalog.TryParse(inferred, out var spec))
            return column with { DataType = inferred, OutputColumnWidth = Math.Max(50, maxObservedLength) };

        if (spec.BaseType == "nvarchar")
        {
            var stringType = unicode ? "nvarchar" : "varchar";
            var width = spec.IsMax ? 4000 : Math.Max(spec.Length ?? 50, maxObservedLength);
            var formatted = spec.IsMax
                ? $"{stringType}(max)"
                : FormattableString.Invariant($"{stringType}({width})");
            return column with
            {
                DataType = formatted,
                OutputColumnWidth = width,
                DataPrecision = 0,
                DataScale = 0
            };
        }

        if (spec.BaseType == "decimal")
        {
            return column with
            {
                DataType = spec.FormattedText,
                DataPrecision = spec.Precision ?? 18,
                DataScale = spec.Scale ?? 0,
                OutputColumnWidth = 0
            };
        }

        return column with
        {
            DataType = spec.FormattedText,
            DataPrecision = 0,
            DataScale = 0,
            OutputColumnWidth = 0
        };
    }

    private static IReadOnlyList<FlatFileSourceColumn> DetectDelimitedColumns(string text, int start,
        FlatFileSourceOptions options)
    {
        var rowDelim = FlatFileDelimiters.Value(options.RowDelimiter);
        var colDelim = FlatFileDelimiters.Value(options.ColumnDelimiter);
        var qualifier = options.TextQualifier ?? string.Empty;

        var fields = ReadDelimitedRecord(text, ref start, colDelim, rowDelim, qualifier);
        if (fields.Count == 0)
            return [];

        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var columns = new FlatFileSourceColumn[fields.Count];
        for (var index = 0; index < fields.Count; index++)
        {
            var rawName = options.ColumnNamesInFirstRow ? fields[index].Trim() : string.Empty;
            var baseName = string.IsNullOrWhiteSpace(rawName)
                ? FormattableString.Invariant($"Column {index}")
                : rawName;
            var name = UniqueColumnName(baseName, used);
            var delimiter = index == fields.Count - 1 ? options.RowDelimiter : options.ColumnDelimiter;
            columns[index] = new FlatFileSourceColumn(
                Name: name,
                ColumnDelimiter: delimiter,
                ColumnType: FlatFileColumnKind.Delimited,
                InputColumnWidth: 0,
                DataPrecision: 0,
                DataScale: 0,
                DataType: ImportExportColumnMappings.FlatFileColumnType,
                OutputColumnWidth: 50,
                TextQualified: true);
        }

        return columns;
    }

    private static IReadOnlyList<FlatFileSourceColumn> DetectFixedWidthColumns(string text, int start,
        FlatFileSourceOptions options)
    {
        var rowDelim = FlatFileDelimiters.Value(options.RowDelimiter);
        var lines = new List<string>();
        var pos = start;
        while (pos < text.Length && lines.Count < 50)
        {
            var next = text.IndexOf(rowDelim, pos, StringComparison.Ordinal);
            if (next < 0)
            {
                var tail = text[pos..];
                if (tail.Length > 0)
                    lines.Add(tail);
                break;
            }
            lines.Add(text[pos..next]);
            pos = next + rowDelim.Length;
        }

        var nonEmpty = lines.Where(line => !string.IsNullOrWhiteSpace(line)).ToArray();
        if (nonEmpty.Length == 0)
            return [];

        var starts = DetectFixedWidthStarts(nonEmpty);
        var maxLine = nonEmpty.Max(line => line.Length);
        var firstLine = lines[0];
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var columns = new FlatFileSourceColumn[starts.Count];
        for (var index = 0; index < starts.Count; index++)
        {
            var colStart = starts[index];
            var colEnd = index + 1 < starts.Count ? starts[index + 1] : maxLine;
            var width = Math.Max(1, colEnd - colStart);
            var rawName = string.Empty;
            if (options.ColumnNamesInFirstRow && colStart < firstLine.Length)
            {
                var sliceEnd = Math.Min(colEnd, firstLine.Length);
                rawName = firstLine[colStart..sliceEnd].Trim();
            }
            var baseName = string.IsNullOrWhiteSpace(rawName)
                ? FormattableString.Invariant($"Column {index}")
                : rawName;
            var isLast = index == starts.Count - 1;
            var kind = options.Format == FlatFileLayout.RaggedRight && isLast
                ? FlatFileColumnKind.Delimited
                : FlatFileColumnKind.FixedWidth;
            columns[index] = new FlatFileSourceColumn(
                Name: UniqueColumnName(baseName, used),
                ColumnDelimiter: options.RowDelimiter,
                ColumnType: kind,
                InputColumnWidth: kind == FlatFileColumnKind.FixedWidth ? width : 0,
                DataPrecision: 0,
                DataScale: 0,
                DataType: ImportExportColumnMappings.FlatFileColumnType,
                OutputColumnWidth: Math.Max(50, width),
                TextQualified: false);
        }

        return columns;
    }

    private static List<int> DetectFixedWidthStarts(string[] rows)
    {
        var starts = new List<int> { 0 };
        if (rows.Length < 2)
            return starts;
        var width = rows.Max(line => line.Length);
        for (var index = 2; index < width; index++)
        {
            if (rows.All(row => IsSpace(row, index - 2) && IsSpace(row, index - 1)) &&
                rows.Any(row => !IsSpace(row, index)) &&
                rows.Any(row => row.Length > starts[^1] &&
                                row.AsSpan(starts[^1], Math.Min(row.Length, index) - starts[^1]).ContainsAnyExcept(' ')))
            {
                starts.Add(index);
            }
        }
        return starts;
    }

    private static bool IsSpace(string line, int index) => index >= line.Length || line[index] == ' ';

    private static List<IReadOnlyList<string?>> ReadDataRows(FlatFileSourceOptions options,
        IReadOnlyList<FlatFileSourceColumn> columns, int maxRows, bool applyDataRowsToSkip,
        CancellationToken cancellationToken)
    {
        using var reader = OpenReader(options.Path, options.Unicode, options.CodePage);
        var text = ReadTextPrefix(reader, maxChars: 1_048_576, cancellationToken);
        var pos = SkipHeaderRows(text, options.HeaderRowDelimiter, Math.Max(0, options.HeaderRowsToSkip));
        if (pos >= text.Length)
            return [];

        var rowDelim = FlatFileDelimiters.Value(options.RowDelimiter);
        var colDelim = FlatFileDelimiters.Value(options.ColumnDelimiter);
        var qualifier = options.TextQualifier ?? string.Empty;

        // Skip the column names row when present.
        if (options.ColumnNamesInFirstRow)
            SkipOneDataRecord(text, ref pos, options.Format, columns, colDelim, rowDelim, qualifier);

        // Skip Data rows to skip (Preview tab).
        var dataSkip = applyDataRowsToSkip ? Math.Max(0, options.DataRowsToSkip) : 0;
        for (var skipped = 0; skipped < dataSkip && pos < text.Length; skipped++)
            SkipOneDataRecord(text, ref pos, options.Format, columns, colDelim, rowDelim, qualifier);

        var rows = new List<IReadOnlyList<string?>>();
        while (pos < text.Length && rows.Count < maxRows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var startPos = pos;
            var values = ReadOneDataRecord(text, ref pos, options.Format, columns, colDelim, rowDelim, qualifier);
            if (values is null)
                break;
            rows.Add(values);
            if (pos == startPos)
                break;
        }

        return rows;
    }

    private static void SkipOneDataRecord(string text, ref int pos, FlatFileLayout format,
        IReadOnlyList<FlatFileSourceColumn> columns, string colDelim, string rowDelim, string qualifier) =>
        _ = ReadOneDataRecord(text, ref pos, format, columns, colDelim, rowDelim, qualifier);

    private static string?[]? ReadOneDataRecord(string text, ref int pos, FlatFileLayout format,
        IReadOnlyList<FlatFileSourceColumn> columns, string colDelim, string rowDelim, string qualifier)
    {
        if (pos >= text.Length)
            return null;

        if (format == FlatFileLayout.Delimited)
        {
            var raw = ReadDelimitedRecord(text, ref pos, colDelim, rowDelim, qualifier, columns);
            if (raw.Count == 0)
                return null;
            var result = new string?[columns.Count];
            for (var index = 0; index < columns.Count; index++)
                result[index] = index < raw.Count ? raw[index] : string.Empty;
            return result;
        }

        // Fixed width or Ragged right.
        if (format == FlatFileLayout.RaggedRight)
        {
            var result = new string?[columns.Count];
            for (var index = 0; index < columns.Count; index++)
            {
                if (index == columns.Count - 1)
                {
                    var next = text.IndexOf(rowDelim, pos, StringComparison.Ordinal);
                    if (next < 0)
                    {
                        result[index] = text[pos..].Trim();
                        pos = text.Length;
                    }
                    else
                    {
                        result[index] = text[pos..next].Trim();
                        pos = next + rowDelim.Length;
                    }
                }
                else
                {
                    var width = Math.Max(0, columns[index].InputColumnWidth);
                    var remaining = text.Length - pos;
                    var take = Math.Min(width, remaining);
                    var nextDelim = text.IndexOf(rowDelim, pos, take, StringComparison.Ordinal);
                    if (nextDelim >= 0)
                    {
                        result[index] = text[pos..nextDelim].Trim();
                        pos = nextDelim;
                    }
                    else
                    {
                        result[index] = text.Substring(pos, take).Trim();
                        pos += take;
                    }
                }
            }
            return result;
        }

        // FixedWidth: slice by InputColumnWidth per column, skipping trailing row delimiter if present.
        var fixedResult = new string?[columns.Count];
        var nextLine = text.IndexOf(rowDelim, pos, StringComparison.Ordinal);
        var lineEnd = nextLine < 0 ? text.Length : nextLine;
        var cursor = pos;
        for (var index = 0; index < columns.Count; index++)
        {
            var width = Math.Max(0, columns[index].InputColumnWidth);
            if (cursor >= lineEnd)
            {
                fixedResult[index] = string.Empty;
                continue;
            }
            var take = width > 0 ? Math.Min(width, lineEnd - cursor) : lineEnd - cursor;
            fixedResult[index] = text.Substring(cursor, take).Trim();
            cursor += take;
        }
        pos = nextLine < 0 ? text.Length : nextLine + rowDelim.Length;
        return fixedResult;
    }

    private static List<string> ReadDelimitedRecord(string text, ref int pos, string defaultColDelim, string rowDelim,
        string qualifier, IReadOnlyList<FlatFileSourceColumn>? columns = null)
    {
        var fields = new List<string>();
        var field = new StringBuilder();
        var colIndex = 0;

        while (pos < text.Length)
        {
            var colDelim = columns is not null && colIndex < columns.Count - 1
                ? FlatFileDelimiters.Value(columns[colIndex].ColumnDelimiter)
                : defaultColDelim;
            var allowQualifier = !string.IsNullOrEmpty(qualifier) &&
                (columns is null || colIndex >= columns.Count || columns[colIndex].TextQualified);

            field.Clear();
            if (allowQualifier && StartsAt(text, pos, qualifier))
            {
                pos += qualifier.Length;
                while (pos < text.Length)
                {
                    if (StartsAt(text, pos, qualifier))
                    {
                        pos += qualifier.Length;
                        if (StartsAt(text, pos, qualifier))
                        {
                            field.Append(qualifier);
                            pos += qualifier.Length;
                            continue;
                        }
                        break;
                    }
                    field.Append(text[pos++]);
                }

                // Consume until next column delimiter or row delimiter.
                while (pos < text.Length && !StartsAt(text, pos, colDelim) && !StartsAt(text, pos, rowDelim))
                    pos++;
            }
            else
            {
                while (pos < text.Length && !StartsAt(text, pos, colDelim) && !StartsAt(text, pos, rowDelim))
                    field.Append(text[pos++]);
            }

            fields.Add(field.ToString());
            colIndex++;

            if (StartsAt(text, pos, rowDelim))
            {
                pos += rowDelim.Length;
                return fields;
            }
            if (StartsAt(text, pos, colDelim))
            {
                pos += colDelim.Length;
                if (pos >= text.Length)
                {
                    fields.Add(string.Empty);
                    return fields;
                }
                continue;
            }

            return fields;
        }

        return fields;
    }

    private static int SkipHeaderRows(string text, FlatFileDelimiter headerDelimiter, int count)
    {
        if (count <= 0)
            return 0;
        var delimiter = FlatFileDelimiters.Value(headerDelimiter);
        var pos = 0;
        for (var skipped = 0; skipped < count && pos < text.Length; skipped++)
        {
            var next = text.IndexOf(delimiter, pos, StringComparison.Ordinal);
            if (next < 0)
                return text.Length;
            pos = next + delimiter.Length;
        }
        return pos;
    }

    private static bool StartsAt(string text, int index, string value) =>
        value.Length > 0 && index + value.Length <= text.Length &&
        string.CompareOrdinal(text, index, value, 0, value.Length) == 0;

    private static StreamReader OpenReader(string path, bool unicode, int codePage) =>
        new(path, ResolveEncoding(unicode, codePage), detectEncodingFromByteOrderMarks: true);

    private static string ReadTextPrefix(StreamReader reader, int maxChars, CancellationToken cancellationToken)
    {
        var builder = new StringBuilder();
        var buffer = new char[4096];
        while (builder.Length < maxChars)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var toRead = Math.Min(buffer.Length, maxChars - builder.Length);
            var read = reader.Read(buffer, 0, toRead);
            if (read == 0)
                break;
            builder.Append(buffer, 0, read);
        }
        return builder.ToString();
    }

    private static string UniqueColumnName(string name, HashSet<string> used)
    {
        var candidate = name[..Math.Min(name.Length, ImportExportColumnMappings.MaxNameLength)];
        for (var number = 2; !used.Add(candidate); number++)
        {
            var suffix = FormattableString.Invariant($"_{number}");
            candidate = name[..Math.Min(name.Length, ImportExportColumnMappings.MaxNameLength - suffix.Length)] + suffix;
        }
        return candidate;
    }

    /// <summary>Minimal Windows-1252 decoder/encoder without requiring System.Text.Encoding.CodePages.</summary>
    private sealed class Windows1252Encoding : Encoding
    {
        public static readonly Windows1252Encoding Instance = new();

        private static readonly char[] HighMap =
        [
            '\u20AC', '\u0081', '\u201A', '\u0192', '\u201E', '\u2026', '\u2020', '\u2021',
            '\u02C6', '\u2030', '\u0160', '\u2039', '\u0152', '\u008D', '\u017D', '\u008F',
            '\u0090', '\u2018', '\u2019', '\u201C', '\u201D', '\u2022', '\u2013', '\u2014',
            '\u02DC', '\u2122', '\u0161', '\u203A', '\u0153', '\u009D', '\u017E', '\u0178'
        ];

        public override int CodePage => 1252;
        public override int GetByteCount(char[] chars, int index, int count) => count;

        public override int GetBytes(char[] chars, int charIndex, int charCount, byte[] bytes, int byteIndex)
        {
            for (var i = 0; i < charCount; i++)
            {
                var ch = chars[charIndex + i];
                if (ch <= 0xFF && (ch < 0x80 || ch > 0x9F))
                    bytes[byteIndex + i] = (byte)ch;
                else
                {
                    var mapped = Array.IndexOf(HighMap, ch);
                    bytes[byteIndex + i] = mapped >= 0 ? (byte)(0x80 + mapped) : (byte)'?';
                }
            }
            return charCount;
        }

        public override int GetCharCount(byte[] bytes, int index, int count) => count;

        public override int GetChars(byte[] bytes, int byteIndex, int byteCount, char[] chars, int charIndex)
        {
            for (var i = 0; i < byteCount; i++)
            {
                var b = bytes[byteIndex + i];
                chars[charIndex + i] = b is >= 0x80 and <= 0x9F ? HighMap[b - 0x80] : (char)b;
            }
            return byteCount;
        }

        public override int GetMaxByteCount(int charCount) => charCount;
        public override int GetMaxCharCount(int byteCount) => byteCount;
    }
}
