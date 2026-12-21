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

    public double? EstimatedIoCost { get; init; }
    public double? EstimatedCpuCost { get; init; }
    public int? EstimatedRowSize { get; init; }
    public double? EstimatedRebinds { get; init; }
    public double? EstimatedRewinds { get; init; }
    public bool Parallel { get; init; }
    public string? EstimatedExecutionMode { get; init; }
    public string? ActualExecutionMode { get; init; }
    public long? ActualElapsedMs { get; init; }
    public long? ActualCpuMs { get; init; }
    public string? FullObjectName { get; init; }
    public IReadOnlyList<string> OutputList { get; init; } = [];
    public string? Predicate { get; init; }
    public string? SeekPredicates { get; init; }
    public IReadOnlyList<string> Warnings { get; init; } = [];
    public bool? Ordered { get; init; }
    public string? ScanDirection { get; init; }
    public string? Storage { get; init; }

    /// <summary>Live Query Statistics progress while the statement runs (P2-001 §7.3); null in estimated,
    /// actual and saved plans.</summary>
    public ExecutionPlanLiveStatus? Live { get; init; }

    /// <summary>Estimated number of executions: <c>1 + EstimateRebinds + EstimateRewinds</c>.</summary>
    public double EstimatedExecutions => 1.0 + (EstimatedRebinds ?? 0) + (EstimatedRewinds ?? 0);

    /// <summary>Estimated data size in bytes when <see cref="EstimatedRowSize"/> is known.</summary>
    public double? EstimatedDataSizeBytes => EstimatedRowSize is { } size ? EstimatedRows * size : null;

    /// <summary>Actual data size in bytes when both <see cref="ActualRows"/> and <see cref="EstimatedRowSize"/> are known.</summary>
    public double? ActualDataSizeBytes => ActualRows is { } rows && EstimatedRowSize is { } size ? rows * (double)size : null;

    /// <summary>True when the operator carries one or more plan warnings (P2-001 §5).</summary>
    public bool HasWarnings => Warnings.Count > 0;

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

/// <summary>Live Query Statistics counters of one operator (P2-001 §7.3, §9): rows produced so far, the
/// estimate they are measured against, the elapsed time, and whether the operator has opened and closed.</summary>
public sealed record ExecutionPlanLiveStatus(long Rows, double EstimatedRows, long ElapsedMs, bool Started, bool Completed)
{
    /// <summary>Rows so far over the estimate (may exceed 1), or null when the estimate is zero.</summary>
    public double? Progress => EstimatedRows > 0 ? Rows / EstimatedRows : null;

    /// <summary>True while the operator has opened and not yet closed: its outgoing arrow is animated.</summary>
    public bool IsRunning => Started && !Completed;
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
    private readonly IReadOnlyList<IReadOnlyList<string>> _documentBatches;

    private ExecutionPlan(IReadOnlyList<ExecutionPlanStatement> statements, IReadOnlyList<string> documents,
        IReadOnlyList<IReadOnlyList<string>> documentBatches, bool isActual, bool isLive = false)
    {
        IsLive = isLive;
        Statements = statements;
        Documents = documents;
        _documentBatches = documentBatches;
        IsActual = isActual;
    }

    /// <summary>Statements with a query plan, in run order.</summary>
    public IReadOnlyList<ExecutionPlanStatement> Statements { get; }

    /// <summary>The raw showplan XML documents, in the order the server sent them.</summary>
    public IReadOnlyList<string> Documents { get; }

    /// <summary>True when any operator carries run-time counters.</summary>
    public bool IsActual { get; }

    /// <summary>True for an in-progress Live Query Statistics snapshot (P2-001 §7.3).</summary>
    public bool IsLive { get; }

    /// <summary>Builds a Live Query Statistics snapshot from statements whose operators carry
    /// <see cref="ExecutionPlanOperator.Live"/> counters, and the statement plan documents they came from.</summary>
    public static ExecutionPlan Live(IReadOnlyList<ExecutionPlanStatement> statements, IReadOnlyList<string> documents)
    {
        ArgumentNullException.ThrowIfNull(statements);
        ArgumentNullException.ThrowIfNull(documents);
        return new ExecutionPlan(statements, documents, [documents], isActual: false, isLive: true);
    }

    /// <summary>Cheap check that rules out non-showplan strings before full XML parsing.</summary>
    public static bool LooksLikeShowplanXml(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return false;
        var trimmed = value.AsSpan().TrimStart();
        if (!trimmed.StartsWith("<ShowPlanXML", StringComparison.Ordinal) &&
            !trimmed.StartsWith("<?xml", StringComparison.OrdinalIgnoreCase))
            return false;
        return value.Contains("ShowPlanXML", StringComparison.Ordinal)
            && value.Contains(ShowplanNamespace, StringComparison.Ordinal);
    }

    /// <summary>Parses a single showplan XML document, returning false when it is not valid showplan XML.</summary>
    public static bool TryParse(string? xml, out ExecutionPlan? plan)
    {
        if (string.IsNullOrWhiteSpace(xml))
        {
            plan = null;
            return false;
        }
        try
        {
            plan = Parse(xml);
            return true;
        }
        catch (FormatException)
        {
            plan = null;
            return false;
        }
    }

    /// <summary>Serializes the plan as a single valid <c>ShowPlanXML</c> document suitable for saving as a
    /// <c>.sqlplan</c> file or showing in an XML viewer (P2-001 §7.5–§7.6).</summary>
    public string ToXml()
    {
        if (Documents.Count == 0)
            return $"<ShowPlanXML xmlns=\"{ShowplanNamespace}\"><BatchSequence /></ShowPlanXML>";
        if (Documents.Count == 1)
            return Documents[0];

        var firstDoc = XDocument.Parse(Documents[0]);
        var root = new XElement(Ns + "ShowPlanXML", firstDoc.Root!.Attributes());
        var batchSequence = new XElement(Ns + "BatchSequence");
        root.Add(batchSequence);

        foreach (var batch in _documentBatches)
        {
            if (batch.Count == 0)
                continue;
            if (batch.Count == 1)
            {
                var doc = XDocument.Parse(batch[0]);
                var xmlBatches = doc.Root?.Element(Ns + "BatchSequence")?.Elements(Ns + "Batch").ToList();
                if (xmlBatches is { Count: > 0 })
                {
                    foreach (var xmlBatch in xmlBatches)
                        batchSequence.Add(new XElement(xmlBatch));
                    continue;
                }
            }

            var statements = new XElement(Ns + "Statements");
            foreach (var xml in batch)
            {
                var doc = XDocument.Parse(xml);
                foreach (var statement in doc.Descendants().Where(IsStatement))
                    statements.Add(new XElement(statement));
            }
            if (statements.HasElements)
                batchSequence.Add(new XElement(Ns + "Batch", statements));
        }

        return new XDocument(root).ToString(SaveOptions.None);
    }

    /// <summary>Parses each batch's showplan documents. Statements without a query plan (for example
    /// <c>SET</c> or <c>DECLARE</c>) are skipped. Relative cost is the statement's estimated subtree
    /// cost divided by the sum over the statements of its batch.</summary>
    /// <exception cref="FormatException">A document is not showplan XML.</exception>
    public static ExecutionPlan Parse(IEnumerable<IReadOnlyList<string>> batches)
    {
        ArgumentNullException.ThrowIfNull(batches);
        List<ExecutionPlanStatement> statements = [];
        List<string> documents = [];
        List<IReadOnlyList<string>> documentBatches = [];
        bool isActual = false;
        int batchNumber = 0;
        foreach (var batch in batches)
        {
            List<string> batchDocs = [];
            List<XDocument> parsedDocs = [];
            foreach (var xml in batch)
            {
                batchDocs.Add(xml);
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
                parsedDocs.Add(document);
            }
            documentBatches.Add(batchDocs);

            // A single .sqlplan document may contain multiple <Batch> elements under <BatchSequence>
            // (for example, after saving a multi-batch run). Preserve per-batch relative cost.
            if (parsedDocs.Count == 1 &&
                parsedDocs[0].Root?.Element(Ns + "BatchSequence")?.Elements(Ns + "Batch").ToList() is { Count: > 1 } xmlBatches)
            {
                foreach (var xmlBatch in xmlBatches)
                {
                    AddBatchStatements(xmlBatch.Descendants().Where(IsStatement), batchNumber, statements, ref isActual);
                    batchNumber++;
                }
                continue;
            }

            AddBatchStatements(parsedDocs.SelectMany(doc => doc.Descendants().Where(IsStatement)), batchNumber, statements, ref isActual);
            batchNumber++;
        }
        return new ExecutionPlan(statements, documents, documentBatches, isActual);
    }

    private static void AddBatchStatements(IEnumerable<XElement> statementElements, int batchNumber,
        List<ExecutionPlanStatement> statements, ref bool isActual)
    {
        List<(string Text, double Cost, ExecutionPlanOperator Root)> parsed = [];
        foreach (var statement in statementElements)
        {
            if (statement.Element(Ns + "QueryPlan")?.Element(Ns + "RelOp") is not { } relOp)
                continue;
            var cost = Number(statement, "StatementSubTreeCost") ?? Number(relOp, "EstimatedTotalSubtreeCost") ?? 0;
            var root = ReadOperator(relOp, cost, ref isActual);
            parsed.Add(((string?)statement.Attribute("StatementText") ?? string.Empty, cost, root));
        }
        var total = parsed.Sum(item => Math.Max(0, item.Cost));
        foreach (var (text, cost, root) in parsed)
        {
            var relative = total > 0 ? Math.Max(0, cost) / total : 1.0 / parsed.Count;
            statements.Add(new ExecutionPlanStatement(batchNumber, text.Trim(), cost, relative, root));
        }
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
        long? actualRows = null, actualExecutions = null, actualElapsedMs = null, actualCpuMs = null;
        if (relOp.Element(Ns + "RunTimeInformation") is { } runtime)
        {
            isActual = true;
            foreach (var thread in runtime.Elements(Ns + "RunTimeCountersPerThread"))
            {
                actualRows = (actualRows ?? 0) + (Integer(thread, "ActualRows") ?? 0);
                actualExecutions = (actualExecutions ?? 0) + (Integer(thread, "ActualExecutions") ?? 0);
                if (Integer(thread, "ActualElapsedms") is { } elapsed)
                    actualElapsedMs = actualElapsedMs is { } prev ? Math.Max(prev, elapsed) : elapsed;
                if (Integer(thread, "ActualCPUms") is { } cpu)
                    actualCpuMs = (actualCpuMs ?? 0) + cpu;
            }
        }
        var (objectName, fullObjectName, storage) = ReadObjectInfo(relOp);
        var (ordered, scanDirection) = ReadScanAttributes(relOp);
        return new ExecutionPlanOperator(
            (int?)Integer(relOp, "NodeId") ?? 0,
            (string?)relOp.Attribute("PhysicalOp") ?? string.Empty,
            (string?)relOp.Attribute("LogicalOp") ?? string.Empty,
            objectName,
            Number(relOp, "EstimateRows") ?? 0,
            subtree,
            own,
            actualRows,
            actualExecutions,
            children)
        {
            CostFraction = statementCost > 0 ? Math.Min(1, own / statementCost) : 0,
            EstimatedIoCost = Number(relOp, "EstimateIO"),
            EstimatedCpuCost = Number(relOp, "EstimateCPU"),
            EstimatedRowSize = (int?)Integer(relOp, "AvgRowSize"),
            EstimatedRebinds = Number(relOp, "EstimateRebinds"),
            EstimatedRewinds = Number(relOp, "EstimateRewinds"),
            Parallel = Boolean(relOp, "Parallel") ?? false,
            EstimatedExecutionMode = NonEmpty(relOp, "EstimatedExecutionMode"),
            ActualExecutionMode = NonEmpty(relOp, "ActualExecutionMode"),
            ActualElapsedMs = actualElapsedMs,
            ActualCpuMs = actualCpuMs,
            FullObjectName = fullObjectName,
            OutputList = ReadOutputList(relOp),
            Predicate = ReadPredicate(relOp),
            SeekPredicates = ReadSeekPredicates(relOp),
            Warnings = ReadWarnings(relOp),
            Ordered = ordered,
            ScanDirection = scanDirection,
            Storage = storage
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

    private static IEnumerable<XElement> DetailElements(XElement relOp) =>
        relOp.Elements().Where(e =>
            e.Name != Ns + "RelOp" &&
            e.Name != Ns + "OutputList" &&
            e.Name != Ns + "Warnings" &&
            e.Name != Ns + "RunTimeInformation" &&
            e.Name != Ns + "MemoryFractions" &&
            e.Name != Ns + "RunTimePartitionSummary" &&
            e.Name != Ns + "InternalInfo");

    /// <summary>The operator's own object, shown as <c>[Table].[Index]</c> (P2-001 §4), plus its full qualified name.</summary>
    private static (string? ShortName, string? FullName, string? Storage) ReadObjectInfo(XElement relOp)
    {
        foreach (var detail in DetailElements(relOp))
        {
            if (detail.Element(Ns + "Object") is not { } target)
                continue;
            var database = NonEmpty(target, "Database");
            var schema = NonEmpty(target, "Schema");
            var table = NonEmpty(target, "Table");
            var index = NonEmpty(target, "Index");
            var storage = NonEmpty(target, "Storage") ?? NonEmpty(detail, "Storage");

            string? shortName;
            if (string.IsNullOrEmpty(table))
                shortName = index;
            else
                shortName = string.IsNullOrEmpty(index) ? table : table + "." + index;

            var fullParts = new[] { database, schema, table, index }.Where(p => !string.IsNullOrEmpty(p)).ToArray();
            var fullName = fullParts.Length > 0 ? string.Join('.', fullParts) : null;
            return (shortName, fullName, storage);
        }
        foreach (var detail in DetailElements(relOp))
        {
            if (NonEmpty(detail, "Storage") is { } storage)
                return (null, null, storage);
        }
        return (null, null, null);
    }

    private static (bool? Ordered, string? ScanDirection) ReadScanAttributes(XElement relOp)
    {
        foreach (var detail in DetailElements(relOp))
        {
            var ordered = Boolean(detail, "Ordered");
            var direction = NonEmpty(detail, "ScanDirection");
            if (ordered is not null || direction is not null)
                return (ordered, direction);
        }
        return (null, null);
    }

    private static IReadOnlyList<string> ReadOutputList(XElement relOp)
    {
        if (relOp.Element(Ns + "OutputList") is not { } outputList)
            return [];
        var columns = new List<string>();
        foreach (var col in outputList.Elements(Ns + "ColumnReference"))
        {
            var formatted = FormatColumnReference(col);
            if (!string.IsNullOrEmpty(formatted))
                columns.Add(formatted);
        }
        return columns;
    }

    private static string? FormatColumnReference(XElement col)
    {
        var database = NonEmpty(col, "Database");
        var schema = NonEmpty(col, "Schema");
        var table = NonEmpty(col, "Table") ?? NonEmpty(col, "Alias");
        var column = NonEmpty(col, "Column");
        var parts = new[] { database, schema, table, column }.Where(p => !string.IsNullOrEmpty(p)).ToArray();
        return parts.Length > 0 ? string.Join('.', parts) : null;
    }

    private static string? ReadPredicate(XElement relOp)
    {
        foreach (var detail in DetailElements(relOp))
        {
            if (detail.Element(Ns + "Predicate") is { } predicate)
            {
                var scalar = predicate.Descendants(Ns + "ScalarOperator")
                    .Select(s => NonEmpty(s, "ScalarString"))
                    .FirstOrDefault(s => s is not null);
                if (scalar is not null)
                    return scalar;
            }
        }
        return null;
    }

    private static string? ReadSeekPredicates(XElement relOp)
    {
        foreach (var detail in DetailElements(relOp))
        {
            if (detail.Element(Ns + "SeekPredicates") is not { } seekPredicates)
                continue;
            var parts = new List<string>();
            foreach (var seekKeys in seekPredicates.Descendants(Ns + "SeekKeys"))
            {
                foreach (var bound in seekKeys.Elements())
                {
                    var name = bound.Name.LocalName;
                    if (name is not ("Prefix" or "StartRange" or "EndRange"))
                        continue;
                    var scanType = NonEmpty(bound, "ScanType");
                    var columns = bound.Element(Ns + "RangeColumns")?.Elements(Ns + "ColumnReference")
                        .Select(FormatColumnReference).Where(s => !string.IsNullOrEmpty(s)).ToArray() ?? [];
                    var expressions = bound.Element(Ns + "RangeExpressions")?.Elements(Ns + "ScalarOperator")
                        .Select(s => NonEmpty(s, "ScalarString")).Where(s => !string.IsNullOrEmpty(s)).ToArray() ?? [];
                    if (columns.Length > 0 && expressions.Length > 0)
                    {
                        var op = scanType switch
                        {
                            "EQ" => "=",
                            "GT" => ">",
                            "GE" => ">=",
                            "LT" => "<",
                            "LE" => "<=",
                            _ => scanType ?? "="
                        };
                        parts.Add($"{name}: {string.Join(", ", columns)} {op} {string.Join(", ", expressions)}");
                    }
                    else if (expressions.Length > 0)
                    {
                        parts.Add($"{name}: {string.Join(", ", expressions)}");
                    }
                }
            }
            if (parts.Count > 0)
                return string.Join("; ", parts);

            var fallback = seekPredicates.Descendants(Ns + "ScalarOperator")
                .Select(s => NonEmpty(s, "ScalarString"))
                .Where(s => !string.IsNullOrEmpty(s))
                .ToArray();
            if (fallback.Length > 0)
                return string.Join("; ", fallback);
        }
        return null;
    }

    private static IReadOnlyList<string> ReadWarnings(XElement relOp)
    {
        var warningElements = new List<XElement>();
        if (relOp.Element(Ns + "Warnings") is { } direct)
            warningElements.Add(direct);
        foreach (var detail in DetailElements(relOp))
        {
            if (detail.Element(Ns + "Warnings") is { } nested)
                warningElements.Add(nested);
        }
        if (warningElements.Count == 0)
            return [];

        var warnings = new List<string>();
        foreach (var warning in warningElements)
        {
            if (Boolean(warning, "NoJoinPredicate") == true)
                warnings.Add("No Join Predicate");
            if (Boolean(warning, "SpatialGuess") == true)
                warnings.Add("Spatial Guess");
            if (Boolean(warning, "FullUpdateForOnlineIndexBuild") == true)
                warnings.Add("Full Update For Online Index Build");

            foreach (var child in warning.Elements())
            {
                switch (child.Name.LocalName)
                {
                    case "ColumnsWithNoStatistics":
                        var cols = child.Elements(Ns + "ColumnReference")
                            .Select(FormatColumnReference)
                            .Where(s => !string.IsNullOrEmpty(s))
                            .ToArray();
                        warnings.Add(cols.Length > 0
                            ? "Columns With No Statistics: " + string.Join(", ", cols)
                            : "Columns With No Statistics");
                        break;
                    case "SpillToTempDb":
                        var level = NonEmpty(child, "SpillLevel");
                        warnings.Add(level is not null ? $"Spill to TempDb (level {level})" : "Spill to TempDb");
                        break;
                    case "SortSpillDetails":
                        warnings.Add("Sort Spill to TempDb");
                        break;
                    case "HashSpillDetails":
                        warnings.Add("Hash Spill to TempDb");
                        break;
                    case "ExchangeSpillDetails":
                        warnings.Add("Exchange Spill to TempDb");
                        break;
                    case "PlanAffectingConvert":
                        var issue = NonEmpty(child, "ConvertIssue");
                        var expr = NonEmpty(child, "Expression");
                        warnings.Add(expr is not null && issue is not null
                            ? $"Type conversion in expression ({expr}) may affect {issue}"
                            : "Plan-affecting type conversion");
                        break;
                    case "MemoryGrantWarning":
                        var kind = NonEmpty(child, "GrantWarningKind");
                        warnings.Add(kind is not null ? $"Memory Grant Warning ({kind})" : "Memory Grant Warning");
                        break;
                    case "Wait":
                        var waitType = NonEmpty(child, "WaitType");
                        warnings.Add(waitType is not null ? $"Wait: {waitType}" : "Wait");
                        break;
                    case "UnmatchedIndexes":
                        warnings.Add("Unmatched Indexes");
                        break;
                    default:
                        warnings.Add(child.Name.LocalName);
                        break;
                }
            }
        }
        return warnings;
    }

    private static string? NonEmpty(XElement element, string attribute) =>
        element.Attribute(attribute) is { Value.Length: > 0 } attr ? attr.Value : null;

    private static bool? Boolean(XElement element, string attribute)
    {
        if (element.Attribute(attribute) is not { } attr)
            return null;
        if (bool.TryParse(attr.Value, out var flag))
            return flag;
        return attr.Value switch
        {
            "1" => true,
            "0" => false,
            _ => null
        };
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
