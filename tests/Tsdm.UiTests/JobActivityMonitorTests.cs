using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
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

/// <summary>P2-013 Job Activity Monitor (issue #187).</summary>
public class JobActivityMonitorTests
{
    private static readonly DateTime Monday = new(2026, 11, 16, 2, 0, 0);

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task P2013_9_JobActivityMonitorListsEveryJobWithTheDocumentedColumns(bool dark)
    {
        var (window, session, view) = await OpenAsync(dark);
        try
        {
            Assert.Equal("Job Activity Monitor - srv01", FindTab(window, view).Title);
            Assert.Equal(["Name ▲", "Enabled", "Status", "Last Run Outcome", "Last Run", "Next Run", "Category", "Runnable", "Scheduled"],
                view.GetVisualDescendants().OfType<Button>().Where(button => button.Name!.StartsWith("JobActivityHeader", StringComparison.Ordinal))
                    .Select(button => ((TextBlock)button.Content!).Text));
            Assert.Equal(["Archive", "Nightly", "Reindex"], view.Shown.Select(row => row.Name));
            var nightly = view.Shown[1];
            Assert.Equal(["Nightly", "Yes", "Executing", "Succeeded", Monday.ToString("g", Language.Culture),
                    Monday.AddDays(7).ToString("g", Language.Culture), "Database Maintenance", "Yes", "Yes"],
                AgentJobActivityMonitor.Columns.Select(column => view.Text(nightly, column)));
            var archive = view.Shown[0];
            Assert.Equal(["No", "Idle", "Unknown", "", "", "No", "No"],
                new[] { "Enabled", "Status", "LastRunOutcome", "LastRun", "NextRun", "Runnable", "Scheduled" }
                    .Select(name => view.Text(archive, AgentJobActivityMonitor.Columns.Single(column => column.Name == name))));
            Assert.Equal("No filter applied", view.FilterSummary.Text);
            Assert.StartsWith("3 jobs.", view.Status.Text, StringComparison.Ordinal);
            Capture(window, dark ? "P-37-light-dark.png" : "P-37-light.png");

            // Opening it again activates the same tab.
            OpenFromTree(window);
            Assert.Single(window.GetVisualDescendants().OfType<JobActivityMonitorView>());
            Assert.Equal(1, session.ActivityReads);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task P2013_JobActivitySortsFiltersAndRefreshes()
    {
        var (window, session, view) = await OpenAsync(dark: false);
        try
        {
            view.SortBy(AgentJobActivityMonitor.Columns.Single(column => column.Name == "LastRun"));
            Assert.Equal(["Archive", "Reindex", "Nightly"], view.Shown.Select(row => row.Name));

            view.ShowFilterDialog = dialog =>
            {
                var categories = dialog.Category.Items.OfType<ComboBoxItem>().Select(item => (string)item.Content!).ToList();
                Assert.Equal("(All)", categories[0]);
                Assert.Equal(["Database Maintenance", "[Uncategorized (Local)]"], categories.Skip(1).Order(StringComparer.Ordinal));
                dialog.Enabled.SelectedIndex = 1;
                dialog.Scheduled.SelectedIndex = 1;
                return Task.FromResult<AgentJobActivityFilter?>(dialog.Result());
            };
            view.FilterButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await WaitUntilAsync(window, () => view.Shown.Count == 2);
            Assert.Equal(["Reindex", "Nightly"], view.Shown.Select(row => row.Name));
            Assert.Equal("Filter applied", view.FilterSummary.Text);

            session.Jobs.Add(new("Nightly 2", true, 4, 1, Monday.AddDays(-1), Monday, "Database Maintenance", true, true));
            view.RefreshButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await WaitUntilAsync(window, () => session.ActivityReads == 2 && view.Shown.Count == 3);

            view.ApplyFilter(new AgentJobActivityFilter(Name: "night"));
            Assert.Equal(["Nightly 2", "Nightly"], view.Shown.Select(row => row.Name));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task P2013_JobActivityRowMenuEnablesDisablesAndStarts()
    {
        var (window, session, view) = await OpenAsync(dark: false);
        try
        {
            Assert.True(view.Select("Archive"));
            view.List.ContextMenu!.Open(view.List);
            Update(window);
            var items = view.Menu.Items.OfType<MenuItem>().ToDictionary(item => item.Name!);
            Assert.Equal(["JobActivityStartJob", "JobActivityStopJob", "JobActivityEnable", "JobActivityDisable", "JobActivityRefreshItem",
                "JobActivityViewHistory", "JobActivityProperties"], items.Keys);
            Assert.True(items["JobActivityEnable"].IsEnabled);
            Assert.False(items["JobActivityDisable"].IsEnabled);
            Assert.False(items["JobActivityStopJob"].IsEnabled);
            view.List.ContextMenu.Close();

            items["JobActivityEnable"].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await WaitUntilAsync(window, () => session.EnabledChanges.Count == 1 && view.Shown.Single(row => row.Name == "Archive").Enabled);
            Assert.Equal(("Archive", true), session.EnabledChanges[0]);

            Assert.True(view.Select("Nightly"));
            Assert.True(items["JobActivityStopJob"].IsEnabled);
            items["JobActivityStartJob"].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<AgentJobProgressDialog>().Any());
            await WaitUntilAsync(window, () => session.Starts.Count == 1);
            Assert.Equal(("Nightly", (string?)null), session.Starts[0]);
            foreach (var dialog in window.OwnedWindows.ToList())
                dialog.Close();
        }
        finally { window.Close(); }
    }

    private static Localizer Language => ((DesktopApp)Application.Current!).Language;

    private static async Task<(MainWindow Window, ActivityFakeSession Session, JobActivityMonitorView View)> OpenAsync(bool dark)
    {
        var session = new ActivityFakeSession();
        var window = new MainWindow
        {
            Width = 1280,
            Height = 720,
            OpenExplorerSession = (_, _, _, _) => Task.FromResult<IServerSession>(session),
            AgentJobPollInterval = TimeSpan.FromMilliseconds(5),
            RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light
        };
        window.Show();
        Update(window);
        var (root, _) = window.Explorer.ConnectServer(session);
        var agent = Assert.IsType<ObjectExplorerNode>(ObjectExplorerModel.FindAgentNode(root));
        await window.Explorer.ExpandNodeAsync(agent);
        Update(window);
        OpenFromTree(window);
        var view = Assert.Single(window.GetVisualDescendants().OfType<JobActivityMonitorView>());
        await WaitUntilAsync(window, () => view.Shown.Count == 3);
        return (window, session, view);
    }

    private static void OpenFromTree(MainWindow window)
    {
        var root = window.Explorer.Roots.Single();
        var node = ObjectExplorerModel.FindAgentNode(root)!.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.JobActivityMonitor);
        window.Explorer.SelectedNode = node;
        Update(window);
        var explorer = Assert.Single(window.GetVisualDescendants().OfType<ObjectExplorerView>());
        var item = Assert.Single(explorer.BuildNodeContextMenuItems(node).OfType<MenuItem>(), menu => menu.Name == "ObjectExplorerViewJobActivity");
        Assert.True(item.Command!.CanExecute(item.CommandParameter));
        item.Command.Execute(item.CommandParameter);
        Update(window);
    }

    private static Document FindTab(MainWindow window, JobActivityMonitorView view)
    {
        var host = window.GetVisualDescendants().OfType<DockControl>().First();
        var factory = (ShellDockFactory)host.Factory!;
        return Assert.IsType<Document>(Assert.Single(factory.GetOpenDocuments((IRootDock)host.Layout!), doc => doc.Content == view));
    }

    private static void Capture(MainWindow window, string fileName)
    {
        var directory = Environment.GetEnvironmentVariable("TSDM_CAPTURE_P37_DIR");
        if (string.IsNullOrEmpty(directory))
            return;
        Directory.CreateDirectory(directory);
        Update(window);
        using var bitmap = new RenderTargetBitmap(new PixelSize(1280, 720), new Vector(96, 96));
        bitmap.Render(window);
        bitmap.Save(Path.Combine(directory, fileName.Replace("-light-dark", "-dark", StringComparison.Ordinal)), new PngBitmapEncoderOptions());
    }

    private static void Update(TopLevel window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private static async Task WaitUntilAsync(TopLevel window, Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++)
        {
            await Task.Delay(10);
            Update(window);
        }
        Assert.True(condition());
    }

    private sealed class ActivityFakeSession : IServerSession
    {
        private DateTime? _requested;

        public List<AgentJobActivityRow> Jobs { get; } =
        [
            new("Nightly", true, 1, 1, Monday, Monday.AddDays(7), "Database Maintenance", true, true),
            new("Archive", false, 4, 5, null, null, "[Uncategorized (Local)]", false, false),
            new("Reindex", true, 4, 0, Monday.AddDays(-2), Monday.AddDays(1), "Database Maintenance", true, true)
        ];

        public int ActivityReads { get; private set; }
        public List<(string, bool)> EnabledChanges { get; } = [];
        public List<(string, string?)> Starts { get; } = [];

        public ConnectionProfile Profile { get; } = new("srv01", "sa");
        public ServerFacts Facts { get; } = new("srv01", "16.0.4135", "sa", EngineEdition: 3, AgentXpsEnabled: true);
        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) => Task.FromResult(Facts);

        public Task LoadChildrenAsync(ObjectExplorerNode node, Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default)
        {
            if (node.FolderKind == ObjectExplorerFolderKind.Agent)
            {
                foreach (var child in ObjectExplorerAgent.CreateAgentChildren())
                    onChild(child);
            }
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<AgentJobActivityRow>> LoadAgentJobActivityAsync(CancellationToken cancellationToken = default)
        {
            ActivityReads++;
            return Task.FromResult<IReadOnlyList<AgentJobActivityRow>>(Jobs.ToList());
        }

        public Task SetAgentJobEnabledAsync(string jobName, bool enabled, CancellationToken cancellationToken = default)
        {
            EnabledChanges.Add((jobName, enabled));
            var index = Jobs.FindIndex(job => job.Name == jobName);
            Jobs[index] = Jobs[index] with { Enabled = enabled };
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<AgentJobStep>> LoadAgentJobStepsAsync(string jobName, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<AgentJobStep>>([new(1, "Step")]);

        public Task StartAgentJobAsync(string jobName, string? stepName, CancellationToken cancellationToken = default)
        {
            Starts.Add((jobName, stepName));
            _requested = new DateTime(2026, 12, 18, 2, 0, 0);
            return Task.CompletedTask;
        }

        public Task<AgentJobActivity?> ReadAgentJobActivityAsync(string jobName, CancellationToken cancellationToken = default) =>
            Task.FromResult<AgentJobActivity?>(_requested is { } requested
                ? new(requested, requested, requested.AddSeconds(3), 1, "The job succeeded.")
                : null);

        public Task<IQuerySession> OpenQuerySessionAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IQuerySession> OpenQuerySessionAsync(string database, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
