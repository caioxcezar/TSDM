using System.Text.Json;

namespace Tsdm.Core;

/// <summary>Content for an unsaved, disconnected recovery tab.</summary>
public sealed record QueryRecoverySnapshot(string Name, string Text, TextFileFormat Format, DateTimeOffset CapturedAt);

/// <summary>Stores private snapshots. A lease prevents another window from opening a live session's snapshots.</summary>
public sealed class QueryRecoveryStore(string stateDirectory, Action<Exception> report) : IDisposable
{
    private const UnixFileMode PrivateDirectory = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    private const UnixFileMode PrivateFile = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private readonly string _root = Path.Combine(stateDirectory, "auto-recover");
    private readonly string _session = Guid.NewGuid().ToString("N");
    private FileStream? _lease;
    private string Current => Path.Combine(_root, _session);

    public bool Write(Guid id, QueryRecoverySnapshot snapshot) => Try(() =>
    {
        EnsureLease();
        var path = SnapshotPath(id);
        var temporary = path + ".tmp";
        try
        {
            using (var stream = new FileStream(temporary, Options(FileMode.Create)))
                JsonSerializer.Serialize(stream, snapshot);
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    });

    public void Forget(Guid id)
    {
        if (_lease != null)
            Try(() => File.Delete(SnapshotPath(id)));
    }

    public void ClearCurrent()
    {
        if (_lease != null)
            Try(() =>
            {
                foreach (var path in Directory.EnumerateFiles(Current, "*.json"))
                    Try(() => File.Delete(path));
            });
    }

    /// <summary>Opens each inactive snapshot once, retaining it until the caller safely opens a copy.</summary>
    public void Recover(DateTimeOffset now, TimeSpan lifetime, Func<QueryRecoverySnapshot, bool> open)
    {
        if (!Directory.Exists(_root))
            return;

        Try(() =>
        {
            foreach (var directory in Directory.EnumerateDirectories(_root))
            {
                var name = Path.GetFileName(directory);
                if (name == _session || !Guid.TryParseExact(name, "N", out _))
                    continue;
                Try(() => RecoverDirectory(directory, now - lifetime, open));
            }
        });
    }

    private void RecoverDirectory(string directory, DateTimeOffset cutoff, Func<QueryRecoverySnapshot, bool> open)
    {
        if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
            return;

        FileStream lease;
        try
        {
            lease = new FileStream(Path.Combine(directory, "owner"), Options(FileMode.Open));
        }
        catch (IOException)
        {
            // A live window holds the lease, or the directory disappeared.
            return;
        }

        using (lease)
        {
            foreach (var path in Directory.EnumerateFiles(directory, "*.json"))
            {
                Try(() =>
                {
                    if (File.GetLastWriteTimeUtc(path) < cutoff)
                    {
                        File.Delete(path);
                        return;
                    }

                    QueryRecoverySnapshot? snapshot;
                    using (var stream = File.OpenRead(path))
                        snapshot = JsonSerializer.Deserialize<QueryRecoverySnapshot>(stream);

                    if (snapshot is { Name: not null, Text: not null, Format: not null } &&
                        (snapshot.CapturedAt < cutoff || open(snapshot)))
                        File.Delete(path);
                });
            }

            foreach (var temporary in Directory.EnumerateFiles(directory, "*.tmp"))
                File.Delete(temporary);

            if (!OperatingSystem.IsWindows() && !Directory.EnumerateFiles(directory, "*.json").Any())
                Directory.Delete(directory, recursive: true);
        }

        if (OperatingSystem.IsWindows() && !Directory.EnumerateFiles(directory, "*.json").Any())
            Directory.Delete(directory, recursive: true);
    }

    private void EnsureLease()
    {
        if (_lease != null)
            return;
        foreach (var directory in new[] { _root, Current })
        {
            if (OperatingSystem.IsWindows())
                Directory.CreateDirectory(directory);
            else
                Directory.CreateDirectory(directory, PrivateDirectory);
        }
        _lease = new FileStream(Path.Combine(Current, "owner"), Options(FileMode.CreateNew));
    }

    private static FileStreamOptions Options(FileMode mode)
    {
        var options = new FileStreamOptions { Mode = mode, Access = FileAccess.ReadWrite, Share = FileShare.None };
        if (!OperatingSystem.IsWindows() && mode != FileMode.Open)
            options.UnixCreateMode = PrivateFile;
        return options;
    }

    private string SnapshotPath(Guid id) => Path.Combine(Current, $"{id:N}.json");

    private bool Try(Action action)
    {
        try
        {
            action();
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            report(error);
            return false;
        }
    }

    public void Dispose()
    {
        if (_lease == null)
            return;
        ClearCurrent();
        _lease.Dispose();
        _lease = null;
        Try(() => Directory.Delete(Current, recursive: true));
    }
}
