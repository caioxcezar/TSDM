using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

/// <summary>P2-013 Job Activity Monitor rules (issue #187).</summary>
public sealed class AgentJobActivityMonitorTests
{
    private static readonly AgentJobActivityRow[] Rows =
    [
        new("Nightly", true, 1, 1, new DateTime(2026, 11, 16, 2, 0, 0), new DateTime(2026, 11, 23, 2, 0, 0), "Maintenance", true, true),
        new("archive", false, 4, 5, null, null, "[Uncategorized (Local)]", false, false),
        new("Reindex", true, 99, 0, new DateTime(2026, 11, 14, 2, 0, 0), null, "Maintenance", true, false)
    ];

    [Fact]
    public void P2013_9_ColumnsAreTheDocumentedOnesInOrder() =>
        Assert.Equal(["Name", "Enabled", "Status", "LastRunOutcome", "LastRun", "NextRun", "Category", "Runnable", "Scheduled"],
            AgentJobActivityMonitor.Columns.Select(column => column.Name));

    [Theory]
    [InlineData(1, "JobActivityStatusExecuting")]
    [InlineData(2, "JobActivityStatusWaitingForThread")]
    [InlineData(3, "JobActivityStatusBetweenRetries")]
    [InlineData(4, "JobActivityStatusIdle")]
    [InlineData(5, "JobActivityStatusSuspended")]
    [InlineData(7, "JobActivityStatusPerformingCompletionActions")]
    [InlineData(6, "JobActivityStatusIdle")]
    public void P2013_StatusLabels(int status, string key) => Assert.Equal(key, AgentJobActivityMonitor.StatusKey(status));

    [Theory]
    [InlineData(0, "JobActivityOutcomeFailed")]
    [InlineData(1, "JobActivityOutcomeSucceeded")]
    [InlineData(3, "JobActivityOutcomeCanceled")]
    [InlineData(5, "JobActivityOutcomeUnknown")]
    public void P2013_OutcomeLabels(int outcome, string key) => Assert.Equal(key, AgentJobActivityMonitor.OutcomeKey(outcome));

    [Fact]
    public void P2013_ArrangeFiltersThenSortsWithBlanksFirst()
    {
        var name = AgentJobActivityMonitor.Columns[0];
        var nextRun = AgentJobActivityMonitor.Columns.Single(column => column.Name == "NextRun");
        Assert.Equal(["archive", "Nightly", "Reindex"], Names(AgentJobActivityMonitor.Arrange(Rows, new(), name, false)));
        Assert.Equal(["archive", "Reindex", "Nightly"], Names(AgentJobActivityMonitor.Arrange(Rows, new(), nextRun, false)));
        Assert.Equal(["Nightly", "archive", "Reindex"], Names(AgentJobActivityMonitor.Arrange(Rows, new(), nextRun, true)));

        Assert.True(new AgentJobActivityFilter().IsEmpty);
        Assert.Equal(["Nightly", "Reindex"], Names(AgentJobActivityMonitor.Arrange(Rows, new(Category: "Maintenance"), name, false)));
        Assert.Equal(["Reindex"], Names(AgentJobActivityMonitor.Arrange(Rows, new(Status: 4, Enabled: true), name, false)));
        Assert.Equal(["Nightly"], Names(AgentJobActivityMonitor.Arrange(Rows, new(Name: " NIGHT ", Scheduled: true), name, false)));
        Assert.Equal(["Reindex"], Names(AgentJobActivityMonitor.Arrange(Rows, new(LastRunOutcome: 0, Runnable: true), name, false)));
        Assert.False(new AgentJobActivityFilter(Runnable: false).IsEmpty);
    }

    [Fact]
    public void P2013_AgentDatesConvertFromIntegers()
    {
        Assert.Null(AgentJobActivityMonitor.FromAgentDateTime(0, 0));
        Assert.Equal(new DateTime(2026, 11, 16, 2, 5, 9), AgentJobActivityMonitor.FromAgentDateTime(20261116, 20509));
    }

    private static string[] Names(IEnumerable<AgentJobActivityRow> rows) => rows.Select(row => row.Name).ToArray();
}
