using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class ObjectExplorerDragTests
{
    [Fact]
    public async Task OE001_11_FormatDraggedNode_TableWithDefaultOptions_ReturnsBracketedSchemaAndName()
    {
        var table = await CreateTableNodeAsync("Sales", "dbo", "Customers");

        Assert.True(ObjectExplorerCommands.CanDragNode(table));
        Assert.Equal("[dbo].[Customers]", ObjectExplorerCommands.FormatDraggedNode(table, prependSchema: true, surroundWithBrackets: true));
    }

    [Fact]
    public async Task OE001_11_FormatDraggedNode_RespectsPrependSchemaAndSurroundBracketsOptions()
    {
        var table = await CreateTableNodeAsync("Sales", "dbo", "Customers");
        var spacedTable = await CreateTableNodeAsync("Sales", "my schema", "Order Details");
        var bracketTable = await CreateTableNodeAsync("Sales", "dbo", "Bad]Name");

        Assert.Equal("dbo.Customers", ObjectExplorerCommands.FormatDraggedNode(table, prependSchema: true, surroundWithBrackets: false));
        Assert.Equal("[Customers]", ObjectExplorerCommands.FormatDraggedNode(table, prependSchema: false, surroundWithBrackets: true));
        Assert.Equal("Customers", ObjectExplorerCommands.FormatDraggedNode(table, prependSchema: false, surroundWithBrackets: false));

        // OE-001 §7: names containing spaces or ']' are always bracketed.
        Assert.Equal("[my schema].[Order Details]",
            ObjectExplorerCommands.FormatDraggedNode(spacedTable, prependSchema: true, surroundWithBrackets: false));
        Assert.Equal("[Order Details]",
            ObjectExplorerCommands.FormatDraggedNode(spacedTable, prependSchema: false, surroundWithBrackets: false));
        Assert.Equal("dbo.[Bad]]Name]",
            ObjectExplorerCommands.FormatDraggedNode(bracketTable, prependSchema: true, surroundWithBrackets: false));
    }

    [Fact]
    public async Task FormatDraggedNode_NonSchemaObjectsAndParameters_FormatProperly()
    {
        var connection = new StubDragConnection();
        var model = new ObjectExplorerModel();
        var root = model.ConnectServer(connection).Node;
        var dbs = root.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Databases);
        await model.ExpandNodeAsync(dbs);

        var dbNode = dbs.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Database);
        Assert.Equal("[Sales]", ObjectExplorerCommands.FormatDraggedNode(dbNode, prependSchema: true, surroundWithBrackets: true));
        Assert.Equal("Sales", ObjectExplorerCommands.FormatDraggedNode(dbNode, prependSchema: true, surroundWithBrackets: false));

        await model.ExpandNodeAsync(dbNode);
        var tables = dbNode.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Tables);
        await model.ExpandNodeAsync(tables);
        var table = tables.Children.Single(child => child.Kind == ObjectExplorerNodeKind.Table);
        await model.ExpandNodeAsync(table);

        var columnsFolder = table.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Columns);
        await model.ExpandNodeAsync(columnsFolder);
        var pkColumn = columnsFolder.Children[0];
        Assert.Equal("[CustomerId]", ObjectExplorerCommands.FormatDraggedNode(pkColumn, prependSchema: true, surroundWithBrackets: true));
        Assert.Equal("CustomerId", ObjectExplorerCommands.FormatDraggedNode(pkColumn, prependSchema: true, surroundWithBrackets: false));

        var indexesFolder = table.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Indexes);
        await model.ExpandNodeAsync(indexesFolder);
        var indexNode = Assert.Single(indexesFolder.Children);
        Assert.Equal("[IX_Customers_Name]", ObjectExplorerCommands.FormatDraggedNode(indexNode, prependSchema: true, surroundWithBrackets: true));
        Assert.Equal("IX_Customers_Name", ObjectExplorerCommands.FormatDraggedNode(indexNode, prependSchema: true, surroundWithBrackets: false));

        var keysFolder = table.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Keys);
        await model.ExpandNodeAsync(keysFolder);
        var keyNode = Assert.Single(keysFolder.Children);
        Assert.Equal("[PK_Customers]", ObjectExplorerCommands.FormatDraggedNode(keyNode, prependSchema: true, surroundWithBrackets: true));

        var programmability = dbNode.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Programmability);
        await model.ExpandNodeAsync(programmability);
        var procs = programmability.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.StoredProcedures);
        await model.ExpandNodeAsync(procs);
        var proc = Assert.Single(procs.Children, child => child.Kind == ObjectExplorerNodeKind.StoredProcedure);
        Assert.Equal("[dbo].[GetCustomers]", ObjectExplorerCommands.FormatDraggedNode(proc, prependSchema: true, surroundWithBrackets: true));

        await model.ExpandNodeAsync(proc);
        var parametersFolder = proc.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Parameters);
        await model.ExpandNodeAsync(parametersFolder);
        var paramNode = parametersFolder.Children.Single(child => child.Kind == ObjectExplorerNodeKind.Parameter);
        Assert.Equal("@CustomerId", ObjectExplorerCommands.FormatDraggedNode(paramNode, prependSchema: true, surroundWithBrackets: true));

        var returnValueNode = parametersFolder.Children.Single(child => child.Kind == ObjectExplorerNodeKind.ReturnValue);
        Assert.False(ObjectExplorerCommands.CanDragNode(returnValueNode));
    }

    [Fact]
    public async Task FormatDraggedNode_ColumnsFolder_JoinsLoadedColumnsWithCommaSpace()
    {
        var connection = new StubDragConnection();
        var model = new ObjectExplorerModel();
        var root = model.ConnectServer(connection).Node;
        var table = await ExpandToTableAsync(model, root);
        await model.ExpandNodeAsync(table);

        var columnsFolder = table.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Columns);
        await model.ExpandNodeAsync(columnsFolder);

        Assert.True(ObjectExplorerCommands.CanDragNode(columnsFolder));
        Assert.False(ObjectExplorerCommands.NeedsLazyColumnsLoadForDrag(columnsFolder));
        Assert.Equal("[CustomerId], [Full Name], [Tag]]Code]",
            ObjectExplorerCommands.FormatDraggedNode(columnsFolder, prependSchema: true, surroundWithBrackets: true));
        Assert.Equal("CustomerId, [Full Name], [Tag]]Code]",
            ObjectExplorerCommands.FormatDraggedNode(columnsFolder, prependSchema: true, surroundWithBrackets: false));
    }

    [Fact]
    public async Task FormatDraggedNodeAsync_UnloadedColumnsFolder_LoadsColumnsFromConnection()
    {
        var connection = new StubDragConnection();
        var model = new ObjectExplorerModel();
        var root = model.ConnectServer(connection).Node;
        var table = await ExpandToTableAsync(model, root);
        await model.ExpandNodeAsync(table);

        var columnsFolder = table.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Columns);
        Assert.True(ObjectExplorerCommands.CanDragNode(columnsFolder));
        Assert.True(ObjectExplorerCommands.NeedsLazyColumnsLoadForDrag(columnsFolder));
        Assert.Null(ObjectExplorerCommands.FormatDraggedNode(columnsFolder, prependSchema: true, surroundWithBrackets: true));

        var formatted = await ObjectExplorerCommands.FormatDraggedNodeAsync(
            columnsFolder, prependSchema: true, surroundWithBrackets: true, TestContext.Current.CancellationToken);
        Assert.Equal("[CustomerId], [Full Name], [Tag]]Code]", formatted);
    }

    [Fact]
    public async Task FormatDraggedNodeAsync_StoppedPartialColumnsFolder_LoadsAllColumnsFromConnection()
    {
        var connection = new StubDragConnection();
        var model = new ObjectExplorerModel();
        var root = model.ConnectServer(connection).Node;
        var table = await ExpandToTableAsync(model, root);
        await model.ExpandNodeAsync(table);
        var columnsFolder = table.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Columns);

        // Stop the tree load after the first of three columns arrives (OE-001 §7 partial list).
        connection.ColumnsTreeLoadGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var loadTask = model.ExpandNodeAsync(columnsFolder);
        Assert.Single(columnsFolder.Children);
        Assert.True(ObjectExplorerCommands.NeedsLazyColumnsLoadForDrag(columnsFolder));
        model.Stop(columnsFolder);
        await loadTask;

        Assert.True(columnsFolder.HasPartialLoad);
        Assert.Single(columnsFolder.Children);
        Assert.True(ObjectExplorerCommands.CanDragNode(columnsFolder));
        Assert.True(ObjectExplorerCommands.NeedsLazyColumnsLoadForDrag(columnsFolder));
        Assert.Null(ObjectExplorerCommands.FormatDraggedNode(columnsFolder, prependSchema: true, surroundWithBrackets: true));

        var formatted = await ObjectExplorerCommands.FormatDraggedNodeAsync(
            columnsFolder, prependSchema: true, surroundWithBrackets: true, TestContext.Current.CancellationToken);
        Assert.Equal("[CustomerId], [Full Name], [Tag]]Code]", formatted);
    }

    [Fact]
    public void CanDragNode_RejectsServerAndGenericFolders()
    {
        var model = new ObjectExplorerModel();
        var root = model.ConnectServer(new StubDragConnection()).Node;

        Assert.False(ObjectExplorerCommands.CanDragNode(null));
        Assert.False(ObjectExplorerCommands.CanDragNode(root));
        Assert.All(root.Children, folder => Assert.False(ObjectExplorerCommands.CanDragNode(folder)));
    }

    private static async Task<ObjectExplorerNode> CreateTableNodeAsync(string database, string schema, string name)
    {
        var connection = new StubDragConnection(database, schema, name);
        var model = new ObjectExplorerModel();
        var root = model.ConnectServer(connection).Node;
        return await ExpandToTableAsync(model, root);
    }

    private static async Task<ObjectExplorerNode> ExpandToTableAsync(ObjectExplorerModel model, ObjectExplorerNode root)
    {
        var dbs = root.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Databases);
        await model.ExpandNodeAsync(dbs);
        var db = dbs.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Database);
        await model.ExpandNodeAsync(db);
        var tables = db.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Tables);
        await model.ExpandNodeAsync(tables);
        return tables.Children.Single(child => child.Kind == ObjectExplorerNodeKind.Table);
    }

    private sealed class StubDragConnection(string database = "Sales", string schema = "dbo", string tableName = "Customers")
        : IObjectExplorerConnection
    {
        public ConnectionProfile Profile { get; } = new(Server: "srv01", Login: "sa");

        public ServerFacts Facts { get; } = new("srv01", "16.0.4135", "sa");

        public Task<ServerFacts> RefreshFactsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Facts);

        /// <summary>When set, the next Columns load emits only its first column, then waits on this gate.</summary>
        public TaskCompletionSource? ColumnsTreeLoadGate { get; set; }

        public Task LoadChildrenAsync(
            ObjectExplorerNode node,
            Action<ObjectExplorerNodeDescriptor> onChild,
            CancellationToken cancellationToken = default)
        {
            switch (node.FolderKind)
            {
                case ObjectExplorerFolderKind.Databases:
                    onChild(ObjectExplorerDatabases.CreateDatabaseNode(new DatabaseCatalogEntry(database, 5, "ONLINE", false, "MULTI_USER")));
                    break;
                case ObjectExplorerFolderKind.Database:
                    foreach (var folder in ObjectExplorerDatabases.CreateDatabaseChildFolders(database))
                        onChild(folder);
                    break;
                case ObjectExplorerFolderKind.Tables:
                    onChild(ObjectExplorerTablesAndViews.CreateTableNode(
                        database,
                        new TableCatalogEntry(schema, tableName, ObjectId: 101, IsMsShipped: false)));
                    break;
                case ObjectExplorerFolderKind.Table:
                    foreach (var folder in ObjectExplorerTablesAndViews.CreateTableChildFolders(database, schema, tableName, 101))
                        onChild(folder);
                    break;
                case ObjectExplorerFolderKind.Columns:
                    var columns = ObjectExplorerTableChildren.CreateColumns([
                        new ColumnCatalogEntry("CustomerId", 1, "int", null, 4, 10, 0, false, false, true, false, false),
                        new ColumnCatalogEntry("Full Name", 2, "nvarchar", null, 200, 0, 0, false, true, false, false, false),
                        new ColumnCatalogEntry("Tag]Code", 3, "varchar", null, 20, 0, 0, false, true, false, false, false)
                    ]).ToList();
                    if (ColumnsTreeLoadGate is { } gate)
                    {
                        ColumnsTreeLoadGate = null;
                        onChild(columns[0]);
                        return gate.Task.WaitAsync(cancellationToken);
                    }

                    foreach (var col in columns)
                        onChild(col);
                    break;
                case ObjectExplorerFolderKind.Indexes:
                    foreach (var index in ObjectExplorerTableChildren.CreateIndexes(
                        [new IndexCatalogEntry("IX_Customers_Name", 2, 2, "NONCLUSTERED", false, false, false, false)],
                        database, schema))
                        onChild(index);
                    break;
                case ObjectExplorerFolderKind.Keys:
                    foreach (var key in ObjectExplorerTableChildren.CreateNamedNodes([("PK_Customers", ObjectExplorerNodeKind.PrimaryKey)]))
                        onChild(key);
                    break;
                case ObjectExplorerFolderKind.Programmability:
                    foreach (var folder in ObjectExplorerProgrammability.CreateProgrammabilityChildFolders(database))
                        onChild(folder);
                    break;
                case ObjectExplorerFolderKind.StoredProcedures:
                    onChild(ObjectExplorerProgrammability.CreateStoredProcedureNode(
                        database,
                        new StoredProcedureCatalogEntry(schema, "GetCustomers", 201, IsMsShipped: false)));
                    break;
                case ObjectExplorerFolderKind.StoredProcedure:
                    foreach (var folder in ObjectExplorerProgrammability.CreateRoutineChildFolders(database, schema, "GetCustomers", 201))
                        onChild(folder);
                    break;
                case ObjectExplorerFolderKind.Parameters:
                    foreach (var param in ObjectExplorerProgrammability.CreateParameters(
                        [new ParameterCatalogEntry("@CustomerId", 1, "int", null, 4, 10, 0, false, false, false)],
                        ObjectExplorerFolderKind.StoredProcedure))
                        onChild(param);
                    break;
            }

            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
