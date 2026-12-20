using System.Globalization;
using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

/// <summary>P2-001 operator tooltips and Properties window entries (issue #262).</summary>
public sealed class ExecutionPlanOperatorPropertiesTests
{
    private static string Localize(string key) =>
        Localizer.CoreStrings.GetString(key, CultureInfo.InvariantCulture) ?? key;

    private static ExecutionPlanOperator SampleOperator() =>
        new(
            NodeId: 2,
            PhysicalOperation: "Index Seek",
            LogicalOperation: "Index Seek",
            ObjectName: "[Orders].[IX_Orders_Customer]",
            EstimatedRows: 500,
            EstimatedSubtreeCost: 0.25,
            EstimatedOperatorCost: 0.15,
            ActualRows: 480,
            ActualExecutions: 1,
            Children: [])
        {
            CostFraction = 0.3,
            EstimatedIoCost = 0.003125,
            EstimatedCpuCost = 0.000707,
            EstimatedRowSize = 32,
            EstimatedRebinds = 0,
            EstimatedRewinds = 0,
            Parallel = false,
            EstimatedExecutionMode = "Row",
            ActualExecutionMode = "Row",
            ActualElapsedMs = 14,
            ActualCpuMs = 9,
            FullObjectName = "[Sales].[dbo].[Orders].[IX_Orders_Customer]",
            OutputList = ["[Orders].[Id]", "[Orders].[Total]"],
            Predicate = "[Orders].[Total]>(10)",
            SeekPredicates = "Prefix: [Orders].[CustomerId] = [Customers].[Id]",
            Warnings = ["Columns With No Statistics: [Orders].[Total]"],
            Ordered = true,
            ScanDirection = "FORWARD",
            Storage = "RowStore"
        };

    [Fact]
    public void P2001_3_BuildOperatorPropertiesIncludesCostsRowsObjectPredicatesAndWarnings()
    {
        var entries = ExecutionPlanOperatorProperties.Build(SampleOperator(), Localize, CultureInfo.InvariantCulture);

        Assert.NotEmpty(entries);
        Assert.All(entries, entry =>
        {
            Assert.Equal(PropertyEditorKind.ReadOnly, entry.Editor);
            Assert.False(string.IsNullOrWhiteSpace(entry.Label));
            Assert.False(string.IsNullOrWhiteSpace(entry.Description));
        });

        var values = entries.ToDictionary(e => e.Id, e => e.Value);
        Assert.Equal("2", values["NodeId"]);
        Assert.Equal("Index Seek", values["PhysicalOperation"]);
        Assert.Equal("Index Seek", values["LogicalOperation"]);
        Assert.Equal("False", values["Parallel"]);
        Assert.Equal("Row", values["EstimatedExecutionMode"]);
        Assert.Equal("True", values["Ordered"]);
        Assert.Equal("FORWARD", values["ScanDirection"]);
        Assert.Equal("RowStore", values["Storage"]);
        Assert.Equal("0.15 (30%)", values["EstimatedOperatorCost"]);
        Assert.Equal("0.25", values["EstimatedSubtreeCost"]);
        Assert.Equal("0.003125", values["EstimatedIoCost"]);
        Assert.Equal("0.000707", values["EstimatedCpuCost"]);
        Assert.Equal("500", values["EstimatedRows"]);
        Assert.Equal("1", values["EstimatedExecutions"]);
        Assert.Equal("32 B", values["EstimatedRowSize"]);
        Assert.Equal("15.6 KB", values["EstimatedDataSize"]);
        Assert.Equal("480", values["ActualRows"]);
        Assert.Equal("1", values["ActualExecutions"]);
        Assert.Equal("15 KB", values["ActualDataSize"]);
        Assert.Equal("14 ms", values["ActualElapsedMs"]);
        Assert.Equal("9 ms", values["ActualCpuMs"]);
        Assert.Equal("[Sales].[dbo].[Orders].[IX_Orders_Customer]", values["Object"]);
        Assert.Equal("[Orders].[Id], [Orders].[Total]", values["OutputList"]);
        Assert.Equal("[Orders].[Total]>(10)", values["Predicate"]);
        Assert.Equal("Prefix: [Orders].[CustomerId] = [Customers].[Id]", values["SeekPredicates"]);
        Assert.Equal("Columns With No Statistics: [Orders].[Total]", values["Warnings"]);

        Assert.Equal(
            ["Operation", "Costs", "Rows & Executions", "Object & Predicates", "Warnings"],
            entries.Select(e => e.Category.Label).Distinct());
    }

    [Fact]
    public void P2001_3_BuildOperatorPropertiesReturnsEmptyForNull()
    {
        Assert.Empty(ExecutionPlanOperatorProperties.Build(null, Localize, CultureInfo.InvariantCulture));
    }

    [Fact]
    public void P2001_3_BuildTooltipIncludesRowsCostsPredicatesAndWarnings()
    {
        var tooltip = ExecutionPlanOperatorProperties.BuildTooltip(SampleOperator(), Localize, CultureInfo.InvariantCulture);

        Assert.Equal("Index Seek", tooltip.Title);
        Assert.Null(tooltip.Subtitle);
        var metrics = tooltip.Metrics.ToDictionary(m => m.Label, m => m.Value);
        Assert.Equal("500", metrics["Estimated Number of Rows"]);
        Assert.Equal("480", metrics["Actual Number of Rows"]);
        Assert.Equal("0.003125", metrics["Estimated I/O Cost"]);
        Assert.Equal("0.000707", metrics["Estimated CPU Cost"]);
        Assert.Equal("0.15 (30%)", metrics["Estimated Operator Cost"]);
        Assert.Equal("0.25", metrics["Estimated Subtree Cost"]);
        Assert.Equal("32 B", metrics["Estimated Row Size"]);
        Assert.Equal("15.6 KB", metrics["Estimated Data Size"]);

        var details = tooltip.Details.ToDictionary(d => d.Label, d => d.Value);
        Assert.Equal("[Sales].[dbo].[Orders].[IX_Orders_Customer]", details["Object"]);
        Assert.Equal("[Orders].[Id], [Orders].[Total]", details["Output List"]);
        Assert.Equal("[Orders].[Total]>(10)", details["Predicate"]);
        Assert.Equal("Prefix: [Orders].[CustomerId] = [Customers].[Id]", details["Seek Predicates"]);
        Assert.Equal(["Columns With No Statistics: [Orders].[Total]"], tooltip.Warnings);
    }

    [Fact]
    public void P2001_3_BuildArrowTooltipIncludesRowsRowSizeAndDataSize()
    {
        var child = SampleOperator();
        var root = new ExecutionPlanOperator(0, "Hash Match", "Inner Join", null, 500, 1, 0.75, 480, 1, [child]);
        var layout = ExecutionPlanLayout.Compute(root);
        var edge = Assert.Single(layout.Edges);

        var tooltip = ExecutionPlanOperatorProperties.BuildArrowTooltip(edge, Localize, CultureInfo.InvariantCulture);
        var metrics = tooltip.Metrics.ToDictionary(m => m.Label, m => m.Value);
        Assert.Equal("480", metrics["Actual Number of Rows"]);
        Assert.Equal("500", metrics["Estimated Number of Rows"]);
        Assert.Equal("32 B", metrics["Estimated Row Size"]);
        Assert.Equal("15 KB", metrics["Actual Data Size"]);
        Assert.Equal("15.6 KB", metrics["Estimated Data Size"]);
    }

    [Fact]
    public void P2001_FormatBytesFormatsUnitsCleanly()
    {
        var culture = CultureInfo.InvariantCulture;
        Assert.Equal("0 B", ExecutionPlanOperatorProperties.FormatBytes(0, culture));
        Assert.Equal("512 B", ExecutionPlanOperatorProperties.FormatBytes(512, culture));
        Assert.Equal("2 KB", ExecutionPlanOperatorProperties.FormatBytes(2048, culture));
        Assert.Equal("1.5 KB", ExecutionPlanOperatorProperties.FormatBytes(1536, culture));
        Assert.Equal("2.5 MB", ExecutionPlanOperatorProperties.FormatBytes(2.5 * 1024 * 1024, culture));
        Assert.Equal("1 GB", ExecutionPlanOperatorProperties.FormatBytes(1024d * 1024 * 1024, culture));
    }
}
