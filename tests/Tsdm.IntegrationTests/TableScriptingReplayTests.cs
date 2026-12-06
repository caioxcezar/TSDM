using System.Text;
using Microsoft.Data.SqlClient;
using Microsoft.SqlServer.Management.Common;
using Microsoft.SqlServer.Management.Smo;
using Tsdm.Core;
using Tsdm.Data;
using Tsdm.Scripting;
using Xunit;

namespace Tsdm.IntegrationTests;

/// <summary>O-27: SMO table definition replay and catalog comparison (OE-006 §7, §9, §11 #3, #5).</summary>
[Collection(nameof(SmoScriptingCollection))]
public class TableScriptingReplayTests
{
    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task OE006_3_CreateTableReplayMatchesColumnsIdentityDefaultsPkAndChecks(int port)
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var cancellation = TestContext.Current.CancellationToken;
        var profile = CreateProfile(port);
        await using var sql = await SqlConnections.OpenAsync(profile, password!, cancellation);

        string source = $"TsdmO27Src{Guid.NewGuid():N}";
        string target = $"TsdmO27Tgt{Guid.NewGuid():N}";
        var created = new List<string>();
        try
        {
            await CreateDatabasesAsync(sql, [source, target], created, cancellation);
            await SeedFixtureTablesAsync(sql, source, cancellation);

            var expected = await SnapshotTablesAsync(sql, cancellation);

            await using var scriptingConnection = CreateScriptingConnection(profile, source, password!);
            var server = new Server(new ServerConnection(scriptingConnection));

            string[] tableNames = ["Orders]Log", "CompositeKeyItems"];
            var scriptsWithoutUse = new List<string>();
            foreach (string tableName in tableNames)
            {
                // OE-006 #3: default CREATE To starts with USE [<db>] / GO and contains CREATE TABLE.
                string defaultScript = SmoScripter.ScriptTable(server, source, "o27", tableName, ScriptingSettings.Default, SmoDdlAction.Create);
                Assert.StartsWith($"USE [{source}]\nGO\n", defaultScript, StringComparison.Ordinal);
                string quotedName = "[" + tableName.Replace("]", "]]", StringComparison.Ordinal) + "]";
                Assert.Contains($"CREATE TABLE [o27].{quotedName}", defaultScript, StringComparison.Ordinal);

                // Replay the CREATE script (without USE so it targets the empty database).
                string replayScript = SmoScripter.ScriptTable(
                    server,
                    source,
                    "o27",
                    tableName,
                    ScriptingSettings.Default with { ScriptUseDatabase = false },
                    SmoDdlAction.Create);
                scriptsWithoutUse.Add(replayScript);
            }

            sql.ChangeDatabase(target);
            await ExecuteAsync(sql, "CREATE SCHEMA o27", cancellation);
            foreach (string script in scriptsWithoutUse)
                await ExecuteScriptAsync(sql, script, cancellation);

            var actual = await SnapshotTablesAsync(sql, cancellation);
            Assert.Equal(expected, actual);
        }
        finally
        {
            await DropDatabasesAsync(sql, created);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task OE006_5_DropAndCreateContainsDropBeforeCreateAndReplays(int port)
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var cancellation = TestContext.Current.CancellationToken;
        var profile = CreateProfile(port);
        await using var sql = await SqlConnections.OpenAsync(profile, password!, cancellation);

        string source = $"TsdmO27DropSrc{Guid.NewGuid():N}";
        string emptyTarget = $"TsdmO27DropTgt{Guid.NewGuid():N}";
        var created = new List<string>();
        try
        {
            await CreateDatabasesAsync(sql, [source, emptyTarget], created, cancellation);
            await SeedFixtureTablesAsync(sql, source, cancellation);

            var expected = await SnapshotTablesAsync(sql, cancellation);

            await using var scriptingConnection = CreateScriptingConnection(profile, source, password!);
            var server = new Server(new ServerConnection(scriptingConnection));

            string[] tableNames = ["Orders]Log", "CompositeKeyItems"];
            foreach (string tableName in tableNames)
            {
                // DROP To emits DROP TABLE without CREATE TABLE.
                string dropOnly = SmoScripter.ScriptTable(
                    server,
                    source,
                    "o27",
                    tableName,
                    ScriptingSettings.Default,
                    SmoDdlAction.Drop);
                Assert.Contains("DROP TABLE", dropOnly, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("CREATE TABLE", dropOnly, StringComparison.OrdinalIgnoreCase);

                string dropAndCreate = SmoScripter.ScriptTable(
                    server,
                    source,
                    "o27",
                    tableName,
                    ScriptingSettings.Default,
                    SmoDdlAction.DropAndCreate);

                // USE [<db>] appears once at the top, not duplicated before CREATE.
                Assert.StartsWith($"USE [{source}]\nGO\n", dropAndCreate, StringComparison.Ordinal);
                var batches = BatchSplitter.Split(dropAndCreate);
                Assert.Single(batches, b => b.Text.TrimStart().StartsWith("USE ", StringComparison.OrdinalIgnoreCase));

                // OE-006 #5: DROP statement appears before CREATE statement.
                int dropIndex = dropAndCreate.IndexOf("DROP TABLE", StringComparison.OrdinalIgnoreCase);
                int createIndex = dropAndCreate.IndexOf("CREATE TABLE", StringComparison.OrdinalIgnoreCase);
                Assert.True(dropIndex >= 0, "Expected DROP TABLE in DROP And CREATE script.");
                Assert.True(createIndex > dropIndex, "Expected DROP TABLE before CREATE TABLE.");

                // Replay DROP And CREATE directly against the source database (existing table).
                await ExecuteScriptAsync(sql, dropAndCreate, cancellation);
            }

            sql.ChangeDatabase(source);
            Assert.Equal(expected, await SnapshotTablesAsync(sql, cancellation));

            // With CheckObjectExistence on, DROP And CREATE also replays cleanly onto an empty database.
            sql.ChangeDatabase(emptyTarget);
            await ExecuteAsync(sql, "CREATE SCHEMA o27", cancellation);
            var guarded = ScriptingSettings.Default with { ScriptUseDatabase = false, CheckObjectExistence = true };
            foreach (string tableName in tableNames)
            {
                string guardedDropAndCreate = SmoScripter.ScriptTable(
                    server,
                    source,
                    "o27",
                    tableName,
                    guarded,
                    SmoDdlAction.DropAndCreate);
                int dropIndex = guardedDropAndCreate.IndexOf("DROP TABLE", StringComparison.OrdinalIgnoreCase);
                int createIndex = guardedDropAndCreate.IndexOf("CREATE TABLE", StringComparison.OrdinalIgnoreCase);
                Assert.True(dropIndex >= 0 && createIndex > dropIndex);

                await ExecuteScriptAsync(sql, guardedDropAndCreate, cancellation);
            }

            Assert.Equal(expected, await SnapshotTablesAsync(sql, cancellation));
        }
        finally
        {
            await DropDatabasesAsync(sql, created);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task O27_TableScriptingOptionsToggleIdentityPkDefaultsAndChecks(int port)
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var cancellation = TestContext.Current.CancellationToken;
        var profile = CreateProfile(port);
        await using var sql = await SqlConnections.OpenAsync(profile, password!, cancellation);

        string source = $"TsdmO27OptSrc{Guid.NewGuid():N}";
        string target = $"TsdmO27OptTgt{Guid.NewGuid():N}";
        var created = new List<string>();
        try
        {
            await CreateDatabasesAsync(sql, [source, target], created, cancellation);
            await SeedFixtureTablesAsync(sql, source, cancellation);

            await using var scriptingConnection = CreateScriptingConnection(profile, source, password!);
            var server = new Server(new ServerConnection(scriptingConnection));

            var stripped = ScriptingSettings.Default with
            {
                ScriptUseDatabase = false,
                IncludeIdentity = false,
                ScriptPrimaryKeys = false,
                ScriptDefaults = false,
                ScriptCheckConstraints = false
            };
            string script = SmoScripter.ScriptTable(server, source, "o27", "Orders]Log", stripped, SmoDdlAction.Create);
            Assert.DoesNotContain("IDENTITY(", script, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("PRIMARY KEY", script, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("DEFAULT", script, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("CHECK", script, StringComparison.OrdinalIgnoreCase);

            sql.ChangeDatabase(target);
            await ExecuteAsync(sql, "CREATE SCHEMA o27", cancellation);
            await ExecuteScriptAsync(sql, script, cancellation);

            Assert.Equal("0|0|0|0", await ScalarAsync(sql, """
                SELECT CONCAT(
                    (SELECT COUNT(*) FROM sys.identity_columns WHERE object_id = OBJECT_ID(N'o27.[Orders]]Log]')), '|',
                    (SELECT COUNT(*) FROM sys.key_constraints WHERE parent_object_id = OBJECT_ID(N'o27.[Orders]]Log]') AND type = 'PK'), '|',
                    (SELECT COUNT(*) FROM sys.default_constraints WHERE parent_object_id = OBJECT_ID(N'o27.[Orders]]Log]')), '|',
                    (SELECT COUNT(*) FROM sys.check_constraints WHERE parent_object_id = OBJECT_ID(N'o27.[Orders]]Log]')))
                """, cancellation));
        }
        finally
        {
            await DropDatabasesAsync(sql, created);
        }
    }

    private static ConnectionProfile CreateProfile(int port) =>
        new(FormattableString.Invariant($"127.0.0.1,{port}"), "sa")
        {
            TrustServerCertificate = true
        };

    private static SqlConnection CreateScriptingConnection(ConnectionProfile profile, string database, string password) =>
        new(new SqlConnectionStringBuilder
        {
            DataSource = profile.Server,
            InitialCatalog = database,
            UserID = profile.Login,
            Password = password,
            TrustServerCertificate = true,
            Pooling = false
        }.ConnectionString);

    private static async Task CreateDatabasesAsync(SqlConnection sql, string[] names, List<string> created, CancellationToken cancellation)
    {
        foreach (string name in names)
        {
            await ExecuteAsync(sql, $"CREATE DATABASE [{name}]", cancellation);
            created.Add(name);
        }
    }

    private static async Task DropDatabasesAsync(SqlConnection sql, List<string> created)
    {
        sql.ChangeDatabase("master");
        SqlPools.ClearBeforeRollbackImmediate();
        foreach (string name in created)
            await ExecuteAsync(sql, $"ALTER DATABASE [{name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{name}]", CancellationToken.None);
    }

    private static async Task SeedFixtureTablesAsync(SqlConnection sql, string database, CancellationToken cancellation)
    {
        sql.ChangeDatabase(database);
        foreach (string batch in FixtureBatches)
            await ExecuteAsync(sql, batch, cancellation);
    }

    private static async Task ExecuteScriptAsync(SqlConnection sql, string script, CancellationToken cancellation)
    {
        foreach (var batch in BatchSplitter.Split(script))
            await ExecuteAsync(sql, batch.Text, cancellation);
    }

    private static async Task ExecuteAsync(SqlConnection sql, string batch, CancellationToken cancellation)
    {
        await using var command = new SqlCommand(batch, sql);
        await command.ExecuteNonQueryAsync(cancellation);
    }

    private static async Task<object?> ScalarAsync(SqlConnection sql, string batch, CancellationToken cancellation)
    {
        await using var command = new SqlCommand(batch, sql);
        return await command.ExecuteScalarAsync(cancellation);
    }

    private static async Task<string[]> SnapshotTablesAsync(SqlConnection sql, CancellationToken cancellation)
    {
        var snapshots = new List<string>();
        foreach (string query in TableCatalogQueries)
        {
            await using var command = new SqlCommand(query + " FOR JSON PATH, INCLUDE_NULL_VALUES", sql);
            await using var reader = await command.ExecuteReaderAsync(cancellation);
            var json = new StringBuilder();
            while (await reader.ReadAsync(cancellation))
                json.Append(reader.GetString(0));
            snapshots.Add(json.ToString());
        }
        return snapshots.ToArray();
    }

    private static readonly string[] FixtureBatches =
    [
        "CREATE SCHEMA o27",
        """
        CREATE TABLE o27.[Orders]]Log] (
            OrderId bigint IDENTITY(100, 5) NOT NULL CONSTRAINT [PK_Orders]]Log] PRIMARY KEY CLUSTERED (OrderId ASC),
            CustomerCode varchar(12) NOT NULL CONSTRAINT DF_Orders_CustomerCode DEFAULT ('NEW'),
            Amount decimal(18, 4) NOT NULL CONSTRAINT DF_Orders_Amount DEFAULT (0.0000),
            TaxAmount AS (ROUND(Amount * 0.1, 4)) PERSISTED,
            Notes nvarchar(max) NULL,
            CreatedAt datetime2(3) NOT NULL CONSTRAINT DF_Orders_CreatedAt DEFAULT (SYSUTCDATETIME()),
            RowToken uniqueidentifier NOT NULL ROWGUIDCOL CONSTRAINT DF_Orders_RowToken DEFAULT (NEWID()),
            Payload varbinary(16) NULL,
            CONSTRAINT CK_Orders_Amount CHECK (Amount >= 0),
            CONSTRAINT CK_Orders_Code CHECK (LEN(CustomerCode) > 0)
        )
        """,
        """
        CREATE TABLE o27.CompositeKeyItems (
            TenantId int NOT NULL,
            [LineNo] smallint NOT NULL,
            Sku nvarchar(40) NOT NULL CONSTRAINT UQ_CompositeKeyItems_Sku UNIQUE,
            Quantity int NOT NULL CONSTRAINT DF_CompositeKeyItems_Qty DEFAULT (1),
            CONSTRAINT PK_CompositeKeyItems PRIMARY KEY NONCLUSTERED (TenantId ASC, [LineNo] DESC)
        )
        """,
        """
        ALTER TABLE o27.CompositeKeyItems WITH NOCHECK
            ADD CONSTRAINT CK_CompositeKeyItems_Qty CHECK (Quantity > 0)
        """
    ];

    private static readonly string[] TableCatalogQueries =
    [
        // Columns (types, lengths, precision, scale, nullability, identity, computed, rowguidcol)
        """
        SELECT t.name AS table_name, c.column_id, c.name AS column_name,
            TYPE_NAME(c.user_type_id) AS type_name, c.max_length, c.precision, c.scale,
            c.is_nullable, c.is_ansi_padded, c.is_rowguidcol, c.is_identity, c.is_computed
        FROM sys.tables t
        JOIN sys.columns c ON c.object_id = t.object_id
        WHERE SCHEMA_NAME(t.schema_id) = 'o27'
        ORDER BY t.name, c.column_id
        """,
        // Computed column definitions and persistence
        """
        SELECT t.name AS table_name, cc.name AS column_name, cc.definition, cc.is_persisted
        FROM sys.tables t
        JOIN sys.computed_columns cc ON cc.object_id = t.object_id
        WHERE SCHEMA_NAME(t.schema_id) = 'o27'
        ORDER BY t.name, cc.column_id
        """,
        // Identity seed, increment, not-for-replication
        """
        SELECT t.name AS table_name, ic.name AS column_name,
            CONVERT(bigint, ic.seed_value) AS seed_value,
            CONVERT(bigint, ic.increment_value) AS increment_value,
            ic.is_not_for_replication
        FROM sys.tables t
        JOIN sys.identity_columns ic ON ic.object_id = t.object_id
        WHERE SCHEMA_NAME(t.schema_id) = 'o27'
        ORDER BY t.name, ic.column_id
        """,
        // Default constraints
        """
        SELECT t.name AS table_name, COL_NAME(dc.parent_object_id, dc.parent_column_id) AS column_name,
            dc.name AS default_name, dc.definition
        FROM sys.tables t
        JOIN sys.default_constraints dc ON dc.parent_object_id = t.object_id
        WHERE SCHEMA_NAME(t.schema_id) = 'o27'
        ORDER BY t.name, dc.name
        """,
        // Primary key and unique key constraints with key column order and direction
        """
        SELECT t.name AS table_name, kc.name AS constraint_name, kc.type AS constraint_type,
            i.type_desc AS index_type, COL_NAME(ic.object_id, ic.column_id) AS column_name,
            ic.key_ordinal, ic.is_descending_key
        FROM sys.tables t
        JOIN sys.key_constraints kc ON kc.parent_object_id = t.object_id
        JOIN sys.indexes i ON i.object_id = kc.parent_object_id AND i.index_id = kc.unique_index_id
        JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
        WHERE SCHEMA_NAME(t.schema_id) = 'o27'
        ORDER BY t.name, kc.name, ic.key_ordinal
        """,
        // Check constraints (definition, trusted/untrusted, disabled, not-for-replication)
        """
        SELECT t.name AS table_name, cc.name AS constraint_name, cc.definition,
            cc.is_not_trusted, cc.is_disabled, cc.is_not_for_replication
        FROM sys.tables t
        JOIN sys.check_constraints cc ON cc.parent_object_id = t.object_id
        WHERE SCHEMA_NAME(t.schema_id) = 'o27'
        ORDER BY t.name, cc.name
        """
    ];
}
