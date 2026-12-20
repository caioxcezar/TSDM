using Tsdm.Core;
using Tsdm.Data;
using Tsdm.Scripting;
using Xunit;

namespace Tsdm.IntegrationTests;

/// <summary>OE-008 §9: the Object Explorer Details optional column queries run on every supported version
/// and return the values shown in the list.</summary>
[DatabaseAccessScan]
public class ObjectExplorerDetailsIntegrationTests
{
    private static async Task<ObjectExplorerSession> Open(int port)
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var profile = new ConnectionProfile(FormattableString.Invariant($"127.0.0.1,{port}"), "sa")
        {
            TrustServerCertificate = true
        };
        return await ObjectExplorerSession.OpenAsync(
            profile,
            token => SqlConnections.OpenAsync(profile, password!, token, pooled: true),
            token => SqlConnections.OpenAsync(profile, password!, token, pooled: false),
            TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task OE008_10_SearchesTheSelectedDatabaseCatalogIncludingSystemViews()
    {
        var token = TestContext.Current.CancellationToken;
        await using var session = await Open(15417);
        await using var query = await session.OpenQuerySessionAsync(token);
        var dbName = $"TsdmO44_{Guid.NewGuid():N}"[..20];

        try
        {
            await ExecuteOkAsync(query, $"CREATE DATABASE [{dbName}];");
            await ExecuteOkAsync(query, $"""
                USE [{dbName}];
                CREATE TABLE dbo.Customer (Id int NOT NULL);
                CREATE INDEX IX_Customer ON dbo.Customer (Id);
                EXEC(N'CREATE VIEW dbo.vCustomer AS SELECT Id FROM dbo.Customer;');
                CREATE TABLE dbo.[Customer[2026]]] (Id int);
                """);

            var rows = await SearchAsync(dbName, "dm_os%counters");
            var counter = Assert.Single(rows, row => row.Name == "dm_os_performance_counters");
            Assert.All(rows, row => Assert.Equal(dbName, row.Database));
            Assert.Equal(("sys", "V", true), (counter.Schema, counter.Type, counter.IsSystem));

            Assert.Equal("Customer", Assert.Single(await SearchAsync(dbName, "Customer")).Name);
            Assert.Equal("Customer[2026]", Assert.Single(await SearchAsync(dbName, "Customer[2026]")).Name);
            Assert.Empty(await SearchAsync(dbName, "Customer' OR 1=1 --"));
            Assert.Equal("Customer", Assert.Single(await SearchAsync(dbName, "IX_Customer")).ParentName);

            var serverResults = await SearchAsync(null, "dm_os%counters");
            Assert.Contains(serverResults, row => row.Database == dbName && row.Name == counter.Name);
            Assert.Contains(serverResults, row => row.Database == "master" && row.Name == counter.Name);
        }
        finally
        {
            SqlPools.ClearBeforeRollbackImmediate();
            await ExecuteOkAsync(query, $"USE [master]; ALTER DATABASE [{dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{dbName}];");
        }

        async Task<List<ObjectExplorerSearchResult>> SearchAsync(string? database, string pattern)
        {
            var results = new List<ObjectExplorerSearchResult>();
            await session.SearchDetailsAsync(database, pattern, results.Add, token);
            return results;
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task OE008_4_DetailsQueriesReturnOptionalColumnsForEveryFolderType(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var session = await Open(port);
        await using var query = await session.OpenQuerySessionAsync(token);
        var dbName = $"TsdmO41_{Guid.NewGuid():N}"[..20];

        try
        {
            await ExecuteOkAsync(query, $"CREATE DATABASE [{dbName}];");
            await ExecuteOkAsync(query, $"""
                USE [{dbName}];
                CREATE TABLE dbo.Customer (Id int NOT NULL CONSTRAINT PK_Customer PRIMARY KEY, Name nvarchar(50) NULL);
                CREATE INDEX IX_Customer_Name ON dbo.Customer (Name) WITH (FILLFACTOR = 80);
                INSERT INTO dbo.Customer (Id, Name) VALUES (1, N'a'), (2, N'b'), (3, N'c');
                CREATE TABLE dbo.Empty (Id int NOT NULL);
                EXEC(N'CREATE VIEW dbo.vCustomer AS SELECT Id FROM dbo.Customer;');
                EXEC(N'CREATE PROCEDURE dbo.GetCustomers WITH RECOMPILE AS SELECT Id FROM dbo.Customer;');
                EXEC(N'CREATE FUNCTION dbo.Twice (@x int) RETURNS int WITH SCHEMABINDING AS BEGIN RETURN @x * 2; END;');
                """);

            var model = new ObjectExplorerModel();
            var (root, _) = model.ConnectServer(session);
            var databases = Folder(root, ObjectExplorerFolderKind.Databases);
            await model.ExpandNodeAsync(databases);

            var databaseRows = await LoadAllAsync(session, databases, token);
            var database = Assert.Single(databaseRows, row => row.Name == dbName);
            Assert.Null(database.ObjectId);
            Assert.Equal("Full", database.Values["recoveryModel"]);
            Assert.Equal("sa", database.Values["owner"]);
            Assert.Equal("None", database.Values["containmentType"]);
            Assert.Equal("PRIMARY", database.Values["defaultFileGroup"]);
            Assert.True((decimal)database.Values["sizeMb"]! > 0);
            Assert.NotNull(database.Values["dataSpaceUsedKb"]);
            Assert.False((bool)database.Values["systemDatabase"]!);
            Assert.IsType<Guid>(database.Values["guid"]);
            Assert.True((bool)Assert.Single(databaseRows, row => row.Name == "master").Values["systemDatabase"]!);

            var userDb = Assert.Single(databases.Children, child => child.DatabaseName == dbName);
            await model.ExpandNodeAsync(userDb);

            var tables = Folder(userDb, ObjectExplorerFolderKind.Tables);
            await model.ExpandNodeAsync(tables);
            var tableRows = await LoadAllAsync(session, tables, token);
            var customerNode = Assert.Single(tables.Children, child => child.Text == "dbo.Customer");
            var customer = Assert.Single(tableRows, row => row.ObjectId == customerNode.ObjectId);
            Assert.Equal(3L, customer.Values[ObjectExplorerDetailsColumns.RowCount]);
            Assert.Equal("dbo", customer.Values["owner"]);
            Assert.Equal("PRIMARY", customer.Values["fileGroup"]);
            Assert.Equal("SchemaAndData", customer.Values["durability"]);
            Assert.Equal(0L, Assert.Single(tableRows, row => row.Name == "Empty").Values[ObjectExplorerDetailsColumns.RowCount]);

            var rowCountOnly = await session.LoadDetailsAsync(tables, [ObjectExplorerDetailsColumns.RowCount], token);
            Assert.Equal([ObjectExplorerDetailsColumns.RowCount],
                Assert.Single(rowCountOnly, row => row.Name == "Customer").Values.Keys);

            await model.ExpandNodeAsync(customerNode);
            var indexes = Folder(customerNode, ObjectExplorerFolderKind.Indexes);
            await model.ExpandNodeAsync(indexes);
            var indexRows = await LoadAllAsync(session, indexes, token);
            var primaryKey = Assert.Single(indexRows, row => row.Name == "PK_Customer");
            Assert.Equal("Clustered", primaryKey.Values["indexType"]);
            Assert.True((bool)primaryKey.Values["unique"]!);
            Assert.Equal(80, Assert.Single(indexRows, row => row.Name == "IX_Customer_Name").Values["fillFactor"]);

            var views = Folder(userDb, ObjectExplorerFolderKind.Views);
            await model.ExpandNodeAsync(views);
            var viewRows = await LoadAllAsync(session, views, token);
            Assert.False((bool)Assert.Single(viewRows, row => row.Name == "vCustomer").Values["encrypted"]!);

            var programmability = Folder(userDb, ObjectExplorerFolderKind.Programmability);
            await model.ExpandNodeAsync(programmability);
            var procedures = Folder(programmability, ObjectExplorerFolderKind.StoredProcedures);
            await model.ExpandNodeAsync(procedures);
            var procedureRows = await LoadAllAsync(session, procedures, token);
            Assert.True((bool)Assert.Single(procedureRows, row => row.Name == "GetCustomers").Values["recompile"]!);
            Assert.True((bool)Assert.Single(procedureRows, row => row.Name == "Twice").Values["schemaBound"]!);

            var security = Folder(userDb, ObjectExplorerFolderKind.DatabaseSecurity);
            await model.ExpandNodeAsync(security);
            var users = Folder(security, ObjectExplorerFolderKind.Users);
            await model.ExpandNodeAsync(users);
            var userRows = await LoadAllAsync(session, users, token);
            var dbo = Assert.Single(userRows, row => row.Name == "dbo");
            Assert.Equal("sa", dbo.Values["login"]);
            Assert.Equal("dbo", dbo.Values["defaultSchema"]);

            var serverSecurity = Folder(root, ObjectExplorerFolderKind.Security);
            await model.ExpandNodeAsync(serverSecurity);
            var logins = Folder(serverSecurity, ObjectExplorerFolderKind.Logins);
            await model.ExpandNodeAsync(logins);
            var loginRows = await LoadAllAsync(session, logins, token);
            var sa = Assert.Single(loginRows, row => row.Name == "sa");
            Assert.Equal("SqlLogin", sa.Values["loginType"]);
            Assert.Equal("NonNTLogin", sa.Values["windowsLoginAccessType"]);
            Assert.Equal("master", sa.Values["defaultDatabase"]);
        }
        finally
        {
            SqlPools.ClearBeforeRollbackImmediate();
            await query.ExecuteAsync(
                $"USE master; IF DB_ID(N'{dbName}') IS NOT NULL BEGIN ALTER DATABASE [{dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{dbName}]; END;",
                _ => { }, CancellationToken.None);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task OE008_6_MultiObjectScriptAsCreateGeneratesThreeTablesInSelectionOrderSeparatedByGo(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var session = await Open(port);
        await using var query = await session.OpenQuerySessionAsync(token);
        var dbName = $"TsdmO43_{Guid.NewGuid():N}"[..20];

        try
        {
            await ExecuteOkAsync(query, $"CREATE DATABASE [{dbName}];");
            await ExecuteOkAsync(query, $"""
                USE [{dbName}];
                CREATE TABLE dbo.Alpha (Id int NOT NULL PRIMARY KEY);
                CREATE TABLE dbo.Beta (Id int NOT NULL PRIMARY KEY, Label nvarchar(40) NULL);
                CREATE TABLE dbo.Gamma (Id int NOT NULL PRIMARY KEY, CreatedAt datetime2 NOT NULL);
                """);

            ScriptAsRequest[] requests =
            [
                new(ScriptAsObjectType.Table, dbName, "Gamma", "dbo"),
                new(ScriptAsObjectType.Table, dbName, "Alpha", "dbo"),
                new(ScriptAsObjectType.Table, dbName, "Beta", "dbo")
            ];

            var script = await ObjectExplorerScriptRunner.GenerateAsync(
                session.OpenScriptingConnectionAsync,
                requests,
                ScriptAsAction.Create,
                ScriptingSettings.Default,
                cancellationToken: token);

            var gammaIndex = script.IndexOf("CREATE TABLE [dbo].[Gamma]", StringComparison.Ordinal);
            var alphaIndex = script.IndexOf("CREATE TABLE [dbo].[Alpha]", StringComparison.Ordinal);
            var betaIndex = script.IndexOf("CREATE TABLE [dbo].[Beta]", StringComparison.Ordinal);

            Assert.True(gammaIndex >= 0, script);
            Assert.True(alphaIndex > gammaIndex, script);
            Assert.True(betaIndex > alphaIndex, script);
            Assert.Contains("\nGO\n", script, StringComparison.Ordinal);
            Assert.DoesNotContain("\nGO\nGO\n", script, StringComparison.Ordinal);
        }
        finally
        {
            SqlPools.ClearBeforeRollbackImmediate();
            await query.ExecuteAsync(
                $"USE master; IF DB_ID(N'{dbName}') IS NOT NULL BEGIN ALTER DATABASE [{dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{dbName}]; END;",
                _ => { }, CancellationToken.None);
        }
    }

    private static Task<IReadOnlyList<ObjectExplorerDetailsRow>> LoadAllAsync(
        ObjectExplorerSession session,
        ObjectExplorerNode folder,
        CancellationToken token)
    {
        var columns = ObjectExplorerDetailsColumns.For(ObjectExplorerDetailsColumns.ResolveFolderType(folder))
            .Select(column => column.Id)
            .Where(id => id != ObjectExplorerDetailsColumns.Name)
            .ToArray();
        return session.LoadDetailsAsync(folder, columns, token);
    }

    private static ObjectExplorerNode Folder(ObjectExplorerNode parent, ObjectExplorerFolderKind kind) =>
        Assert.Single(parent.Children, child => child.FolderKind == kind);

    private static async Task ExecuteOkAsync(IQuerySession session, string sql)
    {
        var result = await session.ExecuteAsync(sql, _ => { }, TestContext.Current.CancellationToken);
        Assert.Equal(BatchOutcome.Succeeded, result.Outcome);
    }
}
