namespace Tsdm.Core;

/// <summary>TSDM's original icon set for graphical execution plan operators (P2-001 §4; OQ-029).</summary>
public enum ExecutionPlanOperatorIconKind
{
    Generic,
    TableScan,
    ClusteredIndexScan,
    ClusteredIndexSeek,
    IndexScan,
    IndexSeek,
    KeyLookup,
    ColumnstoreIndexScan,
    ConstantScan,
    TableValuedFunction,
    RemoteQuery,
    NestedLoops,
    HashMatch,
    MergeJoin,
    AdaptiveJoin,
    Concatenation,
    Sort,
    StreamAggregate,
    Segment,
    SequenceProject,
    WindowAggregate,
    Filter,
    ComputeScalar,
    Top,
    Assert,
    Collapse,
    Bitmap,
    Parallelism,
    Spool,
    Insert,
    Update,
    Delete
}

/// <summary>Maps SQL Server showplan physical operator names to TSDM's original icon set (P2-001 §4).</summary>
public static class ExecutionPlanOperatorIcons
{
    /// <summary>Fallback icon key for unrecognized or custom physical operators.</summary>
    public const string FallbackKey = "generic";

    private static readonly Dictionary<string, ExecutionPlanOperatorIconKind> ExactMap =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["Table Scan"] = ExecutionPlanOperatorIconKind.TableScan,
            ["Log Row Scan"] = ExecutionPlanOperatorIconKind.TableScan,
            ["Parameter Table Scan"] = ExecutionPlanOperatorIconKind.TableScan,

            ["Clustered Index Scan"] = ExecutionPlanOperatorIconKind.ClusteredIndexScan,
            ["Clustered Index Seek"] = ExecutionPlanOperatorIconKind.ClusteredIndexSeek,

            ["Index Scan"] = ExecutionPlanOperatorIconKind.IndexScan,
            ["XML Index Scan"] = ExecutionPlanOperatorIconKind.IndexScan,
            ["Spatial Index Scan"] = ExecutionPlanOperatorIconKind.IndexScan,
            ["Index Seek"] = ExecutionPlanOperatorIconKind.IndexSeek,

            ["Key Lookup"] = ExecutionPlanOperatorIconKind.KeyLookup,
            ["RID Lookup"] = ExecutionPlanOperatorIconKind.KeyLookup,

            ["Columnstore Index Scan"] = ExecutionPlanOperatorIconKind.ColumnstoreIndexScan,

            ["Constant Scan"] = ExecutionPlanOperatorIconKind.ConstantScan,
            ["Deleted Scan"] = ExecutionPlanOperatorIconKind.ConstantScan,
            ["Inserted Scan"] = ExecutionPlanOperatorIconKind.ConstantScan,

            ["Table-valued function"] = ExecutionPlanOperatorIconKind.TableValuedFunction,
            ["UDX"] = ExecutionPlanOperatorIconKind.TableValuedFunction,

            ["Remote Query"] = ExecutionPlanOperatorIconKind.RemoteQuery,
            ["Remote Scan"] = ExecutionPlanOperatorIconKind.RemoteQuery,
            ["Remote Index Scan"] = ExecutionPlanOperatorIconKind.RemoteQuery,
            ["Remote Index Seek"] = ExecutionPlanOperatorIconKind.RemoteQuery,
            ["Remote Insert"] = ExecutionPlanOperatorIconKind.RemoteQuery,
            ["Remote Update"] = ExecutionPlanOperatorIconKind.RemoteQuery,
            ["Remote Delete"] = ExecutionPlanOperatorIconKind.RemoteQuery,

            ["Nested Loops"] = ExecutionPlanOperatorIconKind.NestedLoops,
            ["Hash Match"] = ExecutionPlanOperatorIconKind.HashMatch,
            ["Batch Hash Table Build"] = ExecutionPlanOperatorIconKind.HashMatch,
            ["Merge Join"] = ExecutionPlanOperatorIconKind.MergeJoin,
            ["Adaptive Join"] = ExecutionPlanOperatorIconKind.AdaptiveJoin,

            ["Concatenation"] = ExecutionPlanOperatorIconKind.Concatenation,
            ["Merge Interval"] = ExecutionPlanOperatorIconKind.Concatenation,
            ["Switch"] = ExecutionPlanOperatorIconKind.Concatenation,

            ["Sort"] = ExecutionPlanOperatorIconKind.Sort,
            ["Stream Aggregate"] = ExecutionPlanOperatorIconKind.StreamAggregate,
            ["Segment"] = ExecutionPlanOperatorIconKind.Segment,
            ["Sequence"] = ExecutionPlanOperatorIconKind.SequenceProject,
            ["Sequence Project"] = ExecutionPlanOperatorIconKind.SequenceProject,
            ["Window Aggregate"] = ExecutionPlanOperatorIconKind.WindowAggregate,
            ["Window Spool"] = ExecutionPlanOperatorIconKind.WindowAggregate,

            ["Filter"] = ExecutionPlanOperatorIconKind.Filter,
            ["Compute Scalar"] = ExecutionPlanOperatorIconKind.ComputeScalar,
            ["Top"] = ExecutionPlanOperatorIconKind.Top,
            ["Assert"] = ExecutionPlanOperatorIconKind.Assert,
            ["Collapse"] = ExecutionPlanOperatorIconKind.Collapse,
            ["Split"] = ExecutionPlanOperatorIconKind.Collapse,
            ["Bitmap"] = ExecutionPlanOperatorIconKind.Bitmap,
            ["Parallelism"] = ExecutionPlanOperatorIconKind.Parallelism,

            ["Table Spool"] = ExecutionPlanOperatorIconKind.Spool,
            ["Index Spool"] = ExecutionPlanOperatorIconKind.Spool,
            ["Row Count Spool"] = ExecutionPlanOperatorIconKind.Spool,

            ["Table Insert"] = ExecutionPlanOperatorIconKind.Insert,
            ["Clustered Index Insert"] = ExecutionPlanOperatorIconKind.Insert,
            ["Index Insert"] = ExecutionPlanOperatorIconKind.Insert,
            ["Columnstore Index Insert"] = ExecutionPlanOperatorIconKind.Insert,
            ["Online Index Insert"] = ExecutionPlanOperatorIconKind.Insert,

            ["Table Update"] = ExecutionPlanOperatorIconKind.Update,
            ["Clustered Index Update"] = ExecutionPlanOperatorIconKind.Update,
            ["Index Update"] = ExecutionPlanOperatorIconKind.Update,
            ["Table Merge"] = ExecutionPlanOperatorIconKind.Update,
            ["Clustered Index Merge"] = ExecutionPlanOperatorIconKind.Update,
            ["Index Merge"] = ExecutionPlanOperatorIconKind.Update,
            ["Columnstore Index Merge"] = ExecutionPlanOperatorIconKind.Update,

            ["Table Delete"] = ExecutionPlanOperatorIconKind.Delete,
            ["Clustered Index Delete"] = ExecutionPlanOperatorIconKind.Delete,
            ["Index Delete"] = ExecutionPlanOperatorIconKind.Delete,
            ["Columnstore Index Delete"] = ExecutionPlanOperatorIconKind.Delete
        };

    private static readonly HashSet<string> KnownKeys = Enum.GetValues<ExecutionPlanOperatorIconKind>()
        .Select(KeyFor)
        .ToHashSet(StringComparer.Ordinal);

    /// <summary>Returns true when <paramref name="iconKey"/> is a recognized operator icon key (including <c>generic</c>).</summary>
    public static bool IsKnownKey(string? iconKey) =>
        !string.IsNullOrEmpty(iconKey) && KnownKeys.Contains(iconKey);

    /// <summary>Resolves a showplan physical operation name to its TSDM icon kind, falling back to
    /// <see cref="ExecutionPlanOperatorIconKind.Generic"/> when unrecognized.</summary>
    public static ExecutionPlanOperatorIconKind ResolveKind(string? physicalOperation)
    {
        if (string.IsNullOrWhiteSpace(physicalOperation))
            return ExecutionPlanOperatorIconKind.Generic;

        var trimmed = physicalOperation.Trim();
        if (ExactMap.TryGetValue(trimmed, out var exact))
            return exact;

        var qualifierStart = trimmed.IndexOf('(', StringComparison.Ordinal);
        if (qualifierStart > 0)
        {
            var baseName = trimmed[..qualifierStart].TrimEnd();
            if (ExactMap.TryGetValue(baseName, out var stripped))
                return stripped;
        }

        if (trimmed.StartsWith("Remote ", StringComparison.OrdinalIgnoreCase))
            return ExecutionPlanOperatorIconKind.RemoteQuery;
        if (trimmed.EndsWith(" Spool", StringComparison.OrdinalIgnoreCase))
            return ExecutionPlanOperatorIconKind.Spool;
        if (trimmed.EndsWith(" Insert", StringComparison.OrdinalIgnoreCase))
            return ExecutionPlanOperatorIconKind.Insert;
        if (trimmed.EndsWith(" Update", StringComparison.OrdinalIgnoreCase)
            || trimmed.EndsWith(" Merge", StringComparison.OrdinalIgnoreCase))
            return ExecutionPlanOperatorIconKind.Update;
        if (trimmed.EndsWith(" Delete", StringComparison.OrdinalIgnoreCase))
            return ExecutionPlanOperatorIconKind.Delete;

        return ExecutionPlanOperatorIconKind.Generic;
    }

    /// <summary>Resolves an <see cref="ExecutionPlanOperator"/> to its TSDM icon kind.</summary>
    public static ExecutionPlanOperatorIconKind ResolveKind(ExecutionPlanOperator? op) =>
        op is null ? ExecutionPlanOperatorIconKind.Generic : ResolveKind(op.PhysicalOperation);

    /// <summary>Returns the asset key (filename stem) for <paramref name="kind"/>.</summary>
    public static string KeyFor(ExecutionPlanOperatorIconKind kind) => kind switch
    {
        ExecutionPlanOperatorIconKind.TableScan => "table-scan",
        ExecutionPlanOperatorIconKind.ClusteredIndexScan => "clustered-index-scan",
        ExecutionPlanOperatorIconKind.ClusteredIndexSeek => "clustered-index-seek",
        ExecutionPlanOperatorIconKind.IndexScan => "index-scan",
        ExecutionPlanOperatorIconKind.IndexSeek => "index-seek",
        ExecutionPlanOperatorIconKind.KeyLookup => "key-lookup",
        ExecutionPlanOperatorIconKind.ColumnstoreIndexScan => "columnstore-index-scan",
        ExecutionPlanOperatorIconKind.ConstantScan => "constant-scan",
        ExecutionPlanOperatorIconKind.TableValuedFunction => "table-valued-function",
        ExecutionPlanOperatorIconKind.RemoteQuery => "remote-query",
        ExecutionPlanOperatorIconKind.NestedLoops => "nested-loops",
        ExecutionPlanOperatorIconKind.HashMatch => "hash-match",
        ExecutionPlanOperatorIconKind.MergeJoin => "merge-join",
        ExecutionPlanOperatorIconKind.AdaptiveJoin => "adaptive-join",
        ExecutionPlanOperatorIconKind.Concatenation => "concatenation",
        ExecutionPlanOperatorIconKind.Sort => "sort",
        ExecutionPlanOperatorIconKind.StreamAggregate => "stream-aggregate",
        ExecutionPlanOperatorIconKind.Segment => "segment",
        ExecutionPlanOperatorIconKind.SequenceProject => "sequence-project",
        ExecutionPlanOperatorIconKind.WindowAggregate => "window-aggregate",
        ExecutionPlanOperatorIconKind.Filter => "filter",
        ExecutionPlanOperatorIconKind.ComputeScalar => "compute-scalar",
        ExecutionPlanOperatorIconKind.Top => "top",
        ExecutionPlanOperatorIconKind.Assert => "assert",
        ExecutionPlanOperatorIconKind.Collapse => "collapse",
        ExecutionPlanOperatorIconKind.Bitmap => "bitmap",
        ExecutionPlanOperatorIconKind.Parallelism => "parallelism",
        ExecutionPlanOperatorIconKind.Spool => "spool",
        ExecutionPlanOperatorIconKind.Insert => "insert",
        ExecutionPlanOperatorIconKind.Update => "update",
        ExecutionPlanOperatorIconKind.Delete => "delete",
        _ => FallbackKey
    };

    /// <summary>Resolves a showplan physical operation name to its asset key.</summary>
    public static string ResolveKey(string? physicalOperation) =>
        KeyFor(ResolveKind(physicalOperation));

    /// <summary>Resolves an <see cref="ExecutionPlanOperator"/> to its asset key.</summary>
    public static string ResolveKey(ExecutionPlanOperator? op) =>
        KeyFor(ResolveKind(op));
}
