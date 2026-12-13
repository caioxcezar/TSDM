using System.Globalization;

namespace Tsdm.Core;

public sealed record ColumnCatalogEntry(
    string Name,
    int Ordinal,
    string TypeName,
    string? QualifiedUserType,
    short MaxLength,
    byte Precision,
    byte Scale,
    bool IsTypedXml,
    bool IsNullable,
    bool IsPrimaryKey,
    bool IsForeignKey,
    bool IsComputed);

public sealed record TriggerCatalogEntry(
    string Name,
    int ObjectId,
    bool IsDisabled,
    string? SchemaName = null);

public sealed record IndexCatalogEntry(
    string Name,
    int IndexId,
    byte Type,
    string TypeDescription,
    bool IsUnique,
    bool IsPrimaryKey,
    bool IsUniqueConstraint,
    bool IsDisabled);

public sealed record StatisticsCatalogEntry(
    string Name,
    int StatsId,
    bool IsIndexStatistic = false);

public static class ObjectExplorerTableChildren
{
    private const byte ClusteredIndexType = 1;
    private const byte NonClusteredIndexType = 2;
    private const byte XmlIndexType = 3;
    private const byte SpatialIndexType = 4;
    private const byte ClusteredColumnstoreIndexType = 5;
    private const byte NonClusteredColumnstoreIndexType = 6;
    private const byte NonClusteredHashIndexType = 7;

    public static IEnumerable<ObjectExplorerNodeDescriptor> CreateColumns(IEnumerable<ColumnCatalogEntry> columns) =>
        columns.OrderBy(column => column.Ordinal).Select(CreateColumn);

    public static IEnumerable<ObjectExplorerNodeDescriptor> CreateNamedNodes(
        IEnumerable<(string Name, ObjectExplorerNodeKind Kind)> entries) =>
        entries.OrderBy(entry => entry.Name, ObjectExplorerTablesAndViews.DisplayNameComparer)
            .Select(entry => new ObjectExplorerNodeDescriptor(entry.Name, entry.Name, entry.Kind, ObjectName: entry.Name));

    public static IEnumerable<ObjectExplorerNodeDescriptor> CreateTriggers(
        IEnumerable<TriggerCatalogEntry> triggers,
        string? databaseName = null,
        string? schemaName = null)
    {
        ArgumentNullException.ThrowIfNull(triggers);

        return triggers
            .OrderBy(trigger => trigger.Name, ObjectExplorerTablesAndViews.DisplayNameComparer)
            .Select(trigger => CreateTrigger(trigger, databaseName, schemaName));
    }

    public static IEnumerable<ObjectExplorerNodeDescriptor> CreateIndexes(
        IEnumerable<IndexCatalogEntry> indexes,
        string? databaseName = null,
        string? schemaName = null)
    {
        ArgumentNullException.ThrowIfNull(indexes);

        return indexes
            .Where(index => !string.IsNullOrWhiteSpace(index.Name))
            .Select(index => CreateIndex(index, databaseName, schemaName))
            .OrderBy(node => node.Text, ObjectExplorerTablesAndViews.DisplayNameComparer);
    }

    public static IEnumerable<ObjectExplorerNodeDescriptor> CreateStatistics(
        IEnumerable<StatisticsCatalogEntry> statistics,
        string? databaseName = null,
        string? schemaName = null)
    {
        ArgumentNullException.ThrowIfNull(statistics);

        return statistics
            .OrderBy(stat => stat.Name, ObjectExplorerTablesAndViews.DisplayNameComparer)
            .Select(stat => new ObjectExplorerNodeDescriptor(
                Key: $"Statistics:{stat.Name}",
                Text: stat.Name,
                Kind: ObjectExplorerNodeKind.Statistics,
                DatabaseName: databaseName,
                SchemaName: schemaName,
                ObjectName: stat.Name,
                IsIndexStatistic: stat.IsIndexStatistic));
    }

    private static ObjectExplorerNodeDescriptor CreateTrigger(
        TriggerCatalogEntry trigger,
        string? databaseName,
        string? schemaName)
    {
        var flags = trigger.IsDisabled ? ObjectExplorerIconState.Disabled : ObjectExplorerIconState.None;
        var kind = ObjectExplorerIcons.ResolveKind(ObjectExplorerNodeKind.Trigger, flags);
        return new ObjectExplorerNodeDescriptor(
            Key: $"Trigger:{trigger.Name}",
            Text: trigger.Name,
            Kind: kind,
            DatabaseName: databaseName,
            SchemaName: trigger.SchemaName ?? schemaName,
            ObjectName: trigger.Name,
            ObjectId: trigger.ObjectId);
    }

    private static ObjectExplorerNodeDescriptor CreateIndex(
        IndexCatalogEntry index,
        string? databaseName,
        string? schemaName)
    {
        var flags = ObjectExplorerIconState.None;
        if (index.IsDisabled)
            flags |= ObjectExplorerIconState.Disabled;
        if (index.Type is ClusteredColumnstoreIndexType or NonClusteredColumnstoreIndexType)
            flags |= ObjectExplorerIconState.ColumnStore;
        else if (index.Type == ClusteredIndexType)
            flags |= ObjectExplorerIconState.Clustered;

        var kind = ObjectExplorerIcons.ResolveKind(ObjectExplorerNodeKind.Index, flags);
        var (labelKey, format, secondArg) = ResolveIndexLabel(index);
        var text = string.Format(CultureInfo.InvariantCulture, format, index.Name, secondArg);

        return new ObjectExplorerNodeDescriptor(
            Key: $"Index:{index.Name}",
            Text: text,
            Kind: kind,
            LabelKey: labelKey,
            DatabaseName: databaseName,
            SchemaName: schemaName,
            ObjectName: index.Name,
            LabelFormatArgument: index.Name,
            DefaultLabelFormat: format,
            SecondLabelFormatArgument: secondArg);
    }

    private static (string LabelKey, string DefaultFormat, string? SecondArg) ResolveIndexLabel(IndexCatalogEntry index) =>
        index.Type switch
        {
            ClusteredIndexType when index.IsPrimaryKey =>
                ("ObjectExplorerIndexClustered", "{0} (Clustered)", null),
            ClusteredIndexType when index.IsUnique =>
                ("ObjectExplorerIndexUniqueClustered", "{0} (Unique, Clustered)", null),
            ClusteredIndexType =>
                ("ObjectExplorerIndexNonUniqueClustered", "{0} (Non-Unique, Clustered)", null),
            NonClusteredIndexType when index.IsUnique =>
                ("ObjectExplorerIndexUniqueNonClustered", "{0} (Unique, Non-Clustered)", null),
            NonClusteredIndexType =>
                ("ObjectExplorerIndexNonUniqueNonClustered", "{0} (Non-Unique, Non-Clustered)", null),
            XmlIndexType =>
                ("ObjectExplorerIndexXml", "{0} (XML)", null),
            SpatialIndexType =>
                ("ObjectExplorerIndexSpatial", "{0} (Spatial)", null),
            ClusteredColumnstoreIndexType =>
                ("ObjectExplorerIndexClusteredColumnstore", "{0} (Clustered, Columnstore)", null),
            NonClusteredColumnstoreIndexType =>
                ("ObjectExplorerIndexNonClusteredColumnstore", "{0} (Non-Clustered, Columnstore)", null),
            NonClusteredHashIndexType when index.IsUnique =>
                ("ObjectExplorerIndexUniqueHash", "{0} (Unique, Non-Clustered, Hash)", null),
            NonClusteredHashIndexType =>
                ("ObjectExplorerIndexNonUniqueHash", "{0} (Non-Unique, Non-Clustered, Hash)", null),
            _ =>
                ("ObjectExplorerIndexOther", "{0} ({1})",
                    string.IsNullOrWhiteSpace(index.TypeDescription) ? "Non-Clustered" : index.TypeDescription)
        };

    private static ObjectExplorerNodeDescriptor CreateColumn(ColumnCatalogEntry column)
    {
        var type = FormatType(column);
        if (column.IsForeignKey)
            type = "FK, " + type;
        if (column.IsPrimaryKey)
            type = "PK, " + type;

        var flags = ObjectExplorerIconState.None;
        if (column.IsPrimaryKey)
            flags |= ObjectExplorerIconState.PrimaryKey;
        if (column.IsForeignKey)
            flags |= ObjectExplorerIconState.ForeignKey;
        if (column.IsComputed)
            flags |= ObjectExplorerIconState.Computed;

        var kind = ObjectExplorerIcons.ResolveKind(ObjectExplorerNodeKind.Column, flags);
        var format = column.IsNullable ? "{0} ({1}, null)" : "{0} ({1}, not null)";
        return new ObjectExplorerNodeDescriptor(
            column.Name,
            string.Format(System.Globalization.CultureInfo.InvariantCulture, format, column.Name, type),
            kind,
            LabelKey: column.IsNullable ? "ObjectExplorerNullableColumn" : "ObjectExplorerRequiredColumn",
            ObjectName: column.Name,
            LabelFormatArgument: column.Name,
            DefaultLabelFormat: format,
            SecondLabelFormatArgument: type);
    }

    private static string FormatType(ColumnCatalogEntry column) =>
        FormatType(column.TypeName, column.QualifiedUserType, column.MaxLength, column.Precision, column.Scale, column.IsTypedXml);

    internal static string FormatType(
        string typeName,
        string? qualifiedUserType,
        short maxLength,
        byte precision,
        byte scale,
        bool isTypedXml)
    {
        if (qualifiedUserType is { } userType)
            return userType;

        return typeName switch
        {
            "nvarchar" or "nchar" => FormatLength(typeName, maxLength / 2, maxLength == -1),
            "varchar" or "char" or "varbinary" or "binary" =>
                FormatLength(typeName, maxLength, maxLength == -1),
            "decimal" or "numeric" => FormattableString.Invariant($"{typeName}({precision},{scale})"),
            "datetime2" or "datetimeoffset" or "time" => FormattableString.Invariant($"{typeName}({scale})"),
            "xml" when isTypedXml => "XML(.)",
            _ => typeName
        };
    }

    private static string FormatLength(string typeName, int length, bool isMax) =>
        isMax ? $"{typeName}(max)" : FormattableString.Invariant($"{typeName}({length})");
}
