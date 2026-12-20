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

/// <summary>P2-013 View History / Log File Viewer (issue #186).</summary>
public class JobHistoryViewerTests
{
    private static readonly DateTime Night = new(2026, 11, 16, 2, 0, 0);

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task P2013_8_ViewHistoryShowsTheJobRunsExpandableToSteps(bool dark)
    {
        var (window, session, view) = await OpenAsync(dark, "Nightly");
        try
        {
            Assert.Equal("Log File Viewer - srv01", FindTab(window, view).Title);
            Assert.Equal(["Nightly"], session.Requests.Single());
            Assert.Equal(["Archive", "Nightly"], view.JobBoxes.Select(box => (string)box.Tag!));
            Assert.Null(view.JobHistory.IsChecked);
            Assert.Equal("No filter applied. 2 runs.", view.Summary.Text);

            // Newest run first; runs are collapsed.
            Assert.Equal([(102L, true), (5L, true)], view.Shown.Select(row => (row.Entry.InstanceId, row.IsRun)));
            var latest = view.Shown[0];
            Assert.Equal("(Job outcome)", view.Text(latest, Column("StepName")));
            Assert.Equal("0", view.Text(latest, Column("StepId")));
            Assert.Equal("00:01:05", view.Text(latest, Column("Duration")));
            Assert.Equal("Notified: Ops", view.Text(latest, Column("Notifications")));
            Assert.Equal("The job failed.", view.Text(latest, Column("Message")));

            view.SetExpanded(latest.Run, true);
            Update(window);
            Assert.Equal([(102L, true), (101L, false), (100L, false), (5L, true)],
                view.Shown.Select(row => (row.Entry.InstanceId, row.IsRun)));
            Assert.Equal(["Backup", "Check"], view.Shown.Skip(1).Take(2).Select(row => view.Text(row, Column("StepName"))));
            view.List.SelectedItem = view.Shown[1];
            Update(window);
            Assert.Equal("Disk full.\nRetry later.", view.Details.Text);
            Assert.Equal("Disk full.", view.Text(view.Shown[1], Column("Message")));
            Capture(window, dark ? "P-36-history-dark.png" : "P-36-history-light.png");

            var toggle = view.List.GetVisualDescendants().OfType<Button>().First(button => button.Name == "LogFileViewerToggle" && button.IsVisible);
            toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Update(window);
            Assert.Equal(2, view.Shown.Count);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task P2013_8_RefreshAndFilterWork()
    {
        var (window, session, view) = await OpenAsync(dark: false, "Nightly");
        try
        {
            view.ShowFilterDialog = dialog =>
            {
                dialog.Outcome.SelectedIndex = 1; // Failed
                return Task.FromResult<AgentJobHistoryFilter?>(dialog.Result());
            };
            view.FilterButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await WaitUntilAsync(window, () => view.Shown.Count == 1);
            Assert.Equal(102L, view.Shown[0].Entry.InstanceId);
            Assert.Equal("Filter applied. 1 runs.", view.Summary.Text);

            view.ApplyFilter(new AgentJobHistoryFilter(Message: "succeeded"));
            Assert.Equal(5L, Assert.Single(view.Shown).Entry.InstanceId);
            view.ApplyFilter(new AgentJobHistoryFilter(To: Night.AddDays(-2)));
            Assert.Empty(view.Shown);
            view.ApplyFilter(new AgentJobHistoryFilter());

            session.Entries.Add(Entry(200, "Nightly", 0, 1, Night.AddDays(1), "The job succeeded."));
            view.RefreshButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await WaitUntilAsync(window, () => view.Shown.Count == 3);
            Assert.Equal(200L, view.Shown[0].Entry.InstanceId);

            // Checking the whole Job History group reads every job.
            view.JobHistory.IsChecked = true;
            view.JobHistory.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await WaitUntilAsync(window, () => view.Shown.Count == 4);
            Assert.Equal(["Archive", "Nightly"], session.Requests[^1]);

            // View History from the Jobs folder reuses the tab and checks every job.
            OpenFromTree(window, null);
            Assert.Single(window.GetVisualDescendants().OfType<LogFileViewerView>());
        }
        finally { window.Close(); }
    }

    private static AgentJobHistoryColumn Column(string name) => AgentJobHistory.Columns.Single(column => column.Name == name);

    private static AgentJobHistoryEntry Entry(long id, string job, int step, int status, DateTime at, string message,
        string stepName = "", string emailed = "") =>
        new(id, job, step, stepName, status, at, TimeSpan.FromSeconds(65), "srv01", message, 0, 0, emailed, "", 0);

    private static async Task<(MainWindow Window, HistoryFakeSession Session, LogFileViewerView View)> OpenAsync(bool dark, string? job)
    {
        var session = new HistoryFakeSession();
        var window = new MainWindow
        {
            Width = 1280,
            Height = 720,
            OpenExplorerSession = (_, _, _, _) => Task.FromResult<IServerSession>(session),
            RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light
        };
        window.Show();
        Update(window);
        var (root, _) = window.Explorer.ConnectServer(session);
        var agent = Assert.IsType<ObjectExplorerNode>(ObjectExplorerModel.FindAgentNode(root));
        await window.Explorer.ExpandNodeAsync(agent);
        var jobs = agent.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Jobs);
        await window.Explorer.ExpandNodeAsync(jobs);
        Update(window);
        OpenFromTree(window, job);
        var view = Assert.Single(window.GetVisualDescendants().OfType<LogFileViewerView>());
        await WaitUntilAsync(window, () => view.Shown.Count == 2);
        return (window, session, view);
    }

    private static void OpenFromTree(MainWindow window, string? job)
    {
        var jobs = ObjectExplorerModel.FindAgentNode(window.Explorer.Roots.Single())!.Children
            .Single(child => child.FolderKind == ObjectExplorerFolderKind.Jobs);
        var node = job is null ? jobs : jobs.Children.Single(child => child.ObjectName == job);
        window.Explorer.SelectedNode = node;
        Update(window);
        var explorer = Assert.Single(window.GetVisualDescendants().OfType<ObjectExplorerView>());
        var item = Assert.Single(explorer.BuildNodeContextMenuItems(node).OfType<MenuItem>(), menu => menu.Name == "ObjectExplorerViewHistory");
        Assert.True(item.Command!.CanExecute(item.CommandParameter));
        item.Command.Execute(item.CommandParameter);
        Update(window);
    }

    private static Document FindTab(MainWindow window, LogFileViewerView view)
    {
        var host = window.GetVisualDescendants().OfType<DockControl>().First();
        var factory = (ShellDockFactory)host.Factory!;
        return Assert.IsType<Document>(Assert.Single(factory.GetOpenDocuments((IRootDock)host.Layout!), doc => doc.Content == view));
    }

    private static void Capture(MainWindow window, string fileName)
    {
        var directory = Environment.GetEnvironmentVariable("TSDM_CAPTURE_P36_DIR");
        if (string.IsNullOrEmpty(directory))
            return;
        Directory.CreateDirectory(directory);
        Update(window);
        using var bitmap = new RenderTargetBitmap(new PixelSize(1280, 720), new Vector(96, 96));
        bitmap.Render(window);
        bitmap.Save(Path.Combine(directory, fileName), new PngBitmapEncoderOptions());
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

    private sealed class HistoryFakeSession : IServerSession
    {
        public List<AgentJobHistoryEntry> Entries { get; } =
        [
            Entry(3, "Nightly", 1, 1, Night.AddDays(-1), "Step done.", "Check"),
            Entry(5, "Nightly", 0, 1, Night.AddDays(-1), "The job succeeded."),
            Entry(100, "Nightly", 1, 1, Night, "Step done.", "Check"),
            Entry(101, "Nightly", 2, 0, Night, "Disk full.\nRetry later.", "Backup"),
            Entry(102, "Nightly", 0, 0, Night, "The job failed.", emailed: "Ops"),
            Entry(7, "Archive", 0, 1, Night.AddDays(-3), "The job succeeded.")
        ];

        public List<IReadOnlyList<string>> Requests { get; } = [];

        public ConnectionProfile Profile { get; } = new("srv01", "sa");
        public ServerFacts Facts { get; } = new("srv01", "16.0.4135", "sa", EngineEdition: 3, AgentXpsEnabled: true);
        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) => Task.FromResult(Facts);

        public Task LoadChildrenAsync(ObjectExplorerNode node, Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default)
        {
            var children = node.FolderKind switch
            {
                ObjectExplorerFolderKind.Agent => ObjectExplorerAgent.CreateAgentChildren(),
                ObjectExplorerFolderKind.Jobs => ObjectExplorerAgent.CreateJobNodes([new("Nightly", true), new("Archive", true)]),
                _ => []
            };
            foreach (var child in children)
                onChild(child);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<AgentJobHistoryEntry>> LoadAgentJobHistoryAsync(IReadOnlyList<string> jobNames,
            CancellationToken cancellationToken = default)
        {
            Requests.Add(jobNames);
            return Task.FromResult<IReadOnlyList<AgentJobHistoryEntry>>(
                Entries.Where(entry => jobNames.Contains(entry.JobName)).ToList());
        }

        public Task<IQuerySession> OpenQuerySessionAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IQuerySession> OpenQuerySessionAsync(string database, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
