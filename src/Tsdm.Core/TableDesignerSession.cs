namespace Tsdm.Core;

/// <summary>Dedicated database session the Table Designer uses to apply a save (DLG-008 §7 Save and change
/// script 10).</summary>
public interface ITableDesignerSession : IAsyncDisposable
{
    Task<TableDesignerTable?> LoadTableAsync(
        string schemaName,
        string tableName,
        CancellationToken cancellationToken = default);

    /// <summary>Reads what a rebuild must recreate around the table's columns, or null when the table no longer
    /// exists (DLG-008 §7 Save 3).</summary>
    Task<TableDesignerRecreationSource?> LoadRecreationSourceAsync(
        string schemaName,
        string tableName,
        CancellationToken cancellationToken = default);

    /// <summary>Reads the tables and columns visible in the designer's database.</summary>
    Task<IReadOnlyList<TableDesignerRelationshipTable>> LoadRelationshipTablesAsync(
        CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<TableDesignerRelationshipTable>>([]);

    /// <summary>Runs <paramref name="batches"/> in order inside one transaction and commits; on any error the
    /// transaction is rolled back and the error is rethrown. <paramref name="commandTimeoutSeconds"/> overrides the
    /// connection's command time-out when set (Designers ▸ Table Options).</summary>
    Task ExecuteInTransactionAsync(
        IReadOnlyList<string> batches,
        int? commandTimeoutSeconds,
        CancellationToken cancellationToken = default);

    /// <summary>Applies an in-place save and returns the resulting default constraint names by column.
    /// Reads the names before committing so that a metadata read failure also rolls back the changes.</summary>
    Task<IReadOnlyDictionary<string, string>> SaveChangesAsync(
        string schemaName,
        string tableName,
        IReadOnlyList<string> batches,
        int? commandTimeoutSeconds,
        CancellationToken cancellationToken = default);
}

/// <summary>Reports a failure after rolling back the designer transaction.</summary>
public sealed class TableDesignerBatchException(int batchIndex, Exception innerException)
    : Exception(innerException.Message, innerException)
{
    /// <summary>The failed statement index, or the batch count if every statement ran before the error.</summary>
    public int BatchIndex { get; } = batchIndex;
}

/// <summary>Resolves the Table Designer save time-out from the Designers ▸ Table Options settings (DLG-008 §7 10).</summary>
public static class TableDesignerSaveOptions
{
    /// <summary>The transaction time-out when "Override connection string time-out value for table designer
    /// updates" is on; null keeps the connection's own time-out.</summary>
    public static int? CommandTimeoutSeconds(SettingsStore? settings)
    {
        var overrideTimeout = settings?.Get(SettingsStore.DesignerOverrideConnectionTimeout)
            ?? SettingsStore.DesignerOverrideConnectionTimeout.DefaultValue;
        if (!overrideTimeout)
            return null;
        var seconds = settings?.Get(SettingsStore.DesignerTransactionTimeoutSeconds)
            ?? SettingsStore.DesignerTransactionTimeoutSeconds.DefaultValue;
        return Math.Max(0, seconds);
    }
}
