using System.Text;
using System.Text.RegularExpressions;

namespace Tsdm.Core;

/// <summary>Where Quick Find and Quick Replace look (P2-006 §5 Look in). <c>All Open Documents</c>
/// and the in-files scopes belong to later issues.</summary>
public enum QuickFindScope
{
    CurrentDocument,
    Selection
}

/// <summary>How Find what is interpreted (P2-006 §5 <c>Use</c>).</summary>
public enum QuickFindMode
{
    /// <summary>Find what is literal text.</summary>
    Plain,

    /// <summary>Find what is a .NET regular expression (P2-006 §7.7); Replace with expands
    /// <c>$1</c>-style group references.</summary>
    RegularExpressions,

    /// <summary>Find what uses the wildcards <c>*</c>, <c>?</c>, <c>#</c>, <c>[set]</c> and <c>[!set]</c>.</summary>
    Wildcards
}

/// <summary>Match options for Quick Find (P2-006 §4 toggles and §5 <c>Use</c>).</summary>
public readonly record struct QuickFindOptions(
    bool MatchCase = false, bool WholeWord = false, QuickFindMode Mode = QuickFindMode.Plain);

/// <summary>One replacement edit: replace <see cref="Length"/> characters at <see cref="Start"/>
/// with <see cref="Replacement"/>, expressed against the text before any edit is applied.</summary>
public readonly record struct QuickReplaceEdit(int Start, int Length, string Replacement);

/// <summary>The outcome of a Find Next or Find Previous request.</summary>
public readonly record struct QuickFindResult(bool Found, int Start, int Length, bool Wrapped)
{
    public static readonly QuickFindResult NotFound = new(false, 0, 0, false);

    public int End => Start + Length;
}

/// <summary>Defaults of the Environment ▸ Search ▸ Find and Replace options (reference capture
/// options.md). TSDM has no page for them yet, so they stay fixed here.</summary>
public static class QuickFindDefaults
{
    /// <summary>`Automatically populate Find What with text from editor`: checked.</summary>
    public const bool PopulateFindWhatFromEditor = true;

    /// <summary>Quick Find `Automatically limit search to selection`: checked.</summary>
    public const bool LimitSearchToSelection = true;

    /// <summary>Find what and Replace with keep this many entries (P2-006 §5).</summary>
    public const int HistoryLength = 20;

    /// <summary>A regular expression that runs longer than this stops the search as if nothing
    /// more matched, so a runaway pattern cannot freeze the editor (P2-006 §7.7 †).</summary>
    public static readonly TimeSpan RegexMatchTimeout = TimeSpan.FromSeconds(1);

    /// <summary>What the wildcard <c>*</c> becomes: the shortest run of characters on one line (P2-006 §5 †).</summary>
    public const string WildcardAnyRun = @"[^\r\n]*?";

    /// <summary>What the wildcard <c>?</c> becomes: one character other than a line break (P2-006 §5 †).</summary>
    public const string WildcardAnyChar = @"[^\r\n]";

    /// <summary>What the wildcard <c>#</c> becomes: one decimal digit (P2-006 §5).</summary>
    public const string WildcardDigit = "[0-9]";
}

/// <summary>Pure text search used by the Quick Find / Quick Replace panel (P2-006 §7). Offsets are
/// 0-based character positions; an optional scope limits matches to a range of the text.</summary>
public static class QuickFindEngine
{
    /// <summary>Returns every non-overlapping match of <paramref name="query"/> inside
    /// <paramref name="scope"/> (the whole text when null), in document order. Pattern modes skip
    /// empty matches (P2-006 §7.7 †) and return nothing for an invalid pattern
    /// (see <see cref="PatternError"/>).</summary>
    public static IReadOnlyList<SearchTextRange> FindAll(
        string text, string query, QuickFindOptions options, SearchTextRange? scope = null)
    {
        text ??= string.Empty;
        if (options.Mode != QuickFindMode.Plain)
            return [.. PatternMatches(text, query, options, scope).Select(match => new SearchTextRange(match.Index, match.Length))];

        var matches = new List<SearchTextRange>();
        if (string.IsNullOrEmpty(query))
            return matches;

        var (start, end) = Clamp(text, scope);
        var comparison = options.MatchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        var position = start;
        while (position <= end - query.Length)
        {
            var index = text.IndexOf(query, position, end - position, comparison);
            if (index < 0)
                break;
            if (!options.WholeWord || IsWholeWord(text, index, query.Length))
            {
                matches.Add(new SearchTextRange(index, query.Length));
                position = index + query.Length;
            }
            else
                position = index + 1;
        }
        return matches;
    }

    /// <summary>Finds the first match that starts at or after <paramref name="from"/> (forward) or
    /// the last match that starts before it (backward), wrapping once around the scope.</summary>
    public static QuickFindResult FindNext(
        string text, string query, QuickFindOptions options, int from, bool forward = true,
        SearchTextRange? scope = null)
    {
        var matches = FindAll(text, query, options, scope);
        if (matches.Count == 0)
            return QuickFindResult.NotFound;

        if (forward)
        {
            foreach (var match in matches)
            {
                if (match.Start >= from)
                    return new QuickFindResult(true, match.Start, match.Length, Wrapped: false);
            }
            return new QuickFindResult(true, matches[0].Start, matches[0].Length, Wrapped: true);
        }

        for (var i = matches.Count - 1; i >= 0; i--)
        {
            if (matches[i].Start < from)
                return new QuickFindResult(true, matches[i].Start, matches[i].Length, Wrapped: false);
        }
        var last = matches[^1];
        return new QuickFindResult(true, last.Start, last.Length, Wrapped: true);
    }

    /// <summary>True when the range <paramref name="start"/>..+<paramref name="length"/> is exactly
    /// one match of <paramref name="query"/> inside the scope (used by Replace Next to decide
    /// whether the current selection is a match to replace).</summary>
    public static bool IsMatchAt(
        string text, string query, QuickFindOptions options, int start, int length, SearchTextRange? scope = null) =>
        ReplacementAt(text, query, string.Empty, options, start, length, scope) != null;

    /// <summary>The text Replace Next puts in place of the match at <paramref name="start"/>..+<paramref name="length"/>:
    /// <paramref name="replacement"/> with its group references (<c>$1</c>, <c>${name}</c>, <c>$&amp;</c>, <c>$$</c>)
    /// expanded in regular-expression mode, literal otherwise (P2-006 §5). Null when the range is not a match.</summary>
    public static string? ReplacementAt(
        string text, string query, string replacement, QuickFindOptions options, int start, int length,
        SearchTextRange? scope = null)
    {
        text ??= string.Empty;
        replacement ??= string.Empty;
        if (string.IsNullOrEmpty(query) || length <= 0 || start < 0 || start + length > text.Length)
            return null;
        var (scopeStart, scopeEnd) = Clamp(text, scope);
        if (start < scopeStart || start + length > scopeEnd)
            return null;

        if (options.Mode != QuickFindMode.Plain)
        {
            // The match must be the one the search itself would find there, so search the whole scope.
            foreach (var match in PatternMatches(text, query, options, scope))
            {
                if (match.Index > start)
                    break;
                if (match.Index == start && match.Length == length)
                    return Expand(match, replacement, options);
            }
            return null;
        }

        if (length != query.Length)
            return null;
        var comparison = options.MatchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        return text.AsSpan(start, length).Equals(query.AsSpan(), comparison)
            && (!options.WholeWord || IsWholeWord(text, start, length))
            ? replacement
            : null;
    }

    /// <summary>Builds the edits Replace All applies, in document order, all against the original text.
    /// In regular-expression mode each edit carries its own expansion of the group references.</summary>
    public static IReadOnlyList<QuickReplaceEdit> PlanReplaceAll(
        string text, string query, string replacement, QuickFindOptions options, SearchTextRange? scope = null)
    {
        replacement ??= string.Empty;
        if (options.Mode == QuickFindMode.Plain)
            return [.. FindAll(text, query, options, scope).Select(match => new QuickReplaceEdit(match.Start, match.Length, replacement))];
        return [.. PatternMatches(text ?? string.Empty, query, options, scope)
            .Select(match => new QuickReplaceEdit(match.Index, match.Length, Expand(match, replacement, options)))];
    }

    /// <summary>Why <paramref name="query"/> cannot be searched in <paramref name="options"/>' mode, or null
    /// when it can: a malformed regular expression or an inverted wildcard range such as <c>[z-a]</c>.</summary>
    public static string? PatternError(string query, QuickFindOptions options)
    {
        if (options.Mode == QuickFindMode.Plain || string.IsNullOrEmpty(query))
            return null;
        try
        {
            _ = GetRegex(query, options);
            return null;
        }
        catch (ArgumentException ex)
        {
            return ex.Message;
        }
    }

    /// <summary>Turns editor text into a Find what entry that matches it literally in <paramref name="mode"/>:
    /// regular-expression and wildcard characters are escaped (P2-006 §7.1 †).</summary>
    public static string EscapeForMode(string text, QuickFindMode mode)
    {
        text ??= string.Empty;
        switch (mode)
        {
            case QuickFindMode.RegularExpressions:
                return Regex.Escape(text);
            case QuickFindMode.Wildcards:
                var builder = new StringBuilder(text.Length);
                foreach (var ch in text)
                {
                    if (ch is '*' or '?' or '#' or '[')
                        builder.Append('[').Append(ch).Append(']');
                    else
                        builder.Append(ch);
                }
                return builder.ToString();
            default:
                return text;
        }
    }

    /// <summary>The .NET regular expression a wildcard pattern stands for (P2-006 §5): <c>*</c> any run of
    /// characters on one line, <c>?</c> one character, <c>#</c> one digit, <c>[set]</c> / <c>[!set]</c> one
    /// character in / not in the set; everything else, including an unclosed <c>[</c>, is literal.</summary>
    public static string WildcardToRegex(string pattern)
    {
        pattern ??= string.Empty;
        var builder = new StringBuilder(pattern.Length * 2);
        for (var i = 0; i < pattern.Length; i++)
        {
            var ch = pattern[i];
            switch (ch)
            {
                case '*':
                    builder.Append(QuickFindDefaults.WildcardAnyRun);
                    break;
                case '?':
                    builder.Append(QuickFindDefaults.WildcardAnyChar);
                    break;
                case '#':
                    builder.Append(QuickFindDefaults.WildcardDigit);
                    break;
                case '[' when TryReadWildcardSet(pattern, i, out var set, out var close):
                    builder.Append(set);
                    i = close;
                    break;
                default:
                    builder.Append(Regex.Escape(ch.ToString()));
                    break;
            }
        }
        return builder.ToString();
    }

    /// <summary>Applies <paramref name="edits"/> (as produced by <see cref="PlanReplaceAll"/>) to <paramref name="text"/>.</summary>
    public static string Apply(string text, IReadOnlyList<QuickReplaceEdit> edits)
    {
        text ??= string.Empty;
        var builder = new System.Text.StringBuilder(text.Length);
        var position = 0;
        foreach (var edit in edits)
        {
            builder.Append(text, position, edit.Start - position).Append(edit.Replacement);
            position = edit.Start + edit.Length;
        }
        return builder.Append(text, position, text.Length - position).ToString();
    }

    /// <summary>The text Ctrl+F puts in Find what (P2-006 §5): the selection when it stays on one line,
    /// otherwise the word at the caret; null when neither applies.</summary>
    public static string? SuggestFindText(string text, int selectionStart, int selectionLength, int caretOffset)
    {
        text ??= string.Empty;
        if (selectionLength > 0 && selectionStart >= 0 && selectionStart + selectionLength <= text.Length)
        {
            var selected = text.Substring(selectionStart, selectionLength);
            return selected.AsSpan().IndexOfAny('\r', '\n') < 0 ? selected : null;
        }

        var offset = Math.Clamp(caretOffset, 0, text.Length);
        if (offset == text.Length || !IsWordChar(text[offset]))
        {
            if (offset > 0 && IsWordChar(text[offset - 1]))
                offset--;
            else
                return null;
        }
        var start = offset;
        while (start > 0 && IsWordChar(text[start - 1]))
            start--;
        var end = offset + 1;
        while (end < text.Length && IsWordChar(text[end]))
            end++;
        return text[start..end];
    }

    /// <summary>True when a selection spans more than one line, which makes Quick Find limit its
    /// scope to the selection (<see cref="QuickFindDefaults.LimitSearchToSelection"/>).</summary>
    public static bool IsMultiLineSelection(string text, int selectionStart, int selectionLength)
    {
        text ??= string.Empty;
        if (selectionLength <= 0 || selectionStart < 0 || selectionStart + selectionLength > text.Length)
            return false;
        return text.AsSpan(selectionStart, selectionLength).IndexOfAny('\r', '\n') >= 0;
    }

    /// <summary>Adds <paramref name="entry"/> to the front of a most-recently-used history list,
    /// removing duplicates and keeping at most <see cref="QuickFindDefaults.HistoryLength"/> items.</summary>
    public static void Remember(IList<string> history, string? entry)
    {
        ArgumentNullException.ThrowIfNull(history);
        if (string.IsNullOrEmpty(entry))
            return;
        for (var i = history.Count - 1; i >= 0; i--)
        {
            if (string.Equals(history[i], entry, StringComparison.Ordinal))
                history.RemoveAt(i);
        }
        history.Insert(0, entry);
        while (history.Count > QuickFindDefaults.HistoryLength)
            history.RemoveAt(history.Count - 1);
    }

    /// <summary>Word characters for Match whole word: letters, digits and underscore.</summary>
    public static bool IsWordChar(char ch) => char.IsLetterOrDigit(ch) || ch == '_';

    // A word character on one side of a pattern match edge is only allowed when the match's own
    // edge character is not a word character, the same rule IsWholeWord applies to plain text.
    private const string WordClass = @"[\p{L}\p{Nd}_]";
    private const string WholeWordStart = "(?:(?<!" + WordClass + ")|(?!" + WordClass + "))";
    private const string WholeWordEnd = "(?:(?!" + WordClass + ")|(?<!" + WordClass + "))";

    private static CachedRegex? s_lastRegex;

    private static IEnumerable<Match> PatternMatches(string text, string query, QuickFindOptions options, SearchTextRange? scope)
    {
        if (string.IsNullOrEmpty(query))
            yield break;
        Regex regex;
        try
        {
            regex = GetRegex(query, options);
        }
        catch (ArgumentException)
        {
            yield break;
        }

        var (start, end) = Clamp(text, scope);
        Match match;
        try
        {
            // The scope is searched as if it were the whole text: ^ and lookbehinds stop at its edges.
            match = regex.Match(text, start, end - start);
        }
        catch (RegexMatchTimeoutException)
        {
            yield break;
        }
        while (match.Success)
        {
            if (match.Length > 0)
                yield return match;
            try
            {
                match = match.NextMatch();
            }
            catch (RegexMatchTimeoutException)
            {
                yield break;
            }
        }
    }

    private static string Expand(Match match, string replacement, QuickFindOptions options) =>
        options.Mode == QuickFindMode.RegularExpressions ? match.Result(replacement) : replacement;

    private static Regex GetRegex(string query, QuickFindOptions options)
    {
        // The highlight renderer asks on every redraw, so reuse the last compiled expression.
        if (s_lastRegex is { } cached && cached.Options == options && string.Equals(cached.Query, query, StringComparison.Ordinal))
            return cached.Regex;

        string pattern;
        if (options.Mode == QuickFindMode.RegularExpressions)
        {
            // Parse the expression on its own first so an error describes the user's text, not the wrapper.
            _ = new Regex(query, RegexOptions.None, QuickFindDefaults.RegexMatchTimeout);
            pattern = "(?:" + query + ")";
        }
        else
            pattern = WildcardToRegex(query);
        if (options.WholeWord)
            pattern = WholeWordStart + pattern + WholeWordEnd;
        var regexOptions = RegexOptions.Multiline | RegexOptions.CultureInvariant;
        if (!options.MatchCase)
            regexOptions |= RegexOptions.IgnoreCase;

        var regex = new Regex(pattern, regexOptions, QuickFindDefaults.RegexMatchTimeout);
        s_lastRegex = new CachedRegex(query, options, regex);
        return regex;
    }

    private sealed record CachedRegex(string Query, QuickFindOptions Options, Regex Regex);

    private static bool TryReadWildcardSet(string pattern, int open, out string set, out int close)
    {
        set = string.Empty;
        var first = open + 1;
        var negate = first < pattern.Length && pattern[first] == '!';
        if (negate)
            first++;
        close = pattern.IndexOf(']', first);
        if (close <= first)
            return false;

        var builder = new StringBuilder("[");
        if (negate)
            builder.Append('^').Append(@"\r\n");
        foreach (var ch in pattern.AsSpan(first, close - first))
        {
            if (ch is '\\' or '[' or ']' or '^')
                builder.Append('\\');
            builder.Append(ch);
        }
        set = builder.Append(']').ToString();
        return true;
    }

    private static bool IsWholeWord(string text, int start, int length)
    {
        var end = start + length;
        return (start == 0 || !IsWordChar(text[start - 1]) || !IsWordChar(text[start]))
            && (end == text.Length || !IsWordChar(text[end]) || !IsWordChar(text[end - 1]));
    }

    private static (int Start, int End) Clamp(string text, SearchTextRange? scope)
    {
        if (scope is not { } range)
            return (0, text.Length);
        var start = Math.Clamp(range.Start, 0, text.Length);
        var end = Math.Clamp(range.End, start, text.Length);
        return (start, end);
    }
}
