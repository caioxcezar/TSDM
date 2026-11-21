using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;
using Xunit;

namespace Tsdm.Core.Tests;

[CollectionDefinition(nameof(MemoryMeasurement), DisableParallelization = true)]
public sealed class MemoryMeasurement;

public sealed class ResultRowStoreTests : IDisposable
{
    /// <summary>Managed memory the store may retain for a result of any length (QE-006 §7).</summary>
    internal const long MemoryBudgetBytes = 32L * 1024 * 1024;

    private readonly DirectoryInfo _home = Directory.CreateTempSubdirectory();

    public void Dispose() => _home.Delete(recursive: true);

    private ResultRowStore Create(int columns, long cacheBytes = ResultRowStore.DefaultCacheBytes) =>
        ResultRowStore.Create(new AppPaths(_home.FullName, _home.FullName, Path.Combine(_home.FullName, "cache"),
            _home.FullName), columns, cacheBytes);

    [Fact]
    public void QE006_RowStore_RoundTripsNullEmptyUnicodeAndLargeCells()
    {
        var large = new string('x', ResultRowStore.PageBytes * 3);
        List<string?[]> rows = [];
        for (int i = 0; i < 300; i++)
            rows.Add([i.ToString(CultureInfo.InvariantCulture), null, "", i == 150 ? large : "ação 漢字 😀", "NULL"]);
        using var store = Create(5, cacheBytes: 1024);
        foreach (var row in rows)
            store.Append(row);

        Assert.Equal(rows.Count, store.Count);
        // Backwards, then forwards, so evicted pages are read again from the file.
        for (int i = rows.Count - 1; i >= 0; i--)
            Assert.Equal(rows[i], store.Read(i));
        for (int i = 0; i < rows.Count; i++)
            Assert.Equal(rows[i], store.Read(i));
        Assert.Throws<ArgumentOutOfRangeException>(() => store.Read(rows.Count));
        Assert.Throws<ArgumentException>(() => store.Append(["too few"]));
    }

    [Fact]
    public async Task QE006_RowStore_ReadsRowsWhileAppendsContinue()
    {
        using var store = Create(2);
        store.Append(["0", "first"]);
        Assert.Equal(["0", "first"], store.Read(0));

        const int total = 50_000;
        var writer = Task.Run(() =>
        {
            for (int i = 1; i < total; i++)
                store.Append([i.ToString(CultureInfo.InvariantCulture), "row"]);
        }, TestContext.Current.CancellationToken);
        while (!writer.IsCompleted)
        {
            int last = store.Count - 1;
            Assert.Equal(last.ToString(CultureInfo.InvariantCulture), store.Read(last)[0]);
        }
        await writer;
        Assert.Equal(total, store.Count);
        Assert.Equal((total - 1).ToString(CultureInfo.InvariantCulture), store.Read(total - 1)[0]);
    }

    [Fact]
    [SupportedOSPlatform("linux")]
    public void QE006_RowStore_FileIsPrivateUnderCacheAndDeletedOnDispose()
    {
        var store = Create(1);
        store.Append(["secret"]);
        var directory = Path.Combine(_home.FullName, "cache", "results");
        Assert.Equal(directory, Path.GetDirectoryName(store.FilePath));
        Assert.True(File.Exists(store.FilePath));
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(store.FilePath));
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute,
            File.GetUnixFileMode(directory));

        store.Dispose();
        Assert.False(File.Exists(store.FilePath));
        Assert.Empty(Directory.EnumerateFileSystemEntries(directory));
        Assert.Throws<ObjectDisposedException>(() => store.Read(0));
    }

    [Fact]
    public void QE006_RowStore_FallsBackToTemporaryDirectoryWhenCacheIsUnusable()
    {
        var blocked = Path.Combine(_home.FullName, "not-a-directory");
        File.WriteAllText(blocked, "");
        var temporary = Path.Combine(_home.FullName, "tmp", "tsdm");
        using var store = ResultRowStore.Create([Path.Combine(blocked, "results"), temporary], 1,
            ResultRowStore.DefaultCacheBytes);
        Assert.Equal(temporary, Path.GetDirectoryName(store.FilePath));
    }

    [Fact]
    public void QE006_RowStore_FailsWhenNoDirectoryIsUsable()
    {
        var blocked = Path.Combine(_home.FullName, "not-a-directory");
        File.WriteAllText(blocked, "");
        Assert.ThrowsAny<IOException>(() => ResultRowStore.Create([Path.Combine(blocked, "results")], 1,
            ResultRowStore.DefaultCacheBytes));
    }
}

[Collection(nameof(MemoryMeasurement))]
public sealed class ResultRowStoreMemoryTests : IDisposable
{
    private const int Rows = 1_000_000;
    private const int Viewport = 40;
    private readonly DirectoryInfo _cache = Directory.CreateTempSubdirectory();

    public void Dispose() => _cache.Delete(recursive: true);

    /// <summary>Twenty display values shaped like the spike's Mixed fixture table.</summary>
    internal static string?[] MixedRow(int n)
    {
        var invariant = CultureInfo.InvariantCulture;
        return
        [
            n.ToString(invariant), (n % 256).ToString(invariant), (n % 32000).ToString(invariant),
            n.ToString(invariant), (n % 2).ToString(invariant), (n / 10m).ToString("0.0000000000", invariant),
            n.ToString("0.00", invariant), ((float)n).ToString("R", invariant), ((double)n).ToString("R", invariant),
            new DateTime(2020, 1, 1).AddDays(n % 1000).ToString("yyyy-MM-dd", invariant), "12:34:00.0000000",
            "2000-01-01 00:00:00.0000000", "2000-01-01 01:00:00.0000000 +03:00",
            new Guid(n, 0, 0, new byte[8]).ToString().ToUpperInvariant(), n.ToString(invariant), "á ",
            "0x" + n.ToString("X8", invariant), n % 7 == 0 ? null : (n % 7).ToString(invariant), "OK",
            n.ToString(invariant)
        ];
    }

    [Fact]
    public void QE006_MillionRowResult_ScrollsToEndWithinMemoryBudget()
    {
        var output = TestContext.Current.TestOutputHelper!;
        long baseline = GC.GetTotalMemory(forceFullCollection: true);
        var timer = Stopwatch.StartNew();
        using var store = ResultRowStore.Create([_cache.FullName], 20, ResultRowStore.DefaultCacheBytes);
        long peak = 0;
        for (int n = 0; n < Rows; n++)
        {
            store.Append(MixedRow(n));
            if (n % 100_000 == 0)
                peak = Math.Max(peak, GC.GetTotalMemory(forceFullCollection: true) - baseline);
        }
        var appended = timer.Elapsed;
        long retainedAfterAppend = GC.GetTotalMemory(forceFullCollection: true) - baseline;
        peak = Math.Max(peak, retainedAfterAppend);

        // Scroll a 40-row viewport from the top to the last row, then jump back and forth.
        timer.Restart();
        for (int first = 0; first < Rows; first += Viewport)
        {
            for (int row = first; row < Math.Min(first + Viewport, Rows); row++)
                _ = store.Read(row);
            if (first % 100_000 == 0)
                peak = Math.Max(peak, GC.GetTotalMemory(forceFullCollection: true) - baseline);
        }
        var scrolled = timer.Elapsed;
        Assert.Equal(MixedRow(Rows - 1), store.Read(Rows - 1));
        Assert.Equal(MixedRow(0), store.Read(0));
        Assert.Equal(MixedRow(Rows / 2), store.Read(Rows / 2));
        peak = Math.Max(peak, GC.GetTotalMemory(forceFullCollection: true) - baseline);

        output.WriteLine($"append {appended.TotalSeconds:F2} s, scroll {scrolled.TotalSeconds:F2} s, " +
            $"file {new FileInfo(store.FilePath).Length / 1048576.0:F1} MiB, peak retained {peak / 1048576.0:F1} MiB");
        Assert.Equal(Rows, store.Count);
        Assert.InRange(peak, 0, ResultRowStoreTests.MemoryBudgetBytes);
    }
}
