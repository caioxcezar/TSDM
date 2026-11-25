using System.Collections.ObjectModel;

namespace Tsdm.Core;

/// <summary>Loads IntelliSense catalog metadata on a separate background connection (QE-004 §7, §9).</summary>
public interface IIntelliSenseMetadataSource
{
    int? EngineMajorVersion { get; }

    Task<IReadOnlyList<string>> LoadDatabasesAsync(CancellationToken cancellationToken = default);

    Task<IntelliSenseSystemMetadata> LoadSystemMetadataAsync(CancellationToken cancellationToken = default);

    Task<IntelliSenseDatabaseMetadata> LoadDatabaseMetadataAsync(
        string database,
        IntelliSenseSystemMetadata systemMetadata,
        CancellationToken cancellationToken = default);
}

/// <summary>Shares system-object metadata across databases and editors for each engine major version
/// (QE-004 §9: "System objects are loaded once per engine version and shared").</summary>
public sealed class IntelliSenseSystemMetadataStore
{
    public static IntelliSenseSystemMetadataStore Shared { get; } = new();

    private readonly Lock _gate = new();
    private readonly Dictionary<int, Task<IntelliSenseSystemMetadata>> _byVersion = [];

    public Task<IntelliSenseSystemMetadata> GetOrLoadAsync(
        int? engineMajorVersion,
        Func<CancellationToken, Task<IntelliSenseSystemMetadata>> loader,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(loader);

        if (engineMajorVersion is not > 0)
            return loader(cancellationToken);

        var version = engineMajorVersion.Value;
        Task<IntelliSenseSystemMetadata> loadTask;
        lock (_gate)
        {
            if (!_byVersion.TryGetValue(version, out loadTask!))
            {
                loadTask = LoadAndCacheAsync(version, loader);
                _byVersion[version] = loadTask;
            }
        }

        return loadTask.WaitAsync(cancellationToken);
    }

    public bool TryGetCached(int engineMajorVersion, out IntelliSenseSystemMetadata? metadata)
    {
        lock (_gate)
        {
            if (_byVersion.TryGetValue(engineMajorVersion, out var task) && task.IsCompletedSuccessfully)
            {
                metadata = task.Result;
                return true;
            }
        }
        metadata = null;
        return false;
    }

    public void Clear()
    {
        lock (_gate)
            _byVersion.Clear();
    }

    private async Task<IntelliSenseSystemMetadata> LoadAndCacheAsync(
        int version,
        Func<CancellationToken, Task<IntelliSenseSystemMetadata>> loader)
    {
        try
        {
            return await loader(CancellationToken.None).ConfigureAwait(false);
        }
        catch
        {
            lock (_gate)
                _byVersion.Remove(version);
            throw;
        }
    }
}

/// <summary>Per-editor asynchronous IntelliSense metadata cache (QE-004 §7).
/// Reads are always immediate and lock-free; loads run on background tasks and never block typing or execution.</summary>
public sealed class IntelliSenseMetadataCache : IAsyncDisposable
{
    private readonly IIntelliSenseMetadataSource _source;
    private readonly IntelliSenseSystemMetadataStore _systemStore;
    private readonly Lock _gate = new();
    private readonly Queue<LoadRequest> _pending = [];
    private IntelliSenseCatalogSnapshot _snapshot = IntelliSenseCatalogSnapshot.Empty;
    private CancellationTokenSource _lifecycle = new();
    private Task _worker = Task.CompletedTask;
    private long _generation;
    private long _version;
    private bool _databasesLoaded;
    private bool _disposed;

    public IntelliSenseMetadataCache(
        IIntelliSenseMetadataSource source,
        IntelliSenseSystemMetadataStore? systemStore = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        _source = source;
        _systemStore = systemStore ?? IntelliSenseSystemMetadataStore.Shared;
    }

    /// <summary>Current immutable cache snapshot. Always returns immediately without waiting on I/O.</summary>
    public IntelliSenseCatalogSnapshot Snapshot => Volatile.Read(ref _snapshot);

    /// <summary>Raised whenever the snapshot changes (for example when loading starts, finishes, or refreshes).</summary>
    public event EventHandler<IntelliSenseCatalogSnapshot>? SnapshotChanged;

    /// <summary>Requests metadata for <paramref name="database"/> on demand without blocking the caller
    /// (QE-004 §7 Metadata cache 1, 3, 4).</summary>
    public void RequestDatabase(string? database)
    {
        if (string.IsNullOrWhiteSpace(database))
            return;

        IntelliSenseCatalogSnapshot? published = null;
        lock (_gate)
        {
            if (_disposed)
                return;

            var current = _snapshot;
            var alreadyLoaded = current.LoadedDatabases.ContainsKey(database);
            var needsLoad = !alreadyLoaded || !_databasesLoaded;

            if (!needsLoad)
            {
                if (!string.Equals(current.CurrentDatabase, database, StringComparison.Ordinal))
                {
                    published = new IntelliSenseCatalogSnapshot(
                        current.Databases,
                        database,
                        current.LoadedDatabases,
                        current.IsLoading,
                        current.LastError,
                        ++_version);
                    Volatile.Write(ref _snapshot, published);
                }
            }
            else
            {
                published = new IntelliSenseCatalogSnapshot(
                    current.Databases,
                    database,
                    current.LoadedDatabases,
                    isLoading: true,
                    lastError: null,
                    ++_version);
                Volatile.Write(ref _snapshot, published);

                EnqueueLocked(new LoadRequest(database, _generation, ForceReloadDatabases: !_databasesLoaded));
            }
        }

        if (published != null)
            SnapshotChanged?.Invoke(this, published);
    }

    /// <summary>Clears cached database metadata and triggers an asynchronous rebuild (Ctrl+Shift+R; QE-004 §7.2).</summary>
    public void Refresh(string? database = null)
    {
        IntelliSenseCatalogSnapshot? published;
        CancellationTokenSource? previous;
        lock (_gate)
        {
            if (_disposed)
                return;

            var targetDatabase = string.IsNullOrWhiteSpace(database) ? _snapshot.CurrentDatabase : database;
            _generation++;
            _databasesLoaded = false;
            _pending.Clear();
            previous = _lifecycle;
            _lifecycle = new CancellationTokenSource();

            var emptyLoaded = new ReadOnlyDictionary<string, IntelliSenseDatabaseMetadata>(
                new Dictionary<string, IntelliSenseDatabaseMetadata>(StringComparer.OrdinalIgnoreCase));

            published = new IntelliSenseCatalogSnapshot(
                [],
                targetDatabase,
                emptyLoaded,
                isLoading: !string.IsNullOrWhiteSpace(targetDatabase),
                lastError: null,
                ++_version);
            Volatile.Write(ref _snapshot, published);

            if (!string.IsNullOrWhiteSpace(targetDatabase))
                EnqueueLocked(new LoadRequest(targetDatabase, _generation, ForceReloadDatabases: true));
        }

        CancelQuietly(previous);
        SnapshotChanged?.Invoke(this, published);
    }

    /// <summary>Returns cached metadata for the requested (or current) database merged with in-script objects
    /// declared before <paramref name="caretOffset"/>. Never blocks on background loading.</summary>
    public IntelliSenseDatabaseMetadata GetEffectiveDatabase(
        string? scriptText,
        int caretOffset,
        string? databaseName = null,
        string batchSeparator = BatchSplitter.DefaultSeparator) =>
        Snapshot.GetEffectiveDatabase(scriptText, caretOffset, databaseName, batchSeparator, _source.EngineMajorVersion);

    /// <summary>Awaits completion of any currently queued background metadata loads.</summary>
    public Task WaitForIdleAsync(CancellationToken cancellationToken = default)
    {
        Task currentWorker;
        lock (_gate)
            currentWorker = _worker;
        return currentWorker.WaitAsync(cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        CancellationTokenSource toCancel;
        Task activeWorker;
        lock (_gate)
        {
            if (_disposed)
                return;
            _disposed = true;
            _generation++;
            _pending.Clear();
            toCancel = _lifecycle;
            activeWorker = _worker;
        }

        CancelQuietly(toCancel);
        try
        {
            await activeWorker.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Expected during disposal.
        }
        finally
        {
            toCancel.Dispose();
        }
    }

    private void EnqueueLocked(LoadRequest request)
    {
        _pending.Enqueue(request);
        if (_worker.IsCompleted)
            _worker = Task.Run(ProcessQueueAsync);
    }

    private async Task ProcessQueueAsync()
    {
        while (true)
        {
            LoadRequest request;
            CancellationToken token;
            lock (_gate)
            {
                if (_disposed || _pending.Count == 0)
                    return;
                request = _pending.Dequeue();
                if (request.Generation != _generation)
                    continue;
                token = _lifecycle.Token;
            }

            await ExecuteRequestAsync(request, token).ConfigureAwait(false);
        }
    }

    private async Task ExecuteRequestAsync(LoadRequest request, CancellationToken token)
    {
        try
        {
            if (request.ForceReloadDatabases)
            {
                var databases = await _source.LoadDatabasesAsync(token).ConfigureAwait(false);
                PublishDatabases(request.Generation, databases);
            }

            var systemMetadata = await _systemStore.GetOrLoadAsync(
                _source.EngineMajorVersion,
                _source.LoadSystemMetadataAsync,
                token).ConfigureAwait(false);

            var metadata = await _source.LoadDatabaseMetadataAsync(
                request.Database,
                systemMetadata,
                token).ConfigureAwait(false);

            PublishDatabaseMetadata(request.Generation, metadata);
        }
        catch (OperationCanceledException)
        {
            FinishLoadingState(request.Generation, error: null);
        }
        catch (Exception ex)
        {
            FinishLoadingState(request.Generation, ex.Message);
        }
    }

    private void PublishDatabases(long generation, IReadOnlyList<string> databases)
    {
        IntelliSenseCatalogSnapshot? published = null;
        lock (_gate)
        {
            if (_disposed || generation != _generation)
                return;
            _databasesLoaded = true;
            var current = _snapshot;
            published = new IntelliSenseCatalogSnapshot(
                databases,
                current.CurrentDatabase,
                current.LoadedDatabases,
                current.IsLoading,
                current.LastError,
                ++_version);
            Volatile.Write(ref _snapshot, published);
        }

        SnapshotChanged?.Invoke(this, published);
    }

    private void PublishDatabaseMetadata(long generation, IntelliSenseDatabaseMetadata metadata)
    {
        IntelliSenseCatalogSnapshot? published = null;
        lock (_gate)
        {
            if (_disposed || generation != _generation)
                return;

            var current = _snapshot;
            var updated = new Dictionary<string, IntelliSenseDatabaseMetadata>(
                current.LoadedDatabases,
                StringComparer.OrdinalIgnoreCase)
            {
                [metadata.DatabaseName] = metadata
            };

            var stillLoading = HasPendingForGenerationLocked(generation);
            published = new IntelliSenseCatalogSnapshot(
                current.Databases,
                current.CurrentDatabase,
                new ReadOnlyDictionary<string, IntelliSenseDatabaseMetadata>(updated),
                isLoading: stillLoading,
                lastError: null,
                ++_version);
            Volatile.Write(ref _snapshot, published);
        }

        SnapshotChanged?.Invoke(this, published);
    }

    private void FinishLoadingState(long generation, string? error)
    {
        IntelliSenseCatalogSnapshot? published = null;
        lock (_gate)
        {
            if (_disposed || generation != _generation)
                return;

            var current = _snapshot;
            var stillLoading = HasPendingForGenerationLocked(generation);
            if (current.IsLoading == stillLoading && string.Equals(current.LastError, error, StringComparison.Ordinal))
                return;

            published = new IntelliSenseCatalogSnapshot(
                current.Databases,
                current.CurrentDatabase,
                current.LoadedDatabases,
                isLoading: stillLoading,
                lastError: error,
                ++_version);
            Volatile.Write(ref _snapshot, published);
        }

        SnapshotChanged?.Invoke(this, published);
    }

    private bool HasPendingForGenerationLocked(long generation)
    {
        foreach (var item in _pending)
        {
            if (item.Generation == generation)
                return true;
        }
        return false;
    }

    private static void CancelQuietly(CancellationTokenSource? cts)
    {
        if (cts == null)
            return;
        try
        {
            cts.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Already disposed.
        }
    }

    private readonly record struct LoadRequest(string Database, long Generation, bool ForceReloadDatabases);
}
