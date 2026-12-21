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

            // P2-015 §6: the report node's bold Open runs only for the report P-41 implements.
            var explorerView = window.GetVisualDescendants().OfType<ObjectExplorerView>().Single();
            foreach (var node in folder.Children)
            {
                window.Explorer.SelectedNode = node;
                window.Commands.Refresh();
                var open = Assert.Single(explorerView.BuildNodeContextMenuItems(node).OfType<MenuItem>());
                Assert.Equal("Open", open.Header);
                Assert.Equal(node.Text == "Top Resource Consuming Queries", open.Command!.CanExecute(open.CommandParameter));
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

    private static async Task<QueryStoreReportView> OpenReportAsync(MainWindow window, QueryStoreServerSession session)
    {
        var (sales, _) = await ConnectAsync(window, session);
        var folder = await ExpandQueryStoreAsync(window, sales);
        window.Explorer.SelectedNode = folder.Children.Single(node => node.Text == "Top Resource Consuming Queries");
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
        public Exception? TopError { get; set; }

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
            IReadOnlyList<QueryStorePlanPoint> points = queryId == 42
                ?
                [
                    new(100, start, 5, 10, true),
                    new(101, start, 9, 4, false),
                    new(101, start.AddHours(1), 7, 3, false)
                ]
                : [new(queryId * 10, start, 3, 2, false)];
            return Task.FromResult(points);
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
