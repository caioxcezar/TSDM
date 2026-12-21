using Avalonia;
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

public class QueryStoreUiTests
{
    private static string PlanXml(string table) => $"""
        <ShowPlanXML xmlns="http://schemas.microsoft.com/sqlserver/2004/07/showplan" Version="1.5" Build="16.0.4135">
          <BatchSequence>
            <Batch>
              <Statements>
                <StmtSimple StatementText="SELECT * FROM dbo.{table};" StatementId="1" StatementCompId="1" StatementType="SELECT" StatementSubTreeCost="0.012" StatementEstRows="10">
                  <QueryPlan>
                    <RelOp NodeId="0" PhysicalOp="Clustered Index Scan" LogicalOp="Clustered Index Scan" EstimateRows="10" EstimateCPU="0.002" EstimateIO="0.01" AvgRowSize="32" EstimatedTotalSubtreeCost="0.012">
                      <IndexScan>
                        <Object Database="[Sales]" Schema="[dbo]" Table="[{table}]" Index="[PK_{table}]" />
                      </IndexScan>
                    </RelOp>
                  </QueryPlan>
                </StmtSimple>
              </Statements>
            </Batch>
          </BatchSequence>
        </ShowPlanXML>
        """;

    [AvaloniaFact]
    public async Task P2015_1_6_QueryStoreFolderShowsOnlyUnderDatabasesWithQueryStoreOn()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var session = new QueryStoreServerSession();
            var (sales, archive) = await ConnectAsync(window, session);

            await window.Explorer.ExpandNodeAsync(archive);
            Assert.DoesNotContain(archive.Children, node => node.FolderKind == ObjectExplorerFolderKind.QueryStore);

            var folder = await ExpandQueryStoreAsync(window, sales);
            Assert.Equal(4, sales.Children.IndexOf(folder));
            Assert.Equal("Query Store", folder.Text);
            Assert.Equal(QueryStore.Reports.Count, folder.Children.Count);
            Assert.All(folder.Children, node => Assert.Equal("report", node.IconKey));

            // P2-015 §6: the report node's bold Open runs only for the reports that have shipped.
            var explorerView = window.GetVisualDescendants().OfType<ObjectExplorerView>().Single();
            foreach (var node in folder.Children)
            {
                window.Explorer.SelectedNode = node;
                window.Commands.Refresh();
                var open = Assert.Single(explorerView.BuildNodeContextMenuItems(node).OfType<MenuItem>());
                Assert.Equal("Open", open.Header);
                Assert.Equal(node.Text is "Top Resource Consuming Queries" or "Regressed Queries",
                    open.Command!.CanExecute(open.CommandParameter));
            }

            // Enabling Query Store and refreshing the database shows the folder (P2-015 §4).
            session.QueryStoreDatabases.Add("Archive");
            await window.Explorer.RefreshNodeAsync(archive);
            Assert.Single(archive.Children, node => node.FolderKind == ObjectExplorerFolderKind.QueryStore);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task P2015_2_TopResourceConsumingQueriesShowsBarChartPlanSummaryAndSelectedPlan()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var session = new QueryStoreServerSession();
            var view = await OpenReportAsync(window, session);

            Assert.Equal("Top Resource Consuming Queries [Sales]", FindTab(window, view).Title);
            Assert.Equal([42L, 7L, 3L], view.Chart.Bars.Select(bar => bar.QueryId));
            Assert.True(view.Chart.IsVisible);
            Assert.Equal(0, view.Chart.SelectedIndex);
            Assert.Equal(42, view.SelectedQuery?.QueryId);
            Assert.Equal("Plan summary for query 42", Text(view, "QueryStorePlanSummaryHeader"));
            Assert.Equal(3, view.PlanChart.Points.Count);
            Assert.Equal(["Plan 100 (forced ✔)", "Plan 101"], PlanListTexts(view));
            // The most recently used plan is shown in the graphical plan viewer.
            Assert.Equal(101, view.SelectedPlanId);
            Assert.Equal("Plan 101", Text(view, "QueryStorePlanHeader"));
            Assert.Equal("SELECT * FROM dbo.Orders101;", view.PlanView.Plan?.Statements[0].Text);
            Assert.NotEmpty(view.PlanView.GetVisualDescendants().OfType<ExecutionPlanOperatorIconImage>());

            // Selecting a plan in the summary shows that plan.
            view.PlanList.SelectedIndex = 0;
            Update(window);
            Assert.Equal(100, view.SelectedPlanId);
            Assert.Equal("Plan 100 (forced ✔)", Text(view, "QueryStorePlanHeader"));
            Assert.Equal("SELECT * FROM dbo.Orders100;", view.PlanView.Plan?.Statements[0].Text);

            // Clicking the second bar loads that query's plan summary and plan.
            var chart = view.Chart;
            var point = chart.TranslatePoint(new Point(chart.Bounds.Width / 3 * 1.5, chart.Bounds.Height / 2), window)!.Value;
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
            Update(window);
            Assert.Equal(7, view.SelectedQuery?.QueryId);
            Assert.Equal(1, view.Grid.SelectedIndex);
            Assert.Equal("Plan summary for query 7", Text(view, "QueryStorePlanSummaryHeader"));
            Assert.Equal(["Plan 70"], PlanListTexts(view));
            Assert.Equal("SELECT * FROM dbo.Orders70;", view.PlanView.Plan?.Statements[0].Text);

            // P2-015 §5 Grid/chart toggle: the grid lists the same queries with the same selection.
            view.ViewToggle.IsChecked = true;
            Update(window);
            Assert.False(view.Chart.IsVisible);
            Assert.True(view.Grid.IsVisible);
            Assert.Equal("Chart", view.ViewToggle.Content);
            Assert.Equal(3, view.Grid.ItemCount);
            view.Grid.SelectedIndex = 2;
            Update(window);
            Assert.Equal(3, view.SelectedQuery?.QueryId);
            Assert.Equal(2, view.Chart.SelectedIndex);
            view.ViewToggle.IsChecked = false;
            Update(window);

            // Opening the report again activates the existing tab.
            window.Explorer.SelectedNode = FindTopResourceNode(window);
            window.Commands[QueryStore.OpenReportCommandName].Execute(null);
            Update(window);
            Assert.Single(window.GetVisualDescendants().OfType<QueryStoreReportView>());

            var captureDir = Environment.GetEnvironmentVariable("TSDM_CAPTURE_DIR");
            if (!string.IsNullOrWhiteSpace(captureDir))
            {
                view.Grid.SelectedIndex = 0;
                Update(window);
                Capture(window, captureDir, "P-41");
            }
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task P2015_3_ChangingMetricAndStatisticReloadsTheChart()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var session = new QueryStoreServerSession();
            var view = await OpenReportAsync(window, session);
            var source = session.Source;
            Assert.Equal(("Duration", QueryStoreStatistic.Total), Last(source));

            view.MetricBox.SelectedIndex = QueryStore.Metrics.ToList().FindIndex(metric => metric.Key == "CpuTime");
            Update(window);
            Assert.Equal(("CpuTime", QueryStoreStatistic.Total), Last(source));
            Assert.Equal(source.TopFor("CpuTime", QueryStoreStatistic.Total), view.Chart.Bars.Select(bar => bar.Value));
            Assert.Contains("CPU Time (ms), Total", Text(view, "QueryStoreTopHeader"), StringComparison.Ordinal);
            // The plan summary follows the metric, too.
            Assert.Equal("CpuTime", source.PlanSummaryRequests[^1].Metric.Key);

            view.StatisticBox.SelectedIndex = QueryStore.Statistics.ToList().IndexOf(QueryStoreStatistic.Avg);
            Update(window);
            Assert.Equal(("CpuTime", QueryStoreStatistic.Avg), Last(source));
            Assert.Equal(source.TopFor("CpuTime", QueryStoreStatistic.Avg), view.Chart.Bars.Select(bar => bar.Value));
            Assert.Contains("CPU Time (ms), Avg", Text(view, "QueryStoreTopHeader"), StringComparison.Ordinal);

            // F5 in the report and the Refresh button reload with the same settings.
            var runs = source.TopRequests.Count;
            view.RefreshButton.Focus();
            window.KeyPress(Key.F5, RawInputModifiers.None, PhysicalKey.F5, null);
            Update(window);
            Assert.Equal(runs + 1, source.TopRequests.Count);
            view.RefreshButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Update(window);
            Assert.Equal(runs + 2, source.TopRequests.Count);
            Assert.Equal(("CpuTime", QueryStoreStatistic.Avg), Last(source));

            // Configure: interval, Top n and minimum plan count feed the next run.
            view.IntervalBox!.SelectedIndex = QueryStore.Intervals.Count - 1;
            view.TopCountBox!.Value = 10;
            view.MinPlanCountBox!.Value = 2;
            view.ApplyConfigureButton!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Update(window);
            var configured = source.TopRequests[^1];
            Assert.Equal(QueryStore.Intervals[^1], configured.Interval);
            Assert.Equal(10, configured.TopCount);
            Assert.Equal(2, configured.MinPlanCount);
            Assert.StartsWith("Top 10 resource consumers", Text(view, "QueryStoreTopHeader"), StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task P2015_5_ViewQueryTextOpensTheTextInANewEditor()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var session = new QueryStoreServerSession();
            var view = await OpenReportAsync(window, session);
            Assert.Empty(window.GetVisualDescendants().OfType<QueryDocumentView>());

            view.ViewQueryTextButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Update(window);

            Assert.Equal("Sales", session.QueryDatabases.Single());
            var editor = Assert.Single(window.GetVisualDescendants().OfType<QueryDocumentView>());
            Assert.Equal("SELECT * FROM dbo.Orders WHERE id = @id;", editor.Editor.Text);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task P2015_7_2_ReadFailureShowsTheServerErrorInTheReport()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var session = new QueryStoreServerSession { Source = { TopError = new InvalidOperationException("Query Store is read-only.") } };
            var view = await OpenReportAsync(window, session);

            Assert.True(view.Status.IsVisible);
            Assert.Equal("The report could not be loaded: Query Store is read-only.", view.Status.Text);
            Assert.False(view.LoadingPanel.IsVisible);
            Assert.False(view.ViewQueryTextButton.IsEnabled);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task P2015_4_ForcePlanMarksThePlanForcedAndUnforceReversesIt()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var session = new QueryStoreServerSession();
            var view = await OpenReportAsync(window, session);
            var source = session.Source;
            var confirmations = new List<(bool Force, long QueryId, long PlanId)>();
            var answer = false;
            view.ConfirmPlanForcing = (force, queryId, planId) =>
            {
                confirmations.Add((force, queryId, planId));
                return Task.FromResult(answer);
            };

            // Plan 101 of query 42 is selected and not forced.
            Assert.Equal(101, view.SelectedPlanId);
            Assert.True(view.ForcePlanButton.IsEnabled);
            Assert.False(view.UnforcePlanButton.IsEnabled);

            // Declining the confirmation leaves Query Store unchanged.
            Click(window, view.ForcePlanButton);
            Assert.Equal([(true, 42L, 101L)], confirmations);
            Assert.Empty(source.ForcingRequests);
            Assert.Equal(["Plan 100 (forced ✔)", "Plan 101"], PlanListTexts(view));

            // Force Plan writes, then reloads the plan state from Query Store: only one plan per query is forced.
            answer = true;
            var summaries = source.PlanSummaryRequests.Count;
            Click(window, view.ForcePlanButton);
            Assert.Equal([(42L, 101L, true)], source.ForcingRequests);
            Assert.Equal(summaries + 1, source.PlanSummaryRequests.Count);
            Assert.Equal(["Plan 100", "Plan 101 (forced ✔)"], PlanListTexts(view));
            Assert.Equal(101, view.SelectedPlanId);
            Assert.Equal("Plan 101 (forced ✔)", Text(view, "QueryStorePlanHeader"));
            Assert.Contains(view.PlanChart.Points, point => point.PlanId == 101 && point.IsForced);
            Assert.False(view.ForcePlanButton.IsEnabled);
            Assert.True(view.UnforcePlanButton.IsEnabled);
            Assert.False(view.Status.IsVisible);

            // Unforce Plan reverses it.
            Click(window, view.UnforcePlanButton);
            Assert.Equal((false, 42L, 101L), confirmations[^1]);
            Assert.Equal((42L, 101L, false), source.ForcingRequests[^1]);
            Assert.Equal(["Plan 100", "Plan 101"], PlanListTexts(view));
            Assert.Equal("Plan 101", Text(view, "QueryStorePlanHeader"));
            Assert.True(view.ForcePlanButton.IsEnabled);
            Assert.False(view.UnforcePlanButton.IsEnabled);

            // Another query's plan is forced for that query.
            view.Grid.SelectedIndex = 1;
            Update(window);
            Click(window, view.ForcePlanButton);
            Assert.Equal((7L, 70L, true), source.ForcingRequests[^1]);
            Assert.Equal(["Plan 70 (forced ✔)"], PlanListTexts(view));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task P2015_4_ForcePlanAsksForConfirmationInADialog()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var session = new QueryStoreServerSession();
            var view = await OpenReportAsync(window, session);

            view.ForcePlanButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await WaitUntilAsync(window, () => window.OwnedWindows.Count == 1);
            var dialog = Assert.Single(window.OwnedWindows);
            Assert.Equal("Force Plan", dialog.Title);
            Assert.Contains(dialog.GetVisualDescendants().OfType<TextBlock>(),
                text => text.Text == "Do you want to force plan 101 for query 42?");
            var yes = dialog.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "QueryStoreConfirmPlanForcing");
            Assert.Equal("Yes", yes.Content);
            yes.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await WaitUntilAsync(window, () => window.OwnedWindows.Count == 0 && session.Source.ForcingRequests.Count == 1);
            Update(window);
            Assert.Equal([(42L, 101L, true)], session.Source.ForcingRequests);
            Assert.Equal(["Plan 100", "Plan 101 (forced ✔)"], PlanListTexts(view));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task P2015_7_3_ForcePlanFailureShowsTheServerError()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var session = new QueryStoreServerSession
            {
                Source = { ForcingError = new InvalidOperationException("Plan forcing is not supported for this plan.") }
            };
            var view = await OpenReportAsync(window, session);
            view.ConfirmPlanForcing = (_, _, _) => Task.FromResult(true);
            var summaries = session.Source.PlanSummaryRequests.Count;

            Click(window, view.ForcePlanButton);

            Assert.True(view.Status.IsVisible);
            Assert.Equal("The plan could not be forced: Plan forcing is not supported for this plan.", view.Status.Text);
            Assert.Equal(summaries, session.Source.PlanSummaryRequests.Count);
            Assert.Equal(["Plan 100 (forced ✔)", "Plan 101"], PlanListTexts(view));
            Assert.False(view.LoadingPanel.IsVisible);
            Assert.True(view.ForcePlanButton.IsEnabled);

            // Unforce failures name the action that failed.
            view.PlanList.SelectedIndex = 0;
            Update(window);
            Click(window, view.UnforcePlanButton);
            Assert.Equal("The plan could not be unforced: Plan forcing is not supported for this plan.", view.Status.Text);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task P2015_5_RegressedQueriesComparesRecentWithHistoryAndForcesPlans()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var session = new QueryStoreServerSession();
            var view = await OpenReportAsync(window, session, "Regressed Queries");
            var source = session.Source;

            Assert.Equal("Regressed Queries [Sales]", FindTab(window, view).Title);
            Assert.Equal("Top 25 regressed queries: Duration (ms), Total", Text(view, "QueryStoreTopHeader"));
            var request = source.TopRequests[^1];
            Assert.Equal(QueryStoreReportKind.RegressedQueries, request.Kind);
            Assert.Equal("LastHour", request.Interval.Key);
            Assert.Equal("LastWeek", request.HistoryInterval?.Key);
            // The plan summary spans the whole compared time.
            Assert.Equal(7 * 24 * 60, source.PlanSummaryRequests[^1].PlanSummaryMinutes);
            Assert.Equal([42L, 7L, 3L], view.Chart.Bars.Select(bar => bar.QueryId));

            // The grid shows the regression with the recent and history statistics.
            view.ViewToggle.IsChecked = true;
            Update(window);
            var header = view.GridHeaderRow.GetVisualDescendants().OfType<TextBlock>().Select(text => text.Text ?? string.Empty).ToArray();
            Assert.Equal(["Query Id", "Object", "Regression", "Recent", "History", "Executions", "Plans"], header);
            var firstRow = view.Grid.GetVisualDescendants().OfType<ListBoxItem>().First()
                .GetVisualDescendants().OfType<TextBlock>().Select(text => text.Text ?? string.Empty).ToArray();
            Assert.Equal(["42", "dbo.GetOrders", "330", "400", "70", "120", "2"], firstRow);

            // Configure: Recent and History; History offers only longer presets and follows a longer Recent.
            Assert.Equal("Recent:", view.IntervalBox!.GetValue(Avalonia.Automation.AutomationProperties.NameProperty));
            Assert.Equal(QueryStore.Intervals.Count - 1, view.IntervalBox.ItemCount);
            Assert.Equal("LastWeek", SelectedInterval(view.HistoryIntervalBox!)?.Key);
            view.IntervalBox.SelectedIndex = QueryStore.Intervals.ToList().FindIndex(interval => interval.Key == "LastWeek");
            Update(window);
            Assert.Equal(["LastMonth"], view.HistoryIntervalBox!.Items.OfType<ComboBoxItem>()
                .Select(item => ((QueryStoreInterval)item.Tag!).Key));
            Assert.Equal("LastMonth", SelectedInterval(view.HistoryIntervalBox)?.Key);
            view.ApplyConfigureButton!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Update(window);
            request = source.TopRequests[^1];
            Assert.Equal("LastWeek", request.Interval.Key);
            Assert.Equal("LastMonth", request.HistoryInterval?.Key);

            // Force Plan works the same as in Top Resource Consuming Queries.
            view.ConfirmPlanForcing = (_, _, _) => Task.FromResult(true);
            Click(window, view.ForcePlanButton);
            Assert.Equal([(42L, 101L, true)], source.ForcingRequests);
            Assert.Equal(["Plan 100", "Plan 101 (forced ✔)"], PlanListTexts(view));

            var captureDir = Environment.GetEnvironmentVariable("TSDM_CAPTURE_DIR");
            if (!string.IsNullOrWhiteSpace(captureDir))
            {
                view.ViewToggle.IsChecked = false;
                Update(window);
                Capture(window, captureDir, "P-42");
            }
        }
        finally
        {
            window.Close();
        }
    }

    private static QueryStoreInterval? SelectedInterval(ComboBox box) =>
        (box.SelectedItem as ComboBoxItem)?.Tag as QueryStoreInterval;

    private static void Click(MainWindow window, Button button)
    {
        Assert.True(button.IsEnabled);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Update(window);
    }

    private static async Task WaitUntilAsync(MainWindow window, Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++)
        {
            Update(window);
            await Task.Delay(10);
        }
        Assert.True(condition());
    }

    private static (string, QueryStoreStatistic) Last(FakeQueryStoreSource source) =>
        (source.TopRequests[^1].Metric.Key, source.TopRequests[^1].Statistic);

    private static string[] PlanListTexts(QueryStoreReportView view) =>
        view.PlanList.GetVisualDescendants().OfType<TextBlock>().Select(text => text.Text ?? string.Empty).ToArray();

    private static string? Text(QueryStoreReportView view, string name) =>
        view.GetVisualDescendants().OfType<TextBlock>().Single(text => text.Name == name).Text;

    private static ObjectExplorerNode FindTopResourceNode(MainWindow window)
    {
        var root = window.Explorer.Roots.Single();
        var databases = root.Children.Single(node => node.FolderKind == ObjectExplorerFolderKind.Databases);
        var sales = databases.Children.Single(node => node.DatabaseName == "Sales");
        var folder = sales.Children.Single(node => node.FolderKind == ObjectExplorerFolderKind.QueryStore);
        return folder.Children.Single(node => node.Text == "Top Resource Consuming Queries");
    }

    private static async Task<QueryStoreReportView> OpenReportAsync(MainWindow window, QueryStoreServerSession session,
        string report = "Top Resource Consuming Queries")
    {
        var (sales, _) = await ConnectAsync(window, session);
        var folder = await ExpandQueryStoreAsync(window, sales);
        window.Explorer.SelectedNode = folder.Children.Single(node => node.Text == report);
        window.Commands.Refresh();
        var command = window.Commands[QueryStore.OpenReportCommandName];
        Assert.True(command.CanExecute(null));
        command.Execute(null);
        Update(window);
        return Assert.Single(window.GetVisualDescendants().OfType<QueryStoreReportView>());
    }

    private static async Task<ObjectExplorerNode> ExpandQueryStoreAsync(MainWindow window, ObjectExplorerNode database)
    {
        await window.Explorer.ExpandNodeAsync(database);
        var folder = Assert.Single(database.Children, node => node.FolderKind == ObjectExplorerFolderKind.QueryStore);
        await window.Explorer.ExpandNodeAsync(folder);
        Update(window);
        return folder;
    }

    private static async Task<(ObjectExplorerNode Sales, ObjectExplorerNode Archive)> ConnectAsync(MainWindow window,
        QueryStoreServerSession session)
    {
        var language = ((DesktopApp)Application.Current!).Language;
        var (root, _) = window.Explorer.ConnectServer(session, key => language[key], language["ObjectExplorerServerNode"]);
        Update(window);
        var databases = root.Children.Single(node => node.FolderKind == ObjectExplorerFolderKind.Databases);
        await window.Explorer.ExpandNodeAsync(databases);
        Update(window);
        return (databases.Children.Single(node => node.DatabaseName == "Sales"),
            databases.Children.Single(node => node.DatabaseName == "Archive"));
    }

    private static Document FindTab(MainWindow window, QueryStoreReportView view)
    {
        var host = window.GetVisualDescendants().OfType<DockControl>().First();
        var factory = (ShellDockFactory)host.Factory!;
        return Assert.IsType<Document>(Assert.Single(factory.GetOpenDocuments((IRootDock)host.Layout!), doc => doc.Content == view));
    }

    private static void Capture(MainWindow window, string captureDir, string prefix)
    {
        Directory.CreateDirectory(captureDir);
        window.Width = 1200;
        window.Height = 760;
        foreach (var (variant, suffix) in new[] { (ThemeVariant.Light, "light"), (ThemeVariant.Dark, "dark") })
        {
            window.RequestedThemeVariant = variant;
            Update(window);
            Update(window);
            using var bitmap = new RenderTargetBitmap(new PixelSize(1200, 760), new Vector(96, 96));
            bitmap.Render(window);
            bitmap.Save(Path.Combine(captureDir, $"{prefix}-{suffix}.png"), new PngBitmapEncoderOptions());
        }
    }

    private static void Update(MainWindow window)
    {
        for (var i = 0; i < 3; i++)
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
        }
        Dispatcher.UIThread.RunJobs();
    }

    private sealed class FakeQueryStoreSource : IQueryStoreReportSource
    {
        public List<QueryStoreReportOptions> TopRequests { get; } = [];
        public List<QueryStoreReportOptions> PlanSummaryRequests { get; } = [];
        public List<(long QueryId, long PlanId, bool Force)> ForcingRequests { get; } = [];
        public Exception? TopError { get; set; }
        public Exception? ForcingError { get; set; }

        // Query Store keeps at most one forced plan per query.
        private readonly Dictionary<long, long> _forced = new() { [42] = 100 };

        public double[] TopFor(string metric, QueryStoreStatistic statistic)
        {
            var factor = (QueryStore.Metrics.ToList().FindIndex(m => m.Key == metric) + 1) * 10 + (int)statistic;
            return [3.0 * factor, 2.0 * factor, 1.0 * factor];
        }

        public Task<IReadOnlyList<QueryStoreTopQuery>> LoadTopQueriesAsync(QueryStoreReportOptions options, CancellationToken cancellationToken)
        {
            TopRequests.Add(options);
            if (TopError != null)
                throw TopError;
            var values = TopFor(options.Metric.Key, options.Statistic);
            if (options.ComparesHistory)
            {
                return Task.FromResult<IReadOnlyList<QueryStoreTopQuery>>(
                [
                    new(42, 330, 120, 2, "dbo.GetOrders", 400, 70),
                    new(7, 220, 40, 1, null, 300, 80),
                    new(3, 30, 5, 1, null, 100, 70)
                ]);
            }
            return Task.FromResult<IReadOnlyList<QueryStoreTopQuery>>(
            [
                new(42, values[0], 120, 2, "dbo.GetOrders"),
                new(7, values[1], 40, 1, null),
                new(3, values[2], 5, 1, null)
            ]);
        }

        public Task<IReadOnlyList<QueryStorePlanPoint>> LoadPlanSummaryAsync(long queryId, QueryStoreReportOptions options,
            CancellationToken cancellationToken)
        {
            PlanSummaryRequests.Add(options);
            var start = new DateTimeOffset(2026, 12, 21, 10, 0, 0, TimeSpan.Zero);
            var forced = _forced.GetValueOrDefault(queryId, -1);
            IReadOnlyList<QueryStorePlanPoint> points = queryId == 42
                ?
                [
                    new(100, start, 5, 10, forced == 100),
                    new(101, start, 9, 4, forced == 101),
                    new(101, start.AddHours(1), 7, 3, forced == 101)
                ]
                : [new(queryId * 10, start, 3, 2, forced == queryId * 10)];
            return Task.FromResult(points);
        }

        public Task ForcePlanAsync(long queryId, long planId, CancellationToken cancellationToken)
        {
            ForcingRequests.Add((queryId, planId, true));
            if (ForcingError != null)
                throw ForcingError;
            _forced[queryId] = planId;
            return Task.CompletedTask;
        }

        public Task UnforcePlanAsync(long queryId, long planId, CancellationToken cancellationToken)
        {
            ForcingRequests.Add((queryId, planId, false));
            if (ForcingError != null)
                throw ForcingError;
            if (_forced.GetValueOrDefault(queryId, -1) == planId)
                _forced.Remove(queryId);
            return Task.CompletedTask;
        }

        public Task<string?> LoadPlanXmlAsync(long planId, CancellationToken cancellationToken) =>
            Task.FromResult<string?>(PlanXml("Orders" + planId));

        public Task<string?> LoadQueryTextAsync(long queryId, CancellationToken cancellationToken) =>
            Task.FromResult<string?>("SELECT * FROM dbo.Orders WHERE id = @id;");
    }

    private sealed class QueryStoreServerSession : IServerSession
    {
        public ConnectionProfile Profile { get; } = new("srv01", "sa");
        public ServerFacts Facts { get; } = new("srv01", "16.0.4135", "sa", Database: "master");
        public HashSet<string> QueryStoreDatabases { get; } = new(StringComparer.Ordinal) { "Sales" };
        public FakeQueryStoreSource Source { get; } = new();
        public List<string> QueryDatabases { get; } = [];

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) => Task.FromResult(Facts);

        public Task LoadChildrenAsync(ObjectExplorerNode node, Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default)
        {
            var children = node.FolderKind switch
            {
                ObjectExplorerFolderKind.Databases =>
                [
                    ObjectExplorerDatabases.CreateDatabaseNode(new DatabaseCatalogEntry("Archive", 6, "ONLINE", false, "MULTI_USER")),
                    ObjectExplorerDatabases.CreateDatabaseNode(new DatabaseCatalogEntry("Sales", 5, "ONLINE", false, "MULTI_USER"))
                ],
                ObjectExplorerFolderKind.Database => ObjectExplorerDatabases.CreateDatabaseChildFolders(node.DatabaseName!,
                    QueryStoreDatabases.Contains(node.DatabaseName!)),
                ObjectExplorerFolderKind.QueryStore => QueryStore.CreateReportNodes(node.DatabaseName!),
                _ => (IReadOnlyList<ObjectExplorerNodeDescriptor>)[]
            };
            foreach (var child in children)
                onChild(child);
            return Task.CompletedTask;
        }

        public IQueryStoreReportSource OpenQueryStoreReportSource(string databaseName)
        {
            Assert.Equal("Sales", databaseName);
            return Source;
        }

        public Task<IQuerySession> OpenQuerySessionAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IQuerySession> OpenQuerySessionAsync(string database, CancellationToken cancellationToken = default)
        {
            QueryDatabases.Add(database);
            return Task.FromResult<IQuerySession>(new FakeQuerySession(database));
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class FakeQuerySession(string database) : IQuerySession
    {
        public string Server => "srv01";
        public string Login => "sa";
        public int Spid => 61;
        public string Database { get; private set; } = database;

        public Task<IQuerySession> OpenSiblingAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IQuerySession>(new FakeQuerySession(Database));

        public Task<IReadOnlyList<string>> ListDatabasesAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<string>>([Database]);

        public Task ChangeDatabaseAsync(string target, CancellationToken cancellationToken = default)
        {
            Database = target;
            return Task.CompletedTask;
        }

        public Task<BatchResult> ExecuteAsync(string sql, Action<BatchEvent> receive, CancellationToken cancellationToken = default)
        {
            receive(new BatchEvent.BatchEnd(true));
            return Task.FromResult(new BatchResult(BatchOutcome.Succeeded, true));
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
