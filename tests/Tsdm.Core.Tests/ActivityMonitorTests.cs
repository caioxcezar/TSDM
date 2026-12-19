using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class ActivityMonitorTests
{
    [Fact]
    public void P2002_1_SixPanesInDocumentedOrder_OverviewExpandedOnOpen()
    {
        Assert.Equal(
            [
                ActivityMonitorPane.Overview,
                ActivityMonitorPane.Processes,
                ActivityMonitorPane.ResourceWaits,
                ActivityMonitorPane.DataFileIo,
                ActivityMonitorPane.RecentExpensiveQueries,
                ActivityMonitorPane.ActiveExpensiveQueries
            ],
            ActivityMonitorLayout.Panes);
        Assert.Equal([true, false, false, false, false, false],
            ActivityMonitorLayout.Panes.Select(ActivityMonitorLayout.IsExpandedOnOpen));
    }

    [Fact]
    public void P2002_2_RefreshIntervalsMatchMenuAndDefaultIsTenSeconds()
    {
        Assert.Equal(
            [
                TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30),
                TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15), TimeSpan.FromHours(1)
            ],
            ActivityMonitorLayout.RefreshIntervals.Select(option => option.Interval));
        Assert.Equal(TimeSpan.FromSeconds(10), ActivityMonitorLayout.DefaultRefreshInterval);
        Assert.Equal(TimeSpan.FromMinutes(5), ActivityMonitorLayout.GraphWindow);
    }

    [Fact]
    public void P2002_RatesAreDifferencesBetweenSamples()
    {
        var overview = new ActivityMonitorOverview();
        var start = new DateTimeOffset(2026, 12, 18, 9, 0, 0, TimeSpan.Zero);
        overview.Add(start, new ActivityMonitorOverviewSample(12, 3, 10 * 1024 * 1024, 1_000));

        Assert.Equal(12, overview.Latest(ActivityMonitorGraph.ProcessorTime));
        Assert.Equal(3, overview.Latest(ActivityMonitorGraph.WaitingTasks));
        Assert.Null(overview.Latest(ActivityMonitorGraph.DatabaseIo));
        Assert.Null(overview.Latest(ActivityMonitorGraph.BatchRequests));

        overview.Add(start.AddSeconds(10), new ActivityMonitorOverviewSample(40, 0, 30 * 1024 * 1024, 2_200));
        Assert.Equal(2, overview.Latest(ActivityMonitorGraph.DatabaseIo));
        Assert.Equal(120, overview.Latest(ActivityMonitorGraph.BatchRequests));

        // A counter that goes backwards (server restart) plots zero, not a negative rate.
        overview.Add(start.AddSeconds(20), new ActivityMonitorOverviewSample(140, -1, 0, 10));
        Assert.Equal(0, overview.Latest(ActivityMonitorGraph.DatabaseIo));
        Assert.Equal(0, overview.Latest(ActivityMonitorGraph.BatchRequests));
        Assert.Equal(100, overview.Latest(ActivityMonitorGraph.ProcessorTime));
        Assert.Equal(0, overview.Latest(ActivityMonitorGraph.WaitingTasks));
    }

    [Fact]
    public void P2002_GraphsKeepOnlyTheGraphWindow_AndResetBaselineSkipsOneRate()
    {
        var overview = new ActivityMonitorOverview();
        var start = new DateTimeOffset(2026, 12, 18, 9, 0, 0, TimeSpan.Zero);
        for (var second = 0; second <= 600; second += 10)
            overview.Add(start.AddSeconds(second), new ActivityMonitorOverviewSample(1, 1, second, second));

        var cpu = overview.Series(ActivityMonitorGraph.ProcessorTime);
        Assert.Equal(start.AddSeconds(300), cpu[0].At);
        Assert.Equal(31, cpu.Count);

        overview.ResetBaseline();
        var rates = overview.Series(ActivityMonitorGraph.BatchRequests).Count;
        overview.Add(start.AddSeconds(1000), new ActivityMonitorOverviewSample(1, 1, 1000, 1000));
        Assert.Single(overview.Series(ActivityMonitorGraph.ProcessorTime));
        Assert.Empty(overview.Series(ActivityMonitorGraph.BatchRequests));
        Assert.True(rates > 0);
    }

    [Fact]
    public async Task P2002_2_PollsEveryTenSecondsByDefault_AndIntervalCanChange()
    {
        var clock = new ManualClock();
        var polls = 0;
        using var poller = new ActivityMonitorPoller(_ => { polls++; return Task.CompletedTask; }, clock);

        await poller.StartAsync();
        Assert.Equal(1, polls);
        Assert.Equal([TimeSpan.FromSeconds(10)], clock.ActivePeriods);
        clock.Advance(TimeSpan.FromSeconds(9));
        Assert.Equal(1, polls);
        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(2, polls);
        clock.Advance(TimeSpan.FromSeconds(20));
        Assert.Equal(4, polls);

        poller.Interval = TimeSpan.FromSeconds(1);
        Assert.Equal([TimeSpan.FromSeconds(1)], clock.ActivePeriods);
        clock.Advance(TimeSpan.FromSeconds(3));
        Assert.Equal(7, polls);
    }

    [Fact]
    public async Task P2002_6_PauseStopsUpdates_ResumeRestartsThem()
    {
        var clock = new ManualClock();
        var polls = 0;
        var changes = 0;
        using var poller = new ActivityMonitorPoller(_ => { polls++; return Task.CompletedTask; }, clock);
        poller.StateChanged += () => changes++;
        await poller.StartAsync();

        poller.Pause();
        Assert.True(poller.IsPaused);
        Assert.Empty(clock.ActivePeriods);
        clock.Advance(TimeSpan.FromMinutes(5));
        Assert.Equal(1, polls);

        // Refresh still polls once while paused.
        await poller.RefreshAsync();
        Assert.Equal(2, polls);

        await poller.ResumeAsync();
        Assert.False(poller.IsPaused);
        Assert.Equal(3, polls);
        clock.Advance(TimeSpan.FromSeconds(10));
        Assert.Equal(4, polls);
        Assert.Equal(2, changes);
    }

    [Fact]
    public async Task P2002_FailedPollPausesAutomatically_AndDisposeStopsPolling()
    {
        var clock = new ManualClock();
        var fail = false;
        Exception? reported = null;
        var poller = new ActivityMonitorPoller(_ => fail ? throw new InvalidOperationException("lost") : Task.CompletedTask, clock);
        poller.Failed += error => reported = error;
        await poller.StartAsync();

        fail = true;
        clock.Advance(TimeSpan.FromSeconds(10));
        Assert.True(poller.IsPaused);
        Assert.Equal("lost", reported?.Message);
        Assert.Empty(clock.ActivePeriods);

        fail = false;
        await poller.ResumeAsync();
        Assert.NotEmpty(clock.ActivePeriods);
        poller.Dispose();
        Assert.Empty(clock.ActivePeriods);
        Assert.True(poller.IsDisposed);
    }

    /// <summary>A clock whose timers fire only when <see cref="Advance"/> moves time past them.</summary>
    internal sealed class ManualClock : TimeProvider
    {
        private readonly List<ManualTimer> _timers = [];
        private DateTimeOffset _now = new(2026, 12, 18, 9, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _now;

        public IReadOnlyList<TimeSpan> ActivePeriods => [.. _timers.Select(timer => timer.Period)];

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new ManualTimer(this, callback, state, _now + dueTime, period);
            _timers.Add(timer);
            return timer;
        }

        public void Advance(TimeSpan by)
        {
            var target = _now + by;
            while (_timers.Where(timer => timer.Due <= target).OrderBy(timer => timer.Due).FirstOrDefault() is { } next)
            {
                _now = next.Due;
                next.Due = next.Period > TimeSpan.Zero ? next.Due + next.Period : DateTimeOffset.MaxValue;
                next.Callback(next.State);
            }
            _now = target;
        }

        private sealed class ManualTimer(ManualClock owner, TimerCallback callback, object? state, DateTimeOffset due, TimeSpan period) : ITimer
        {
            public TimerCallback Callback { get; } = callback;
            public object? State { get; } = state;
            public DateTimeOffset Due { get; set; } = due;
            public TimeSpan Period { get; private set; } = period;

            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                Due = owner._now + dueTime;
                Period = period;
                return true;
            }

            public void Dispose() => owner._timers.Remove(this);

            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }
        }
    }
}
