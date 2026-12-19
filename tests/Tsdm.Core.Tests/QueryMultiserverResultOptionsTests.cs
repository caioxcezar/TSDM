using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public sealed class QueryMultiserverResultOptionsTests
{
    private const string ServerHeader = "Server Name";
    private const string LoginHeader = "Login Name";

    [Fact]
    public void P65_DefaultsMatchSpec()
    {
        var options = QueryExecutionOptions.Default.Multiserver;

        Assert.False(options.InsertLoginNameColumn);
        Assert.True(options.InsertServerNameColumn);
        Assert.True(options.MergeResults);
        Assert.Same(QueryMultiserverResultOptions.Default, QueryMultiserverResultOptions.FromDefaults(null));
    }

    [Fact]
    public void P65_FromDefaultsSnapshotsToolsOptionsMultiserverResults()
    {
        var dir = Path.Combine(Path.GetTempPath(), "tsdm-multiserver-options-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new SettingsStore(new AppPaths(dir, dir, dir, dir), _ => { });
            store.Set(SettingsStore.QueryResultsMultiserverAddLoginName, true);
            store.Set(SettingsStore.QueryResultsMultiserverAddServerName, false);
            store.Set(SettingsStore.QueryResultsMultiserverMergeResults, false);

            var snapshot = QueryExecutionOptions.FromDefaults(store).Multiserver;

            Assert.True(snapshot.InsertLoginNameColumn);
            Assert.False(snapshot.InsertServerNameColumn);
            Assert.False(snapshot.MergeResults);
        }
        finally
        {
            if (Directory.Exists(dir))
                Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void P65_NormalizeReplacesMissingMultiserverWithDefaults()
    {
        var normalized = QueryExecutionOptions.Normalize(QueryExecutionOptions.Default with { Multiserver = null! });
        Assert.Same(QueryMultiserverResultOptions.Default, normalized.Multiserver);
    }

    [Fact]
    public void P65_EntriesShowMiscCategoryWithThreeBooleanPropertiesAndRoundTrip()
    {
        var current = new QueryMultiserverResultOptions { InsertLoginNameColumn = true };
        var entries = current.BuildEntries(key => key switch
        {
            "QueryOptionsMultiserverCategoryMisc" => "Misc",
            "QueryOptionsMultiserverInsertLoginNameColumn" => "InsertLoginNameColumn",
            "QueryOptionsMultiserverInsertServerNameColumn" => "InsertServerNameColumn",
            "QueryOptionsMultiserverMergeResults" => "MergeResults",
            _ => key
        }, QueryMultiserverResultOptions.Default);

        Assert.Equal(["InsertLoginNameColumn", "InsertServerNameColumn", "MergeResults"], entries.Select(e => e.Label));
        Assert.All(entries, entry =>
        {
            Assert.Equal("Misc", entry.Category.Label);
            Assert.Equal(PropertyEditorKind.Boolean, entry.Editor);
        });
        Assert.Equal(["True", "True", "True"], entries.Select(e => e.Value));

        entries[0].Reset();
        entries[2].Value = "False";
        var read = current.FromEntries(entries);

        Assert.False(read.InsertLoginNameColumn);
        Assert.True(read.InsertServerNameColumn);
        Assert.False(read.MergeResults);
    }

    [Fact]
    public void P65_DefaultsAddLeadingServerNameColumnAndMergeMatchingSets()
    {
        var shaped = MultiserverResultShaper.Shape(TwoServers(), QueryMultiserverResultOptions.Default,
            ServerHeader, LoginHeader);

        var set = Assert.Single(shaped);
        Assert.Equal([ServerHeader, "name", "id"], set.Columns);
        Assert.Equal(
        [
            ["SQL1", "a", 1],
            ["SQL1", "b", 2],
            ["SQL2", "c", 3]
        ], set.Rows.Select(row => row.ToArray()));
    }

    [Fact]
    public void P65_InsertLoginNameColumnAddsLoginAfterServerName()
    {
        var options = QueryMultiserverResultOptions.Default with { InsertLoginNameColumn = true };
        var set = Assert.Single(MultiserverResultShaper.Shape(TwoServers(), options, ServerHeader, LoginHeader));

        Assert.Equal([ServerHeader, LoginHeader, "name", "id"], set.Columns);
        Assert.Equal(["SQL2", "sa", "c", 3], set.Rows[2]);
    }

    [Fact]
    public void P65_LoginOnlyAndNoExtraColumnsLeaveServerColumnsOut()
    {
        var loginOnly = QueryMultiserverResultOptions.Default with
        {
            InsertServerNameColumn = false,
            InsertLoginNameColumn = true
        };
        var withLogin = Assert.Single(MultiserverResultShaper.Shape(TwoServers(), loginOnly, ServerHeader, LoginHeader));
        Assert.Equal([LoginHeader, "name", "id"], withLogin.Columns);
        Assert.Equal(["app", "a", 1], withLogin.Rows[0]);

        var bare = QueryMultiserverResultOptions.Default with { InsertServerNameColumn = false };
        var plain = Assert.Single(MultiserverResultShaper.Shape(TwoServers(), bare, ServerHeader, LoginHeader));
        Assert.Equal(["name", "id"], plain.Columns);
        Assert.Equal(3, plain.Rows.Count);
    }

    [Fact]
    public void P65_MergeResultsOffKeepsOneSetPerServerInServerOrder()
    {
        var options = QueryMultiserverResultOptions.Default with { MergeResults = false };
        var shaped = MultiserverResultShaper.Shape(TwoServers(), options, ServerHeader, LoginHeader);

        Assert.Equal(2, shaped.Count);
        Assert.All(shaped[0].Rows, row => Assert.Equal("SQL1", row[0]));
        Assert.Equal(2, shaped[0].Rows.Count);
        Assert.Equal(["SQL2", "c", 3], Assert.Single(shaped[1].Rows));
    }

    [Fact]
    public void P65_MergeKeepsSetIndexesApartAndSplitsDifferentColumnLayouts()
    {
        MultiserverServerResults Server(string name, params MultiserverResultSet[] sets) => new(name, "sa", sets);
        var servers = new[]
        {
            Server("SQL1", Set(["id"], [1]), Set(["total"], [10])),
            Server("SQL2", Set(["ID"], [2]), Set(["other", "extra"], ["x", "y"])),
            Server("SQL3", Set(["id"], [3]))
        };

        var shaped = MultiserverResultShaper.Shape(servers, QueryMultiserverResultOptions.Default, ServerHeader, LoginHeader);

        Assert.Equal(3, shaped.Count);
        Assert.Equal(["SQL1", "SQL2", "SQL3"], shaped[0].Rows.Select(row => row[0]));
        Assert.Equal([ServerHeader, "total"], shaped[1].Columns);
        Assert.Equal([ServerHeader, "other", "extra"], shaped[2].Columns);
    }

    [Fact]
    public void P65_NoServersOrNoSetsProduceNoResults()
    {
        Assert.Empty(MultiserverResultShaper.Shape([], QueryMultiserverResultOptions.Default, ServerHeader, LoginHeader));
        Assert.Empty(MultiserverResultShaper.Shape([new MultiserverServerResults("SQL1", "sa", [])],
            QueryMultiserverResultOptions.Default, ServerHeader, LoginHeader));
    }

    private static MultiserverServerResults[] TwoServers() =>
    [
        new("SQL1", "app", [Set(["name", "id"], ["a", 1], ["b", 2])]),
        new("SQL2", "sa", [Set(["name", "id"], ["c", 3])])
    ];

    private static MultiserverResultSet Set(string[] columns, params object?[][] rows) =>
        new(columns, rows.Select(row => (IReadOnlyList<object?>)row).ToArray());
}
