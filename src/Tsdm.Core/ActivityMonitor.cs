namespace Tsdm.Core;

/// <summary>The six Activity Monitor panes in documented order (P2-002 §4).</summary>
public enum ActivityMonitorPane
{
    Overview,
    Processes,
    ResourceWaits,
    DataFileIo,
    RecentExpensiveQueries,
    ActiveExpensiveQueries
}

/// <summary>The four Overview line charts (P2-002 §4, §5).</summary>
public enum ActivityMonitorGraph
{
    ProcessorTime,
    WaitingTasks,
    DatabaseIo,
    BatchRequests
}

/// <summary>One refresh interval offered by the Overview ▸ Refresh Interval submenu (P2-002 §6).</summary>
public sealed record ActivityMonitorRefreshInterval(TimeSpan Interval, string LabelKey);

/// <summary>Fixed Activity Monitor layout facts: pane order, initial expansion, refresh intervals
/// and graph window (P2-002 §4–§6; OQ-030).</summary>
public static class ActivityMonitorLayout
{
    /// <summary>Panes in the documented top-to-bottom order.</summary>
    public static IReadOnlyList<ActivityMonitorPane> Panes { get; } =
    [
        ActivityMonitorPane.Overview,
        ActivityMonitorPane.Processes,
        ActivityMonitorPane.ResourceWaits,
        ActivityMonitorPane.DataFileIo,
        ActivityMonitorPane.RecentExpensiveQueries,
        ActivityMonitorPane.ActiveExpensiveQueries
    ];

    /// <summary>Overview graphs in left-to-right order.</summary>
    public static IReadOnlyList<ActivityMonitorGraph> Graphs { get; } =
    [
        ActivityMonitorGraph.ProcessorTime,
        ActivityMonitorGraph.WaitingTasks,
        ActivityMonitorGraph.DatabaseIo,
        ActivityMonitorGraph.BatchRequests
    ];

    /// <summary>Refresh Interval submenu entries in menu order.</summary>
    public static IReadOnlyList<ActivityMonitorRefreshInterval> RefreshIntervals { get; } =
    [
        new(TimeSpan.FromSeconds(1), "ActivityMonitorInterval1Second"),
        new(TimeSpan.FromSeconds(5), "ActivityMonitorInterval5Seconds"),
        new(TimeSpan.FromSeconds(10), "ActivityMonitorInterval10Seconds"),
        new(TimeSpan.FromSeconds(30), "ActivityMonitorInterval30Seconds"),
        new(TimeSpan.FromMinutes(1), "ActivityMonitorInterval1Minute"),
        new(TimeSpan.FromMinutes(5), "ActivityMonitorInterval5Minutes"),
        new(TimeSpan.FromMinutes(15), "ActivityMonitorInterval15Minutes"),
        new(TimeSpan.FromHours(1), "ActivityMonitorInterval1Hour")
    ];

    /// <summary>The documented default refresh interval.</summary>
    public static TimeSpan DefaultRefreshInterval { get; } = TimeSpan.FromSeconds(10);

    /// <summary>How much history each Overview graph shows †.</summary>
    public static TimeSpan GraphWindow { get; } = TimeSpan.FromMinutes(5);

    /// <summary>The Output window channel for monitor events (P2-002 §7.3).</summary>
    public const string OutputChannel = "Activity Monitor";

    /// <summary>Only Overview is expanded when the tab opens †.</summary>
    public static bool IsExpandedOnOpen(ActivityMonitorPane pane) => pane == ActivityMonitorPane.Overview;

    /// <summary>The App resource with the pane header text.</summary>
    public static string TitleKey(ActivityMonitorPane pane) => "ActivityMonitorPane" + pane;

    /// <summary>The App resource with the graph caption.</summary>
    public static string TitleKey(ActivityMonitorGraph graph) => "ActivityMonitorGraph" + graph;
}

/// <summary>Raw Overview counters read from the server in one poll. <paramref name="DatabaseIoBytes"/>
/// and <paramref name="BatchRequests"/> are cumulative since server start; the others are
/// point-in-time values (P2-002 §9).</summary>
public sealed record ActivityMonitorOverviewSample(
    double ProcessorPercent,
    long WaitingTasks,
    long DatabaseIoBytes,
    long BatchRequests);

/// <summary>One plotted graph value.</summary>
public readonly record struct ActivityMonitorPoint(DateTimeOffset At, double Value);

/// <summary>Turns successive Overview samples into graph series. Rates are differences between
/// samples (P2-002 §7.2), and each series keeps only the graph window.</summary>
public sealed class ActivityMonitorOverview
{
    private const double BytesPerMegabyte = 1024 * 1024;
    private readonly Dictionary<ActivityMonitorGraph, List<ActivityMonitorPoint>> _series =
        ActivityMonitorLayout.Graphs.ToDictionary(graph => graph, _ => new List<ActivityMonitorPoint>());
    private (DateTimeOffset At, ActivityMonitorOverviewSample Sample)? _previous;

    public ActivityMonitorOverview(TimeSpan? window = null) =>
        Window = window ?? ActivityMonitorLayout.GraphWindow;

    public TimeSpan Window { get; }

    public IReadOnlyList<ActivityMonitorPoint> Series(ActivityMonitorGraph graph) => _series[graph];

    /// <summary>The newest plotted value, or null before the graph has a point.</summary>
    public double? Latest(ActivityMonitorGraph graph) =>
        _series[graph] is { Count: > 0 } points ? points[^1].Value : null;

    /// <summary>Adds a sample taken at <paramref name="at"/>. Rate graphs get their first point
    /// from the second sample; a counter that went backwards (server restart) plots 0.</summary>
    public void Add(DateTimeOffset at, ActivityMonitorOverviewSample sample)
    {
        ArgumentNullException.ThrowIfNull(sample);
        Append(ActivityMonitorGraph.ProcessorTime, at, Math.Clamp(sample.ProcessorPercent, 0, 100));
        Append(ActivityMonitorGraph.WaitingTasks, at, Math.Max(0, sample.WaitingTasks));
        if (_previous is { } previous && at > previous.At)
        {
            var seconds = (at - previous.At).TotalSeconds;
            Append(ActivityMonitorGraph.DatabaseIo, at,
                Rate(previous.Sample.DatabaseIoBytes, sample.DatabaseIoBytes, seconds) / BytesPerMegabyte);
            Append(ActivityMonitorGraph.BatchRequests, at,
                Rate(previous.Sample.BatchRequests, sample.BatchRequests, seconds));
        }
        _previous = (at, sample);
        foreach (var points in _series.Values)
            points.RemoveAll(point => point.At < at - Window);
    }

    /// <summary>Drops the rate baseline so the next sample after a pause does not average over
    /// the paused time.</summary>
    public void ResetBaseline() => _previous = null;

    private static double Rate(long before, long after, double seconds) =>
        after < before ? 0 : (after - before) / seconds;

    private void Append(ActivityMonitorGraph graph, DateTimeOffset at, double value) =>
        _series[graph].Add(new ActivityMonitorPoint(at, value));
}

/// <summary>Runs one poll per refresh interval with Pause, Resume and Refresh (P2-002 §6, §7.2–§7.3).
/// A failed poll pauses automatically and raises <see cref="Failed"/>. Disposing stops polling
/// (P2-002 §7.5). Polls never overlap: a tick that arrives while one runs is skipped.</summary>
public sealed class ActivityMonitorPoller : IDisposable
{
    private readonly Func<CancellationToken, Task> _poll;
    private readonly TimeProvider _time;
    private readonly Action<Action> _dispatch;
    private readonly CancellationTokenSource _stopping = new();
    private ITimer? _timer;
    private TimeSpan _interval = ActivityMonitorLayout.DefaultRefreshInterval;
    private bool _started;
    private bool _polling;

    /// <param name="poll">Reads and applies one sample.</param>
    /// <param name="time">Clock and timer source.</param>
    /// <param name="dispatch">Marshals timer callbacks to the owner's thread.</param>
    public ActivityMonitorPoller(Func<CancellationToken, Task> poll, TimeProvider? time = null, Action<Action>? dispatch = null)
    {
        _poll = poll ?? throw new ArgumentNullException(nameof(poll));
        _time = time ?? TimeProvider.System;
        _dispatch = dispatch ?? (action => action());
    }

    public TimeSpan Interval
    {
        get => _interval;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(value, TimeSpan.Zero);
            if (_interval == value)
                return;
            _interval = value;
            Reschedule();
            StateChanged?.Invoke();
        }
    }

    public bool IsPaused { get; private set; }

    public bool IsDisposed => _stopping.IsCancellationRequested;

    /// <summary>Raised after Interval or IsPaused changes.</summary>
    public event Action? StateChanged;

    /// <summary>Raised when a poll throws; polling is already paused.</summary>
    public event Action<Exception>? Failed;

    /// <summary>Polls once now, then every interval.</summary>
    public Task StartAsync()
    {
        ObjectDisposedException.ThrowIf(IsDisposed, this);
        _started = true;
        Reschedule();
        return PollAsync();
    }

    public void Pause()
    {
        if (IsPaused || IsDisposed)
            return;
        IsPaused = true;
        Reschedule();
        StateChanged?.Invoke();
    }

    /// <summary>Restarts the timer and polls once immediately.</summary>
    public Task ResumeAsync()
    {
        if (!IsPaused || IsDisposed)
            return Task.CompletedTask;
        IsPaused = false;
        Reschedule();
        StateChanged?.Invoke();
        return PollAsync();
    }

    /// <summary>Polls once now, even while paused (Overview ▸ Refresh, F5).</summary>
    public Task RefreshAsync() => IsDisposed ? Task.CompletedTask : PollAsync();

    public void Dispose()
    {
        if (IsDisposed)
            return;
        _stopping.Cancel();
        _timer?.Dispose();
        _timer = null;
    }

    private void Reschedule()
    {
        _timer?.Dispose();
        _timer = null;
        if (!_started || IsPaused || IsDisposed)
            return;
        _timer = _time.CreateTimer(_ => _dispatch(() => _ = PollAsync()), null, _interval, _interval);
    }

    private async Task PollAsync()
    {
        if (_polling || IsDisposed)
            return;
        _polling = true;
        try
        {
            await _poll(_stopping.Token);
        }
        catch (OperationCanceledException) when (IsDisposed)
        {
        }
        catch (Exception error) when (!IsDisposed)
        {
            Pause();
            Failed?.Invoke(error);
        }
        finally
        {
            _polling = false;
        }
    }
}
