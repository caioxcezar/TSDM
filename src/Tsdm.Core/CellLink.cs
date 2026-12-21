using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Xml;

namespace Tsdm.Core;

/// <summary>What a results-grid cell links to (RS-001 §5 Hyperlink cell).</summary>
public enum CellLinkKind
{
    None,
    Xml,
    Json,
    ExecutionPlan
}

/// <summary>A range of the viewer text that can be folded, as character offsets.</summary>
public readonly record struct FoldRange(int Start, int End);

/// <summary>RS-001 §5 Hyperlink cell: which values the grid shows as links, and the text, folds
/// and tab title of the viewer document a link opens.</summary>
public static class CellLink
{
    /// <summary>Tab title stem of an unnamed column (RS-001 §5 †, OQ-048).</summary>
    public const string UnnamedXmlStem = "XML";

    /// <inheritdoc cref="UnnamedXmlStem"/>
    public const string UnnamedJsonStem = "JSON";

    /// <inheritdoc cref="UnnamedXmlStem"/>
    public const string UnnamedExecutionPlanStem = "ExecutionPlan";

    private static readonly JsonWriterOptions JsonIndented = new()
    {
        Indented = true,
        // Show the value's own characters, not \uXXXX escapes.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private static readonly HashSet<string> TextTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "char", "varchar", "nchar", "nvarchar", "text", "ntext"
    };

    /// <summary>Link kind of a value: showplan XML in an <c>xml</c> or text column links to a
    /// graphical execution plan (P2-001 §7.7); <c>xml</c> and the native <c>json</c> type always
    /// link; with "Display JSON in text columns as Hyperlink" on, a character value that is a JSON
    /// object or array links too. NULL never links.</summary>
    public static CellLinkKind Kind(string sqlType, string? value, bool jsonInTextAsLink)
    {
        if (value is null)
            return CellLinkKind.None;
        if (string.Equals(sqlType, "xml", StringComparison.OrdinalIgnoreCase))
            return ExecutionPlan.LooksLikeShowplanXml(value) ? CellLinkKind.ExecutionPlan : CellLinkKind.Xml;
        if (string.Equals(sqlType, "json", StringComparison.OrdinalIgnoreCase))
            return CellLinkKind.Json;
        if (TextTypes.Contains(sqlType))
        {
            if (ExecutionPlan.LooksLikeShowplanXml(value))
                return CellLinkKind.ExecutionPlan;
            if (jsonInTextAsLink && IsJsonContainer(value))
                return CellLinkKind.Json;
        }
        return CellLinkKind.None;
    }

    /// <summary>A cheap test that rules out most values before <see cref="IsJsonContainer"/>
    /// parses them: the trimmed text starts and ends with matching braces or brackets.</summary>
    public static bool LooksLikeJsonContainer(string value)
    {
        var text = value.AsSpan().Trim();
        return text.Length >= 2 && (text[0] == '{' && text[^1] == '}' || text[0] == '[' && text[^1] == ']');
    }

    /// <summary>True when <paramref name="value"/> is one complete JSON object or array.</summary>
    public static bool IsJsonContainer(string value)
    {
        if (!LooksLikeJsonContainer(value))
            return false;
        try
        {
            using var document = JsonDocument.Parse(value);
            return document.RootElement.ValueKind is JsonValueKind.Object or JsonValueKind.Array;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>Viewer text: the value indented by two spaces per level, or the value as it is
    /// when it does not parse. XML may be a fragment (several elements, text).</summary>
    public static string Format(CellLinkKind kind, string value) => kind switch
    {
        CellLinkKind.Xml => FormatXml(value) ?? value,
        CellLinkKind.Json => FormatJson(value) ?? value,
        _ => value
    };

    /// <summary>Elements, comments and CDATA sections (XML) or objects and arrays (JSON) that
    /// span more than one line of <paramref name="text"/>, outermost first.</summary>
    public static IReadOnlyList<FoldRange> Folds(CellLinkKind kind, string text) => kind switch
    {
        CellLinkKind.Xml => XmlFolds(text),
        CellLinkKind.Json => JsonFolds(text),
        _ => []
    };

    /// <summary>Viewer tab title: the column name, the viewer number and <c>.xml</c> or
    /// <c>.json</c> (RS-001 §5 †, OQ-048). Characters that cannot appear in a file name become
    /// <c>_</c>, so the title also serves as the proposed file name.</summary>
    public static string Title(CellLinkKind kind, string columnName, int number)
    {
        var stem = string.IsNullOrWhiteSpace(columnName)
            ? kind switch
            {
                CellLinkKind.Json => UnnamedJsonStem,
                CellLinkKind.ExecutionPlan => UnnamedExecutionPlanStem,
                _ => UnnamedXmlStem
            }
            : columnName;
        var extension = kind switch
        {
            CellLinkKind.Json => "json",
            CellLinkKind.ExecutionPlan => "sqlplan",
            _ => "xml"
        };
        var safe = new StringBuilder(stem.Length);
        foreach (var character in stem)
            safe.Append(character is '/' or '\\' or '\0' || char.IsControl(character) ? '_' : character);
        return FormattableString.Invariant($"{safe}{number}.{extension}");
    }

    private static string? FormatXml(string value)
    {
        var settings = new XmlReaderSettings
        {
            ConformanceLevel = ConformanceLevel.Fragment,
            DtdProcessing = DtdProcessing.Ignore,
            XmlResolver = null,
            IgnoreWhitespace = true
        };
        var output = new StringBuilder(value.Length * 2);
        var writerSettings = new XmlWriterSettings
        {
            ConformanceLevel = ConformanceLevel.Fragment,
            Indent = true,
            IndentChars = "  ",
            NewLineChars = "\n",
            OmitXmlDeclaration = true
        };
        try
        {
            using (var reader = XmlReader.Create(new StringReader(value), settings))
            using (var writer = XmlWriter.Create(output, writerSettings))
            {
                writer.WriteNode(reader, defattr: true);
            }
            return output.ToString();
        }
        catch (XmlException)
        {
            return null;
        }
    }

    private static string? FormatJson(string value)
    {
        try
        {
            using var document = JsonDocument.Parse(value);
            using var stream = new MemoryStream();
            using (var writer = new Utf8JsonWriter(stream, JsonIndented))
                document.WriteTo(writer);
            return Encoding.UTF8.GetString(stream.GetBuffer(), 0, (int)stream.Length).ReplaceLineEndings("\n");
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static List<FoldRange> XmlFolds(string text)
    {
        var folds = new List<FoldRange>();
        var lineStarts = LineStarts(text);
        var open = new Stack<int>();
        var settings = new XmlReaderSettings
        {
            ConformanceLevel = ConformanceLevel.Fragment,
            DtdProcessing = DtdProcessing.Ignore,
            XmlResolver = null
        };
        try
        {
            using var reader = XmlReader.Create(new StringReader(text), settings);
            var info = (IXmlLineInfo)reader;
            while (reader.Read())
            {
                switch (reader.NodeType)
                {
                    case XmlNodeType.Element when !reader.IsEmptyElement:
                        // Line positions point after '<'.
                        open.Push(Offset(lineStarts, info) - 1);
                        break;
                    case XmlNodeType.EndElement when open.Count > 0:
                        {
                            int start = open.Pop();
                            int end = text.IndexOf('>', Offset(lineStarts, info));
                            if (end >= 0)
                                Add(folds, text, start, end + 1);
                            break;
                        }
                    case XmlNodeType.Comment:
                        {
                            // After "<!--"; the comment ends with "-->".
                            int start = Offset(lineStarts, info) - 4;
                            Add(folds, text, start, start + 4 + reader.Value.Length + 3);
                            break;
                        }
                    case XmlNodeType.CDATA:
                        {
                            // After "<![CDATA["; the section ends with "]]>".
                            int start = Offset(lineStarts, info) - 9;
                            Add(folds, text, start, start + 9 + reader.Value.Length + 3);
                            break;
                        }
                }
            }
        }
        catch (XmlException)
        {
            // Text that does not parse keeps the folds found before the error.
        }
        folds.Sort((a, b) => a.Start != b.Start ? a.Start.CompareTo(b.Start) : b.End.CompareTo(a.End));
        return folds;
    }

    private static List<FoldRange> JsonFolds(string text)
    {
        var folds = new List<FoldRange>();
        var open = new Stack<int>();
        bool inString = false;
        for (int i = 0; i < text.Length; i++)
        {
            char character = text[i];
            if (inString)
            {
                if (character == '\\')
                    i++;
                else if (character == '"')
                    inString = false;
                continue;
            }
            switch (character)
            {
                case '"':
                    inString = true;
                    break;
                case '{' or '[':
                    open.Push(i);
                    break;
                case '}' or ']' when open.Count > 0:
                    Add(folds, text, open.Pop(), i + 1);
                    break;
            }
        }
        folds.Sort((a, b) => a.Start != b.Start ? a.Start.CompareTo(b.Start) : b.End.CompareTo(a.End));
        return folds;
    }

    private static void Add(List<FoldRange> folds, string text, int start, int end)
    {
        if (start < 0 || end > text.Length || start >= end)
            return;
        if (text.AsSpan(start, end - start).IndexOf('\n') >= 0)
            folds.Add(new FoldRange(start, end));
    }

    private static List<int> LineStarts(string text)
    {
        var starts = new List<int> { 0 };
        for (int i = 0; i < text.Length; i++)
            if (text[i] == '\n')
                starts.Add(i + 1);
        return starts;
    }

    private static int Offset(List<int> lineStarts, IXmlLineInfo info) =>
        lineStarts[info.LineNumber - 1] + info.LinePosition - 1;
}
