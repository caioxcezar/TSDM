using System.Collections.ObjectModel;
using Avalonia.Headless.XUnit;
using Tsdm.App;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.UiTests;

public partial class QueryDocumentTests
{
    [AvaloniaFact]
    public async Task QE004_13_SlowBackgroundMetadataLoadNeverDelaysTypingOrExecution()
    {
        var metadataGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var metadataSource = new FakeIntelliSenseMetadataSource
        {
            OnLoadDatabaseAsync = async (db, _, ct) =>
            {
                await metadataGate.Task.WaitAsync(ct);
                return BuildDatabaseMetadata(db, "Customers", ["CustomerId", "Name"]);
            }
        };
        var session = new FakeQuerySession
        {
            Database = "Sales",
            MetadataSource = metadataSource,
            OnExecute = receive =>
            {
                receive(new BatchEvent.Columns(0, [new ResultColumn("Val", "int", false)]));
                receive(new BatchEvent.Row(0, ["42"]));
                return Task.CompletedTask;
            }
        };

        var window = new MainWindow
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(session)
        };
        window.Show();
        try
        {
            var dock = FindDock(window);
            var tab = OpenQuery(window, dock);
            var doc = State(tab);
            var view = Assert.IsType<QueryDocumentView>(tab.Content);

            var cache = doc.MetadataCache;
            Assert.NotNull(cache);
            Assert.True(cache.Snapshot.IsLoading);

            // Typing and executing succeed immediately while metadata is still loading.
            view.Editor.Text = "SELECT 42 AS Val;";
            Assert.Equal("SELECT 42 AS Val;", view.Editor.Text);

            await doc.ExecuteAsync();
            Update(window);

            Assert.Equal("Query executed successfully.", doc.Status);
            var grid = Assert.Single(Pane(tab).Grids);
            Assert.Equal(["42"], Rows(grid));
            Assert.True(cache.Snapshot.IsLoading);

            // Releasing the background metadata load populates the cache asynchronously.
            metadataGate.SetResult();
            await cache.WaitForIdleAsync(TestContext.Current.CancellationToken);

            Assert.False(cache.Snapshot.IsLoading);
            var sales = cache.Snapshot.TryGetDatabase("Sales");
            Assert.NotNull(sales);
            Assert.Equal(["CustomerId", "Name"], sales.GetColumns("Customers", "dbo").Select(c => c.Name).ToArray());
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE004_11_QueryDocumentMetadataCacheOffersUnexecutedCreateTableColumns()
    {
        var metadataSource = new FakeIntelliSenseMetadataSource
        {
            OnLoadDatabaseAsync = (db, _, _) => Task.FromResult(BuildDatabaseMetadata(db, "Existing", ["Id"]))
        };
        var session = new FakeQuerySession
        {
            Database = "Sales",
            MetadataSource = metadataSource
        };

        var window = new MainWindow
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(session)
        };
        window.Show();
        try
        {
            var dock = FindDock(window);
            var tab = OpenQuery(window, dock);
            var doc = State(tab);
            var view = Assert.IsType<QueryDocumentView>(tab.Content);

            var cache = doc.MetadataCache;
            Assert.NotNull(cache);
            await cache.WaitForIdleAsync(TestContext.Current.CancellationToken);

            const string script = "CREATE TABLE t (a int, b int)\nGO\nSELECT ";
            view.Editor.Text = script;

            var effective = cache.GetEffectiveDatabase(view.Editor.Text, view.Editor.Text.Length);
            Assert.Equal(["a", "b"], effective.GetColumns("t").Select(c => c.Name).ToArray());
            Assert.Single(effective.FindObjects("Existing", "dbo"));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task QE004_DatabaseSwitchDisconnectAndCloseManageMetadataCacheLifecycle()
    {
        var metadataSource = new FakeIntelliSenseMetadataSource
        {
            OnLoadDatabaseAsync = (db, _, _) => Task.FromResult(BuildDatabaseMetadata(db, $"{db}Table", ["Id"]))
        };
        var session = new FakeQuerySession
        {
            Database = "master",
            MetadataSource = metadataSource
        };

        var window = new MainWindow
        {
            ServerConnection = _ => Task.FromResult<IQuerySession>(session)
        };
        window.Show();
        try
        {
            var dock = FindDock(window);
            var tab = OpenQuery(window, dock);
            var doc = State(tab);

            var cache = doc.MetadataCache;
            Assert.NotNull(cache);
            await cache.WaitForIdleAsync(TestContext.Current.CancellationToken);
            Assert.NotNull(cache.Snapshot.TryGetDatabase("master"));

            Assert.True(await doc.SelectDatabaseAsync("Sales"));
            await cache.WaitForIdleAsync(TestContext.Current.CancellationToken);
            Assert.Equal("Sales", cache.Snapshot.CurrentDatabase);
            Assert.NotNull(cache.Snapshot.TryGetDatabase("Sales"));

            Assert.True(await doc.DisconnectAsync());
            Assert.Null(doc.MetadataCache);
        }
        finally { window.Close(); }
    }

    private static IntelliSenseDatabaseMetadata BuildDatabaseMetadata(string db, string table, string[] columns) =>
        new(
            db,
            [new IntelliSenseSchema(1, "dbo")],
            [new IntelliSenseObject(10, 1, "dbo", table, IntelliSenseObjectKind.UserTable)],
            new ReadOnlyDictionary<int, IReadOnlyList<IntelliSenseColumn>>(
                new Dictionary<int, IReadOnlyList<IntelliSenseColumn>>
                {
                    [10] = [.. columns.Select((name, index) =>
                        new IntelliSenseColumn(10, index + 1, name, 56, "int", 4, 10, 0, false))]
                }),
            new ReadOnlyDictionary<int, IReadOnlyList<IntelliSenseParameter>>(
                new Dictionary<int, IReadOnlyList<IntelliSenseParameter>>()),
            []);

    private sealed class FakeIntelliSenseMetadataSource : IIntelliSenseMetadataSource
    {
        public int? EngineMajorVersion => 16;

        public Func<string, IntelliSenseSystemMetadata, CancellationToken, Task<IntelliSenseDatabaseMetadata>>?
            OnLoadDatabaseAsync
        { get; init; }

        public Task<IReadOnlyList<string>> LoadDatabasesAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<string>>(["master", "Sales"]);

        public Task<IntelliSenseSystemMetadata> LoadSystemMetadataAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(IntelliSenseSystemMetadata.Empty);

        public Task<IntelliSenseDatabaseMetadata> LoadDatabaseMetadataAsync(
            string database,
            IntelliSenseSystemMetadata systemMetadata,
            CancellationToken cancellationToken = default) =>
            OnLoadDatabaseAsync != null
                ? OnLoadDatabaseAsync(database, systemMetadata, cancellationToken)
                : Task.FromResult(IntelliSenseDatabaseMetadata.Empty(database));
    }
}
