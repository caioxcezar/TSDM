namespace Tsdm.Core;

public interface IFlatFileCatalog
{
    Task<IReadOnlyList<string>> ReadSchemasAsync(CancellationToken cancellationToken);
    Task<bool> IsTableNameAvailableAsync(string schema, string table, CancellationToken cancellationToken);
    Task ImportAsync(FlatFileImportRequest request, Action<long> reportRows, CancellationToken cancellationToken);
}

public sealed record FlatFileImportColumn(string Name, string SqlType, bool AllowNulls, bool PrimaryKey);

public sealed record FlatFileImportRequest(string Path, string Schema, string Table, FlatFileSample Sample,
    IReadOnlyList<FlatFileImportColumn> Columns);

public sealed class FlatFileRowException(long rowNumber, IReadOnlyList<string> values, Exception? inner = null)
    : Exception(null, inner)
{
    public long RowNumber { get; } = rowNumber;
    public IReadOnlyList<string> Values { get; } = values;
}

public static class FlatFileImport
{
    public static bool CanOpen(ObjectExplorerNode? node) =>
        node is { FolderKind: ObjectExplorerFolderKind.Database } &&
        node.ServerRoot.Connection is not null &&
        node.Kind is not (ObjectExplorerNodeKind.ReadOnlyDatabase or ObjectExplorerNodeKind.RestoringDatabase
            or ObjectExplorerNodeKind.DatabaseWarning) &&
        !ObjectExplorerContextMenuBuilder.IsOfflineDatabase(node) &&
        !ObjectExplorerContextMenuBuilder.IsDatabaseSnapshot(node) &&
        !ObjectExplorerContextMenuBuilder.IsSystemDatabase(node) &&
        ObjectExplorerDatabaseAvailability.ResolveDatabaseName(node) is not null;

    public static string DefaultTableName(string path) => Path.GetFileNameWithoutExtension(path);

    public static bool IsValidTableName(string? name) =>
        IsIdentifier(name) && name![0] != '#';

    private static bool IsIdentifier(string? name) =>
        !string.IsNullOrWhiteSpace(name) && name.Length <= 128 && !name.Contains('\0', StringComparison.Ordinal);

    public static bool AreValidColumns(IReadOnlyList<FlatFileImportColumn> columns) => columns.Count > 0 &&
        columns.Select(column => column.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() == columns.Count &&
        columns.All(column => IsIdentifier(column.Name) &&
            TableDesignerDataTypeCatalog.TryParse(column.SqlType, out var type) &&
            (!column.PrimaryKey || (!column.AllowNulls && TableDesignerDataTypeCatalog.IsIndexable(type))));
}
