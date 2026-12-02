using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public sealed class OutputLogStoreTests
{
    [Fact]
    public void S30_BuiltInChannelsAreRegisteredInExpectedOrderAndDefaultToGeneral()
    {
        var store = new OutputLogStore();

        Assert.Equal(OutputChannelIds.General, store.ActiveChannelId);
        Assert.Equal(
            [
                OutputChannelIds.General,
                OutputChannelIds.ObjectExplorer,
                OutputChannelIds.SqlClient,
                OutputChannelIds.EntraInteractive,
                OutputChannelIds.MetadataQueries,
                OutputChannelIds.SqlParser
            ],
            store.GetChannels().Select(c => c.Id).ToArray());
    }

    [Fact]
    public void S30_MessagesRouteToSourceChannelWithoutLeakingAcrossChannels()
    {
        var store = new OutputLogStore();

        Assert.True(store.WriteLine(OutputChannelIds.General, "Shell started."));
        Assert.True(store.WriteLine(OutputChannelIds.ObjectExplorer, "SELECT name FROM sys.databases;"));
        Assert.True(store.WriteLine(OutputChannelIds.SqlParser, "Unexpected token near ';'", OutputLogLevelOption.Error));

        Assert.Equal("Shell started.\n", store.GetText(OutputChannelIds.General));
        Assert.Equal("SELECT name FROM sys.databases;\n", store.GetText(OutputChannelIds.ObjectExplorer));
        Assert.Equal("Unexpected token near ';'\n", store.GetText(OutputChannelIds.SqlParser));
        Assert.Empty(store.GetEntries(OutputChannelIds.SqlClient));

        var parserEntry = Assert.Single(store.GetEntries(OutputChannelIds.SqlParser));
        Assert.True(parserEntry.IsError);
        Assert.Equal(OutputLogLevelOption.Error, parserEntry.Level);
    }

    [Fact]
    public void S30_DynamicChannelsAutoRegisterAndAcceptMessages()
    {
        var store = new OutputLogStore();
        var registered = new List<string>();
        store.ChannelRegistered += (_, descriptor) => registered.Add(descriptor.Id);

        Assert.True(store.WriteLine("customChannel", "Custom stream message"));

        Assert.Contains("customChannel", registered);
        Assert.True(store.SelectChannel("customChannel"));
        Assert.Equal("customChannel", store.ActiveChannelId);
        Assert.Equal("Custom stream message\n", store.GetText("customChannel"));
    }

    [Fact]
    public void S30_BooleanChannelSettingsGateObjectExplorerAndEntraImmediately()
    {
        using var dir = new TempSettingsDirectory();
        var settings = dir.CreateStore();
        var store = new OutputLogStore(settings);

        // Object Explorer defaults to on; Entra defaults to off (DLG-010 §5).
        Assert.True(store.WriteLine(OutputChannelIds.ObjectExplorer, "OE query 1"));
        Assert.False(store.WriteLine(OutputChannelIds.EntraInteractive, "Entra token 1"));

        // Toggling settings applies immediately.
        settings.Set(SettingsStore.OutputWindowObjectExplorer, false);
        settings.Set(SettingsStore.OutputWindowEntraInteractive, true);

        Assert.False(store.WriteLine(OutputChannelIds.ObjectExplorer, "OE query 2"));
        Assert.True(store.WriteLine(OutputChannelIds.EntraInteractive, "Entra token 2"));

        Assert.Equal("OE query 1\n", store.GetText(OutputChannelIds.ObjectExplorer));
        Assert.Equal("Entra token 2\n", store.GetText(OutputChannelIds.EntraInteractive));
    }

    [Fact]
    public void S30_SqlClientChannelUsesStartupSettingUntilRestart()
    {
        using var dir = new TempSettingsDirectory();
        var settings = dir.CreateStore();

        // Default is off at startup.
        var beforeRestart = new OutputLogStore(settings);
        Assert.False(beforeRestart.WriteLine(OutputChannelIds.SqlClient, "Before toggle"));

        // Enabling at runtime does not activate until restart (DLG-010 §5).
        settings.Set(SettingsStore.OutputWindowSqlClient, true);
        Assert.False(beforeRestart.WriteLine(OutputChannelIds.SqlClient, "After toggle before restart"));
        Assert.Empty(beforeRestart.GetEntries(OutputChannelIds.SqlClient));

        // New store instance (restart) picks up the persisted setting.
        var afterRestart = new OutputLogStore(settings);
        Assert.True(afterRestart.WriteLine(OutputChannelIds.SqlClient, "After restart"));
        Assert.Equal("After restart\n", afterRestart.GetText(OutputChannelIds.SqlClient));
    }

    [Fact]
    public void S30_TraceLevelSettingsFilterMetadataQueriesAndSqlParser()
    {
        using var dir = new TempSettingsDirectory();
        var settings = dir.CreateStore();
        var store = new OutputLogStore(settings);

        // Default level is None.
        Assert.False(store.WriteLine(OutputChannelIds.MetadataQueries, "Critical msg", OutputLogLevelOption.Critical));
        Assert.False(store.WriteLine(OutputChannelIds.SqlParser, "Error msg", OutputLogLevelOption.Error));

        // Raise Metadata queries to Warning and SQL Parser to Information.
        settings.Set(SettingsStore.OutputWindowMetadataQueries, OutputLogLevelOption.Warning);
        settings.Set(SettingsStore.OutputWindowSqlParser, OutputLogLevelOption.Information);

        Assert.True(store.WriteLine(OutputChannelIds.MetadataQueries, "Critical msg", OutputLogLevelOption.Critical));
        Assert.True(store.WriteLine(OutputChannelIds.MetadataQueries, "Error msg", OutputLogLevelOption.Error));
        Assert.True(store.WriteLine(OutputChannelIds.MetadataQueries, "Warning msg", OutputLogLevelOption.Warning));
        Assert.False(store.WriteLine(OutputChannelIds.MetadataQueries, "Info msg", OutputLogLevelOption.Information));
        Assert.False(store.WriteLine(OutputChannelIds.MetadataQueries, "Verbose msg", OutputLogLevelOption.Verbose));

        Assert.True(store.WriteLine(OutputChannelIds.SqlParser, "Parser info", OutputLogLevelOption.Information));
        Assert.False(store.WriteLine(OutputChannelIds.SqlParser, "Parser verbose", OutputLogLevelOption.Verbose));

        Assert.Equal(3, store.GetEntries(OutputChannelIds.MetadataQueries).Count);
        Assert.Single(store.GetEntries(OutputChannelIds.SqlParser));
    }

    [Fact]
    public void S30_ClearActiveChannelAndClearAllOnlyClearTargetedStreams()
    {
        var store = new OutputLogStore();
        store.WriteLine(OutputChannelIds.General, "General line");
        store.WriteLine(OutputChannelIds.ObjectExplorer, "OE line");

        store.SelectChannel(OutputChannelIds.ObjectExplorer);
        store.ClearActiveChannel();

        Assert.Empty(store.GetEntries(OutputChannelIds.ObjectExplorer));
        Assert.Equal("General line\n", store.GetText(OutputChannelIds.General));

        store.ClearAll();
        Assert.Empty(store.GetEntries(OutputChannelIds.General));
    }

    [Fact]
    public void S30_BufferTrimsOldestEntriesWhenLimitExceeded()
    {
        var store = new OutputLogStore(maxEntriesPerChannel: 3);
        var trimmedEvents = new List<bool>();
        store.EntryAppended += (_, e) => trimmedEvents.Add(e.Trimmed);

        store.WriteLine(OutputChannelIds.General, "line 1");
        store.WriteLine(OutputChannelIds.General, "line 2");
        store.WriteLine(OutputChannelIds.General, "line 3");
        store.WriteLine(OutputChannelIds.General, "line 4");

        Assert.Equal([false, false, false, true], trimmedEvents);
        Assert.Equal("line 2\nline 3\nline 4\n", store.GetText(OutputChannelIds.General));
    }

    [Fact]
    public async Task S30_ConcurrentWritesFromMultipleThreadsPreserveAllEntries()
    {
        var store = new OutputLogStore();
        var tasks = Enumerable.Range(0, 8).Select(worker => Task.Run(() =>
        {
            for (int i = 0; i < 50; i++)
                store.WriteLine(OutputChannelIds.General, $"worker-{worker}-msg-{i}");
        }));

        await Task.WhenAll(tasks);

        Assert.Equal(400, store.GetEntries(OutputChannelIds.General).Count);
    }

    private sealed class TempSettingsDirectory : IDisposable
    {
        private readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory("tsdm-output-core-");

        public SettingsStore CreateStore()
        {
            var paths = new AppPaths(_dir.FullName, _dir.FullName, _dir.FullName, _dir.FullName);
            return new SettingsStore(paths, _ => { });
        }

        public void Dispose()
        {
            try
            {
                _dir.Delete(recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }
}
