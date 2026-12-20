namespace Tsdm.Core;

/// <summary>Catalog row returned from <c>msdb.dbo.sysjobs_view</c> for the Jobs folder (P2-013 §4, §9).</summary>
public sealed record AgentJobCatalogEntry(string Name, bool IsEnabled);

/// <summary>One step of an Agent job, as returned by <c>msdb.dbo.sp_help_jobstep</c> (P2-013 §7.6).</summary>
public sealed record AgentJobStep(int Id, string Name)
{
    /// <summary>Display text in the Start Job at Step list: <c>&lt;id&gt;: &lt;name&gt;</c> (P2-013 §4 Start step).</summary>
    public string DisplayText => $"{Id}: {Name}";
}

/// <summary>Snapshot of the job's current Agent session activity (<c>msdb.dbo.sp_help_jobactivity</c>, P2-013 §7.6).</summary>
public sealed record AgentJobActivity(
    DateTime? RunRequested,
    DateTime? StartExecution,
    DateTime? StopExecution,
    int? RunStatus,
    string? Message);

/// <summary>State of one job run tracked by the Start Job progress dialog (P2-013 §7.6).</summary>
public enum AgentJobRunOutcome
{
    /// <summary>The new run has not been observed yet, or it is still running.</summary>
    Running,
    Succeeded,
    Failed,
    Canceled
}

/// <summary>Builds the SQL Server Agent subtree (P2-013 §4, §7.1; OE-002 §4).</summary>
public static class ObjectExplorerAgent
{
    public const string AgentLabelKey = "ObjectExplorerAgent";
    public const string AgentDefaultLabel = "SQL Server Agent";
    public const string AgentXpsDisabledLabelKey = "ObjectExplorerAgentXpsDisabled";
    public const string AgentXpsDisabledDefaultLabel = "SQL Server Agent (Agent XPs disabled)";
    public const string AgentNodeKey = "Folder:Agent";

    /// <summary>P2-013 §7.1: the node appears only on engines with the Agent service. Express (4),
    /// Azure SQL Database (5), Azure Synapse (6), Azure SQL Edge (9) and unknown editions have none.</summary>
    public static bool HasAgentService(ServerFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        return facts.EngineEdition is 1 or 2 or 3 or 8;
    }

    /// <summary>True when the server reports the <c>Agent XPs</c> option off. An unknown value counts as enabled.</summary>
    public static bool IsAgentXpsDisabled(ServerFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        return facts.AgentXpsEnabled == false;
    }

    public static ObjectExplorerNodeKind ResolveAgentKind(ServerFacts facts) =>
        ObjectExplorerIcons.ResolveKind(
            ObjectExplorerNodeKind.Agent,
            IsAgentXpsDisabled(facts) ? ObjectExplorerIconState.Stopped : ObjectExplorerIconState.None);

    public static (string LabelKey, string DefaultLabel) ResolveAgentLabel(ServerFacts facts) =>
        IsAgentXpsDisabled(facts)
            ? (AgentXpsDisabledLabelKey, AgentXpsDisabledDefaultLabel)
            : (AgentLabelKey, AgentDefaultLabel);

    /// <summary>Children of the Agent node in P2-013 §4 order: Jobs, Job Activity Monitor, Alerts,
    /// Operators, Proxies, Error Logs. Jobs, Alerts, Operators and Proxies load contents; the other folders are filled by
    /// their own backlog items.</summary>
    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateAgentChildren() =>
    [
        new("Folder:Jobs", "Jobs", ObjectExplorerNodeKind.Folder, ObjectExplorerFolderKind.Jobs,
            LabelKey: "ObjectExplorerAgentJobs", HasLazyChildren: true, SupportsFiltering: true),
        new("Folder:JobActivityMonitor", "Job Activity Monitor", ObjectExplorerNodeKind.Agent,
            ObjectExplorerFolderKind.JobActivityMonitor, LabelKey: "ObjectExplorerJobActivityMonitor"),
        new($"Folder:{ObjectExplorerFolderKind.AgentAlerts}", "Alerts", ObjectExplorerNodeKind.Folder,
            ObjectExplorerFolderKind.AgentAlerts, LabelKey: "ObjectExplorerAgentAlerts", HasLazyChildren: true),
        new($"Folder:{ObjectExplorerFolderKind.AgentOperators}", "Operators", ObjectExplorerNodeKind.Folder,
            ObjectExplorerFolderKind.AgentOperators, LabelKey: "ObjectExplorerAgentOperators", HasLazyChildren: true),
        new($"Folder:{ObjectExplorerFolderKind.AgentProxies}", "Proxies", ObjectExplorerNodeKind.Folder,
            ObjectExplorerFolderKind.AgentProxies, LabelKey: "ObjectExplorerAgentProxies", HasLazyChildren: true),
        Folder(ObjectExplorerFolderKind.AgentErrorLogs, "ObjectExplorerAgentErrorLogs", "Error Logs")
    ];

    public static ObjectExplorerNodeDescriptor CreateJobNode(AgentJobCatalogEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentException.ThrowIfNullOrWhiteSpace(entry.Name);
        return new($"Job:{entry.Name}", entry.Name,
            entry.IsEnabled ? ObjectExplorerNodeKind.AgentJob : ObjectExplorerNodeKind.DisabledAgentJob,
            ObjectName: entry.Name);
    }

    /// <summary>Job nodes ordered A–Z by name, case-insensitive (P2-013 §4; OE-002 §5).</summary>
    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateJobNodes(IEnumerable<AgentJobCatalogEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        return entries.Select(CreateJobNode)
            .OrderBy(node => node.Text, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public static bool IsJob(ObjectExplorerNode? node) =>
        node is { Kind: ObjectExplorerNodeKind.AgentJob or ObjectExplorerNodeKind.DisabledAgentJob, ObjectName.Length: > 0 } &&
        node.Parent?.FolderKind == ObjectExplorerFolderKind.Jobs;

    public static bool IsDisabledJob(ObjectExplorerNode? node) =>
        IsJob(node) && node!.Kind == ObjectExplorerNodeKind.DisabledAgentJob;

    /// <summary>P2-013 §7.6: evaluates the job's latest activity row. The run is finished once it has a
    /// stop time no earlier than its request; a row whose stop time predates the request is still running.</summary>
    public static AgentJobRunOutcome Evaluate(AgentJobActivity? activity)
    {
        if (activity is not { StopExecution: { } stop })
            return AgentJobRunOutcome.Running;
        if (activity.RunRequested is { } requested && stop < requested)
            return AgentJobRunOutcome.Running;

        return activity.RunStatus switch
        {
            1 => AgentJobRunOutcome.Succeeded,
            3 => AgentJobRunOutcome.Canceled,
            null or 4 => AgentJobRunOutcome.Running,
            _ => AgentJobRunOutcome.Failed
        };
    }

    private static ObjectExplorerNodeDescriptor Folder(ObjectExplorerFolderKind kind, string labelKey, string text) =>
        new($"Folder:{kind}", text, ObjectExplorerNodeKind.Folder, kind, LabelKey: labelKey);
}

/// <summary>Progress of one action row in the Start Job dialog (P2-013 §7.6).</summary>
public enum AgentJobActionStatus
{
    Pending,
    InProgress,
    Success,
    Error,
    Stopped
}

/// <summary>Runs <c>Start Job '&lt;name&gt;'</c> then tracks <c>Execute job '&lt;name&gt;'</c> until the job
/// finishes or the caller cancels; canceling only stops tracking, the job keeps running (P2-013 §7.6).</summary>
public static class AgentJobStartWorkflow
{
    /// <summary>Interval between activity reads while the job runs (†).</summary>
    public static readonly TimeSpan DefaultPollInterval = TimeSpan.FromSeconds(1);

    public static async Task<AgentJobRunOutcome> RunAsync(
        IObjectExplorerConnection connection,
        string jobName,
        string? stepName,
        Action<int, AgentJobActionStatus, string?> report,
        TimeSpan pollInterval,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentException.ThrowIfNullOrWhiteSpace(jobName);
        ArgumentNullException.ThrowIfNull(report);

        report(0, AgentJobActionStatus.InProgress, null);
        DateTime? requested;
        try
        {
            // The activity row before the start tells the new request apart from the previous run.
            var before = await connection.ReadAgentJobActivityAsync(jobName, cancellationToken).ConfigureAwait(false);
            await connection.StartAgentJobAsync(jobName, stepName, cancellationToken).ConfigureAwait(false);
            requested = before?.RunRequested;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            report(0, AgentJobActionStatus.Stopped, null);
            throw;
        }
        catch (Exception error)
        {
            report(0, AgentJobActionStatus.Error, error.Message);
            report(1, AgentJobActionStatus.Stopped, null);
            throw;
        }

        report(0, AgentJobActionStatus.Success, null);
        report(1, AgentJobActionStatus.InProgress, null);
        try
        {
            while (true)
            {
                var activity = await connection.ReadAgentJobActivityAsync(jobName, cancellationToken).ConfigureAwait(false);
                var outcome = IsNewRun(activity, requested)
                    ? ObjectExplorerAgent.Evaluate(activity)
                    : AgentJobRunOutcome.Running;
                if (outcome != AgentJobRunOutcome.Running)
                {
                    report(1, outcome == AgentJobRunOutcome.Succeeded ? AgentJobActionStatus.Success
                        : outcome == AgentJobRunOutcome.Canceled ? AgentJobActionStatus.Stopped
                        : AgentJobActionStatus.Error, activity!.Message);
                    return outcome;
                }
                await Task.Delay(pollInterval, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            report(1, AgentJobActionStatus.Stopped, null);
            throw;
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            report(1, AgentJobActionStatus.Error, error.Message);
            throw;
        }
    }

    private static bool IsNewRun(AgentJobActivity? activity, DateTime? previousRequest) =>
        activity?.RunRequested is { } current && (previousRequest is not { } previous || current > previous);
}
