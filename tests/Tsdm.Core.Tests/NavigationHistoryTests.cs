using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class NavigationHistoryTests
{
    [Fact]
    public void QE002_NavigationHistory_RecordsOnlyMovesOverTenLinesFromAnchor()
    {
        var history = new NavigationHistory();
        Assert.False(history.CanNavigateBackward);
        Assert.False(history.CanNavigateForward);

        Assert.True(history.Record(Loc("doc1", "SQLQuery1.sql", 1, 1, "SELECT 1")));
        Assert.False(history.CanNavigateBackward);

        // Moving exactly 10 lines (1 -> 11) stays within threshold and does not push a new entry.
        Assert.False(history.Record(Loc("doc1", "SQLQuery1.sql", 11, 1, "SELECT 11")));
        Assert.False(history.CanNavigateBackward);

        // Moving to line 12 (delta = 11 > 10 from anchor line 1) records a new location.
        Assert.True(history.Record(Loc("doc1", "SQLQuery1.sql", 12, 5, "SELECT 12")));
        Assert.True(history.CanNavigateBackward);
        Assert.False(history.CanNavigateForward);
        Assert.Equal(2, history.Count);

        // Walking one line at a time past 10 lines from the new anchor (12 -> 23) also records.
        for (var line = 13; line <= 22; line++)
            Assert.False(history.Record(Loc("doc1", "SQLQuery1.sql", line, 1)));
        Assert.True(history.Record(Loc("doc1", "SQLQuery1.sql", 23, 1)));
        Assert.Equal(3, history.Count);
    }

    [Fact]
    public void QE002_NavigationHistory_RecordsCrossDocumentSwitchesAndPreservesDepartingLine()
    {
        var history = new NavigationHistory();
        history.Record(Loc("doc1", "SQLQuery1.sql", 1, 1, "SELECT 1"));
        // Small move in doc1 before switching documents.
        history.Record(Loc("doc1", "SQLQuery1.sql", 6, 3, "SELECT 6"));

        Assert.True(history.Record(Loc("doc2", "SQLQuery2.sql", 1, 1, "SELECT * FROM dbo.Orders")));
        Assert.True(history.CanNavigateBackward);

        // Navigating back returns to line 6 where the user left doc1.
        var back = history.NavigateBackward();
        Assert.NotNull(back);
        Assert.Equal("doc1", back!.DocumentKey);
        Assert.Equal(6, back.Line);
        Assert.Equal(3, back.Column);

        Assert.True(history.CanNavigateForward);
        var forward = history.NavigateForward();
        Assert.NotNull(forward);
        Assert.Equal("doc2", forward!.DocumentKey);
        Assert.Equal(1, forward.Line);
    }

    [Fact]
    public void QE002_NavigationHistory_NewJumpTruncatesForwardStackAndDropDownJumpsMultiStep()
    {
        var history = new NavigationHistory();
        history.Record(Loc("doc1", "a.sql", 1, 1, "line 1"));
        history.Record(Loc("doc1", "a.sql", 20, 1, "line 20"));
        history.Record(Loc("doc2", "b.sql", 5, 2, "line 5"));

        var dropDown = history.GetBackwardEntries();
        Assert.Equal(2, dropDown.Count);
        Assert.Equal(1, dropDown[0].StepsBack);
        Assert.Equal(20, dropDown[0].Location.Line);
        Assert.Equal(2, dropDown[1].StepsBack);
        Assert.Equal(1, dropDown[1].Location.Line);

        // Jumping 2 steps back lands directly on (doc1, line 1).
        var jumped = history.NavigateBackward(steps: 2);
        Assert.NotNull(jumped);
        Assert.Equal("doc1", jumped!.DocumentKey);
        Assert.Equal(1, jumped.Line);
        Assert.False(history.CanNavigateBackward);
        Assert.True(history.CanNavigateForward);

        // Recording a new jump from line 1 clears the forward stack.
        history.Record(Loc("doc1", "a.sql", 40, 1, "line 40"));
        Assert.False(history.CanNavigateForward);
        Assert.True(history.CanNavigateBackward);
        Assert.Equal(1, history.Previous?.Line);
    }

    [Fact]
    public void QE002_NavigationHistory_UpdateDocumentIdentityAndRemoveUnsavedDocument()
    {
        var history = new NavigationHistory();
        history.Record(Loc("doc:unsaved-1", "SQLQuery1.sql", 1, 1));
        history.Record(Loc("doc:unsaved-1", "SQLQuery1.sql", 25, 1));
        history.Record(Loc("doc:unsaved-2", "SQLQuery2.sql", 3, 1));

        history.UpdateDocumentIdentity("doc:unsaved-1", "/tmp/orders.sql", "orders.sql", "/tmp/orders.sql");
        var back1 = history.NavigateBackward();
        Assert.NotNull(back1);
        Assert.Equal("/tmp/orders.sql", back1!.DocumentKey);
        Assert.Equal("orders.sql", back1.FileName);
        Assert.Equal("/tmp/orders.sql", back1.FilePath);

        // Remove unsaved-2: forward entry is pruned cleanly.
        history.RemoveDocument("doc:unsaved-2");
        Assert.False(history.CanNavigateForward);
        Assert.True(history.CanNavigateBackward);

        // Removing an intermediate document collapses exposed duplicates.
        var dedup = new NavigationHistory();
        dedup.Record(Loc("doc1", "a.sql", 1, 1));
        dedup.Record(Loc("doc2", "b.sql", 1, 1));
        dedup.Record(Loc("doc1", "a.sql", 1, 1));
        dedup.RemoveDocument("doc2");
        Assert.Equal(1, dedup.Count);
        Assert.False(dedup.CanNavigateBackward);
    }

    [Fact]
    public void QE002_NavigationHistory_SkipsUnreachableLocationsAndCapsEntries()
    {
        var history = new NavigationHistory(lineThreshold: 10, maxEntries: 4);
        history.Record(Loc("doc1", "a.sql", 1, 1));
        history.Record(Loc("deleted", "gone.sql", 1, 1, filePath: "/tmp/does-not-exist.sql"));
        history.Record(Loc("doc2", "b.sql", 1, 1));

        bool IsReachable(NavigationLocation loc) => loc.DocumentKey != "deleted";
        Assert.True(history.HasReachableBackward(IsReachable));

        var dropDown = history.GetBackwardEntries(canNavigate: IsReachable);
        Assert.Single(dropDown);
        Assert.Equal("doc1", dropDown[0].Location.DocumentKey);

        var target = history.NavigateBackward(steps: 1, canNavigate: IsReachable);
        Assert.Equal("doc1", target?.DocumentKey);

        // Capping at maxEntries = 4 drops oldest entries.
        var capped = new NavigationHistory(lineThreshold: 10, maxEntries: 4);
        for (var i = 0; i < 6; i++)
            capped.Record(Loc("doc1", "a.sql", 1 + i * 20, 1));
        Assert.Equal(4, capped.Count);
        Assert.Equal(101, capped.Current?.Line);
    }

    private static NavigationLocation Loc(
        string key,
        string fileName,
        int line,
        int column,
        string preview = "",
        string? filePath = null) =>
        new(key, fileName, filePath, line, column, preview);
}
