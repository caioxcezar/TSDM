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

    [Fact]
    public void P2001_3_ParsesOperatorCostsRowSizePredicatesOutputListAndWarnings()
    {
        const string richPlan = """
            <ShowPlanXML xmlns="http://schemas.microsoft.com/sqlserver/2004/07/showplan" Version="1.5">
              <BatchSequence><Batch><Statements>
                <StmtSimple StatementText="SELECT c.Id, o.Total FROM dbo.Customers c JOIN dbo.Orders o ON o.CustomerId = c.Id WHERE o.Total > 10" StatementSubTreeCost="1.0">
                  <QueryPlan>
                    <RelOp NodeId="0" PhysicalOp="Hash Match" LogicalOp="Inner Join" EstimateRows="250" EstimateIO="0.01" EstimateCPU="0.045" AvgRowSize="64" EstimatedTotalSubtreeCost="1.0" Parallel="true" EstimateRebinds="2" EstimateRewinds="1" EstimatedExecutionMode="Batch" ActualExecutionMode="Batch">
                      <OutputList>
                        <ColumnReference Database="[Sales]" Schema="[dbo]" Table="[Customers]" Column="[Id]" />
                        <ColumnReference Database="[Sales]" Schema="[dbo]" Table="[Orders]" Column="[Total]" />
                      </OutputList>
                      <Warnings NoJoinPredicate="true">
                        <SpillToTempDb SpillLevel="1" />
                      </Warnings>
                      <RunTimeInformation>
                        <RunTimeCountersPerThread Thread="1" ActualRows="120" ActualExecutions="1" ActualElapsedms="18" ActualCPUms="12" />
                        <RunTimeCountersPerThread Thread="2" ActualRows="130" ActualExecutions="1" ActualElapsedms="25" ActualCPUms="15" />
                      </RunTimeInformation>
                      <Hash>
                        <RelOp NodeId="1" PhysicalOp="Index Seek" LogicalOp="Index Seek" EstimateRows="500" EstimateIO="0.003125" EstimateCPU="0.000707" AvgRowSize="32" EstimatedTotalSubtreeCost="0.2" Parallel="false" EstimatedExecutionMode="Row">
                          <OutputList>
                            <ColumnReference Table="[Orders]" Column="[Total]" />
                          </OutputList>
                          <Warnings>
                            <ColumnsWithNoStatistics>
                              <ColumnReference Table="[Orders]" Column="[Total]" />
                            </ColumnsWithNoStatistics>
                            <PlanAffectingConvert ConvertIssue="Cardinality Estimate" Expression="CONVERT_IMPLICIT(int,[Orders].[Total],0)" />
                          </Warnings>
                          <IndexScan Ordered="true" ScanDirection="FORWARD" Storage="RowStore">
                            <Object Database="[Sales]" Schema="[dbo]" Table="[Orders]" Index="[IX_Orders_Customer]" Storage="RowStore" />
                            <SeekPredicates>
                              <SeekPredicateNew>
                                <SeekKeys>
                                  <Prefix ScanType="EQ">
                                    <RangeColumns>
                                      <ColumnReference Table="[Orders]" Column="[CustomerId]" />
                                    </RangeColumns>
                                    <RangeExpressions>
                                      <ScalarOperator ScalarString="[Customers].[Id]" />
                                    </RangeExpressions>
                                  </Prefix>
                                </SeekKeys>
                              </SeekPredicateNew>
                            </SeekPredicates>
                            <Predicate>
                              <ScalarOperator ScalarString="[Orders].[Total]&gt;(10)" />
                            </Predicate>
                          </IndexScan>
                        </RelOp>
                      </Hash>
                    </RelOp>
                  </QueryPlan>
                </StmtSimple>
              </Statements></Batch></BatchSequence>
            </ShowPlanXML>
            """;

        var plan = ExecutionPlan.Parse(richPlan);
        Assert.True(plan.IsActual);
        var root = Assert.Single(plan.Statements).Root!;
        Assert.Equal(0.01, root.EstimatedIoCost);
        Assert.Equal(0.045, root.EstimatedCpuCost);
        Assert.Equal(64, root.EstimatedRowSize);
        Assert.Equal(2, root.EstimatedRebinds);
        Assert.Equal(1, root.EstimatedRewinds);
        Assert.Equal(4, root.EstimatedExecutions);
        Assert.True(root.Parallel);
        Assert.Equal("Batch", root.EstimatedExecutionMode);
        Assert.Equal("Batch", root.ActualExecutionMode);
        Assert.Equal(250, root.ActualRows);
        Assert.Equal(2, root.ActualExecutions);
        Assert.Equal(25, root.ActualElapsedMs);
        Assert.Equal(27, root.ActualCpuMs);
        Assert.Equal(250 * 64, root.EstimatedDataSizeBytes);
        Assert.Equal(250 * 64, root.ActualDataSizeBytes);
        Assert.Equal(["[Sales].[dbo].[Customers].[Id]", "[Sales].[dbo].[Orders].[Total]"], root.OutputList);
        Assert.True(root.HasWarnings);
        Assert.Equal(["No Join Predicate", "Spill to TempDb (level 1)"], root.Warnings);
        // Child operator's object and predicate must not leak onto the parent.
        Assert.Null(root.ObjectName);
        Assert.Null(root.FullObjectName);
        Assert.Null(root.Predicate);
        Assert.Null(root.SeekPredicates);

        var child = Assert.Single(root.Children);
        Assert.Equal("[Orders].[IX_Orders_Customer]", child.ObjectName);
        Assert.Equal("[Sales].[dbo].[Orders].[IX_Orders_Customer]", child.FullObjectName);
        Assert.Equal("RowStore", child.Storage);
        Assert.True(child.Ordered);
        Assert.Equal("FORWARD", child.ScanDirection);
        Assert.Equal("[Orders].[Total]>(10)", child.Predicate);
        Assert.Equal("Prefix: [Orders].[CustomerId] = [Customers].[Id]", child.SeekPredicates);
        Assert.Equal(["[Orders].[Total]"], child.OutputList);
        Assert.Equal(
            [
                "Columns With No Statistics: [Orders].[Total]",
                "Type conversion in expression (CONVERT_IMPLICIT(int,[Orders].[Total],0)) may affect Cardinality Estimate"
            ],
            child.Warnings);
    }

    [Fact]
    public void P2001_5_SingleDocumentPlanRoundTripsThroughToXml()
    {
        var original = ExecutionPlan.Parse(JoinPlan);
        var xml = original.ToXml();

        Assert.Equal(JoinPlan, xml);
        var reopened = ExecutionPlan.Parse(xml);
        Assert.False(reopened.IsActual);
        var statement = Assert.Single(reopened.Statements);
        Assert.Equal(original.Statements[0].Text, statement.Text);
        Assert.Equal(1.0, statement.RelativeCost);
        Assert.Equal("Hash Match", statement.Root!.PhysicalOperation);
        Assert.Equal(2, statement.Root.Children.Count);
    }

    [Fact]
    public void P2001_5_MultiBatchActualPlanMergesIntoSingleShowPlanXmlAndPreservesBatches()
    {
        var original = ExecutionPlan.Parse([
            [ActualScan("SELECT 1", 0.25, 3), ActualScan("SELECT 2", 0.75, 5)],
            [ActualScan("SELECT 3", 2.0, 9)]
        ]);

        var mergedXml = original.ToXml();
        var reopened = ExecutionPlan.Parse(mergedXml);

        Assert.True(reopened.IsActual);
        Assert.Equal([0, 0, 1], reopened.Statements.Select(s => s.Batch));
        Assert.Equal(["SELECT 1", "SELECT 2", "SELECT 3"], reopened.Statements.Select(s => s.Text));
        Assert.Equal([0.25, 0.75, 1.0], reopened.Statements.Select(s => s.RelativeCost));
        Assert.Equal([3L, 5L, 9L], reopened.Statements.Select(s => s.Root!.ActualRows));
    }

    [Fact]
    public void P2001_5_TryParseAndLooksLikeShowplanXml()
    {
        var withDeclaration = "<?xml version=\"1.0\" encoding=\"utf-16\"?>\n" + JoinPlan;

        Assert.True(ExecutionPlan.LooksLikeShowplanXml(JoinPlan));
        Assert.True(ExecutionPlan.LooksLikeShowplanXml(withDeclaration));
        Assert.False(ExecutionPlan.LooksLikeShowplanXml("<root />"));
        Assert.False(ExecutionPlan.LooksLikeShowplanXml("SELECT 1"));
        Assert.False(ExecutionPlan.LooksLikeShowplanXml(null));

        Assert.True(ExecutionPlan.TryParse(withDeclaration, out var plan));
        Assert.NotNull(plan);
        Assert.Single(plan!.Statements);

        Assert.False(ExecutionPlan.TryParse("<root />", out var invalid));
        Assert.Null(invalid);
        Assert.False(ExecutionPlan.TryParse("not xml", out var broken));
        Assert.Null(broken);
    }
}
