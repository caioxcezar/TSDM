using System.Security.Cryptography;

namespace Tsdm.Core;

/// <summary>Point-in-time metadata and optional content digest of a file on disk.</summary>
public sealed record FileSnapshot(bool Exists, DateTime LastWriteTimeUtc, long Length, byte[]? ContentHash)
{
    /// <summary>Files up to this size are hashed so external edits within the same timestamp tick
    /// are still reliably detected.</summary>
    public const long MaxHashBytes = 2L * 1024 * 1024;

    public static FileSnapshot Capture(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var info = new FileInfo(path);
        if (!info.Exists)
            return new FileSnapshot(false, default, 0, null);

        byte[]? hash = null;
        if (info.Length <= MaxHashBytes)
        {
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete);
                hash = SHA256.HashData(stream);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                hash = null;
            }
        }

        return new FileSnapshot(true, info.LastWriteTimeUtc, info.Length, hash);
    }

    public bool DiffersFrom(FileSnapshot baseline)
    {
        ArgumentNullException.ThrowIfNull(baseline);
        if (!Exists)
            return false;
        if (Exists != baseline.Exists || Length != baseline.Length)
            return true;
        if (ContentHash != null && baseline.ContentHash != null)
            return !ContentHash.AsSpan().SequenceEqual(baseline.ContentHash);
        return LastWriteTimeUtc != baseline.LastWriteTimeUtc;
    }
}

/// <summary>Detects external modifications to an open document using <see cref="FileSystemWatcher"/>
/// (inotify on Linux) with a fallback to snapshot comparison on activation (QE-001 §7 Opening files 6, §10).</summary>
public sealed class DocumentFileWatcher : IDisposable
{
    private FileSystemWatcher? _watcher;
    private string? _path;
    private string? _fileName;
    private FileSnapshot? _baseline;
    private int _pendingWatcherChange;
    private int _suppressDepth;
    private bool _disposed;

    public string? WatchedPath => _path;

    /// <summary>True when an OS file-system watcher is actively listening for this file.</summary>
    public bool IsWatchingWithOsEvents => _watcher is { EnableRaisingEvents: true };

    public void Watch(string? path)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        StopWatcher();
        Interlocked.Exchange(ref _pendingWatcherChange, 0);

        if (string.IsNullOrWhiteSpace(path))
        {
            _path = null;
            _fileName = null;
            _baseline = null;
            return;
        }

        _path = path;
        _fileName = Path.GetFileName(path);
        _baseline = FileSnapshot.Capture(path);
        TryStartWatcher(path);
    }

    /// <summary>Suppresses file-change notifications while TSDM itself writes the file.</summary>
    public void BeginSelfWrite() => Interlocked.Increment(ref _suppressDepth);

    /// <summary>Ends self-write suppression and refreshes the baseline snapshot for <paramref name="savedPath"/>.</summary>
    public void EndSelfWrite(string? savedPath)
    {
        if (_disposed)
            return;
        if (Interlocked.Decrement(ref _suppressDepth) < 0)
            Interlocked.Exchange(ref _suppressDepth, 0);

        if (string.IsNullOrWhiteSpace(savedPath))
            return;

        if (!string.Equals(_path, savedPath, StringComparison.Ordinal))
        {
            Watch(savedPath);
            return;
        }

        _baseline = FileSnapshot.Capture(savedPath);
        Interlocked.Exchange(ref _pendingWatcherChange, 0);
    }

    /// <summary>Checks whether the watched file has been modified on disk since the last load, save,
    /// or acknowledged prompt.</summary>
    public bool HasExternalChange()
    {
        if (_disposed || string.IsNullOrWhiteSpace(_path) || _baseline == null)
            return false;

        var current = FileSnapshot.Capture(_path);
        if (!current.Exists)
            return false;

        if (current.DiffersFrom(_baseline))
            return true;

        return Volatile.Read(ref _pendingWatcherChange) != 0
            && (current.ContentHash == null || _baseline.ContentHash == null);
    }

    /// <summary>Records the current on-disk state as seen so the user is not prompted again
    /// until another external edit occurs.</summary>
    public void AcknowledgeCurrentDiskState()
    {
        if (_disposed || string.IsNullOrWhiteSpace(_path))
            return;
        _baseline = FileSnapshot.Capture(_path);
        Interlocked.Exchange(ref _pendingWatcherChange, 0);
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        StopWatcher();
    }

    private void TryStartWatcher(string path)
    {
        var directory = Path.GetDirectoryName(path);
        if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory))
            return;

        try
        {
            var watcher = new FileSystemWatcher(directory)
            {
                IncludeSubdirectories = false,
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName | NotifyFilters.CreationTime
            };
            watcher.Changed += OnWatcherEvent;
            watcher.Created += OnWatcherEvent;
            watcher.Renamed += OnRenamedEvent;
            watcher.EnableRaisingEvents = true;
            _watcher = watcher;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or PlatformNotSupportedException)
        {
            // Fallback to snapshot checks on activation (QE-001 §10).
            StopWatcher();
        }
    }

    private void OnWatcherEvent(object sender, FileSystemEventArgs e)
    {
        if (Volatile.Read(ref _suppressDepth) > 0)
            return;
        if (MatchesTarget(e.Name))
            Interlocked.Exchange(ref _pendingWatcherChange, 1);
    }

    private void OnRenamedEvent(object sender, RenamedEventArgs e)
    {
        if (Volatile.Read(ref _suppressDepth) > 0)
            return;
        if (MatchesTarget(e.Name))
            Interlocked.Exchange(ref _pendingWatcherChange, 1);
    }

    private bool MatchesTarget(string? eventName) =>
        !string.IsNullOrEmpty(eventName)
        && !string.IsNullOrEmpty(_fileName)
        && string.Equals(Path.GetFileName(eventName), _fileName, StringComparison.Ordinal);

    private void StopWatcher()
    {
        if (_watcher == null)
            return;
        _watcher.EnableRaisingEvents = false;
        _watcher.Changed -= OnWatcherEvent;
        _watcher.Created -= OnWatcherEvent;
        _watcher.Renamed -= OnRenamedEvent;
        _watcher.Dispose();
        _watcher = null;
    }
}
