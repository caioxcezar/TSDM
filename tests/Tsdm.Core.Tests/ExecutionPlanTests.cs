using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class ExecutionPlanTests
{
    // A trimmed showplan: a hash join over a clustered index scan and an index seek.
    internal const string JoinPlan = """
        <ShowPlanXML xmlns="http://schemas.microsoft.com/sqlserver/2004/07/showplan" Version="1.5">
          <BatchSequence><Batch><Statements>
            <StmtSimple StatementText="SELECT * FROM dbo.Customers c JOIN dbo.Orders o ON o.CustomerId = c.Id" StatementSubTreeCost="1.0">
              <QueryPlan>
                <RelOp NodeId="0" PhysicalOp="Hash Match" LogicalOp="Inner Join" EstimateRows="40" EstimatedTotalSubtreeCost="1.0">
                  <Hash>
                    <RelOp NodeId="1" PhysicalOp="Clustered Index Scan" LogicalOp="Clustered Index Scan" EstimateRows="10" EstimatedTotalSubtreeCost="0.12">
                      <IndexScan><Object Database="[Sales]" Schema="[dbo]" Table="[Customers]" Index="[PK_Customers]" /></IndexScan>
                    </RelOp>
                    <RelOp NodeId="2" PhysicalOp="Index Seek" LogicalOp="Index Seek" EstimateRows="40" EstimatedTotalSubtreeCost="0.43">
                      <IndexScan><Object Table="[Orders]" Index="[IX_Orders_Customer]" /></IndexScan>
                    </RelOp>
                  </Hash>
                </RelOp>
              </QueryPlan>
            </StmtSimple>
            <StmtSimple StatementText="SET NOCOUNT ON" />
          </Statements></Batch></BatchSequence>
        </ShowPlanXML>
        """;

    internal static string ActualScan(string text, double cost, params int[] threadRows) => $"""
        <ShowPlanXML xmlns="http://schemas.microsoft.com/sqlserver/2004/07/showplan" Version="1.5">
          <BatchSequence><Batch><Statements>
            <StmtSimple StatementText="{text}" StatementSubTreeCost="{cost.ToString(System.Globalization.CultureInfo.InvariantCulture)}">
              <QueryPlan>
                <RelOp NodeId="0" PhysicalOp="Table Scan" LogicalOp="Table Scan" EstimateRows="2.5" EstimatedTotalSubtreeCost="{cost.ToString(System.Globalization.CultureInfo.InvariantCulture)}">
                  <RunTimeInformation>
                    {string.Concat(threadRows.Select((rows, i) => $"<RunTimeCountersPerThread Thread=\"{i}\" ActualRows=\"{rows}\" ActualExecutions=\"1\" />"))}
                  </RunTimeInformation>
                  <TableScan><Object Table="[T]" /></TableScan>
                </RelOp>
              </QueryPlan>
            </StmtSimple>
          </Statements></Batch></BatchSequence>
        </ShowPlanXML>
        """;

    [Fact]
    public void P2001_EstimatedPlanReadsOperatorsCostsAndObjects()
    {
        var plan = ExecutionPlan.Parse(JoinPlan);

        Assert.False(plan.IsActual);
        // SET has no query plan and gets no section.
        var statement = Assert.Single(plan.Statements);
        Assert.Equal(1.0, statement.RelativeCost);
        var root = Assert.IsType<ExecutionPlanOperator>(statement.Root);
        Assert.Equal("Hash Match", root.PhysicalOperation);
        Assert.True(root.ShowsLogicalOperation);
        Assert.Equal(0.45, root.CostFraction, 6);
        Assert.Null(root.ActualRows);
        Assert.Equal(
            [("Hash Match", 0, (string?)null), ("Clustered Index Scan", 1, "[Customers].[PK_Customers]"),
                ("Index Seek", 1, "[Orders].[IX_Orders_Customer]")],
            root.Flatten().Select(item => (item.Operator.PhysicalOperation, item.Depth, item.Operator.ObjectName)));
        Assert.False(root.Children[0].ShowsLogicalOperation);
        Assert.Equal(0.12, root.Children[0].CostFraction, 6);
        Assert.Equal(0.43, root.Children[1].CostFraction, 6);
        Assert.Equal(40, root.Children[1].EstimatedRows);
    }

    [Fact]
    public void P2001_2_ActualPlanSumsActualRowsAcrossThreads()
    {
        var plan = ExecutionPlan.Parse(ActualScan("SELECT * FROM T", 0.5, 3, 4));

        Assert.True(plan.IsActual);
        var root = Assert.Single(plan.Statements).Root!;
        Assert.Equal(7, root.ActualRows);
        Assert.Equal(2, root.ActualExecutions);
        Assert.Equal("[T]", root.ObjectName);
    }

    [Fact]
    public void P2001_RelativeCostIsSharedWithinEachBatch()
    {
        // An actual run returns one document per statement; estimated returns one per batch.
        var plan = ExecutionPlan.Parse([
            [ActualScan("SELECT 1", 0.25, 1), ActualScan("SELECT 2", 0.75, 1)],
            [ActualScan("SELECT 3", 2, 1)]
        ]);

        Assert.Equal([0, 0, 1], plan.Statements.Select(statement => statement.Batch));
        Assert.Equal([0.25, 0.75, 1.0], plan.Statements.Select(statement => statement.RelativeCost));
        Assert.Equal(3, plan.Documents.Count);
    }

    [Fact]
    public void P2001_NonShowplanXmlIsRejected()
    {
        Assert.Throws<FormatException>(() => ExecutionPlan.Parse("<root />"));
        Assert.Throws<FormatException>(() => ExecutionPlan.Parse("not xml"));
    }
}
