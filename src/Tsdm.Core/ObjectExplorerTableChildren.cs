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

public static class ObjectExplorerTableChildren
{
    public static IEnumerable<ObjectExplorerNodeDescriptor> CreateColumns(IEnumerable<ColumnCatalogEntry> columns) =>
        columns.OrderBy(column => column.Ordinal).Select(CreateColumn);

    public static IEnumerable<ObjectExplorerNodeDescriptor> CreateNamedNodes(
        IEnumerable<(string Name, ObjectExplorerNodeKind Kind)> entries) =>
        entries.OrderBy(entry => entry.Name, ObjectExplorerTablesAndViews.DisplayNameComparer)
            .Select(entry => new ObjectExplorerNodeDescriptor(entry.Name, entry.Name, entry.Kind));

    private static ObjectExplorerNodeDescriptor CreateColumn(ColumnCatalogEntry column)
    {
        var type = FormatType(column);
        if (column.IsForeignKey)
            type = "FK, " + type;
        if (column.IsPrimaryKey)
            type = "PK, " + type;

        var kind = (column.IsPrimaryKey, column.IsForeignKey, column.IsComputed) switch
        {
            (true, _, _) => ObjectExplorerNodeKind.PrimaryKeyColumn,
            (_, true, _) => ObjectExplorerNodeKind.ForeignKeyColumn,
            (_, _, true) => ObjectExplorerNodeKind.ComputedColumn,
            _ => ObjectExplorerNodeKind.Column
        };
        var format = column.IsNullable ? "{0} ({1}, null)" : "{0} ({1}, not null)";
        return new ObjectExplorerNodeDescriptor(
            column.Name,
            string.Format(System.Globalization.CultureInfo.InvariantCulture, format, column.Name, type),
            kind,
            LabelKey: column.IsNullable ? "ObjectExplorerNullableColumn" : "ObjectExplorerRequiredColumn",
            LabelFormatArgument: column.Name,
            DefaultLabelFormat: format,
            SecondLabelFormatArgument: type);
    }

    private static string FormatType(ColumnCatalogEntry column)
    {
        if (column.QualifiedUserType is { } userType)
            return userType;

        return column.TypeName switch
        {
            "nvarchar" or "nchar" => FormatLength(column.TypeName, column.MaxLength / 2, column.MaxLength == -1),
            "varchar" or "char" or "varbinary" or "binary" =>
                FormatLength(column.TypeName, column.MaxLength, column.MaxLength == -1),
            "decimal" or "numeric" => FormattableString.Invariant($"{column.TypeName}({column.Precision},{column.Scale})"),
            "datetime2" or "datetimeoffset" or "time" => FormattableString.Invariant($"{column.TypeName}({column.Scale})"),
            "xml" when column.IsTypedXml => "XML(.)",
            _ => column.TypeName
        };
    }

    private static string FormatLength(string typeName, int length, bool isMax) =>
        isMax ? $"{typeName}(max)" : FormattableString.Invariant($"{typeName}({length})");
}
