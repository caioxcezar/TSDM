using System.Globalization;

namespace Tsdm.Core;

public sealed record ExecutionPlanTooltipRow(string Label, string Value);

public sealed record ExecutionPlanOperatorTooltip(
    string Title,
    string? Subtitle,
    IReadOnlyList<ExecutionPlanTooltipRow> Metrics,
    IReadOnlyList<ExecutionPlanTooltipRow> Details,
    IReadOnlyList<string> Warnings);

public sealed record ExecutionPlanArrowTooltip(
    IReadOnlyList<ExecutionPlanTooltipRow> Metrics);

/// <summary>Builds Properties window rows and structured hover tooltips for execution plan operators and
/// data-flow arrows (P2-001 §5, §11 #3; SH-008 §7; OQ-029).</summary>
public static class ExecutionPlanOperatorProperties
{
    public const string OperationCategory = "Operation";
    public const string CostsCategory = "Costs";
    public const string RowsCategory = "Rows";
    public const string DetailsCategory = "Details";
    public const string WarningsCategory = "Warnings";

    /// <summary>Builds categorized read-only Properties window entries for <paramref name="op"/>,
    /// or an empty list when <paramref name="op"/> is null.</summary>
    public static IReadOnlyList<PropertyGridEntry> Build(
        ExecutionPlanOperator? op, Func<string, string> localize, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(localize);
        ArgumentNullException.ThrowIfNull(culture);
        if (op is null)
            return [];

        var operation = new PropertyCategory(OperationCategory, localize("ExecutionPlanPropertyCategoryOperation"));
        var costs = new PropertyCategory(CostsCategory, localize("ExecutionPlanPropertyCategoryCosts"));
        var rows = new PropertyCategory(RowsCategory, localize("ExecutionPlanPropertyCategoryRows"));
        var details = new PropertyCategory(DetailsCategory, localize("ExecutionPlanPropertyCategoryDetails"));
        var warnings = new PropertyCategory(WarningsCategory, localize("ExecutionPlanPropertyCategoryWarnings"));

        var entries = new List<PropertyGridEntry>();

        void Add(string id, PropertyCategory category, string value) =>
            entries.Add(new PropertyGridEntry(
                id,
                localize("ExecutionPlanProperty" + id),
                category,
                localize("ExecutionPlanProperty" + id + "Description"),
                value));

        Add("NodeId", operation, op.NodeId.ToString(culture));
        Add("PhysicalOperation", operation, op.PhysicalOperation);
        Add("LogicalOperation", operation, op.LogicalOperation);
        Add("Parallel", operation, localize(op.Parallel ? "ExecutionPlanPropertyTrue" : "ExecutionPlanPropertyFalse"));
        if (!string.IsNullOrEmpty(op.EstimatedExecutionMode))
            Add("EstimatedExecutionMode", operation, op.EstimatedExecutionMode);
        if (!string.IsNullOrEmpty(op.ActualExecutionMode))
            Add("ActualExecutionMode", operation, op.ActualExecutionMode);
        if (op.Ordered is { } ordered)
            Add("Ordered", operation, localize(ordered ? "ExecutionPlanPropertyTrue" : "ExecutionPlanPropertyFalse"));
        if (!string.IsNullOrEmpty(op.ScanDirection))
            Add("ScanDirection", operation, op.ScanDirection);
        if (!string.IsNullOrEmpty(op.Storage))
            Add("Storage", operation, op.Storage);

        Add("EstimatedOperatorCost", costs, FormatOperatorCost(op.EstimatedOperatorCost, op.CostFraction, culture));
        Add("EstimatedSubtreeCost", costs, FormatCost(op.EstimatedSubtreeCost, culture));
        if (op.EstimatedIoCost is { } io)
            Add("EstimatedIoCost", costs, FormatCost(io, culture));
        if (op.EstimatedCpuCost is { } cpu)
            Add("EstimatedCpuCost", costs, FormatCost(cpu, culture));

        Add("EstimatedRows", rows, FormatRows(op.EstimatedRows, culture));
        Add("EstimatedExecutions", rows, FormatRows(op.EstimatedExecutions, culture));
        if (op.EstimatedRebinds is { } rebinds)
            Add("EstimatedRebinds", rows, FormatRows(rebinds, culture));
        if (op.EstimatedRewinds is { } rewinds)
            Add("EstimatedRewinds", rows, FormatRows(rewinds, culture));
        if (op.EstimatedRowSize is { } rowSize)
            Add("EstimatedRowSize", rows, FormatBytes(rowSize, culture));
        if (op.EstimatedDataSizeBytes is { } estData)
            Add("EstimatedDataSize", rows, FormatBytes(estData, culture));
        if (op.ActualRows is { } actualRows)
            Add("ActualRows", rows, actualRows.ToString("N0", culture));
        if (op.ActualExecutions is { } actualExecutions)
            Add("ActualExecutions", rows, actualExecutions.ToString("N0", culture));
        if (op.ActualDataSizeBytes is { } actualData)
            Add("ActualDataSize", rows, FormatBytes(actualData, culture));
        if (op.ActualElapsedMs is { } elapsedMs)
            Add("ActualElapsedMs", rows, FormatMilliseconds(elapsedMs, culture));
        if (op.ActualCpuMs is { } cpuMs)
            Add("ActualCpuMs", rows, FormatMilliseconds(cpuMs, culture));

        var objectName = op.FullObjectName ?? op.ObjectName;
        if (!string.IsNullOrEmpty(objectName))
            Add("Object", details, objectName);
        if (op.OutputList.Count > 0)
            Add("OutputList", details, string.Join(", ", op.OutputList));
        if (!string.IsNullOrEmpty(op.Predicate))
            Add("Predicate", details, op.Predicate);
        if (!string.IsNullOrEmpty(op.SeekPredicates))
            Add("SeekPredicates", details, op.SeekPredicates);

        if (op.Warnings.Count > 0)
            Add("Warnings", warnings, string.Join("; ", op.Warnings));

        return entries;
    }

    /// <summary>Builds the structured hover tooltip for an operator node (P2-001 §5, §11 #3; OQ-029).</summary>
    public static ExecutionPlanOperatorTooltip BuildTooltip(
        ExecutionPlanOperator op, Func<string, string> localize, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(op);
        ArgumentNullException.ThrowIfNull(localize);
        ArgumentNullException.ThrowIfNull(culture);

        var subtitle = op.ShowsLogicalOperation ? op.LogicalOperation : null;
        var metrics = new List<ExecutionPlanTooltipRow>
        {
            new(localize("ExecutionPlanPropertyPhysicalOperation"), op.PhysicalOperation),
            new(localize("ExecutionPlanPropertyLogicalOperation"), op.LogicalOperation)
        };
        if (!string.IsNullOrEmpty(op.ActualExecutionMode))
            metrics.Add(new(localize("ExecutionPlanPropertyActualExecutionMode"), op.ActualExecutionMode));
        if (!string.IsNullOrEmpty(op.EstimatedExecutionMode))
            metrics.Add(new(localize("ExecutionPlanPropertyEstimatedExecutionMode"), op.EstimatedExecutionMode));
        if (op.ActualRows is { } actualRows)
            metrics.Add(new(localize("ExecutionPlanPropertyActualRows"), actualRows.ToString("N0", culture)));
        if (op.ActualExecutions is { } actualExecutions)
            metrics.Add(new(localize("ExecutionPlanPropertyActualExecutions"), actualExecutions.ToString("N0", culture)));
        if (op.EstimatedIoCost is { } io)
            metrics.Add(new(localize("ExecutionPlanPropertyEstimatedIoCost"), FormatCost(io, culture)));
        if (op.EstimatedCpuCost is { } cpu)
            metrics.Add(new(localize("ExecutionPlanPropertyEstimatedCpuCost"), FormatCost(cpu, culture)));
        metrics.Add(new(localize("ExecutionPlanPropertyEstimatedOperatorCost"),
            FormatOperatorCost(op.EstimatedOperatorCost, op.CostFraction, culture)));
        metrics.Add(new(localize("ExecutionPlanPropertyEstimatedSubtreeCost"),
            FormatCost(op.EstimatedSubtreeCost, culture)));
        metrics.Add(new(localize("ExecutionPlanPropertyEstimatedRows"), FormatRows(op.EstimatedRows, culture)));
        metrics.Add(new(localize("ExecutionPlanPropertyEstimatedExecutions"), FormatRows(op.EstimatedExecutions, culture)));
        if (op.EstimatedRowSize is { } rowSize)
            metrics.Add(new(localize("ExecutionPlanPropertyEstimatedRowSize"), FormatBytes(rowSize, culture)));
        if (op.EstimatedDataSizeBytes is { } estData)
            metrics.Add(new(localize("ExecutionPlanPropertyEstimatedDataSize"), FormatBytes(estData, culture)));
        metrics.Add(new(localize("ExecutionPlanPropertyNodeId"), op.NodeId.ToString(culture)));

        var details = new List<ExecutionPlanTooltipRow>();
        var objectName = op.FullObjectName ?? op.ObjectName;
        if (!string.IsNullOrEmpty(objectName))
            details.Add(new(localize("ExecutionPlanPropertyObject"), objectName));
        if (op.OutputList.Count > 0)
            details.Add(new(localize("ExecutionPlanPropertyOutputList"), string.Join(", ", op.OutputList)));
        if (!string.IsNullOrEmpty(op.Predicate))
            details.Add(new(localize("ExecutionPlanPropertyPredicate"), op.Predicate));
        if (!string.IsNullOrEmpty(op.SeekPredicates))
            details.Add(new(localize("ExecutionPlanPropertySeekPredicates"), op.SeekPredicates));

        return new ExecutionPlanOperatorTooltip(op.PhysicalOperation, subtitle, metrics, details, op.Warnings);
    }

    /// <summary>Builds the hover tooltip for a data-flow arrow (P2-001 §5): estimated/actual rows, row size and data size.</summary>
    public static ExecutionPlanArrowTooltip BuildArrowTooltip(
        ExecutionPlanEdgeLayout edge, Func<string, string> localize, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(edge);
        ArgumentNullException.ThrowIfNull(localize);
        ArgumentNullException.ThrowIfNull(culture);

        var source = edge.Child.Operator;
        var metrics = new List<ExecutionPlanTooltipRow>();
        if (source.ActualRows is { } actualRows)
            metrics.Add(new(localize("ExecutionPlanPropertyActualRows"), actualRows.ToString("N0", culture)));
        metrics.Add(new(localize("ExecutionPlanPropertyEstimatedRows"), FormatRows(source.EstimatedRows, culture)));
        if (source.EstimatedRowSize is { } rowSize)
            metrics.Add(new(localize("ExecutionPlanPropertyEstimatedRowSize"), FormatBytes(rowSize, culture)));
        if (source.ActualDataSizeBytes is { } actualData)
            metrics.Add(new(localize("ExecutionPlanPropertyActualDataSize"), FormatBytes(actualData, culture)));
        if (source.EstimatedDataSizeBytes is { } estData)
            metrics.Add(new(localize("ExecutionPlanPropertyEstimatedDataSize"), FormatBytes(estData, culture)));

        return new ExecutionPlanArrowTooltip(metrics);
    }

    public static string FormatCost(double cost, CultureInfo culture) =>
        cost.ToString("0.######", culture);

    public static string FormatOperatorCost(double cost, double fraction, CultureInfo culture)
    {
        var percent = Math.Round(fraction * 100, MidpointRounding.AwayFromZero).ToString("0", culture);
        return $"{FormatCost(cost, culture)} ({percent}%)";
    }

    public static string FormatRows(double rows, CultureInfo culture) =>
        rows.ToString(rows == Math.Floor(rows) ? "N0" : "N1", culture);

    public static string FormatBytes(double bytes, CultureInfo culture)
    {
        var value = Math.Max(0, bytes);
        if (value < 1024)
            return $"{Math.Round(value, MidpointRounding.AwayFromZero).ToString("N0", culture)} B";
        if (value < 1024 * 1024)
            return $"{FormatUnit(value / 1024, culture)} KB";
        if (value < 1024d * 1024 * 1024)
            return $"{FormatUnit(value / (1024 * 1024), culture)} MB";
        return $"{FormatUnit(value / (1024d * 1024 * 1024), culture)} GB";
    }

    public static string FormatMilliseconds(long ms, CultureInfo culture) =>
        $"{ms.ToString("N0", culture)} ms";

    private static string FormatUnit(double value, CultureInfo culture) =>
        value.ToString(Math.Abs(value - Math.Round(value)) < 0.05 ? "N0" : "N1", culture);
}
