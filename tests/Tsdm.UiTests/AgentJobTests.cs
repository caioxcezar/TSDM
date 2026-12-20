using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

public partial class AgentJobTests
{
    [AvaloniaFact]
    public async Task P2013_1_TreeShowsSqlServerAgentWithJobs()
    {
        var session = new AgentFakeSession(agentXps: false);
        var window = CreateWindow(session);
        window.Show();
        try
        {
            var (_, agent, _) = await ConnectAndExpandJobsAsync(window, session);
            Assert.Equal("SQL Server Agent (Agent XPs disabled)", agent.Text);
            var view = Assert.Single(window.GetVisualDescendants().OfType<ObjectExplorerView>());
            var agentItems = view.BuildNodeContextMenuItems(agent).OfType<MenuItem>().Select(item => item.Header?.ToString());
            Assert.DoesNotContain("Start", agentItems);
            Assert.DoesNotContain("Stop", agentItems);
            Assert.DoesNotContain("Restart", agentItems);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task P2013_7_StartJobAtStepOnTwoStepJobAsksForStepAndShowsProgressUntilCompletion(bool dark)
    {
        var session = new AgentFakeSession(agentXps: true);
        session.Steps["Nightly"] = [new(1, "Backup Sales"), new(2, "Verify backup")];
        var window = CreateWindow(session);
        window.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        window.Show();
        try
        {
            var (view, _, jobs) = await ConnectAndExpandJobsAsync(window, session);
            var job = Assert.Single(jobs.Children, child => child.Text == "Nightly");
            window.Explorer.SelectedNode = job;
            session.RunGate = new(TaskCreationOptions.RunContinuationsAsynchronously);

            Execute(view, job, "ObjectExplorerStartAgentJob");
            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<StartJobAtStepDialog>().Any());
            var picker = Assert.Single(window.OwnedWindows.OfType<StartJobAtStepDialog>());
            Assert.Equal("Start Job on 'srv01'", picker.Title);
            var list = Assert.Single(picker.GetVisualDescendants().OfType<ListBox>());
            Assert.Equal(["1: Backup Sales", "2: Verify backup"], list.Items.Cast<string>());
            list.SelectedIndex = 1;
            Capture(picker, dark ? "P-33-step-dark.png" : "P-33-step-light.png");
            Click(picker, "Start");

            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<AgentJobProgressDialog>().Any());
            var progress = Assert.Single(window.OwnedWindows.OfType<AgentJobProgressDialog>());
            Assert.Equal("Start Jobs - srv01", progress.Title);
            await WaitUntilAsync(window, () => progress.GetStatus(1) == AgentJobActionStatus.InProgress);
            Assert.Equal(AgentJobActionStatus.Success, progress.GetStatus(0));
            Assert.False(progress.IsComplete);
            Assert.Equal([("Nightly", (string?)"Verify backup")], session.Starts);
            Capture(progress, dark ? "P-33-progress-dark.png" : "P-33-progress-light.png");

            session.RunGate.SetResult();
            await WaitUntilAsync(window, () => progress.IsComplete);
            Assert.Equal(AgentJobActionStatus.Success, progress.GetStatus(1));
            Click(progress, "Close");
            await WaitUntilAsync(window, () => window.OwnedWindows.Count == 0);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task P2013_6_DisabledOneStepJobStillStartsWithoutAskingForAStep()
    {
        var session = new AgentFakeSession(agentXps: true);
        session.Steps["Nightly"] = [new(1, "Backup Sales")];
        var window = CreateWindow(session);
        window.Show();
        try
        {
            var (view, _, jobs) = await ConnectAndExpandJobsAsync(window, session);
            window.Explorer.SelectedNode = Assert.Single(jobs.Children, child => child.Text == "Nightly");
            Execute(view, window.Explorer.SelectedNode, "ObjectExplorerDisable");
            await WaitUntilAsync(window, () =>
                jobs.Children.SingleOrDefault(child => child.Text == "Nightly")?.Kind == ObjectExplorerNodeKind.DisabledAgentJob);
            Assert.Equal([("Nightly", false)], session.EnabledChanges);

            var disabled = jobs.Children.Single(child => child.Text == "Nightly");
            window.Explorer.SelectedNode = disabled;
            Update(window);
            var start = Assert.Single(view.BuildNodeContextMenuItems(disabled).OfType<MenuItem>(),
                item => item.Name == "ObjectExplorerStartAgentJob");
            Assert.True(start.IsEnabled);
            Assert.True(start.Command!.CanExecute(null));
            start.Command.Execute(null);

            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<AgentJobProgressDialog>().Any(dialog => dialog.IsComplete));
            Assert.Empty(window.OwnedWindows.OfType<StartJobAtStepDialog>());
            var progress = Assert.Single(window.OwnedWindows.OfType<AgentJobProgressDialog>());
            Assert.Equal(AgentJobActionStatus.Success, progress.GetStatus(1));
            Assert.Equal([("Nightly", (string?)null)], session.Starts);
            progress.Close();
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task P2013_StopJobRunsStopAndReportsSuccess()
    {
        var session = new AgentFakeSession(agentXps: true);
        var window = CreateWindow(session);
        window.Show();
        try
        {
            var (view, _, jobs) = await ConnectAndExpandJobsAsync(window, session);
            window.Explorer.SelectedNode = jobs.Children.Single(child => child.Text == "Nightly");
            Execute(view, window.Explorer.SelectedNode, "ObjectExplorerStopAgentJob");

            await WaitUntilAsync(window, () => window.OwnedWindows.OfType<AgentJobProgressDialog>().Any(dialog => dialog.IsComplete));
            var progress = Assert.Single(window.OwnedWindows.OfType<AgentJobProgressDialog>());
            Assert.Equal("Stop Jobs - srv01", progress.Title);
            Assert.Equal(AgentJobActionStatus.Success, progress.GetStatus(0));
            Assert.Equal(["Nightly"], session.Stops);
            progress.Close();
        }
        finally
        {
            window.Close();
        }
    }

    private static MainWindow CreateWindow(AgentFakeSession session) =>
        new()
        {
            Width = 1120,
            Height = 720,
            OpenExplorerSession = (_, _, _, _) => Task.FromResult<IServerSession>(session),
            AgentJobPollInterval = TimeSpan.FromMilliseconds(5)
        };

    private static async Task<(ObjectExplorerView View, ObjectExplorerNode Agent, ObjectExplorerNode Jobs)>
        ConnectAndExpandJobsAsync(MainWindow window, AgentFakeSession session)
    {
        Update(window);
        var (root, _) = window.Explorer.ConnectServer(session);
        var agent = Assert.IsType<ObjectExplorerNode>(ObjectExplorerModel.FindAgentNode(root));
        await window.Explorer.ExpandNodeAsync(agent);
        var jobs = Assert.Single(agent.Children, child => child.FolderKind == ObjectExplorerFolderKind.Jobs);
        await window.Explorer.ExpandNodeAsync(jobs);
        Update(window);
        return (Assert.Single(window.GetVisualDescendants().OfType<ObjectExplorerView>()), agent, jobs);
    }

    private static void Execute(ObjectExplorerView view, ObjectExplorerNode node, string name)
    {
        var item = Assert.Single(view.BuildNodeContextMenuItems(node).OfType<MenuItem>(), item => item.Name == name);
        Assert.True(item.IsEnabled);
        item.Command!.Execute(null);
    }

    private static void Click(Window dialog, string name) =>
        Assert.Single(dialog.GetVisualDescendants().OfType<Button>(), button => button.Name == name)
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static void Capture(Window dialog, string fileName)
    {
        var directory = Environment.GetEnvironmentVariable("TSDM_CAPTURE_P33_DIR");
        if (string.IsNullOrEmpty(directory))
            return;
        Directory.CreateDirectory(directory);
        Update(dialog);
        var bounds = dialog.Bounds;
        using var bitmap = new RenderTargetBitmap(
            new PixelSize((int)Math.Ceiling(bounds.Width), (int)Math.Ceiling(bounds.Height)), new Vector(96, 96));
        bitmap.Render(dialog);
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

    private sealed class AgentFakeSession(bool agentXps) : IServerSession
    {
        private readonly Dictionary<string, bool> _jobs = new(StringComparer.Ordinal) { ["Nightly"] = true, ["Archive"] = true };
        private DateTime? _requested;

        public Dictionary<string, IReadOnlyList<AgentJobStep>> Steps { get; } = new(StringComparer.Ordinal);
        public List<(string, string?)> Starts { get; } = [];
        public List<string> Stops { get; } = [];
        public List<(string, bool)> EnabledChanges { get; } = [];
        public TaskCompletionSource? RunGate { get; set; }

        public ConnectionProfile Profile { get; } = new("srv01", "sa");
        public ServerFacts Facts { get; } = new("srv01", "16.0.4135", "sa", EngineEdition: 3, AgentXpsEnabled: agentXps);
        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) => Task.FromResult(Facts);

        public Task LoadChildrenAsync(ObjectExplorerNode node, Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default)
        {
            var children = node.FolderKind switch
            {
                ObjectExplorerFolderKind.Agent => ObjectExplorerAgent.CreateAgentChildren(),
                ObjectExplorerFolderKind.Jobs => ObjectExplorerAgent.CreateJobNodes(
                    _jobs.Select(job => new AgentJobCatalogEntry(job.Key, job.Value))),
                _ => []
            };
            foreach (var child in children)
                onChild(child);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<AgentJobStep>> LoadAgentJobStepsAsync(string jobName, CancellationToken cancellationToken = default) =>
            Task.FromResult(Steps.TryGetValue(jobName, out var steps) ? steps : (IReadOnlyList<AgentJobStep>)[new(1, "Step")]);

        public Task StartAgentJobAsync(string jobName, string? stepName, CancellationToken cancellationToken = default)
        {
            Starts.Add((jobName, stepName));
            _requested = new DateTime(2026, 12, 18, 2, 0, 0);
            return Task.CompletedTask;
        }

        public Task StopAgentJobAsync(string jobName, CancellationToken cancellationToken = default)
        {
            Stops.Add(jobName);
            return Task.CompletedTask;
        }

        public Task SetAgentJobEnabledAsync(string jobName, bool enabled, CancellationToken cancellationToken = default)
        {
            EnabledChanges.Add((jobName, enabled));
            _jobs[jobName] = enabled;
            return Task.CompletedTask;
        }

        public Task<AgentJobActivity?> ReadAgentJobActivityAsync(string jobName, CancellationToken cancellationToken = default)
        {
            if (_requested is not { } requested)
                return Task.FromResult<AgentJobActivity?>(null);
            var finished = RunGate is null || RunGate.Task.IsCompleted;
            return Task.FromResult<AgentJobActivity?>(finished
                ? new(requested, requested, requested.AddSeconds(3), 1, "The job succeeded.")
                : new(requested, requested, null, null, null));
        }

        public Dictionary<string, AgentJobRecord> Records { get; } = new(StringComparer.Ordinal);

        public Task<AgentJobRecord?> LoadAgentJobAsync(string jobName, CancellationToken cancellationToken = default) =>
            Task.FromResult(Records.GetValueOrDefault(jobName));

        public Task<IQuerySession> OpenQuerySessionAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IQuerySession>(new ScriptQuerySession());

        public Task<IQuerySession> OpenQuerySessionAsync(string database, CancellationToken cancellationToken = default) =>
            OpenQuerySessionAsync(cancellationToken);

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class ScriptQuerySession : IQuerySession
    {
        public string Server => "srv01";
        public string Login => "sa";
        public int Spid => 60;
        public string Database => "msdb";
        public ConnectionProfile? Profile => new("srv01", "sa");

        public Task<IQuerySession> OpenSiblingAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IQuerySession>(new ScriptQuerySession());

        public Task<BatchResult> ExecuteAsync(string sql, Action<BatchEvent> receive, CancellationToken cancellationToken = default) =>
            Task.FromResult(new BatchResult(BatchOutcome.Succeeded, true));

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
