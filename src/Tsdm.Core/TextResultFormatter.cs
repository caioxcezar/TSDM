using System.Globalization;
using System.Text;

namespace Tsdm.Core;

/// <summary>One column of a result set as Results to Text sees it.</summary>
public sealed record TextResultColumn(
    string Name,
    string SqlType,
    int? ColumnSize = null,
    int? NumericPrecision = null,
    int? NumericScale = null);

/// <summary>Formats one result set in the Results to Text layout (RS-003 §7): column-aligned
/// (header, dashed underline, padded rows, optional numeric right-alignment) or delimited
/// (comma, tab, space, or custom delimiter without padding, underline, or quoting).</summary>
public sealed class TextResultFormatter
{
    /// <summary>"Maximum number of characters displayed in each column" default (RS-003 §5).</summary>
    public const int DefaultMaxCharsPerColumn = 256;

    /// <summary>Minimum allowed value in Tools ▸ Options / Query Options (QE-008 §5).</summary>
    public const int MinimumMaxCharsPerColumn = 30;

    /// <summary>Maximum allowed value in Tools ▸ Options / Query Options (QE-008 §5).</summary>
    public const int MaximumMaxCharsPerColumn = 8192;

    private readonly QueryTextOutputFormat _outputFormat;
    private readonly string _delimiter;
    private readonly int _maxCharsPerColumn;
    private readonly bool _rightAlignNumeric;
    private readonly bool[] _isNumeric;
    private readonly int[] _widths;

    public TextResultFormatter(IReadOnlyList<TextResultColumn> columns, int maxCharsPerColumn = DefaultMaxCharsPerColumn)
        : this(columns, QueryTextResultOptions.Default with { MaxCharsPerColumn = maxCharsPerColumn })
    {
    }

    public TextResultFormatter(IReadOnlyList<TextResultColumn> columns, QueryTextResultOptions? options)
    {
        ArgumentNullException.ThrowIfNull(columns);
        var effective = options ?? QueryTextResultOptions.Default;
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(effective.MaxCharsPerColumn);

        _outputFormat = Enum.IsDefined(effective.OutputFormat)
            ? effective.OutputFormat
            : QueryTextResultOptions.DefaultOutputFormat;
        _maxCharsPerColumn = effective.MaxCharsPerColumn;
        _delimiter = ResolveDelimiter(_outputFormat, effective.CustomDelimiter);
        _rightAlignNumeric = _outputFormat == QueryTextOutputFormat.ColumnAligned && effective.RightAlignNumeric;
        _isNumeric = [.. columns.Select(column => IsNumericType(column.SqlType))];
        _widths = [.. columns.Select(column =>
            Math.Max(1, Math.Min(
                Math.Max(column.Name.Length, TypeWidth(column.SqlType, _maxCharsPerColumn,
                    column.ColumnSize, column.NumericPrecision, column.NumericScale)),
                _maxCharsPerColumn)))];

        if (!effective.IncludeHeaders)
        {
            Header = string.Empty;
        }
        else if (_outputFormat == QueryTextOutputFormat.ColumnAligned)
        {
            Header = ColumnAlignedLine([.. columns.Select(column => column.Name)], isHeader: true) + "\n"
                + string.Join(' ', _widths.Select(width => new string('-', width))) + "\n";
        }
        else
        {
            // RS-003 §7 Delimited formats †: header names separated by the delimiter, underline omitted.
            Header = DelimitedLine([.. columns.Select(column => column.Name)]) + "\n";
        }
    }

    /// <summary>Output format used by this formatter (QE-008 §5, RS-003 §7).</summary>
    public QueryTextOutputFormat OutputFormat => _outputFormat;

    /// <summary>Width of each column in characters.</summary>
    public IReadOnlyList<int> Widths => _widths;

    /// <summary>Formatted header text (empty when "Include column headers" is off).</summary>
    public string Header { get; }

    /// <summary>One data line ending with a line break. NULL prints as <c>NULL</c>; longer
    /// values are cut without a marker; column-aligned mode pads values and skips trailing spaces
    /// on the last column, while delimited modes write unpadded values separated by the delimiter.</summary>
    public string Row(IReadOnlyList<string?> cells)
    {
        ArgumentNullException.ThrowIfNull(cells);
        if (cells.Count != _widths.Length)
            throw new ArgumentException($"Expected {_widths.Length} cells, got {cells.Count}.", nameof(cells));
        return (_outputFormat == QueryTextOutputFormat.ColumnAligned
            ? ColumnAlignedLine(cells, isHeader: false)
            : DelimitedLine(cells)) + "\n";
    }

    /// <summary>True when <paramref name="sqlType"/> is a SQL Server numeric type subject to
    /// "Right align numeric values" in column-aligned text results (RS-003 §7, QE-008 §5).</summary>
    public static bool IsNumericType(string sqlType)
    {
        var (baseType, _, _, _) = ParseType(sqlType);
        return baseType is "bigint" or "bit" or "decimal" or "float" or "int"
            or "money" or "numeric" or "real" or "smallint" or "smallmoney" or "tinyint";
    }

    /// <summary>Display width of a type before the column name and the per-column maximum
    /// are applied (RS-003 §7 step 5). Uses declared column length, precision or scale when
    /// provided either via metadata parameters or inline in <paramref name="sqlType"/>
    /// (for example <c>varchar(8)</c> or <c>decimal(9,4)</c>).</summary>
    public static int TypeWidth(
        string sqlType,
        int maxCharsPerColumn = DefaultMaxCharsPerColumn,
        int? columnSize = null,
        int? numericPrecision = null,
        int? numericScale = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxCharsPerColumn);
        var (baseType, parsedFirst, parsedSecond, isMax) = ParseType(sqlType);
        if (isMax)
            return maxCharsPerColumn;

        var size = columnSize ?? parsedFirst;
        var precision = numericPrecision ?? parsedFirst;
        var scale = numericScale ?? (baseType is "decimal" or "numeric" ? parsedSecond : parsedFirst);

        return baseType switch
        {
            "int" => 11,
            "bigint" => 20,
            "smallint" => 6,
            "tinyint" => 3,
            "bit" => 5,
            "money" => 21,
            "smallmoney" => 12,
            "float" => 24,
            "real" => 15,
            "datetime" => 23,
            "smalldatetime" => 19,
            "date" => 10,
            "datetime2" => scale is >= 0 and <= 7 ? (scale.Value == 0 ? 19 : 20 + scale.Value) : 27,
            "datetimeoffset" => scale is >= 0 and <= 7 ? (scale.Value == 0 ? 26 : 27 + scale.Value) : 34,
            "time" => scale is >= 0 and <= 7 ? (scale.Value == 0 ? 8 : 9 + scale.Value) : 16,
            "uniqueidentifier" => 36,
            "decimal" or "numeric" => precision is > 0 ? precision.Value + 2 : maxCharsPerColumn,
            "char" or "varchar" or "nchar" or "nvarchar" =>
                size is > 0 and < int.MaxValue ? size.Value : maxCharsPerColumn,
            "binary" or "varbinary" =>
                size is > 0 and < int.MaxValue ? (int)Math.Min((long)size.Value * 2 + 2, maxCharsPerColumn) : maxCharsPerColumn,
            _ => maxCharsPerColumn
        };
    }

    private static (string BaseType, int? First, int? Second, bool IsMax) ParseType(string sqlType)
    {
        var normalized = sqlType.Trim();
        int sysPrefix = normalized.LastIndexOf(".sys.", StringComparison.OrdinalIgnoreCase);
        if (sysPrefix >= 0)
            normalized = normalized[(sysPrefix + ".sys.".Length)..];

        int open = normalized.IndexOf('(', StringComparison.Ordinal);
        if (open < 0 || !normalized.EndsWith(')'))
            return (normalized.ToLowerInvariant(), null, null, false);

        var baseType = normalized[..open].Trim().ToLowerInvariant();
        var args = normalized[(open + 1)..^1].Trim();
        if (args.Equals("max", StringComparison.OrdinalIgnoreCase))
            return (baseType, null, null, true);

        int comma = args.IndexOf(',', StringComparison.Ordinal);
        if (comma < 0)
        {
            return int.TryParse(args, NumberStyles.Integer, CultureInfo.InvariantCulture, out int single)
                ? (baseType, single, null, false)
                : (baseType, null, null, false);
        }

        int? first = int.TryParse(args[..comma].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int p)
            ? p
            : null;
        int? second = int.TryParse(args[(comma + 1)..].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int s)
            ? s
            : null;
        return (baseType, first, second, false);
    }

    private static string ResolveDelimiter(QueryTextOutputFormat format, string? customDelimiter) => format switch
    {
        QueryTextOutputFormat.CommaDelimited => ",",
        QueryTextOutputFormat.TabDelimited => "\t",
        QueryTextOutputFormat.SpaceDelimited => " ",
        QueryTextOutputFormat.CustomDelimiter => customDelimiter is { Length: > 1 } trimmed
            ? trimmed[..1]
            : customDelimiter ?? string.Empty,
        _ => " "
    };

    private string ColumnAlignedLine(IReadOnlyList<string?> cells, bool isHeader)
    {
        var line = new StringBuilder();
        for (int i = 0; i < cells.Count; i++)
        {
            if (i > 0)
                line.Append(' ');
            var text = Flatten(cells[i] ?? "NULL");
            if (text.Length > _widths[i])
                text = text[.._widths[i]];
            var padding = _widths[i] - text.Length;
            if (!isHeader && _rightAlignNumeric && _isNumeric[i])
            {
                if (padding > 0)
                    line.Append(' ', padding);
                line.Append(text);
            }
            else
            {
                line.Append(text);
                if (i < cells.Count - 1 && padding > 0)
                    line.Append(' ', padding);
            }
        }
        return line.ToString();
    }

    private string DelimitedLine(IReadOnlyList<string?> cells)
    {
        var line = new StringBuilder();
        for (int i = 0; i < cells.Count; i++)
        {
            if (i > 0)
                line.Append(_delimiter);
            var text = Flatten(cells[i] ?? "NULL");
            if (text.Length > _maxCharsPerColumn)
                text = text[.._maxCharsPerColumn];
            line.Append(text);
        }
        return line.ToString();
    }

    // RS-003 §7 step 8 †: line breaks inside values print as spaces.
    private static string Flatten(string value) =>
        value.AsSpan().IndexOfAny('\r', '\n') < 0 ? value : value.Replace("\r\n", " ", StringComparison.Ordinal).Replace('\r', ' ').Replace('\n', ' ');
}

/// <summary>Tracks whether a streaming Results to Text view should continue following the end of
/// output, stopping as soon as the user scrolls up (RS-003 §7 Streaming and scrolling).</summary>
public sealed class TextScrollFollowState
{
    private const double BottomTolerance = 1.0;

    private bool _enabled;
    private bool _following;
    private double _lastVerticalOffset;

    public TextScrollFollowState(bool enabled = true)
    {
        _enabled = enabled;
        _following = enabled;
    }

    /// <summary>True when new output should scroll the view to the bottom.</summary>
    public bool IsFollowing => _enabled && _following;

    /// <summary>Resets follow state for a new query run.</summary>
    public void Reset(bool enabled)
    {
        _enabled = enabled;
        _following = enabled;
        _lastVerticalOffset = 0;
    }

    /// <summary>Records a programmatic scroll offset so it is not misclassified as user input.</summary>
    public void RecordProgrammaticScroll(double verticalOffset) =>
        _lastVerticalOffset = Math.Max(0, verticalOffset);

    /// <summary>Updates follow state after a user-initiated vertical scroll offset change.</summary>
    public void OnUserScroll(double verticalOffset, double viewportHeight, double extentHeight)
    {
        var clamped = Math.Max(0, verticalOffset);
        _following = _enabled && IsAtBottom(clamped, viewportHeight, extentHeight);
        _lastVerticalOffset = clamped;
    }

    public static bool IsAtBottom(double verticalOffset, double viewportHeight, double extentHeight) =>
        extentHeight <= viewportHeight + BottomTolerance ||
        verticalOffset + viewportHeight >= extentHeight - BottomTolerance;
}
