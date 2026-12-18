using System.Text;

namespace Tsdm.Core;

public sealed record FlatFileFormat(Encoding Encoding, char? Delimiter, IReadOnlyList<int> ColumnStarts, bool HasHeader);
public sealed record FlatFileColumn(string Name, string SqlType, bool AllowNulls);

/// <summary>Detects a format from the first 200 physical lines and infers types from up to
/// 10,000 data records (P2-009 §7). Preview and type inference use the same parser.</summary>
public sealed record FlatFileSample(
    FlatFileFormat Format,
    IReadOnlyList<FlatFileColumn> Columns,
    IReadOnlyList<string[]> PreviewRows)
{
    private const int FormatLineLimit = 200;
    private const int TypeRowLimit = 10_000;
    private const int PreviewRowLimit = 50;
    private static readonly Encoding StrictUtf8 = new UTF8Encoding(false, true);
    private static readonly char[] Delimiters = [',', ';', '\t', '|'];
    private int PreambleLength { get; init; }

    public IEnumerable<string[]> ReadRows(string path, CancellationToken cancellationToken)
    {
        using var stream = File.OpenRead(path);
        stream.Position = PreambleLength;
        using var reader = new StreamReader(stream, Format.Encoding, detectEncodingFromByteOrderMarks: false);
        var records = Format.Delimiter is { } separator
            ? ReadDelimited(reader, separator, allowPartialLastRecord: false, cancellationToken)
            : ReadFixedWidth(reader, Format.ColumnStarts, cancellationToken);
        using var rows = records.Skip(Format.HasHeader ? 1 : 0).GetEnumerator();
        for (long number = 1; ; number++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                if (!rows.MoveNext())
                    yield break;
            }
            catch (Exception error) when (error is InvalidDataException or DecoderFallbackException)
            {
                throw new FlatFileRowException(number, [], error);
            }

            if (rows.Current.Length != Columns.Count)
                throw new FlatFileRowException(number, rows.Current);
            yield return rows.Current;
        }
    }

    public static FlatFileSample Read(string path, CancellationToken cancellationToken = default)
    {
        using var stream = File.OpenRead(path);
        Span<byte> prefix = stackalloc byte[4];
        var bytes = prefix[..stream.ReadAtLeast(prefix, prefix.Length, false)];
        var (encoding, offset) = DetectEncoding(bytes);
        try
        {
            return ReadSample(stream, encoding, offset, cancellationToken);
        }
        catch (DecoderFallbackException) when (offset == 0)
        {
            return ReadSample(stream, Encoding.Latin1, 0, cancellationToken);
        }
    }

    private static (Encoding Encoding, int Offset) DetectEncoding(ReadOnlySpan<byte> bytes)
    {
        if (bytes.StartsWith(new byte[] { 0xFF, 0xFE, 0, 0 }))
            return (new UTF32Encoding(false, false, true), 4);
        if (bytes.StartsWith(new byte[] { 0, 0, 0xFE, 0xFF }))
            return (new UTF32Encoding(true, false, true), 4);
        if (bytes.StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }))
            return (StrictUtf8, 3);
        if (bytes.StartsWith(new byte[] { 0xFF, 0xFE }))
            return (new UnicodeEncoding(false, false, true), 2);
        if (bytes.StartsWith(new byte[] { 0xFE, 0xFF }))
            return (new UnicodeEncoding(true, false, true), 2);
        return (StrictUtf8, 0);
    }

    private static FlatFileSample ReadSample(FileStream stream, Encoding encoding, int offset, CancellationToken token)
    {
        stream.Position = offset;
        using var reader = new StreamReader(stream, encoding, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
        var lines = new List<string>(FormatLineLimit);
        for (var index = 0; index < FormatLineLimit && reader.ReadLine() is { } line; index++)
        {
            token.ThrowIfCancellationRequested();
            lines.Add(line);
        }

        bool sampleTruncated = !reader.EndOfStream;
        char? delimiter = DetectDelimiter(lines, sampleTruncated, token);
        int[] starts = delimiter is null ? DetectFixedWidth(lines) : [];
        reader.DiscardBufferedData();
        stream.Position = offset;
        var records = (delimiter is { } separator
            ? ReadDelimited(reader, separator, allowPartialLastRecord: false, token)
            : ReadFixedWidth(reader, starts, token)).Take(TypeRowLimit + 1).ToArray();

        if (records.Length == 0)
            throw new InvalidDataException();

        int width = records[0].Length;
        // Read one extra record to allow for a header. A headerless file uses the first 10,000.
        bool hasHeader = records.Length > 1 && records[0].All(FlatFileTypeInference.IsHeaderLabel) &&
            Enumerable.Range(0, width).Any(column =>
                !FlatFileTypeInference.Infer(records.Skip(1).Where(row => row.Length == width)
                    .Select(row => row[column]).ToArray()).StartsWith("nvarchar", StringComparison.Ordinal));
        var data = records.Skip(hasHeader ? 1 : 0).Take(TypeRowLimit).ToArray();
        if (data.Any(row => row.Length != width))
            throw new InvalidDataException();

        var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var columns = new FlatFileColumn[width];
        for (var column = 0; column < width; column++)
        {
            token.ThrowIfCancellationRequested();
            string name = hasHeader ? records[0][column].Trim() : FormattableString.Invariant($"Column{column + 1}");
            var values = data.Select(row => row[column]).ToArray();
            columns[column] = new FlatFileColumn(UniqueColumnName(name, usedNames),
                FlatFileTypeInference.Infer(values), values.Any(string.IsNullOrWhiteSpace));
        }

        return new(new FlatFileFormat(encoding, delimiter, starts, hasHeader), columns,
            data.Take(PreviewRowLimit).ToArray())
        { PreambleLength = offset };
    }

    private static string UniqueColumnName(string name, HashSet<string> used)
    {
        const int maxLength = 128;
        var candidate = name[..Math.Min(name.Length, maxLength)];
        for (int number = 2; !used.Add(candidate); number++)
        {
            var suffix = FormattableString.Invariant($"_{number}");
            candidate = name[..Math.Min(name.Length, maxLength - suffix.Length)] + suffix;
        }

        return candidate;
    }

    private static char? DetectDelimiter(IReadOnlyList<string> lines, bool sampleTruncated, CancellationToken token)
    {
        var sample = string.Join('\n', lines) + (sampleTruncated ? "\n" : string.Empty);
        char? best = null;
        int bestWidth = 1;
        foreach (var delimiter in Delimiters)
        {
            try
            {
                using var reader = new StringReader(sample);
                var records = ReadDelimited(reader, delimiter, sampleTruncated, token).ToArray();
                if (records.Length == 0)
                    continue;

                int width = records[0].Length;
                if (width > bestWidth && records.All(record => record.Length == width))
                {
                    best = delimiter;
                    bestWidth = width;
                }
            }
            catch (InvalidDataException)
            {
                // Quotes may only be meaningful for another delimiter.
            }
        }

        return best;
    }

    private static int[] DetectFixedWidth(IReadOnlyList<string> lines)
    {
        var rows = lines.Where(line => !string.IsNullOrWhiteSpace(line)).ToArray();
        if (rows.Length < 2)
            return [0];

        var starts = new List<int> { 0 };
        int width = rows.Max(line => line.Length);
        // A gap of two aligned spaces marks padding between fields. A row may end in the gap
        // when its remaining fields are empty.
        for (int index = 2; index < width; index++)
        {
            if (rows.All(row => IsPadding(row, index - 2) && IsPadding(row, index - 1)) &&
                rows.Any(row => !IsPadding(row, index)) &&
                rows.Any(row => row.Length > starts[^1] && row.AsSpan(starts[^1], Math.Min(row.Length, index) - starts[^1])
                    .ContainsAnyExcept(' ')))
            {
                starts.Add(index);
            }
        }

        return [.. starts];
    }

    private static bool IsPadding(string line, int index) => index >= line.Length || line[index] == ' ';

    private static IEnumerable<string[]> ReadFixedWidth(TextReader reader, IReadOnlyList<int> starts, CancellationToken token)
    {
        while (reader.ReadLine() is { } line)
        {
            token.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(line))
                continue;

            var fields = new string[starts.Count];
            for (int column = 0; column < starts.Count; column++)
            {
                int start = Math.Min(starts[column], line.Length);
                int end = column + 1 == starts.Count ? line.Length : Math.Min(starts[column + 1], line.Length);
                fields[column] = line[start..end].Trim();
            }

            yield return fields;
        }
    }

    private static IEnumerable<string[]> ReadDelimited(
        TextReader reader, char delimiter, bool allowPartialLastRecord, CancellationToken token)
    {
        var fields = new List<string>();
        var field = new StringBuilder();
        bool quoted = false;
        bool closedQuote = false;
        bool hasField = false;
        int charactersRead = 0;

        while (reader.Read() is var value && value >= 0)
        {
            if ((charactersRead++ & 4095) == 0)
                token.ThrowIfCancellationRequested();

            char character = (char)value;
            if (quoted)
            {
                if (character == '"' && reader.Peek() == '"')
                    reader.Read();
                else if (character == '"')
                {
                    quoted = false;
                    closedQuote = true;
                    continue;
                }

                field.Append(character);
                continue;
            }

            if (character == delimiter || character is '\n' or '\r')
            {
                if (character == delimiter || hasField || fields.Count > 0)
                    fields.Add(field.ToString());
                field.Clear();
                closedQuote = false;
                hasField = false;

                if (character == delimiter)
                    continue;

                if (character == '\r' && reader.Peek() == '\n')
                    reader.Read();
                if (fields.Count > 0)
                    yield return fields.ToArray();
                fields.Clear();
            }
            else if (!hasField && character == '"')
            {
                quoted = true;
                hasField = true;
            }
            else if (closedQuote)
            {
                if (character is not (' ' or '\t'))
                    throw new InvalidDataException();
            }
            else
            {
                field.Append(character);
                hasField = true;
            }
        }

        if (quoted)
        {
            if (!allowPartialLastRecord)
                throw new InvalidDataException();
            yield break;
        }

        if (hasField || fields.Count > 0)
        {
            fields.Add(field.ToString());
            yield return fields.ToArray();
        }
    }
}
