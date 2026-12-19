using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

/// <summary>P2-013 job history rules (issue #186).</summary>
public sealed class AgentJobHistoryTests
{
    private static readonly DateTime Night = new(2026, 11, 16, 2, 0, 0);

    private static AgentJobHistoryEntry Entry(long id, string job, int step, int status, DateTime at, string message = "", string server = "srv01") =>
        new(id, job, step, "s" + step, status, at, TimeSpan.Zero, server, message, 0, 0, "", "", 0);

    [Fact]
    public void P2013_8_GroupRunsAttachesStepsToTheFollowingOutcome()
    {
        var runs = AgentJobHistory.GroupRuns(
        [
            Entry(1, "A", 1, 1, Night.AddDays(-1)),
            Entry(2, "A", 0, 1, Night.AddDays(-1)),
            Entry(3, "B", 1, 0, Night.AddHours(-1)),
            Entry(4, "A", 1, 1, Night),
            Entry(5, "A", 2, 0, Night),
            Entry(6, "A", 0, 0, Night),
            Entry(7, "B", 0, 0, Night.AddHours(-1)),
            Entry(8, "A", 1, 1, Night.AddDays(1))
        ]);

        Assert.Equal([(8L, 4), (6L, 0), (7L, 0), (2L, 1)], runs.Select(run => (run.Outcome.InstanceId, run.Outcome.RunStatus)));
        Assert.Equal([5L, 4L], runs[1].Steps.Select(step => step.InstanceId));
        Assert.Equal([3L], runs[2].Steps.Select(step => step.InstanceId));
        Assert.Equal(0, runs[0].Outcome.StepId);
        Assert.Equal(AgentJobHistory.InProgress, runs[0].Outcome.RunStatus);
    }

    [Fact]
    public void P2013_FilterMatchesTheOutcomeAndAnyMessage()
    {
        var run = new AgentJobHistoryRun(Entry(2, "A", 0, 0, Night, "The job failed.", "SRV01"), [Entry(1, "A", 1, 0, Night, "Disk full")]);
        Assert.True(new AgentJobHistoryFilter().IsEmpty);
        Assert.True(new AgentJobHistoryFilter(Message: "disk").Matches(run));
        Assert.True(new AgentJobHistoryFilter(Server: "srv", Outcome: 0).Matches(run));
        Assert.False(new AgentJobHistoryFilter(Outcome: 1).Matches(run));
        Assert.True(new AgentJobHistoryFilter(From: Night.Date, To: Night.Date.AddDays(1)).Matches(run));
        Assert.False(new AgentJobHistoryFilter(From: Night.AddMinutes(1)).Matches(run));
        Assert.False(new AgentJobHistoryFilter(Server: "other").Matches(run));
    }

    [Theory]
    [InlineData(0, "JobHistoryOutcomeFailed")]
    [InlineData(1, "JobHistoryOutcomeSucceeded")]
    [InlineData(2, "JobHistoryOutcomeRetry")]
    [InlineData(3, "JobHistoryOutcomeCanceled")]
    [InlineData(4, "JobHistoryOutcomeInProgress")]
    public void P2013_OutcomeLabels(int status, string key) => Assert.Equal(key, AgentJobHistory.OutcomeKey(status));

    [Fact]
    public void P2013_AgentIntegersConvert()
    {
        Assert.Equal(new TimeSpan(101, 2, 3), AgentJobHistory.FromAgentDuration(1010203));
        Assert.Equal(TimeSpan.Zero, AgentJobHistory.FromAgentDuration(0));
        Assert.Equal(new DateTime(2026, 11, 16, 2, 5, 9), AgentJobHistory.FromAgentDateTime(20261116, 20509));
        Assert.Equal(12, AgentJobHistory.Columns.Count);
    }
}
