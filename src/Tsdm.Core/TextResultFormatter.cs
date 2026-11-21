using System.Text;

namespace Tsdm.Core;

/// <summary>One column of a result set as Results to Text sees it.</summary>
public sealed record TextResultColumn(string Name, string SqlType);

/// <summary>Formats one result set in the column-aligned Results to Text layout (RS-003 §7):
/// a header line, a dashed underline and one line per row. Column widths are fixed by the
/// header, before the first row.</summary>
public sealed class TextResultFormatter
{
    /// <summary>"Maximum number of characters displayed in each column" default (RS-003 §5).</summary>
    public const int DefaultMaxCharsPerColumn = 256;

    private readonly int[] _widths;

    public TextResultFormatter(IReadOnlyList<TextResultColumn> columns, int maxCharsPerColumn = DefaultMaxCharsPerColumn)
    {
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxCharsPerColumn);
        _widths = [.. columns.Select(column =>
            Math.Min(Math.Max(column.Name.Length, TypeWidth(column.SqlType, maxCharsPerColumn)), maxCharsPerColumn))];
        Header = Line([.. columns.Select(column => column.Name)]) + "\n"
            + string.Join(' ', _widths.Select(width => new string('-', width))) + "\n";
    }

    /// <summary>Width of each column in characters.</summary>
    public IReadOnlyList<int> Widths => _widths;

    /// <summary>Header and underline lines, each ending with a line break.</summary>
    public string Header { get; }

    /// <summary>One data line ending with a line break. NULL prints as <c>NULL</c>; longer
    /// values are cut at the column width; the last column is not padded.</summary>
    public string Row(IReadOnlyList<string?> cells)
    {
        ArgumentNullException.ThrowIfNull(cells);
        if (cells.Count != _widths.Length)
            throw new ArgumentException($"Expected {_widths.Length} cells, got {cells.Count}.", nameof(cells));
        return Line(cells) + "\n";
    }

    /// <summary>Display width of a type before the column name and the per-column maximum
    /// are applied (RS-003 §7 step 5). Types whose width depends on a declared length
    /// (for example <c>varchar(n)</c>) are not described by the type name alone and use the
    /// maximum.</summary>
    public static int TypeWidth(string sqlType, int maxCharsPerColumn = DefaultMaxCharsPerColumn) =>
        sqlType.ToLowerInvariant() switch
        {
            "int" => 11,
            "bigint" => 20,
            "smallint" => 6,
            "tinyint" => 3,
            "bit" => 5,
            "money" => 21,
            "smallmoney" => 12,
            "datetime" => 23,
            "smalldatetime" => 19,
            "date" => 10,
            "uniqueidentifier" => 36,
            _ => maxCharsPerColumn
        };

    private string Line(IReadOnlyList<string?> cells)
    {
        var line = new StringBuilder();
        for (int i = 0; i < cells.Count; i++)
        {
            if (i > 0)
                line.Append(' ');
            var text = Flatten(cells[i] ?? "NULL");
            if (text.Length > _widths[i])
                text = text[.._widths[i]];
            line.Append(text);
            if (i < cells.Count - 1)
                line.Append(' ', _widths[i] - text.Length);
        }
        return line.ToString();
    }

    // RS-003 §7 step 8 †: line breaks inside values print as spaces.
    private static string Flatten(string value) =>
        value.AsSpan().IndexOfAny('\r', '\n') < 0 ? value : value.Replace("\r\n", " ", StringComparison.Ordinal).Replace('\r', ' ').Replace('\n', ' ');
}
