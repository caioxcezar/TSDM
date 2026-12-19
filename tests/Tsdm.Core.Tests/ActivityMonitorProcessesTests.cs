using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

/// <summary>P2-002 Processes pane rules (issue #147).</summary>
public sealed class ActivityMonitorProcessesTests
{
    private static ActivityMonitorProcess Row(int id, int? blockedBy = null, string login = "app", long? wait = null, bool user = true) =>
        new(id, user, login, "db", "", "", "", wait, "", "", blockedBy, 0, "", "");

    [Fact]
    public void P2002_ColumnsFollowOq030InOrder()
    {
        Assert.Equal(
            ["SessionId", "UserProcess", "Login", "Database", "TaskState", "Command", "Application", "WaitTime", "WaitType",
                "WaitResource", "BlockedBy", "HeadBlocker", "MemoryUse", "HostName", "WorkloadGroup"],
            ActivityMonitorProcesses.Columns.Select(column => column.Name));
        var row = Row(57, blockedBy: 58, wait: 1234) with { MemoryUseKb = 2048 };
        Assert.Equal(["57", "1", "1234", "58", "", "2048"],
            new[] { "SessionId", "UserProcess", "WaitTime", "BlockedBy", "HeadBlocker", "MemoryUse" }
                .Select(name => ActivityMonitorProcesses.Columns.Single(column => column.Name == name).Text(row)));
    }

    [Fact]
    public void P2002_HeadBlockersBlockOthersWithoutBeingBlocked()
    {
        var rows = ActivityMonitorProcesses.MarkHeadBlockers([Row(57, 58), Row(58), Row(59, 57), Row(60), Row(61, 61)]);
        Assert.Equal([58], rows.Where(row => row.IsHeadBlocker).Select(row => row.SessionId));
    }

    [Fact]
    public void P2002_SortKeepsBlanksFirstAndBreaksTiesBySession()
    {
        var rows = new[] { Row(60, wait: 10), Row(58), Row(57, wait: 300), Row(59, wait: 10) };
        var wait = ActivityMonitorProcesses.Columns.Single(column => column.Name == "WaitTime");
        Assert.Equal([58, 59, 60, 57], ActivityMonitorProcesses.Sort(rows, wait, descending: false).Select(row => row.SessionId));
        Assert.Equal([57, 59, 60, 58], ActivityMonitorProcesses.Sort(rows, wait, descending: true).Select(row => row.SessionId));
        var login = ActivityMonitorProcesses.Columns.Single(column => column.Name == "Login");
        Assert.Equal(["a", "B", "c"], ActivityMonitorProcesses.Sort([Row(1, login: "c"), Row(2, login: "a"), Row(3, login: "B")], login, false)
            .Select(row => row.Login));
    }

    [Fact]
    public void P2002_BlockingChainRunsFromTheHeadThroughEveryWaiter()
    {
        var rows = ActivityMonitorProcesses.MarkHeadBlockers(
            [Row(57, 58), Row(58), Row(59, 57), Row(60, 59), Row(61), Row(62, 61), Row(63, 64), Row(64, 63)]);
        Assert.Equal([57, 58, 59, 60], ActivityMonitorProcesses.BlockingChain(rows, 59).Select(row => row.SessionId));
        Assert.Equal([57, 58, 59, 60], ActivityMonitorProcesses.BlockingChain(rows, 58).Select(row => row.SessionId));
        Assert.Equal([61, 62], ActivityMonitorProcesses.BlockingChain(rows, 62).Select(row => row.SessionId));
        Assert.Equal([63, 64], ActivityMonitorProcesses.BlockingChain(rows, 63).Select(row => row.SessionId)); // a cycle ends
        Assert.Empty(ActivityMonitorProcesses.BlockingChain(rows, 99));
    }

    [Fact]
    public void P2002_KillRefusesOwnAndSystemSessionsAndBuildsKill()
    {
        Assert.Equal("ActivityMonitorKillOwnSession", ActivityMonitorProcesses.KillRefusal(Row(61), 61));
        Assert.Equal("ActivityMonitorKillSystemSession", ActivityMonitorProcesses.KillRefusal(Row(30, user: false), 61));
        Assert.Null(ActivityMonitorProcesses.KillRefusal(Row(30), 61));
        Assert.Equal("KILL 57;", ActivityMonitorProcesses.KillStatement(57));
        Assert.Throws<ArgumentOutOfRangeException>(() => ActivityMonitorProcesses.KillStatement(0));
    }
}
