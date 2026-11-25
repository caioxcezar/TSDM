using System.Collections.ObjectModel;
using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class IntelliSenseMetadataCacheTests
{
    [Fact]
    public void QE004_11_CreateTableGoSelectOffersColumnsForUnexecutedTable()
    {
        const string script = "CREATE TABLE t (a int, b int)\nGO\nSELECT ";
        var snapshot = IntelliSenseCatalogSnapshot.Empty;

        var effective = snapshot.GetEffectiveDatabase(script, script.Length, "Sales");
        var table = Assert.Single(effective.FindObjects("t"));
        Assert.Equal(IntelliSenseObjectKind.UserTable, table.Kind);
        Assert.Equal("dbo", table.SchemaName);
        Assert.True(table.IsFromScript);

        var columns = effective.GetColumns("t");
        Assert.Equal(["a", "b"], columns.Select(c => c.Name).ToArray());
        Assert.Equal(["int", "int"], columns.Select(c => c.FormatType()).ToArray());
    }

    [Fact]
    public void QE004_11_CreateTableSameBatchBeforeIncompleteSelectOffersColumns()
    {
        const string script = "CREATE TABLE sales.Orders (Id int NOT NULL PRIMARY KEY, CustomerName nvarchar(50) NULL, Total decimal(10, 2) NOT NULL); SELECT ";

        var effective = IntelliSenseCatalogSnapshot.Empty.GetEffectiveDatabase(script, script.Length, "Sales");
        var columns = effective.GetColumns("Orders", "sales");

        Assert.Equal(["Id", "CustomerName", "Total"], columns.Select(c => c.Name).ToArray());
        Assert.Equal(["int", "nvarchar(50)", "decimal(10, 2)"], columns.Select(c => c.FormatType()).ToArray());
        Assert.Equal([false, true, false], columns.Select(c => c.IsNullable).ToArray());
    }

    [Fact]
    public void QE004_11_CreateTableAfterCaretIsNotOffered()
    {
        const string script = "SELECT \nGO\nCREATE TABLE later_table (x int)";
        var caretOffset = "SELECT ".Length;

        var effective = IntelliSenseCatalogSnapshot.Empty.GetEffectiveDatabase(script, caretOffset, "Sales");

        Assert.Empty(effective.FindObjects("later_table"));
        Assert.Empty(effective.GetColumns("later_table"));
    }

    [Fact]
    public void QE004_11_CreateProcedureOffersParametersAndCreateViewOffersNameWithoutColumns()
    {
        const string script = """
            CREATE PROCEDURE dbo.uspFindCustomer
                @CustomerId int,
                @Name nvarchar(100) OUTPUT
            AS
            SELECT 1;
            GO
            CREATE VIEW dbo.vActiveCustomers
            AS
            SELECT 1 AS Id, 'A' AS Name;
            GO
            SELECT 
            """;

        var effective = IntelliSenseCatalogSnapshot.Empty.GetEffectiveDatabase(script, script.Length, "Sales");

        var proc = Assert.Single(effective.FindObjects("uspFindCustomer", "dbo"));
        Assert.Equal(IntelliSenseObjectKind.StoredProcedure, proc.Kind);
        var parameters = effective.GetParameters("uspFindCustomer", "dbo");
        Assert.Equal(["@CustomerId", "@Name"], parameters.Select(p => p.Name).ToArray());
        Assert.Equal(["int", "nvarchar(100)"], parameters.Select(p => p.FormatType()).ToArray());
        Assert.Equal([false, true], parameters.Select(p => p.IsOutput).ToArray());

        // QE-004 §7: Columns of a CREATE VIEW are not available until the view exists.
        var view = Assert.Single(effective.FindObjects("vActiveCustomers", "dbo"));
        Assert.Equal(IntelliSenseObjectKind.View, view.Kind);
        Assert.Empty(effective.GetColumns("vActiveCustomers", "dbo"));
    }

    [Fact]
    public async Task QE004_13_SlowMetadataLoadNeverBlocksSnapshotReadsOrScriptOverlay()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var source = new FakeMetadataSource(engineMajorVersion: 16)
        {
            OnLoadDatabaseAsync = async (db, _, ct) =>
            {
                await gate.Task.WaitAsync(ct);
                return BuildDatabase(db, "Customers", ["CustomerId", "Name"]);
            }
        };
        var store = new IntelliSenseSystemMetadataStore();
        await using var cache = new IntelliSenseMetadataCache(source, store);

        // RequestDatabase returns immediately while the background task is blocked on `gate`.
        cache.RequestDatabase("Sales");
        var duringLoad = cache.Snapshot;
        Assert.True(duringLoad.IsLoading);
        Assert.Equal("Sales", duringLoad.CurrentDatabase);
        Assert.Null(duringLoad.TryGetDatabase("Sales"));

        // In-script objects are immediately usable even before the server metadata finishes loading.
        const string script = "CREATE TABLE t (a int, b int)\nGO\nSELECT ";
        var effectiveDuringLoad = cache.GetEffectiveDatabase(script, script.Length);
        Assert.Equal(["a", "b"], effectiveDuringLoad.GetColumns("t").Select(c => c.Name).ToArray());

        gate.SetResult();
        await cache.WaitForIdleAsync(TestContext.Current.CancellationToken);

        var loaded = cache.Snapshot;
        Assert.False(loaded.IsLoading);
        Assert.Null(loaded.LastError);
        Assert.Equal(["master", "Sales"], loaded.Databases);
        var sales = loaded.TryGetDatabase("Sales");
        Assert.NotNull(sales);
        Assert.Equal(["CustomerId", "Name"], sales.GetColumns("Customers", "dbo").Select(c => c.Name).ToArray());
    }

    [Fact]
    public async Task QE004_DatabaseSwitchLoadsNewDatabaseOnDemandAndRetainsPrevious()
    {
        var source = new FakeMetadataSource(engineMajorVersion: 16)
        {
            OnLoadDatabaseAsync = (db, _, _) => Task.FromResult(BuildDatabase(db, $"{db}_Table", ["Id"]))
        };
        var store = new IntelliSenseSystemMetadataStore();
        await using var cache = new IntelliSenseMetadataCache(source, store);

        cache.RequestDatabase("master");
        await cache.WaitForIdleAsync(TestContext.Current.CancellationToken);
        Assert.Equal(1, source.DatabaseLoadCounts["master"]);

        cache.RequestDatabase("Sales");
        await cache.WaitForIdleAsync(TestContext.Current.CancellationToken);
        Assert.Equal("Sales", cache.Snapshot.CurrentDatabase);
        Assert.Equal(1, source.DatabaseLoadCounts["Sales"]);
        Assert.NotNull(cache.Snapshot.TryGetDatabase("master"));
        Assert.NotNull(cache.Snapshot.TryGetDatabase("Sales"));

        // Switching back to an already-cached database does not hit the server again.
        cache.RequestDatabase("master");
        await cache.WaitForIdleAsync(TestContext.Current.CancellationToken);
        Assert.Equal("master", cache.Snapshot.CurrentDatabase);
        Assert.Equal(1, source.DatabaseLoadCounts["master"]);
        Assert.Equal(1, source.DatabasesListLoadCount);
    }

    [Fact]
    public async Task QE004_SystemObjectsLoadedOncePerEngineVersionAndSharedAcrossCaches()
    {
        var source1 = new FakeMetadataSource(engineMajorVersion: 17)
        {
            OnLoadDatabaseAsync = (db, sys, _) => Task.FromResult(BuildDatabase(db, "T1", ["Id"], sys))
        };
        var source2 = new FakeMetadataSource(engineMajorVersion: 17)
        {
            OnLoadDatabaseAsync = (db, sys, _) => Task.FromResult(BuildDatabase(db, "T2", ["Id"], sys))
        };
        var sharedStore = new IntelliSenseSystemMetadataStore();

        await using var cache1 = new IntelliSenseMetadataCache(source1, sharedStore);
        await using var cache2 = new IntelliSenseMetadataCache(source2, sharedStore);

        cache1.RequestDatabase("Db1");
        await cache1.WaitForIdleAsync(TestContext.Current.CancellationToken);

        cache2.RequestDatabase("Db2");
        await cache2.WaitForIdleAsync(TestContext.Current.CancellationToken);

        Assert.Equal(1, source1.SystemLoadCount);
        Assert.Equal(0, source2.SystemLoadCount);
        Assert.Single(cache2.Snapshot.TryGetDatabase("Db2")!.FindObjects("objects", "sys"));
    }

    [Fact]
    public async Task QE004_RefreshClearsCachedDatabasesCancelsInFlightAndReloads()
    {
        var version = 0;
        var source = new FakeMetadataSource(engineMajorVersion: 16)
        {
            OnLoadDatabaseAsync = (db, _, _) =>
            {
                var current = Interlocked.Increment(ref version);
                return Task.FromResult(BuildDatabase(db, $"TableV{current}", ["Id"]));
            }
        };
        var store = new IntelliSenseSystemMetadataStore();
        await using var cache = new IntelliSenseMetadataCache(source, store);

        cache.RequestDatabase("Sales");
        await cache.WaitForIdleAsync(TestContext.Current.CancellationToken);
        Assert.Single(cache.Snapshot.TryGetDatabase("Sales")!.FindObjects("TableV1"));

        cache.Refresh();
        await cache.WaitForIdleAsync(TestContext.Current.CancellationToken);
        var refreshed = cache.Snapshot.TryGetDatabase("Sales");
        Assert.NotNull(refreshed);
        Assert.Empty(refreshed.FindObjects("TableV1"));
        Assert.Single(refreshed.FindObjects("TableV2"));
        Assert.Equal(2, source.DatabasesListLoadCount);
    }

    [Fact]
    public async Task QE004_LoadFailureRecordsErrorWithoutThrowingAndAllowsLaterRetry()
    {
        var shouldFail = true;
        var source = new FakeMetadataSource(engineMajorVersion: 16)
        {
            OnLoadDatabaseAsync = (db, _, _) =>
            {
                if (shouldFail)
                    throw new InvalidOperationException("Simulated background connection failure");
                return Task.FromResult(BuildDatabase(db, "Recovered", ["Id"]));
            }
        };
        var store = new IntelliSenseSystemMetadataStore();
        await using var cache = new IntelliSenseMetadataCache(source, store);

        cache.RequestDatabase("Sales");
        await cache.WaitForIdleAsync(TestContext.Current.CancellationToken);

        Assert.False(cache.Snapshot.IsLoading);
        Assert.Equal("Simulated background connection failure", cache.Snapshot.LastError);
        Assert.Null(cache.Snapshot.TryGetDatabase("Sales"));

        shouldFail = false;
        cache.RequestDatabase("Sales");
        await cache.WaitForIdleAsync(TestContext.Current.CancellationToken);

        Assert.False(cache.Snapshot.IsLoading);
        Assert.Null(cache.Snapshot.LastError);
        Assert.Single(cache.Snapshot.TryGetDatabase("Sales")!.FindObjects("Recovered"));
    }

    [Theory]
    [InlineData("nvarchar", 100, 0, 0, "nvarchar(50)")]
    [InlineData("nvarchar", -1, 0, 0, "nvarchar(max)")]
    [InlineData("varchar", 25, 0, 0, "varchar(25)")]
    [InlineData("varchar", -1, 0, 0, "varchar(max)")]
    [InlineData("decimal", 9, 10, 2, "decimal(10, 2)")]
    [InlineData("datetime2", 8, 27, 7, "datetime2(7)")]
    [InlineData("int", 4, 10, 0, "int")]
    public void QE004_TypeFormatterFormatsVariableLengthDecimalAndTemporalTypes(
        string typeName, short maxLength, byte precision, byte scale, string expected)
    {
        Assert.Equal(expected, IntelliSenseTypeFormatter.Format(typeName, maxLength, precision, scale));
    }

    private static IntelliSenseDatabaseMetadata BuildDatabase(
        string database,
        string tableName,
        string[] columnNames,
        IntelliSenseSystemMetadata? systemMetadata = null)
    {
        List<IntelliSenseObject> objects =
        [
            new IntelliSenseObject(100, 1, "dbo", tableName, IntelliSenseObjectKind.UserTable)
        ];
        Dictionary<int, IReadOnlyList<IntelliSenseColumn>> columns = new()
        {
            [100] = [.. columnNames.Select((name, index) =>
                new IntelliSenseColumn(100, index + 1, name, 56, "int", 4, 10, 0, false))]
        };
        if (systemMetadata != null)
        {
            objects.AddRange(systemMetadata.Objects);
            foreach (var pair in systemMetadata.ColumnsByObjectId)
                columns[pair.Key] = pair.Value;
        }
        return new IntelliSenseDatabaseMetadata(
            database,
            [new IntelliSenseSchema(1, "dbo"), new IntelliSenseSchema(4, "sys")],
            objects,
            new ReadOnlyDictionary<int, IReadOnlyList<IntelliSenseColumn>>(columns),
            new ReadOnlyDictionary<int, IReadOnlyList<IntelliSenseParameter>>(
                new Dictionary<int, IReadOnlyList<IntelliSenseParameter>>()),
            []);
    }

    private sealed class FakeMetadataSource(int? engineMajorVersion) : IIntelliSenseMetadataSource
    {
        private readonly Lock _gate = new();
        public Dictionary<string, int> DatabaseLoadCounts { get; } = new(StringComparer.OrdinalIgnoreCase);
        public int DatabasesListLoadCount { get; private set; }
        public int SystemLoadCount { get; private set; }

        public int? EngineMajorVersion { get; } = engineMajorVersion;

        public Func<string, IntelliSenseSystemMetadata, CancellationToken, Task<IntelliSenseDatabaseMetadata>>?
            OnLoadDatabaseAsync
        { get; init; }

        public Task<IReadOnlyList<string>> LoadDatabasesAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            DatabasesListLoadCount++;
            return Task.FromResult<IReadOnlyList<string>>(["master", "Sales"]);
        }

        public Task<IntelliSenseSystemMetadata> LoadSystemMetadataAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            SystemLoadCount++;
            var sysObj = new IntelliSenseObject(-10, 4, "sys", "objects", IntelliSenseObjectKind.View, IsSystem: true);
            return Task.FromResult(new IntelliSenseSystemMetadata(
                EngineMajorVersion,
                [sysObj],
                new ReadOnlyDictionary<int, IReadOnlyList<IntelliSenseColumn>>(
                    new Dictionary<int, IReadOnlyList<IntelliSenseColumn>>()),
                new ReadOnlyDictionary<int, IReadOnlyList<IntelliSenseParameter>>(
                    new Dictionary<int, IReadOnlyList<IntelliSenseParameter>>()),
                []));
        }

        public Task<IntelliSenseDatabaseMetadata> LoadDatabaseMetadataAsync(
            string database,
            IntelliSenseSystemMetadata systemMetadata,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            lock (_gate)
            {
                DatabaseLoadCounts[database] = DatabaseLoadCounts.GetValueOrDefault(database) + 1;
            }
            return OnLoadDatabaseAsync != null
                ? OnLoadDatabaseAsync(database, systemMetadata, cancellationToken)
                : Task.FromResult(IntelliSenseDatabaseMetadata.Empty(database));
        }
    }
}
