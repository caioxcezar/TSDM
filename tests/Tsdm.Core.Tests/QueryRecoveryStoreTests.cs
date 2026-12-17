using System.Text.Json;
using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class QueryRecoveryStoreTests
{
    [Fact]
    public void RecoverySkipsLiveSessionsAndExpiredSnapshots()
    {
        using var root = new RecoveryDirectory();
        var now = DateTimeOffset.UtcNow;
        var usable = new QueryRecoverySnapshot("Recent.sql", "SELECT N'é';", TextFileFormat.Default, now);
        root.Seed(usable);
        root.Seed(usable with { Name = "Old.sql", CapturedAt = now.AddDays(-8) });

        using var live = new QueryRecoveryStore(root.Path, error => throw error);
        Assert.True(live.Write(Guid.NewGuid(), usable with { Name = "Live.sql" }));
        using var recovery = new QueryRecoveryStore(root.Path, error => throw error);
        var opened = new List<QueryRecoverySnapshot>();
        recovery.Recover(now, TimeSpan.FromDays(7), snapshot =>
        {
            opened.Add(snapshot);
            return true;
        });
        Assert.Equal(usable, Assert.Single(opened));
        recovery.Recover(now, TimeSpan.FromDays(7), _ => throw new InvalidOperationException("Snapshot opened twice."));
    }

    [Fact]
    public void BackupReplacesTextAndDiscardRemovesTheSnapshot()
    {
        using var root = new RecoveryDirectory();
        var value = new QueryRecoverySnapshot("Query.sql", "SELECT 1;", TextFileFormat.Default, DateTimeOffset.UtcNow);
        using var store = new QueryRecoveryStore(root.Path, error => throw error);
        var id = Guid.NewGuid();
        Assert.True(store.Write(id, value));
        var replacement = value with { Text = "SELECT 2;" };
        Assert.True(store.Write(id, replacement));
        var path = Assert.Single(Directory.EnumerateFiles(root.Path, "*.json", SearchOption.AllDirectories));
        Assert.Equal(replacement, JsonSerializer.Deserialize<QueryRecoverySnapshot>(File.ReadAllText(path)));
        if (!OperatingSystem.IsWindows())
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));

        store.Forget(id);
        Assert.False(File.Exists(path));
    }

    private sealed class RecoveryDirectory : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("tsdm-recovery-tests-").FullName;

        public void Seed(QueryRecoverySnapshot snapshot)
        {
            var directory = Directory.CreateDirectory(System.IO.Path.Combine(Path, "auto-recover", Guid.NewGuid().ToString("N")));
            File.WriteAllText(System.IO.Path.Combine(directory.FullName, "owner"), "");
            File.WriteAllText(System.IO.Path.Combine(directory.FullName, $"{Guid.NewGuid():N}.json"),
                JsonSerializer.Serialize(snapshot));
        }

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
