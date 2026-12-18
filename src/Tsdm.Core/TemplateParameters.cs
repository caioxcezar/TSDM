using System.Text;
using System.Text.RegularExpressions;

namespace Tsdm.Core;

/// <summary>One distinct <c>&lt;name, type, default&gt;</c> template parameter (P2-003 §5, §7.4).</summary>
public sealed record TemplateParameter(string Name, string Type, string DefaultValue);

/// <summary>One <c>&lt;name, type, default&gt;</c> token in a text, with its trimmed parts.</summary>
public sealed record TemplateParameterToken(int Offset, int Length, string Name, string Type, string DefaultValue);

/// <summary>Finds and substitutes <c>&lt;parameter_name, data_type, default_value&gt;</c> tokens
/// (P2-003 §7.4). A token sits on one line; the name and type contain no comma, and the default may
/// (for example <c>&lt;Event_Type, , DROP_TABLE, ALTER_TABLE&gt;</c>). Tokens are found anywhere in
/// the text, including inside string literals and comments, because templates put paths and names
/// there.</summary>
public static partial class TemplateParameters
{
    /// <summary>Returns every token in <paramref name="text"/> in document order.</summary>
    public static IReadOnlyList<TemplateParameterToken> FindTokens(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        List<TemplateParameterToken> tokens = [];
        foreach (Match match in TokenPattern().Matches(text))
        {
            var name = match.Groups[1].Value.Trim();
            if (name.Length == 0)
                continue;
            tokens.Add(new TemplateParameterToken(match.Index, match.Length, name,
                match.Groups[2].Value.Trim(), match.Groups[3].Value.Trim()));
        }
        return tokens;
    }

    /// <summary>Returns one parameter per distinct name, in order of first appearance. Tokens that
    /// share a name are one parameter; the first occurrence supplies its type and default (P2-003 §5).
    /// Names compare ordinally.</summary>
    public static IReadOnlyList<TemplateParameter> Find(string text)
    {
        HashSet<string> seen = new(StringComparer.Ordinal);
        List<TemplateParameter> parameters = [];
        foreach (var token in FindTokens(text))
        {
            if (seen.Add(token.Name))
                parameters.Add(new TemplateParameter(token.Name, token.Type, token.DefaultValue));
        }
        return parameters;
    }

    /// <summary>Returns the edits that replace every token whose name is in <paramref name="values"/>
    /// with its value, in document order. Tokens with other names are left alone.</summary>
    public static IReadOnlyList<TextEdit> GetReplacements(string text,
        IReadOnlyDictionary<string, string> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        List<TextEdit> replacements = [];
        foreach (var token in FindTokens(text))
        {
            if (values.TryGetValue(token.Name, out var value))
                replacements.Add(new TextEdit(token.Offset, token.Length, value ?? string.Empty));
        }
        return replacements;
    }

    /// <summary>Returns <paramref name="text"/> with every token whose name is in
    /// <paramref name="values"/> replaced by its value.</summary>
    public static string Replace(string text, IReadOnlyDictionary<string, string> values) =>
        Apply(text, GetReplacements(text, values));

    /// <summary>Returns <paramref name="text"/> with every token replaced by its own default value.</summary>
    public static string ResolveDefaults(string text) =>
        Apply(text, FindTokens(text)
            .Select(token => new TextEdit(token.Offset, token.Length, token.DefaultValue))
            .ToArray());

    private static string Apply(string text, IReadOnlyList<TextEdit> replacements)
    {
        if (replacements.Count == 0)
            return text;
        var result = new StringBuilder(text.Length);
        var position = 0;
        foreach (var replacement in replacements)
        {
            result.Append(text, position, replacement.Offset - position).Append(replacement.Replacement);
            position = replacement.Offset + replacement.Length;
        }
        return result.Append(text, position, text.Length - position).ToString();
    }

    [GeneratedRegex(@"<([^<>,\r\n]+),([^<>,\r\n]*),([^<>\r\n]*)>", RegexOptions.CultureInvariant)]
    private static partial Regex TokenPattern();
}
