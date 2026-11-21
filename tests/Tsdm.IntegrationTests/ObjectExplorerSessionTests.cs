using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.IntegrationTests;

public class ObjectExplorerSessionTests
{
    private static async Task<ObjectExplorerSession> Open(int port, string? serverLabel = null)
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
            TestContext.Current.CancellationToken);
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
            await ExecuteOkAsync(querySession, $"CREATE DATABASE [{zetaDb}];");
            await ExecuteOkAsync(querySession, $"CREATE DATABASE [{alphaDb}];");
            await ExecuteOkAsync(querySession, $"CREATE DATABASE [{readOnlyDb}]; ALTER DATABASE [{readOnlyDb}] SET READ_ONLY WITH ROLLBACK IMMEDIATE;");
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

    private static async Task ExecuteOkAsync(IQuerySession session, string sql)
    {
        var result = await session.ExecuteAsync(sql, _ => { }, TestContext.Current.CancellationToken);
        Assert.Equal(BatchOutcome.Succeeded, result.Outcome);
    }

    private static async Task DropDatabaseQuietlyAsync(IQuerySession session, string dbName, bool bringOnlineFirst = false)
    {
        var onlineClause = bringOnlineFirst
            ? $"IF EXISTS (SELECT 1 FROM sys.databases WHERE name = N'{dbName}' AND state_desc = N'OFFLINE') ALTER DATABASE [{dbName}] SET ONLINE;"
            : string.Empty;
        var sql = $"""
            IF DB_ID(N'{dbName}') IS NOT NULL
            BEGIN
                {onlineClause}
                IF EXISTS (SELECT 1 FROM sys.databases WHERE name = N'{dbName}' AND source_database_id IS NULL)
                    ALTER DATABASE [{dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                DROP DATABASE [{dbName}];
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
            await querySession.ExecuteAsync(
                $"IF DB_ID(N'{dbName}') IS NOT NULL BEGIN ALTER DATABASE [{dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{dbName}]; END;",
                _ => { },
                CancellationToken.None);
        }
    }
}
