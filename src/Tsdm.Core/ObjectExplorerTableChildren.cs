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
