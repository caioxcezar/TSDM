using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class BookmarkStoreTests
{
    [Fact]
    public void QE002_11_ToggleAddsAndRemovesBookmarkOnLine()
    {
        var store = new BookmarkStore();
        var changes = 0;
        store.Changed += (_, _) => changes++;

        Assert.True(store.Toggle("doc1", "SQLQuery1.sql", null, 3));
        Assert.Single(store.Bookmarks);
        Assert.Equal("Bookmark1", store.Bookmarks[0].Name);
        Assert.Equal(3, store.Bookmarks[0].LineNumber);
        Assert.True(store.Bookmarks[0].IsEnabled);
        Assert.Equal(1, changes);

        Assert.False(store.Toggle("doc1", "SQLQuery1.sql", null, 3));
        Assert.Empty(store.Bookmarks);
        Assert.Equal(2, changes);
    }

    [Fact]
    public void QE002_11_FoldersGroupBookmarksAndDisabledOnesAreSkippedByNextPrevious()
    {
        var store = new BookmarkStore();
        store.Toggle("doc1", "SQLQuery1.sql", null, 2);
        store.Toggle("doc1", "SQLQuery1.sql", null, 5);
        store.Toggle("doc1", "SQLQuery1.sql", null, 8);
        store.Toggle("doc1", "SQLQuery1.sql", null, 12);

        var b1 = store.Bookmarks[0];
        var b2 = store.Bookmarks[1];
        var b3 = store.Bookmarks[2];
        var b4 = store.Bookmarks[3];

        var folder = store.CreateFolder("Queries");
        Assert.True(store.MoveBookmarkToFolder(b1.Id, folder.Id));
        Assert.True(store.MoveBookmarkToFolder(b2.Id, folder.Id));
        Assert.True(store.MoveBookmarkToFolder(b3.Id, folder.Id));

        // Disable b2 (line 5)
        Assert.True(store.SetEnabled(b2.Id, false));

        // Global next/previous from line 2 skips disabled line 5 -> goes to 8 -> 12 -> wraps to 2
        Assert.Equal(b3.Id, store.FindNext("doc1", 2, ["doc1"])?.Id);
        Assert.Equal(b4.Id, store.FindNext("doc1", 8, ["doc1"])?.Id);
        Assert.Equal(b1.Id, store.FindNext("doc1", 12, ["doc1"])?.Id);

        Assert.Equal(b1.Id, store.FindPrevious("doc1", 8, ["doc1"])?.Id);
        Assert.Equal(b4.Id, store.FindPrevious("doc1", 2, ["doc1"])?.Id);

        // In-folder next/previous only visits enabled bookmarks in folder (lines 2 and 8), skipping 5 and ignoring 12
        Assert.Equal(b3.Id, store.FindNext("doc1", 2, ["doc1"], folderId: folder.Id)?.Id);
        Assert.Equal(b1.Id, store.FindNext("doc1", 8, ["doc1"], folderId: folder.Id)?.Id);
        Assert.Equal(b1.Id, store.FindPrevious("doc1", 8, ["doc1"], folderId: folder.Id)?.Id);
        Assert.Equal(b3.Id, store.FindPrevious("doc1", 2, ["doc1"], folderId: folder.Id)?.Id);
    }

    [Fact]
    public void FindNextAndPrevious_NavigateAcrossOpenDocumentsAndWrap()
    {
        var store = new BookmarkStore();
        store.Toggle("docA", "A.sql", "/tmp/A.sql", 10);
        store.Toggle("docB", "B.sql", "/tmp/B.sql", 4);
        store.Toggle("docB", "B.sql", "/tmp/B.sql", 9);

        string[] order = ["docA", "docB"];

        var next1 = store.FindNext("docA", 10, order);
        Assert.Equal(("docB", 4), (next1?.DocumentKey, next1?.LineNumber));

        var next2 = store.FindNext("docB", 4, order);
        Assert.Equal(("docB", 9), (next2?.DocumentKey, next2?.LineNumber));

        var next3 = store.FindNext("docB", 9, order);
        Assert.Equal(("docA", 10), (next3?.DocumentKey, next3?.LineNumber));

        var prev1 = store.FindPrevious("docA", 10, order);
        Assert.Equal(("docB", 9), (prev1?.DocumentKey, prev1?.LineNumber));

        // Document-only stays in docB
        var docOnly = store.FindNext("docB", 9, order, documentOnly: true);
        Assert.Equal(("docB", 4), (docOnly?.DocumentKey, docOnly?.LineNumber));
    }

    [Fact]
    public void FindNextAndPrevious_SkipsUnreachableBookmarksAndWraps()
    {
        var store = new BookmarkStore();
        store.Toggle("docOpen", "Open.sql", null, 2);
        store.Toggle("docOpen", "Open.sql", null, 8);
        store.Toggle("docGone", "Gone.sql", "/tmp/does-not-exist.sql", 4);

        string[] openOrder = ["docOpen"];
        bool IsReachable(BookmarkEntry entry) => entry.DocumentKey == "docOpen";

        var nextWrap = store.FindNext("docOpen", 8, openOrder, canNavigate: IsReachable);
        Assert.Equal(("docOpen", 2), (nextWrap?.DocumentKey, nextWrap?.LineNumber));

        var prevWrap = store.FindPrevious("docOpen", 2, openOrder, canNavigate: IsReachable);
        Assert.Equal(("docOpen", 8), (prevWrap?.DocumentKey, prevWrap?.LineNumber));
    }

    [Fact]
    public void ToggleAllEnabled_DisablesWhenAnyEnabledAndEnablesWhenAllDisabled()
    {
        var store = new BookmarkStore();
        store.Toggle("doc1", "A.sql", null, 1);
        store.Toggle("doc1", "A.sql", null, 2);

        Assert.True(store.ToggleAllEnabled());
        Assert.False(store.HasEnabledBookmarks);
        Assert.Null(store.FindNext("doc1", 1, ["doc1"]));

        Assert.True(store.ToggleAllEnabled());
        Assert.True(store.HasEnabledBookmarks);
        Assert.All(store.Bookmarks, b => Assert.True(b.IsEnabled));
    }

    [Fact]
    public void FolderOperations_RenameCycleCheckAndDeleteSubtree()
    {
        var store = new BookmarkStore();
        var root = store.CreateFolder();
        var child = store.CreateFolder(parentFolderId: root.Id);
        var custom = store.CreateFolder(nameFactory: n => $"Custom{n}");
        Assert.Equal("Folder1", root.Name);
        Assert.Equal("Folder2", child.Name);
        Assert.Equal("Custom3", custom.Name);
        Assert.True(store.DeleteFolder(custom.Id));

        store.Toggle("doc1", "A.sql", null, 5);
        var bookmark = store.Bookmarks[0];
        store.MoveBookmarkToFolder(bookmark.Id, child.Id);

        Assert.True(store.RenameFolder(root.Id, "Main"));
        Assert.Equal("Main", root.Name);
        Assert.False(store.RenameFolder(root.Id, "   "));

        Assert.True(store.RenameBookmark(bookmark.Id, "Entry point"));
        Assert.Equal("Entry point", bookmark.Name);

        // Moving root into its own descendant is rejected
        Assert.False(store.MoveFolderToFolder(root.Id, child.Id));
        Assert.False(store.MoveFolderToFolder(root.Id, root.Id));

        // Deleting root removes child folder and contained bookmark
        Assert.True(store.DeleteFolder(root.Id));
        Assert.Empty(store.Folders);
        Assert.Empty(store.Bookmarks);
    }

    [Fact]
    public void ApplyLineChange_ShiftsAndRemovesAffectedBookmarks()
    {
        var store = new BookmarkStore();
        store.Toggle("doc1", "A.sql", null, 2);
        store.Toggle("doc1", "A.sql", null, 5);
        store.Toggle("doc1", "A.sql", null, 8);

        // Insert 2 lines after line 3: line 2 stays, 5 -> 7, 8 -> 10
        store.ApplyLineChange("doc1", startLine: 3, linesRemoved: 0, linesInserted: 2);
        Assert.Equal([2, 7, 10], store.GetDocumentBookmarks("doc1").Select(b => b.LineNumber).ToArray());

        // Delete lines 6..8 (startLine=5, linesRemoved=3): line 7 removed, line 10 -> 7
        store.ApplyLineChange("doc1", startLine: 5, linesRemoved: 3, linesInserted: 0);
        Assert.Equal([2, 7], store.GetDocumentBookmarks("doc1").Select(b => b.LineNumber).ToArray());
    }

    [Fact]
    public void ClearDocument_AndUpdateDocumentIdentity_AffectOnlyMatchingDocument()
    {
        var store = new BookmarkStore();
        store.Toggle("doc1", "SQLQuery1.sql", null, 3);
        store.Toggle("doc2", "SQLQuery2.sql", null, 6);

        store.UpdateDocumentIdentity("doc1", "/work/saved.sql", "saved.sql", "/work/saved.sql");
        Assert.Equal("/work/saved.sql", store.Bookmarks[0].DocumentKey);
        Assert.Equal("saved.sql", store.Bookmarks[0].FileName);
        Assert.Equal("/work/saved.sql", store.Bookmarks[0].FilePath);

        Assert.True(store.ClearDocument("/work/saved.sql"));
        Assert.Single(store.Bookmarks);
        Assert.Equal("doc2", store.Bookmarks[0].DocumentKey);
    }

    [Fact]
    public void KeyBindings_IncludesBookmarkShortcutsFromSH007()
    {
        var map = new KeyBindingMap();
        map.ResetToDefaults();

        Assert.Equal("Ctrl+K, Ctrl+W", map.GetDisplayShortcut("BookmarksWindow"));
        Assert.Equal("Ctrl+K, Ctrl+K", map.GetDisplayShortcut("ToggleBookmark"));
        Assert.Equal("Ctrl+K, Ctrl+N", map.GetDisplayShortcut("NextBookmark"));
        Assert.Equal("Ctrl+K, Ctrl+P", map.GetDisplayShortcut("PreviousBookmark"));
        Assert.Equal("Ctrl+Shift+K, Ctrl+Shift+N", map.GetDisplayShortcut("NextBookmarkInFolder"));
        Assert.Equal("Ctrl+Shift+K, Ctrl+Shift+P", map.GetDisplayShortcut("PreviousBookmarkInFolder"));
        Assert.Equal("Ctrl+K, Ctrl+L", map.GetDisplayShortcut("ClearBookmarks"));
    }
}
