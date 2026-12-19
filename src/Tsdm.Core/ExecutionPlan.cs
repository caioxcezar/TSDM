using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace Tsdm.Core;

/// <summary>One operator (<c>RelOp</c>) of a showplan (P2-001 §4, §5). Costs are the optimizer's
/// estimates; the <c>Actual…</c> values are present only in an actual plan.</summary>
public sealed record ExecutionPlanOperator(
    int NodeId,
    string PhysicalOperation,
    string LogicalOperation,
    string? ObjectName,
    double EstimatedRows,
    double EstimatedSubtreeCost,
    double EstimatedOperatorCost,
    long? ActualRows,
    long? ActualExecutions,
    IReadOnlyList<ExecutionPlanOperator> Children)
{
    /// <summary>This operator's own share of its statement's estimated cost, 0–1 (<c>Cost: n %</c>).</summary>
    public double CostFraction { get; init; }

    /// <summary>The logical operation is shown in parentheses only when it differs (P2-001 §4).</summary>
    public bool ShowsLogicalOperation =>
        !string.Equals(PhysicalOperation, LogicalOperation, StringComparison.OrdinalIgnoreCase);

    /// <summary>This operator followed by its descendants, depth first.</summary>
    public IEnumerable<(ExecutionPlanOperator Operator, int Depth)> Flatten(int depth = 0)
    {
        yield return (this, depth);
        foreach (var child in Children)
        {
            foreach (var descendant in child.Flatten(depth + 1))
                yield return descendant;
        }
    }
}

/// <summary>One statement section of a plan: its text, its estimated cost relative to the batch and
/// its operator tree (P2-001 §4). <paramref name="Root"/> is null for a statement without a query plan.</summary>
public sealed record ExecutionPlanStatement(
    int Batch,
    string Text,
    double EstimatedCost,
    double RelativeCost,
    ExecutionPlanOperator? Root);

/// <summary>The plans of one run, parsed from the showplan XML documents the server returned
/// (P2-001 §7, §9). An estimated run returns one document per batch; an actual run returns one per
/// statement, so documents are grouped by the batch that produced them.</summary>
public sealed class ExecutionPlan
{
    public const string ShowplanNamespace = "http://schemas.microsoft.com/sqlserver/2004/07/showplan";
    private static readonly XNamespace Ns = ShowplanNamespace;

    private ExecutionPlan(IReadOnlyList<ExecutionPlanStatement> statements, IReadOnlyList<string> documents,
        bool isActual)
    {
        Statements = statements;
        Documents = documents;
        IsActual = isActual;
    }

    /// <summary>Statements with a query plan, in run order.</summary>
    public IReadOnlyList<ExecutionPlanStatement> Statements { get; }

    /// <summary>The raw showplan XML documents, in the order the server sent them.</summary>
    public IReadOnlyList<string> Documents { get; }

    /// <summary>True when any operator carries run-time counters.</summary>
    public bool IsActual { get; }

    /// <summary>Parses each batch's showplan documents. Statements without a query plan (for example
    /// <c>SET</c> or <c>DECLARE</c>) are skipped. Relative cost is the statement's estimated subtree
    /// cost divided by the sum over the statements of its batch.</summary>
    /// <exception cref="FormatException">A document is not showplan XML.</exception>
    public static ExecutionPlan Parse(IEnumerable<IReadOnlyList<string>> batches)
    {
        ArgumentNullException.ThrowIfNull(batches);
        List<ExecutionPlanStatement> statements = [];
        List<string> documents = [];
        bool isActual = false;
        int batchNumber = 0;
        foreach (var batch in batches)
        {
            List<(string Text, double Cost, ExecutionPlanOperator Root)> parsed = [];
            foreach (var xml in batch)
            {
                documents.Add(xml);
                XDocument document;
                try
                {
                    document = XDocument.Parse(xml);
                }
                catch (XmlException ex)
                {
                    throw new FormatException(ex.Message, ex);
                }
                if (document.Root?.Name != Ns + "ShowPlanXML")
                    throw new FormatException("The document is not showplan XML.");
                foreach (var statement in document.Descendants().Where(IsStatement))
                {
                    if (statement.Element(Ns + "QueryPlan")?.Element(Ns + "RelOp") is not { } relOp)
                        continue;
                    var cost = Number(statement, "StatementSubTreeCost") ?? Number(relOp, "EstimatedTotalSubtreeCost") ?? 0;
                    var root = ReadOperator(relOp, cost, ref isActual);
                    parsed.Add(((string?)statement.Attribute("StatementText") ?? string.Empty, cost, root));
                }
            }
            var total = parsed.Sum(item => Math.Max(0, item.Cost));
            foreach (var (text, cost, root) in parsed)
            {
                var relative = total > 0 ? Math.Max(0, cost) / total : 1.0 / parsed.Count;
                statements.Add(new ExecutionPlanStatement(batchNumber, text.Trim(), cost, relative, root));
            }
            batchNumber++;
        }
        return new ExecutionPlan(statements, documents, isActual);
    }

    /// <summary>Parses documents that all belong to one batch.</summary>
    public static ExecutionPlan Parse(params string[] documents) => Parse([documents]);

    // Statement elements are named Stmt*: StmtSimple, StmtCond, StmtCursor, StmtReceive, StmtUseDb.
    private static bool IsStatement(XElement element) =>
        element.Name.Namespace == Ns && element.Name.LocalName.StartsWith("Stmt", StringComparison.Ordinal)
        && element.Attribute("StatementText") != null;

    private static ExecutionPlanOperator ReadOperator(XElement relOp, double statementCost, ref bool isActual)
    {
        List<ExecutionPlanOperator> children = [];
        foreach (var child in ChildOperators(relOp))
            children.Add(ReadOperator(child, statementCost, ref isActual));
        var subtree = Number(relOp, "EstimatedTotalSubtreeCost") ?? 0;
        var own = Math.Max(0, subtree - children.Sum(child => child.EstimatedSubtreeCost));
        long? actualRows = null, actualExecutions = null;
        if (relOp.Element(Ns + "RunTimeInformation") is { } runtime)
        {
            isActual = true;
            foreach (var thread in runtime.Elements(Ns + "RunTimeCountersPerThread"))
            {
                actualRows = (actualRows ?? 0) + (Integer(thread, "ActualRows") ?? 0);
                actualExecutions = (actualExecutions ?? 0) + (Integer(thread, "ActualExecutions") ?? 0);
            }
        }
        return new ExecutionPlanOperator(
            (int?)Integer(relOp, "NodeId") ?? 0,
            (string?)relOp.Attribute("PhysicalOp") ?? string.Empty,
            (string?)relOp.Attribute("LogicalOp") ?? string.Empty,
            ObjectName(relOp),
            Number(relOp, "EstimateRows") ?? 0,
            subtree,
            own,
            actualRows,
            actualExecutions,
            children)
        {
            CostFraction = statementCost > 0 ? Math.Min(1, own / statementCost) : 0
        };
    }

    /// <summary>The RelOp elements whose nearest RelOp ancestor is <paramref name="relOp"/>.</summary>
    private static IEnumerable<XElement> ChildOperators(XElement relOp)
    {
        foreach (var element in relOp.Elements())
        {
            foreach (var found in FindRelOps(element))
                yield return found;
        }

        static IEnumerable<XElement> FindRelOps(XElement element)
        {
            if (element.Name == Ns + "RelOp")
            {
                yield return element;
                yield break;
            }
            foreach (var child in element.Elements())
            {
                foreach (var found in FindRelOps(child))
                    yield return found;
            }
        }
    }

    /// <summary>The operator's own object, shown as <c>[Table].[Index]</c> (P2-001 §4).</summary>
    private static string? ObjectName(XElement relOp)
    {
        // The object sits on the operator-specific element (IndexScan, TableScan, ...), never on a child RelOp.
        foreach (var detail in relOp.Elements())
        {
            if (detail.Name == Ns + "RelOp")
                continue;
            if (detail.Element(Ns + "Object") is not { } target)
                continue;
            var table = (string?)target.Attribute("Table");
            var index = (string?)target.Attribute("Index");
            if (string.IsNullOrEmpty(table))
                return string.IsNullOrEmpty(index) ? null : index;
            return string.IsNullOrEmpty(index) ? table : table + "." + index;
        }
        return null;
    }

    private static double? Number(XElement element, string attribute) =>
        element.Attribute(attribute) is { } value &&
        double.TryParse(value.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
            ? number
            : null;

    private static long? Integer(XElement element, string attribute) =>
        element.Attribute(attribute) is { } value &&
        long.TryParse(value.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)
            ? number
            : null;
}
