using System.Globalization;
using System.Text;

namespace Tsdm.Core;

/// <summary>What Column Mappings does with the destination table before loading (P2-010 §4 Column Mappings).</summary>
public enum ImportExportTableAction { Create, DeleteRows, Append }

/// <summary>One row of the Column Mappings grid: a source column and the destination column it fills, or
/// <c>null</c> for <c>&lt;ignore&gt;</c>. <see cref="Type"/> and <see cref="Nullable"/> describe the destination
/// column: editable for a new table, the existing column's definition otherwise.</summary>
public sealed record ImportExportColumnMapping(int SourceOrdinal, string Source, string SourceType, string? Destination,
    string Type, bool Nullable)
{
    public bool IsIgnored => Destination is null;
}

/// <summary>Size, Precision and Scale of a destination type as shown in the Column Mappings grid.</summary>
public sealed record ImportExportTypeParts(string BaseType, string Size, string Precision, string Scale);

/// <summary>Why Column Mappings cannot be accepted, and the destination column concerned.</summary>
public enum ImportExportMappingProblemKind { NothingMapped, DuplicateDestination, InvalidColumnName, InvalidType, UnknownColumn }

public sealed record ImportExportMappingProblem(ImportExportMappingProblemKind Kind, string Column = "");

/// <summary>The Column Mappings dialog for one source and destination (P2-010 §4, §7 rule 4, §9): the table
/// options, the column mappings and the <c>CREATE TABLE</c> statement for a new destination table. Ignored columns
/// are left out of the statement, of <see cref="Copied"/> and of <see cref="Project"/>.</summary>
public sealed record ImportExportColumnMappings
{
    /// <summary>Longest identifier the engine accepts.</summary>
    public const int MaxNameLength = 128;

    /// <summary>Flat-file columns are strings until their types are changed (P2-010 §7 rule 3).</summary>
    public const string FlatFileColumnType = "varchar(50)";

    /// <summary>The columns of a flat-file source as Column Mappings lists them: the detected column names, each
    /// <see cref="FlatFileColumnType"/> and nullable.</summary>
    public static IReadOnlyList<ImportExportColumn> FlatFileColumns(FlatFileSample sample)
    {
        ArgumentNullException.ThrowIfNull(sample);
        return sample.Columns.Select(column => new ImportExportColumn(column.Name, FlatFileColumnType, true)).ToArray();
    }

    private ImportExportColumnMappings(string source, ImportExportTable destination,
        IReadOnlyList<ImportExportColumn>? destinationColumns, IReadOnlyList<ImportExportColumnMapping> columns)
    {
        Source = source;
        Destination = destination;
        DestinationColumns = destinationColumns;
        Columns = columns;
        Action = destinationColumns is null ? ImportExportTableAction.Create : ImportExportTableAction.Append;
    }

    /// <summary>Source name shown at the top of the dialog.</summary>
    public string Source { get; }

    public ImportExportTable Destination { get; }

    /// <summary>The writable columns of an existing destination table, or <c>null</c> for a new table.</summary>
    public IReadOnlyList<ImportExportColumn>? DestinationColumns { get; }

    /// <summary>True when the destination is a flat file rather than a SQL table.</summary>
    public bool IsFlatFileDestination { get; private init; }

    /// <summary>Display name of the destination (file path for a flat file, <c>[schema].[table]</c> otherwise).</summary>
    public string DestinationDisplayName => _flatFileDestinationPath ?? Destination.DisplayName;

    private string? _flatFileDestinationPath;

    /// <summary>True when the wizard creates the destination table: Create destination table and Edit SQL... apply.</summary>
    public bool IsNewTable => !IsFlatFileDestination && DestinationColumns is null;

    public IReadOnlyList<ImportExportColumnMapping> Columns { get; private init; }

    public ImportExportTableAction Action { get; private init; }

    /// <summary>Drop and re-create destination table. The reference drops the table only when a saved package runs
    /// again; TSDM does not save packages, so the option stays off (P2-010 §4 †).</summary>
    public bool DropAndRecreate => false;

    public bool EnableIdentityInsert { get; init; }

    /// <summary>The statement edited on Create Table SQL Statement, or <c>null</c> while the generated one is used.
    /// An edited statement is kept when mappings change, until Auto Generate restores the default (P2-010 §4 †).</summary>
    public string? EditedCreateTableSql { get; private init; }

    /// <summary>Actions offered: Create destination table for a new table; Delete rows or Append rows for an
    /// existing one; none for a flat-file destination (P2-010 §4).</summary>
    public IReadOnlyList<ImportExportTableAction> AvailableActions => IsFlatFileDestination
        ? []
        : IsNewTable
            ? [ImportExportTableAction.Create]
            : [ImportExportTableAction.DeleteRows, ImportExportTableAction.Append];

    /// <summary>Destination column names offered for each row, after <c>&lt;ignore&gt;</c>: the existing table's
    /// writable columns, or for a new table the source column names.</summary>
    public IReadOnlyList<string> DestinationChoices => DestinationColumns is { } existing
        ? existing.Select(column => column.Name).ToArray()
        : Columns.Select(column => column.Source).ToArray();

    /// <summary>The columns that are copied, in source order: every row not set to <c>&lt;ignore&gt;</c>.</summary>
    public IReadOnlyList<ImportExportColumnMapping> Copied => Columns.Where(column => !column.IsIgnored).ToArray();

    /// <summary>Default mappings (P2-010 §7 rule 4). A new table gets every source column with its name, type and
    /// nullability; an existing table maps columns by name without case, and unmatched source columns are
    /// ignored. Computed and <c>rowversion</c> destination columns cannot be loaded and are not offered.</summary>
    public static ImportExportColumnMappings Create(string source, IReadOnlyList<ImportExportColumn> sourceColumns,
        ImportExportTable destination, IReadOnlyList<ImportExportColumn>? existingColumns)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(sourceColumns);
        ArgumentNullException.ThrowIfNull(destination);
        var writable = existingColumns?.Where(IsWritable).ToArray();
        var columns = sourceColumns.Select((column, ordinal) =>
        {
            if (writable is null)
                return new ImportExportColumnMapping(ordinal, column.Name, column.TypeName, column.Name,
                    NewTableType(column.TypeName), column.Nullable ?? true);
            var match = writable.FirstOrDefault(target => string.Equals(target.Name, column.Name, StringComparison.OrdinalIgnoreCase));
            return match is null
                ? new ImportExportColumnMapping(ordinal, column.Name, column.TypeName, null, string.Empty, true)
                : new ImportExportColumnMapping(ordinal, column.Name, column.TypeName, match.Name, match.TypeName,
                    match.Nullable ?? true);
        }).ToArray();
        return new ImportExportColumnMappings(source, destination, writable, columns);
    }

    /// <summary>Default mappings for a flat-file destination: every source column maps to its own name and can be
    /// renamed or ignored.</summary>
    public static ImportExportColumnMappings CreateForFlatFile(string source, IReadOnlyList<ImportExportColumn> sourceColumns,
        string destinationPath)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(sourceColumns);
        ArgumentNullException.ThrowIfNull(destinationPath);
        var columns = sourceColumns.Select((column, ordinal) =>
            new ImportExportColumnMapping(ordinal, column.Name, column.TypeName, column.Name,
                NewTableType(column.TypeName), column.Nullable ?? true)).ToArray();
        return new ImportExportColumnMappings(source, new ImportExportTable("dbo", "FlatFile"), null, columns)
        {
            IsFlatFileDestination = true,
            _flatFileDestinationPath = destinationPath
        };
    }

    public ImportExportColumnMappings WithAction(ImportExportTableAction action) =>
        AvailableActions.Contains(action) ? this with { Action = action } : this;

    /// <summary>Maps a row to a destination column, or ignores it with <c>null</c>. For an existing table the row
    /// takes that column's type and nullability; for a new table the typed name is kept with the row's type.</summary>
    public ImportExportColumnMappings WithDestination(int row, string? destination)
    {
        var column = Columns[row];
        if (destination is null)
            return Replace(row, column with { Destination = null, Type = IsNewTable || IsFlatFileDestination ? column.Type : string.Empty });
        if (DestinationColumns is { } existing)
        {
            var match = existing.FirstOrDefault(target => string.Equals(target.Name, destination, StringComparison.OrdinalIgnoreCase));
            return match is null
                ? Replace(row, column with { Destination = destination, Type = string.Empty, Nullable = true })
                : Replace(row, column with { Destination = match.Name, Type = match.TypeName, Nullable = match.Nullable ?? true });
        }

        return Replace(row, column with
        {
            Destination = destination,
            Type = string.IsNullOrEmpty(column.Type) ? NewTableType(column.SourceType) : column.Type
        });
    }

    /// <summary>Sets a new table column's type. A bare base type takes its default size (for example
    /// <c>varchar</c> becomes <c>varchar(50)</c>).</summary>
    public ImportExportColumnMappings WithType(int row, string type)
    {
        if (!IsNewTable)
            return this;
        var text = (type ?? string.Empty).Trim();
        if (TableDesignerDataTypeCatalog.TryParse(text, out var spec))
            text = spec.FormattedText;
        return Replace(row, Columns[row] with { Type = text });
    }

    /// <summary>Sets Size, Precision or Scale of a new table column; false when the value does not apply or is
    /// not a number (<c>max</c> is accepted for Size).</summary>
    public bool TryWithArgument(int row, TableDesignerTypeArgument argument, string? value, out ImportExportColumnMappings result)
    {
        result = this;
        if (!IsNewTable || !TableDesignerDataTypeCatalog.TryParse(Columns[row].Type, out var spec) ||
            TableDesignerDataTypeCatalog.WithArgument(spec, argument, value) is not { } type ||
            !TableDesignerDataTypeCatalog.TryParse(type, out var parsed))
            return false;
        result = Replace(row, Columns[row] with { Type = parsed.FormattedText });
        return true;
    }

    public ImportExportColumnMappings WithNullable(int row, bool nullable) =>
        IsNewTable ? Replace(row, Columns[row] with { Nullable = nullable }) : this;

    /// <summary>Keeps an edited statement; the generated text, empty text or <c>null</c> return to the generated
    /// statement (Auto Generate).</summary>
    public ImportExportColumnMappings WithCreateTableSql(string? sql) =>
        this with
        {
            EditedCreateTableSql = string.IsNullOrWhiteSpace(sql) || sql == GeneratedCreateTableSql ? null : sql
        };

    /// <summary>The statement that creates the destination: the edited one, else the generated one; <c>null</c>
    /// for an existing table.</summary>
    public string? CreateTableSql => IsNewTable ? EditedCreateTableSql ?? GeneratedCreateTableSql : null;

    /// <summary>The generated <c>CREATE TABLE</c> for a new destination (P2-010 §9 New table): the copied columns
    /// with their names, types and nullability, in source order.</summary>
    public string GeneratedCreateTableSql
    {
        get
        {
            var builder = new StringBuilder();
            builder.Append("CREATE TABLE ").Append(Destination.DisplayName).Append(" (");
            var copied = Copied;
            for (var index = 0; index < copied.Count; index++)
            {
                var column = copied[index];
                builder.Append(index == 0 ? "\n" : ",\n").Append("    ")
                    .Append(ImportExportSource.Quote(column.Destination!)).Append(' ').Append(column.Type)
                    .Append(column.Nullable ? " NULL" : " NOT NULL");
            }
            return builder.Append("\n)").ToString();
        }
    }

    /// <summary>The first reason the mappings cannot be accepted, or <c>null</c>.</summary>
    public ImportExportMappingProblem? Validate()
    {
        var copied = Copied;
        if (copied.Count == 0)
            return new(ImportExportMappingProblemKind.NothingMapped);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var column in copied)
        {
            var name = column.Destination!;
            if (string.IsNullOrWhiteSpace(name) || name.Length > MaxNameLength || name.Contains('\0', StringComparison.Ordinal))
                return new(ImportExportMappingProblemKind.InvalidColumnName, name);
            if (!seen.Add(name))
                return new(ImportExportMappingProblemKind.DuplicateDestination, name);
            if (DestinationColumns is { } existing)
            {
                if (!existing.Any(target => string.Equals(target.Name, name, StringComparison.OrdinalIgnoreCase)))
                    return new(ImportExportMappingProblemKind.UnknownColumn, name);
            }
            else if (!IsFlatFileDestination &&
                     !TableDesignerDataTypeCatalog.TryParse(column.Type, out _) &&
                     !string.Equals(column.Type, column.SourceType, StringComparison.OrdinalIgnoreCase))
                return new(ImportExportMappingProblemKind.InvalidType, name);
        }
        return null;
    }

    /// <summary>The values of one source row that are copied, in the order of <see cref="Copied"/>.</summary>
    public object?[] Project(IReadOnlyList<object?> sourceRow)
    {
        ArgumentNullException.ThrowIfNull(sourceRow);
        var copied = Copied;
        var values = new object?[copied.Count];
        for (var index = 0; index < values.Length; index++)
            values[index] = sourceRow[copied[index].SourceOrdinal];
        return values;
    }

    /// <summary>Splits a type into the Type, Size, Precision and Scale cells.</summary>
    public static ImportExportTypeParts TypeParts(string? type)
    {
        if (!TableDesignerDataTypeCatalog.TryParse(type, out var spec))
            return new(type ?? string.Empty, string.Empty, string.Empty, string.Empty);
        string Text(int? value) => value?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
        var size = spec.IsMax ? "max" : TableDesignerDataTypeCatalog.SupportsArgument(spec, TableDesignerTypeArgument.Length)
            ? Text(spec.Length)
            : string.Empty;
        var precision = TableDesignerDataTypeCatalog.SupportsArgument(spec, TableDesignerTypeArgument.Precision)
            ? Text(spec.Precision)
            : string.Empty;
        var scale = TableDesignerDataTypeCatalog.SupportsArgument(spec, TableDesignerTypeArgument.Scale)
            ? Text(spec.Scale)
            : string.Empty;
        return new(spec.BaseType, size, precision, scale);
    }

    /// <summary>A rowversion value cannot be inserted, so a new table stores it as <c>binary(8)</c> (†).</summary>
    private static string NewTableType(string sourceType) =>
        TableDesignerDataTypeCatalog.TryParse(sourceType, out var spec)
            ? spec.BaseType is "timestamp" or "rowversion" ? "binary(8)" : spec.FormattedText
            : sourceType;

    private static bool IsWritable(ImportExportColumn column) =>
        !column.IsComputed && !(TableDesignerDataTypeCatalog.TryParse(column.TypeName, out var spec) &&
                                spec.BaseType is "timestamp" or "rowversion");

    private ImportExportColumnMappings Replace(int row, ImportExportColumnMapping column)
    {
        var columns = Columns.ToArray();
        columns[row] = column;
        return this with { Columns = columns };
    }
}
