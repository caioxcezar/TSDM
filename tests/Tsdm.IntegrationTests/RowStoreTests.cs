using System.Diagnostics;
using Microsoft.Data.SqlClient;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.IntegrationTests;

[CollectionDefinition(nameof(MemoryMeasurement), DisableParallelization = true)]
public sealed class MemoryMeasurement;

/// <summary>Q-18: streams a million-row, twenty-column result into the disk-backed row
/// store and scrolls it to the end within a fixed memory budget (QE-006 §7, §11).</summary>
[Collection(nameof(MemoryMeasurement))]
public sealed class RowStoreTests : IDisposable
{
    private const int Rows = 1_000_000;
    private const int Viewport = 40;
    /// <summary>Managed memory the store may retain for a result of any length.</summary>
    private const long ManagedBudgetBytes = 32L * 1024 * 1024;
    /// <summary>Growth of the test process's resident set while streaming and scrolling.
    /// Holding the same rows in memory peaked at about 1.5 GB in the F-01 grid spike.</summary>
    private const long ResidentBudgetBytes = 256L * 1024 * 1024;

    // Same shape as the spike's dbo.Mixed table, generated inline.
    private const string MillionRows = """
        WITH digit(n) AS (SELECT n FROM (VALUES(0),(1),(2),(3),(4),(5),(6),(7),(8),(9)) d(n)),
        numbers(n) AS (SELECT 1+a.n+10*b.n+100*c.n+1000*d.n+10000*e.n+100000*f.n
        FROM digit a CROSS JOIN digit b CROSS JOIN digit c CROSS JOIN digit d CROSS JOIN digit e CROSS JOIN digit f)
        SELECT n id, CAST(n%256 AS tinyint) bucket, CAST(n%32000 AS smallint) seq,
        CAST(n AS bigint) ordinal, CAST(n%2 AS bit) flag, CAST(n/10.0 AS decimal(38,10)) amount,
        CAST(n AS money) price, CAST(n AS real) x, CAST(n AS float) y,
        DATEADD(day,n%1000,CAST('20200101' AS date)) day_value, CAST('12:34' AS time) clock_value,
        CAST('20000101' AS datetime2) created, CAST('2000-01-01T01:00:00+03:00' AS datetimeoffset) stamp,
        NEWID() guid, CAST(n AS varchar(12)) label, CAST(N'á' AS nchar(2)) accent,
        CAST(n AS varbinary(4)) bytes, NULLIF(n%7,0) nullable,
        CAST('OK' AS char(2)) code, CAST(n AS nvarchar(12)) title
        FROM numbers ORDER BY n
        """;

    private readonly DirectoryInfo _cache = Directory.CreateTempSubdirectory();

    public void Dispose() => _cache.Delete(recursive: true);

    [Fact]
    public async Task QE006_MillionRowResult_StreamsAndScrollsToEndWithinMemoryBudget()
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var token = TestContext.Current.CancellationToken;
        using var connection = await SqlConnections.OpenAsync(new ConnectionProfile("127.0.0.1,15417", "sa")
        {
            TrustServerCertificate = true
        }, password!, token);
        var paths = new AppPaths(_cache.FullName, _cache.FullName, _cache.FullName, _cache.FullName);
        using var process = Process.GetCurrentProcess();
        long Resident()
        {
            process.Refresh();
            return process.WorkingSet64;
        }

        long managedBaseline = GC.GetTotalMemory(forceFullCollection: true);
        long residentBaseline = Resident();
        long managedPeak = 0, residentPeak = 0;
        void Sample(bool collect)
        {
            managedPeak = Math.Max(managedPeak, GC.GetTotalMemory(collect) - managedBaseline);
            residentPeak = Math.Max(residentPeak, Resident() - residentBaseline);
        }

        ResultRowStore? store = null;
        var timer = Stopwatch.StartNew();
        TimeSpan firstRow = default;
        try
        {
            var result = await SqlBatchExecutor.ExecuteAsync(connection, MillionRows, item =>
            {
                switch (item)
                {
                    case BatchEvent.Columns columns:
                        store = ResultRowStore.Create(paths, columns.Items.Count);
                        break;
                    case BatchEvent.Row row:
                        store!.Append(row.Cells);
                        if (store.Count == 1)
                            firstRow = timer.Elapsed;
                        if (store.Count % 100_000 == 0)
                            Sample(collect: true);
                        break;
                }
            }, token);
            var streamed = timer.Elapsed;
            Assert.Equal(BatchOutcome.Succeeded, result.Outcome);
            Assert.NotNull(store);
            Assert.Equal(Rows, store.Count);
            Assert.Equal(Path.Combine(_cache.FullName, "results"), Path.GetDirectoryName(store.FilePath));

            timer.Restart();
            List<double> viewportMs = [];
            var frame = new Stopwatch();
            for (int first = 0; first < Rows; first += Viewport)
            {
                frame.Restart();
                for (int row = first; row < Math.Min(first + Viewport, Rows); row++)
                    _ = store.Read(row);
                viewportMs.Add(frame.Elapsed.TotalMilliseconds);
                if (first % 100_000 == 0)
                    Sample(collect: true);
            }
            var scrolled = timer.Elapsed;
            var last = store.Read(Rows - 1);
            Assert.Equal("1000000", last[0]);
            Assert.Equal("100000.0000000000", last[5]);
            Assert.Equal("1000000", last[19]);
            Assert.Equal("1", store.Read(0)[0]);
            Sample(collect: true);

            viewportMs.Sort();
            TestContext.Current.TestOutputHelper!.WriteLine(
                $"first row {firstRow.TotalMilliseconds:F0} ms, streamed {streamed.TotalSeconds:F2} s, " +
                $"scrolled {scrolled.TotalSeconds:F2} s, viewport p95 {viewportMs[(int)(viewportMs.Count * 0.95)]:F3} ms " +
                $"max {viewportMs[^1]:F3} ms, file {new FileInfo(store.FilePath).Length / 1048576.0:F1} MiB, " +
                $"managed peak {managedPeak / 1048576.0:F1} MiB, resident growth {residentPeak / 1048576.0:F1} MiB");
            Assert.InRange(managedPeak, 0, ManagedBudgetBytes);
            Assert.InRange(residentPeak, 0, ResidentBudgetBytes);

            var file = store.FilePath;
            store.Dispose();
            Assert.False(File.Exists(file));
        }
        finally
        {
            store?.Dispose();
        }
    }
}
