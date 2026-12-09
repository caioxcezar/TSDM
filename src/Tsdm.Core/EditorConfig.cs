using System.Text;
using System.Text.RegularExpressions;

namespace Tsdm.Core;

/// <summary>A parsed <c>.editorconfig</c> file: the preamble's <c>root</c> flag and its sections in order.</summary>
public sealed record EditorConfigDocument(bool IsRoot, IReadOnlyList<EditorConfigSection> Sections);

/// <summary>One <c>[glob]</c> section and its properties. Property names are lowercase.</summary>
public sealed record EditorConfigSection(string Glob, IReadOnlyList<KeyValuePair<string, string>> Properties);

/// <summary>Reads the <c>.editorconfig</c> properties that apply to a file (P2-018 §7.5), following
/// the EditorConfig rules: files are read from the file's folder up to the first one marked
/// <c>root = true</c>; nearer files and later sections win.</summary>
public static class EditorConfig
{
    public const string FileName = ".editorconfig";

    /// <summary>The properties for <paramref name="filePath"/>, keyed case-insensitively. Unreadable
    /// files are skipped.</summary>
    public static IReadOnlyDictionary<string, string> GetProperties(string filePath)
    {
        ArgumentException.ThrowIfNullOrEmpty(filePath);
        var fullPath = Path.GetFullPath(filePath);
        var configs = new List<(string Directory, EditorConfigDocument Document)>();
        for (var directory = Path.GetDirectoryName(fullPath); directory != null; directory = Path.GetDirectoryName(directory))
        {
            var candidate = Path.Combine(directory, FileName);
            EditorConfigDocument document;
            try
            {
                if (!File.Exists(candidate))
                    continue;
                document = Parse(File.ReadAllText(candidate));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            configs.Add((directory, document));
            if (document.IsRoot)
                break;
        }

        var properties = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var i = configs.Count - 1; i >= 0; i--)
        {
            var (directory, document) = configs[i];
            var relative = Path.GetRelativePath(directory, fullPath).Replace(Path.DirectorySeparatorChar, '/');
            foreach (var section in document.Sections)
            {
                if (!GlobMatches(section.Glob, relative))
                    continue;
                foreach (var (key, value) in section.Properties)
                    properties[key] = value;
            }
        }

        return properties;
    }

    public static EditorConfigDocument Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var isRoot = false;
        var sections = new List<EditorConfigSection>();
        string? glob = null;
        var properties = new List<KeyValuePair<string, string>>();

        foreach (var rawLine in text.Split('\n'))
        {
            var line = rawLine.TrimStart('\uFEFF').Trim();
            if (line.Length == 0 || line[0] is '#' or ';')
                continue;

            if (line[0] == '[')
            {
                var close = line.LastIndexOf(']');
                if (close <= 0)
                    continue;
                if (glob != null)
                    sections.Add(new EditorConfigSection(glob, properties));
                glob = line[1..close];
                properties = [];
                continue;
            }

            var equals = line.IndexOf('=', StringComparison.Ordinal);
            if (equals <= 0)
                continue;
            var key = line[..equals].Trim().ToLowerInvariant();
            var value = line[(equals + 1)..].Trim();
            if (glob == null)
            {
                if (key == "root")
                    isRoot = string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
                continue;
            }

            properties.Add(new KeyValuePair<string, string>(key, value));
        }

        if (glob != null)
            sections.Add(new EditorConfigSection(glob, properties));
        return new EditorConfigDocument(isRoot, sections);
    }

    /// <summary>Matches a section glob against a path relative to the <c>.editorconfig</c> folder,
    /// with <c>/</c> separators. A glob without <c>/</c> matches the file name in any folder.</summary>
    public static bool GlobMatches(string glob, string relativePath)
    {
        ArgumentNullException.ThrowIfNull(glob);
        ArgumentNullException.ThrowIfNull(relativePath);
        if (glob.Length == 0)
            return false;
        if (glob[0] == '/')
            glob = glob[1..];
        else if (!glob.Contains('/', StringComparison.Ordinal))
            glob = "**/" + glob;

        try
        {
            return Regex.IsMatch(relativePath, GlobToRegex(glob), RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (RegexMatchTimeoutException)
        {
            return false;
        }
    }

    private static string GlobToRegex(string glob)
    {
        var regex = new StringBuilder("^");
        var braceGroups = new Stack<bool>();
        for (var i = 0; i < glob.Length; i++)
        {
            var ch = glob[i];
            switch (ch)
            {
                case '\\' when i + 1 < glob.Length:
                    regex.Append(Regex.Escape(glob[++i].ToString()));
                    break;
                case '*' when i + 1 < glob.Length && glob[i + 1] == '*':
                    i++;
                    if (i + 1 < glob.Length && glob[i + 1] == '/')
                    {
                        // "**/" also matches no folder at all.
                        i++;
                        regex.Append("(?:.*/)?");
                    }
                    else
                    {
                        regex.Append(".*");
                    }
                    break;
                case '*':
                    regex.Append("[^/]*");
                    break;
                case '?':
                    regex.Append("[^/]");
                    break;
                case '[':
                    if (!TryFindCharacterClassEnd(glob, i, out var close))
                    {
                        regex.Append("\\[");
                        break;
                    }
                    AppendCharacterClass(regex, glob.AsSpan(i + 1, close - i - 1));
                    i = close;
                    break;
                case '{':
                    var (end, hasComma) = FindClosingBrace(glob, i);
                    if (end > 0 && TryNumericRange(glob[(i + 1)..end], out var range))
                    {
                        regex.Append(range);
                        i = end;
                    }
                    else if (end > 0 && hasComma)
                    {
                        braceGroups.Push(true);
                        regex.Append("(?:");
                    }
                    else
                    {
                        if (end > 0)
                            braceGroups.Push(false);
                        regex.Append("\\{");
                    }
                    break;
                case '}' when braceGroups.Count > 0:
                    regex.Append(braceGroups.Pop() ? ")" : "\\}");
                    break;
                case ',' when braceGroups.Count > 0 && braceGroups.Peek():
                    regex.Append('|');
                    break;
                default:
                    regex.Append(Regex.Escape(ch.ToString()));
                    break;
            }
        }

        return regex.Append('$').ToString();
    }

    private static bool TryFindCharacterClassEnd(string glob, int openIndex, out int closeIndex)
    {
        for (var j = openIndex + 1; j < glob.Length; j++)
        {
            if (glob[j] == '\\' && j + 1 < glob.Length)
            {
                j++;
                continue;
            }
            if (glob[j] == ']')
            {
                var isEmpty = j == openIndex + 1 || (j == openIndex + 2 && glob[openIndex + 1] == '!');
                closeIndex = j;
                return !isEmpty;
            }
        }

        closeIndex = -1;
        return false;
    }

    private static void AppendCharacterClass(StringBuilder regex, ReadOnlySpan<char> content)
    {
        regex.Append('[');
        var start = 0;
        if (content.Length > 0 && content[0] == '!')
        {
            regex.Append('^');
            start = 1;
        }

        for (var j = start; j < content.Length; j++)
        {
            var ch = content[j];
            if (ch == '\\' && j + 1 < content.Length)
            {
                var escaped = content[++j];
                if (escaped is '\\' or ']' or '[' or '-' or '^')
                    regex.Append('\\');
                regex.Append(escaped);
            }
            else if (ch is '\\' or '[' or '^')
            {
                regex.Append('\\').Append(ch);
            }
            else
            {
                regex.Append(ch);
            }
        }

        regex.Append(']');
    }

    private static (int Close, bool HasComma) FindClosingBrace(string glob, int openIndex)
    {
        var depth = 1;
        var hasComma = false;
        for (var j = openIndex + 1; j < glob.Length; j++)
        {
            var ch = glob[j];
            if (ch == '\\' && j + 1 < glob.Length)
            {
                j++;
                continue;
            }
            if (ch == '[')
            {
                if (TryFindCharacterClassEnd(glob, j, out var closeBracket))
                    j = closeBracket;
                continue;
            }
            if (ch == '{')
            {
                depth++;
            }
            else if (ch == '}')
            {
                depth--;
                if (depth == 0)
                    return (j, hasComma);
            }
            else if (ch == ',' && depth == 1)
            {
                hasComma = true;
            }
        }

        return (-1, false);
    }

    /// <summary><c>{n1..n2}</c>: any whole number between the two bounds.</summary>
    private static bool TryNumericRange(string body, out string regex)
    {
        regex = string.Empty;
        var parts = body.Split("..");
        if (parts.Length != 2 || !int.TryParse(parts[0], out var low) || !int.TryParse(parts[1], out var high))
            return false;
        if (low > high)
            (low, high) = (high, low);
        if (high - low > 1000)
            return false;
        regex = "(?:" + string.Join('|', Enumerable.Range(low, high - low + 1)) + ")";
        return true;
    }
}
