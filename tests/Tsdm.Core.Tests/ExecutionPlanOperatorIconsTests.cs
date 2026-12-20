using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

/// <summary>P2-001 §4 execution plan operator icon resolver (issue #263).</summary>
public sealed class ExecutionPlanOperatorIconsTests
{
    [Fact]
    public void P04_EveryIconKindHasUniqueKnownKey()
    {
        var kinds = Enum.GetValues<ExecutionPlanOperatorIconKind>();
        var keys = kinds.Select(ExecutionPlanOperatorIcons.KeyFor).ToArray();

        Assert.Equal(kinds.Length, keys.Distinct(StringComparer.Ordinal).Count());
        foreach (var key in keys)
        {
            Assert.False(string.IsNullOrWhiteSpace(key));
            Assert.True(ExecutionPlanOperatorIcons.IsKnownKey(key), $"Key '{key}' should be recognized.");
        }

        Assert.False(ExecutionPlanOperatorIcons.IsKnownKey(null));
        Assert.False(ExecutionPlanOperatorIcons.IsKnownKey(""));
        Assert.False(ExecutionPlanOperatorIcons.IsKnownKey("nonexistent-operator"));
    }

    [Theory]
    [InlineData("Table Scan", ExecutionPlanOperatorIconKind.TableScan, "table-scan")]
    [InlineData("Clustered Index Scan", ExecutionPlanOperatorIconKind.ClusteredIndexScan, "clustered-index-scan")]
    [InlineData("Clustered Index Seek", ExecutionPlanOperatorIconKind.ClusteredIndexSeek, "clustered-index-seek")]
    [InlineData("Index Scan", ExecutionPlanOperatorIconKind.IndexScan, "index-scan")]
    [InlineData("Index Scan (NonClustered)", ExecutionPlanOperatorIconKind.IndexScan, "index-scan")]
    [InlineData("Index Seek", ExecutionPlanOperatorIconKind.IndexSeek, "index-seek")]
    [InlineData("Index Seek (NonClustered)", ExecutionPlanOperatorIconKind.IndexSeek, "index-seek")]
    [InlineData("Key Lookup", ExecutionPlanOperatorIconKind.KeyLookup, "key-lookup")]
    [InlineData("Key Lookup (Clustered)", ExecutionPlanOperatorIconKind.KeyLookup, "key-lookup")]
    [InlineData("RID Lookup", ExecutionPlanOperatorIconKind.KeyLookup, "key-lookup")]
    [InlineData("RID Lookup (Heap)", ExecutionPlanOperatorIconKind.KeyLookup, "key-lookup")]
    [InlineData("Columnstore Index Scan", ExecutionPlanOperatorIconKind.ColumnstoreIndexScan, "columnstore-index-scan")]
    [InlineData("Constant Scan", ExecutionPlanOperatorIconKind.ConstantScan, "constant-scan")]
    [InlineData("Deleted Scan", ExecutionPlanOperatorIconKind.ConstantScan, "constant-scan")]
    [InlineData("Inserted Scan", ExecutionPlanOperatorIconKind.ConstantScan, "constant-scan")]
    [InlineData("Table-valued function", ExecutionPlanOperatorIconKind.TableValuedFunction, "table-valued-function")]
    [InlineData("UDX", ExecutionPlanOperatorIconKind.TableValuedFunction, "table-valued-function")]
    [InlineData("Remote Query", ExecutionPlanOperatorIconKind.RemoteQuery, "remote-query")]
    [InlineData("Remote Scan", ExecutionPlanOperatorIconKind.RemoteQuery, "remote-query")]
    [InlineData("Remote Index Seek", ExecutionPlanOperatorIconKind.RemoteQuery, "remote-query")]
    [InlineData("Remote Custom Op", ExecutionPlanOperatorIconKind.RemoteQuery, "remote-query")]
    [InlineData("Nested Loops", ExecutionPlanOperatorIconKind.NestedLoops, "nested-loops")]
    [InlineData("Hash Match", ExecutionPlanOperatorIconKind.HashMatch, "hash-match")]
    [InlineData("Batch Hash Table Build", ExecutionPlanOperatorIconKind.HashMatch, "hash-match")]
    [InlineData("Merge Join", ExecutionPlanOperatorIconKind.MergeJoin, "merge-join")]
    [InlineData("Adaptive Join", ExecutionPlanOperatorIconKind.AdaptiveJoin, "adaptive-join")]
    [InlineData("Concatenation", ExecutionPlanOperatorIconKind.Concatenation, "concatenation")]
    [InlineData("Merge Interval", ExecutionPlanOperatorIconKind.Concatenation, "concatenation")]
    [InlineData("Switch", ExecutionPlanOperatorIconKind.Concatenation, "concatenation")]
    [InlineData("Sort", ExecutionPlanOperatorIconKind.Sort, "sort")]
    [InlineData("Stream Aggregate", ExecutionPlanOperatorIconKind.StreamAggregate, "stream-aggregate")]
    [InlineData("Segment", ExecutionPlanOperatorIconKind.Segment, "segment")]
    [InlineData("Sequence", ExecutionPlanOperatorIconKind.SequenceProject, "sequence-project")]
    [InlineData("Sequence Project", ExecutionPlanOperatorIconKind.SequenceProject, "sequence-project")]
    [InlineData("Window Aggregate", ExecutionPlanOperatorIconKind.WindowAggregate, "window-aggregate")]
    [InlineData("Window Spool", ExecutionPlanOperatorIconKind.WindowAggregate, "window-aggregate")]
    [InlineData("Filter", ExecutionPlanOperatorIconKind.Filter, "filter")]
    [InlineData("Compute Scalar", ExecutionPlanOperatorIconKind.ComputeScalar, "compute-scalar")]
    [InlineData("Top", ExecutionPlanOperatorIconKind.Top, "top")]
    [InlineData("Assert", ExecutionPlanOperatorIconKind.Assert, "assert")]
    [InlineData("Collapse", ExecutionPlanOperatorIconKind.Collapse, "collapse")]
    [InlineData("Split", ExecutionPlanOperatorIconKind.Collapse, "collapse")]
    [InlineData("Bitmap", ExecutionPlanOperatorIconKind.Bitmap, "bitmap")]
    [InlineData("Parallelism", ExecutionPlanOperatorIconKind.Parallelism, "parallelism")]
    [InlineData("Table Spool", ExecutionPlanOperatorIconKind.Spool, "spool")]
    [InlineData("Index Spool", ExecutionPlanOperatorIconKind.Spool, "spool")]
    [InlineData("Row Count Spool", ExecutionPlanOperatorIconKind.Spool, "spool")]
    [InlineData("Custom Spool", ExecutionPlanOperatorIconKind.Spool, "spool")]
    [InlineData("Table Insert", ExecutionPlanOperatorIconKind.Insert, "insert")]
    [InlineData("Clustered Index Insert", ExecutionPlanOperatorIconKind.Insert, "insert")]
    [InlineData("Index Insert", ExecutionPlanOperatorIconKind.Insert, "insert")]
    [InlineData("Columnstore Index Insert", ExecutionPlanOperatorIconKind.Insert, "insert")]
    [InlineData("Table Update", ExecutionPlanOperatorIconKind.Update, "update")]
    [InlineData("Clustered Index Update", ExecutionPlanOperatorIconKind.Update, "update")]
    [InlineData("Clustered Index Merge", ExecutionPlanOperatorIconKind.Update, "update")]
    [InlineData("Table Delete", ExecutionPlanOperatorIconKind.Delete, "delete")]
    [InlineData("Clustered Index Delete", ExecutionPlanOperatorIconKind.Delete, "delete")]
    public void P04_ResolvesPhysicalOperatorsToExpectedIconKindAndKey(
        string physicalOperation,
        ExecutionPlanOperatorIconKind expectedKind,
        string expectedKey)
    {
        Assert.Equal(expectedKind, ExecutionPlanOperatorIcons.ResolveKind(physicalOperation));
        Assert.Equal(expectedKey, ExecutionPlanOperatorIcons.ResolveKey(physicalOperation));
        Assert.Equal(expectedKey, ExecutionPlanOperatorIcons.ResolveKey($"  {physicalOperation.ToLowerInvariant()}  "));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Unknown Future Operator")]
    [InlineData("Catchall")]
    public void P04_UnknownOrBlankPhysicalOperationFallsBackToGeneric(string? physicalOperation)
    {
        Assert.Equal(ExecutionPlanOperatorIconKind.Generic, ExecutionPlanOperatorIcons.ResolveKind(physicalOperation));
        Assert.Equal(ExecutionPlanOperatorIcons.FallbackKey, ExecutionPlanOperatorIcons.ResolveKey(physicalOperation));
    }

    [Fact]
    public void P04_OperatorOverloadResolvesFromPhysicalOperationAndHandlesNull()
    {
        var op = new ExecutionPlanOperator(0, "Hash Match", "Inner Join", null, 10, 0.1, 0.1, null, null, []);
        Assert.Equal(ExecutionPlanOperatorIconKind.HashMatch, ExecutionPlanOperatorIcons.ResolveKind(op));
        Assert.Equal("hash-match", ExecutionPlanOperatorIcons.ResolveKey(op));

        Assert.Equal(ExecutionPlanOperatorIconKind.Generic, ExecutionPlanOperatorIcons.ResolveKind((ExecutionPlanOperator?)null));
        Assert.Equal("generic", ExecutionPlanOperatorIcons.ResolveKey((ExecutionPlanOperator?)null));
    }
}
