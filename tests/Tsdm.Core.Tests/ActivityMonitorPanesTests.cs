using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

/// <summary>P2-002 shared grid controls and waits, file I/O, and expensive-query pane models (issue #148).</summary>
public sealed class ActivityMonitorPanesTests
{
    private sealed record SampleRow(int Id, string Group, string Note, double Score);

    [Fact]
    public void P2002_4_GridState_SortsReordersFiltersAndFormatsInDisplayOrder()
    {
        var columns = new ActivityMonitorColumn<SampleRow>[]
        {
            new("Id", "Id", 60, row => row.Id, IsNumeric: true),
            new("Group", "Group", 100, row => row.Group),
            new("Note", "Note", 120, row => row.Note),
            new("Score", "Score", 80, row => row.Score, IsNumeric: true)
        };
        var state = new ActivityMonitorGridState<SampleRow>(columns, columns[0], tieBreaker: row => row.Id);
        var rows = new[]
        {
            new SampleRow(1, "B", "alpha", 10),
            new SampleRow(2, "a", "", 30),
            new SampleRow(3, "a", "beta", 20),
            new SampleRow(4, "C", "", 10)
        };

        // Sort ascending & descending with tie-breaker.
        state.SortBy(columns[3]);
        Assert.Equal([1, 4, 3, 2], state.Apply(rows).Select(row => row.Id));
        state.SortBy(columns[3]);
        Assert.Equal([2, 3, 1, 4], state.Apply(rows).Select(row => row.Id));

        // Filter by distinct value, (Blanks), (NonBlanks), and (All).
        state.SetFilter("Group", ActivityMonitorColumnFilter.EqualsValue("a"));
        Assert.Equal([2, 3], state.Apply(rows).Select(row => row.Id));
        // DistinctValues for Group still sees all groups so the user can switch values.
        Assert.Equal(["a", "B", "C"], state.DistinctValues(rows, columns[1]));
        // DistinctValues for Note respects the active Group filter.
        Assert.Equal(["beta"], state.DistinctValues(rows, columns[2]));

        state.SetFilter("Note", ActivityMonitorColumnFilter.Blanks);
        Assert.Equal([2], state.Apply(rows).Select(row => row.Id));

        state.SetFilter("Note", ActivityMonitorColumnFilter.NonBlanks);
        Assert.Equal([3], state.Apply(rows).Select(row => row.Id));

        state.SetFilter("Group", ActivityMonitorColumnFilter.All);
        state.SetFilter("Note", ActivityMonitorColumnFilter.All);
        Assert.False(state.HasAnyFilter);
        Assert.Equal(4, state.Apply(rows).Count);

        // Reorder columns and verify copy formatting follows display order.
        Assert.False(state.MoveColumn(-1, 2));
        Assert.False(state.MoveColumn(1, 1));
        Assert.True(state.MoveColumn("Note", 0));
        Assert.Equal(["Note", "Id", "Group", "Score"], state.Columns.Select(column => column.Name));
        Assert.Equal("alpha\t1\tB\t10", state.FormatRow(rows[0]));
        Assert.Equal("alpha", state.FormatCell(rows[0], 0));
        Assert.Equal("1", state.FormatCell(rows[0], 1));
    }

    [Fact]
    public void P2002_ResourceWaits_ColumnsCategoriesAndRollingRates()
    {
        Assert.Equal(
            ["WaitCategory", "WaitTime", "RecentWaitTime", "AverageWaiterCount", "CumulativeWaitTime"],
            ActivityMonitorWaits.Columns.Select(column => column.Name));

        Assert.Equal("Lock", ActivityMonitorWaits.Categorize("LCK_M_X"));
        Assert.Equal("Buffer I/O", ActivityMonitorWaits.Categorize("PAGEIOLATCH_SH"));
        Assert.Equal("Buffer Latch", ActivityMonitorWaits.Categorize("PAGELATCH_EX"));
        Assert.Equal("Logging", ActivityMonitorWaits.Categorize("WRITELOG"));
        Assert.Equal("CPU", ActivityMonitorWaits.Categorize("SOS_SCHEDULER_YIELD"));
        Assert.Equal("Parallelism", ActivityMonitorWaits.Categorize("CXPACKET"));
        Assert.Equal("Network I/O", ActivityMonitorWaits.Categorize("ASYNC_NETWORK_IO"));
        Assert.Equal("Other", ActivityMonitorWaits.Categorize("CUSTOM_WAIT_XYZ"));
        Assert.Null(ActivityMonitorWaits.Categorize("SLEEP_TASK"));
        Assert.Null(ActivityMonitorWaits.Categorize("LAZYWRITER_SLEEP"));

        var tracker = new ActivityMonitorWaitsTracker(TimeSpan.FromMinutes(1));
        var t0 = new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);
        var first = tracker.Add(t0,
        [
            new("LCK_M_S", 10, 2000),
            new("LCK_M_X", 5, 3000),
            new("SLEEP_TASK", 100, 999_000)
        ]);
        var lockRow1 = Assert.Single(first);
        Assert.Equal("Lock", lockRow1.WaitCategory);
        Assert.Equal(0, lockRow1.WaitTimeMsPerSec);
        Assert.Equal(5.0, lockRow1.CumulativeWaitTimeSec);

        // 10 seconds later: +5000 ms of Lock waits => 500 ms/sec, 0.5 avg waiters.
        var second = tracker.Add(t0.AddSeconds(10),
        [
            new("LCK_M_S", 20, 5000),
            new("LCK_M_X", 10, 5000)
        ]);
        var lockRow2 = Assert.Single(second);
        Assert.Equal(500.0, lockRow2.WaitTimeMsPerSec, 3);
        Assert.Equal(500.0, lockRow2.RecentWaitTimeMsPerSec, 3);
        Assert.Equal(0.5, lockRow2.AverageWaiterCount, 3);
        Assert.Equal(10.0, lockRow2.CumulativeWaitTimeSec, 3);

        // 10 seconds later: +1000 ms => 100 ms/sec, recent avg = (500 + 100) / 2 = 300 ms/sec.
        var third = tracker.Add(t0.AddSeconds(20),
        [
            new("LCK_M_S", 22, 6000),
            new("LCK_M_X", 10, 5000)
        ]);
        var lockRow3 = Assert.Single(third);
        Assert.Equal(100.0, lockRow3.WaitTimeMsPerSec, 3);
        Assert.Equal(300.0, lockRow3.RecentWaitTimeMsPerSec, 3);

        // ResetBaseline (on Pause or collapse) makes the next sample's instantaneous rate 0.
        tracker.ResetBaseline();
        var afterReset = tracker.Add(t0.AddSeconds(50), [new("LCK_M_S", 30, 12000)]);
        Assert.Equal(0, Assert.Single(afterReset).WaitTimeMsPerSec);
    }

    [Fact]
    public void P2002_DataFileIo_ColumnsAndRates()
    {
        Assert.Equal(
            ["Database", "FileName", "MbPerSecRead", "MbPerSecWritten", "ResponseTime"],
            ActivityMonitorDataFileIo.Columns.Select(column => column.Name));

        var tracker = new ActivityMonitorDataFileIoTracker();
        var t0 = new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);
        const long mb = 1024 * 1024;
        var first = tracker.Add(t0, [new(1, 1, "master", "/var/opt/mssql/data/master.mdf", 10, 2 * mb, 5, 1 * mb, 100)]);
        var row1 = Assert.Single(first);
        Assert.Equal(0, row1.MbPerSecRead);
        Assert.Equal(0, row1.MbPerSecWritten);
        Assert.Equal(0, row1.ResponseTimeMs);

        // 10 seconds later: +20 MB read, +10 MB written, +10 IOs with +250 ms stall => 2 MB/s read, 1 MB/s written, 25 ms response.
        var second = tracker.Add(t0.AddSeconds(10), [new(1, 1, "master", "/var/opt/mssql/data/master.mdf", 16, 22 * mb, 9, 11 * mb, 350)]);
        var row2 = Assert.Single(second);
        Assert.Equal(2.0, row2.MbPerSecRead, 3);
        Assert.Equal(1.0, row2.MbPerSecWritten, 3);
        Assert.Equal(25.0, row2.ResponseTimeMs, 3);

        tracker.ResetBaseline();
        var afterReset = tracker.Add(t0.AddSeconds(30), [new(1, 1, "master", "/var/opt/mssql/data/master.mdf", 20, 30 * mb, 10, 12 * mb, 400)]);
        Assert.Equal(0, Assert.Single(afterReset).MbPerSecRead);
    }

    [Fact]
    public void P2002_ExpensiveQueries_ColumnsMonitorExclusionAndSnippet()
    {
        Assert.Equal(
            ["Query", "ExecutionsPerMin", "CpuMsPerSec", "PhysicalReadsPerSec", "LogicalWritesPerSec",
                "LogicalReadsPerSec", "AverageDurationMs", "PlanCount", "Database"],
            ActivityMonitorExpensiveQueries.RecentColumns.Select(column => column.Name));
        Assert.Equal(
            ["Query", "ExecutionsPerMin", "CpuMsPerSec", "PhysicalReadsPerSec", "LogicalWritesPerSec",
                "LogicalReadsPerSec", "AverageDurationMs", "PlanCount", "Database",
                "SessionId", "ElapsedTime", "RowCount", "AllocatedMemory"],
            ActivityMonitorExpensiveQueries.ActiveColumns.Select(column => column.Name));

        Assert.True(ActivityMonitorExpensiveQueries.IsMonitorQuery("/* TSDM_ACTIVITY_MONITOR */ SELECT 1;"));
        Assert.False(ActivityMonitorExpensiveQueries.IsMonitorQuery("SELECT * FROM dbo.Orders;"));

        var query = new ActivityMonitorExpensiveQuery("SELECT *\r\n   FROM   dbo.Orders\nWHERE Id = 1;", 6, 12.5, 1, 0, 50, 4.2, 1, "Sales");
        Assert.Equal("SELECT * FROM dbo.Orders WHERE Id = 1;", query.QuerySnippet);
    }
}
