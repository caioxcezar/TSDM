using System.Text;
using Microsoft.Data.SqlClient;
using Microsoft.SqlServer.Management.Common;
using Microsoft.SqlServer.Management.Smo;
using Tsdm.Core;
using Tsdm.Data;
using Tsdm.Scripting;
using Xunit;

namespace Tsdm.IntegrationTests;

/// <summary>O-29: Module scripting action mapping, replay across object families, and encrypted module handling (OE-006 §5, §7, §9, §11 #6, #13).</summary>
[Collection(nameof(SmoScriptingCollection))]
public class ModuleScriptingReplayTests
{
    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task OE006_6_AlterStoredProcedurePreservesBodyAndCommentsAndReplays(int port)
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var cancellation = TestContext.Current.CancellationToken;
        var profile = CreateProfile(port);
        await using var sql = await SqlConnections.OpenAsync(profile, password!, cancellation);

        string source = $"TsdmO29Alter{Guid.NewGuid():N}";
        var created = new List<string>();
        try
        {
            await CreateDatabasesAsync(sql, [source], created, cancellation);
            await SeedFixtureAsync(sql, source, cancellation);

            await using var scriptingConnection = CreateScriptingConnection(profile, source, password!);
            var server = new Server(new ServerConnection(scriptingConnection));

            string alterScript = SmoScripter.ScriptStoredProcedure(
                server,
                source,
                "o29",
                "GetOrdersByCustomer",
                ScriptingSettings.Default,
                SmoDdlAction.Alter);

            Assert.StartsWith($"USE [{source}]\nGO\n", alterScript, StringComparison.Ordinal);

            // Find the procedure definition batch (skip USE and SET ANSI_NULLS / SET QUOTED_IDENTIFIER).
            var batches = BatchSplitter.Split(alterScript);
            var definitionBatch = batches.Last(b =>
                b.Text.Contains("GetOrdersByCustomer", StringComparison.Ordinal) &&
                !b.Text.TrimStart().StartsWith("USE ", StringComparison.OrdinalIgnoreCase));

            // Strip descriptive header comment block (/****** Object: ... ******/) if present.
            string bodyWithoutHeader = StripSmoHeaderComment(definitionBatch.Text);
            Assert.StartsWith("ALTER PROCEDURE", bodyWithoutHeader, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("CREATE PROCEDURE", bodyWithoutHeader, StringComparison.OrdinalIgnoreCase);

            // Original comments and body remain intact.
            Assert.Contains("-- Header comment for GetOrdersByCustomer", bodyWithoutHeader, StringComparison.Ordinal);
            Assert.Contains("/* Body comment: keep formatting intact */", bodyWithoutHeader, StringComparison.Ordinal);
            Assert.Contains("WHERE CustomerCode = @CustomerCode", bodyWithoutHeader, StringComparison.Ordinal);

            // Modify mode ignores CheckObjectExistence and never emits DROP.
            string modifyScript = SmoScripter.ScriptStoredProcedure(
                server,
                source,
                "o29",
                "GetOrdersByCustomer",
                ScriptingSettings.Default with { CheckObjectExistence = true },
                SmoDdlAction.Alter,
                forModify: true);
            Assert.DoesNotContain("DROP PROCEDURE", modifyScript, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("ALTER PROCEDURE", modifyScript, StringComparison.OrdinalIgnoreCase);

            // Replaying the ALTER script succeeds on the source database and keeps the procedure working.
            await ExecuteScriptAsync(sql, alterScript, cancellation);
            sql.ChangeDatabase(source);
            Assert.Equal("A100|42", await ScalarAsync(sql, "EXEC o29.GetOrdersByCustomer @CustomerCode = 'A100'", cancellation));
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
    public async Task OE006_13_EncryptedModulesReportTextIsEncryptedError(int port)
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var cancellation = TestContext.Current.CancellationToken;
        var profile = CreateProfile(port);
        await using var sql = await SqlConnections.OpenAsync(profile, password!, cancellation);

        string source = $"TsdmO29Enc{Guid.NewGuid():N}";
        var created = new List<string>();
        try
        {
            await CreateDatabasesAsync(sql, [source], created, cancellation);
            await SeedFixtureAsync(sql, source, cancellation);

            await using var scriptingConnection = CreateScriptingConnection(profile, source, password!);
            var server = new Server(new ServerConnection(scriptingConnection));

            foreach (SmoDdlAction action in new[] { SmoDdlAction.Create, SmoDdlAction.Alter, SmoDdlAction.CreateOrAlter, SmoDdlAction.DropAndCreate })
            {
                var ex = Assert.Throws<SmoScriptingException>(() =>
                    SmoScripter.ScriptStoredProcedure(server, source, "o29", "EncryptedProc", ScriptingSettings.Default, action));
                Assert.True(ex.IsEncrypted);
                Assert.Equal("Stored Procedure", ex.ObjectType);
                Assert.Equal("o29.EncryptedProc", ex.ObjectName);
                Assert.Equal("The text is encrypted.", ex.Reason);
                Assert.Contains("Script failed for Stored Procedure 'o29.EncryptedProc'.", ex.Message, StringComparison.Ordinal);
                Assert.Contains("text is encrypted", ex.Message, StringComparison.OrdinalIgnoreCase);
            }

            var viewEx = Assert.Throws<SmoScriptingException>(() =>
                SmoScripter.ScriptView(server, source, "o29", "EncryptedView", ScriptingSettings.Default, SmoDdlAction.Create));
            Assert.True(viewEx.IsEncrypted);
            Assert.Equal("View", viewEx.ObjectType);
            Assert.Equal("The text is encrypted.", viewEx.Reason);

            var funcEx = Assert.Throws<SmoScriptingException>(() =>
                SmoScripter.ScriptFunction(server, source, "o29", "EncryptedFunc", ScriptingSettings.Default, SmoDdlAction.Alter));
            Assert.True(funcEx.IsEncrypted);
            Assert.Equal("Function", funcEx.ObjectType);
            Assert.Equal("The text is encrypted.", funcEx.Reason);

            var trigEx = Assert.Throws<SmoScriptingException>(() =>
                SmoScripter.ScriptTrigger(server, source, "o29", "Orders", "TR_Orders_Encrypted", ScriptingSettings.Default, SmoDdlAction.Create));
            Assert.True(trigEx.IsEncrypted);
            Assert.Equal("Trigger", trigEx.ObjectType);
            Assert.Equal("The text is encrypted.", trigEx.Reason);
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
    public async Task O29_ModuleFamiliesReplayCreateAlterCreateOrAlterDropAndDropAndCreate(int port)
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var cancellation = TestContext.Current.CancellationToken;
        var profile = CreateProfile(port);
        await using var sql = await SqlConnections.OpenAsync(profile, password!, cancellation);

        string source = $"TsdmO29Src{Guid.NewGuid():N}";
        string target = $"TsdmO29Tgt{Guid.NewGuid():N}";
        var created = new List<string>();
        try
        {
            await CreateDatabasesAsync(sql, [source, target], created, cancellation);
            await SeedFixtureAsync(sql, source, cancellation);

            var expected = await SnapshotModulesAsync(sql, cancellation);

            // Prepare target with only the prerequisite schema and base tables (no modules).
            sql.ChangeDatabase(target);
            foreach (string batch in PrerequisiteBatches)
                await ExecuteAsync(sql, batch, cancellation);

            await using var scriptingConnection = CreateScriptingConnection(profile, source, password!);
            var server = new Server(new ServerConnection(scriptingConnection));
            var replaySettings = ScriptingSettings.Default with { ScriptUseDatabase = false };

            // Order respects dependencies: functions -> view -> procedure -> table trigger -> database trigger.
            (SmoObjectTarget Target, string AlterKeyword, string DropKeyword, string CommentMarker)[] modules =
            [
                (new SmoObjectTarget(SmoObjectFamily.ScalarFunction, source, "FormatOrderCode", "o29"),
                    "ALTER FUNCTION", "DROP FUNCTION", "-- Scalar function comment"),
                (new SmoObjectTarget(SmoObjectFamily.TableValuedFunction, source, "OrdersAboveAmount", "o29"),
                    "ALTER FUNCTION", "DROP FUNCTION", "-- Inline TVF comment"),
                (new SmoObjectTarget(SmoObjectFamily.View, source, "ActiveOrders", "o29"),
                    "ALTER VIEW", "DROP VIEW", "-- View comment"),
                (new SmoObjectTarget(SmoObjectFamily.StoredProcedure, source, "GetOrdersByCustomer", "o29"),
                    "ALTER PROCEDURE", "DROP PROCEDURE", "-- Header comment for GetOrdersByCustomer"),
                (new SmoObjectTarget(SmoObjectFamily.Trigger, source, "TR_Orders_Audit", ParentSchemaName: "o29", ParentObjectName: "Orders"),
                    "ALTER TRIGGER", "DROP TRIGGER", "-- DML trigger comment"),
                (new SmoObjectTarget(SmoObjectFamily.DatabaseTrigger, source, "TR_Database_Audit"),
                    "ALTER TRIGGER", "DROP TRIGGER", "-- Database DDL trigger comment")
            ];

            // 1. CREATE replay onto empty target and verify catalog metadata matches.
            foreach (var item in modules)
            {
                string createScript = SmoScripter.ScriptObject(server, item.Target, replaySettings, SmoDdlAction.Create);
                await ExecuteScriptAsync(sql, createScript, cancellation);
            }

            Assert.Equal(expected, await SnapshotModulesAsync(sql, cancellation));

            // 2. ALTER replay onto target (preserving comments).
            foreach (var item in modules)
            {
                string alterScript = SmoScripter.ScriptObject(server, item.Target, replaySettings, SmoDdlAction.Alter);
                Assert.Contains(item.AlterKeyword, alterScript, StringComparison.OrdinalIgnoreCase);
                Assert.Contains(item.CommentMarker, alterScript, StringComparison.Ordinal);
                await ExecuteScriptAsync(sql, alterScript, cancellation);
            }

            Assert.Equal(expected, await SnapshotModulesAsync(sql, cancellation));

            // 3. CREATE OR ALTER replay onto target (existing objects).
            foreach (var item in modules)
            {
                string createOrAlterScript = SmoScripter.ScriptObject(server, item.Target, replaySettings, SmoDdlAction.CreateOrAlter);
                Assert.Contains("CREATE OR ALTER", createOrAlterScript, StringComparison.OrdinalIgnoreCase);
                await ExecuteScriptAsync(sql, createOrAlterScript, cancellation);
            }

            Assert.Equal(expected, await SnapshotModulesAsync(sql, cancellation));

            // 4. DROP And CREATE replay onto target (verify DROP before CREATE and single USE batch with default settings).
            foreach (var item in modules)
            {
                string dropAndCreateDefault = SmoScripter.ScriptObject(server, item.Target, ScriptingSettings.Default, SmoDdlAction.DropAndCreate);
                Assert.StartsWith($"USE [{source}]\nGO\n", dropAndCreateDefault, StringComparison.Ordinal);
                var defaultBatches = BatchSplitter.Split(dropAndCreateDefault);
                Assert.Single(defaultBatches, b => b.Text.TrimStart().StartsWith("USE ", StringComparison.OrdinalIgnoreCase));

                int dropIdx = dropAndCreateDefault.IndexOf(item.DropKeyword, StringComparison.OrdinalIgnoreCase);
                int createIdx = dropAndCreateDefault.IndexOf("CREATE ", StringComparison.OrdinalIgnoreCase);
                Assert.True(dropIdx >= 0 && createIdx > dropIdx, $"Expected {item.DropKeyword} before CREATE for {item.Target.DisplayName}.");

                string dropAndCreateReplay = SmoScripter.ScriptObject(server, item.Target, replaySettings, SmoDdlAction.DropAndCreate);
                await ExecuteScriptAsync(sql, dropAndCreateReplay, cancellation);
            }

            Assert.Equal(expected, await SnapshotModulesAsync(sql, cancellation));

            // 5. DROP (in reverse dependency order) and guarded DROP replay.
            var guardedDrop = replaySettings with { CheckObjectExistence = true };
            foreach (var item in modules.Reverse())
            {
                string dropScript = SmoScripter.ScriptObject(server, item.Target, replaySettings, SmoDdlAction.Drop);
                Assert.Contains(item.DropKeyword, dropScript, StringComparison.OrdinalIgnoreCase);
                await ExecuteScriptAsync(sql, dropScript, cancellation);

                // Re-running guarded DROP on already-dropped module succeeds idempotently.
                string idempotentDrop = SmoScripter.ScriptObject(server, item.Target, guardedDrop, SmoDdlAction.Drop);
                await ExecuteScriptAsync(sql, idempotentDrop, cancellation);
            }

            Assert.Equal(0, await ScalarAsync(sql, """
                SELECT COUNT(*) FROM sys.objects
                WHERE SCHEMA_NAME(schema_id) = 'o29' AND type IN ('V', 'P', 'FN', 'IF', 'TF', 'TR')
                """, cancellation));
            Assert.Equal(0, await ScalarAsync(sql, """
                SELECT COUNT(*) FROM sys.triggers
                WHERE parent_class = 0 AND name = 'TR_Database_Audit'
                """, cancellation));
        }
        finally
        {
            await DropDatabasesAsync(sql, created);
        }
    }

    private static string StripSmoHeaderComment(string batch)
    {
        string trimmed = batch.TrimStart();
        if (trimmed.StartsWith("/******", StringComparison.Ordinal))
        {
            int end = trimmed.IndexOf("******/", StringComparison.Ordinal);
            if (end >= 0)
                return trimmed[(end + "******/".Length)..].TrimStart();
        }
        return trimmed;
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

    private static async Task SeedFixtureAsync(SqlConnection sql, string database, CancellationToken cancellation)
    {
        sql.ChangeDatabase(database);
        foreach (string batch in PrerequisiteBatches.Concat(ModuleBatches).Concat(EncryptedModuleBatches))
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

    private static async Task<string[]> SnapshotModulesAsync(SqlConnection sql, CancellationToken cancellation)
    {
        var snapshots = new List<string>();
        foreach (string query in ModuleCatalogQueries)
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

    private static readonly string[] PrerequisiteBatches =
    [
        "CREATE SCHEMA o29",
        """
        CREATE TABLE o29.Orders (
            OrderId int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_O29_Orders PRIMARY KEY,
            CustomerCode varchar(16) NOT NULL,
            Amount int NOT NULL
        )
        """,
        """
        CREATE TABLE o29.AuditLog (
            AuditId int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_O29_AuditLog PRIMARY KEY,
            Note nvarchar(100) NOT NULL
        )
        """,
        "INSERT INTO o29.Orders (CustomerCode, Amount) VALUES ('A100', 42)"
    ];

    private static readonly string[] ModuleBatches =
    [
        """
        CREATE FUNCTION o29.FormatOrderCode(@code varchar(16))
        RETURNS varchar(20)
        AS
        BEGIN
            -- Scalar function comment
            RETURN UPPER(@code);
        END
        """,
        """
        CREATE FUNCTION o29.OrdersAboveAmount(@minAmount int)
        RETURNS TABLE
        AS
        RETURN
        (
            -- Inline TVF comment
            SELECT OrderId, CustomerCode, Amount
            FROM o29.Orders
            WHERE Amount >= @minAmount
        )
        """,
        """
        CREATE VIEW o29.ActiveOrders
        AS
            -- View comment
            SELECT OrderId, o29.FormatOrderCode(CustomerCode) AS CustomerCode, Amount
            FROM o29.Orders
            WHERE Amount > 0
        """,
        """
        CREATE PROCEDURE o29.GetOrdersByCustomer
            @CustomerCode varchar(16)
        AS
        BEGIN
            -- Header comment for GetOrdersByCustomer
            SET NOCOUNT ON;
            /* Body comment: keep formatting intact */
            SELECT CONCAT(CustomerCode, '|', Amount)
            FROM o29.ActiveOrders
            WHERE CustomerCode = @CustomerCode;
        END
        """,
        """
        CREATE TRIGGER o29.TR_Orders_Audit
        ON o29.Orders
        AFTER INSERT
        AS
        BEGIN
            -- DML trigger comment
            SET NOCOUNT ON;
            INSERT INTO o29.AuditLog (Note)
            SELECT CustomerCode FROM inserted;
        END
        """,
        """
        CREATE TRIGGER TR_Database_Audit
        ON DATABASE
        FOR CREATE_SYNONYM
        AS
        BEGIN
            -- Database DDL trigger comment
            SET NOCOUNT ON;
        END
        """
    ];

    private static readonly string[] EncryptedModuleBatches =
    [
        """
        CREATE PROCEDURE o29.EncryptedProc
        WITH ENCRYPTION
        AS
        BEGIN
            SELECT 1;
        END
        """,
        """
        CREATE VIEW o29.EncryptedView
        WITH ENCRYPTION
        AS
        SELECT OrderId FROM o29.Orders
        """,
        """
        CREATE FUNCTION o29.EncryptedFunc(@x int)
        RETURNS int
        WITH ENCRYPTION
        AS
        BEGIN
            RETURN @x + 1;
        END
        """,
        """
        CREATE TRIGGER o29.TR_Orders_Encrypted
        ON o29.Orders
        WITH ENCRYPTION
        AFTER DELETE
        AS
        BEGIN
            SET NOCOUNT ON;
        END
        """
    ];

    private static readonly string[] ModuleCatalogQueries =
    [
        // Non-encrypted schema-scoped modules: type, ANSI settings, nullability/definition presence
        """
        SELECT o.name, o.type, m.uses_ansi_nulls, m.uses_quoted_identifier, m.is_schema_bound
        FROM sys.objects o
        JOIN sys.sql_modules m ON m.object_id = o.object_id
        WHERE SCHEMA_NAME(o.schema_id) = 'o29'
          AND o.type IN ('V', 'P', 'FN', 'IF', 'TF', 'TR')
          AND m.definition IS NOT NULL
        ORDER BY o.type, o.name
        """,
        // Parameters of procedures and functions
        """
        SELECT o.name AS object_name, o.type, p.parameter_id, p.name AS param_name,
            TYPE_NAME(p.user_type_id) AS type_name, p.max_length, p.is_output, p.has_default_value
        FROM sys.objects o
        JOIN sys.parameters p ON p.object_id = o.object_id
        JOIN sys.sql_modules m ON m.object_id = o.object_id
        WHERE SCHEMA_NAME(o.schema_id) = 'o29'
          AND o.type IN ('P', 'FN', 'IF', 'TF')
          AND m.definition IS NOT NULL
        ORDER BY o.name, p.parameter_id
        """,
        // View and TVF columns
        """
        SELECT o.name AS object_name, o.type, c.column_id, c.name AS column_name,
            TYPE_NAME(c.user_type_id) AS type_name, c.max_length, c.is_nullable
        FROM sys.objects o
        JOIN sys.columns c ON c.object_id = o.object_id
        JOIN sys.sql_modules m ON m.object_id = o.object_id
        WHERE SCHEMA_NAME(o.schema_id) = 'o29'
          AND o.type IN ('V', 'IF', 'TF')
          AND m.definition IS NOT NULL
        ORDER BY o.name, c.column_id
        """,
        // DML and database DDL triggers (non-encrypted)
        """
        SELECT t.name, t.parent_class_desc, t.is_disabled, t.is_instead_of_trigger,
            m.uses_ansi_nulls, m.uses_quoted_identifier
        FROM sys.triggers t
        JOIN sys.sql_modules m ON m.object_id = t.object_id
        WHERE m.definition IS NOT NULL
          AND (t.name = 'TR_Database_Audit' OR OBJECT_SCHEMA_NAME(t.parent_id) = 'o29')
        ORDER BY t.parent_class, t.name
        """
    ];
}
