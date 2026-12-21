using System.Globalization;
using System.Runtime.CompilerServices;

namespace Tsdm.Core;

/// <summary>A set of operators that match between the two plans of a comparison (P2-001 §7.8). Both sides form
/// a connected subtree: each pair's parent pair is also in the region. <see cref="Pairs"/> starts with the
/// region's topmost pair.</summary>
public sealed record ExecutionPlanComparisonRegion(
    int Number,
    IReadOnlyList<(ExecutionPlanOperator Top, ExecutionPlanOperator Bottom)> Pairs);

/// <summary>One row of the Showplan Analysis pane: a property whose value differs between two matched
/// operators (P2-001 §7.8). A side without the property has a null value.</summary>
public sealed record ExecutionPlanPropertyDifference(
    string Id,
    string Name,
    string Category,
    string? Top,
    string? Bottom);

/// <summary>Finds the matching regions of two plans for Compare Showplan (P2-001 §7.8 †). Two operators match
/// when their physical operation, logical operation and object are equal. A region grows from a matching pair
/// through children that match in order. Regions are taken largest first, and each operator belongs to at most
/// one region.</summary>
public sealed class ExecutionPlanComparison
{
    /// <summary>Regions smaller than this many operators per side are not highlighted †.</summary>
    public const int MinimumRegionSize = 1;

    private readonly Dictionary<ExecutionPlanOperator, ExecutionPlanComparisonRegion> _regions =
        new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<ExecutionPlanOperator, ExecutionPlanOperator> _counterparts =
        new(ReferenceEqualityComparer.Instance);

    private ExecutionPlanComparison(ExecutionPlan top, ExecutionPlan bottom,
        IReadOnlyList<ExecutionPlanComparisonRegion> regions)
    {
        Top = top;
        Bottom = bottom;
        Regions = regions;
        foreach (var region in regions)
        {
            foreach (var (a, b) in region.Pairs)
            {
                _regions[a] = region;
                _regions[b] = region;
                _counterparts[a] = b;
                _counterparts[b] = a;
            }
        }
    }

    public ExecutionPlan Top { get; }

    public ExecutionPlan Bottom { get; }

    /// <summary>Matching regions, largest first and numbered from 1 in that order.</summary>
    public IReadOnlyList<ExecutionPlanComparisonRegion> Regions { get; }

    /// <summary>The region of an operator from either plan, or null when it has no match.</summary>
    public ExecutionPlanComparisonRegion? RegionOf(ExecutionPlanOperator op) =>
        _regions.GetValueOrDefault(op);

    /// <summary>The matched operator of the other plan, or null when <paramref name="op"/> has no match.</summary>
    public ExecutionPlanOperator? CounterpartOf(ExecutionPlanOperator op) =>
        _counterparts.GetValueOrDefault(op);

    /// <summary>Two operators match when they do the same operation on the same object.</summary>
    public static bool Matches(ExecutionPlanOperator a, ExecutionPlanOperator b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        return string.Equals(a.PhysicalOperation, b.PhysicalOperation, StringComparison.OrdinalIgnoreCase)
            && string.Equals(a.LogicalOperation, b.LogicalOperation, StringComparison.OrdinalIgnoreCase)
            && string.Equals(a.FullObjectName ?? a.ObjectName, b.FullObjectName ?? b.ObjectName,
                StringComparison.OrdinalIgnoreCase);
    }

    public static ExecutionPlanComparison Compare(ExecutionPlan top, ExecutionPlan bottom)
    {
        ArgumentNullException.ThrowIfNull(top);
        ArgumentNullException.ThrowIfNull(bottom);
        var topOperators = Operators(top);
        var bottomOperators = Operators(bottom);
        var used = new HashSet<ExecutionPlanOperator>(ReferenceEqualityComparer.Instance);
        var regions = new List<ExecutionPlanComparisonRegion>();

        // Lazy greedy: a pair's region can only shrink as operators are taken, so its last known size is an upper
        // bound. A popped pair whose fresh size still equals its bound is the largest remaining region, ties going
        // to the earliest pair (top plan order, then bottom plan order). Sizes start from a memoized count.
        var sizes = new Dictionary<(ExecutionPlanOperator, ExecutionPlanOperator), int>(PairComparer.Instance);
        var queue = new PriorityQueue<(ExecutionPlanOperator A, ExecutionPlanOperator B), (int Size, int Index)>(
            Comparer<(int Size, int Index)>.Create((x, y) => x.Size != y.Size ? y.Size.CompareTo(x.Size) : x.Index.CompareTo(y.Index)));
        var index = 0;
        foreach (var a in topOperators)
        {
            foreach (var b in bottomOperators)
            {
                if (!Matches(a, b))
                    continue;
                queue.Enqueue((a, b), (Size(a, b, sizes), index++));
            }
        }

        while (queue.TryDequeue(out var pair, out var key))
        {
            if (used.Contains(pair.A) || used.Contains(pair.B))
                continue;
            var grown = Grow(pair.A, pair.B, used);
            if (grown.Count < key.Size)
            {
                queue.Enqueue(pair, (grown.Count, key.Index));
                continue;
            }
            if (grown.Count < MinimumRegionSize)
                break;
            foreach (var (a, b) in grown)
            {
                used.Add(a);
                used.Add(b);
            }
            regions.Add(new ExecutionPlanComparisonRegion(regions.Count + 1, grown));
        }
        return new ExecutionPlanComparison(top, bottom, regions);
    }

    /// <summary>The properties of two matched operators whose values differ, in Properties window order (P2-001
    /// §7.8). Rows present on one side only are included with the other side null.</summary>
    public static IReadOnlyList<ExecutionPlanPropertyDifference> Differences(
        ExecutionPlanOperator top, ExecutionPlanOperator bottom, Func<string, string> localize, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(top);
        ArgumentNullException.ThrowIfNull(bottom);
        var topEntries = ExecutionPlanOperatorProperties.Build(top, localize, culture);
        var bottomEntries = ExecutionPlanOperatorProperties.Build(bottom, localize, culture);
        var bottomById = bottomEntries.ToDictionary(entry => entry.Id);
        var topIds = topEntries.Select(entry => entry.Id).ToHashSet();
        var differences = new List<ExecutionPlanPropertyDifference>();
        foreach (var entry in topEntries)
        {
            var other = bottomById.GetValueOrDefault(entry.Id);
            if (other is null || !string.Equals(entry.Value, other.Value, StringComparison.Ordinal))
                differences.Add(new ExecutionPlanPropertyDifference(entry.Id, entry.Label, entry.Category.Label,
                    entry.Value, other?.Value));
        }
        foreach (var entry in bottomEntries.Where(entry => !topIds.Contains(entry.Id)))
            differences.Add(new ExecutionPlanPropertyDifference(entry.Id, entry.Label, entry.Category.Label, null, entry.Value));
        return differences;
    }

    private static List<ExecutionPlanOperator> Operators(ExecutionPlan plan) =>
        [.. plan.Statements.Where(statement => statement.Root is not null)
            .SelectMany(statement => statement.Root!.Flatten().Select(item => item.Operator))];

    // The size of the region grown from (a, b) while no operator is taken, memoized per pair.
    private static int Size(ExecutionPlanOperator a, ExecutionPlanOperator b,
        Dictionary<(ExecutionPlanOperator, ExecutionPlanOperator), int> sizes)
    {
        if (sizes.TryGetValue((a, b), out var known))
            return known;
        var size = 1;
        foreach (var (x, y) in PairChildren(a, b, used: null))
            size += Size(x, y, sizes);
        sizes[(a, b)] = size;
        return size;
    }

    // Each child of a, in order, takes the first later child of b that is free and matches it.
    private static IEnumerable<(ExecutionPlanOperator, ExecutionPlanOperator)> PairChildren(
        ExecutionPlanOperator a, ExecutionPlanOperator b, HashSet<ExecutionPlanOperator>? used)
    {
        var start = 0;
        foreach (var child in a.Children)
        {
            if (used?.Contains(child) == true)
                continue;
            for (var i = start; i < b.Children.Count; i++)
            {
                var candidate = b.Children[i];
                if (used?.Contains(candidate) != true && Matches(child, candidate))
                {
                    yield return (child, candidate);
                    start = i + 1;
                    break;
                }
            }
        }
    }

    private sealed class PairComparer : IEqualityComparer<(ExecutionPlanOperator, ExecutionPlanOperator)>
    {
        public static readonly PairComparer Instance = new();

        public bool Equals((ExecutionPlanOperator, ExecutionPlanOperator) x, (ExecutionPlanOperator, ExecutionPlanOperator) y) =>
            ReferenceEquals(x.Item1, y.Item1) && ReferenceEquals(x.Item2, y.Item2);

        public int GetHashCode((ExecutionPlanOperator, ExecutionPlanOperator) pair) =>
            HashCode.Combine(RuntimeHelpers.GetHashCode(pair.Item1), RuntimeHelpers.GetHashCode(pair.Item2));
    }

    // The region from (a, b), breadth first, over the free child pairs of each pair.
    private static List<(ExecutionPlanOperator, ExecutionPlanOperator)> Grow(
        ExecutionPlanOperator a, ExecutionPlanOperator b, HashSet<ExecutionPlanOperator> used)
    {
        var pairs = new List<(ExecutionPlanOperator, ExecutionPlanOperator)>();
        var queue = new Queue<(ExecutionPlanOperator, ExecutionPlanOperator)>();
        queue.Enqueue((a, b));
        while (queue.Count > 0)
        {
            var (x, y) = queue.Dequeue();
            pairs.Add((x, y));
            foreach (var child in PairChildren(x, y, used))
                queue.Enqueue(child);
        }
        return pairs;
    }
}
