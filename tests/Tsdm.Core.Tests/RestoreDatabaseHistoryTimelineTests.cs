using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public partial class RestoreDatabaseModelTests
{
    [Theory]
    [InlineData("D", RestoreBackupType.Full)]
    [InlineData("d", RestoreBackupType.Full)]
    [InlineData("I", RestoreBackupType.Differential)]
    [InlineData("L", RestoreBackupType.TransactionLog)]
    [InlineData("F", RestoreBackupType.File)]
    [InlineData("G", RestoreBackupType.FileDifferential)]
    [InlineData("P", RestoreBackupType.Partial)]
    [InlineData("Q", RestoreBackupType.PartialDifferential)]
    [InlineData(" ", RestoreBackupType.Full)]
    [InlineData(null, RestoreBackupType.Full)]
    public void P2012_9_ParsesHistoryBackupTypeCodes(string? code, RestoreBackupType expected)
    {
        Assert.Equal(expected, RestorePlan.ParseHistoryBackupType(code));
    }

    [Fact]
    public void P2012_7_1_ProposeWithTargetTimeSelectsEarlierFullDiffAndLogsUpToTarget()
    {
        // Before Full2 (hour 3), the plan uses Full1 (hour 1) + Diff1 (hour 2).
        var beforeFull2 = new DateTime(2026, 11, 15, 2, 30, 0);
        Assert.Equal([Full1, Diff1], RestorePlan.Propose(All, beforeFull2));

        // At Full1 finish (01:00:04), only Full1 is needed.
        Assert.Equal([Full1], RestorePlan.Propose(All, Full1.FinishDate));

        // Before Full1 finishes, no full backup covers the target point.
        Assert.Empty(RestorePlan.Propose(All, new DateTime(2026, 11, 15, 0, 59, 0)));
    }

    [Fact]
    public void P2012_7_1_ProposeWithTargetTimeBetweenLogsStopsAtCoveringLog()
    {
        // Target at 06:30:00 is after Diff2b (05:00:04) and before Log2 finishes (07:00:04),
        // so Log2 covers the target and Log3 (08:00:04) is excluded.
        var target = new DateTime(2026, 11, 15, 6, 30, 0);
        Assert.Equal([Full2, Diff2b, Log2], RestorePlan.Propose(All, target));

        // Target at exact Log2 finish also stops at Log2.
        Assert.Equal([Full2, Diff2b, Log2], RestorePlan.Propose(All, Log2.FinishDate));

        // Target after Log2 finish includes Log3.
        Assert.Equal([Full2, Diff2b, Log2, Log3], RestorePlan.Propose(All, new DateTime(2026, 11, 15, 7, 30, 0)));
    }

    [Fact]
    public void P2012_7_1_BuildRestoreBatchesEmitsStopAtOnlyOnLogStatements()
    {
        var stopAt = new DateTime(2026, 11, 15, 6, 30, 15);
        var options = new RestoreStatementOptions([], StopAt: stopAt);

        var withLog = RestorePlan.BuildRestoreBatches("Sales", [Full2, Diff2b, Log2], options);
        Assert.DoesNotContain("STOPAT", withLog[0], StringComparison.Ordinal);
        Assert.DoesNotContain("STOPAT", withLog[1], StringComparison.Ordinal);
        Assert.Contains("STOPAT = N'2026-11-15T06:30:15'", withLog[2], StringComparison.Ordinal);

        // Full + Diff without logs must not emit STOPAT.
        var withoutLog = RestorePlan.BuildRestoreBatches("Sales", [Full1, Diff1], options);
        Assert.All(withoutLog, batch => Assert.DoesNotContain("STOPAT", batch, StringComparison.Ordinal));
    }

    [Fact]
    public void P2012_5_TimelineRangeComputesIntervalSegmentsAndOffsetRoundTrip()
    {
        Assert.Null(RestoreTimelineRange.FromSets([]));

        var range = RestoreTimelineRange.FromSets(All);
        Assert.NotNull(range);
        Assert.Equal(Full1.StartDate, range.Start);
        Assert.Equal(Log3.FinishDate, range.End);
        Assert.Equal((Log3.FinishDate - Full1.StartDate).TotalSeconds, range.TotalSeconds);
        Assert.Equal(All.Length, range.Segments.Count);
        Assert.Equal(0d, range.Segments[0].StartFraction);
        Assert.Equal(1d, range.Segments[^1].EndFraction);

        var mid = new DateTime(2026, 11, 15, 5, 30, 0);
        var offset = range.OffsetOf(mid);
        Assert.Equal(mid, range.TimeAtOffset(offset));
        Assert.Equal(range.Start, range.TimeAtOffset(-100));
        Assert.Equal(range.End, range.TimeAtOffset(range.TotalSeconds + 100));
    }

    [Fact]
    public void P2012_4_5_ModelSwitchesBetweenHistoryAndDeviceAndUpdatesPlanAndTargetTime()
    {
        var model = new RestoreDatabaseModel("Sales");
        Assert.Equal(RestoreSourceMode.Database, model.SourceMode);

        model.SetHistoryDatabases(["Archive", "Sales"]);
        Assert.Equal(["Archive", "Sales"], model.HistoryDatabases);

        model.SetHistoryBackupSets("Sales", All);
        Assert.Equal(RestoreSourceMode.Database, model.SourceMode);
        Assert.Equal("Sales", model.HistoryDatabase);
        Assert.Equal("Sales", model.SourceDatabase);
        Assert.Equal("Sales", model.DestinationDatabase);
        Assert.Equal([Full2, Diff2b, Log2, Log3], model.CheckedSets);
        Assert.NotNull(model.TimelineRange);

        var target = new DateTime(2026, 11, 15, 6, 30, 0);
        model.TargetTime = target;
        Assert.Equal([Full2, Diff2b, Log2], model.CheckedSets);
        Assert.Contains("STOPAT = N'2026-11-15T06:30:00'", model.BuildScript(), StringComparison.Ordinal);

        // Switching to Device clears TargetTime and shows device sets.
        var otherDb = Set(1, RestoreBackupType.Full, 1, 2, 1, 0, database: "Archive", device: "/b/archive.bak");
        model.SetDevices([("/b/archive.bak", [otherDb])]);
        Assert.Equal(RestoreSourceMode.Device, model.SourceMode);
        Assert.Null(model.TargetTime);
        Assert.Equal("Archive", model.SourceDatabase);
        Assert.Equal("Archive", model.DestinationDatabase);
        Assert.Equal([otherDb], model.CheckedSets);

        // Switching back to Database restores the history plan.
        model.SourceMode = RestoreSourceMode.Database;
        Assert.Equal("Sales", model.SourceDatabase);
        Assert.Equal("Sales", model.DestinationDatabase);
        Assert.Equal([Full2, Diff2b, Log2, Log3], model.CheckedSets);
    }
}
