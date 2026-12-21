using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class LiveQueryStatisticsTrackerTests
{
    private static LiveOperatorCounters Node(int id, long rows, long estimate, long elapsed, bool started, bool completed) =>
        new(id, rows, estimate, elapsed, CpuMs: elapsed / 2, started, completed);

    private static LiveQuerySample Join(params LiveOperatorCounters[] nodes) =>
        new("join:0:-1", ExecutionPlanTests.JoinPlan, nodes);

    private static ExecutionPlanOperator Op(ExecutionPlan plan, int statement, int nodeId) =>
        plan.Statements[statement].Root!.Flatten().Select(item => item.Operator).Single(op => op.NodeId == nodeId);

    [Fact]
    public void P2001_7_3_PlanAppearsAtStartWithPerOperatorProgressAndElapsedTime()
    {
        var tracker = new LiveQueryStatisticsTracker();
        Assert.Null(tracker.Build());

        Assert.True(tracker.Apply(Join(
            Node(0, 4, 40, 120, started: true, completed: false),
            Node(1, 10, 10, 30, started: true, completed: true),
            Node(2, 4, 40, 110, started: true, completed: false))));

        var plan = tracker.Build()!;
        Assert.True(plan.IsLive);
        var statement = Assert.Single(plan.Statements);
        Assert.Equal(1.0, statement.RelativeCost);

        var scan = Op(plan, 0, 1);
        Assert.Equal(new ExecutionPlanLiveStatus(10, 10, 30, Started: true, Completed: true), scan.Live);
        Assert.Equal(1.0, scan.Live!.Progress);
        Assert.False(scan.Live.IsRunning);
        Assert.Equal(10, scan.ActualRows);
        Assert.Equal(30, scan.ActualElapsedMs);
        Assert.Equal(15, scan.ActualCpuMs);

        var seek = Op(plan, 0, 2);
        Assert.True(seek.Live!.IsRunning);
        Assert.Equal(0.1, seek.Live.Progress);
        // Estimated costs and object names come from the statement plan.
        Assert.Equal("[Orders].[IX_Orders_Customer]", seek.ObjectName);
        Assert.Equal(ExecutionPlanTests.JoinPlan, Assert.Single(plan.Documents));
    }

    [Fact]
    public void P2001_7_3_OperatorWithoutCountersIsNotStartedAndUsesThePlanEstimate()
    {
        var tracker = new LiveQueryStatisticsTracker();
        tracker.Apply(Join());

        var seek = Op(tracker.Build()!, 0, 2);
        Assert.Equal(new ExecutionPlanLiveStatus(0, 40, 0, Started: false, Completed: false), seek.Live);
        Assert.False(seek.Live!.IsRunning);
        Assert.Equal(0, seek.Live.Progress);
    }

    [Fact]
    public void P2001_7_3_LaterSamplesRefreshTheCounters()
    {
        var tracker = new LiveQueryStatisticsTracker();
        tracker.Apply(Join(Node(2, 4, 40, 110, started: true, completed: false)));
        tracker.Apply(Join(Node(2, 30, 40, 900, started: true, completed: false)));

        var seek = Op(tracker.Build()!, 0, 2);
        Assert.Equal(30, seek.Live!.Rows);
        Assert.Equal(900, seek.Live.ElapsedMs);
        Assert.Equal(0.75, seek.Live.Progress);
    }

    [Fact]
    public void P2001_7_3_AnUnchangedSampleKeepsTheDrawnPlan()
    {
        var tracker = new LiveQueryStatisticsTracker();
        Assert.True(tracker.Apply(Join(Node(2, 4, 40, 110, started: true, completed: false))));
        Assert.False(tracker.Apply(Join(Node(2, 4, 40, 110, started: true, completed: false))));
        Assert.True(tracker.Apply(Join(Node(2, 5, 40, 110, started: true, completed: false))));
    }

    [Fact]
    public void P2001_7_3_StatementsAreShownInRunOrderAndEarlierOnesComplete()
    {
        var tracker = new LiveQueryStatisticsTracker();
        tracker.Apply(Join(Node(2, 4, 40, 110, started: true, completed: false)));
        var second = new LiveQuerySample("scan:10:-1", ExecutionPlanTests.ActualScan("SELECT * FROM T", 3.0, 1),
            [Node(0, 1, 2, 5, started: true, completed: false)]);
        Assert.True(tracker.Apply(second));

        var plan = tracker.Build()!;
        Assert.Equal(2, plan.Statements.Count);
        Assert.Equal(["SELECT * FROM dbo.Customers c JOIN dbo.Orders o ON o.CustomerId = c.Id", "SELECT * FROM T"],
            plan.Statements.Select(statement => statement.Text));
        Assert.Equal(0.25, plan.Statements[0].RelativeCost, 6);
        Assert.Equal(0.75, plan.Statements[1].RelativeCost, 6);
        // The join statement ended, so its last-seen open operator is complete.
        Assert.True(Op(plan, 0, 2).Live!.Completed);
        Assert.True(Op(plan, 1, 0).Live!.IsRunning);
    }

    [Fact]
    public void P2001_7_3_NoRunningStatementCompletesEverySeenStatement()
    {
        var tracker = new LiveQueryStatisticsTracker();
        tracker.Apply(Join(Node(2, 4, 40, 110, started: true, completed: false)));

        Assert.True(tracker.Apply(null));
        Assert.False(tracker.Apply(null));
        Assert.All(tracker.Build()!.Statements[0].Root!.Flatten(), item => Assert.False(item.Operator.Live!.IsRunning));
    }

    [Fact]
    public void P2001_7_3_CompleteAllStopsEveryOperator()
    {
        var tracker = new LiveQueryStatisticsTracker();
        tracker.Apply(Join(Node(0, 1, 40, 10, started: true, completed: false)));
        tracker.CompleteAll();

        Assert.All(tracker.Build()!.Statements[0].Root!.Flatten(), item => Assert.True(item.Operator.Live!.Completed));
    }

    [Fact]
    public void P2001_7_3_StatementWithoutAReadablePlanIsNotShown()
    {
        var tracker = new LiveQueryStatisticsTracker();
        Assert.False(tracker.Apply(new LiveQuerySample("waitfor:0:-1", null, [])));
        Assert.False(tracker.Apply(new LiveQuerySample("bad:0:-1", "<not-a-plan/>", [])));
        Assert.False(tracker.HasStatements);
        Assert.Null(tracker.Build());
    }
}
