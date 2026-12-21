namespace Tsdm.Core;

/// <summary>Search direction for incremental search (QE-002 §7, SH-007 §7.8).</summary>
public enum IncrementalSearchDirection
{
    Forward,
    Reverse
}

/// <summary>A contiguous 0-based character span in a document, used to represent hidden/collapsed text ranges.</summary>
public readonly record struct SearchTextRange(int Start, int Length)
{
    public int End => Start + Length;
}

/// <summary>Shared search state across editors in a window so incremental search reuses the last
/// Match Case setting and can recall the previous search term on repeated Ctrl+I (QE-002 §7, SH-007 §7.8).</summary>
public sealed class SearchSessionState
{
    /// <summary>Match Case setting from the most recent search (default case-insensitive).</summary>
    public bool MatchCase { get; set; }

    /// <summary>Most recent non-empty search text recalled when pressing Ctrl+I or Ctrl+Shift+I
    /// immediately after starting incremental search.</summary>
    public string LastSearchText { get; set; } = string.Empty;

    /// <summary>Match whole word setting of the Quick Find panel (P2-006 §4).</summary>
    public bool WholeWord { get; set; }

    /// <summary>Use regular expressions setting of the Quick Find panel (P2-006 §4, §5).</summary>
    public bool UseRegularExpressions { get; set; }

    /// <summary>Find what history, most recent first (P2-006 §5, 20 entries).</summary>
    public List<string> FindHistory { get; } = [];

    /// <summary>Replace with history, most recent first (P2-006 §5, 20 entries).</summary>
    public List<string> ReplaceHistory { get; } = [];

    /// <summary>Custom folder paths used in Find in Files Look in, most recent first (P2-006 §5).</summary>
    public List<string> LookInHistory { get; } = [];

    /// <summary>Look at these file types history for Find in Files, most recent first (P2-006 §4).</summary>
    public List<string> FileTypesHistory { get; } = [];

    /// <summary>Last Find in Files match mode (Plain, RegularExpressions, or Wildcards).</summary>
    public QuickFindMode FindInFilesMode { get; set; } = QuickFindMode.Plain;

    /// <summary>Last Include sub-folders setting for Find in Files.</summary>
    public bool IncludeSubfolders { get; set; } = FindInFilesDefaults.DefaultIncludeSubfolders;

    /// <summary>Last Display file names only setting for Find in Files.</summary>
    public bool DisplayFileNamesOnly { get; set; } = FindInFilesDefaults.DefaultDisplayFileNamesOnly;

    /// <summary>Last Keep modified files open after Replace All setting (P2-006 §7.6).</summary>
    public bool KeepModifiedFilesOpen { get; set; } = FindInFilesDefaults.DefaultKeepModifiedFilesOpen;

    /// <summary>Last Find Results target window (1 or 2).</summary>
    public FindResultsTarget ResultsTarget { get; set; } = FindResultsTarget.FindResults1;
}

/// <summary>Immutable view of the current incremental search state.</summary>
public readonly record struct IncrementalSearchSnapshot(
    bool IsActive,
    string Query,
    IncrementalSearchDirection Direction,
    bool Found,
    int MatchStart,
    int MatchLength,
    int CaretOffset);

/// <summary>Pure state machine for editor incremental search (QE-002 §7 Navigation, SH-005 §7, SH-007 §7.8).
/// Searches downward (or upward in reverse mode) as characters are typed, skips hidden text ranges,
/// uses the Match Case option of the last search, advances on repeated Ctrl+I / Ctrl+Shift+I,
/// and shortens on Backspace.</summary>
public sealed class IncrementalSearchSession
{
    private readonly record struct Step(
        string Query,
        IncrementalSearchDirection Direction,
        bool Found,
        int MatchStart,
        int MatchLength,
        int CaretOffset);

    private readonly SearchSessionState _sharedState;
    private readonly Stack<Step> _steps = new();
    private int _originOffset;
    private bool _matchCase;

    public IncrementalSearchSession(SearchSessionState? sharedState = null) =>
        _sharedState = sharedState ?? new SearchSessionState();

    public SearchSessionState SharedState => _sharedState;

    public bool IsActive { get; private set; }

    public int OriginOffset => _originOffset;

    public bool MatchCase => _matchCase;

    public IncrementalSearchSnapshot Current =>
        IsActive && _steps.Count > 0
            ? ToSnapshot(_steps.Peek(), active: true)
            : new IncrementalSearchSnapshot(false, string.Empty, IncrementalSearchDirection.Forward, true, 0, 0, 0);

    /// <summary>Starts a new incremental search session at <paramref name="originOffset"/>.</summary>
    public IncrementalSearchSnapshot Start(int originOffset, IncrementalSearchDirection direction = IncrementalSearchDirection.Forward)
    {
        _originOffset = Math.Max(0, originOffset);
        _matchCase = _sharedState.MatchCase;
        _steps.Clear();
        _steps.Push(new Step(string.Empty, direction, Found: true, _originOffset, 0, _originOffset));
        IsActive = true;
        return Current;
    }

    /// <summary>Appends typed characters to the query and highlights the next visible match.</summary>
    public IncrementalSearchSnapshot AppendText(
        string text,
        string documentText,
        IReadOnlyList<SearchTextRange>? hiddenRanges = null)
    {
        if (!IsActive || string.IsNullOrEmpty(text))
            return Current;

        documentText ??= string.Empty;
        var previous = _steps.Peek();
        var nextQuery = previous.Query + text;
        _sharedState.LastSearchText = nextQuery;

        var searchOrigin = previous.Query.Length == 0
            ? _originOffset
            : previous.Found
                ? previous.MatchStart
                : _originOffset;

        var matchIndex = FindMatchForAppend(
            documentText,
            nextQuery,
            searchOrigin,
            previous.Query.Length > 0 && previous.Found,
            previous.Direction,
            _matchCase,
            hiddenRanges);

        var nextStep = matchIndex >= 0
            ? new Step(nextQuery, previous.Direction, Found: true, matchIndex, nextQuery.Length, matchIndex + nextQuery.Length)
            : new Step(nextQuery, previous.Direction, Found: false, previous.MatchStart, previous.MatchLength, previous.CaretOffset);

        _steps.Push(nextStep);
        return Current;
    }

    /// <summary>Finds the next match in <paramref name="direction"/> (Ctrl+I or Ctrl+Shift+I while active).
    /// When the query is still empty, recalls <see cref="SearchSessionState.LastSearchText"/> if non-empty.</summary>
    public IncrementalSearchSnapshot FindNext(
        IncrementalSearchDirection direction,
        string documentText,
        IReadOnlyList<SearchTextRange>? hiddenRanges = null)
    {
        if (!IsActive)
            return Current;

        documentText ??= string.Empty;
        var previous = _steps.Peek();
        var query = previous.Query;
        var recalled = false;
        if (query.Length == 0)
        {
            if (string.IsNullOrEmpty(_sharedState.LastSearchText))
            {
                if (previous.Direction != direction)
                {
                    _steps.Pop();
                    _steps.Push(previous with { Direction = direction });
                }
                return Current;
            }
            query = _sharedState.LastSearchText;
            recalled = true;
        }

        int searchStart;
        if (direction == IncrementalSearchDirection.Forward)
        {
            searchStart = recalled
                ? _originOffset
                : previous.Found
                    ? previous.MatchStart + 1
                    : _originOffset;
        }
        else
        {
            searchStart = recalled
                ? _originOffset - 1
                : previous.Found
                    ? previous.MatchStart - 1
                    : _originOffset - 1;
        }

        var matchIndex = FindVisibleMatch(documentText, query, searchStart, direction, _matchCase, hiddenRanges);
        var nextStep = matchIndex >= 0
            ? new Step(query, direction, Found: true, matchIndex, query.Length, matchIndex + query.Length)
            : new Step(query, direction, Found: false, previous.MatchStart, previous.MatchLength, previous.CaretOffset);

        _steps.Push(nextStep);
        return Current;
    }

    /// <summary>Shortens the search string by one character and restores the prior match (QE-002 §7).</summary>
    public IncrementalSearchSnapshot Backspace(
        string documentText,
        IReadOnlyList<SearchTextRange>? hiddenRanges = null)
    {
        if (!IsActive || _steps.Count <= 1)
            return Current;

        var current = _steps.Peek();
        if (current.Query.Length == 0)
            return Current;

        var targetLength = current.Query.Length - 1;
        var shortenedQuery = current.Query[..targetLength];
        var direction = current.Direction;

        // Pop any FindNext / longer steps until we reach a prior step matching the shortened query.
        while (_steps.Count > 1 && _steps.Peek().Query.Length > targetLength)
            _steps.Pop();

        if (_steps.Peek().Query.Length == targetLength &&
            string.Equals(_steps.Peek().Query, shortenedQuery, StringComparison.Ordinal))
        {
            if (shortenedQuery.Length > 0)
                _sharedState.LastSearchText = shortenedQuery;
            return Current;
        }

        // Happens when Backspace shortens a recalled LastSearchText that had no intermediate typed steps.
        if (targetLength == 0)
        {
            while (_steps.Count > 1)
                _steps.Pop();
            return Current;
        }

        documentText ??= string.Empty;
        var searchStart = direction == IncrementalSearchDirection.Forward ? _originOffset : _originOffset - 1;
        var matchIndex = FindVisibleMatch(documentText, shortenedQuery, searchStart, direction, _matchCase, hiddenRanges);
        var step = matchIndex >= 0
            ? new Step(shortenedQuery, direction, Found: true, matchIndex, shortenedQuery.Length, matchIndex + shortenedQuery.Length)
            : new Step(shortenedQuery, direction, Found: false, _originOffset, 0, _originOffset);
        _steps.Push(step);
        _sharedState.LastSearchText = shortenedQuery;
        return Current;
    }

    /// <summary>Ends the incremental search session (Esc, Enter, navigation, focus loss, or save).</summary>
    public IncrementalSearchSnapshot End()
    {
        if (IsActive && _steps.Count > 0 && _steps.Peek().Query.Length > 0)
            _sharedState.LastSearchText = _steps.Peek().Query;

        var final = IsActive && _steps.Count > 0
            ? ToSnapshot(_steps.Peek(), active: false)
            : new IncrementalSearchSnapshot(false, string.Empty, IncrementalSearchDirection.Forward, true, 0, 0, 0);
        IsActive = false;
        _steps.Clear();
        return final;
    }

    /// <summary>Finds the first non-hidden occurrence of <paramref name="query"/> in <paramref name="documentText"/>,
    /// wrapping around the document if necessary. Returns <c>-1</c> when no visible match exists.</summary>
    public static int FindVisibleMatch(
        string documentText,
        string query,
        int searchStart,
        IncrementalSearchDirection direction,
        bool matchCase,
        IReadOnlyList<SearchTextRange>? hiddenRanges = null)
    {
        if (string.IsNullOrEmpty(documentText) || string.IsNullOrEmpty(query) || query.Length > documentText.Length)
            return -1;

        var comparison = matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        return direction == IncrementalSearchDirection.Forward
            ? FindForward(documentText, query, searchStart, comparison, hiddenRanges)
            : FindReverse(documentText, query, searchStart, comparison, hiddenRanges);
    }

    private static int FindMatchForAppend(
        string documentText,
        string query,
        int searchOrigin,
        bool hasCurrentMatch,
        IncrementalSearchDirection direction,
        bool matchCase,
        IReadOnlyList<SearchTextRange>? hiddenRanges)
    {
        if (string.IsNullOrEmpty(documentText) || string.IsNullOrEmpty(query) || query.Length > documentText.Length)
            return -1;

        var comparison = matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

        // If the newly extended query still matches right at the current match start (and stays visible), keep it anchored.
        if (hasCurrentMatch &&
            searchOrigin >= 0 &&
            searchOrigin + query.Length <= documentText.Length &&
            documentText.AsSpan(searchOrigin, query.Length).Equals(query.AsSpan(), comparison) &&
            !OverlapsHidden(searchOrigin, query.Length, hiddenRanges))
        {
            return searchOrigin;
        }

        if (direction == IncrementalSearchDirection.Forward)
            return FindForward(documentText, query, searchOrigin, comparison, hiddenRanges);

        var maxStart = hasCurrentMatch ? searchOrigin - 1 : searchOrigin - 1;
        return FindReverse(documentText, query, maxStart, comparison, hiddenRanges);
    }

    private static int FindForward(
        string text,
        string query,
        int searchStart,
        StringComparison comparison,
        IReadOnlyList<SearchTextRange>? hiddenRanges)
    {
        var maxStart = text.Length - query.Length;
        var clampedStart = Math.Clamp(searchStart, 0, text.Length);

        var pos = clampedStart;
        while (pos <= maxStart)
        {
            var idx = text.IndexOf(query, pos, comparison);
            if (idx < 0)
                break;
            if (!OverlapsHidden(idx, query.Length, hiddenRanges))
                return idx;
            pos = idx + 1;
        }

        pos = 0;
        var wrapLimit = Math.Min(clampedStart, maxStart + 1);
        while (pos < wrapLimit)
        {
            var idx = text.IndexOf(query, pos, comparison);
            if (idx < 0 || idx >= clampedStart)
                break;
            if (!OverlapsHidden(idx, query.Length, hiddenRanges))
                return idx;
            pos = idx + 1;
        }

        return -1;
    }

    private static int FindReverse(
        string text,
        string query,
        int maxAllowedStart,
        StringComparison comparison,
        IReadOnlyList<SearchTextRange>? hiddenRanges)
    {
        var lastPossibleStart = text.Length - query.Length;
        var startLimit = Math.Min(maxAllowedStart, lastPossibleStart);

        // Phase 1: search backward at or before startLimit.
        var cursorStart = startLimit;
        while (cursorStart >= 0)
        {
            var endIndex = cursorStart + query.Length - 1;
            var idx = text.LastIndexOf(query, endIndex, comparison);
            if (idx < 0)
                break;
            if (!OverlapsHidden(idx, query.Length, hiddenRanges))
                return idx;
            cursorStart = idx - 1;
        }

        // Phase 2: wrap around from the end of the document down to startLimit + 1.
        var wrapMinStart = Math.Max(0, startLimit + 1);
        cursorStart = lastPossibleStart;
        while (cursorStart >= wrapMinStart)
        {
            var endIndex = cursorStart + query.Length - 1;
            var idx = text.LastIndexOf(query, endIndex, comparison);
            if (idx < wrapMinStart)
                break;
            if (!OverlapsHidden(idx, query.Length, hiddenRanges))
                return idx;
            cursorStart = idx - 1;
        }

        return -1;
    }

    private static bool OverlapsHidden(int start, int length, IReadOnlyList<SearchTextRange>? hiddenRanges)
    {
        if (hiddenRanges is not { Count: > 0 })
            return false;

        var end = start + length;
        for (var i = 0; i < hiddenRanges.Count; i++)
        {
            var range = hiddenRanges[i];
            if (range.Length > 0 && start < range.End && range.Start < end)
                return true;
        }
        return false;
    }

    private static IncrementalSearchSnapshot ToSnapshot(Step step, bool active) =>
        new(active, step.Query, step.Direction, step.Found, step.MatchStart, step.MatchLength, step.CaretOffset);
}
