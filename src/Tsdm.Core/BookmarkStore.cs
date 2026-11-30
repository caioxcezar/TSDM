namespace Tsdm.Core;

/// <summary>A folder grouping bookmarks in the Bookmarks tool window (QE-002 §7 Bookmarks 4).</summary>
public sealed class BookmarkFolder
{
    public BookmarkFolder(Guid id, string name, Guid? parentFolderId = null)
    {
        Id = id;
        Name = name;
        ParentFolderId = parentFolderId;
    }

    public Guid Id { get; }

    public string Name { get; set; }

    public Guid? ParentFolderId { get; set; }
}

/// <summary>A session-scoped bookmark pinned to a 1-based line in a document (QE-002 §7 Bookmarks).</summary>
public sealed class BookmarkEntry
{
    public BookmarkEntry(
        Guid id,
        string name,
        string documentKey,
        string fileName,
        string? filePath,
        int lineNumber,
        bool isEnabled = true,
        Guid? folderId = null)
    {
        Id = id;
        Name = name;
        DocumentKey = documentKey;
        FileName = fileName;
        FilePath = filePath;
        LineNumber = Math.Max(1, lineNumber);
        IsEnabled = isEnabled;
        FolderId = folderId;
    }

    public Guid Id { get; }

    public string Name { get; set; }

    public string DocumentKey { get; set; }

    public string FileName { get; set; }

    public string? FilePath { get; set; }

    public int LineNumber { get; set; }

    public bool IsEnabled { get; set; }

    public Guid? FolderId { get; set; }
}

/// <summary>Session-scoped bookmark manager supporting folders, enable/disable state, edit line tracking,
/// and wrap-around navigation across open documents, the active document, or a folder (QE-002 §7 Bookmarks).</summary>
public sealed class BookmarkStore
{
    private readonly List<BookmarkFolder> _folders = [];
    private readonly List<BookmarkEntry> _bookmarks = [];
    private int _nextBookmarkNumber = 1;
    private int _nextFolderNumber = 1;

    /// <summary>Raised whenever bookmarks or folders are added, removed, moved, renamed, or toggled.</summary>
    public event EventHandler? Changed;

    public IReadOnlyList<BookmarkFolder> Folders => _folders;

    public IReadOnlyList<BookmarkEntry> Bookmarks => _bookmarks;

    public bool HasBookmarks => _bookmarks.Count > 0;

    public bool HasEnabledBookmarks => _bookmarks.Any(b => b.IsEnabled);

    public bool HasDisabledBookmarks => _bookmarks.Any(b => !b.IsEnabled);

    public bool HasDocumentBookmarks(string? documentKey) =>
        !string.IsNullOrEmpty(documentKey) &&
        _bookmarks.Any(b => string.Equals(b.DocumentKey, documentKey, StringComparison.Ordinal));

    public bool HasEnabledDocumentBookmarks(string? documentKey) =>
        !string.IsNullOrEmpty(documentKey) &&
        _bookmarks.Any(b => b.IsEnabled && string.Equals(b.DocumentKey, documentKey, StringComparison.Ordinal));

    public bool HasEnabledBookmarksInFolder(Guid folderId)
    {
        var ids = CollectFolderSubtreeIds(folderId);
        return _bookmarks.Any(b => b.IsEnabled && b.FolderId is { } id && ids.Contains(id));
    }

    public IReadOnlyList<BookmarkEntry> GetDocumentBookmarks(string documentKey) =>
        _bookmarks
            .Where(b => string.Equals(b.DocumentKey, documentKey, StringComparison.Ordinal))
            .OrderBy(b => b.LineNumber)
            .ToArray();

    public BookmarkEntry? FindBookmarkAt(string? documentKey, int lineNumber)
    {
        if (string.IsNullOrEmpty(documentKey) || lineNumber < 1)
            return null;
        return _bookmarks.FirstOrDefault(b =>
            string.Equals(b.DocumentKey, documentKey, StringComparison.Ordinal) &&
            b.LineNumber == lineNumber);
    }

    public BookmarkEntry? GetBookmark(Guid id) => _bookmarks.FirstOrDefault(b => b.Id == id);

    public BookmarkFolder? GetFolder(Guid id) => _folders.FirstOrDefault(f => f.Id == id);

    public IReadOnlyList<BookmarkFolder> GetChildFolders(Guid? parentFolderId) =>
        _folders.Where(f => f.ParentFolderId == parentFolderId).ToArray();

    public IReadOnlyList<BookmarkEntry> GetFolderBookmarks(Guid? folderId) =>
        _bookmarks.Where(b => b.FolderId == folderId).ToArray();

    /// <summary>Toggles a bookmark on <paramref name="lineNumber"/> in <paramref name="documentKey"/>.
    /// Returns true if a bookmark was added, or false if an existing bookmark was removed.</summary>
    public bool Toggle(
        string documentKey,
        string fileName,
        string? filePath,
        int lineNumber,
        Func<int, string>? nameFactory = null,
        Guid? folderId = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(documentKey);
        ArgumentException.ThrowIfNullOrEmpty(fileName);
        var clampedLine = Math.Max(1, lineNumber);

        var removed = _bookmarks.RemoveAll(b =>
            string.Equals(b.DocumentKey, documentKey, StringComparison.Ordinal) &&
            b.LineNumber == clampedLine);
        if (removed > 0)
        {
            OnChanged();
            return false;
        }

        var targetFolder = folderId is { } id && _folders.Any(f => f.Id == id) ? folderId : null;
        var number = _nextBookmarkNumber++;
        var name = nameFactory?.Invoke(number) ?? $"Bookmark{number}";
        _bookmarks.Add(new BookmarkEntry(Guid.NewGuid(), name, documentKey, fileName, filePath, clampedLine, isEnabled: true, targetFolder));
        OnChanged();
        return true;
    }

    public BookmarkFolder CreateFolder(
        string? name = null,
        Guid? parentFolderId = null,
        Func<int, string>? nameFactory = null)
    {
        var targetParent = parentFolderId is { } id && _folders.Any(f => f.Id == id) ? parentFolderId : null;
        string resolvedName;
        if (string.IsNullOrWhiteSpace(name))
        {
            var number = _nextFolderNumber++;
            resolvedName = nameFactory?.Invoke(number) ?? $"Folder{number}";
        }
        else
        {
            resolvedName = name.Trim();
        }
        var folder = new BookmarkFolder(Guid.NewGuid(), resolvedName, targetParent);
        _folders.Add(folder);
        OnChanged();
        return folder;
    }

    public bool RenameBookmark(Guid bookmarkId, string newName)
    {
        var trimmed = newName?.Trim();
        if (string.IsNullOrEmpty(trimmed))
            return false;
        var bookmark = GetBookmark(bookmarkId);
        if (bookmark == null || string.Equals(bookmark.Name, trimmed, StringComparison.Ordinal))
            return false;
        bookmark.Name = trimmed;
        OnChanged();
        return true;
    }

    public bool RenameFolder(Guid folderId, string newName)
    {
        var trimmed = newName?.Trim();
        if (string.IsNullOrEmpty(trimmed))
            return false;
        var folder = GetFolder(folderId);
        if (folder == null || string.Equals(folder.Name, trimmed, StringComparison.Ordinal))
            return false;
        folder.Name = trimmed;
        OnChanged();
        return true;
    }

    public bool DeleteBookmark(Guid bookmarkId)
    {
        var removed = _bookmarks.RemoveAll(b => b.Id == bookmarkId);
        if (removed == 0)
            return false;
        OnChanged();
        return true;
    }

    public bool DeleteFolder(Guid folderId)
    {
        if (GetFolder(folderId) == null)
            return false;
        var subtree = CollectFolderSubtreeIds(folderId);
        _bookmarks.RemoveAll(b => b.FolderId is { } id && subtree.Contains(id));
        _folders.RemoveAll(f => subtree.Contains(f.Id));
        OnChanged();
        return true;
    }

    public bool MoveBookmarkToFolder(Guid bookmarkId, Guid? targetFolderId)
    {
        var bookmark = GetBookmark(bookmarkId);
        if (bookmark == null)
            return false;
        if (targetFolderId is { } id && GetFolder(id) == null)
            return false;
        if (bookmark.FolderId == targetFolderId)
            return false;
        bookmark.FolderId = targetFolderId;
        OnChanged();
        return true;
    }

    public bool MoveFolderToFolder(Guid folderId, Guid? targetParentFolderId)
    {
        var folder = GetFolder(folderId);
        if (folder == null)
            return false;
        if (targetParentFolderId is { } id)
        {
            if (GetFolder(id) == null)
                return false;
            var subtree = CollectFolderSubtreeIds(folderId);
            if (subtree.Contains(id))
                return false;
        }
        if (folder.ParentFolderId == targetParentFolderId)
            return false;
        folder.ParentFolderId = targetParentFolderId;
        OnChanged();
        return true;
    }

    public bool SetEnabled(Guid bookmarkId, bool enabled)
    {
        var bookmark = GetBookmark(bookmarkId);
        if (bookmark == null || bookmark.IsEnabled == enabled)
            return false;
        bookmark.IsEnabled = enabled;
        OnChanged();
        return true;
    }

    public bool ToggleEnabled(Guid bookmarkId)
    {
        var bookmark = GetBookmark(bookmarkId);
        if (bookmark == null)
            return false;
        bookmark.IsEnabled = !bookmark.IsEnabled;
        OnChanged();
        return true;
    }

    public bool ToggleEnabledAt(string? documentKey, int lineNumber)
    {
        var bookmark = FindBookmarkAt(documentKey, lineNumber);
        if (bookmark == null)
            return false;
        bookmark.IsEnabled = !bookmark.IsEnabled;
        OnChanged();
        return true;
    }

    public bool SetAllEnabled(bool enabled)
    {
        var changed = false;
        foreach (var bookmark in _bookmarks)
        {
            if (bookmark.IsEnabled != enabled)
            {
                bookmark.IsEnabled = enabled;
                changed = true;
            }
        }
        if (changed)
            OnChanged();
        return changed;
    }

    /// <summary>Disables all bookmarks if any is currently enabled; otherwise enables all bookmarks.</summary>
    public bool ToggleAllEnabled() =>
        _bookmarks.Count > 0 && SetAllEnabled(!HasEnabledBookmarks);

    /// <summary>Removes all bookmarks belonging to <paramref name="documentKey"/>.</summary>
    public bool ClearDocument(string documentKey)
    {
        if (string.IsNullOrEmpty(documentKey))
            return false;
        var removed = _bookmarks.RemoveAll(b => string.Equals(b.DocumentKey, documentKey, StringComparison.Ordinal));
        if (removed == 0)
            return false;
        OnChanged();
        return true;
    }

    /// <summary>Removes all bookmarks across all documents.</summary>
    public bool ClearAll()
    {
        if (_bookmarks.Count == 0)
            return false;
        _bookmarks.Clear();
        OnChanged();
        return true;
    }

    /// <summary>Updates bookmarks when an unsaved or renamed document changes its canonical key or file path.</summary>
    public void UpdateDocumentIdentity(string oldDocumentKey, string newDocumentKey, string newFileName, string? newFilePath)
    {
        if (string.IsNullOrEmpty(oldDocumentKey) || string.IsNullOrEmpty(newDocumentKey))
            return;
        var changed = false;
        foreach (var bookmark in _bookmarks)
        {
            if (!string.Equals(bookmark.DocumentKey, oldDocumentKey, StringComparison.Ordinal))
                continue;
            bookmark.DocumentKey = newDocumentKey;
            bookmark.FileName = newFileName;
            bookmark.FilePath = newFilePath;
            changed = true;
        }
        if (changed)
            OnChanged();
    }

    /// <summary>Adjusts bookmark line numbers in <paramref name="documentKey"/> after a text edit that
    /// starts on 1-based <paramref name="startLine"/> and replaces <paramref name="linesRemoved"/>
    /// line breaks with <paramref name="linesInserted"/> line breaks.</summary>
    public void ApplyLineChange(string documentKey, int startLine, int linesRemoved, int linesInserted)
    {
        if (string.IsNullOrEmpty(documentKey) || (linesRemoved == 0 && linesInserted == 0))
            return;

        var delta = linesInserted - linesRemoved;
        var changed = false;
        var seenLines = new HashSet<int>();
        for (var i = _bookmarks.Count - 1; i >= 0; i--)
        {
            var bookmark = _bookmarks[i];
            if (!string.Equals(bookmark.DocumentKey, documentKey, StringComparison.Ordinal))
                continue;

            if (linesRemoved > 0 && bookmark.LineNumber > startLine && bookmark.LineNumber <= startLine + linesRemoved)
            {
                _bookmarks.RemoveAt(i);
                changed = true;
                continue;
            }

            if (bookmark.LineNumber > startLine + linesRemoved)
            {
                var nextLine = Math.Max(1, bookmark.LineNumber + delta);
                if (nextLine != bookmark.LineNumber)
                {
                    bookmark.LineNumber = nextLine;
                    changed = true;
                }
            }
        }

        // Collapse any duplicates that landed on the same line after deletions.
        for (var i = 0; i < _bookmarks.Count; i++)
        {
            var bookmark = _bookmarks[i];
            if (!string.Equals(bookmark.DocumentKey, documentKey, StringComparison.Ordinal))
                continue;
            if (!seenLines.Add(bookmark.LineNumber))
            {
                _bookmarks.RemoveAt(i--);
                changed = true;
            }
        }

        if (changed)
            OnChanged();
    }

    /// <summary>Finds the next enabled bookmark, wrapping at the end (QE-002 §7 Bookmarks 2 &amp; 4).</summary>
    public BookmarkEntry? FindNext(
        string? currentDocumentKey,
        int currentLine,
        IReadOnlyList<string>? openDocumentOrder = null,
        Guid? folderId = null,
        bool documentOnly = false,
        Guid? currentBookmarkId = null,
        Func<BookmarkEntry, bool>? canNavigate = null) =>
        FindAdjacent(forward: true, currentDocumentKey, currentLine, openDocumentOrder, folderId, documentOnly, currentBookmarkId, canNavigate);

    /// <summary>Finds the previous enabled bookmark, wrapping at the start (QE-002 §7 Bookmarks 2 &amp; 4).</summary>
    public BookmarkEntry? FindPrevious(
        string? currentDocumentKey,
        int currentLine,
        IReadOnlyList<string>? openDocumentOrder = null,
        Guid? folderId = null,
        bool documentOnly = false,
        Guid? currentBookmarkId = null,
        Func<BookmarkEntry, bool>? canNavigate = null) =>
        FindAdjacent(forward: false, currentDocumentKey, currentLine, openDocumentOrder, folderId, documentOnly, currentBookmarkId, canNavigate);

    private BookmarkEntry? FindAdjacent(
        bool forward,
        string? currentDocumentKey,
        int currentLine,
        IReadOnlyList<string>? openDocumentOrder,
        Guid? folderId,
        bool documentOnly,
        Guid? currentBookmarkId,
        Func<BookmarkEntry, bool>? canNavigate)
    {
        HashSet<Guid>? folderSubtree = folderId is { } fid ? CollectFolderSubtreeIds(fid) : null;

        var docRanks = BuildDocumentRanks(openDocumentOrder, currentDocumentKey);
        var candidates = _bookmarks
            .Select((bookmark, index) => (Bookmark: bookmark, Index: index))
            .Where(item => item.Bookmark.IsEnabled)
            .Where(item => canNavigate == null || canNavigate(item.Bookmark))
            .Where(item => !documentOnly || string.Equals(item.Bookmark.DocumentKey, currentDocumentKey, StringComparison.Ordinal))
            .Where(item => folderSubtree == null || (item.Bookmark.FolderId is { } id && folderSubtree.Contains(id)))
            .OrderBy(item => docRanks.GetValueOrDefault(item.Bookmark.DocumentKey, int.MaxValue))
            .ThenBy(item => item.Bookmark.DocumentKey, StringComparer.Ordinal)
            .ThenBy(item => item.Bookmark.LineNumber)
            .ThenBy(item => item.Index)
            .Select(item => item.Bookmark)
            .ToList();

        if (candidates.Count == 0)
            return null;

        if (currentBookmarkId is { } currentId)
        {
            var idx = candidates.FindIndex(b => b.Id == currentId);
            if (idx >= 0)
                return candidates[(idx + (forward ? 1 : -1) + candidates.Count) % candidates.Count];
        }

        if (string.IsNullOrEmpty(currentDocumentKey))
            return forward ? candidates[0] : candidates[^1];

        var currentRank = docRanks.GetValueOrDefault(currentDocumentKey, int.MaxValue);
        if (forward)
        {
            foreach (var candidate in candidates)
            {
                if (ComparePosition(candidate, currentDocumentKey, currentRank, currentLine, docRanks) > 0)
                    return candidate;
            }
            return candidates[0];
        }

        for (var i = candidates.Count - 1; i >= 0; i--)
        {
            if (ComparePosition(candidates[i], currentDocumentKey, currentRank, currentLine, docRanks) < 0)
                return candidates[i];
        }
        return candidates[^1];
    }

    private static Dictionary<string, int> BuildDocumentRanks(
        IReadOnlyList<string>? openDocumentOrder,
        string? currentDocumentKey)
    {
        var ranks = new Dictionary<string, int>(StringComparer.Ordinal);
        if (openDocumentOrder != null)
        {
            for (var i = 0; i < openDocumentOrder.Count; i++)
            {
                if (!string.IsNullOrEmpty(openDocumentOrder[i]))
                    ranks.TryAdd(openDocumentOrder[i], i);
            }
        }
        if (!string.IsNullOrEmpty(currentDocumentKey))
            ranks.TryAdd(currentDocumentKey, ranks.Count);
        return ranks;
    }

    private static int ComparePosition(
        BookmarkEntry candidate,
        string currentDocumentKey,
        int currentRank,
        int currentLine,
        Dictionary<string, int> docRanks)
    {
        var candidateRank = docRanks.GetValueOrDefault(candidate.DocumentKey, int.MaxValue);
        var rankCompare = candidateRank.CompareTo(currentRank);
        if (rankCompare != 0)
            return rankCompare;
        var keyCompare = string.CompareOrdinal(candidate.DocumentKey, currentDocumentKey);
        if (keyCompare != 0)
            return keyCompare;
        return candidate.LineNumber.CompareTo(currentLine);
    }

    private HashSet<Guid> CollectFolderSubtreeIds(Guid rootFolderId)
    {
        var result = new HashSet<Guid> { rootFolderId };
        var added = true;
        while (added)
        {
            added = false;
            foreach (var folder in _folders)
            {
                if (folder.ParentFolderId is { } parent && result.Contains(parent) && result.Add(folder.Id))
                    added = true;
            }
        }
        return result;
    }

    private void OnChanged() => Changed?.Invoke(this, EventArgs.Empty);
}
