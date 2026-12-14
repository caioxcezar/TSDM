using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class AvailableDatabaseListTests
{
    [Fact]
    public void SH004_6_NormalizeSortsCaseInsensitivelyDeduplicatesAndIncludesCurrent()
    {
        var result = AvailableDatabaseList.Normalize(["tempdb", "Analytics", "msdb", "  ", "analytics", "master"], "Sales");

        Assert.Equal(["Analytics", "master", "msdb", "Sales", "tempdb"], result);
    }

    [Fact]
    public void QE005_CacheUses30SecondDefaultTtlAndSupportsEnsureAndClear()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 11, 25, 12, 0, 0, TimeSpan.Zero));
        var cache = new AvailableDatabaseCache(clock);

        Assert.Equal(TimeSpan.FromSeconds(30), AvailableDatabaseList.DefaultCacheDuration);

        cache.Reset("master");
        Assert.Equal(["master"], cache.Items);
        Assert.False(cache.IsFresh);

        cache.Update(["tempdb", "master", "msdb"], "master");
        Assert.Equal(["master", "msdb", "tempdb"], cache.Items);
        Assert.True(cache.IsFresh);

        clock.Advance(TimeSpan.FromSeconds(29));
        Assert.True(cache.IsFresh);

        cache.EnsureContains("AppDb");
        Assert.Equal(["AppDb", "master", "msdb", "tempdb"], cache.Items);
        Assert.True(cache.IsFresh);

        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.False(cache.IsFresh);

        cache.Clear();
        Assert.Empty(cache.Items);
        Assert.False(cache.IsFresh);
    }

    [Fact]
    public void QE005_TypeAheadFindsFirstCaseInsensitivePrefixMatch()
    {
        string[] databases = ["Analytics", "dbdiagram", "dbdirector", "master", "model", "msdb", "tempdb"];

        Assert.Equal(1, AvailableDatabaseList.FindTypeAheadMatch(databases, "DBDI"));
        Assert.Equal(2, AvailableDatabaseList.FindTypeAheadMatch(databases, "DBDIr"));
        Assert.Equal(3, AvailableDatabaseList.FindTypeAheadMatch(databases, "m"));
        Assert.Equal(5, AvailableDatabaseList.FindTypeAheadMatch(databases, "MS"));
        Assert.Equal(6, AvailableDatabaseList.FindTypeAheadMatch(databases, "temp"));
        Assert.Equal(-1, AvailableDatabaseList.FindTypeAheadMatch(databases, "zzz"));
        Assert.Equal(-1, AvailableDatabaseList.FindTypeAheadMatch(databases, ""));
    }

    private sealed class FakeTimeProvider(DateTimeOffset start) : TimeProvider
    {
        private DateTimeOffset _now = start;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan delta) => _now += delta;
    }
}
