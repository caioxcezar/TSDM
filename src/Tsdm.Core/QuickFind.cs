namespace Tsdm.Core;

/// <summary>Where Quick Find and Quick Replace look (P2-006 §5 Look in). <c>All Open Documents</c>
/// and the in-files scopes belong to later issues.</summary>
public enum QuickFindScope
{
    CurrentDocument,
    Selection
}

/// <summary>Match options for Quick Find (P2-006 §4 toggles). Regular expressions and wildcards
/// arrive with P-19.</summary>
public readonly record struct QuickFindOptions(bool MatchCase = false, bool WholeWord = false);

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
}

/// <summary>Pure text search used by the Quick Find / Quick Replace panel (P2-006 §7). Offsets are
/// 0-based character positions; an optional scope limits matches to a range of the text.</summary>
public static class QuickFindEngine
{
    /// <summary>Returns every non-overlapping match of <paramref name="query"/> inside
    /// <paramref name="scope"/> (the whole text when null), in document order.</summary>
    public static IReadOnlyList<SearchTextRange> FindAll(
        string text, string query, QuickFindOptions options, SearchTextRange? scope = null)
    {
        text ??= string.Empty;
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
        string text, string query, QuickFindOptions options, int start, int length, SearchTextRange? scope = null)
    {
        text ??= string.Empty;
        if (string.IsNullOrEmpty(query) || length != query.Length || start < 0 || start + length > text.Length)
            return false;
        var (scopeStart, scopeEnd) = Clamp(text, scope);
        if (start < scopeStart || start + length > scopeEnd)
            return false;
        var comparison = options.MatchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        return text.AsSpan(start, length).Equals(query.AsSpan(), comparison)
            && (!options.WholeWord || IsWholeWord(text, start, length));
    }

    /// <summary>Builds the edits Replace All applies, in document order, all against the original text.</summary>
    public static IReadOnlyList<QuickReplaceEdit> PlanReplaceAll(
        string text, string query, string replacement, QuickFindOptions options, SearchTextRange? scope = null) =>
        [.. FindAll(text, query, options, scope).Select(match => new QuickReplaceEdit(match.Start, match.Length, replacement ?? string.Empty))];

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
