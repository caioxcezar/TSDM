using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Avalonia.Controls;
using Dock.Model.Controls;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

public partial class ActivityMonitorTests
{
    [AvaloniaFact]
    public void P2002_1_CtrlAltA_OpensServerTabWithSixPanesInOrder()
    {
        var (window, session, _) = Open();
        try
        {
            var view = Assert.Single(window.GetVisualDescendants().OfType<ActivityMonitorView>());
            Assert.Equal("srv01 - Activity Monitor", FindTab(window, view).Title);
            Assert.Equal(
                ["Overview", "Processes", "Resource Waits", "Data File I/O", "Recent Expensive Queries", "Active Expensive Queries"],
                view.Panes.Select(pane => (string?)pane.Header));
            Assert.Equal([true, false, false, false, false, false], view.Panes.Select(pane => pane.IsExpanded));
            Assert.Equal("Overview", AutomationProperties.GetName(view.OverviewPane));
            Assert.Equal(1, session.Opened);
            Assert.Equal(1, view.SampleCount);
            Assert.Equal("12 %", view.ValueText(ActivityMonitorGraph.ProcessorTime).Text);
            Assert.Equal("% Processor Time", AutomationProperties.GetName(view.Chart(ActivityMonitorGraph.ProcessorTime)));
            Assert.False(view.PausedBanner.IsVisible);
            Assert.False(view.Message.IsVisible);

            // Opening it again for the same server activates the existing tab.
            Press(window, Key.A, RawInputModifiers.Control | RawInputModifiers.Alt, PhysicalKey.A, "a");
            Assert.Single(window.GetVisualDescendants().OfType<ActivityMonitorView>());
            Assert.Equal(1, session.Opened);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void P2002_1_ServerContextMenuItemOpensTheMonitor()
    {
        var window = new MainWindow { ActivityMonitorTime = new ManualClock() };
        window.Show();
        try
        {
            var session = new MonitorServerSession();
            var language = ((DesktopApp)Application.Current!).Language;
            var (root, _) = window.Explorer.ConnectServer(session, key => language[key], language["ObjectExplorerServerNode"]);
            window.Explorer.SelectedNode = root;
            Update(window);
            var explorerView = Assert.Single(window.GetVisualDescendants().OfType<ObjectExplorerView>());
            var item = Assert.Single(explorerView.BuildNodeContextMenuItems(root).OfType<MenuItem>(),
                menu => menu.Name == "ObjectExplorerActivityMonitor");
            Assert.True(item.IsEnabled);
            Assert.Same(window.Commands["ActivityMonitor"], item.Command);
            Assert.True(item.Command!.CanExecute(item.CommandParameter));
            item.Command.Execute(item.CommandParameter);
            Update(window);
            Assert.Single(window.GetVisualDescendants().OfType<ActivityMonitorView>());
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void P2002_2_GraphsUpdateEveryTenSecondsByDefault_IntervalChangesFromOverviewMenu()
    {
        var (window, session, clock) = Open();
        try
        {
            var view = Assert.Single(window.GetVisualDescendants().OfType<ActivityMonitorView>());
            Assert.Same(view.OverviewMenu, view.OverviewPane.ContextMenu);
            Assert.Equal(["Refresh Interval", "Pause", "Resume", "Refresh"],
                view.OverviewMenu.Items.OfType<MenuItem>().Select(item => (string?)item.Header));
            var intervals = MenuItem(view, "ActivityMonitorRefreshInterval").Items.OfType<MenuItem>().ToArray();
            Assert.Equal(
                ["1 second", "5 seconds", "10 seconds", "30 seconds", "1 minute", "5 minutes", "15 minutes", "1 hour"],
                intervals.Select(item => (string?)item.Header));
            Assert.Equal(["10 seconds"], intervals.Where(item => item.IsChecked).Select(item => (string?)item.Header));

            clock.Advance(TimeSpan.FromSeconds(9));
            Update(window);
            Assert.Equal(1, view.SampleCount);
            clock.Advance(TimeSpan.FromSeconds(1));
            Update(window);
            Assert.Equal(2, view.SampleCount);
            Assert.Equal(2, view.Chart(ActivityMonitorGraph.ProcessorTime).Points.Count);
            // Rates are differences between the two samples: 10 MB and 1,200 batches over 10 s.
            Assert.Equal("1.0", view.ValueText(ActivityMonitorGraph.DatabaseIo).Text);
            Assert.Equal("120", view.ValueText(ActivityMonitorGraph.BatchRequests).Text);

            Click(intervals[0]);
            Update(window);
            Assert.Equal(TimeSpan.FromSeconds(1), view.Poller.Interval);
            Assert.Equal(["1 second"], intervals.Where(item => item.IsChecked).Select(item => (string?)item.Header));
            clock.Advance(TimeSpan.FromSeconds(3));
            Update(window);
            Assert.Equal(5, view.SampleCount);
            Assert.Equal(5, session.Monitor.Reads);

            Click(MenuItem(view, "ActivityMonitorRefresh"));
            Update(window);
            Assert.Equal(6, view.SampleCount);

            var captureDir = Environment.GetEnvironmentVariable("TSDM_CAPTURE_DIR");
            if (!string.IsNullOrWhiteSpace(captureDir))
            {
                clock.Advance(TimeSpan.FromSeconds(40));
                Capture(window, captureDir, "P-08-overview");
            }
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void P2002_6_PauseStopsUpdates_ResumeRestartsThem()
    {
        var (window, _, clock) = Open();
        try
        {
            var view = Assert.Single(window.GetVisualDescendants().OfType<ActivityMonitorView>());
            Assert.True(MenuItem(view, "ActivityMonitorPause").IsEnabled);
            Assert.False(MenuItem(view, "ActivityMonitorResume").IsEnabled);

            Click(MenuItem(view, "ActivityMonitorPause"));
            Update(window);
            Assert.True(view.PausedBanner.IsVisible);
            Assert.Contains(view.PausedBanner.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == "Paused");
            Assert.False(MenuItem(view, "ActivityMonitorPause").IsEnabled);
            Assert.True(MenuItem(view, "ActivityMonitorResume").IsEnabled);
            clock.Advance(TimeSpan.FromMinutes(2));
            Update(window);
            Assert.Equal(1, view.SampleCount);

            var captureDir = Environment.GetEnvironmentVariable("TSDM_CAPTURE_DIR");
            if (!string.IsNullOrWhiteSpace(captureDir))
                Capture(window, captureDir, "P-08-paused");

            Click(MenuItem(view, "ActivityMonitorResume"));
            Update(window);
            Assert.False(view.PausedBanner.IsVisible);
            Assert.Equal(2, view.SampleCount);
            clock.Advance(TimeSpan.FromSeconds(10));
            Update(window);
            Assert.Equal(3, view.SampleCount);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void P2002_7_LoginWithoutViewServerState_GetsPermissionMessage()
    {
        var (window, session, clock) = Open(new MonitorServerSession { Permitted = false });
        try
        {
            var view = Assert.Single(window.GetVisualDescendants().OfType<ActivityMonitorView>());
            Assert.True(view.Message.IsVisible);
            Assert.Equal(
                "Activity Monitor needs the VIEW SERVER STATE permission on this server. Ask an administrator to grant it, then reopen Activity Monitor.",
                view.Message.Text);
            clock.Advance(TimeSpan.FromMinutes(1));
            Update(window);
            Assert.Equal(0, session.Monitor.Reads);
            Assert.Equal(0, view.SampleCount);
            Assert.Empty(view.Chart(ActivityMonitorGraph.ProcessorTime).Points);
            Assert.False(MenuItem(view, "ActivityMonitorPause").IsEnabled);
            Assert.False(MenuItem(view, "ActivityMonitorRefresh").IsEnabled);
            Assert.False(view.PausedBanner.IsVisible);

            var captureDir = Environment.GetEnvironmentVariable("TSDM_CAPTURE_DIR");
            if (!string.IsNullOrWhiteSpace(captureDir))
                Capture(window, captureDir, "P-08-permission");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void P2002_CollapsedOverviewStopsItsQueries()
    {
        var (window, session, clock) = Open();
        try
        {
            var view = Assert.Single(window.GetVisualDescendants().OfType<ActivityMonitorView>());
            view.OverviewPane.IsExpanded = false;
            Update(window);
            clock.Advance(TimeSpan.FromSeconds(30));
            Update(window);
            Assert.Equal(1, session.Monitor.Reads);
            view.OverviewPane.IsExpanded = true;
            Update(window);
            Assert.Equal(2, session.Monitor.Reads);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void P2002_FailedRefreshPausesAndLogsToActivityMonitorChannel()
    {
        var (window, session, clock) = Open();
        try
        {
            var view = Assert.Single(window.GetVisualDescendants().OfType<ActivityMonitorView>());
            session.Monitor.Failure = new InvalidOperationException("Connection lost.");
            clock.Advance(TimeSpan.FromSeconds(10));
            Update(window);
            Assert.True(view.Poller.IsPaused);
            Assert.True(view.PausedBanner.IsVisible);
            var expected = "Activity Monitor paused because the server could not be read: Connection lost.";
            Assert.Equal(expected, view.Message.Text);
            Assert.Contains(window.OutputLog.GetChannels(), channel => channel.Id == "activityMonitor");
            Assert.Contains(expected, window.OutputLog.GetText("activityMonitor"), StringComparison.Ordinal);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void P2002_ClosingTheTabClosesTheConnectionAndStopsPolling()
    {
        var (window, session, clock) = Open();
        try
        {
            var view = Assert.Single(window.GetVisualDescendants().OfType<ActivityMonitorView>());
            var (factory, _) = GetDock(window);
            factory.CloseDockable(FindTab(window, view));
            Update(window);
            Assert.True(session.Monitor.Disposed);
            Assert.True(view.Poller.IsDisposed);
            Assert.Empty(clock.ActivePeriods);
            clock.Advance(TimeSpan.FromMinutes(1));
            Update(window);
            Assert.Equal(1, session.Monitor.Reads);
        }
        finally { window.Close(); }
    }

    private static (MainWindow Window, MonitorServerSession Session, ManualClock Clock) Open(MonitorServerSession? session = null)
    {
        session ??= new MonitorServerSession();
        var clock = new ManualClock();
        var window = new MainWindow { ActivityMonitorTime = clock };
        window.Show();
        session.Monitor.Clock = clock;
        var language = ((DesktopApp)Application.Current!).Language;
        var (root, _) = window.Explorer.ConnectServer(session, key => language[key], language["ObjectExplorerServerNode"]);
        window.Explorer.SelectedNode = root;
        Update(window);
        Press(window, Key.A, RawInputModifiers.Control | RawInputModifiers.Alt, PhysicalKey.A, "a");
        return (window, session, clock);
    }

    private static MenuItem MenuItem(ActivityMonitorView view, string name) =>
        Assert.Single(view.OverviewMenu.Items.OfType<MenuItem>(), item => item.Name == name);

    private static void Click(MenuItem item) => item.RaiseEvent(new RoutedEventArgs(Avalonia.Controls.MenuItem.ClickEvent));

    private static (ShellDockFactory Factory, IRootDock Layout) GetDock(MainWindow window)
    {
        var host = window.GetVisualDescendants().OfType<DockControl>().First();
        return ((ShellDockFactory)host.Factory!, (IRootDock)host.Layout!);
    }

    private static Document FindTab(MainWindow window, ActivityMonitorView view)
    {
        var (factory, layout) = GetDock(window);
        return Assert.IsType<Document>(Assert.Single(factory.GetOpenDocuments(layout), doc => doc.Content == view));
    }

    private static void Capture(MainWindow window, string captureDir, string prefix)
    {
        Directory.CreateDirectory(captureDir);
        window.Width = 1100;
        window.Height = 640;
        foreach (var (variant, suffix) in new[] { (ThemeVariant.Light, "light"), (ThemeVariant.Dark, "dark") })
        {
            window.RequestedThemeVariant = variant;
            Update(window);
            Update(window);
            using var bitmap = new RenderTargetBitmap(new PixelSize(1100, 640), new Vector(96, 96));
            bitmap.Render(window);
            bitmap.Save(Path.Combine(captureDir, $"{prefix}-{suffix}.png"), new PngBitmapEncoderOptions());
        }
    }

    private static void Press(MainWindow window, Key key, RawInputModifiers modifiers, PhysicalKey physical, string? symbol)
    {
        window.KeyPress(key, modifiers, physical, symbol);
        window.KeyRelease(key, modifiers, physical, symbol);
        Update(window);
    }

    private static void Update(MainWindow window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private sealed class MonitorServerSession : IServerSession, IActivityMonitorSource
    {
        public ConnectionProfile Profile { get; } = new("srv01", "sa");
        public ServerFacts Facts { get; } = new("srv01", "16.0.4135", "sa", Database: "master");
        public bool Permitted { get; init; } = true;
        public FakeMonitorSession Monitor { get; } = new();
        public int Opened { get; private set; }

        public Task<IActivityMonitorSession> OpenActivityMonitorSessionAsync(CancellationToken cancellationToken = default)
        {
            Opened++;
            Monitor.Permitted = Permitted;
            return Task.FromResult<IActivityMonitorSession>(Monitor);
        }

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) => Task.FromResult(Facts);

        public Task LoadChildrenAsync(ObjectExplorerNode node, Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<IQuerySession> OpenQuerySessionAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IQuerySession> OpenQuerySessionAsync(string database, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class FakeMonitorSession : IActivityMonitorSession
    {
        public bool Permitted { get; set; } = true;
        public int Reads { get; private set; }
        public bool Disposed { get; private set; }
        public Exception? Failure { get; set; }
        public ManualClock? Clock { get; set; }

        public Task<bool> HasViewServerStateAsync(CancellationToken cancellationToken = default) => Task.FromResult(Permitted);

        public Task<ActivityMonitorOverviewSample> ReadOverviewAsync(CancellationToken cancellationToken = default)
        {
            if (Failure != null)
                return Task.FromException<ActivityMonitorOverviewSample>(Failure);
            var sample = new ActivityMonitorOverviewSample(12 + Reads % 5 * 7, Reads % 3, Reads * 10L * 1024 * 1024, 1_000 + Reads * 1_200L);
            Reads++;
            return Task.FromResult(sample);
        }

        public int OwnSessionId { get; set; } = 61;
        public List<ActivityMonitorProcess> Processes { get; } = [];
        public int ProcessReads { get; private set; }
        public List<int> Killed { get; } = [];
        public Exception? KillFailure { get; set; }
        public List<ActivityMonitorWaitSample> Waits { get; } = [];
        public int WaitReads { get; private set; }
        public List<ActivityMonitorDataFileIoSample> DataFileIo { get; } = [];
        public int DataFileIoReads { get; private set; }
        public List<ActivityMonitorExpensiveQuery> RecentExpensiveQueries { get; } = [];
        public int RecentExpensiveQueryReads { get; private set; }
        public List<ActivityMonitorExpensiveQuery> ActiveExpensiveQueries { get; } = [];
        public int ActiveExpensiveQueryReads { get; private set; }
        public Dictionary<string, string> PlansByHexHandle { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Task<int> ReadOwnSessionIdAsync(CancellationToken cancellationToken = default) => Task.FromResult(OwnSessionId);

        public Task<IReadOnlyList<ActivityMonitorProcess>> ReadProcessesAsync(CancellationToken cancellationToken = default)
        {
            ProcessReads++;
            return Task.FromResult(ActivityMonitorProcesses.MarkHeadBlockers(Processes));
        }

        public Task<string> ReadLastBatchAsync(int sessionId, CancellationToken cancellationToken = default) =>
            Task.FromResult(FormattableString.Invariant($"UPDATE dbo.Orders SET Status = 2; -- session {sessionId}"));

        public Task KillAsync(int sessionId, CancellationToken cancellationToken = default)
        {
            if (KillFailure != null)
                return Task.FromException(KillFailure);
            Killed.Add(sessionId);
            Processes.RemoveAll(row => row.SessionId == sessionId);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<ActivityMonitorWaitSample>> ReadResourceWaitsAsync(CancellationToken cancellationToken = default)
        {
            WaitReads++;
            return Task.FromResult<IReadOnlyList<ActivityMonitorWaitSample>>([.. Waits]);
        }

        public Task<IReadOnlyList<ActivityMonitorDataFileIoSample>> ReadDataFileIoAsync(CancellationToken cancellationToken = default)
        {
            DataFileIoReads++;
            return Task.FromResult<IReadOnlyList<ActivityMonitorDataFileIoSample>>([.. DataFileIo]);
        }

        public Task<IReadOnlyList<ActivityMonitorExpensiveQuery>> ReadRecentExpensiveQueriesAsync(CancellationToken cancellationToken = default)
        {
            RecentExpensiveQueryReads++;
            return Task.FromResult<IReadOnlyList<ActivityMonitorExpensiveQuery>>([.. RecentExpensiveQueries]);
        }

        public Task<IReadOnlyList<ActivityMonitorExpensiveQuery>> ReadActiveExpensiveQueriesAsync(CancellationToken cancellationToken = default)
        {
            ActiveExpensiveQueryReads++;
            return Task.FromResult<IReadOnlyList<ActivityMonitorExpensiveQuery>>([.. ActiveExpensiveQueries]);
        }

        public Task<string?> ReadQueryPlanXmlAsync(byte[] planHandle, CancellationToken cancellationToken = default)
        {
            var hex = Convert.ToHexString(planHandle);
            return Task.FromResult(PlansByHexHandle.TryGetValue(hex, out var xml) ? xml : null);
        }

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            return ValueTask.CompletedTask;
        }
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
