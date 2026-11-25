namespace Tsdm.Core;

/// <summary>Sorting, normalization, type-ahead matching and 30-second TTL caching for the
/// Available Databases selector (QE-005 §7, SH-004 §6).</summary>
public static class AvailableDatabaseList
{
    /// <summary>QE-005 §7 Available Databases 1 †: cache fetched database lists for 30 seconds.</summary>
    public static readonly TimeSpan DefaultCacheDuration = TimeSpan.FromSeconds(30);

    /// <summary>Deduplicates database names, includes <paramref name="currentDatabase"/> when
    /// non-empty, and sorts alphabetically case-insensitively (SH-004 §6).</summary>
    public static IReadOnlyList<string> Normalize(IEnumerable<string> databases, string? currentDatabase = null)
    {
        ArgumentNullException.ThrowIfNull(databases);
        var unique = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        List<string> result = [];
        foreach (var name in databases)
        {
            if (!string.IsNullOrWhiteSpace(name) && unique.Add(name))
                result.Add(name);
        }
        if (!string.IsNullOrWhiteSpace(currentDatabase) && unique.Add(currentDatabase))
            result.Add(currentDatabase);

        result.Sort(CompareNames);
        return result;
    }

    /// <summary>Finds the first database starting with <paramref name="prefix"/> (case-insensitive)
    /// for selector type-ahead (QE-005 §7 Available Databases 6).</summary>
    public static int FindTypeAheadMatch(IReadOnlyList<string> databases, string prefix)
    {
        ArgumentNullException.ThrowIfNull(databases);
        if (string.IsNullOrEmpty(prefix))
            return -1;

        for (var i = 0; i < databases.Count; i++)
        {
            if (databases[i].StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return i;
        }
        return -1;
    }

    private static int CompareNames(string left, string right)
    {
        var insensitive = StringComparer.OrdinalIgnoreCase.Compare(left, right);
        return insensitive != 0 ? insensitive : StringComparer.Ordinal.Compare(left, right);
    }
}

/// <summary>Per-editor cache of available databases with a configurable TTL (QE-005 §7.1 †).</summary>
public sealed class AvailableDatabaseCache(TimeProvider? timeProvider = null, TimeSpan? cacheDuration = null)
{
    private readonly TimeProvider _time = timeProvider ?? TimeProvider.System;
    private readonly TimeSpan _duration = cacheDuration ?? AvailableDatabaseList.DefaultCacheDuration;
    private IReadOnlyList<string> _items = [];
    private DateTimeOffset? _fetchedAt;

    public IReadOnlyList<string> Items => _items;

    public bool IsFresh => _fetchedAt is { } fetched && _time.GetUtcNow() - fetched < _duration;

    /// <summary>Seeds the list with the session's initial database without marking the server
    /// list as fetched, so the first drop-down open queries the server.</summary>
    public void Reset(string? currentDatabase)
    {
        _fetchedAt = null;
        _items = string.IsNullOrWhiteSpace(currentDatabase) ? [] : [currentDatabase];
    }

    /// <summary>Stores a freshly fetched list from the server and restarts the cache TTL.</summary>
    public void Update(IEnumerable<string> databases, string? currentDatabase = null)
    {
        _items = AvailableDatabaseList.Normalize(databases, currentDatabase);
        _fetchedAt = _time.GetUtcNow();
    }

    /// <summary>Replaces the cached list directly (for example from tests or preloaded state).</summary>
    public void SetManual(IEnumerable<string> databases)
    {
        _items = [.. databases.Where(name => !string.IsNullOrWhiteSpace(name))];
        _fetchedAt = null;
    }

    /// <summary>Ensures <paramref name="database"/> appears in the list after a SQL <c>USE</c>
    /// or database switch without resetting cache freshness.</summary>
    public void EnsureContains(string? database)
    {
        if (string.IsNullOrWhiteSpace(database) ||
            _items.Any(item => string.Equals(item, database, StringComparison.OrdinalIgnoreCase)))
            return;

        _items = AvailableDatabaseList.Normalize(_items, database);
    }

    /// <summary>Clears all cached entries (for example on Disconnect).</summary>
    public void Clear()
    {
        _items = [];
        _fetchedAt = null;
    }
}
