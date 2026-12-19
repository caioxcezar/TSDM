using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Tsdm.Core;

/// <summary>P2-007 §7.3 snippet kinds (the <c>SnippetType</c> elements of a <c>.snippet</c> file).</summary>
[Flags]
public enum CodeSnippetTypes
{
    None = 0,
    Expansion = 1,
    SurroundsWith = 2
}

/// <summary>A replaceable field declared under <c>Declarations</c> (<c>Literal</c> or <c>Object</c>).</summary>
public sealed record CodeSnippetLiteral(string Id, string ToolTip, string Default, bool Editable = true);

/// <summary>One piece of a snippet body after its <c>$ID$</c> markers are resolved (P2-007 §7.3).</summary>
public abstract record CodeSnippetPart
{
    /// <summary>Plain text, using <c>\n</c> line breaks.</summary>
    public sealed record Text(string Value) : CodeSnippetPart;

    /// <summary>An occurrence of a declared literal; every occurrence of one ID is linked.</summary>
    public sealed record Field(CodeSnippetLiteral Literal) : CodeSnippetPart;

    /// <summary>The <c>$selected$</c> marker (the selection a Surround With snippet wraps).</summary>
    public sealed record Selected : CodeSnippetPart;

    /// <summary>The <c>$end$</c> marker: where the caret lands when placeholder mode ends.</summary>
    public sealed record End : CodeSnippetPart;
}

/// <summary>A T-SQL code snippet read from the XML <c>.snippet</c> format (P2-007 §7.3).</summary>
public sealed record CodeSnippet(
    string Title,
    string Shortcut,
    string Description,
    string Author,
    CodeSnippetTypes Types,
    IReadOnlyList<CodeSnippetLiteral> Literals,
    string Code,
    string Delimiter = CodeSnippet.DefaultDelimiter)
{
    public const string DefaultDelimiter = "$";
    public const string EndMarker = "end";
    public const string SelectedMarker = "selected";

    public bool IsExpansion => Types.HasFlag(CodeSnippetTypes.Expansion);
    public bool IsSurroundsWith => Types.HasFlag(CodeSnippetTypes.SurroundsWith);

    /// <summary>Splits <see cref="Code"/> into text, linked fields, <c>$selected$</c> and <c>$end$</c>.
    /// A doubled delimiter is a literal delimiter; markers naming no declared literal stay as text.</summary>
    public IReadOnlyList<CodeSnippetPart> ParseBody()
    {
        var literals = Literals.GroupBy(literal => literal.Id, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        var parts = new List<CodeSnippetPart>();
        var text = new StringBuilder();
        var code = Code.ReplaceLineEndings("\n");
        var index = 0;
        while (index < code.Length)
        {
            var open = code.IndexOf(Delimiter, index, StringComparison.Ordinal);
            if (open < 0)
            {
                text.Append(code, index, code.Length - index);
                break;
            }

            text.Append(code, index, open - index);
            var close = code.IndexOf(Delimiter, open + Delimiter.Length, StringComparison.Ordinal);
            if (close < 0)
            {
                text.Append(code, open, code.Length - open);
                break;
            }

            var name = code[(open + Delimiter.Length)..close];
            index = close + Delimiter.Length;
            if (name.Length == 0)
            {
                text.Append(Delimiter);
                continue;
            }

            CodeSnippetPart? marker = name switch
            {
                EndMarker => new CodeSnippetPart.End(),
                SelectedMarker => new CodeSnippetPart.Selected(),
                _ when literals.TryGetValue(name, out var literal) => literal.Editable
                    ? new CodeSnippetPart.Field(literal)
                    : new CodeSnippetPart.Text(literal.Default),
                _ => null
            };
            if (marker is null)
            {
                // Not a marker: keep the opening delimiter and rescan from the closing one, which may open a real marker.
                text.Append(code, open, close - open);
                index = close;
                continue;
            }

            if (marker is CodeSnippetPart.Text literalText)
            {
                text.Append(literalText.Value);
                continue;
            }

            Flush();
            parts.Add(marker);
        }

        Flush();
        return parts;

        void Flush()
        {
            if (text.Length == 0)
                return;
            parts.Add(new CodeSnippetPart.Text(text.ToString()));
            text.Clear();
        }
    }

    /// <summary>The body with every field at its default and the markers removed.</summary>
    public string ExpandDefaults() => string.Concat(ParseBody().Select(part => part switch
    {
        CodeSnippetPart.Text text => text.Value,
        CodeSnippetPart.Field field => field.Literal.Default,
        _ => string.Empty
    }));
}

/// <summary>Why a <c>.snippet</c> file was rejected (P2-007 §7.4).</summary>
public enum CodeSnippetFileError
{
    None,
    NotXml,
    NoSnippet,
    MissingTitle,
    MissingCode,
    UnsupportedLanguage,
    MissingSnippetType,
    MissingLiteralId
}

/// <summary>The result of reading one <c>.snippet</c> file: its snippets, or the first error found.</summary>
public sealed record CodeSnippetFileResult(
    string FileName,
    IReadOnlyList<CodeSnippet> Snippets,
    CodeSnippetFileError Error = CodeSnippetFileError.None,
    string? Detail = null)
{
    public bool IsValid => Error == CodeSnippetFileError.None;
}

/// <summary>P2-007 §7.3 reader for the XML <c>.snippet</c> schema (language <c>SQL</c>).</summary>
public static class CodeSnippetFile
{
    public const string Extension = ".snippet";
    public const string Language = "SQL";
    public const string Namespace = "http://schemas.microsoft.com/VisualStudio/2005/CodeSnippet";

    public static CodeSnippetFileResult Read(string path) =>
        Parse(File.ReadAllText(path), Path.GetFileName(path));

    public static CodeSnippetFileResult Parse(string xml, string fileName)
    {
        XDocument document;
        try
        {
            document = XDocument.Parse(xml, LoadOptions.None);
        }
        catch (XmlException exception)
        {
            return Fail(CodeSnippetFileError.NotXml, exception.Message);
        }

        var root = document.Root!;
        var elements = Is(root, "CodeSnippet") ? [root] : Children(root, "CodeSnippet").ToList();
        if (!Is(root, "CodeSnippet") && !Is(root, "CodeSnippets") || elements.Count == 0)
            return Fail(CodeSnippetFileError.NoSnippet);

        var snippets = new List<CodeSnippet>();
        foreach (var element in elements)
        {
            var header = Child(element, "Header");
            var title = Value(Child(header, "Title"));
            if (string.IsNullOrWhiteSpace(title))
                return Fail(CodeSnippetFileError.MissingTitle);

            var body = Child(element, "Snippet");
            var code = Child(body, "Code");
            if (code is null)
                return Fail(CodeSnippetFileError.MissingCode, title);
            var language = (string?)code.Attribute("Language") ?? string.Empty;
            if (!string.Equals(language.Trim(), Language, StringComparison.OrdinalIgnoreCase))
                return Fail(CodeSnippetFileError.UnsupportedLanguage, language);

            var types = CodeSnippetTypes.None;
            foreach (var type in Children(Child(header, "SnippetTypes"), "SnippetType"))
            {
                types |= Value(type).Trim() switch
                {
                    "Expansion" => CodeSnippetTypes.Expansion,
                    "SurroundsWith" => CodeSnippetTypes.SurroundsWith,
                    _ => CodeSnippetTypes.None
                };
            }
            // The schema treats a header without SnippetTypes as an expansion snippet.
            if (Child(header, "SnippetTypes") is null)
                types = CodeSnippetTypes.Expansion;
            if (types == CodeSnippetTypes.None)
                return Fail(CodeSnippetFileError.MissingSnippetType, title);

            var literals = new List<CodeSnippetLiteral>();
            foreach (var declaration in Child(body, "Declarations")?.Elements() ?? [])
            {
                if (!Is(declaration, "Literal") && !Is(declaration, "Object"))
                    continue;
                var id = Value(Child(declaration, "ID")).Trim();
                if (id.Length == 0)
                    return Fail(CodeSnippetFileError.MissingLiteralId, title);
                var editable = !string.Equals((string?)declaration.Attribute("Editable"), "false", StringComparison.OrdinalIgnoreCase);
                literals.Add(new CodeSnippetLiteral(id, Value(Child(declaration, "ToolTip")),
                    Value(Child(declaration, "Default")), editable));
            }

            var delimiter = (string?)code.Attribute("Delimiter");
            snippets.Add(new CodeSnippet(
                title.Trim(),
                Value(Child(header, "Shortcut")).Trim(),
                Value(Child(header, "Description")).Trim(),
                Value(Child(header, "Author")).Trim(),
                types,
                literals,
                code.Value,
                string.IsNullOrEmpty(delimiter) ? CodeSnippet.DefaultDelimiter : delimiter));
        }

        return new CodeSnippetFileResult(fileName, snippets);

        CodeSnippetFileResult Fail(CodeSnippetFileError error, string? detail = null) =>
            new(fileName, [], error, detail);
    }

    // Files may use the schema namespace or none; match on local names.
    private static bool Is(XElement element, string name) => element.Name.LocalName == name;

    private static XElement? Child(XElement? parent, string name) =>
        parent?.Elements().FirstOrDefault(element => Is(element, name));

    private static IEnumerable<XElement> Children(XElement? parent, string name) =>
        parent?.Elements().Where(element => Is(element, name)) ?? [];

    private static string Value(XElement? element) => element?.Value ?? string.Empty;
}
