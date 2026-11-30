namespace Tsdm.Core;

/// <summary>A single caret position recorded in the shell's navigation history (QE-002 §7, SH-003 §5).</summary>
public sealed record NavigationLocation(
    string DocumentKey,
    string FileName,
    string? FilePath,
    int Line,
    int Column,
    string LinePreview = "");

/// <summary>An item displayed in the Navigate Backward drop-down list (SH-003 §5 control 1).</summary>
public readonly record struct NavigationDropDownEntry(int StepsBack, NavigationLocation Location);

/// <summary>Maintains the session history of editor caret locations that moved more than
/// <see cref="DefaultLineThreshold"/> lines or to another document (QE-002 §7 Navigation,
/// SH-002 View menu, SH-003 Standard toolbar, SH-007 §7.1/§7.4).</summary>
public sealed class NavigationHistory
{
    /// <summary>Caret moves in the same document must exceed this line distance to push a new entry (QE-002 §7).</summary>
    public const int DefaultLineThreshold = 10;

    /// <summary>Maximum number of recorded locations kept in memory.</summary>
    public const int DefaultMaxEntries = 64;

    /// <summary>Maximum number of recent backward locations shown in the toolbar drop-down.</summary>
    public const int MaxDropDownEntries = 20;

    /// <summary>Maximum characters kept in a line preview snippet.</summary>
    public const int MaxPreviewLength = 60;

    private readonly List<NavigationLocation> _entries = [];
    private readonly int _lineThreshold;
    private readonly int _maxEntries;
    private int _currentIndex = -1;
    private NavigationLocation? _lastObserved;

    public NavigationHistory(int lineThreshold = DefaultLineThreshold, int maxEntries = DefaultMaxEntries)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(lineThreshold);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxEntries, 2);
        _lineThreshold = lineThreshold;
        _maxEntries = maxEntries;
    }

    public event EventHandler? Changed;

    public int LineThreshold => _lineThreshold;

    public int Count => _entries.Count;

    public int CurrentIndex => _currentIndex;

    public NavigationLocation? Current => _currentIndex >= 0 && _currentIndex < _entries.Count
        ? _entries[_currentIndex]
        : null;

    /// <summary>Immediate previous location (used by Navigate Backward and Select to Last Navigation, Ctrl+=).</summary>
    public NavigationLocation? Previous => _currentIndex > 0 ? _entries[_currentIndex - 1] : null;

    public bool CanNavigateBackward => _currentIndex > 0;

    public bool CanNavigateForward => _currentIndex >= 0 && _currentIndex < _entries.Count - 1;

    /// <summary>Checks whether a reachable backward entry exists under <paramref name="canNavigate"/>.</summary>
    public bool HasReachableBackward(Func<NavigationLocation, bool>? canNavigate = null)
    {
        if (canNavigate == null)
            return CanNavigateBackward;
        for (var i = _currentIndex - 1; i >= 0; i--)
        {
            if (canNavigate(_entries[i]))
                return true;
        }
        return false;
    }

    /// <summary>Checks whether a reachable forward entry exists under <paramref name="canNavigate"/>.</summary>
    public bool HasReachableForward(Func<NavigationLocation, bool>? canNavigate = null)
    {
        if (canNavigate == null)
            return CanNavigateForward;
        for (var i = _currentIndex + 1; i < _entries.Count; i++)
        {
            if (canNavigate(_entries[i]))
                return true;
        }
        return false;
    }

    /// <summary>Records an observed caret position. Pushes a new history entry when this is the first location,
    /// when moving to a different document, or when moving more than <see cref="LineThreshold"/> lines from
    /// the current anchor entry.</summary>
    public bool Record(NavigationLocation location)
    {
        ArgumentNullException.ThrowIfNull(location);
        if (string.IsNullOrWhiteSpace(location.DocumentKey))
            return false;

        var normalized = Normalize(location);
        if (_currentIndex < 0)
        {
            _entries.Add(normalized);
            _currentIndex = 0;
            _lastObserved = normalized;
            Changed?.Invoke(this, EventArgs.Empty);
            return true;
        }

        var current = _entries[_currentIndex];
        var sameDocument = string.Equals(current.DocumentKey, normalized.DocumentKey, StringComparison.Ordinal);
        if (sameDocument)
        {
            _lastObserved = normalized;
            if (Math.Abs(normalized.Line - current.Line) <= _lineThreshold)
                return false;
        }
        else
        {
            // Preserve the user's exact last position in the departing document before pushing the new document.
            if (_lastObserved != null &&
                string.Equals(_lastObserved.DocumentKey, current.DocumentKey, StringComparison.Ordinal))
            {
                _entries[_currentIndex] = _lastObserved;
            }
            _lastObserved = normalized;
        }

        PushEntry(normalized);
        return true;
    }

    /// <summary>Moves backward by <paramref name="steps"/> reachable entries and returns the destination,
    /// or <c>null</c> when none is reachable.</summary>
    public NavigationLocation? NavigateBackward(
        int steps = 1,
        NavigationLocation? currentLiveLocation = null,
        Func<NavigationLocation, bool>? canNavigate = null)
    {
        if (steps < 1 || _currentIndex <= 0)
            return null;

        UpdateCurrentLivePosition(currentLiveLocation);

        var remaining = steps;
        var targetIndex = -1;
        for (var i = _currentIndex - 1; i >= 0; i--)
        {
            if (canNavigate != null && !canNavigate(_entries[i]))
                continue;
            remaining--;
            targetIndex = i;
            if (remaining == 0)
                break;
        }

        if (targetIndex < 0)
            return null;

        _currentIndex = targetIndex;
        var destination = _entries[_currentIndex];
        _lastObserved = destination;
        Changed?.Invoke(this, EventArgs.Empty);
        return destination;
    }

    /// <summary>Moves forward by <paramref name="steps"/> reachable entries and returns the destination,
    /// or <c>null</c> when none is reachable.</summary>
    public NavigationLocation? NavigateForward(
        int steps = 1,
        NavigationLocation? currentLiveLocation = null,
        Func<NavigationLocation, bool>? canNavigate = null)
    {
        if (steps < 1 || _currentIndex < 0 || _currentIndex >= _entries.Count - 1)
            return null;

        UpdateCurrentLivePosition(currentLiveLocation);

        var remaining = steps;
        var targetIndex = -1;
        for (var i = _currentIndex + 1; i < _entries.Count; i++)
        {
            if (canNavigate != null && !canNavigate(_entries[i]))
                continue;
            remaining--;
            targetIndex = i;
            if (remaining == 0)
                break;
        }

        if (targetIndex < 0)
            return null;

        _currentIndex = targetIndex;
        var destination = _entries[_currentIndex];
        _lastObserved = destination;
        Changed?.Invoke(this, EventArgs.Empty);
        return destination;
    }

    /// <summary>Returns the recent backward locations (newest first) for the Standard toolbar drop-down.</summary>
    public IReadOnlyList<NavigationDropDownEntry> GetBackwardEntries(
        int maxCount = MaxDropDownEntries,
        Func<NavigationLocation, bool>? canNavigate = null)
    {
        if (_currentIndex <= 0 || maxCount <= 0)
            return [];

        var result = new List<NavigationDropDownEntry>(Math.Min(maxCount, _currentIndex));
        var steps = 0;
        for (var i = _currentIndex - 1; i >= 0 && result.Count < maxCount; i--)
        {
            var entry = _entries[i];
            if (canNavigate != null && !canNavigate(entry))
                continue;
            steps++;
            result.Add(new NavigationDropDownEntry(steps, entry));
        }
        return result;
    }

    /// <summary>Updates stored entries when an unsaved document is saved or saved under a new path.</summary>
    public void UpdateDocumentIdentity(string oldDocumentKey, string newDocumentKey, string newFileName, string? newFilePath)
    {
        if (string.IsNullOrWhiteSpace(oldDocumentKey) || string.IsNullOrWhiteSpace(newDocumentKey))
            return;

        var changed = false;
        for (var i = 0; i < _entries.Count; i++)
        {
            var entry = _entries[i];
            if (!string.Equals(entry.DocumentKey, oldDocumentKey, StringComparison.Ordinal))
                continue;
            _entries[i] = entry with
            {
                DocumentKey = newDocumentKey,
                FileName = newFileName,
                FilePath = newFilePath
            };
            changed = true;
        }

        if (_lastObserved != null && string.Equals(_lastObserved.DocumentKey, oldDocumentKey, StringComparison.Ordinal))
        {
            _lastObserved = _lastObserved with
            {
                DocumentKey = newDocumentKey,
                FileName = newFileName,
                FilePath = newFilePath
            };
        }

        if (changed)
            Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Removes all entries for a closed unsaved document and keeps the current index valid.</summary>
    public void RemoveDocument(string documentKey)
    {
        if (string.IsNullOrWhiteSpace(documentKey) || _entries.Count == 0)
            return;

        var changed = false;
        for (var i = _entries.Count - 1; i >= 0; i--)
        {
            if (!string.Equals(_entries[i].DocumentKey, documentKey, StringComparison.Ordinal))
                continue;

            _entries.RemoveAt(i);
            if (i <= _currentIndex)
                _currentIndex--;
            changed = true;
        }

        if (!changed)
            return;

        // Collapse adjacent duplicates exposed by removal.
        for (var i = _entries.Count - 1; i > 0; i--)
        {
            if (IsSameSpot(_entries[i], _entries[i - 1]))
            {
                _entries.RemoveAt(i);
                if (i <= _currentIndex)
                    _currentIndex--;
            }
        }

        if (_entries.Count == 0)
        {
            _currentIndex = -1;
            _lastObserved = null;
        }
        else
        {
            _currentIndex = Math.Clamp(_currentIndex, 0, _entries.Count - 1);
            if (_lastObserved != null && string.Equals(_lastObserved.DocumentKey, documentKey, StringComparison.Ordinal))
                _lastObserved = _entries[_currentIndex];
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Creates a compact single-line preview snippet from a document line for menu display.</summary>
    public static string FormatLinePreview(string? lineText)
    {
        if (string.IsNullOrWhiteSpace(lineText))
            return string.Empty;

        var trimmed = lineText.Trim();
        return trimmed.Length <= MaxPreviewLength
            ? trimmed
            : trimmed[..(MaxPreviewLength - 1)].TrimEnd() + "…";
    }

    private void PushEntry(NavigationLocation entry)
    {
        if (_currentIndex < _entries.Count - 1)
            _entries.RemoveRange(_currentIndex + 1, _entries.Count - _currentIndex - 1);

        _entries.Add(entry);
        _currentIndex = _entries.Count - 1;

        if (_entries.Count > _maxEntries)
        {
            var excess = _entries.Count - _maxEntries;
            _entries.RemoveRange(0, excess);
            _currentIndex = Math.Max(0, _currentIndex - excess);
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void UpdateCurrentLivePosition(NavigationLocation? liveLocation)
    {
        if (liveLocation == null || _currentIndex < 0 || _currentIndex >= _entries.Count)
            return;

        var current = _entries[_currentIndex];
        if (!string.Equals(current.DocumentKey, liveLocation.DocumentKey, StringComparison.Ordinal))
            return;

        var normalized = Normalize(liveLocation);
        if (Math.Abs(normalized.Line - current.Line) <= _lineThreshold)
            _entries[_currentIndex] = normalized;
    }

    private static NavigationLocation Normalize(NavigationLocation location) =>
        location with
        {
            Line = Math.Max(1, location.Line),
            Column = Math.Max(1, location.Column),
            LinePreview = FormatLinePreview(location.LinePreview)
        };

    private static bool IsSameSpot(NavigationLocation a, NavigationLocation b) =>
        string.Equals(a.DocumentKey, b.DocumentKey, StringComparison.Ordinal) &&
        a.Line == b.Line &&
        a.Column == b.Column;
}
