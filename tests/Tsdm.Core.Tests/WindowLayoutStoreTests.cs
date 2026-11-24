using System.Text.Json;
using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class WindowLayoutStoreTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory().FullName;
    private AppPaths Paths => new(_directory, _directory, _directory, _directory);
    private string LayoutFile => Path.Combine(_directory, "window-layout.json");

    [Fact]
    public void SH006_9_WindowLayoutStore_RoundTripsVersionedPayload()
    {
        var reports = new List<string>();
        var store = new WindowLayoutStore(Paths, reports.Add);

        store.Save("""{"id":"root","proportion":0.4}""");

        using var document = JsonDocument.Parse(File.ReadAllText(LayoutFile));
        Assert.Equal(1, document.RootElement.GetProperty("version").GetInt32());
        Assert.Equal(0.4, document.RootElement.GetProperty("dock").GetProperty("proportion").GetDouble(), precision: 2);

        var loaded = store.Load(raw => raw);
        Assert.NotNull(loaded);
        using var restored = JsonDocument.Parse(loaded);
        Assert.Equal("root", restored.RootElement.GetProperty("id").GetString());
        Assert.Empty(reports);
    }

    [Fact]
    public void SH006_9_WindowLayoutStore_ReturnsNullWhenFileMissing()
    {
        var reports = new List<string>();
        var store = new WindowLayoutStore(Paths, reports.Add);

        Assert.Null(store.Load(raw => raw));
        Assert.Empty(reports);
    }

    [Fact]
    public void SH006_9_WindowLayoutStore_ArchivesCorruptFileToBadAndReportsRecovery()
    {
        File.WriteAllText(LayoutFile, "{not-json");
        var reports = new List<string>();
        var store = new WindowLayoutStore(Paths, reports.Add);

        Assert.Null(store.Load(raw => raw));
        Assert.False(File.Exists(LayoutFile));
        Assert.Equal("{not-json", File.ReadAllText(LayoutFile + ".bad"));
        Assert.Single(reports);
    }

    [Fact]
    public void SH006_9_WindowLayoutStore_PreservesFutureVersionUntilResetIsCalled()
    {
        const string newer = """{"version":2,"dock":{"id":"future"}}""";
        File.WriteAllText(LayoutFile, newer);
        var reports = new List<string>();
        var store = new WindowLayoutStore(Paths, reports.Add);

        Assert.Null(store.Load(raw => raw));
        Assert.Single(reports);

        store.Save("""{"id":"ignored"}""");
        Assert.Equal(newer, File.ReadAllText(LayoutFile));

        store.Reset();
        store.Save("""{"id":"default"}""");
        using var updated = JsonDocument.Parse(File.ReadAllText(LayoutFile));
        Assert.Equal(1, updated.RootElement.GetProperty("version").GetInt32());
        Assert.Equal("default", updated.RootElement.GetProperty("dock").GetProperty("id").GetString());
    }

    public void Dispose() => Directory.Delete(_directory, recursive: true);
}
