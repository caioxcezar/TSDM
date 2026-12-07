using System.Globalization;
using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace Tsdm.Core;

/// <summary>Catalog row returned from <c>sys.procedures</c> or <c>sys.all_objects</c> joined to
/// <c>sys.schemas</c> (OE-002 §9).</summary>
public sealed record StoredProcedureCatalogEntry(
    string SchemaName,
    string Name,
    int ObjectId,
    bool IsMsShipped,
    DateTime CreateDate = default)
{
    public bool IsSystemProcedure => IsMsShipped;

    public bool IsUserProcedure => !IsMsShipped;
}

/// <summary>Catalog row returned from <c>sys.objects</c> joined to <c>sys.schemas</c> for
/// table-valued, scalar-valued, and aggregate functions (OE-002 §9).</summary>
public sealed record FunctionCatalogEntry(
    string SchemaName,
    string Name,
    int ObjectId,
    string Type,
    bool IsMsShipped = false,
    DateTime CreateDate = default)
{
    private string NormalizedType => Type.Trim().ToUpperInvariant();

    public bool IsTableValued => !IsMsShipped && NormalizedType is "IF" or "TF" or "FT";

    public bool IsScalarValued => !IsMsShipped && NormalizedType is "FN" or "FS";

    public bool IsAggregate => !IsMsShipped && NormalizedType is "AF";
}

/// <summary>Catalog row returned from <c>sys.all_parameters</c> joined to <c>sys.types</c> (OE-002 §9).</summary>
public sealed record ParameterCatalogEntry(
    string Name,
    int ParameterId,
    string TypeName,
    string? QualifiedUserType,
    short MaxLength,
    byte Precision,
    byte Scale,
    bool IsTypedXml,
    bool IsOutput,
    bool HasDefaultValue)
{
    /// <summary>Scalar and aggregate functions expose their return type as <c>parameter_id = 0</c>.</summary>
    public bool IsReturnValue => ParameterId == 0;
}

/// <summary>Catalog row returned from <c>sys.triggers WHERE parent_class = 0</c> (OE-002 §9).</summary>
public sealed record DatabaseTriggerCatalogEntry(
    string Name,
    int ObjectId,
    bool IsDisabled);

/// <summary>Catalog row returned from <c>sys.types</c> (user-defined data types) or <c>sys.table_types</c>,
/// joined to <c>sys.schemas</c> (OE-002 §9).</summary>
public sealed record UserDefinedTypeCatalogEntry(
    string SchemaName,
    string Name,
    int UserTypeId);

/// <summary>Catalog row returned from <c>sys.sequences</c> joined to <c>sys.schemas</c> (OE-002 §9).</summary>
public sealed record SequenceCatalogEntry(
    string SchemaName,
    string Name,
    int ObjectId,
    DateTime CreateDate = default);

/// <summary>Builds Programmability folders, stored procedures, functions, and parameter/return-value nodes
/// (OE-002 §4, §5, §7, §9; OE-003 §5; OE-005 §5; OQ-010).</summary>
public static class ObjectExplorerProgrammability
{
    public const string ParameterInputNoDefaultLabelKey = "ObjectExplorerParameterInputNoDefault";
    public const string DefaultParameterInputNoDefaultFormat = "{0} ({1}, Input, No default)";

    public const string ParameterInputDefaultLabelKey = "ObjectExplorerParameterInputDefault";
    public const string DefaultParameterInputDefaultFormat = "{0} ({1}, Input, Default)";

    public const string ParameterOutputNoDefaultLabelKey = "ObjectExplorerParameterOutputNoDefault";
    public const string DefaultParameterOutputNoDefaultFormat = "{0} ({1}, Input/Output, No default)";

    public const string ParameterOutputDefaultLabelKey = "ObjectExplorerParameterOutputDefault";
    public const string DefaultParameterOutputDefaultFormat = "{0} ({1}, Input/Output, Default)";

    public const string ProcedureReturnValueLabelKey = "ObjectExplorerProcedureReturnValue";
    public const string DefaultProcedureReturnValueText = "Returns integer";

    /// <summary>OE-002 §5 († / OQ-010): function return-value node format; kept centralized so it is easy to change.</summary>
    public const string FunctionReturnValueLabelKey = "ObjectExplorerFunctionReturnValue";
    public const string DefaultFunctionReturnValueFormat = "Returns {0}";

    private static readonly (ObjectExplorerFolderKind Kind, string Key, string LabelKey, string DefaultLabel, bool SupportsFiltering)[] ProgrammabilityFolders =
    [
        (ObjectExplorerFolderKind.StoredProcedures, "Folder:StoredProcedures", "ObjectExplorerStoredProcedures", "Stored Procedures", true),
        (ObjectExplorerFolderKind.Functions, "Folder:Functions", "ObjectExplorerFunctions", "Functions", false),
        (ObjectExplorerFolderKind.DatabaseTriggers, "Folder:DatabaseTriggers", "ObjectExplorerDatabaseTriggers", "Database Triggers", false),
        (ObjectExplorerFolderKind.Types, "Folder:Types", "ObjectExplorerTypes", "Types", false),
        (ObjectExplorerFolderKind.Sequences, "Folder:Sequences", "ObjectExplorerSequences", "Sequences", true)
    ];

    private static readonly (ObjectExplorerFolderKind Kind, string Key, string LabelKey, string DefaultLabel, bool SupportsFiltering)[] TypesFolders =
    [
        (ObjectExplorerFolderKind.SystemDataTypes, "Folder:SystemDataTypes", "ObjectExplorerSystemDataTypes", "System Data Types", false),
        (ObjectExplorerFolderKind.UserDefinedDataTypes, "Folder:UserDefinedDataTypes", "ObjectExplorerUserDefinedDataTypes", "User-Defined Data Types", true),
        (ObjectExplorerFolderKind.UserDefinedTableTypes, "Folder:UserDefinedTableTypes", "ObjectExplorerUserDefinedTableTypes", "User-Defined Table Types", true)
    ];

    private static readonly (ObjectExplorerFolderKind Kind, string Key, string LabelKey, string DefaultLabel, bool SupportsFiltering)[] FunctionFolders =
    [
        (ObjectExplorerFolderKind.TableValuedFunctions, "Folder:TableValuedFunctions", "ObjectExplorerTableValuedFunctions", "Table-valued Functions", true),
        (ObjectExplorerFolderKind.ScalarValuedFunctions, "Folder:ScalarValuedFunctions", "ObjectExplorerScalarValuedFunctions", "Scalar-valued Functions", true),
        (ObjectExplorerFolderKind.AggregateFunctions, "Folder:AggregateFunctions", "ObjectExplorerAggregateFunctions", "Aggregate Functions", false),
        (ObjectExplorerFolderKind.SystemFunctions, "Folder:SystemFunctions", "ObjectExplorerSystemFunctions", "System Functions", false)
    ];

    /// <summary>Returns the five Programmability child folders in OE-002 §4 order:
    /// Stored Procedures, Functions, Database Triggers, Types, Sequences. Out-of-scope folders are omitted.</summary>
    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateProgrammabilityChildFolders(string databaseName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        return CreateDatabaseFolders(ProgrammabilityFolders, databaseName);
    }

    /// <summary>Returns the four Functions child folders in OE-002 §4 order:
    /// Table-valued Functions, Scalar-valued Functions, Aggregate Functions, System Functions.</summary>
    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateFunctionsChildFolders(string databaseName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        return CreateDatabaseFolders(FunctionFolders, databaseName);
    }

    /// <summary>Returns the three Types child folders in OE-002 §4 order:
    /// System Data Types, User-Defined Data Types, User-Defined Table Types.</summary>
    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateTypesChildFolders(string databaseName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        return CreateDatabaseFolders(TypesFolders, databaseName);
    }

    /// <summary>Returns database DDL triggers ordered by name; disabled triggers get the disabled badge
    /// (OE-002 §4, §5; OE-003 §5).</summary>
    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateDatabaseTriggerNodes(
        string databaseName,
        IEnumerable<DatabaseTriggerCatalogEntry> entries)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentNullException.ThrowIfNull(entries);

        return entries
            .Select(entry => new ObjectExplorerNodeDescriptor(
                Key: $"DatabaseTrigger:{entry.Name}",
                Text: entry.Name,
                Kind: ObjectExplorerIcons.ResolveKind(
                    ObjectExplorerNodeKind.Trigger,
                    entry.IsDisabled ? ObjectExplorerIconState.Disabled : ObjectExplorerIconState.None),
                DatabaseName: databaseName,
                ObjectName: entry.Name,
                ObjectId: entry.ObjectId))
            .OrderBy(node => node.Text, ObjectExplorerTablesAndViews.DisplayNameComparer)
            .ToArray();
    }

    /// <summary>Returns user-defined data types as <c>&lt;schema&gt;.&lt;name&gt;</c> ordered A–Z (OE-002 §4, §5).</summary>
    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateUserDefinedDataTypeNodes(
        string databaseName,
        IEnumerable<UserDefinedTypeCatalogEntry> entries) =>
        CreateTypeNodes(databaseName, entries, ObjectExplorerNodeKind.DataType, "UserDefinedDataType");

    /// <summary>Returns user-defined table types as <c>&lt;schema&gt;.&lt;name&gt;</c> ordered A–Z (OE-002 §4, §5).</summary>
    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateUserDefinedTableTypeNodes(
        string databaseName,
        IEnumerable<UserDefinedTypeCatalogEntry> entries) =>
        CreateTypeNodes(databaseName, entries, ObjectExplorerNodeKind.TableType, "UserDefinedTableType");

    /// <summary>Returns sequences as <c>&lt;schema&gt;.&lt;name&gt;</c> ordered A–Z (OE-002 §4, §5).</summary>
    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateSequenceNodes(
        string databaseName,
        IEnumerable<SequenceCatalogEntry> entries)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentNullException.ThrowIfNull(entries);

        return entries
            .Select(entry =>
            {
                var displayName = ObjectExplorerTablesAndViews.FormatSchemaQualifiedName(entry.SchemaName, entry.Name);
                return new ObjectExplorerNodeDescriptor(
                    Key: $"Sequence:{displayName}",
                    Text: displayName,
                    Kind: ObjectExplorerNodeKind.Sequence,
                    DatabaseName: databaseName,
                    SchemaName: entry.SchemaName,
                    ObjectName: entry.Name,
                    ObjectId: entry.ObjectId);
            })
            .OrderBy(node => node.Text, ObjectExplorerTablesAndViews.DisplayNameComparer)
            .ToArray();
    }

    private static ObjectExplorerNodeDescriptor[] CreateTypeNodes(
        string databaseName,
        IEnumerable<UserDefinedTypeCatalogEntry> entries,
        ObjectExplorerNodeKind kind,
        string keyPrefix)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentNullException.ThrowIfNull(entries);

        return entries
            .Select(entry =>
            {
                var displayName = ObjectExplorerTablesAndViews.FormatSchemaQualifiedName(entry.SchemaName, entry.Name);
                return new ObjectExplorerNodeDescriptor(
                    Key: $"{keyPrefix}:{displayName}",
                    Text: displayName,
                    Kind: kind,
                    DatabaseName: databaseName,
                    SchemaName: entry.SchemaName,
                    ObjectName: entry.Name);
            })
            .OrderBy(node => node.Text, ObjectExplorerTablesAndViews.DisplayNameComparer)
            .ToArray();
    }

    public static ObjectExplorerNodeDescriptor CreateSystemStoredProceduresFolder(string databaseName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        return new ObjectExplorerNodeDescriptor(
            Key: "Folder:SystemStoredProcedures",
            Text: "System Stored Procedures",
            Kind: ObjectExplorerNodeKind.Folder,
            FolderKind: ObjectExplorerFolderKind.SystemStoredProcedures,
            LabelKey: "ObjectExplorerSystemStoredProcedures",
            HasLazyChildren: true,
            SupportsFiltering: true,
            DatabaseName: databaseName);
    }

    public static ObjectExplorerNodeDescriptor CreateStoredProcedureNode(string databaseName, StoredProcedureCatalogEntry entry)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentNullException.ThrowIfNull(entry);

        var displayName = ObjectExplorerTablesAndViews.FormatSchemaQualifiedName(entry.SchemaName, entry.Name);
        return new ObjectExplorerNodeDescriptor(
            Key: $"StoredProcedure:{displayName}",
            Text: displayName,
            Kind: ObjectExplorerNodeKind.StoredProcedure,
            FolderKind: ObjectExplorerFolderKind.StoredProcedure,
            HasLazyChildren: true,
            SupportsFiltering: false,
            DatabaseName: databaseName,
            SchemaName: entry.SchemaName,
            ObjectName: entry.Name,
            ObjectId: entry.ObjectId);
    }

    public static ObjectExplorerNodeDescriptor CreateFunctionNode(string databaseName, FunctionCatalogEntry entry)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentNullException.ThrowIfNull(entry);

        var (kind, folderKind, keyPrefix) = entry switch
        {
            { IsTableValued: true } => (ObjectExplorerNodeKind.TableValuedFunction, ObjectExplorerFolderKind.TableValuedFunction, "TableValuedFunction"),
            { IsScalarValued: true } => (ObjectExplorerNodeKind.ScalarFunction, ObjectExplorerFolderKind.ScalarValuedFunction, "ScalarValuedFunction"),
            { IsAggregate: true } => (ObjectExplorerNodeKind.AggregateFunction, ObjectExplorerFolderKind.AggregateFunction, "AggregateFunction"),
            _ => throw new ArgumentException($"Unsupported function type '{entry.Type}'.", nameof(entry))
        };

        var displayName = ObjectExplorerTablesAndViews.FormatSchemaQualifiedName(entry.SchemaName, entry.Name);
        return new ObjectExplorerNodeDescriptor(
            Key: $"{keyPrefix}:{displayName}",
            Text: displayName,
            Kind: kind,
            FolderKind: folderKind,
            HasLazyChildren: true,
            SupportsFiltering: false,
            DatabaseName: databaseName,
            SchemaName: entry.SchemaName,
            ObjectName: entry.Name,
            ObjectId: entry.ObjectId);
    }

    /// <summary>Returns <c>System Stored Procedures</c> followed by user stored procedures ordered A–Z
    /// by display text (OE-002 §4, §5, §7).</summary>
    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateStoredProceduresFolderChildren(
        string databaseName,
        IEnumerable<StoredProcedureCatalogEntry> entries)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentNullException.ThrowIfNull(entries);

        var children = new List<ObjectExplorerNodeDescriptor>
        {
            CreateSystemStoredProceduresFolder(databaseName)
        };

        var userProcedures = entries
            .Where(entry => entry.IsUserProcedure)
            .Select(entry => CreateStoredProcedureNode(databaseName, entry))
            .OrderBy(node => node.Text, ObjectExplorerTablesAndViews.DisplayNameComparer);

        children.AddRange(userProcedures);
        return children;
    }

    /// <summary>Returns system stored procedures (<c>is_ms_shipped = 1</c>) ordered A–Z (OE-002 §4, §7).</summary>
    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateSystemStoredProcedureNodes(
        string databaseName,
        IEnumerable<StoredProcedureCatalogEntry> entries)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentNullException.ThrowIfNull(entries);

        return entries
            .Where(entry => entry.IsSystemProcedure)
            .Select(entry => CreateStoredProcedureNode(databaseName, entry))
            .OrderBy(node => node.Text, ObjectExplorerTablesAndViews.DisplayNameComparer)
            .ToArray();
    }

    /// <summary>Returns table-valued functions (<c>IF</c>, <c>TF</c>, <c>FT</c>) ordered A–Z (OE-002 §4, §9).</summary>
    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateTableValuedFunctionNodes(
        string databaseName,
        IEnumerable<FunctionCatalogEntry> entries)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentNullException.ThrowIfNull(entries);

        return entries
            .Where(entry => entry.IsTableValued)
            .Select(entry => CreateFunctionNode(databaseName, entry))
            .OrderBy(node => node.Text, ObjectExplorerTablesAndViews.DisplayNameComparer)
            .ToArray();
    }

    /// <summary>Returns scalar-valued functions (<c>FN</c>, <c>FS</c>) ordered A–Z (OE-002 §4, §9).</summary>
    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateScalarValuedFunctionNodes(
        string databaseName,
        IEnumerable<FunctionCatalogEntry> entries)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentNullException.ThrowIfNull(entries);

        return entries
            .Where(entry => entry.IsScalarValued)
            .Select(entry => CreateFunctionNode(databaseName, entry))
            .OrderBy(node => node.Text, ObjectExplorerTablesAndViews.DisplayNameComparer)
            .ToArray();
    }

    /// <summary>Returns aggregate functions (<c>AF</c>) ordered A–Z (OE-002 §4, §9).</summary>
    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateAggregateFunctionNodes(
        string databaseName,
        IEnumerable<FunctionCatalogEntry> entries)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentNullException.ThrowIfNull(entries);

        return entries
            .Where(entry => entry.IsAggregate)
            .Select(entry => CreateFunctionNode(databaseName, entry))
            .OrderBy(node => node.Text, ObjectExplorerTablesAndViews.DisplayNameComparer)
            .ToArray();
    }

    /// <summary>Returns the <c>Parameters</c> child folder of a stored procedure or function (OE-002 §4).</summary>
    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateRoutineChildFolders(
        string databaseName,
        string? schemaName,
        string? objectName,
        int? objectId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        return
        [
            new ObjectExplorerNodeDescriptor(
                Key: "Folder:Parameters",
                Text: "Parameters",
                Kind: ObjectExplorerNodeKind.Folder,
                FolderKind: ObjectExplorerFolderKind.Parameters,
                LabelKey: "ObjectExplorerParameters",
                HasLazyChildren: true,
                SupportsFiltering: false,
                DatabaseName: databaseName,
                SchemaName: schemaName,
                ObjectName: objectName,
                ObjectId: objectId)
        ];
    }

    /// <summary>Builds parameter nodes in declaration order followed by the return-value node for
    /// procedures (<c>Returns integer</c>) and scalar/aggregate functions (<c>Returns &lt;type&gt;</c>, OQ-010).</summary>
    public static IReadOnlyList<ObjectExplorerNodeDescriptor> CreateParameters(
        IEnumerable<ParameterCatalogEntry> entries,
        ObjectExplorerFolderKind parentRoutineKind,
        string? routineDefinition = null)
    {
        ArgumentNullException.ThrowIfNull(entries);

        var entryList = entries.ToArray();
        var defaultsFromDefinition = ParseParametersWithDefaults(routineDefinition);
        var nodes = new List<ObjectExplorerNodeDescriptor>();

        foreach (var entry in entryList
            .Where(parameter => !parameter.IsReturnValue && !string.IsNullOrWhiteSpace(parameter.Name))
            .OrderBy(parameter => parameter.ParameterId))
        {
            var formattedType = ObjectExplorerTableChildren.FormatType(
                entry.TypeName,
                entry.QualifiedUserType,
                entry.MaxLength,
                entry.Precision,
                entry.Scale,
                entry.IsTypedXml);

            var hasDefault = entry.HasDefaultValue || defaultsFromDefinition.Contains(entry.Name);
            var (labelKey, format) = (entry.IsOutput, hasDefault) switch
            {
                (false, false) => (ParameterInputNoDefaultLabelKey, DefaultParameterInputNoDefaultFormat),
                (false, true) => (ParameterInputDefaultLabelKey, DefaultParameterInputDefaultFormat),
                (true, false) => (ParameterOutputNoDefaultLabelKey, DefaultParameterOutputNoDefaultFormat),
                (true, true) => (ParameterOutputDefaultLabelKey, DefaultParameterOutputDefaultFormat)
            };

            nodes.Add(new ObjectExplorerNodeDescriptor(
                Key: FormattableString.Invariant($"Parameter:{entry.ParameterId}:{entry.Name}"),
                Text: string.Format(CultureInfo.InvariantCulture, format, entry.Name, formattedType),
                Kind: entry.IsOutput ? ObjectExplorerNodeKind.OutputParameter : ObjectExplorerNodeKind.Parameter,
                FolderKind: ObjectExplorerFolderKind.None,
                LabelKey: labelKey,
                HasLazyChildren: false,
                SupportsFiltering: false,
                ObjectName: entry.Name,
                LabelFormatArgument: entry.Name,
                DefaultLabelFormat: format,
                SecondLabelFormatArgument: formattedType));
        }

        if (parentRoutineKind == ObjectExplorerFolderKind.StoredProcedure)
        {
            nodes.Add(new ObjectExplorerNodeDescriptor(
                Key: "ReturnValue",
                Text: DefaultProcedureReturnValueText,
                Kind: ObjectExplorerNodeKind.ReturnValue,
                FolderKind: ObjectExplorerFolderKind.None,
                LabelKey: ProcedureReturnValueLabelKey,
                HasLazyChildren: false,
                SupportsFiltering: false));
        }
        else if (entryList.FirstOrDefault(parameter => parameter.IsReturnValue) is { } returnParameter)
        {
            var returnType = ObjectExplorerTableChildren.FormatType(
                returnParameter.TypeName,
                returnParameter.QualifiedUserType,
                returnParameter.MaxLength,
                returnParameter.Precision,
                returnParameter.Scale,
                returnParameter.IsTypedXml);

            nodes.Add(new ObjectExplorerNodeDescriptor(
                Key: "ReturnValue",
                Text: string.Format(CultureInfo.InvariantCulture, DefaultFunctionReturnValueFormat, returnType),
                Kind: ObjectExplorerNodeKind.ReturnValue,
                FolderKind: ObjectExplorerFolderKind.None,
                LabelKey: FunctionReturnValueLabelKey,
                HasLazyChildren: false,
                SupportsFiltering: false,
                LabelFormatArgument: returnType,
                DefaultLabelFormat: DefaultFunctionReturnValueFormat));
        }

        return nodes;
    }

    /// <summary>Extracts T-SQL parameter names that declare a default value (e.g. <c>@From datetime = NULL</c>).
    /// SQL Server sets <c>sys.parameters.has_default_value = 0</c> for T-SQL routines, so this supplements
    /// the catalog query when the routine definition is readable.</summary>
    public static IReadOnlySet<string> ParseParametersWithDefaults(string? routineDefinition)
    {
        if (string.IsNullOrWhiteSpace(routineDefinition))
            return EmptyStringSet;

        var parser = new TSql160Parser(initialQuotedIdentifiers: true);
        using var reader = new StringReader(routineDefinition);
        var fragment = parser.Parse(reader, out _);
        if (fragment == null)
            return EmptyStringSet;

        var collector = new DefaultParameterCollector();
        fragment.Accept(collector);
        return collector.ParametersWithDefaults;
    }

    private static readonly IReadOnlySet<string> EmptyStringSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    private static ObjectExplorerNodeDescriptor[] CreateDatabaseFolders(
        (ObjectExplorerFolderKind Kind, string Key, string LabelKey, string DefaultLabel, bool SupportsFiltering)[] folders,
        string databaseName)
    {
        var result = new ObjectExplorerNodeDescriptor[folders.Length];
        for (var i = 0; i < folders.Length; i++)
        {
            var folder = folders[i];
            result[i] = new ObjectExplorerNodeDescriptor(
                Key: folder.Key,
                Text: folder.DefaultLabel,
                Kind: ObjectExplorerNodeKind.Folder,
                FolderKind: folder.Kind,
                LabelKey: folder.LabelKey,
                HasLazyChildren: true,
                SupportsFiltering: folder.SupportsFiltering,
                DatabaseName: databaseName);
        }
        return result;
    }

    private sealed class DefaultParameterCollector : TSqlFragmentVisitor
    {
        public HashSet<string> ParametersWithDefaults { get; } = new(StringComparer.OrdinalIgnoreCase);

        public override void ExplicitVisit(CreateProcedureStatement node) => Collect(node.Parameters);
        public override void ExplicitVisit(AlterProcedureStatement node) => Collect(node.Parameters);
        public override void ExplicitVisit(CreateOrAlterProcedureStatement node) => Collect(node.Parameters);
        public override void ExplicitVisit(CreateFunctionStatement node) => Collect(node.Parameters);
        public override void ExplicitVisit(AlterFunctionStatement node) => Collect(node.Parameters);
        public override void ExplicitVisit(CreateOrAlterFunctionStatement node) => Collect(node.Parameters);

        private void Collect(IList<ProcedureParameter>? parameters)
        {
            if (parameters == null)
                return;

            foreach (var parameter in parameters)
            {
                if (parameter.Value != null && parameter.VariableName?.Value is { Length: > 0 } name)
                    ParametersWithDefaults.Add(name);
            }
        }
    }
}
