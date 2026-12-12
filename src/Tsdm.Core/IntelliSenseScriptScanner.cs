using System.Collections.ObjectModel;
using System.Globalization;
using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace Tsdm.Core;

/// <summary>Extracts in-script object definitions (<c>CREATE TABLE</c>, <c>CREATE/ALTER PROCEDURE</c>,
/// <c>CREATE/ALTER FUNCTION</c>, <c>CREATE/ALTER VIEW</c>) declared earlier than the caret using ScriptDom (ADR-0003, QE-004 §7).</summary>
public static class IntelliSenseScriptScanner
{
    private const int FirstSyntheticObjectId = -1_000_000;

    /// <summary>Scans <paramref name="scriptText"/> up to <paramref name="caretOffset"/> and returns
    /// in-script objects visible at the caret.</summary>
    public static IntelliSenseScriptOverlay Scan(
        string scriptText,
        int caretOffset,
        string batchSeparator = BatchSplitter.DefaultSeparator,
        int? engineMajorVersion = null)
    {
        if (string.IsNullOrWhiteSpace(scriptText) || caretOffset <= 0)
            return IntelliSenseScriptOverlay.Empty;

        var clampedCaret = Math.Min(caretOffset, scriptText.Length);
        var batches = BatchSplitter.Split(scriptText, string.IsNullOrWhiteSpace(batchSeparator)
            ? BatchSplitter.DefaultSeparator
            : batchSeparator);
        if (batches.Count == 0)
            return IntelliSenseScriptOverlay.Empty;

        var parser = CreateParser(engineMajorVersion);
        var collector = new ScriptObjectCollector();

        foreach (var batch in batches)
        {
            if (batch.Start >= clampedCaret)
                break;

            var limit = Math.Min(batch.Length, clampedCaret - batch.Start);
            var slice = limit == batch.Length ? batch.Text : batch.Text[..limit];
            if (string.IsNullOrWhiteSpace(slice))
                continue;

            ParseBatchSlice(parser, slice, collector);
        }

        return collector.BuildOverlay();
    }

    internal static TSqlParser CreateParser(int? engineMajorVersion, bool quotedIdentifiers = true) => engineMajorVersion switch
    {
        14 => new TSql140Parser(initialQuotedIdentifiers: quotedIdentifiers),
        15 => new TSql150Parser(initialQuotedIdentifiers: quotedIdentifiers),
        16 => new TSql160Parser(initialQuotedIdentifiers: quotedIdentifiers),
        _ => new TSql170Parser(initialQuotedIdentifiers: quotedIdentifiers)
    };

    private static void ParseBatchSlice(TSqlParser parser, string sql, ScriptObjectCollector collector)
    {
        if (TryAcceptFragment(parser, sql, collector))
            return;

        // When the caret is inside an incomplete statement in the same batch as an earlier
        // CREATE TABLE / PROCEDURE / VIEW (for example "CREATE TABLE t (a int); SELECT "),
        // ScriptDom may return an empty AST for the batch. Retry up to the last semicolon.
        var lastSemicolon = sql.LastIndexOf(';');
        while (lastSemicolon > 0)
        {
            var prefix = sql[..(lastSemicolon + 1)];
            if (TryAcceptFragment(parser, prefix, collector))
                return;
            lastSemicolon = sql.LastIndexOf(';', lastSemicolon - 1);
        }
    }

    private static bool TryAcceptFragment(TSqlParser parser, string sql, ScriptObjectCollector collector)
    {
        using var reader = new StringReader(sql);
        var fragment = parser.Parse(reader, out _);
        if (fragment is not TSqlScript script || script.Batches.Count == 0)
            return false;

        var hasStatements = false;
        foreach (var batch in script.Batches)
        {
            if (batch.Statements.Count > 0)
            {
                hasStatements = true;
                break;
            }
        }
        if (!hasStatements)
            return false;

        script.Accept(collector);
        return true;
    }

    private sealed class ScriptObjectCollector : TSqlFragmentVisitor
    {
        private readonly Dictionary<(string Schema, string Name), IntelliSenseObject> _objectsByKey =
            new(SchemaNameComparer.Instance);
        private readonly Dictionary<int, IReadOnlyList<IntelliSenseColumn>> _columnsByObjectId = [];
        private readonly Dictionary<int, IReadOnlyList<IntelliSenseParameter>> _parametersByObjectId = [];
        private int _nextObjectId = FirstSyntheticObjectId;

        public override void ExplicitVisit(CreateTableStatement node)
        {
            if (node.SchemaObjectName?.BaseIdentifier?.Value is not { Length: > 0 } name)
                return;

            var isTemp = name.StartsWith('#');
            var schema = isTemp
                ? string.Empty
                : node.SchemaObjectName.SchemaIdentifier?.Value ?? "dbo";

            var objectId = RegisterObject(schema, name, IntelliSenseObjectKind.UserTable);
            var primaryKeyColumns = CollectPrimaryKeyColumns(node.Definition);
            List<IntelliSenseColumn> columns = [];

            if (node.Definition?.ColumnDefinitions != null)
            {
                var columnId = 1;
                foreach (var column in node.Definition.ColumnDefinitions)
                {
                    var colName = column.ColumnIdentifier?.Value;
                    if (string.IsNullOrWhiteSpace(colName))
                        continue;

                    var typeName = FormatDataType(column.DataType);
                    var isNullable = DetermineNullability(column, primaryKeyColumns);
                    columns.Add(new IntelliSenseColumn(
                        objectId,
                        columnId++,
                        colName,
                        UserTypeId: 0,
                        TypeName: typeName,
                        MaxLength: 0,
                        Precision: 0,
                        Scale: 0,
                        IsNullable: isNullable));
                }
            }

            _columnsByObjectId[objectId] = columns;
        }

        public override void ExplicitVisit(CreateProcedureStatement node) => VisitProcedure(node);
        public override void ExplicitVisit(AlterProcedureStatement node) => VisitProcedure(node);
        public override void ExplicitVisit(CreateOrAlterProcedureStatement node) => VisitProcedure(node);

        public override void ExplicitVisit(CreateFunctionStatement node) => VisitFunction(node);
        public override void ExplicitVisit(AlterFunctionStatement node) => VisitFunction(node);
        public override void ExplicitVisit(CreateOrAlterFunctionStatement node) => VisitFunction(node);

        public override void ExplicitVisit(CreateViewStatement node) => VisitView(node);
        public override void ExplicitVisit(AlterViewStatement node) => VisitView(node);
        public override void ExplicitVisit(CreateOrAlterViewStatement node) => VisitView(node);

        private void VisitProcedure(ProcedureStatementBody node)
        {
            if (node.ProcedureReference?.Name?.BaseIdentifier?.Value is not { Length: > 0 } name)
                return;

            var schema = node.ProcedureReference.Name.SchemaIdentifier?.Value ?? "dbo";
            var objectId = RegisterObject(schema, name, IntelliSenseObjectKind.StoredProcedure);
            List<IntelliSenseParameter> parameters = [];
            AddParameters(objectId, node.Parameters, parameters);
            _parametersByObjectId[objectId] = parameters;
        }

        private void VisitFunction(FunctionStatementBody node)
        {
            if (node.Name?.BaseIdentifier?.Value is not { Length: > 0 } name)
                return;

            var schema = node.Name.SchemaIdentifier?.Value ?? "dbo";
            var kind = node.ReturnType switch
            {
                ScalarFunctionReturnType => IntelliSenseObjectKind.ScalarFunction,
                SelectFunctionReturnType => IntelliSenseObjectKind.InlineTableValuedFunction,
                _ => IntelliSenseObjectKind.TableValuedFunction
            };
            var objectId = RegisterObject(schema, name, kind);
            List<IntelliSenseParameter> parameters = [];
            // Parameter 0 carries a scalar function's return type, as in sys.parameters.
            if (node.ReturnType is ScalarFunctionReturnType { DataType: { } returnType })
                parameters.Add(new IntelliSenseParameter(
                    objectId,
                    ParameterId: 0,
                    Name: string.Empty,
                    UserTypeId: 0,
                    TypeName: FormatDataType(returnType),
                    MaxLength: 0,
                    Precision: 0,
                    Scale: 0,
                    IsOutput: false));
            AddParameters(objectId, node.Parameters, parameters);
            _parametersByObjectId[objectId] = parameters;
        }

        private static void AddParameters(
            int objectId,
            IList<ProcedureParameter>? declared,
            List<IntelliSenseParameter> parameters)
        {
            if (declared == null)
                return;

            var parameterId = 1;
            foreach (var parameter in declared)
            {
                var paramName = parameter.VariableName?.Value;
                if (string.IsNullOrWhiteSpace(paramName))
                    continue;

                parameters.Add(new IntelliSenseParameter(
                    objectId,
                    parameterId++,
                    paramName,
                    UserTypeId: 0,
                    TypeName: FormatDataType(parameter.DataType),
                    MaxLength: 0,
                    Precision: 0,
                    Scale: 0,
                    IsOutput: parameter.Modifier == ParameterModifier.Output));
            }
        }

        private void VisitView(ViewStatementBody node)
        {
            if (node.SchemaObjectName?.BaseIdentifier?.Value is not { Length: > 0 } name)
                return;

            // QE-004 §7: Columns of a CREATE VIEW are not available until the view exists.
            var schema = node.SchemaObjectName.SchemaIdentifier?.Value ?? "dbo";
            RegisterObject(schema, name, IntelliSenseObjectKind.View);
        }

        private int RegisterObject(string schema, string name, IntelliSenseObjectKind kind)
        {
            var key = (schema, name);
            if (_objectsByKey.TryGetValue(key, out var previous))
            {
                _columnsByObjectId.Remove(previous.ObjectId);
                _parametersByObjectId.Remove(previous.ObjectId);
            }

            var objectId = _nextObjectId--;
            _objectsByKey[key] = new IntelliSenseObject(
                objectId,
                SchemaId: 0,
                SchemaName: schema,
                Name: name,
                Kind: kind,
                IsSystem: false,
                IsFromScript: true);
            return objectId;
        }

        public IntelliSenseScriptOverlay BuildOverlay()
        {
            if (_objectsByKey.Count == 0)
                return IntelliSenseScriptOverlay.Empty;

            return new IntelliSenseScriptOverlay(
                [.. _objectsByKey.Values],
                new ReadOnlyDictionary<int, IReadOnlyList<IntelliSenseColumn>>(
                    new Dictionary<int, IReadOnlyList<IntelliSenseColumn>>(_columnsByObjectId)),
                new ReadOnlyDictionary<int, IReadOnlyList<IntelliSenseParameter>>(
                    new Dictionary<int, IReadOnlyList<IntelliSenseParameter>>(_parametersByObjectId)));
        }

        private static HashSet<string> CollectPrimaryKeyColumns(TableDefinition? definition)
        {
            HashSet<string> pkColumns = new(StringComparer.OrdinalIgnoreCase);
            if (definition?.TableConstraints == null)
                return pkColumns;

            foreach (var constraint in definition.TableConstraints)
            {
                if (constraint is UniqueConstraintDefinition { IsPrimaryKey: true } pk)
                {
                    foreach (var column in pk.Columns)
                    {
                        var colName = column.Column?.MultiPartIdentifier?.Identifiers.LastOrDefault()?.Value;
                        if (!string.IsNullOrWhiteSpace(colName))
                            pkColumns.Add(colName);
                    }
                }
            }
            return pkColumns;
        }

        private static bool DetermineNullability(ColumnDefinition column, HashSet<string> tablePkColumns)
        {
            var colName = column.ColumnIdentifier?.Value;
            if (!string.IsNullOrWhiteSpace(colName) && tablePkColumns.Contains(colName))
                return false;

            if (column.Constraints != null)
            {
                foreach (var constraint in column.Constraints)
                {
                    if (constraint is NullableConstraintDefinition nullable)
                        return nullable.Nullable;
                    if (constraint is UniqueConstraintDefinition { IsPrimaryKey: true })
                        return false;
                }
            }

            return true;
        }

        private static string FormatDataType(DataTypeReference? dataType)
        {
            if (dataType?.Name?.BaseIdentifier?.Value is not { Length: > 0 } baseName)
                return string.Empty;

            var name = dataType.Name.SchemaIdentifier?.Value is { Length: > 0 } schema
                ? $"{schema}.{baseName}"
                : baseName;

            if (dataType is ParameterizedDataTypeReference { Parameters.Count: > 0 } parameterized)
            {
                var args = parameterized.Parameters.Select(FormatTypeParameter);
                return string.Create(CultureInfo.InvariantCulture, $"{name}({string.Join(", ", args)})");
            }

            return name;
        }

        private static string FormatTypeParameter(Literal literal) => literal switch
        {
            MaxLiteral => "max",
            _ => literal.Value ?? string.Empty
        };

        private sealed class SchemaNameComparer : IEqualityComparer<(string Schema, string Name)>
        {
            public static SchemaNameComparer Instance { get; } = new();

            public bool Equals((string Schema, string Name) x, (string Schema, string Name) y) =>
                string.Equals(x.Schema, y.Schema, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(x.Name, y.Name, StringComparison.OrdinalIgnoreCase);

            public int GetHashCode((string Schema, string Name) obj) =>
                HashCode.Combine(
                    StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Schema),
                    StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Name));
        }
    }
}
