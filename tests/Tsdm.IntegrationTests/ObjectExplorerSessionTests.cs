using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.IntegrationTests;

public class ObjectExplorerSessionTests
{
    private static async Task<ObjectExplorerSession> Open(int port, string? serverLabel = null, OutputLogStore? outputLog = null)
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var profile = new ConnectionProfile(serverLabel ?? FormattableString.Invariant($"127.0.0.1,{port}"), "sa")
        {
            TrustServerCertificate = true
        };
        var connectProfile = profile with { Server = FormattableString.Invariant($"127.0.0.1,{port}") };
        return await ObjectExplorerSession.OpenAsync(
            profile,
            token => SqlConnections.OpenAsync(connectProfile, password!, token, pooled: true),
            token => SqlConnections.OpenAsync(connectProfile, password!, token, pooled: false),
            TestContext.Current.CancellationToken,
            outputLog: outputLog);
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task O46_TreeQueriesLogEffectiveSqlAndNodePathsToObjectExplorerChannel(int port)
    {
        var directory = Directory.CreateTempSubdirectory("tsdm-o46-");
        try
        {
            var path = directory.FullName;
            var settings = new SettingsStore(new AppPaths(path, path, path, path), _ => { });
            var log = new OutputLogStore(settings);
            await using var session = await Open(port, "fixture", log);
            var model = new ObjectExplorerModel();
            var (root, _) = model.ConnectServer(session);
            AssertTrace("fixture", ObjectExplorerSession.SessionFactsSql);

            await model.RefreshNodeAsync(root);
            AssertTrace("fixture", ObjectExplorerSession.SessionFactsSql);

            var security = root.Children.Single(node => node.FolderKind == ObjectExplorerFolderKind.Security);
            await model.ExpandNodeAsync(security);
            Assert.Empty(log.GetEntries(OutputChannelIds.ObjectExplorer));

            var databases = root.Children.Single(node => node.FolderKind == ObjectExplorerFolderKind.Databases);
            await model.ExpandNodeAsync(databases);
            var databasesPath = root.BaseText + " / Databases";
            AssertTrace(databasesPath, "FROM sys.databases");

            var system = databases.Children.Single(node => node.FolderKind == ObjectExplorerFolderKind.SystemDatabases);
            await model.ExpandNodeAsync(system);
            var systemPath = databasesPath + " / System Databases";
            AssertTrace(systemPath, "FROM sys.databases");

            var tempdb = system.Children.Single(node => node.DatabaseName == "tempdb");
            await model.ExpandNodeAsync(tempdb);
            var databasePath = systemPath + " / tempdb";
            AssertTrace(databasePath, "SELECT HAS_DBACCESS(@name);", QueryStore.StateSql);

            var tables = tempdb.Children.Single(node => node.FolderKind == ObjectExplorerFolderKind.Tables);
            const string filterValue = "filter-value-for-o46";
            await model.ApplyFilterAsync(tables, ObjectExplorerFolderFilter.Create(
                [new(ObjectExplorerFilterProperty.Name, ObjectExplorerFilterOperator.Equals, filterValue)]));
            var sql = AssertTrace(databasePath + " / Tables", "USE [tempdb];");
            Assert.Contains("t.name = @filter_name_0", sql, StringComparison.Ordinal);
            Assert.DoesNotContain(filterValue, sql, StringComparison.Ordinal);

            settings.Set(SettingsStore.OutputWindowObjectExplorer, false);
            await model.RefreshNodeAsync(tables);
            Assert.True(tables.HasCompletedLoad);
            Assert.Empty(log.GetEntries(OutputChannelIds.ObjectExplorer));

            settings.Set(SettingsStore.OutputWindowObjectExplorer, true);
            await model.RefreshNodeAsync(root);
            AssertTrace("fixture", ObjectExplorerSession.SessionFactsSql);

            await using var query = await session.OpenQuerySessionAsync(TestContext.Current.CancellationToken);
            await ExecuteOkAsync(query, "SELECT 1;");
            Assert.Empty(log.GetEntries(OutputChannelIds.ObjectExplorer));
            Assert.Empty(log.GetEntries(OutputChannelIds.General));

            // One Begin/End pair per tree query, in order; a database expand also probes Query Store (OE-002 §7.4).
            string AssertTrace(string nodePath, params string[] expectedSql)
            {
                var entries = log.GetEntries(OutputChannelIds.ObjectExplorer);
                Assert.Equal(2 * expectedSql.Length, entries.Count);
                for (var i = 0; i < expectedSql.Length; i++)
                {
                    var begin = entries[2 * i].Text;
                    Assert.Matches(@"^\[\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}\.\d{3}Z\] Begin ", begin);
                    Assert.Contains($"Begin {nodePath}\n", begin, StringComparison.Ordinal);
                    Assert.Contains(expectedSql[i], begin, StringComparison.Ordinal);
                    Assert.Contains($"End {nodePath} (", entries[2 * i + 1].Text, StringComparison.Ordinal);
                    Assert.Matches(@"\(\d+(\.\d{1,3})? ms\)$", entries[2 * i + 1].Text);
                    Assert.False(entries[2 * i + 1].IsError);
                }
                var first = entries[0].Text;
                log.Clear(OutputChannelIds.ObjectExplorer);
                return first;
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData(15417, 14)]
    [InlineData(15422, 16)]
    [InlineData(15425, 17)]
    public async Task OE001_3_SessionReadsServerFactsAndFormatsRootLabel(int port, int expectedMajorVersion)
    {
        await using var session = await Open(port);
        var expectedServer = FormattableString.Invariant($"127.0.0.1,{port}");
        Assert.Equal(expectedServer, session.Facts.Server);
        Assert.Equal("sa", session.Facts.Login);
        Assert.Equal("master", session.Facts.Database);
        Assert.Equal(expectedMajorVersion, session.Facts.EngineMajorVersion);
        Assert.StartsWith(FormattableString.Invariant($"{expectedMajorVersion}."), session.Facts.ProductVersion, StringComparison.Ordinal);
        Assert.Equal(
            FormattableString.Invariant($"{expectedServer} (SQL Server {session.Facts.ProductVersion} - sa)"),
            session.Facts.FormatRootLabel());

        var refreshed = await session.RefreshFactsAsync(TestContext.Current.CancellationToken);
        Assert.Equal(session.Facts.ProductVersion, refreshed.ProductVersion);
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task DLG002_TaskSessionChecksAlterPermissionAndReadsDedicatedConnectionFacts(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var admin = await Open(port);
        await using var adminQuery = await admin.OpenQuerySessionAsync(token);
        var login = $"tsdm_task_{Guid.NewGuid():N}";
        var password = $"Tsdm!{Guid.NewGuid():N}";

        try
        {
            await ExecuteOkAsync(adminQuery,
                $"CREATE LOGIN [{login}] WITH PASSWORD = N'{password}', CHECK_POLICY = OFF;");
            var profile = new ConnectionProfile(admin.Facts.Server, login) { TrustServerCertificate = true };
            await using var limited = await ObjectExplorerSession.OpenAsync(profile,
                ct => SqlConnections.OpenAsync(profile, password, ct, pooled: true),
                ct => SqlConnections.OpenAsync(profile, password, ct), token);

            var editor = await admin.OpenTaskSessionAsync(CanAlterAsync, token);
            await using var editorConnection = editor.Connection;
            var viewer = await limited.OpenTaskSessionAsync(CanAlterAsync, token);
            await using var viewerConnection = viewer.Connection;

            Assert.True(editor.CanAlter);
            Assert.False(viewer.CanAlter);
            Assert.NotEqual(adminQuery.Spid, editor.Facts.Spid);
            // Refresh while viewerConnection is open so a concurrent pool clear cannot let SQL Server reuse limited.Facts.Spid.
            var refreshedLimited = await limited.RefreshFactsAsync(token);
            Assert.NotEqual(refreshedLimited.Spid, viewer.Facts.Spid);
            Assert.Equal(admin.Facts.Server, editor.Facts.Server);
            Assert.Equal(admin.Facts.ProductVersion, editor.Facts.Version);
            Assert.Equal(admin.Facts.Edition, editor.Facts.Edition);
            Assert.Equal("TRUE", editor.Facts.Encryption);
            Assert.Equal(login, viewer.Facts.Login);
            Assert.Equal("SQL", viewer.Facts.Authentication);
            Assert.False(string.IsNullOrEmpty(viewer.Facts.Collation));
            Assert.Null(viewer.Facts.Encryption);
        }
        finally
        {
            await adminQuery.ExecuteAsync($"IF SUSER_ID(N'{login}') IS NOT NULL DROP LOGIN [{login}];",
                _ => { }, CancellationToken.None);
        }

        static async Task<bool> CanAlterAsync(Microsoft.Data.SqlClient.SqlConnection connection, CancellationToken ct)
        {
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT HAS_PERMS_BY_NAME(NULL, NULL, 'ALTER ANY DATABASE');";
            return await command.ExecuteScalarAsync(ct) is 1;
        }
    }

    [Fact]
    public async Task OE001_4_TwoServerSessionsStayIndependentlyUsable()
    {
        await using var first = await Open(15417);
        await using var second = await Open(15422);

        Assert.Equal(14, first.Facts.EngineMajorVersion);
        Assert.Equal(16, second.Facts.EngineMajorVersion);

        await using var firstQuery = await first.OpenQuerySessionAsync(TestContext.Current.CancellationToken);
        await using var secondQuery = await second.OpenQuerySessionAsync(TestContext.Current.CancellationToken);

        Assert.Equal(14, firstQuery.EngineMajorVersion);
        Assert.Equal(16, secondQuery.EngineMajorVersion);

        var firstResult = await firstQuery.ExecuteAsync("SELECT 1;", _ => { }, TestContext.Current.CancellationToken);
        var secondResult = await secondQuery.ExecuteAsync("SELECT 2;", _ => { }, TestContext.Current.CancellationToken);
        Assert.Equal(BatchOutcome.Succeeded, firstResult.Outcome);
        Assert.Equal(BatchOutcome.Succeeded, secondResult.Outcome);
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task SH003_06_QuerySessionFromDatabaseNodeStartsInThatDatabase(int port)
    {
        await using var explorerSession = await Open(port);
        await using var defaultQuery = await explorerSession.OpenQuerySessionAsync(TestContext.Current.CancellationToken);
        Assert.Equal("master", defaultQuery.Database);

        await using var msdbQuery = await explorerSession.OpenQuerySessionAsync("msdb", TestContext.Current.CancellationToken);
        Assert.Equal("msdb", msdbQuery.Database);
        string? current = null;
        var result = await msdbQuery.ExecuteAsync("SELECT DB_NAME();", batchEvent =>
        {
            if (batchEvent is BatchEvent.Row row)
                current = row.Cells[0];
        }, TestContext.Current.CancellationToken);
        Assert.Equal(BatchOutcome.Succeeded, result.Outcome);
        Assert.Equal("msdb", current);

        // A sibling (New Query from that editor) keeps the database.
        await using var sibling = await msdbQuery.OpenSiblingAsync(TestContext.Current.CancellationToken);
        Assert.Equal("msdb", sibling.Database);
    }

    [Fact]
    public async Task OE001_9_DisconnectingObjectExplorerLeavesOpenQuerySessionsConnected()
    {
        var explorerSession = await Open(15417);
        await using var querySession = await explorerSession.OpenQuerySessionAsync(TestContext.Current.CancellationToken);

        await explorerSession.DisposeAsync();

        await Assert.ThrowsAsync<ObjectDisposedException>(() =>
            explorerSession.RefreshFactsAsync(TestContext.Current.CancellationToken));

        var result = await querySession.ExecuteAsync("SELECT @@SPID;", _ => { }, TestContext.Current.CancellationToken);
        Assert.Equal(BatchOutcome.Succeeded, result.Outcome);
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task OE001_5_ExpandingDatabasesRunsPooledQueryAndLoadsSystemDatabases(int port)
    {
        await using var session = await Open(port);
        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(session);
        var databases = root.Children[0];

        Assert.True(databases.ShowExpander);
        await model.ExpandNodeAsync(databases);

        Assert.True(databases.HasCompletedLoad);
        Assert.False(databases.IsLoading);
        Assert.False(model.CanStop);
        Assert.True(databases.Children.Count >= 2);
        Assert.Equal("System Databases", databases.Children[0].Text);
        Assert.Equal("Database Snapshots", databases.Children[1].Text);

        var systemDatabases = databases.Children[0];
        await model.ExpandNodeAsync(systemDatabases);
        Assert.Equal(["master", "model", "msdb", "tempdb"],
            systemDatabases.Children.Select(child => child.Text));
        Assert.All(systemDatabases.Children, child =>
            Assert.Equal(ObjectExplorerNodeKind.SystemDatabase, child.Kind));
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task OE002_3_4_9_10_DatabasesFolderShowsUserReadOnlyOfflineAndSnapshotStates(int port)
    {
        await using var session = await Open(port);
        await using var querySession = await session.OpenQuerySessionAsync(TestContext.Current.CancellationToken);

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var alphaDb = $"TsdmO03_Alpha_{suffix}";
        var zetaDb = $"TsdmO03_Zeta_{suffix}";
        var readOnlyDb = $"TsdmO03_ReadOnly_{suffix}";
        var offlineDb = $"TsdmO03_Offline_{suffix}";
        var snapshotDb = $"TsdmO03_Snap_{suffix}";

        try
        {
            await ExecuteOkAsync(querySession, $"CREATE DATABASE [{zetaDb}]; ALTER DATABASE [{zetaDb}] SET QUERY_STORE = OFF;");
            await ExecuteOkAsync(querySession, $"CREATE DATABASE [{alphaDb}]; ALTER DATABASE [{alphaDb}] SET QUERY_STORE = OFF;");
            SqlPools.ClearBeforeRollbackImmediate();
            await ExecuteOkAsync(querySession, $"CREATE DATABASE [{readOnlyDb}]; ALTER DATABASE [{readOnlyDb}] SET QUERY_STORE = OFF; ALTER DATABASE [{readOnlyDb}] SET READ_ONLY WITH ROLLBACK IMMEDIATE;");
            SqlPools.ClearBeforeRollbackImmediate();
            await ExecuteOkAsync(querySession, $"CREATE DATABASE [{offlineDb}]; ALTER DATABASE [{offlineDb}] SET OFFLINE WITH ROLLBACK IMMEDIATE;");

            var snapshotSql = $"""
                DECLARE @logical sysname, @dir nvarchar(4000);
                SELECT TOP (1) @logical = name FROM sys.master_files WHERE database_id = DB_ID(N'{alphaDb}') AND type = 0;
                SET @dir = CONVERT(nvarchar(4000), SERVERPROPERTY('InstanceDefaultDataPath'));
                DECLARE @sql nvarchar(max) = N'CREATE DATABASE ' + QUOTENAME(N'{snapshotDb}')
                    + N' ON (NAME = ' + QUOTENAME(@logical) + N', FILENAME = N''' + @dir + N'{snapshotDb}.ss'') AS SNAPSHOT OF '
                    + QUOTENAME(N'{alphaDb}') + N';';
                EXEC(@sql);
                """;
            await ExecuteOkAsync(querySession, snapshotSql);

            var model = new ObjectExplorerModel();
            var (root, _) = model.ConnectServer(session);
            var databases = root.Children[0];
            await model.ExpandNodeAsync(databases);

            // OE-002 #3: System Databases and Database Snapshots come first, then user databases A-Z.
            Assert.Equal("System Databases", databases.Children[0].Text);
            Assert.Equal("Database Snapshots", databases.Children[1].Text);
            var userTexts = databases.Children.Skip(2).Select(child => child.Text).ToArray();
            Assert.Equal(userTexts.OrderBy(text => text, StringComparer.OrdinalIgnoreCase), userTexts);
            Assert.DoesNotContain(databases.Children, child => child.DatabaseName == snapshotDb);
            Assert.DoesNotContain(databases.Children, child => child.DatabaseName == "master");

            // OE-002 #4: User database shows Tables, Views, Synonyms, Programmability, Storage, Security in order.
            var alphaNode = Assert.Single(databases.Children, child => child.DatabaseName == alphaDb);
            Assert.Equal(alphaDb, alphaNode.Text);
            Assert.Equal(ObjectExplorerNodeKind.Database, alphaNode.Kind);
            await model.ExpandNodeAsync(alphaNode);
            Assert.Equal(
                ["Tables", "Views", "Synonyms", "Programmability", "Storage", "Security"],
                alphaNode.Children.Select(child => child.Text));

            // OE-002 #9: Offline database shows (Offline) and cannot be expanded.
            var offlineNode = Assert.Single(databases.Children, child => child.DatabaseName == offlineDb);
            Assert.Equal($"{offlineDb} (Offline)", offlineNode.Text);
            Assert.Equal(ObjectExplorerNodeKind.OfflineDatabase, offlineNode.Kind);
            Assert.False(offlineNode.ShowExpander);
            await model.ExpandNodeAsync(offlineNode);
            Assert.False(offlineNode.IsExpanded);
            Assert.Empty(offlineNode.Children);

            // OE-002 #10: Read-only database shows (Read-Only) and expands to the 6 folders.
            var readOnlyNode = Assert.Single(databases.Children, child => child.DatabaseName == readOnlyDb);
            Assert.Equal($"{readOnlyDb} (Read-Only)", readOnlyNode.Text);
            Assert.Equal(ObjectExplorerNodeKind.ReadOnlyDatabase, readOnlyNode.Kind);
            Assert.True(readOnlyNode.ShowExpander);
            await model.ExpandNodeAsync(readOnlyNode);
            Assert.Equal(
                ["Tables", "Views", "Synonyms", "Programmability", "Storage", "Security"],
                readOnlyNode.Children.Select(child => child.Text));

            // Database Snapshots lists snapshots with DatabaseSnapshot icon and no (Read-Only) suffix.
            var snapshotsFolder = databases.Children[1];
            await model.ExpandNodeAsync(snapshotsFolder);
            var snapshotNode = Assert.Single(snapshotsFolder.Children, child => child.DatabaseName == snapshotDb);
            Assert.Equal(snapshotDb, snapshotNode.Text);
            Assert.Equal(ObjectExplorerNodeKind.DatabaseSnapshot, snapshotNode.Kind);
            await model.ExpandNodeAsync(snapshotNode);
            Assert.Equal(
                ["Tables", "Views", "Synonyms", "Programmability", "Storage", "Security"],
                snapshotNode.Children.Select(child => child.Text));
        }
        finally
        {
            await DropDatabaseQuietlyAsync(querySession, snapshotDb);
            await DropDatabaseQuietlyAsync(querySession, offlineDb, bringOnlineFirst: true);
            await DropDatabaseQuietlyAsync(querySession, readOnlyDb);
            await DropDatabaseQuietlyAsync(querySession, alphaDb);
            await DropDatabaseQuietlyAsync(querySession, zetaDb);
        }
    }

    [Fact]
    public async Task OE002_InaccessibleDatabaseFailsWithAccessibleMessageAndStaysCollapsed()
    {
        await using var adminSession = await Open(15417);
        await using var adminQuery = await adminSession.OpenQuerySessionAsync(TestContext.Current.CancellationToken);

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var dbName = $"TsdmO03_Private_{suffix}";
        var loginName = $"tsdm_o03_ro_{suffix}";
        var loginPassword = $"Tsdm!{Guid.NewGuid():N}";

        try
        {
            await ExecuteOkAsync(adminQuery, $"CREATE DATABASE [{dbName}];");
            await ExecuteOkAsync(adminQuery, $"CREATE LOGIN [{loginName}] WITH PASSWORD = N'{loginPassword}', CHECK_POLICY = OFF;");

            var limitedProfile = new ConnectionProfile("127.0.0.1,15417", loginName)
            {
                TrustServerCertificate = true
            };
            await using var limitedSession = await ObjectExplorerSession.OpenAsync(
                limitedProfile,
                token => SqlConnections.OpenAsync(limitedProfile, loginPassword, token, pooled: true),
                token => SqlConnections.OpenAsync(limitedProfile, loginPassword, token, pooled: false),
                TestContext.Current.CancellationToken);

            var failures = new List<(ObjectExplorerNode Node, Exception Error)>();
            var model = new ObjectExplorerModel();
            model.LoadFailed += (node, error) => failures.Add((node, error));

            var (root, _) = model.ConnectServer(limitedSession);
            var databases = root.Children[0];
            await model.ExpandNodeAsync(databases);

            var privateDb = Assert.Single(databases.Children, child => child.DatabaseName == dbName);
            Assert.True(privateDb.ShowExpander);

            await model.ExpandNodeAsync(privateDb);
            var failure = Assert.Single(failures);
            Assert.Same(privateDb, failure.Node);
            Assert.Equal($"The database {dbName} is not accessible.", failure.Error.Message);
            Assert.False(privateDb.IsExpanded);
            Assert.Empty(privateDb.Children);
        }
        finally
        {
            await adminQuery.ExecuteAsync(
                $"IF SUSER_ID(N'{loginName}') IS NOT NULL DROP LOGIN [{loginName}];",
                _ => { },
                CancellationToken.None);
            await DropDatabaseQuietlyAsync(adminQuery, dbName);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task OE002_8_12_TablesAndViewsFoldersLoadFromSqlServerAndSeparateSystemObjects(int port)
    {
        await using var session = await Open(port);
        await using var querySession = await session.OpenQuerySessionAsync(TestContext.Current.CancellationToken);

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var dbName = $"TsdmO04_Db]_{suffix}";

        try
        {
            var quotedDb = $"[TsdmO04_Db]]_{suffix}]";
            await ExecuteOkAsync(querySession, $"CREATE DATABASE {quotedDb};");
            await ExecuteOkAsync(querySession, $"""
                USE {quotedDb};
                EXEC(N'CREATE SCHEMA [Sales];');
                CREATE TABLE dbo.ZetaTable (Id int NOT NULL PRIMARY KEY);
                CREATE TABLE [Sales].AlphaTable (Id int NOT NULL PRIMARY KEY);
                CREATE TABLE dbo.beta_table (Id int NOT NULL PRIMARY KEY);
                CREATE TABLE dbo.TemporalOrders (
                    OrderId int NOT NULL PRIMARY KEY,
                    Total money NOT NULL,
                    ValidFrom datetime2 GENERATED ALWAYS AS ROW START NOT NULL,
                    ValidTo datetime2 GENERATED ALWAYS AS ROW END NOT NULL,
                    PERIOD FOR SYSTEM_TIME (ValidFrom, ValidTo)
                ) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = dbo.TemporalOrdersHistory));
                CREATE TABLE dbo.PersonNode (PersonId int NOT NULL) AS NODE;
                CREATE TABLE dbo.FollowsEdge AS EDGE;
                CREATE TABLE dbo.MarkedSystemTable (Id int NOT NULL);
                EXEC sys.sp_MS_marksystemobject N'dbo.MarkedSystemTable';
                EXEC(N'CREATE VIEW dbo.vOrders AS SELECT Id FROM dbo.ZetaTable;');
                EXEC(N'CREATE VIEW [Sales].vAlpha AS SELECT Id FROM [Sales].AlphaTable;');
                """);

            var model = new ObjectExplorerModel();
            var (root, _) = model.ConnectServer(session);
            var databases = root.Children[0];
            await model.ExpandNodeAsync(databases);

            // Check master System Tables & System Views first (real SQL Server system tables like dbo.spt_monitor).
            var systemDatabases = databases.Children[0];
            await model.ExpandNodeAsync(systemDatabases);
            var master = Assert.Single(systemDatabases.Children, child => child.DatabaseName == "master");
            await model.ExpandNodeAsync(master);

            var masterTables = master.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Tables);
            await model.ExpandNodeAsync(masterTables);
            Assert.Equal(
                ["System Tables", "FileTables", "External Tables", "Graph Tables"],
                masterTables.Children.Take(4).Select(child => child.Text));
            Assert.DoesNotContain(masterTables.Children.Skip(4), child => child.Text == "dbo.spt_monitor");

            var masterSystemTables = masterTables.Children[0];
            await model.ExpandNodeAsync(masterSystemTables);
            Assert.Contains(masterSystemTables.Children, child => child.Text == "dbo.spt_monitor" && child.Kind == ObjectExplorerNodeKind.SystemTable);

            var masterViews = master.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Views);
            await model.ExpandNodeAsync(masterViews);
            Assert.Equal("System Views", masterViews.Children[0].Text);
            Assert.DoesNotContain(masterViews.Children.Skip(1), child => child.Text == "dbo.spt_values");
            Assert.DoesNotContain(masterViews.Children.Skip(1), child => child.Text == "sys.tables");

            var masterSystemViews = masterViews.Children[0];
            await model.ExpandNodeAsync(masterSystemViews);
            Assert.Contains(masterSystemViews.Children, child => child.Text == "sys.tables");
            Assert.Contains(masterSystemViews.Children, child => child.Text == "INFORMATION_SCHEMA.TABLES");
            Assert.Contains(masterSystemViews.Children, child => child.Text == "dbo.spt_values");

            // Now inspect the newly created user database (including ']' in database name to verify quoting).
            var userDb = Assert.Single(databases.Children, child => child.DatabaseName == dbName);
            await model.ExpandNodeAsync(userDb);

            // OE-002 #12: Tables shows System Tables, FileTables, External Tables, Graph Tables before user tables.
            var tablesFolder = userDb.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Tables);
            await model.ExpandNodeAsync(tablesFolder);
            Assert.Equal(
                ["System Tables", "FileTables", "External Tables", "Graph Tables"],
                tablesFolder.Children.Take(4).Select(child => child.Text));

            var userTableNames = tablesFolder.Children.Skip(4).Select(child => child.Text).ToArray();
            Assert.Equal(
                ["dbo.beta_table", "dbo.TemporalOrders", "dbo.TemporalOrdersHistory", "dbo.ZetaTable", "Sales.AlphaTable"],
                userTableNames);

            var temporalNode = tablesFolder.Children.Single(child => child.Text == "dbo.TemporalOrders");
            Assert.Equal(ObjectExplorerNodeKind.TemporalTable, temporalNode.Kind);
            await model.ExpandNodeAsync(temporalNode);
            Assert.Equal(
                ["Columns", "Keys", "Constraints", "Triggers", "Indexes", "Statistics"],
                temporalNode.Children.Select(child => child.Text));

            // OE-002 #8: System tables appear only under System Tables.
            Assert.DoesNotContain(userTableNames, name => name == "dbo.MarkedSystemTable");
            var systemTables = tablesFolder.Children[0];
            await model.ExpandNodeAsync(systemTables);
            var markedSystem = Assert.Single(systemTables.Children, child => child.Text == "dbo.MarkedSystemTable");
            Assert.Equal(ObjectExplorerNodeKind.SystemTable, markedSystem.Kind);

            // Graph Tables contains the node and edge tables, not user tables.
            Assert.DoesNotContain(userTableNames, name => name is "dbo.PersonNode" or "dbo.FollowsEdge");
            var graphTables = tablesFolder.Children[3];
            await model.ExpandNodeAsync(graphTables);
            Assert.Equal(["dbo.FollowsEdge", "dbo.PersonNode"],
                graphTables.Children.Select(child => child.Text));
            Assert.All(graphTables.Children, child => Assert.Equal(ObjectExplorerNodeKind.GraphTable, child.Kind));

            // Empty FileTables / External Tables folders complete cleanly and hide their expander.
            var fileTables = tablesFolder.Children[1];
            await model.ExpandNodeAsync(fileTables);
            Assert.Empty(fileTables.Children);
            Assert.False(fileTables.ShowExpander);

            var externalTables = tablesFolder.Children[2];
            await model.ExpandNodeAsync(externalTables);
            Assert.Empty(externalTables.Children);
            Assert.False(externalTables.ShowExpander);

            // Views shows System Views first, then user views A-Z; system views appear only under System Views.
            var viewsFolder = userDb.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Views);
            await model.ExpandNodeAsync(viewsFolder);
            Assert.Equal(["System Views", "dbo.vOrders", "Sales.vAlpha"],
                viewsFolder.Children.Select(child => child.Text));

            var userView = viewsFolder.Children[1];
            Assert.Equal(ObjectExplorerNodeKind.View, userView.Kind);
            await model.ExpandNodeAsync(userView);
            Assert.Equal(["Columns", "Triggers", "Indexes", "Statistics"],
                userView.Children.Select(child => child.Text));

            var systemViews = viewsFolder.Children[0];
            await model.ExpandNodeAsync(systemViews);
            Assert.Contains(systemViews.Children, child => child.Text == "sys.tables");
            Assert.Contains(systemViews.Children, child => child.Text == "INFORMATION_SCHEMA.VIEWS");
            Assert.DoesNotContain(systemViews.Children, child => child.Text == "dbo.vOrders");
        }
        finally
        {
            await DropDatabaseQuietlyAsync(querySession, dbName);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task OE002_6_7_TableChildrenShowColumnLabelsInOrdinalOrderAndListConstraints(int port)
    {
        await using var session = await Open(port);
        await using var query = await session.OpenQuerySessionAsync(TestContext.Current.CancellationToken);
        var database = $"TsdmO05_{Guid.NewGuid():N}";

        try
        {
            await ExecuteOkAsync(query, $"CREATE DATABASE [{database}];");
            await ExecuteOkAsync(query, $"""
                USE [{database}];
                CREATE TABLE dbo.Parent (Id int PRIMARY KEY);
                CREATE TABLE dbo.Example (
                    ZId int NOT NULL CONSTRAINT PK_Example PRIMARY KEY
                                     CONSTRAINT FK_Example_Parent REFERENCES dbo.Parent(Id),
                    AName nvarchar(50) NULL CONSTRAINT UQ_Example UNIQUE,
                    MRate decimal(9,4) NOT NULL CONSTRAINT DF_Example_Rate DEFAULT (0)
                                               CONSTRAINT CK_Example_Rate CHECK (MRate >= 0),
                    Notes nvarchar(max) NULL,
                    CreatedAt datetime2(7) NULL
                );
                """);

            var model = new ObjectExplorerModel();
            var (root, _) = model.ConnectServer(session);
            var databases = root.Children[0];
            await model.ExpandNodeAsync(databases);
            var target = Assert.Single(databases.Children, child => child.DatabaseName == database);
            await model.ExpandNodeAsync(target);
            var tables = Assert.Single(target.Children, child => child.FolderKind == ObjectExplorerFolderKind.Tables);
            await model.ExpandNodeAsync(tables);
            var table = Assert.Single(tables.Children, child => child.Text == "dbo.Example");
            await model.ExpandNodeAsync(table);
            var columns = table.Children[0];
            var keys = table.Children[1];
            var constraints = table.Children[2];
            Assert.False(columns.HasCompletedLoad);

            await model.ExpandNodeAsync(columns);
            Assert.Equal(
                ["ZId (PK, FK, int, not null)", "AName (nvarchar(50), null)", "MRate (decimal(9,4), not null)",
                    "Notes (nvarchar(max), null)", "CreatedAt (datetime2(7), null)"],
                columns.Children.Select(child => child.Text));
            Assert.Equal(ObjectExplorerNodeKind.PrimaryKeyColumn, columns.Children[0].Kind);

            await model.ExpandNodeAsync(keys);
            Assert.Equal(
                [("FK_Example_Parent", ObjectExplorerNodeKind.ForeignKey),
                    ("PK_Example", ObjectExplorerNodeKind.PrimaryKey), ("UQ_Example", ObjectExplorerNodeKind.UniqueKey)],
                keys.Children.Select(child => (child.Text, child.Kind)));

            await model.ExpandNodeAsync(constraints);
            Assert.Equal(
                [("CK_Example_Rate", ObjectExplorerNodeKind.CheckConstraint),
                    ("DF_Example_Rate", ObjectExplorerNodeKind.DefaultConstraint)],
                constraints.Children.Select(child => (child.Text, child.Kind)));

            var parent = Assert.Single(tables.Children, child => child.Text == "dbo.Parent");
            await model.ExpandNodeAsync(parent);
            await model.ExpandNodeAsync(parent.Children[0]);
            Assert.Equal("Id (PK, int, not null)", Assert.Single(parent.Children[0].Children).Text);
            await model.ExpandNodeAsync(parent.Children[2]);
            Assert.False(parent.Children[2].ShowExpander);
        }
        finally
        {
            await query.ExecuteAsync("USE [master];", _ => { }, CancellationToken.None);
            await DropDatabaseQuietlyAsync(query, database);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task OE002_5_TableChildrenLoadTriggersIndexesAndStatisticsFromSqlServer(int port)
    {
        await using var session = await Open(port);
        await using var query = await session.OpenQuerySessionAsync(TestContext.Current.CancellationToken);
        var database = $"TsdmO06_{Guid.NewGuid():N}";

        try
        {
            await ExecuteOkAsync(query, $"CREATE DATABASE [{database}];");
            await ExecuteOkAsync(query, $"""
                USE [{database}];
                CREATE TABLE dbo.Orders (
                    OrderId int NOT NULL CONSTRAINT PK_Orders PRIMARY KEY CLUSTERED,
                    OrderNumber nvarchar(20) NOT NULL CONSTRAINT UQ_Orders_Number UNIQUE NONCLUSTERED,
                    CustomerId int NOT NULL,
                    Total money NOT NULL
                );
                CREATE NONCLUSTERED INDEX IX_Orders_CustomerId ON dbo.Orders (CustomerId);
                CREATE NONCLUSTERED INDEX IX_Orders_Disabled ON dbo.Orders (Total);
                ALTER INDEX IX_Orders_Disabled ON dbo.Orders DISABLE;
                CREATE NONCLUSTERED INDEX IX_Orders_Hypothetical ON dbo.Orders (CustomerId, Total) WITH (STATISTICS_ONLY = -1);
                CREATE STATISTICS ST_Orders_Total ON dbo.Orders (Total);
                EXEC(N'CREATE TRIGGER dbo.TR_Orders_Insert ON dbo.Orders AFTER INSERT AS BEGIN SET NOCOUNT ON; END;');
                EXEC(N'CREATE TRIGGER dbo.TR_Orders_Disabled ON dbo.Orders AFTER UPDATE AS BEGIN SET NOCOUNT ON; END;');
                DISABLE TRIGGER dbo.TR_Orders_Disabled ON dbo.Orders;
                CREATE TABLE dbo.HeapNoExtras (Value int NULL);
                """);

            var model = new ObjectExplorerModel();
            var (root, _) = model.ConnectServer(session);
            var databases = root.Children[0];
            await model.ExpandNodeAsync(databases);
            var target = Assert.Single(databases.Children, child => child.DatabaseName == database);
            await model.ExpandNodeAsync(target);
            var tables = Assert.Single(target.Children, child => child.FolderKind == ObjectExplorerFolderKind.Tables);
            await model.ExpandNodeAsync(tables);

            var orders = Assert.Single(tables.Children, child => child.Text == "dbo.Orders");
            await model.ExpandNodeAsync(orders);
            Assert.Equal(
                ["Columns", "Keys", "Constraints", "Triggers", "Indexes", "Statistics"],
                orders.Children.Select(child => child.Text));

            var triggers = orders.Children[3];
            await model.ExpandNodeAsync(triggers);
            Assert.Equal(
                [
                    ("TR_Orders_Disabled", ObjectExplorerNodeKind.DisabledTrigger),
                    ("TR_Orders_Insert", ObjectExplorerNodeKind.Trigger)
                ],
                triggers.Children.Select(child => (child.Text, child.Kind)));
            Assert.All(triggers.Children, child => Assert.Equal(database, child.DatabaseName));

            var indexes = orders.Children[4];
            await model.ExpandNodeAsync(indexes);
            Assert.Equal(
                [
                    ("IX_Orders_CustomerId (Non-Unique, Non-Clustered)", ObjectExplorerNodeKind.Index),
                    ("IX_Orders_Disabled (Non-Unique, Non-Clustered)", ObjectExplorerNodeKind.DisabledIndex),
                    ("PK_Orders (Clustered)", ObjectExplorerNodeKind.ClusteredIndex),
                    ("UQ_Orders_Number (Unique, Non-Clustered)", ObjectExplorerNodeKind.Index)
                ],
                indexes.Children.Select(child => (child.Text, child.Kind)));
            Assert.DoesNotContain(indexes.Children, child => child.ObjectName == "IX_Orders_Hypothetical");

            var statistics = orders.Children[5];
            await model.ExpandNodeAsync(statistics);
            var statNames = statistics.Children.Select(child => child.Text).ToArray();
            Assert.Equal(statNames.OrderBy(name => name, StringComparer.OrdinalIgnoreCase), statNames);
            Assert.Contains("PK_Orders", statNames);
            Assert.Contains("UQ_Orders_Number", statNames);
            Assert.Contains("IX_Orders_CustomerId", statNames);
            Assert.Contains("ST_Orders_Total", statNames);
            Assert.All(statistics.Children, child => Assert.Equal(ObjectExplorerNodeKind.Statistics, child.Kind));

            // O-15: index statistics are flagged so their Script and Delete rows are disabled (OE-004 §6.6).
            foreach (var indexStat in new[] { "PK_Orders", "UQ_Orders_Number", "IX_Orders_CustomerId" })
                Assert.True(Assert.Single(statistics.Children, child => child.Text == indexStat).IsIndexStatistic);
            var columnStat = Assert.Single(statistics.Children, child => child.Text == "ST_Orders_Total");
            Assert.False(columnStat.IsIndexStatistic);
            var pkStatMenu = ObjectExplorerContextMenuBuilder.Build(Assert.Single(statistics.Children, child => child.Text == "PK_Orders"));
            Assert.False(Assert.Single(pkStatMenu, item => item.Name == "ObjectExplorerDelete").IsEnabled);
            Assert.True(Assert.Single(ObjectExplorerContextMenuBuilder.Build(columnStat), item => item.Name == "ObjectExplorerDelete").IsEnabled);

            // Heap with no triggers and no indexes hides the expander on empty Triggers and Indexes folders.
            var heap = Assert.Single(tables.Children, child => child.Text == "dbo.HeapNoExtras");
            await model.ExpandNodeAsync(heap);
            await model.ExpandNodeAsync(heap.Children[3]);
            Assert.Empty(heap.Children[3].Children);
            Assert.False(heap.Children[3].ShowExpander);
            await model.ExpandNodeAsync(heap.Children[4]);
            Assert.Empty(heap.Children[4].Children);
            Assert.False(heap.Children[4].ShowExpander);
        }
        finally
        {
            await query.ExecuteAsync("USE [master];", _ => { }, CancellationToken.None);
            await DropDatabaseQuietlyAsync(query, database);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task O20_IndexAndTriggerMaintenanceExecutesInTargetDatabaseAndRefreshesNodes(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var session = await Open(port);
        await using var query = await session.OpenQuerySessionAsync(token);
        var database = $"TsdmO20_{Guid.NewGuid():N}";

        try
        {
            await ExecuteOkAsync(query, $"CREATE DATABASE [{database}];");
            await ExecuteOkAsync(query, $"""
                USE [{database}];
                EXEC(N'CREATE SCHEMA [sales]]ops];');
                CREATE TABLE [sales]]ops].[Order]]History] (Id int NOT NULL, Total int NOT NULL);
                CREATE INDEX [ALL] ON [sales]]ops].[Order]]History] (Id);
                CREATE INDEX [IX_Total] ON [sales]]ops].[Order]]History] (Total);
                EXEC(N'CREATE TRIGGER [sales]]ops].[TR]]Orders] ON [sales]]ops].[Order]]History]
                    AFTER INSERT AS BEGIN SET NOCOUNT ON; END;');
                """);

            var model = new ObjectExplorerModel();
            var (root, _) = model.ConnectServer(session);
            var databases = root.Children[0];
            await model.ExpandNodeAsync(databases);
            var db = Assert.Single(databases.Children, node => node.DatabaseName == database);
            await model.ExpandNodeAsync(db);
            var tables = Assert.Single(db.Children, node => node.FolderKind == ObjectExplorerFolderKind.Tables);
            await model.ExpandNodeAsync(tables);
            var table = Assert.Single(tables.Children, node => node.ObjectName == "Order]History");
            await model.ExpandNodeAsync(table);
            var indexes = Assert.Single(table.Children, node => node.FolderKind == ObjectExplorerFolderKind.Indexes);
            var triggers = Assert.Single(table.Children, node => node.FolderKind == ObjectExplorerFolderKind.Triggers);
            await model.ExpandNodeAsync(indexes);
            await model.ExpandNodeAsync(triggers);

            ObjectExplorerNode FirstIndex() => Assert.Single(indexes.Children, node => node.ObjectName == "ALL");
            await model.MaintainObjectAsync(FirstIndex(), ObjectExplorerMaintenanceAction.ReorganizeIndex, cancellationToken: token);
            await model.MaintainObjectAsync(FirstIndex(), ObjectExplorerMaintenanceAction.DisableIndex, cancellationToken: token);
            Assert.Equal(ObjectExplorerNodeKind.DisabledIndex, FirstIndex().Kind);
            Assert.Equal(ObjectExplorerNodeKind.Index, Assert.Single(indexes.Children, node => node.ObjectName == "IX_Total").Kind);
            await model.MaintainObjectAsync(FirstIndex(), ObjectExplorerMaintenanceAction.RebuildIndex, cancellationToken: token);
            Assert.Equal(ObjectExplorerNodeKind.Index, FirstIndex().Kind);

            await model.MaintainObjectAsync(indexes, ObjectExplorerMaintenanceAction.ReorganizeIndex, allIndexes: true, cancellationToken: token);
            await model.MaintainObjectAsync(indexes, ObjectExplorerMaintenanceAction.DisableIndex, allIndexes: true, cancellationToken: token);
            Assert.Equal(2, indexes.Children.Count);
            Assert.All(indexes.Children, node => Assert.Equal(ObjectExplorerNodeKind.DisabledIndex, node.Kind));
            await model.MaintainObjectAsync(indexes, ObjectExplorerMaintenanceAction.RebuildIndex, allIndexes: true, cancellationToken: token);
            Assert.Equal(2, indexes.Children.Count);
            Assert.All(indexes.Children, node => Assert.Equal(ObjectExplorerNodeKind.Index, node.Kind));

            await model.MaintainObjectAsync(Assert.Single(triggers.Children), ObjectExplorerMaintenanceAction.DisableTrigger, cancellationToken: token);
            Assert.Equal(ObjectExplorerNodeKind.DisabledTrigger, Assert.Single(triggers.Children).Kind);
            await model.MaintainObjectAsync(Assert.Single(triggers.Children), ObjectExplorerMaintenanceAction.EnableTrigger, cancellationToken: token);
            Assert.Equal(ObjectExplorerNodeKind.Trigger, Assert.Single(triggers.Children).Kind);
        }
        finally
        {
            await query.ExecuteAsync("USE [master];", _ => { }, CancellationToken.None);
            await DropDatabaseQuietlyAsync(query, database);
        }
    }

    private static async Task ExecuteOkAsync(IQuerySession session, string sql)
    {
        var result = await session.ExecuteAsync(sql, _ => { }, TestContext.Current.CancellationToken);
        Assert.Equal(BatchOutcome.Succeeded, result.Outcome);
    }

    private static async Task DropDatabaseQuietlyAsync(IQuerySession session, string dbName, bool bringOnlineFirst = false)
    {
        var escapedLiteral = dbName.Replace("'", "''", StringComparison.Ordinal);
        var quotedIdentifier = "[" + dbName.Replace("]", "]]", StringComparison.Ordinal) + "]";
        var onlineClause = bringOnlineFirst
            ? $"IF EXISTS (SELECT 1 FROM sys.databases WHERE name = N'{escapedLiteral}' AND state_desc = N'OFFLINE') ALTER DATABASE {quotedIdentifier} SET ONLINE;"
            : string.Empty;
        await session.ExecuteAsync("USE [master];", _ => { }, CancellationToken.None);
        SqlPools.ClearBeforeRollbackImmediate();
        var sql = $"""
            IF DB_ID(N'{escapedLiteral}') IS NOT NULL
            BEGIN
                {onlineClause}
                IF EXISTS (SELECT 1 FROM sys.databases WHERE name = N'{escapedLiteral}' AND source_database_id IS NULL)
                    ALTER DATABASE {quotedIdentifier} SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                DROP DATABASE {quotedIdentifier};
            END;
            """;
        await session.ExecuteAsync(sql, _ => { }, CancellationToken.None);
    }

    [Fact]
    public async Task OE001_6_StopDuringLongStreamQueryCancelsServerQueryAndLeavesPartialRows()
    {
        await using var session = await Open(15417);
        var firstRowDelivered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var received = new List<string>();
        using var cts = new CancellationTokenSource();

        // Flush the first rows across the TDS packet buffer, then wait until canceled so Stop cancels an active server query.
        var streamTask = session.StreamQueryAsync(
            """
            SELECT TOP (2) name FROM sys.databases ORDER BY name;
            RAISERROR(N'', 0, 1) WITH NOWAIT;
            WAITFOR DELAY '00:00:30';
            SELECT name FROM sys.databases;
            """,
            reader =>
            {
                var name = reader.GetString(0);
                return new ObjectExplorerNodeDescriptor($"Database:{name}", name, ObjectExplorerNodeKind.Database);
            },
            descriptor =>
            {
                received.Add(descriptor.Text);
                firstRowDelivered.TrySetResult();
            },
            cts.Token);

        await firstRowDelivered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => streamTask);
        Assert.NotEmpty(received);
    }

    [Fact]
    public async Task OE001_7_CreatingDatabaseInQuerySessionDoesNotChangeTreeUntilRefresh()
    {
        await using var session = await Open(15417);
        await using var querySession = await session.OpenQuerySessionAsync(TestContext.Current.CancellationToken);
        var dbName = $"TsdmO02_{Guid.NewGuid():N}";

        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(session);
        var databases = root.Children[0];
        await model.ExpandNodeAsync(databases);
        Assert.DoesNotContain(databases.Children, child => child.Text == dbName);

        try
        {
            var createResult = await querySession.ExecuteAsync(
                $"CREATE DATABASE [{dbName}];", _ => { }, TestContext.Current.CancellationToken);
            Assert.Equal(BatchOutcome.Succeeded, createResult.Outcome);

            // Tree stays unchanged until Refresh is requested.
            databases.IsExpanded = false;
            databases.IsExpanded = true;
            Assert.DoesNotContain(databases.Children, child => child.Text == dbName);

            await model.RefreshNodeAsync(databases);
            Assert.Contains(databases.Children, child => child.Text == dbName);
        }
        finally
        {
            SqlPools.ClearBeforeRollbackImmediate();
            await querySession.ExecuteAsync(
                $"IF DB_ID(N'{dbName}') IS NOT NULL BEGIN ALTER DATABASE [{dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{dbName}]; END;",
                _ => { },
                CancellationToken.None);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task OE004_ViewLog_ReadsCurrentAndArchivedErrorLogs(int port)
    {
        await using var session = await Open(port);
        await using var query = await session.OpenQuerySessionAsync(TestContext.Current.CancellationToken);
        var marker = $"tsdm_errorlog_{Guid.NewGuid():N}";
        await ExecuteOkAsync(query, $"RAISERROR(N'{marker}', 10, 1) WITH LOG;");

        var current = await session.ReadErrorLogAsync(0, TestContext.Current.CancellationToken);
        Assert.NotEmpty(current);
        Assert.All(current, entry => Assert.NotEqual(default, entry.LogDate));
        var match = Assert.Single(ErrorLogViewer.Filter(current, marker.ToUpperInvariant()));
        Assert.Contains(marker, match.Text, StringComparison.Ordinal);
        Assert.False(string.IsNullOrEmpty(match.ProcessInfo));

        var model = new ObjectExplorerModel();
        var (root, _) = model.ConnectServer(session);
        var management = root.Children[3];
        await model.ExpandNodeAsync(management);
        var logs = management.Children[1];
        await model.ExpandNodeAsync(logs);
        var archives = logs.Children
            .Select(log => Assert.IsType<int>(ErrorLogViewer.GetArchiveNumber(log)))
            .ToArray();
        Assert.Contains(0, archives);

        // SQL Server's xp_readerrorlog rejects archive numbers > 99 ("Invalid parameter value."),
        // even though SQL Server 2017 on Linux accumulates > 99 errorlog.* files across restarts
        // and xp_enumerrorlogs lists them all. Read current plus a bounded sample of readable archives.
        var readableArchives = archives.Where(archive => archive <= 99).ToArray();
        int[] toRead = readableArchives.Length <= 7
            ? readableArchives
            : [.. readableArchives.Take(3), readableArchives[^1]];
        foreach (var archive in toRead)
        {
            var entries = await session.ReadErrorLogAsync(archive, TestContext.Current.CancellationToken);
            if (archive == 0)
                Assert.Contains(entries, entry => entry.Text.Contains(marker, StringComparison.Ordinal));
            else
                Assert.DoesNotContain(entries, entry => entry.Text.Contains(marker, StringComparison.Ordinal));
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task OE002_11_ServerCatalogLoadsSupportedObjectsAndLogs(int port)
    {
        await using var session = await Open(port);
        await using var query = await session.OpenQuerySessionAsync(TestContext.Current.CancellationToken);
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var device = $"tsdm_device_{suffix}";
        var trigger = $"tsdm_trigger_{suffix}";
        var eventSession = $"tsdm_xe_{suffix}";

        try
        {
            await ExecuteOkAsync(query, $"EXEC master.sys.sp_addumpdevice 'disk', '{device}', '/var/opt/mssql/data/{device}.bak';");
            await ExecuteOkAsync(query, $"CREATE TRIGGER [{trigger}] ON ALL SERVER FOR CREATE_DATABASE AS RETURN;");
            await ExecuteOkAsync(query, $"DISABLE TRIGGER [{trigger}] ON ALL SERVER;");
            await ExecuteOkAsync(query, $"CREATE EVENT SESSION [{eventSession}] ON SERVER ADD EVENT sqlserver.error_reported;");

            var model = new ObjectExplorerModel();
            var (root, _) = model.ConnectServer(session);
            var serverObjects = root.Children[2];
            await model.ExpandNodeAsync(serverObjects);
            Assert.Equal(["Backup Devices", "Linked Servers", "Triggers"], serverObjects.Children.Select(node => node.Text));

            await model.ExpandNodeAsync(serverObjects.Children[0]);
            Assert.Contains(serverObjects.Children[0].Children,
                node => node.Text == device && node.Kind == ObjectExplorerNodeKind.BackupDevice);
            await model.ExpandNodeAsync(serverObjects.Children[1]);
            Assert.True(serverObjects.Children[1].HasCompletedLoad);
            Assert.All(serverObjects.Children[1].Children, node =>
            {
                Assert.Equal(ObjectExplorerNodeKind.LinkedServer, node.Kind);
                Assert.NotEqual(0, node.ObjectId);
            });
            await model.ExpandNodeAsync(serverObjects.Children[2]);
            Assert.Contains(serverObjects.Children[2].Children,
                node => node.Text == trigger && node.Kind == ObjectExplorerNodeKind.DisabledTrigger);

            var management = root.Children[3];
            await model.ExpandNodeAsync(management);
            Assert.Equal(["Extended Events", "Error Logs"], management.Children.Select(node => node.Text));
            var extendedEvents = management.Children[0];
            await model.ExpandNodeAsync(extendedEvents);
            var sessions = Assert.Single(extendedEvents.Children);
            Assert.Equal("Sessions", sessions.Text);
            await model.ExpandNodeAsync(sessions);
            Assert.Contains(sessions.Children, node => node.Text == eventSession && node.Kind == ObjectExplorerNodeKind.StoppedEventSession);

            await ExecuteOkAsync(query, $"ALTER EVENT SESSION [{eventSession}] ON SERVER STATE = START;");
            await model.RefreshNodeAsync(sessions);
            Assert.Contains(sessions.Children, node => node.Text == eventSession && node.Kind == ObjectExplorerNodeKind.RunningEventSession);

            var logs = management.Children[1];
            await model.ExpandNodeAsync(logs);
            Assert.NotEmpty(logs.Children);
            Assert.Equal("Current", logs.Children[0].Text);
            Assert.All(logs.Children, node => Assert.Equal(ObjectExplorerNodeKind.ErrorLog, node.Kind));
        }
        finally
        {
            await query.ExecuteAsync($"""
                IF EXISTS (SELECT 1 FROM sys.server_event_sessions WHERE name = N'{eventSession}')
                    DROP EVENT SESSION [{eventSession}] ON SERVER;
                IF EXISTS (SELECT 1 FROM sys.server_triggers WHERE name = N'{trigger}')
                    DROP TRIGGER [{trigger}] ON ALL SERVER;
                IF EXISTS (SELECT 1 FROM sys.backup_devices WHERE name = N'{device}')
                    EXEC master.sys.sp_dropdevice '{device}';
                """, _ => { }, CancellationToken.None);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task OE002_2_ServerSecurityLoadsLoginsServerRolesAndCredentialsFromSqlServer(int port)
    {
        await using var session = await Open(port);
        await using var query = await session.OpenQuerySessionAsync(TestContext.Current.CancellationToken);

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var enabledLogin = $"tsdm_o10_enabled_{suffix}";
        var disabledLogin = $"tsdm_o10_disabled_{suffix}";
        var customRole = $"tsdm_o10_role_{suffix}";
        var credential = $"tsdm_o10_cred_{suffix}";
        var password = $"Tsdm!{Guid.NewGuid():N}";

        try
        {
            await ExecuteOkAsync(query, $"""
                CREATE LOGIN [{enabledLogin}] WITH PASSWORD = N'{password}', CHECK_POLICY = OFF;
                CREATE LOGIN [{disabledLogin}] WITH PASSWORD = N'{password}', CHECK_POLICY = OFF;
                ALTER LOGIN [{disabledLogin}] DISABLE;
                CREATE SERVER ROLE [{customRole}];
                CREATE CREDENTIAL [{credential}] WITH IDENTITY = N'tsdm_identity', SECRET = N'{password}';
                """);

            var model = new ObjectExplorerModel();
            var (root, _) = model.ConnectServer(session);

            Assert.Equal(
                ["Databases", "Security", "Server Objects", "Management"],
                root.Children.Take(4).Select(child => child.Text));

            var security = root.Children[1];
            await model.ExpandNodeAsync(security);
            Assert.Equal(["Logins", "Server Roles", "Credentials"], security.Children.Select(child => child.Text));

            var loginsFolder = security.Children[0];
            await model.ExpandNodeAsync(loginsFolder);
            var loginNames = loginsFolder.Children.Select(child => child.Text).ToArray();
            Assert.Equal(loginNames.OrderBy(name => name, StringComparer.OrdinalIgnoreCase), loginNames);

            var enabledNode = Assert.Single(loginsFolder.Children, child => child.Text == enabledLogin);
            Assert.Equal(ObjectExplorerNodeKind.Login, enabledNode.Kind);
            Assert.Null(enabledNode.DatabaseName);
            Assert.False(enabledNode.ShowExpander);

            var disabledNode = Assert.Single(loginsFolder.Children, child => child.Text == disabledLogin);
            Assert.Equal(ObjectExplorerNodeKind.DisabledLogin, disabledNode.Kind);
            Assert.Null(disabledNode.DatabaseName);

            var rolesFolder = security.Children[1];
            await model.ExpandNodeAsync(rolesFolder);
            var roleNames = rolesFolder.Children.Select(child => child.Text).ToArray();
            Assert.Equal(roleNames.OrderBy(name => name, StringComparer.OrdinalIgnoreCase), roleNames);
            Assert.Contains(rolesFolder.Children, child => child.Text == "sysadmin" && child.Kind == ObjectExplorerNodeKind.Role);
            Assert.Contains(rolesFolder.Children, child => child.Text == customRole && child.Kind == ObjectExplorerNodeKind.Role);

            var credentialsFolder = security.Children[2];
            await model.ExpandNodeAsync(credentialsFolder);
            var credentialNames = credentialsFolder.Children.Select(child => child.Text).ToArray();
            Assert.Equal(credentialNames.OrderBy(name => name, StringComparer.OrdinalIgnoreCase), credentialNames);
            var credNode = Assert.Single(credentialsFolder.Children, child => child.Text == credential);
            Assert.Equal(ObjectExplorerNodeKind.Credential, credNode.Kind);
            Assert.Null(credNode.DatabaseName);
            Assert.False(credNode.ShowExpander);
        }
        finally
        {
            await query.ExecuteAsync($"""
                IF EXISTS (SELECT 1 FROM sys.credentials WHERE name = N'{credential}') DROP CREDENTIAL [{credential}];
                IF EXISTS (SELECT 1 FROM sys.server_principals WHERE name = N'{customRole}' AND type = 'R') DROP SERVER ROLE [{customRole}];
                IF SUSER_ID(N'{disabledLogin}') IS NOT NULL DROP LOGIN [{disabledLogin}];
                IF SUSER_ID(N'{enabledLogin}') IS NOT NULL DROP LOGIN [{enabledLogin}];
                """, _ => { }, CancellationToken.None);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task OE002_14_ProgrammabilityLoadsProceduresFunctionsAndParametersFromSqlServer(int port)
    {
        await using var session = await Open(port);
        await using var query = await session.OpenQuerySessionAsync(TestContext.Current.CancellationToken);

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var database = $"TsdmO07_{suffix}";

        try
        {
            await ExecuteOkAsync(query, $"CREATE DATABASE [{database}];");
            await ExecuteOkAsync(query, $"""
                USE [{database}];
                EXEC(N'CREATE SCHEMA [Sales];');
                EXEC(N'
                    CREATE PROCEDURE dbo.GetCustomerOrders
                        @CustomerId int,
                        @From datetime = NULL,
                        @Count int OUTPUT
                    AS
                    BEGIN
                        SET @Count = 0;
                    END;
                ');
                EXEC(N'
                    CREATE PROCEDURE [Sales].AlphaProc
                    AS
                    BEGIN
                        SELECT 1;
                    END;
                ');
                EXEC(N'
                    CREATE PROCEDURE dbo.MarkedSystemProc
                    AS
                    BEGIN
                        SELECT 1;
                    END;
                ');
                EXEC sys.sp_MS_marksystemobject N'dbo.MarkedSystemProc';
                EXEC(N'
                    CREATE FUNCTION dbo.CalcTotal
                    (
                        @Qty int,
                        @UnitPrice decimal(9,4) = 1.0
                    )
                    RETURNS decimal(18,4)
                    AS
                    BEGIN
                        RETURN @Qty * @UnitPrice;
                    END;
                ');
                EXEC(N'
                    CREATE FUNCTION dbo.GetItems(@Prefix nvarchar(50))
                    RETURNS TABLE
                    AS
                    RETURN (SELECT @Prefix AS Name);
                ');
                EXEC(N'
                    CREATE FUNCTION [Sales].AlphaTableFunc()
                    RETURNS @t TABLE (Id int)
                    AS
                    BEGIN
                        INSERT INTO @t VALUES (1);
                        RETURN;
                    END;
                ');
                """);

            var model = new ObjectExplorerModel();
            var (root, _) = model.ConnectServer(session);
            var databases = root.Children[0];
            await model.ExpandNodeAsync(databases);
            var dbNode = Assert.Single(databases.Children, child => child.DatabaseName == database);
            await model.ExpandNodeAsync(dbNode);

            // Programmability child folders in OE-002 §4 order.
            var programmability = Assert.Single(dbNode.Children, child => child.FolderKind == ObjectExplorerFolderKind.Programmability);
            await model.ExpandNodeAsync(programmability);
            Assert.Equal(
                ["Stored Procedures", "Functions", "Database Triggers", "Types", "Sequences"],
                programmability.Children.Select(child => child.Text));

            // Stored Procedures: System Stored Procedures first, then user procedures A-Z.
            var procsFolder = programmability.Children[0];
            await model.ExpandNodeAsync(procsFolder);
            Assert.Equal(
                ["System Stored Procedures", "dbo.GetCustomerOrders", "Sales.AlphaProc"],
                procsFolder.Children.Select(child => child.Text));
            Assert.DoesNotContain(procsFolder.Children, child => child.Text == "dbo.MarkedSystemProc");

            // System Stored Procedures contains both marked system procs and built-in sys.sp_* procs.
            var systemProcsFolder = procsFolder.Children[0];
            await model.ExpandNodeAsync(systemProcsFolder);
            Assert.Contains(systemProcsFolder.Children, child => child.Text == "dbo.MarkedSystemProc");
            var spWho = Assert.Single(systemProcsFolder.Children, child => child.Text == "sys.sp_who");
            await model.ExpandNodeAsync(spWho);
            var spWhoParams = Assert.Single(spWho.Children);
            await model.ExpandNodeAsync(spWhoParams);
            Assert.Contains(spWhoParams.Children, child => child.Text.StartsWith("@loginame (", StringComparison.Ordinal));
            Assert.Equal("Returns integer", spWhoParams.Children[^1].Text);

            // OE-002 #14: Procedure Parameters list each parameter in declaration order with type, direction, default, and Returns integer.
            var getOrders = Assert.Single(procsFolder.Children, child => child.Text == "dbo.GetCustomerOrders");
            Assert.Equal(ObjectExplorerNodeKind.StoredProcedure, getOrders.Kind);
            await model.ExpandNodeAsync(getOrders);
            var getOrdersParams = Assert.Single(getOrders.Children);
            Assert.Equal("Parameters", getOrdersParams.Text);
            await model.ExpandNodeAsync(getOrdersParams);
            Assert.Equal(
                [
                    "@CustomerId (int, Input, No default)",
                    "@From (datetime, Input, Default)",
                    "@Count (int, Input/Output, No default)",
                    "Returns integer"
                ],
                getOrdersParams.Children.Select(child => child.Text));
            Assert.Equal(
                [
                    ObjectExplorerNodeKind.Parameter,
                    ObjectExplorerNodeKind.Parameter,
                    ObjectExplorerNodeKind.OutputParameter,
                    ObjectExplorerNodeKind.ReturnValue
                ],
                getOrdersParams.Children.Select(child => child.Kind));

            var alphaProc = Assert.Single(procsFolder.Children, child => child.Text == "Sales.AlphaProc");
            await model.ExpandNodeAsync(alphaProc);
            var alphaProcParams = Assert.Single(alphaProc.Children);
            await model.ExpandNodeAsync(alphaProcParams);
            Assert.Equal(["Returns integer"], alphaProcParams.Children.Select(child => child.Text));

            // Functions subfolders in OE-002 §4 order.
            var functionsFolder = programmability.Children[1];
            await model.ExpandNodeAsync(functionsFolder);
            Assert.Equal(
                ["Table-valued Functions", "Scalar-valued Functions", "Aggregate Functions", "System Functions"],
                functionsFolder.Children.Select(child => child.Text));

            // Table-valued Functions: inline + multi-statement TVFs sorted A-Z.
            var tvfFolder = functionsFolder.Children[0];
            await model.ExpandNodeAsync(tvfFolder);
            Assert.Equal(["dbo.GetItems", "Sales.AlphaTableFunc"], tvfFolder.Children.Select(child => child.Text));
            Assert.All(tvfFolder.Children, child => Assert.Equal(ObjectExplorerNodeKind.TableValuedFunction, child.Kind));

            var getItems = tvfFolder.Children[0];
            await model.ExpandNodeAsync(getItems);
            var getItemsParams = Assert.Single(getItems.Children);
            await model.ExpandNodeAsync(getItemsParams);
            Assert.Equal(["@Prefix (nvarchar(50), Input, No default)"], getItemsParams.Children.Select(child => child.Text));

            var alphaTvf = tvfFolder.Children[1];
            await model.ExpandNodeAsync(alphaTvf);
            var alphaTvfParams = Assert.Single(alphaTvf.Children);
            await model.ExpandNodeAsync(alphaTvfParams);
            Assert.Empty(alphaTvfParams.Children);
            Assert.False(alphaTvfParams.ShowExpander);

            // Scalar-valued Functions: parameters + Returns <type> (OQ-010).
            var scalarFolder = functionsFolder.Children[1];
            await model.ExpandNodeAsync(scalarFolder);
            var calcTotal = Assert.Single(scalarFolder.Children);
            Assert.Equal("dbo.CalcTotal", calcTotal.Text);
            Assert.Equal(ObjectExplorerNodeKind.ScalarFunction, calcTotal.Kind);
            await model.ExpandNodeAsync(calcTotal);
            var calcTotalParams = Assert.Single(calcTotal.Children);
            await model.ExpandNodeAsync(calcTotalParams);
            Assert.Equal(
                [
                    "@Qty (int, Input, No default)",
                    "@UnitPrice (decimal(9,4), Input, Default)",
                    "Returns decimal(18,4)"
                ],
                calcTotalParams.Children.Select(child => child.Text));
            Assert.Equal(ObjectExplorerNodeKind.ReturnValue, calcTotalParams.Children[2].Kind);

            // Empty Aggregate Functions folder completes cleanly and hides its expander.
            var aggFolder = functionsFolder.Children[2];
            await model.ExpandNodeAsync(aggFolder);
            Assert.Empty(aggFolder.Children);
            Assert.False(aggFolder.ShowExpander);
        }
        finally
        {
            await query.ExecuteAsync("USE [master];", _ => { }, CancellationToken.None);
            await DropDatabaseQuietlyAsync(query, database);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task OE002_O08_DatabaseTriggersTypesAndSequencesLoadFromSqlServer(int port)
    {
        await using var session = await Open(port);
        await using var query = await session.OpenQuerySessionAsync(TestContext.Current.CancellationToken);

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var database = $"TsdmO08_{suffix}";

        try
        {
            await ExecuteOkAsync(query, $"CREATE DATABASE [{database}];");
            await ExecuteOkAsync(query, $"""
                USE [{database}];
                EXEC(N'CREATE SCHEMA [Sales];');
                EXEC(N'CREATE TYPE [Sales].[Phone] FROM varchar(20) NOT NULL;');
                EXEC(N'CREATE TYPE dbo.Email FROM nvarchar(256) NULL;');
                EXEC(N'CREATE TYPE dbo.OrderLines AS TABLE (LineId int NOT NULL, Qty int NOT NULL);');
                EXEC(N'CREATE TYPE dbo.IdList AS TABLE (Id int NOT NULL);');
                EXEC(N'CREATE SEQUENCE [Sales].[OrderNumber] AS int START WITH 1;');
                EXEC(N'CREATE SEQUENCE dbo.TicketNumber AS bigint START WITH 100;');
                EXEC(N'CREATE TRIGGER trg_zeta ON DATABASE FOR CREATE_TABLE AS BEGIN SET NOCOUNT ON; END;');
                EXEC(N'CREATE TRIGGER TRG_Alpha ON DATABASE FOR DROP_TABLE AS BEGIN SET NOCOUNT ON; END;');
                EXEC(N'DISABLE TRIGGER TRG_Alpha ON DATABASE;');
                """);

            var model = new ObjectExplorerModel();
            var (root, _) = model.ConnectServer(session);
            var databases = root.Children[0];
            await model.ExpandNodeAsync(databases);
            var dbNode = Assert.Single(databases.Children, child => child.DatabaseName == database);
            await model.ExpandNodeAsync(dbNode);
            var programmability = Assert.Single(dbNode.Children, child => child.FolderKind == ObjectExplorerFolderKind.Programmability);
            await model.ExpandNodeAsync(programmability);

            // Database Triggers: sys.triggers WHERE parent_class = 0, bare names, disabled badge.
            var triggers = Assert.Single(programmability.Children, child => child.FolderKind == ObjectExplorerFolderKind.DatabaseTriggers);
            await model.ExpandNodeAsync(triggers);
            Assert.Equal(["TRG_Alpha", "trg_zeta"], triggers.Children.Select(child => child.Text));
            Assert.Equal(
                [ObjectExplorerNodeKind.DisabledTrigger, ObjectExplorerNodeKind.Trigger],
                triggers.Children.Select(child => child.Kind));

            // Types: System Data Types, User-Defined Data Types, User-Defined Table Types.
            var types = Assert.Single(programmability.Children, child => child.FolderKind == ObjectExplorerFolderKind.Types);
            await model.ExpandNodeAsync(types);
            Assert.Equal(
                ["System Data Types", "User-Defined Data Types", "User-Defined Table Types"],
                types.Children.Select(child => child.Text));

            var dataTypes = types.Children[1];
            await model.ExpandNodeAsync(dataTypes);
            Assert.Equal(["dbo.Email", "Sales.Phone"], dataTypes.Children.Select(child => child.Text));
            Assert.All(dataTypes.Children, child => Assert.Equal(ObjectExplorerNodeKind.DataType, child.Kind));

            var tableTypes = types.Children[2];
            await model.ExpandNodeAsync(tableTypes);
            Assert.Equal(["dbo.IdList", "dbo.OrderLines"], tableTypes.Children.Select(child => child.Text));
            Assert.All(tableTypes.Children, child => Assert.Equal(ObjectExplorerNodeKind.TableType, child.Kind));

            // Filter (OE-005): Name contains "Pho" keeps Sales.Phone only.
            await model.ApplyFilterAsync(dataTypes, ObjectExplorerFolderFilter.Create(
                [new ObjectExplorerFilterCriterion(ObjectExplorerFilterProperty.Name, ObjectExplorerFilterOperator.Contains, "Pho")]));
            Assert.Equal(["Sales.Phone"], dataTypes.Children.Select(child => child.Text));

            // System Data Types: static list; every shipped built-in type exists in sys.types on this engine.
            var systemTypes = types.Children[0];
            await model.ExpandNodeAsync(systemTypes);
            Assert.Equal("Exact Numerics", systemTypes.Children[0].Text);
            var shipped = new List<string>();
            foreach (var category in systemTypes.Children)
            {
                await model.ExpandNodeAsync(category);
                shipped.AddRange(category.Children.Select(child => child.Text));
            }
            var builtIn = new List<string>();
            await query.ExecuteAsync(
                $"SELECT name FROM [{database}].sys.types WHERE is_user_defined = 0;",
                batchEvent =>
                {
                    if (batchEvent is BatchEvent.Row row && row.Cells[0] is { } name)
                        builtIn.Add(name);
                },
                CancellationToken.None);
            Assert.NotEmpty(builtIn);
            Assert.All(shipped, name => Assert.Contains(name, builtIn, StringComparer.OrdinalIgnoreCase));
            Assert.Equal(session.Facts.EngineMajorVersion >= 17, shipped.Contains("json"));

            // Sequences: sys.sequences, schema-qualified, A-Z.
            var sequences = Assert.Single(programmability.Children, child => child.FolderKind == ObjectExplorerFolderKind.Sequences);
            await model.ExpandNodeAsync(sequences);
            Assert.Equal(["dbo.TicketNumber", "Sales.OrderNumber"], sequences.Children.Select(child => child.Text));
            Assert.All(sequences.Children, child => Assert.Equal(ObjectExplorerNodeKind.Sequence, child.Kind));

            // System Functions: static categories.
            var functions = Assert.Single(programmability.Children, child => child.FolderKind == ObjectExplorerFolderKind.Functions);
            await model.ExpandNodeAsync(functions);
            var systemFunctions = Assert.Single(functions.Children, child => child.FolderKind == ObjectExplorerFolderKind.SystemFunctions);
            await model.ExpandNodeAsync(systemFunctions);
            var stringFunctions = Assert.Single(systemFunctions.Children, child => child.Text == "String Functions");
            await model.ExpandNodeAsync(stringFunctions);
            Assert.Contains(stringFunctions.Children, child => child.Text == "SUBSTRING");
        }
        finally
        {
            await query.ExecuteAsync("USE [master];", _ => { }, CancellationToken.None);
            await DropDatabaseQuietlyAsync(query, database);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task OE002_O09_DatabaseSecuritySynonymsAndStorageLoadFromSqlServer(int port)
    {
        await using var session = await Open(port);
        await using var query = await session.OpenQuerySessionAsync(TestContext.Current.CancellationToken);

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var database = $"TsdmO09_{suffix}";
        var login = $"tsdm_o09_login_{suffix}";
        var deniedLogin = $"tsdm_o09_denied_{suffix}";
        var password = $"Tsdm!{Guid.NewGuid():N}";

        try
        {
            await ExecuteOkAsync(query, $"CREATE LOGIN [{login}] WITH PASSWORD = N'{password}', CHECK_POLICY = OFF;");
            await ExecuteOkAsync(query, $"CREATE LOGIN [{deniedLogin}] WITH PASSWORD = N'{password}', CHECK_POLICY = OFF;");
            await ExecuteOkAsync(query, $"CREATE DATABASE [{database}];");
            await ExecuteOkAsync(query, $"ALTER DATABASE [{database}] ADD FILEGROUP [FG_Archive];");
            await ExecuteOkAsync(query, $"""
                USE [{database}];
                EXEC(N'CREATE SCHEMA [Sales];');
                CREATE TABLE dbo.Customer (Id int NOT NULL PRIMARY KEY);
                CREATE SYNONYM dbo.CustomerAlias FOR dbo.Customer;
                CREATE SYNONYM [Sales].AlphaAlias FOR dbo.Customer;
                CREATE PARTITION FUNCTION pf_OrderYear (int) AS RANGE RIGHT FOR VALUES (2024, 2025);
                CREATE PARTITION SCHEME ps_OrderYear AS PARTITION pf_OrderYear ALL TO ([PRIMARY]);
                CREATE USER [sales_reader] FOR LOGIN [{login}];
                CREATE USER [denied_user] FOR LOGIN [{deniedLogin}];
                DENY CONNECT TO [denied_user];
                CREATE USER [revoked_user] WITHOUT LOGIN;
                REVOKE CONNECT FROM [revoked_user];
                CREATE ROLE [SalesReporting];
                CREATE APPLICATION ROLE [SalesApp] WITH PASSWORD = N'{password}';
                """);

            var model = new ObjectExplorerModel();
            var (root, _) = model.ConnectServer(session);
            var databases = root.Children[0];
            await model.ExpandNodeAsync(databases);
            var dbNode = Assert.Single(databases.Children, child => child.DatabaseName == database);
            await model.ExpandNodeAsync(dbNode);

            // Synonyms: schema-qualified A-Z.
            var synonyms = Assert.Single(dbNode.Children, child => child.FolderKind == ObjectExplorerFolderKind.Synonyms);
            await model.ExpandNodeAsync(synonyms);
            Assert.Equal(["dbo.CustomerAlias", "Sales.AlphaAlias"],
                synonyms.Children.Select(child => child.Text));
            Assert.All(synonyms.Children, child => Assert.Equal(ObjectExplorerNodeKind.Synonym, child.Kind));

            // Storage: Filegroups, Partition Schemes, Partition Functions.
            var storage = Assert.Single(dbNode.Children, child => child.FolderKind == ObjectExplorerFolderKind.Storage);
            await model.ExpandNodeAsync(storage);
            Assert.Equal(["Filegroups", "Partition Schemes", "Partition Functions"],
                storage.Children.Select(child => child.Text));

            await model.ExpandNodeAsync(storage.Children[0]);
            Assert.Equal(["FG_Archive", "PRIMARY"],
                storage.Children[0].Children.Select(child => child.Text));
            Assert.All(storage.Children[0].Children, child => Assert.Equal(ObjectExplorerNodeKind.Filegroup, child.Kind));

            await model.ExpandNodeAsync(storage.Children[1]);
            Assert.Equal(["ps_OrderYear"], storage.Children[1].Children.Select(child => child.Text));
            Assert.Equal(ObjectExplorerNodeKind.PartitionScheme, storage.Children[1].Children[0].Kind);

            await model.ExpandNodeAsync(storage.Children[2]);
            Assert.Equal(["pf_OrderYear"], storage.Children[2].Children.Select(child => child.Text));
            Assert.Equal(ObjectExplorerNodeKind.PartitionFunction, storage.Children[2].Children[0].Kind);

            // Database Security: Users, Roles, Schemas.
            var security = Assert.Single(dbNode.Children, child => child.FolderKind == ObjectExplorerFolderKind.DatabaseSecurity);
            await model.ExpandNodeAsync(security);
            Assert.Equal(["Users", "Roles", "Schemas"], security.Children.Select(child => child.Text));

            var usersFolder = security.Children[0];
            await model.ExpandNodeAsync(usersFolder);
            var usersByName = usersFolder.Children.ToDictionary(child => child.Text);
            Assert.Equal(ObjectExplorerNodeKind.User, usersByName["dbo"].Kind);
            Assert.Equal(ObjectExplorerNodeKind.User, usersByName["sales_reader"].Kind);
            Assert.Equal(ObjectExplorerNodeKind.DisabledUser, usersByName["guest"].Kind);
            Assert.Equal(ObjectExplorerNodeKind.DisabledUser, usersByName["INFORMATION_SCHEMA"].Kind);
            Assert.Equal(ObjectExplorerNodeKind.DisabledUser, usersByName["sys"].Kind);
            Assert.Equal(ObjectExplorerNodeKind.DisabledUser, usersByName["revoked_user"].Kind);
            Assert.Equal(ObjectExplorerNodeKind.DisabledUser, usersByName["denied_user"].Kind);
            Assert.DoesNotContain("SalesReporting", usersByName.Keys);
            Assert.DoesNotContain("SalesApp", usersByName.Keys);

            var rolesFolder = security.Children[1];
            await model.ExpandNodeAsync(rolesFolder);
            Assert.Equal(["Database Roles", "Application Roles"],
                rolesFolder.Children.Select(child => child.Text));

            var dbRolesFolder = rolesFolder.Children[0];
            await model.ExpandNodeAsync(dbRolesFolder);
            Assert.Contains(dbRolesFolder.Children, child => child.Text == "db_owner" && child.Kind == ObjectExplorerNodeKind.Role);
            Assert.Contains(dbRolesFolder.Children, child => child.Text == "SalesReporting" && child.Kind == ObjectExplorerNodeKind.Role);
            Assert.DoesNotContain(dbRolesFolder.Children, child => child.Text == "SalesApp");

            var appRolesFolder = rolesFolder.Children[1];
            await model.ExpandNodeAsync(appRolesFolder);
            var appRoleNode = Assert.Single(appRolesFolder.Children, child => child.Text == "SalesApp");
            Assert.Equal(ObjectExplorerNodeKind.ApplicationRole, appRoleNode.Kind);

            var schemasFolder = security.Children[2];
            await model.ExpandNodeAsync(schemasFolder);
            Assert.Contains(schemasFolder.Children, child => child.Text == "dbo" && child.Kind == ObjectExplorerNodeKind.Schema);
            Assert.Contains(schemasFolder.Children, child => child.Text == "Sales" && child.Kind == ObjectExplorerNodeKind.Schema);
            Assert.Contains(schemasFolder.Children, child => child.Text == "INFORMATION_SCHEMA" && child.Kind == ObjectExplorerNodeKind.Schema);
        }
        finally
        {
            await query.ExecuteAsync("USE [master];", _ => { }, CancellationToken.None);
            await DropDatabaseQuietlyAsync(query, database);
            await query.ExecuteAsync($"IF SUSER_ID(N'{login}') IS NOT NULL DROP LOGIN [{login}];", _ => { }, CancellationToken.None);
            await query.ExecuteAsync($"IF SUSER_ID(N'{deniedLogin}') IS NOT NULL DROP LOGIN [{deniedLogin}];", _ => { }, CancellationToken.None);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task OE005_2_3_4_TablesFilterNameAndSchemaQueriesSqlServer(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var session = await Open(port);
        await using var query = await session.OpenQuerySessionAsync(token);
        var database = $"tsdm_filter_{Guid.NewGuid():N}";

        try
        {
            await ExecuteOkAsync(query, $"CREATE DATABASE [{database}];");
            await ExecuteOkAsync(query, $"""
                USE [{database}];
                EXEC(N'CREATE SCHEMA [Sales]');
                CREATE TABLE [dbo].[Customer] (Id int NOT NULL PRIMARY KEY);
                CREATE TABLE [Sales].[CustomerOrder] (Id int NOT NULL PRIMARY KEY);
                CREATE TABLE [Sales].[Invoice] (Id int NOT NULL PRIMARY KEY);
                CREATE TABLE [dbo].[AuditLog] (Id int NOT NULL PRIMARY KEY);
                """);

            var model = new ObjectExplorerModel();
            var (root, _) = model.ConnectServer(session);
            var databases = root.Children[0];
            await model.ExpandNodeAsync(databases);
            var dbNode = Assert.Single(databases.Children, c => c.DatabaseName == database);
            await model.ExpandNodeAsync(dbNode);
            var tablesFolder = Assert.Single(dbNode.Children, c => c.FolderKind == ObjectExplorerFolderKind.Tables);
            await model.ExpandNodeAsync(tablesFolder);

            Assert.Equal(
                ["System Tables", "FileTables", "External Tables", "Graph Tables", "dbo.AuditLog", "dbo.Customer", "Sales.CustomerOrder", "Sales.Invoice"],
                tablesFolder.Children.Select(c => c.Text).ToArray());

            // OE-005 #2: Name Contains "Cust" (case-insensitive)
            await model.ApplyFilterAsync(tablesFolder, ObjectExplorerFolderFilter.Create([
                new ObjectExplorerFilterCriterion(ObjectExplorerFilterProperty.Name, ObjectExplorerFilterOperator.Contains, "cust")
            ]));

            Assert.Equal("Tables (filtered)", tablesFolder.Text);
            Assert.Equal(
                ["System Tables", "FileTables", "External Tables", "Graph Tables", "dbo.Customer", "Sales.CustomerOrder"],
                tablesFolder.Children.Select(c => c.Text).ToArray());

            // OE-005 #3: Name Contains "Cust" AND Schema Contains "Sales"
            await model.ApplyFilterAsync(tablesFolder, ObjectExplorerFolderFilter.Create([
                new ObjectExplorerFilterCriterion(ObjectExplorerFilterProperty.Name, ObjectExplorerFilterOperator.Contains, "Cust"),
                new ObjectExplorerFilterCriterion(ObjectExplorerFilterProperty.Schema, ObjectExplorerFilterOperator.Contains, "Sales")
            ]));

            Assert.Equal("Tables (filtered)", tablesFolder.Text);
            Assert.Equal(
                ["System Tables", "FileTables", "External Tables", "Graph Tables", "Sales.CustomerOrder"],
                tablesFolder.Children.Select(c => c.Text).ToArray());

            // OE-005 #4: Remove Filter restores full list
            await model.ClearFilterAsync(tablesFolder);

            Assert.False(tablesFolder.IsFiltered);
            Assert.Equal("Tables", tablesFolder.Text);
            Assert.Equal(
                ["System Tables", "FileTables", "External Tables", "Graph Tables", "dbo.AuditLog", "dbo.Customer", "Sales.CustomerOrder", "Sales.Invoice"],
                tablesFolder.Children.Select(c => c.Text).ToArray());
        }
        finally
        {
            await query.ExecuteAsync("USE [master];", _ => { }, CancellationToken.None);
            await DropDatabaseQuietlyAsync(query, database);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task OE005_7_8_TablesFilterLiteralWildcardOwnerAndCreationDateSqlServer(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var session = await Open(port);
        await using var query = await session.OpenQuerySessionAsync(token);
        var database = $"tsdm_filter_{Guid.NewGuid():N}";

        try
        {
            await ExecuteOkAsync(query, $"CREATE DATABASE [{database}];");
            await ExecuteOkAsync(query, $"""
                USE [{database}];
                CREATE USER [filter_owner] WITHOUT LOGIN;
                CREATE TABLE [dbo].[Discount50%Off] (Id int NOT NULL PRIMARY KEY);
                CREATE TABLE [dbo].[Discount500] (Id int NOT NULL PRIMARY KEY);
                CREATE TABLE [dbo].[Discount5_0] (Id int NOT NULL PRIMARY KEY);
                ALTER AUTHORIZATION ON OBJECT::[dbo].[Discount500] TO [filter_owner];
                """);

            var model = new ObjectExplorerModel();
            var (root, _) = model.ConnectServer(session);
            var databases = root.Children[0];
            await model.ExpandNodeAsync(databases);
            var dbNode = Assert.Single(databases.Children, c => c.DatabaseName == database);
            await model.ExpandNodeAsync(dbNode);
            var tablesFolder = Assert.Single(dbNode.Children, c => c.FolderKind == ObjectExplorerFolderKind.Tables);
            await model.ExpandNodeAsync(tablesFolder);

            string[] ObjectNames() => tablesFolder.Children
                .Where(c => c.FolderKind != ObjectExplorerFolderKind.SystemTables && c.Text.StartsWith("dbo.", StringComparison.Ordinal))
                .Select(c => c.Text)
                .ToArray();

            Assert.Equal(["dbo.Discount50%Off", "dbo.Discount500", "dbo.Discount5_0"], ObjectNames().Order(StringComparer.Ordinal));

            // OE-005 #7: "50%" is literal, so Discount500 does not match.
            await model.ApplyFilterAsync(tablesFolder, ObjectExplorerFolderFilter.Create([
                new ObjectExplorerFilterCriterion(ObjectExplorerFilterProperty.Name, ObjectExplorerFilterOperator.Contains, "50%")
            ]));
            Assert.Equal(["dbo.Discount50%Off"], ObjectNames());

            // "_" is literal too.
            await model.ApplyFilterAsync(tablesFolder, ObjectExplorerFolderFilter.Create([
                new ObjectExplorerFilterCriterion(ObjectExplorerFilterProperty.Name, ObjectExplorerFilterOperator.Contains, "5_0")
            ]));
            Assert.Equal(["dbo.Discount5_0"], ObjectNames());

            // Owner Equals / Does not equal resolve the object owner (schema owner when unset).
            await model.ApplyFilterAsync(tablesFolder, ObjectExplorerFolderFilter.Create([
                new ObjectExplorerFilterCriterion(ObjectExplorerFilterProperty.Owner, ObjectExplorerFilterOperator.Equals, "filter_owner")
            ]));
            Assert.Equal(["dbo.Discount500"], ObjectNames());

            await model.ApplyFilterAsync(tablesFolder, ObjectExplorerFolderFilter.Create([
                new ObjectExplorerFilterCriterion(ObjectExplorerFilterProperty.Owner, ObjectExplorerFilterOperator.DoesNotEqual, "filter_owner")
            ]));
            Assert.Equal(["dbo.Discount50%Off", "dbo.Discount5_0"], ObjectNames().Order(StringComparer.Ordinal));

            // OE-005 #8: Creation Date Between lists only objects created in the range. The window
            // brackets today on both sides so container and host clock offsets do not matter.
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            await model.ApplyFilterAsync(tablesFolder, ObjectExplorerFolderFilter.Create([
                new ObjectExplorerFilterCriterion(ObjectExplorerFilterProperty.CreationDate, ObjectExplorerFilterOperator.Between,
                    ObjectExplorerFolderFilter.FormatDate(today.AddDays(-2)), ObjectExplorerFolderFilter.FormatDate(today.AddDays(2)))
            ]));
            Assert.Equal("Tables (filtered)", tablesFolder.Text);
            Assert.Equal(3, ObjectNames().Length);

            await model.ApplyFilterAsync(tablesFolder, ObjectExplorerFolderFilter.Create([
                new ObjectExplorerFilterCriterion(ObjectExplorerFilterProperty.CreationDate, ObjectExplorerFilterOperator.Between, "2000-01-01", "2000-12-31")
            ]));
            Assert.Empty(ObjectNames());

            await model.ApplyFilterAsync(tablesFolder, ObjectExplorerFolderFilter.Create([
                new ObjectExplorerFilterCriterion(ObjectExplorerFilterProperty.CreationDate, ObjectExplorerFilterOperator.NotBetween, "2000-01-01", "2000-12-31"),
                new ObjectExplorerFilterCriterion(ObjectExplorerFilterProperty.CreationDate, ObjectExplorerFilterOperator.GreaterThanOrEqual, "2001-01-01")
            ]));
            Assert.Equal(3, ObjectNames().Length);

            await model.ApplyFilterAsync(tablesFolder, ObjectExplorerFolderFilter.Create([
                new ObjectExplorerFilterCriterion(ObjectExplorerFilterProperty.CreationDate, ObjectExplorerFilterOperator.LessThan,
                    ObjectExplorerFolderFilter.FormatDate(today.AddDays(-2)))
            ]));
            Assert.Empty(ObjectNames());
        }
        finally
        {
            await query.ExecuteAsync("USE [master];", _ => { }, CancellationToken.None);
            await DropDatabaseQuietlyAsync(query, database);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task PooledDatabaseScopedMetadataReadRestoresInitialDatabaseContext(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var session = await Open(port);
        await using var query = await session.OpenQuerySessionAsync(token);
        var database = $"tsdm_poolctx_{Guid.NewGuid():N}"[..24];

        try
        {
            await ExecuteOkAsync(query, $"CREATE DATABASE [{database}];");
            await ExecuteOkAsync(query, $"USE [{database}]; CREATE TABLE dbo.Items (Id int NOT NULL); USE [master];");

            var model = new ObjectExplorerModel();
            var (root, _) = model.ConnectServer(session);
            var databases = Assert.Single(root.Children, node => node.FolderKind == ObjectExplorerFolderKind.Databases);
            await model.ExpandNodeAsync(databases);
            var dbNode = Assert.Single(databases.Children, node => node.DatabaseName == database);
            await model.ExpandNodeAsync(dbNode);
            var tables = Assert.Single(dbNode.Children, node => node.FolderKind == ObjectExplorerFolderKind.Tables);
            await model.ExpandNodeAsync(tables);
            Assert.Contains(tables.Children, node => node.Text == "dbo.Items");

            // Pooled metadata connections must return to their initial database so they neither
            // hold locks in user databases nor get killed by a subsequent ROLLBACK IMMEDIATE.
            int? sessionsInDb = null;
            await query.ExecuteAsync(
                $"SELECT COUNT(*) FROM sys.dm_exec_sessions WHERE database_id = DB_ID(N'{database}');",
                evt =>
                {
                    if (evt is BatchEvent.Row row && row.Cells.Count > 0 && row.Cells[0] is not null)
                        sessionsInDb = Convert.ToInt32(row.Cells[0], System.Globalization.CultureInfo.InvariantCulture);
                },
                token);
            Assert.Equal(0, sessionsInDb);

            await ExecuteOkAsync(query,
                $"ALTER DATABASE [{database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{database}];");
            var refreshed = await session.RefreshFactsAsync(token);
            Assert.Equal("master", refreshed.Database);
        }
        finally
        {
            await query.ExecuteAsync("USE [master];", _ => { }, CancellationToken.None);
            await DropDatabaseQuietlyAsync(query, database);
        }
    }
}
