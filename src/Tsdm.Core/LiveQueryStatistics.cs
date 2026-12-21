namespace Tsdm.Core;

/// <summary>Live Query Statistics settings (P2-001 §7.3, §9).</summary>
public static class LiveQueryStatistics
{
    /// <summary>How often the running session's operator counters are sampled (P2-001 §9 †).</summary>
    public static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(500);
}

/// <summary>Counters of one plan operator, summed over its threads, from one live sample (P2-001 §9).</summary>
/// <param name="NodeId">The operator's <c>NodeId</c> in the statement plan.</param>
/// <param name="Rows">Rows produced so far.</param>
/// <param name="EstimatedRows">The server's row estimate for the operator.</param>
/// <param name="ElapsedMs">Elapsed time so far, the longest of its threads.</param>
/// <param name="CpuMs">CPU time so far, summed over its threads.</param>
/// <param name="Started">The operator has opened on at least one thread.</param>
/// <param name="Completed">The operator has closed on every thread.</param>
public sealed record LiveOperatorCounters(
    int NodeId,
    long Rows,
    long EstimatedRows,
    long ElapsedMs,
    long CpuMs,
    bool Started,
    bool Completed);

/// <summary>One sample of the statement a session is running (P2-001 §9).</summary>
/// <param name="StatementKey">Identifies the statement: its plan handle and statement offsets.</param>
/// <param name="PlanXml">The statement's showplan XML, or null when the server returned none.</param>
/// <param name="Operators">The statement's operator counters; empty before profiling starts.</param>
public sealed record LiveQuerySample(string StatementKey, string? PlanXml, IReadOnlyList<LiveOperatorCounters> Operators);

/// <summary>Samples what a session is running from a separate connection (P2-001 §9).</summary>
public interface ILiveQueryStatisticsSource : IAsyncDisposable
{
    /// <summary>Returns the statement <paramref name="sessionId"/> is running with its operator counters, or null when
    /// the session is not running a statement with a plan.</summary>
    Task<LiveQuerySample?> SampleAsync(int sessionId, CancellationToken cancellationToken = default);
}

/// <summary>Collects live samples of one run into a plan: one section per statement seen, in the order they ran, with
/// each operator's latest counters (P2-001 §7.3). Statements the session has moved past are complete.</summary>
public sealed class LiveQueryStatisticsTracker
{
    private readonly List<Entry> _entries = [];

    private sealed class Entry(string key, string? xml, ExecutionPlanStatement? statement)
    {
        public string Key { get; } = key;
        public string? Xml { get; } = xml;
        public ExecutionPlanStatement? Statement { get; } = statement;
        public IReadOnlyDictionary<int, LiveOperatorCounters> Counters { get; set; } =
            new Dictionary<int, LiveOperatorCounters>();
        public bool Completed { get; set; }
    }

    /// <summary>True when at least one statement with an operator tree was seen.</summary>
    public bool HasStatements => _entries.Any(entry => entry.Statement is not null);

    /// <summary>Records <paramref name="sample"/>. A null sample means the session is between statements, so every
    /// statement seen so far is complete. Returns true when the displayed plan changes.</summary>
    public bool Apply(LiveQuerySample? sample)
    {
        var changed = false;
        foreach (var entry in _entries)
        {
            if (entry.Completed || (sample is not null && entry.Key == sample.StatementKey))
                continue;
            entry.Completed = true;
            changed |= entry.Statement is not null;
        }
        if (sample is null)
            return changed;

        var current = _entries.Find(entry => entry.Key == sample.StatementKey);
        var isNew = current is null;
        if (current is null)
        {
            current = new Entry(sample.StatementKey, sample.PlanXml, ParseStatement(sample.PlanXml));
            _entries.Add(current);
        }
        var counters = sample.Operators
            .GroupBy(item => item.NodeId)
            .ToDictionary(group => group.Key, group => group.Last());
        var same = !current.Completed && current.Counters.Count == counters.Count && counters.All(pair =>
            current.Counters.TryGetValue(pair.Key, out var previous) && previous == pair.Value);
        current.Completed = false;
        current.Counters = counters;
        // An unchanged sample keeps the drawn plan, so its tooltips and hover state stay put.
        return changed || (current.Statement is not null && (isNew || !same));
    }

    /// <summary>Marks every statement complete, for example when the run ends.</summary>
    public void CompleteAll()
    {
        foreach (var entry in _entries)
            entry.Completed = true;
    }

    /// <summary>The plan to show, or null before any statement with an operator tree was seen.</summary>
    public ExecutionPlan? Build()
    {
        var shown = _entries.Where(entry => entry.Statement is not null).ToList();
        if (shown.Count == 0)
            return null;
        var total = shown.Sum(entry => Math.Max(0, entry.Statement!.EstimatedCost));
        List<ExecutionPlanStatement> statements = [];
        foreach (var entry in shown)
        {
            var statement = entry.Statement!;
            var relative = total > 0 ? Math.Max(0, statement.EstimatedCost) / total : 1.0 / shown.Count;
            statements.Add(statement with
            {
                RelativeCost = relative,
                Root = statement.Root is { } root ? Overlay(root, entry.Counters, entry.Completed) : null
            });
        }
        return ExecutionPlan.Live(statements, [.. shown.Select(entry => entry.Xml!)]);
    }

    /// <summary>The operator tree with each node's live counters. Operators of a completed statement are complete
    /// even when the last sample caught them open.</summary>
    internal static ExecutionPlanOperator Overlay(ExecutionPlanOperator node,
        IReadOnlyDictionary<int, LiveOperatorCounters> counters, bool statementCompleted)
    {
        List<ExecutionPlanOperator> children = [.. node.Children.Select(child => Overlay(child, counters, statementCompleted))];
        counters.TryGetValue(node.NodeId, out var sample);
        var estimated = sample is { EstimatedRows: > 0 } ? sample.EstimatedRows : node.EstimatedRows;
        var live = new ExecutionPlanLiveStatus(
            sample?.Rows ?? 0,
            estimated,
            sample?.ElapsedMs ?? 0,
            sample?.Started ?? false,
            statementCompleted || (sample?.Completed ?? false));
        return node with
        {
            Children = children,
            ActualRows = live.Rows,
            ActualElapsedMs = sample?.ElapsedMs,
            ActualCpuMs = sample?.CpuMs,
            Live = live
        };
    }

    private static ExecutionPlanStatement? ParseStatement(string? xml)
    {
        if (!ExecutionPlan.TryParse(xml, out var plan) || plan is null)
            return null;
        return plan.Statements.FirstOrDefault(statement => statement.Root is not null);
    }
}
