namespace Tsdm.Core;

/// <summary>Dedicated database session for loading and updating rows in Edit Top Rows (OE-007 §7, §9).</summary>
public interface IEditRowsSession : IAsyncDisposable
{
    int? CommandTimeoutSeconds { get; set; }

    /// <summary>Loads column metadata (nullability, identity, computed, types) and key columns for the target object.</summary>
    Task<EditRowsTableMetadata> LoadMetadataAsync(CancellationToken cancellationToken = default);

    /// <summary>Streams the initial rows up to <paramref name="rowLimit"/> (0 = all rows) via <paramref name="onRow"/>.</summary>
    Task LoadRowsAsync(
        EditRowsTableMetadata metadata,
        int rowLimit,
        Action<EditRowSnapshot> onRow,
        CancellationToken cancellationToken = default);

    /// <summary>Commits pending cell updates for one existing row using optimistic concurrency (OE-007 §7.4, §7.9, §9).</summary>
    Task<EditRowCommitResult> UpdateRowAsync(
        EditRowsTableMetadata metadata,
        EditRowSnapshot originalRow,
        IReadOnlyList<EditRowCellUpdate> changes,
        bool overwriteConcurrencyConflict = false,
        CancellationToken cancellationToken = default);

    Task<EditRowCommitResult> InsertRowAsync(
        EditRowsTableMetadata metadata,
        IReadOnlyList<EditRowCellUpdate> values,
        CancellationToken cancellationToken = default);

    /// <summary>Deletes all supplied snapshots in one transaction. The failure and overwrite indices refer to the input list.</summary>
    Task<EditRowsDeleteResult> DeleteRowsAsync(
        EditRowsTableMetadata metadata,
        IReadOnlyList<EditRowSnapshot> rows,
        CancellationToken cancellationToken = default,
        IReadOnlySet<int>? overwriteRowIndices = null);
}

public sealed record EditRowsDeleteResult(EditRowCommitResult Result, int? FailedRowIndex = null);
