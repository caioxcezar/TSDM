using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class AgentJobsTests
{
    private static readonly DateTime T0 = new(2026, 12, 18, 2, 0, 0, DateTimeKind.Unspecified);

    [Fact]
    public async Task P2013_1_AgentNodeShowsSqlServerAgentWithDocumentedChildren()
    {
        var model = new ObjectExplorerModel();
        var connection = new AgentConnection(Facts(agentXps: true));
        var (root, _) = model.ConnectServer(connection);

        // The reference order lists SQL Server Agent before XEvent Profiler (OE-002 §4).
        Assert.Equal(["Databases", "Security", "Server Objects", "Management", "SQL Server Agent", "XEvent Profiler"],
            root.Children.Select(child => child.Text));
        var agent = Assert.IsType<ObjectExplorerNode>(ObjectExplorerModel.FindAgentNode(root));
        Assert.Equal(ObjectExplorerNodeKind.Agent, agent.Kind);
        Assert.Equal("agent", agent.IconKey);

        await model.ExpandNodeAsync(agent);
        Assert.Equal(["Jobs", "Job Activity Monitor", "Alerts", "Operators", "Proxies", "Error Logs"],
            agent.Children.Select(child => child.Text));
        Assert.False(agent.Children[1].ShowExpander);
    }

    [Fact]
    public void P2013_1_AgentXpsDisabledNodeTextSaysSoWithStoppedIcon()
    {
        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(new AgentConnection(Facts(agentXps: false)));

        var agent = ObjectExplorerModel.FindAgentNode(root)!;
        Assert.Equal("SQL Server Agent (Agent XPs disabled)", agent.Text);
        Assert.Equal("agent.stopped", agent.IconKey);
    }

    [Theory]
    [InlineData(4)] // Express
    [InlineData(5)] // Azure SQL Database
    [InlineData(0)] // unknown
    public void P2013_7_1_EnginesWithoutAgentServiceShowNoAgentNode(int engineEdition)
    {
        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(new AgentConnection(Facts(agentXps: true, engineEdition)));

        Assert.Null(ObjectExplorerModel.FindAgentNode(root));
    }

    [Fact]
    public async Task P2013_1_ServerRefreshSwitchesAgentXpsDisabledText()
    {
        var model = new ObjectExplorerModel();
        var connection = new AgentConnection(Facts(agentXps: false));
        var (root, _) = model.ConnectServer(connection);

        connection.Facts = Facts(agentXps: true);
        await model.RefreshNodeAsync(root);

        Assert.Equal("SQL Server Agent", ObjectExplorerModel.FindAgentNode(root)!.Text);
        Assert.Equal(4, root.Children.IndexOf(ObjectExplorerModel.FindAgentNode(root)!));
    }

    [Fact]
    public async Task P2013_7_1_AgentNodeThatAppearsOnRefreshGoesBeforeXEventProfiler()
    {
        var model = new ObjectExplorerModel();
        var connection = new AgentConnection(Facts(agentXps: true, engineEdition: 4));
        var (root, _) = model.ConnectServer(connection);
        Assert.Null(ObjectExplorerModel.FindAgentNode(root));

        connection.Facts = Facts(agentXps: true);
        await model.RefreshNodeAsync(root);

        Assert.Equal(["Databases", "Security", "Server Objects", "Management", "SQL Server Agent", "XEvent Profiler"],
            root.Children.Select(child => child.Text));
    }

    [Fact]
    public async Task P2013_JobsFolderListsJobsSortedWithDisabledJobsBadged()
    {
        var model = new ObjectExplorerModel();
        var connection = new AgentConnection(Facts(agentXps: true))
        {
            Jobs = [new("Nightly", true), new("archive", false)]
        };
        var (root, _) = model.ConnectServer(connection);
        var jobs = await ExpandJobsAsync(model, root);

        Assert.Equal(["archive", "Nightly"], jobs.Children.Select(child => child.Text));
        Assert.Equal(ObjectExplorerNodeKind.DisabledAgentJob, jobs.Children[0].Kind);
        Assert.Equal(ObjectExplorerNodeKind.AgentJob, jobs.Children[1].Kind);
        Assert.True(ObjectExplorerAgent.IsDisabledJob(jobs.Children[0]));
        Assert.True(ObjectExplorerAgent.IsJob(jobs.Children[1]));
    }

    [Fact]
    public async Task P2013_6_DisablingAJobKeepsStartJobAtStepInItsMenu()
    {
        var model = new ObjectExplorerModel();
        var connection = new AgentConnection(Facts(agentXps: true)) { Jobs = [new("Nightly", true)] };
        var (root, _) = model.ConnectServer(connection);
        var jobs = await ExpandJobsAsync(model, root);

        Assert.True(await model.SetAgentJobEnabledAsync(jobs.Children[0], enabled: false, TestContext.Current.CancellationToken));
        Assert.Equal([("Nightly", false)], connection.EnabledChanges);

        var disabled = Assert.Single(jobs.Children);
        Assert.Equal(ObjectExplorerNodeKind.DisabledAgentJob, disabled.Kind);
        var menu = ObjectExplorerContextMenuBuilder.Build(disabled);
        var start = Assert.Single(menu, item => item.Name == "ObjectExplorerStartAgentJob");
        Assert.True(start.IsEnabled);
        Assert.True(Assert.Single(menu, item => item.Name == "ObjectExplorerEnable").IsEnabled);
        Assert.False(Assert.Single(menu, item => item.Name == "ObjectExplorerDisable").IsEnabled);
    }

    [Fact]
    public async Task P2013_6_JobMenuFollowsTheDocumentedOrder()
    {
        var model = new ObjectExplorerModel();
        var connection = new AgentConnection(Facts(agentXps: true)) { Jobs = [new("Nightly", true)] };
        var (root, _) = model.ConnectServer(connection);
        var job = (await ExpandJobsAsync(model, root)).Children[0];

        Assert.Equal(
            ["New Job...", "---", "Start Job at Step...", "Stop Job", "---", "Script Job as", "View History", "---",
             "Enable", "Disable", "---", "Rename", "Delete", "---", "Refresh", "Properties"],
            ObjectExplorerContextMenuBuilder.Build(job).Select(item => item.DefaultLabel));
        Assert.Equal(ObjectExplorerContextMenuBuilder.AgentJobPropertiesCommandName,
            ObjectExplorerContextMenuBuilder.GetDefaultAction(job)?.CommandName);
        Assert.False(ObjectExplorerRenameModel.CanRename(job));
        Assert.False(DeleteObjectModel.CanDelete(job));
    }

    [Fact]
    public async Task P2013_6_FolderMenusFollowTheDocumentedOrder()
    {
        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(new AgentConnection(Facts(agentXps: true)));
        var agent = ObjectExplorerModel.FindAgentNode(root)!;
        await model.ExpandNodeAsync(agent);

        Assert.Equal(["New", "---", "Refresh", "Properties"],
            ObjectExplorerContextMenuBuilder.Build(agent).Select(item => item.DefaultLabel));
        Assert.Equal(["Job...", "Schedule...", "Operator...", "Alert..."],
            ObjectExplorerContextMenuBuilder.Build(agent)[0].Children!.Select(item => item.DefaultLabel));
        Assert.Equal(["New Job...", "Manage Job Categories", "---", "View History", "---", "Filter", "---", "Refresh"],
            ObjectExplorerContextMenuBuilder.Build(agent.Children[0]).Select(item => item.DefaultLabel));
        var activity = ObjectExplorerContextMenuBuilder.Build(agent.Children[1]);
        Assert.Equal(["View Job Activity", "---", "Refresh"], activity.Select(item => item.DefaultLabel));
        Assert.True(activity[0].IsDefault);
        Assert.Equal(["New Alert...", "---", "Refresh"],
            ObjectExplorerContextMenuBuilder.Build(agent.Children[2]).Select(item => item.DefaultLabel));
        Assert.Equal(["Configure", "Recycle", "---", "Refresh"],
            ObjectExplorerContextMenuBuilder.Build(agent.Children[5]).Select(item => item.DefaultLabel));
    }

    [Fact]
    public async Task P2013_11_NoServiceStartStopCommandsArePresent()
    {
        var model = new ObjectExplorerModel();
        var connection = new AgentConnection(Facts(agentXps: false)) { Jobs = [new("Nightly", true)] };
        var (root, _) = model.ConnectServer(connection);
        var agent = ObjectExplorerModel.FindAgentNode(root)!;
        await model.ExpandNodeAsync(agent);
        await model.ExpandNodeAsync(agent.Children[0]);

        string[] serviceLabels = ["Start", "Stop", "Restart"];
        foreach (var node in Flatten(agent).Prepend(root))
        {
            foreach (var item in FlattenMenu(ObjectExplorerContextMenuBuilder.Build(node)))
                Assert.DoesNotContain(item.DefaultLabel, serviceLabels);
        }
    }

    [Theory]
    [InlineData(null, null, null, AgentJobRunOutcome.Running)]
    [InlineData(0, 10, null, AgentJobRunOutcome.Running)]
    [InlineData(0, 10, 1, AgentJobRunOutcome.Succeeded)]
    [InlineData(0, 10, 0, AgentJobRunOutcome.Failed)]
    [InlineData(0, 10, 3, AgentJobRunOutcome.Canceled)]
    [InlineData(20, 10, 1, AgentJobRunOutcome.Running)] // the stop time belongs to the previous run
    public void P2013_7_6_ActivityEvaluationWaitsForTheRequestedRun(
        int? requestedSeconds, int? stopSeconds, int? runStatus, AgentJobRunOutcome expected)
    {
        var activity = new AgentJobActivity(
            requestedSeconds is { } r ? T0.AddSeconds(r) : null,
            requestedSeconds is { } s ? T0.AddSeconds(s + 1) : null,
            stopSeconds is { } stop ? T0.AddSeconds(stop) : null,
            runStatus,
            null);

        Assert.Equal(expected, ObjectExplorerAgent.Evaluate(activity));
    }

    [Fact]
    public async Task P2013_7_StartJobAtStepReportsProgressUntilCompletion()
    {
        var connection = new AgentConnection(Facts(agentXps: true));
        connection.Activities.Enqueue(new(T0, T0, T0.AddSeconds(5), 1, "previous run")); // before the start
        connection.Activities.Enqueue(new(T0.AddMinutes(1), null, null, null, null));
        connection.Activities.Enqueue(new(T0.AddMinutes(1), T0.AddMinutes(1), null, null, null));
        connection.Activities.Enqueue(new(T0.AddMinutes(1), T0.AddMinutes(1), T0.AddMinutes(2), 1, "The job succeeded."));
        var reports = new List<(int, AgentJobActionStatus, string?)>();

        var outcome = await AgentJobStartWorkflow.RunAsync(connection, "Nightly", "Step two",
            (index, status, message) => reports.Add((index, status, message)), TimeSpan.Zero,
            TestContext.Current.CancellationToken);

        Assert.Equal(AgentJobRunOutcome.Succeeded, outcome);
        Assert.Equal([("Nightly", (string?)"Step two")], connection.Starts);
        Assert.Equal(
        [
            (0, AgentJobActionStatus.InProgress, null),
            (0, AgentJobActionStatus.Success, null),
            (1, AgentJobActionStatus.InProgress, null),
            (1, AgentJobActionStatus.Success, "The job succeeded.")
        ], reports);
    }

    [Fact]
    public async Task P2013_7_StartFailureMarksTheStartRowAsError()
    {
        var connection = new AgentConnection(Facts(agentXps: true)) { StartError = new InvalidOperationException("Agent is not running.") };
        var reports = new List<(int, AgentJobActionStatus, string?)>();

        await Assert.ThrowsAsync<InvalidOperationException>(() => AgentJobStartWorkflow.RunAsync(connection, "Nightly", null,
            (index, status, message) => reports.Add((index, status, message)), TimeSpan.Zero,
            TestContext.Current.CancellationToken));

        Assert.Contains((0, AgentJobActionStatus.Error, "Agent is not running."), reports);
        Assert.Contains((1, AgentJobActionStatus.Stopped, null), reports);
    }

    [Fact]
    public async Task P2013_7_6_ClosingTheDialogStopsTrackingWithoutStoppingTheJob()
    {
        var connection = new AgentConnection(Facts(agentXps: true));
        connection.Activities.Enqueue(new(T0, null, null, null, null));
        using var cancellation = new CancellationTokenSource();
        var reports = new List<(int, AgentJobActionStatus, string?)>();

        var run = AgentJobStartWorkflow.RunAsync(connection, "Nightly", null,
            (index, status, message) =>
            {
                reports.Add((index, status, message));
                if (index == 1 && status == AgentJobActionStatus.InProgress)
                    cancellation.Cancel();
            }, TimeSpan.FromMilliseconds(10), cancellation.Token);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
        Assert.Contains((1, AgentJobActionStatus.Stopped, null), reports);
        Assert.Empty(connection.Stops);
    }

    private static ServerFacts Facts(bool? agentXps, int engineEdition = 3) =>
        new("srv01", "16.0.4135", "sa", EngineEdition: engineEdition, AgentXpsEnabled: agentXps);

    private static async Task<ObjectExplorerNode> ExpandJobsAsync(ObjectExplorerModel model, ObjectExplorerNode root)
    {
        var agent = ObjectExplorerModel.FindAgentNode(root)!;
        await model.ExpandNodeAsync(agent);
        var jobs = agent.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Jobs);
        await model.ExpandNodeAsync(jobs);
        return jobs;
    }

    private static IEnumerable<ObjectExplorerNode> Flatten(ObjectExplorerNode node) =>
        node.Children.SelectMany(Flatten).Prepend(node);

    private static IEnumerable<ObjectExplorerContextMenuItem> FlattenMenu(IEnumerable<ObjectExplorerContextMenuItem> items) =>
        items.SelectMany(item => FlattenMenu(item.Children ?? []).Prepend(item));

    private sealed class AgentConnection(ServerFacts facts) : IObjectExplorerConnection
    {
        public ConnectionProfile Profile { get; } = new("srv01", "sa");
        public ServerFacts Facts { get; set; } = facts;
        public List<AgentJobCatalogEntry> Jobs { get; set; } = [];
        public Queue<AgentJobActivity?> Activities { get; } = new();
        public List<(string, string?)> Starts { get; } = [];
        public List<string> Stops { get; } = [];
        public List<(string, bool)> EnabledChanges { get; } = [];
        public Exception? StartError { get; init; }

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) => Task.FromResult(Facts);

        public Task LoadChildrenAsync(ObjectExplorerNode node, Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default)
        {
            var children = node.FolderKind switch
            {
                ObjectExplorerFolderKind.Agent => ObjectExplorerAgent.CreateAgentChildren(),
                ObjectExplorerFolderKind.Jobs => ObjectExplorerAgent.CreateJobNodes(Jobs),
                _ => []
            };
            foreach (var child in children)
                onChild(child);
            return Task.CompletedTask;
        }

        public Task StartAgentJobAsync(string jobName, string? stepName, CancellationToken cancellationToken = default)
        {
            if (StartError != null)
                throw StartError;
            Starts.Add((jobName, stepName));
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
            Jobs = Jobs.Select(job => job.Name == jobName ? job with { IsEnabled = enabled } : job).ToList();
            return Task.CompletedTask;
        }

        public Task<AgentJobActivity?> ReadAgentJobActivityAsync(string jobName, CancellationToken cancellationToken = default) =>
            Task.FromResult(Activities.Count > 1 ? Activities.Dequeue() : Activities.Count == 1 ? Activities.Peek() : null);

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
