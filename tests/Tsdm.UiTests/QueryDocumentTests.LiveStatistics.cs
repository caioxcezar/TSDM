using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

public partial class QueryDocumentTests
{
    private const string LiveStatementKey = "0x05:0:-1";

    /// <summary>Returns <see cref="Current"/> on every sample and records the sessions it sampled.</summary>
    private sealed class ScriptedLiveSource : ILiveQueryStatisticsSource
    {
        private volatile LiveQuerySample? _current;
        private int _samples;

        public LiveQuerySample? Current { get => _current; set => _current = value; }
        public Exception? Error { get; init; }
        public int SampledSession { get; private set; }
        public int Samples => Volatile.Read(ref _samples);
        public bool Disposed { get; private set; }

        public Task<LiveQuerySample?> SampleAsync(int sessionId, CancellationToken cancellationToken = default)
        {
            SampledSession = sessionId;
            Interlocked.Increment(ref _samples);
            return Error is { } error ? Task.FromException<LiveQuerySample?>(error) : Task.FromResult(Current);
        }

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            return ValueTask.CompletedTask;
        }
    }

    private static LiveQuerySample LiveScan(long scanRows, bool scanDone, long elapsed) => new(LiveStatementKey,
        ScanPlan("SELECT CustomerId, Day FROM Customers;", actualRows: null),
        [
            new LiveOperatorCounters(0, scanRows, 2, elapsed, elapsed, Started: true, Completed: false),
            new LiveOperatorCounters(1, scanRows, 2, elapsed, elapsed, Started: true, Completed: scanDone)
        ]);

    private static Dictionary<int, Border> LiveNodes(ResultsPane pane) =>
        pane.LiveStatistics.GetLogicalDescendants().OfType<Border>()
            .Where(node => node.Tag is ExecutionPlanOperator)
            .ToDictionary(node => ((ExecutionPlanOperator)node.Tag!).NodeId);

    private static ExecutionPlanArrows LiveArrows(ResultsPane pane) =>
        Assert.Single(pane.LiveStatistics.GetLogicalDescendants().OfType<ExecutionPlanArrows>());

    private static string[] NodeLines(Border node) =>
        [.. node.GetLogicalDescendants().OfType<TextBlock>().Select(text => text.Text ?? string.Empty)];

    /// <summary>A session whose single batch returns two rows and then waits for <paramref name="release"/>.</summary>
    private static FakeQuerySession BlockingLiveSession(TaskCompletionSource release, ScriptedLiveSource source) => new()
    {
        Spid = 61,
        PlanFor = sql => ScanPlan(sql.Trim(), actualRows: "2"),
        LiveSource = () => source,
        RunBatch = async (receive, token) =>
        {
            await SelectTwoCustomers(receive);
            await release.Task.WaitAsync(token);
            receive(new BatchEvent.BatchEnd(true));
            return new BatchResult(BatchOutcome.Succeeded, true);
        }
    };

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task P2001_7_3_LiveStatisticsShowsProgressWhileRunningThenTheActualPlan(bool dark)
    {
        using var paths = new TemporaryMessageSettings();
        var app = Assert.IsType<DesktopApp>(Application.Current);
        var original = app.SelectedTheme;
        app.SelectTheme(dark ? ThemeVariant.Dark : ThemeVariant.Light);
        var release = new TaskCompletionSource();
        var source = new ScriptedLiveSource { Current = LiveScan(1, scanDone: false, elapsed: 120) };
        var session = BlockingLiveSession(release, source);
        var window = new MainWindow(settings: paths.Store)
        {
            Width = 1200,
            Height = 820,
            ServerConnection = _ => Task.FromResult<IQuerySession>(session)
        };
        window.Show();
        Task? running = null;
        try
        {
            var tab = OpenSelect(window);
            var view = Assert.IsType<QueryDocumentView>(tab.Content);
            var document = State(tab);
            document.LiveStatisticsPollInterval = TimeSpan.FromMilliseconds(10);
            var pane = view.ResultsPane;

            // The menu item, toolbar button and editor context menu show the per-editor toggle.
            var include = FindQueryAction(window, "LiveStatistics");
            var toolbar = Assert.Single(window.GetVisualDescendants().OfType<ToggleButton>(),
                button => button.Name == "LiveStatistics");
            Assert.False(include.IsChecked);
            Invoke(include);
            Update(window);
            Assert.True(document.IsToggled("LiveStatistics"));
            Assert.True(include.IsChecked);
            Assert.True(toolbar.IsChecked);
            Assert.True(Assert.Single(view.Editor.ContextMenu!.Items.OfType<MenuItem>(),
                item => item.Name == "LiveStatistics").IsChecked);

            running = document.ExecuteAsync();
            await WaitUntilAsync(window, () => pane.LiveStatisticsTab.IsVisible);

            // The plan appears while the query runs, and its tab becomes active.
            Assert.True(document.IsExecuting);
            Assert.Equal(61, source.SampledSession);
            Assert.Same(pane.LiveStatisticsTab, pane.Tabs.SelectedItem);
            Assert.Equal("Live Query Statistics", AutomationProperties.GetName(pane.LiveStatisticsTab));
            Assert.True(pane.LiveStatistics.Plan!.IsLive);
            var nodes = LiveNodes(pane);
            Assert.Equal(["Clustered Index Scan", "[Customers].[PK_Customers]", "0.120 s", "1 of 2 (50%)"], NodeLines(nodes[1]));
            Assert.Equal("Clustered Index Scan  ·  [Customers].[PK_Customers]  ·  Cost: 60 %  ·  Estimated rows: 2  ·  "
                + "Actual rows: 1  ·  Elapsed: 0.120 s  ·  Progress: 50%  ·  Running", AutomationProperties.GetName(nodes[1]));
            var arrows = LiveArrows(pane);
            Assert.True(ExecutionPlanArrows.IsDashed(Assert.Single(arrows.Layout.Edges)));
            Assert.True(arrows.IsDashAnimationRunning);
            var offset = arrows.DashOffset;
            await WaitUntilAsync(window, () => arrows.DashOffset != offset);

            // Results arriving during the run leave the live tab selected.
            Assert.True(pane.ResultsTab.IsVisible);
            Assert.Same(pane.LiveStatisticsTab, pane.Tabs.SelectedItem);

            if (Environment.GetEnvironmentVariable("TSDM_CAPTURE_P07_DIR") is { Length: > 0 } directory)
            {
                view.RowDefinitions[Grid.GetRow(pane)].Height = new GridLength(420);
                Update(window);
                Directory.CreateDirectory(directory);
                using var bitmap = new RenderTargetBitmap(PixelSize.FromSize(window.ClientSize, 1), new Vector(96, 96));
                bitmap.Render(window);
                bitmap.Save(Path.Combine(directory, dark ? "P-07-live-dark.png" : "P-07-live-light.png"),
                    new PngBitmapEncoderOptions());
            }

            // Selecting an operator survives later samples, which refresh its counters and the Properties window.
            var scan = LiveNodes(pane)[1];
            var scanCenter = scan.TranslatePoint(new Point(scan.Bounds.Width / 2, scan.Bounds.Height / 2), window)!.Value;
            window.MouseDown(scanCenter, MouseButton.Left);
            window.MouseUp(scanCenter, MouseButton.Left);
            Update(window);
            Assert.Equal(1, pane.SelectedPlanOperator!.NodeId);
            pane.LiveStatistics.ContextMenu!.Items.OfType<MenuItem>().Single(item => item.Name == "ExecutionPlanProperties")
                .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
            Update(window);
            var properties = Assert.Single(window.GetVisualDescendants().OfType<PropertyGrid>());
            Assert.Equal("Clustered Index Scan", Values(properties)["PhysicalOperation"]);
            Assert.Equal("1", Values(properties)["ActualRows"]);
            pane.LiveStatistics.SetZoom(0.75);
            source.Current = LiveScan(2, scanDone: true, elapsed: 1500);
            await WaitUntilAsync(window, () => pane.SelectedPlanOperator?.ActualRows == 2);
            Update(window);
            Assert.Equal(1, pane.SelectedPlanOperator!.NodeId);
            Assert.Equal("2", Values(properties)["ActualRows"]);
            Assert.Equal(0.75, pane.LiveStatistics.Zoom);
            Assert.Equal(["Clustered Index Scan", "[Customers].[PK_Customers]", "1.500 s", "2 of 2 (100%)"],
                NodeLines(LiveNodes(pane)[1]));
            // The scan closed, so its arrow is solid.
            Assert.False(ExecutionPlanArrows.IsDashed(Assert.Single(LiveArrows(pane).Layout.Edges)));
            Assert.Equal(1, session.ActualPlanRuns);
            Assert.False(pane.ExecutionPlanTab.IsVisible);

            release.SetResult();
            await running;
            Update(window);

            // When the query finishes the live tab holds the actual plan; Include Actual Execution Plan is off, so
            // there is no Execution plan tab.
            Assert.True(source.Disposed);
            Assert.False(document.IsExecuting);
            Assert.Equal([pane.ResultsTab, pane.MessagesTab, pane.LiveStatisticsTab],
                pane.Tabs.Items.OfType<TabItem>().Where(item => item.IsVisible));
            Assert.Same(pane.LiveStatisticsTab, pane.Tabs.SelectedItem);
            var final = pane.LiveStatistics.Plan!;
            Assert.False(final.IsLive);
            Assert.True(final.IsActual);
            Assert.EndsWith("Actual rows: 2", AutomationProperties.GetName(LiveNodes(pane)[1]), StringComparison.Ordinal);
            Assert.False(ExecutionPlanArrows.IsDashed(Assert.Single(LiveArrows(pane).Layout.Edges)));
            Assert.False(LiveArrows(pane).IsDashAnimationRunning);
            var samples = source.Samples;
            await Task.Delay(50);
            Assert.Equal(samples, source.Samples);

            // Turning the toggle off runs without live statistics; the next run hides the old tab.
            Invoke(include);
            Assert.False(document.IsToggled("LiveStatistics"));
            await document.ExecuteAsync();
            Update(window);
            Assert.False(pane.LiveStatisticsTab.IsVisible);
            Assert.Equal(1, session.ActualPlanRuns);
            Assert.Same(pane.ResultsTab, pane.Tabs.SelectedItem);
        }
        finally
        {
            release.TrySetResult();
            if (running is not null)
                await running;
            window.Close();
            app.SelectTheme(original);
        }
    }

    [AvaloniaFact]
    public async Task P2001_7_3_WithActualPlanAlsoOnBothTabsShowTheActualPlan()
    {
        using var paths = new TemporaryMessageSettings();
        var release = new TaskCompletionSource();
        var source = new ScriptedLiveSource { Current = LiveScan(1, scanDone: false, elapsed: 10) };
        var session = BlockingLiveSession(release, source);
        var window = new MainWindow(settings: paths.Store)
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(session)
        };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            var document = State(tab);
            document.LiveStatisticsPollInterval = TimeSpan.FromMilliseconds(10);
            var pane = Assert.IsType<QueryDocumentView>(tab.Content).ResultsPane;
            Invoke(FindQueryAction(window, "LiveStatistics"));
            Invoke(FindQueryAction(window, "ActualPlan"));

            var running = document.ExecuteAsync();
            await WaitUntilAsync(window, () => pane.LiveStatisticsTab.IsVisible);
            // Results take the selection back once the user leaves the live tab.
            pane.Tabs.SelectedItem = pane.ResultsTab;
            release.SetResult();
            await running;
            Update(window);

            Assert.Equal(1, session.ActualPlanRuns);
            Assert.Equal([pane.ResultsTab, pane.MessagesTab, pane.ExecutionPlanTab, pane.LiveStatisticsTab],
                pane.Tabs.Items.OfType<TabItem>().Where(item => item.IsVisible));
            Assert.Same(pane.ResultsTab, pane.Tabs.SelectedItem);
            Assert.True(pane.ExecutionPlan.Plan!.IsActual);
            Assert.Same(pane.ExecutionPlan.Plan, pane.LiveStatistics.Plan);
        }
        finally
        {
            release.TrySetResult();
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task P2001_7_3_CanceledRunKeepsTheLastSampleWithStoppedArrows()
    {
        using var paths = new TemporaryMessageSettings();
        var never = new TaskCompletionSource();
        var source = new ScriptedLiveSource { Current = LiveScan(1, scanDone: false, elapsed: 10) };
        var session = BlockingLiveSession(never, source);
        var window = new MainWindow(settings: paths.Store)
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(session)
        };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            var document = State(tab);
            document.LiveStatisticsPollInterval = TimeSpan.FromMilliseconds(10);
            var pane = Assert.IsType<QueryDocumentView>(tab.Content).ResultsPane;
            Invoke(FindQueryAction(window, "LiveStatistics"));

            var running = document.ExecuteAsync();
            await WaitUntilAsync(window, () => pane.LiveStatisticsTab.IsVisible);
            Assert.True(LiveArrows(pane).IsDashAnimationRunning);
            window.Commands["CancelQuery"].Execute(null);
            await running;
            Update(window);

            Assert.True(source.Disposed);
            Assert.True(pane.LiveStatisticsTab.IsVisible);
            var plan = pane.LiveStatistics.Plan!;
            Assert.True(plan.IsLive);
            Assert.All(plan.Statements[0].Root!.Flatten(), item => Assert.True(item.Operator.Live!.Completed));
            Assert.False(ExecutionPlanArrows.IsDashed(Assert.Single(LiveArrows(pane).Layout.Edges)));
            Assert.False(LiveArrows(pane).IsDashAnimationRunning);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task P2001_7_3_SamplingErrorIsReportedOnceAndTheActualPlanStillShows()
    {
        using var paths = new TemporaryMessageSettings();
        var release = new TaskCompletionSource();
        var source = new ScriptedLiveSource { Error = new InvalidOperationException("VIEW SERVER STATE permission was denied.") };
        var session = BlockingLiveSession(release, source);
        var window = new MainWindow(settings: paths.Store)
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(session)
        };
        window.Show();
        try
        {
            var tab = OpenSelect(window);
            var document = State(tab);
            document.LiveStatisticsPollInterval = TimeSpan.FromMilliseconds(10);
            var pane = Assert.IsType<QueryDocumentView>(tab.Content).ResultsPane;
            Invoke(FindQueryAction(window, "LiveStatistics"));

            var running = document.ExecuteAsync();
            await WaitUntilAsync(window, () => pane.MessagesText.Contains("Live query statistics", StringComparison.Ordinal));
            await Task.Delay(50);
            release.SetResult();
            await running;
            Update(window);

            Assert.Equal(1, source.Samples);
            Assert.Single(pane.MessagesText.Split('\n'),
                line => line == "Live query statistics could not be read: VIEW SERVER STATE permission was denied.");
            Assert.True(pane.LiveStatisticsTab.IsVisible);
            Assert.True(pane.LiveStatistics.Plan!.IsActual);
        }
        finally
        {
            release.TrySetResult();
            window.Close();
        }
    }

    [AvaloniaFact]
    public void P2001_7_3_IncludeLiveStatisticsDefaultAppliesPerEditor()
    {
        using var paths = new TemporaryMessageSettings();
        paths.Store.Set(SettingsStore.QueryIncludeLiveQueryStatistics, true);
        var window = new MainWindow(settings: paths.Store);
        window.Show();
        try
        {
            var first = OpenSelect(window);
            Assert.True(FindQueryAction(window, "LiveStatistics").IsChecked);
            var second = OpenSelect(window);
            Invoke(FindQueryAction(window, "LiveStatistics"));
            Assert.False(State(second).IsToggled("LiveStatistics"));
            Assert.True(State(first).IsToggled("LiveStatistics"));
        }
        finally { window.Close(); }
    }
}
