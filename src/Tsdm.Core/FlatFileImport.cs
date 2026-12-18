namespace Tsdm.Core;

public interface IFlatFileCatalog
{
    Task<IReadOnlyList<string>> ReadSchemasAsync(CancellationToken cancellationToken);
    Task<bool> IsTableNameAvailableAsync(string schema, string table, CancellationToken cancellationToken);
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
        !string.IsNullOrWhiteSpace(name) && name.Length <= 128 && !name.Contains('\0', StringComparison.Ordinal);
}
