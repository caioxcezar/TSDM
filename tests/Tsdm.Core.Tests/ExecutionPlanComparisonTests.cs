using System.Globalization;
using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

/// <summary>P2-001 §7.8 Compare Showplan matching regions and Showplan Analysis differences (issue #279).</summary>
public sealed class ExecutionPlanComparisonTests
{
    private static string Localize(string key) =>
        Localizer.CoreStrings.GetString(key, CultureInfo.InvariantCulture) ?? key;

    private static string Plan(string joinOperator, string aggregateRows, string extraStatement = "") => $"""
        <ShowPlanXML xmlns="http://schemas.microsoft.com/sqlserver/2004/07/showplan" Version="1.5">
          <BatchSequence><Batch><Statements>
            <StmtSimple StatementText="SELECT * FROM dbo.Customers c JOIN dbo.Orders o ON o.CustomerId = c.Id;" StatementSubTreeCost="0.3">
              <QueryPlan>
                <RelOp NodeId="0" PhysicalOp="{joinOperator}" LogicalOp="Inner Join" EstimateRows="500" EstimatedTotalSubtreeCost="0.3">
                  <Hash>
                    <RelOp NodeId="1" PhysicalOp="Clustered Index Scan" LogicalOp="Clustered Index Scan" EstimateRows="100" EstimatedTotalSubtreeCost="0.05">
                      <IndexScan><Object Table="[Customers]" Index="[PK_Customers]" /></IndexScan>
                    </RelOp>
                    <RelOp NodeId="2" PhysicalOp="Index Seek" LogicalOp="Index Seek" EstimateRows="5000" EstimatedTotalSubtreeCost="0.15">
                      <IndexScan><Object Table="[Orders]" Index="[IX_Orders_Customer]" /></IndexScan>
                    </RelOp>
                  </Hash>
                </RelOp>
              </QueryPlan>
            </StmtSimple>
            <StmtSimple StatementText="SELECT COUNT(*) FROM dbo.Orders;" StatementSubTreeCost="0.9">
              <QueryPlan>
                <RelOp NodeId="0" PhysicalOp="Stream Aggregate" LogicalOp="Aggregate" EstimateRows="1" EstimatedTotalSubtreeCost="0.9">
                  <StreamAggregate>
                    <RelOp NodeId="1" PhysicalOp="Clustered Index Scan" LogicalOp="Clustered Index Scan" EstimateRows="{aggregateRows}" EstimatedTotalSubtreeCost="0.85">
                      <IndexScan><Object Table="[Orders]" Index="[PK_Orders]" /></IndexScan>
                    </RelOp>
                  </StreamAggregate>
                </RelOp>
              </QueryPlan>
            </StmtSimple>
            {extraStatement}
          </Statements></Batch></BatchSequence>
        </ShowPlanXML>
        """;

    private static ExecutionPlanOperator Node(ExecutionPlan plan, int statement, int nodeId) =>
        plan.Statements[statement].Root!.Flatten().Select(item => item.Operator).Single(op => op.NodeId == nodeId);

    [Fact]
    public void P2001_7_MatchingRegionsAreConnectedSubtreesLargestFirst()
    {
        var top = ExecutionPlan.Parse(Plan("Hash Match", "5000"));
        var bottom = ExecutionPlan.Parse(Plan("Nested Loops", "7000"));

        var comparison = ExecutionPlanComparison.Compare(top, bottom);

        // The aggregate and its scan match as one region; the joins differ, so each join input is its own region.
        Assert.Equal([2, 1, 1], comparison.Regions.Select(region => region.Pairs.Count));
        Assert.Equal([1, 2, 3], comparison.Regions.Select(region => region.Number));
        var first = comparison.Regions[0];
        Assert.Same(Node(top, 1, 0), first.Pairs[0].Top);
        Assert.Same(Node(bottom, 1, 0), first.Pairs[0].Bottom);
        Assert.Same(Node(top, 1, 1), first.Pairs[1].Top);

        Assert.Null(comparison.RegionOf(Node(top, 0, 0)));
        Assert.Null(comparison.RegionOf(Node(bottom, 0, 0)));
        Assert.Null(comparison.CounterpartOf(Node(top, 0, 0)));
        Assert.Same(Node(bottom, 0, 2), comparison.CounterpartOf(Node(top, 0, 2)));
        Assert.Same(Node(top, 0, 2), comparison.CounterpartOf(Node(bottom, 0, 2)));
        Assert.Same(comparison.RegionOf(Node(top, 0, 1)), comparison.RegionOf(Node(bottom, 0, 1)));
        Assert.NotSame(comparison.RegionOf(Node(top, 0, 1)), comparison.RegionOf(Node(top, 0, 2)));
    }

    [Fact]
    public void P2001_7_IdenticalPlansFormOneRegionPerStatement()
    {
        var comparison = ExecutionPlanComparison.Compare(
            ExecutionPlan.Parse(Plan("Hash Match", "5000")), ExecutionPlan.Parse(Plan("Hash Match", "5000")));

        Assert.Equal([3, 2], comparison.Regions.Select(region => region.Pairs.Count));
    }

    [Fact]
    public void P2001_7_EachOperatorBelongsToAtMostOneRegion()
    {
        // The bottom plan repeats the aggregate statement: only one copy can match the top plan's aggregate.
        const string Repeat = """
            <StmtSimple StatementText="SELECT COUNT(*) FROM dbo.Orders;" StatementSubTreeCost="0.9">
              <QueryPlan>
                <RelOp NodeId="0" PhysicalOp="Stream Aggregate" LogicalOp="Aggregate" EstimateRows="1" EstimatedTotalSubtreeCost="0.9">
                  <StreamAggregate>
                    <RelOp NodeId="1" PhysicalOp="Clustered Index Scan" LogicalOp="Clustered Index Scan" EstimateRows="5000" EstimatedTotalSubtreeCost="0.85">
                      <IndexScan><Object Table="[Orders]" Index="[PK_Orders]" /></IndexScan>
                    </RelOp>
                  </StreamAggregate>
                </RelOp>
              </QueryPlan>
            </StmtSimple>
            """;
        var top = ExecutionPlan.Parse(Plan("Hash Match", "5000"));
        var bottom = ExecutionPlan.Parse(Plan("Hash Match", "5000", Repeat));

        var comparison = ExecutionPlanComparison.Compare(top, bottom);

        var paired = comparison.Regions.SelectMany(region => region.Pairs).ToList();
        Assert.Equal(paired.Count, paired.Select(pair => pair.Top).Distinct(ReferenceEqualityComparer.Instance).Count());
        Assert.Equal(paired.Count, paired.Select(pair => pair.Bottom).Distinct(ReferenceEqualityComparer.Instance).Count());
        Assert.Equal(5, paired.Count);
        Assert.Null(comparison.RegionOf(Node(bottom, 2, 0)));
    }

    [Fact]
    public void P2001_7_OperatorsOnDifferentObjectsDoNotMatch()
    {
        var a = Node(ExecutionPlan.Parse(Plan("Hash Match", "5000")), 0, 1);
        var b = Node(ExecutionPlan.Parse(Plan("Hash Match", "5000")), 1, 1);

        Assert.True(ExecutionPlanComparison.Matches(a, a));
        Assert.False(ExecutionPlanComparison.Matches(a, b));
    }

    [Fact]
    public void P2001_7_DifferencesListOnlyPropertiesWhoseValuesDiffer()
    {
        var top = Node(ExecutionPlan.Parse(Plan("Hash Match", "5000")), 1, 1);
        var bottom = Node(ExecutionPlan.Parse(Plan("Hash Match", "7000")), 1, 1);

        var differences = ExecutionPlanComparison.Differences(top, bottom, Localize, CultureInfo.InvariantCulture);

        var rows = Assert.Single(differences, difference => difference.Id == "EstimatedRows");
        Assert.Equal("5,000", rows.Top);
        Assert.Equal("7,000", rows.Bottom);
        Assert.DoesNotContain(differences, difference => difference.Id == "PhysicalOperation");
        Assert.DoesNotContain(differences, difference => difference.Id == "Object");
        Assert.Empty(ExecutionPlanComparison.Differences(top, top, Localize, CultureInfo.InvariantCulture));
    }

    [Fact]
    public void P2001_7_DifferencesIncludePropertiesPresentOnOneSide()
    {
        var top = Node(ExecutionPlan.Parse(Plan("Hash Match", "5000")), 1, 1);
        var bottom = top with { Predicate = "[o].[Id] > (0)" };

        var differences = ExecutionPlanComparison.Differences(top, bottom, Localize, CultureInfo.InvariantCulture);

        var predicate = Assert.Single(differences);
        Assert.Equal("Predicate", predicate.Id);
        Assert.Null(predicate.Top);
        Assert.Equal("[o].[Id] > (0)", predicate.Bottom);
    }

    private static ExecutionPlanOperator Chain(int length, int nodeId = 0) =>
        new(nodeId, "Compute Scalar", "Compute Scalar", null, 1, length, 1, null, null,
            length > 1 ? [Chain(length - 1, nodeId + 1)] : []);

    private static ExecutionPlan Single(ExecutionPlanOperator root) =>
        ExecutionPlan.Live([new ExecutionPlanStatement(0, "SELECT 1;", 1, 1, root)], []);

    [Fact]
    public void P2001_7_LargePlansWithRepeatedOperatorsCompareQuickly()
    {
        // 600 identical operators per side: every pair matches, so a naive search would grow 360,000 regions per pick.
        var top = Single(Chain(600));
        var bottom = Single(Chain(600));
        var watch = System.Diagnostics.Stopwatch.StartNew();

        var comparison = ExecutionPlanComparison.Compare(top, bottom);

        Assert.InRange(watch.Elapsed.TotalSeconds, 0, 5);
        var region = Assert.Single(comparison.Regions);
        Assert.Equal(600, region.Pairs.Count);
        Assert.All(region.Pairs, pair => Assert.Equal(pair.Top.NodeId, pair.Bottom.NodeId));
    }

    [Fact]
    public void P2001_7_ShorterSideLimitsTheRegionAndTheRestStaysUnmatched()
    {
        var comparison = ExecutionPlanComparison.Compare(Single(Chain(5)), Single(Chain(3)));

        var region = Assert.Single(comparison.Regions);
        Assert.Equal([0, 1, 2], region.Pairs.Select(pair => pair.Top.NodeId));
        Assert.Equal([0, 1, 2], region.Pairs.Select(pair => pair.Bottom.NodeId));
    }
}
