using System.Globalization;
using System.Text;
using Microsoft.Data.SqlClient;
using Microsoft.SqlServer.Management.Common;
using Microsoft.SqlServer.Management.Smo;
using Tsdm.Core;
using Tsdm.Data;
using Tsdm.Scripting;
using Xunit;

namespace Tsdm.IntegrationTests;

/// <summary>O-28: SMO replay and catalog equivalence for indexes, foreign keys, triggers,
/// extended properties, and full database CREATE To replay (OE-006 §7, §9, §11 #4).</summary>
[Collection(nameof(SmoScriptingCollection))]
public class TableExtrasAndEquivalenceReplayTests
{
    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task OE006_4_FullDatabaseCreateToReplayMatchesAllCatalogMetadata(int port)
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var cancellation = TestContext.Current.CancellationToken;
        var profile = CreateProfile(port);
        await using var sql = await SqlConnections.OpenAsync(profile, password!, cancellation);

        string source = $"TsdmO28Src{Guid.NewGuid():N}";
        string target = $"TsdmO28Tgt{Guid.NewGuid():N}";
        var created = new List<string>();
        try
        {
            await CreateDatabasesAsync(sql, [source, target], created, cancellation);
            await SeedFixtureDatabaseAsync(sql, source, cancellation);

            var expected = await SnapshotCatalogAsync(sql, cancellation);

            await using var scriptingConnection = CreateScriptingConnection(profile, source, password!);
            var server = new Server(new ServerConnection(scriptingConnection));

            var fullSettings = ScriptingSettings.Default with
            {
                ScriptUseDatabase = false,
                ScriptIndexes = true,
                ScriptForeignKeys = true,
                ScriptTriggers = true,
                ScriptExtendedProperties = true
            };

            // Script every table, function, view and stored procedure in the fixture database with CREATE To.
            var scripts = new List<string>
            {
                SmoScripter.ScriptTable(server, source, "o28", "Categories", fullSettings, SmoDdlAction.Create),
                SmoScripter.ScriptTable(server, source, "o28", "Orders]Header", fullSettings, SmoDdlAction.Create),
                SmoScripter.ScriptTable(server, source, "o28", "OrderLines", fullSettings, SmoDdlAction.Create),
                SmoScripter.ScriptFunction(server, source, "o28", "FormatOrderKey", fullSettings, SmoDdlAction.Create),
                SmoScripter.ScriptFunction(server, source, "o28", "GetCategoryOrders", fullSettings, SmoDdlAction.Create),
                SmoScripter.ScriptView(server, source, "o28", "ActiveOrderSummary", fullSettings, SmoDdlAction.Create),
                SmoScripter.ScriptStoredProcedure(server, source, "o28", "GetOrdersForCategory", fullSettings, SmoDdlAction.Create)
            };

            sql.ChangeDatabase(target);
            await ExecuteAsync(sql, "CREATE SCHEMA o28", cancellation);
            foreach (string script in scripts)
                await ExecuteScriptAsync(sql, script, cancellation);

            var actual = await SnapshotCatalogAsync(sql, cancellation);
            Assert.Equal(expected.Length, actual.Length);
            for (int i = 0; i < expected.Length; i++)
            {
                Assert.True(
                    string.Equals(expected[i].Json, actual[i].Json, StringComparison.Ordinal),
                    $"Catalog mismatch in '{expected[i].Section}' on port {port}:\nExpected: {expected[i].Json}\nActual:   {actual[i].Json}");
            }

            // Smoke-check runtime execution of replayed objects on the target database.
            await ExecuteAsync(sql, """
                INSERT INTO o28.Categories (Code, IsActive) VALUES (N'BOOKS', 1);
                DECLARE @catId int = SCOPE_IDENTITY();
                INSERT INTO o28.[Orders]]Header] (TenantId, OrderNo, CategoryId, CustomerCode, TotalAmount, Status)
                VALUES (7, 101, @catId, 'ACME', 50.00, 1);
                """, cancellation);

            object? result = await ScalarAsync(sql, "EXEC o28.GetOrdersForCategory @CategoryId = 1", cancellation);
            Assert.Equal("7-101|BOOKS|55.0000", result);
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
    public async Task O28_DropAndCreateTableWithExtrasReplaysAndMatchesCatalog(int port)
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var cancellation = TestContext.Current.CancellationToken;
        var profile = CreateProfile(port);
        await using var sql = await SqlConnections.OpenAsync(profile, password!, cancellation);

        string source = $"TsdmO28DropSrc{Guid.NewGuid():N}";
        var created = new List<string>();
        try
        {
            await CreateDatabasesAsync(sql, [source], created, cancellation);
            await SeedFixtureDatabaseAsync(sql, source, cancellation);

            var expected = await SnapshotCatalogAsync(sql, cancellation);

            await using var scriptingConnection = CreateScriptingConnection(profile, source, password!);
            var server = new Server(new ServerConnection(scriptingConnection));

            var fullSettings = ScriptingSettings.Default with
            {
                ScriptIndexes = true,
                ScriptForeignKeys = true,
                ScriptTriggers = true,
                ScriptExtendedProperties = true
            };

            string dropAndCreate = SmoScripter.ScriptTable(server, source, "o28", "OrderLines", fullSettings, SmoDdlAction.DropAndCreate);
            int dropIndex = dropAndCreate.IndexOf("DROP TABLE", StringComparison.OrdinalIgnoreCase);
            int createIndex = dropAndCreate.IndexOf("CREATE TABLE", StringComparison.OrdinalIgnoreCase);
            Assert.True(dropIndex >= 0 && createIndex > dropIndex);
            Assert.Contains("IX_OrderLines_Header", dropAndCreate, StringComparison.Ordinal);
            Assert.Contains("FK_OrderLines_Header", dropAndCreate, StringComparison.Ordinal);
            Assert.Contains("TR_OrderLines_InsteadOfDelete", dropAndCreate, StringComparison.Ordinal);
            Assert.Contains("sp_addextendedproperty", dropAndCreate, StringComparison.OrdinalIgnoreCase);

            await ExecuteScriptAsync(sql, dropAndCreate, cancellation);

            sql.ChangeDatabase(source);
            var actual = await SnapshotCatalogAsync(sql, cancellation);
            Assert.Equal(expected.Length, actual.Length);
            for (int i = 0; i < expected.Length; i++)
            {
                Assert.True(
                    string.Equals(expected[i].Json, actual[i].Json, StringComparison.Ordinal),
                    $"Catalog mismatch after DROP And CREATE in '{expected[i].Section}' on port {port}:\nExpected: {expected[i].Json}\nActual:   {actual[i].Json}");
            }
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
    public async Task O28_TableExtrasOptionsToggleIndexesForeignKeysTriggersAndExtendedProperties(int port)
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var cancellation = TestContext.Current.CancellationToken;
        var profile = CreateProfile(port);
        await using var sql = await SqlConnections.OpenAsync(profile, password!, cancellation);

        string source = $"TsdmO28OptSrc{Guid.NewGuid():N}";
        string defaultTarget = $"TsdmO28OptDef{Guid.NewGuid():N}";
        string strippedTarget = $"TsdmO28OptStrip{Guid.NewGuid():N}";
        var created = new List<string>();
        try
        {
            await CreateDatabasesAsync(sql, [source, defaultTarget, strippedTarget], created, cancellation);
            await SeedFixtureDatabaseAsync(sql, source, cancellation);

            await using var scriptingConnection = CreateScriptingConnection(profile, source, password!);
            var server = new Server(new ServerConnection(scriptingConnection));

            // Captured OE-006 §7.2 defaults: ScriptIndexes=false, ScriptTriggers=false,
            // ScriptForeignKeys=true, ScriptExtendedProperties=true.
            var defaultReplay = ScriptingSettings.Default with { ScriptUseDatabase = false };
            string defaultCategories = SmoScripter.ScriptTable(server, source, "o28", "Categories", defaultReplay, SmoDdlAction.Create);
            string defaultOrders = SmoScripter.ScriptTable(server, source, "o28", "Orders]Header", defaultReplay, SmoDdlAction.Create);

            Assert.DoesNotContain("IX_Orders]]Header_Customer", defaultOrders, StringComparison.Ordinal);
            Assert.DoesNotContain("CREATE TRIGGER", defaultOrders, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("FK_OrdersHeader_Categories", defaultOrders, StringComparison.Ordinal);
            Assert.Contains("sp_addextendedproperty", defaultOrders, StringComparison.OrdinalIgnoreCase);

            sql.ChangeDatabase(defaultTarget);
            await ExecuteAsync(sql, "CREATE SCHEMA o28", cancellation);
            await ExecuteScriptAsync(sql, defaultCategories, cancellation);
            await ExecuteScriptAsync(sql, defaultOrders, cancellation);

            Assert.Equal("0|1|0", await ScalarAsync(sql, """
                SELECT CONCAT(
                    (SELECT COUNT(*) FROM sys.indexes WHERE object_id = OBJECT_ID(N'o28.[Orders]]Header]') AND is_primary_key = 0 AND is_unique_constraint = 0 AND index_id > 0), '|',
                    (SELECT COUNT(*) FROM sys.foreign_keys WHERE parent_object_id = OBJECT_ID(N'o28.[Orders]]Header]')), '|',
                    (SELECT COUNT(*) FROM sys.triggers WHERE parent_id = OBJECT_ID(N'o28.[Orders]]Header]')))
                """, cancellation));
            Assert.True(Convert.ToInt32(await ScalarAsync(sql, """
                SELECT COUNT(*) FROM sys.extended_properties
                WHERE class = 1 AND major_id = OBJECT_ID(N'o28.[Orders]]Header]')
                """, cancellation), CultureInfo.InvariantCulture) >= 2);

            // Explicitly disabling FKs and extended properties strips all four extras.
            var stripped = ScriptingSettings.Default with
            {
                ScriptUseDatabase = false,
                ScriptIndexes = false,
                ScriptForeignKeys = false,
                ScriptTriggers = false,
                ScriptExtendedProperties = false
            };
            string strippedOrders = SmoScripter.ScriptTable(server, source, "o28", "Orders]Header", stripped, SmoDdlAction.Create);
            Assert.DoesNotContain("IX_Orders]]Header_Customer", strippedOrders, StringComparison.Ordinal);
            Assert.DoesNotContain("FK_OrdersHeader_Categories", strippedOrders, StringComparison.Ordinal);
            Assert.DoesNotContain("CREATE TRIGGER", strippedOrders, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("sp_addextendedproperty", strippedOrders, StringComparison.OrdinalIgnoreCase);

            sql.ChangeDatabase(strippedTarget);
            await ExecuteAsync(sql, "CREATE SCHEMA o28", cancellation);
            await ExecuteScriptAsync(sql, strippedOrders, cancellation);

            Assert.Equal("0|0|0|0", await ScalarAsync(sql, """
                SELECT CONCAT(
                    (SELECT COUNT(*) FROM sys.indexes WHERE object_id = OBJECT_ID(N'o28.[Orders]]Header]') AND is_primary_key = 0 AND is_unique_constraint = 0 AND index_id > 0), '|',
                    (SELECT COUNT(*) FROM sys.foreign_keys WHERE parent_object_id = OBJECT_ID(N'o28.[Orders]]Header]')), '|',
                    (SELECT COUNT(*) FROM sys.triggers WHERE parent_id = OBJECT_ID(N'o28.[Orders]]Header]')), '|',
                    (SELECT COUNT(*) FROM sys.extended_properties WHERE class = 1 AND major_id = OBJECT_ID(N'o28.[Orders]]Header]')))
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

    private static async Task SeedFixtureDatabaseAsync(SqlConnection sql, string database, CancellationToken cancellation)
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

    private static async Task<(string Section, string Json)[]> SnapshotCatalogAsync(SqlConnection sql, CancellationToken cancellation)
    {
        var snapshots = new List<(string Section, string Json)>(CatalogQueries.Length);
        foreach (var (section, query) in CatalogQueries)
        {
            await using var command = new SqlCommand(query + " FOR JSON PATH, INCLUDE_NULL_VALUES", sql);
            await using var reader = await command.ExecuteReaderAsync(cancellation);
            var json = new StringBuilder();
            while (await reader.ReadAsync(cancellation))
                json.Append(reader.GetString(0));
            snapshots.Add((section, json.ToString()));
        }
        return snapshots.ToArray();
    }

    private static readonly string[] FixtureBatches =
    [
        "CREATE SCHEMA o28",
        """
        CREATE TABLE o28.Categories (
            CategoryId int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Categories PRIMARY KEY CLUSTERED (CategoryId ASC),
            ParentCategoryId int NULL CONSTRAINT FK_Categories_Parent REFERENCES o28.Categories(CategoryId),
            Code nvarchar(20) NOT NULL CONSTRAINT UQ_Categories_Code UNIQUE,
            IsActive bit NOT NULL CONSTRAINT DF_Categories_IsActive DEFAULT (1)
        );
        CREATE NONCLUSTERED INDEX IX_Categories_ActiveCode
            ON o28.Categories (Code ASC)
            INCLUDE (ParentCategoryId)
            WHERE IsActive = 1;
        """,
        """
        CREATE TABLE o28.[Orders]]Header] (
            TenantId int NOT NULL,
            OrderNo int NOT NULL,
            CategoryId int NOT NULL,
            CustomerCode varchar(16) NOT NULL CONSTRAINT DF_OrdersHeader_Customer DEFAULT ('GUEST'),
            TotalAmount decimal(18, 2) NOT NULL CONSTRAINT DF_OrdersHeader_Total DEFAULT (0.00),
            TaxAmount AS (ROUND(TotalAmount * 0.10, 2)) PERSISTED,
            Status tinyint NOT NULL CONSTRAINT DF_OrdersHeader_Status DEFAULT (1),
            CONSTRAINT [PK_Orders]]Header] PRIMARY KEY CLUSTERED (TenantId ASC, OrderNo DESC),
            CONSTRAINT CK_OrdersHeader_Total CHECK (TotalAmount >= 0),
            CONSTRAINT FK_OrdersHeader_Categories FOREIGN KEY (CategoryId)
                REFERENCES o28.Categories(CategoryId)
                ON DELETE CASCADE
                ON UPDATE NO ACTION
        );
        CREATE NONCLUSTERED INDEX [IX_Orders]]Header_Customer]
            ON o28.[Orders]]Header] (CustomerCode ASC, TotalAmount DESC)
            INCLUDE (Status);
        CREATE UNIQUE NONCLUSTERED INDEX IX_OrdersHeader_ActiveCategory
            ON o28.[Orders]]Header] (CategoryId ASC, OrderNo ASC)
            WHERE Status = 1;
        """,
        """
        CREATE TRIGGER [o28].[TR_OrdersHeader_Touch]
        ON [o28].[Orders]]Header]
        AFTER INSERT, UPDATE
        AS
        BEGIN
            -- Preserve trigger comment
            SET NOCOUNT ON;
        END
        """,
        """
        CREATE TRIGGER [o28].[TR_OrdersHeader_AuditDelete]
        ON [o28].[Orders]]Header]
        AFTER DELETE
        AS
        BEGIN
            SET NOCOUNT ON;
        END
        """,
        "DISABLE TRIGGER [o28].[TR_OrdersHeader_AuditDelete] ON [o28].[Orders]]Header]",
        """
        CREATE TABLE o28.OrderLines (
            LineId bigint IDENTITY(10, 1) NOT NULL CONSTRAINT PK_OrderLines PRIMARY KEY CLUSTERED (LineId ASC),
            TenantId int NOT NULL,
            OrderNo int NOT NULL,
            Quantity int NOT NULL CONSTRAINT DF_OrderLines_Qty DEFAULT (1)
        );
        CREATE NONCLUSTERED INDEX IX_OrderLines_Header
            ON o28.OrderLines (TenantId ASC, OrderNo DESC)
            INCLUDE (Quantity);
        ALTER TABLE o28.OrderLines WITH NOCHECK
            ADD CONSTRAINT FK_OrderLines_Header FOREIGN KEY (TenantId, OrderNo)
            REFERENCES o28.[Orders]]Header] (TenantId, OrderNo);
        ALTER TABLE o28.OrderLines NOCHECK CONSTRAINT FK_OrderLines_Header;
        """,
        """
        CREATE TRIGGER [o28].[TR_OrderLines_InsteadOfDelete]
        ON [o28].[OrderLines]
        INSTEAD OF DELETE
        AS
        BEGIN
            SET NOCOUNT ON;
        END
        """,
        """
        CREATE FUNCTION [o28].[FormatOrderKey](@TenantId int, @OrderNo int)
        RETURNS nvarchar(40)
        AS
        BEGIN
            -- Format composite order key
            RETURN CONCAT(@TenantId, N'-', @OrderNo);
        END
        """,
        """
        CREATE FUNCTION [o28].[GetCategoryOrders](@CategoryId int)
        RETURNS TABLE
        AS
        RETURN (
            SELECT TenantId, OrderNo, TotalAmount + TaxAmount AS GrossAmount
            FROM o28.[Orders]]Header]
            WHERE CategoryId = @CategoryId
        )
        """,
        """
        CREATE VIEW [o28].[ActiveOrderSummary]
        AS
        SELECT
            o28.FormatOrderKey(h.TenantId, h.OrderNo) AS OrderKey,
            c.CategoryId,
            c.Code AS CategoryCode,
            h.TotalAmount + h.TaxAmount AS GrossAmount
        FROM o28.[Orders]]Header] h
        JOIN o28.Categories c ON c.CategoryId = h.CategoryId
        WHERE h.Status = 1
        """,
        """
        CREATE PROCEDURE [o28].[GetOrdersForCategory]
            @CategoryId int
        AS
        BEGIN
            SET NOCOUNT ON;
            SELECT TOP (1) CONCAT(s.OrderKey, N'|', s.CategoryCode, N'|', CONVERT(varchar(32), g.GrossAmount))
            FROM o28.ActiveOrderSummary s
            JOIN o28.GetCategoryOrders(@CategoryId) g ON g.GrossAmount = s.GrossAmount
            WHERE s.CategoryId = @CategoryId
            ORDER BY s.OrderKey;
        END
        """,
        """
        EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Product categories hierarchy',
            @level0type=N'SCHEMA', @level0name=N'o28', @level1type=N'TABLE', @level1name=N'Categories';
        EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Unique category code',
            @level0type=N'SCHEMA', @level0name=N'o28', @level1type=N'TABLE', @level1name=N'Categories',
            @level2type=N'COLUMN', @level2name=N'Code';
        EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Active category lookup index',
            @level0type=N'SCHEMA', @level0name=N'o28', @level1type=N'TABLE', @level1name=N'Categories',
            @level2type=N'INDEX', @level2name=N'IX_Categories_ActiveCode';

        EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Order headers table',
            @level0type=N'SCHEMA', @level0name=N'o28', @level1type=N'TABLE', @level1name=N'Orders]Header';
        EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Net order total',
            @level0type=N'SCHEMA', @level0name=N'o28', @level1type=N'TABLE', @level1name=N'Orders]Header',
            @level2type=N'COLUMN', @level2name=N'TotalAmount';
        EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Customer search index',
            @level0type=N'SCHEMA', @level0name=N'o28', @level1type=N'TABLE', @level1name=N'Orders]Header',
            @level2type=N'INDEX', @level2name=N'IX_Orders]Header_Customer';
        EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Category FK with cascade delete',
            @level0type=N'SCHEMA', @level0name=N'o28', @level1type=N'TABLE', @level1name=N'Orders]Header',
            @level2type=N'CONSTRAINT', @level2name=N'FK_OrdersHeader_Categories';
        EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Non-negative total check',
            @level0type=N'SCHEMA', @level0name=N'o28', @level1type=N'TABLE', @level1name=N'Orders]Header',
            @level2type=N'CONSTRAINT', @level2name=N'CK_OrdersHeader_Total';
        EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Touch trigger on insert/update',
            @level0type=N'SCHEMA', @level0name=N'o28', @level1type=N'TABLE', @level1name=N'Orders]Header',
            @level2type=N'TRIGGER', @level2name=N'TR_OrdersHeader_Touch';

        EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Order line items',
            @level0type=N'SCHEMA', @level0name=N'o28', @level1type=N'TABLE', @level1name=N'OrderLines';
        EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Untrusted disabled composite FK',
            @level0type=N'SCHEMA', @level0name=N'o28', @level1type=N'TABLE', @level1name=N'OrderLines',
            @level2type=N'CONSTRAINT', @level2name=N'FK_OrderLines_Header';

        EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Formats composite order key',
            @level0type=N'SCHEMA', @level0name=N'o28', @level1type=N'FUNCTION', @level1name=N'FormatOrderKey';
        EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Returns orders for a category',
            @level0type=N'SCHEMA', @level0name=N'o28', @level1type=N'FUNCTION', @level1name=N'GetCategoryOrders';
        EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Summary of active orders',
            @level0type=N'SCHEMA', @level0name=N'o28', @level1type=N'VIEW', @level1name=N'ActiveOrderSummary';
        EXEC sys.sp_addextendedproperty @name=N'MS_Description', @value=N'Fetches top order for a category',
            @level0type=N'SCHEMA', @level0name=N'o28', @level1type=N'PROCEDURE', @level1name=N'GetOrdersForCategory';
        """
    ];

    private static readonly (string Section, string Query)[] CatalogQueries =
    [
        (
            "Tables and columns",
            """
            SELECT t.name AS table_name, c.column_id, c.name AS column_name,
                TYPE_NAME(c.user_type_id) AS type_name, c.max_length, c.precision, c.scale,
                c.is_nullable, c.is_ansi_padded, c.is_rowguidcol, c.is_identity, c.is_computed
            FROM sys.tables t
            JOIN sys.columns c ON c.object_id = t.object_id
            WHERE SCHEMA_NAME(t.schema_id) = 'o28'
            ORDER BY t.name, c.column_id
            """
        ),
        (
            "Computed columns",
            """
            SELECT t.name AS table_name, cc.name AS column_name, cc.definition, cc.is_persisted
            FROM sys.tables t
            JOIN sys.computed_columns cc ON cc.object_id = t.object_id
            WHERE SCHEMA_NAME(t.schema_id) = 'o28'
            ORDER BY t.name, cc.column_id
            """
        ),
        (
            "Identity columns",
            """
            SELECT t.name AS table_name, ic.name AS column_name,
                CONVERT(bigint, ic.seed_value) AS seed_value,
                CONVERT(bigint, ic.increment_value) AS increment_value,
                ic.is_not_for_replication
            FROM sys.tables t
            JOIN sys.identity_columns ic ON ic.object_id = t.object_id
            WHERE SCHEMA_NAME(t.schema_id) = 'o28'
            ORDER BY t.name, ic.column_id
            """
        ),
        (
            "Default constraints",
            """
            SELECT t.name AS table_name, COL_NAME(dc.parent_object_id, dc.parent_column_id) AS column_name,
                dc.name AS default_name, dc.definition
            FROM sys.tables t
            JOIN sys.default_constraints dc ON dc.parent_object_id = t.object_id
            WHERE SCHEMA_NAME(t.schema_id) = 'o28'
            ORDER BY t.name, dc.name
            """
        ),
        (
            "Key constraints",
            """
            SELECT t.name AS table_name, kc.name AS constraint_name, kc.type AS constraint_type,
                i.type_desc AS index_type, COL_NAME(ic.object_id, ic.column_id) AS column_name,
                ic.key_ordinal, ic.is_descending_key
            FROM sys.tables t
            JOIN sys.key_constraints kc ON kc.parent_object_id = t.object_id
            JOIN sys.indexes i ON i.object_id = kc.parent_object_id AND i.index_id = kc.unique_index_id
            JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
            WHERE SCHEMA_NAME(t.schema_id) = 'o28'
            ORDER BY t.name, kc.name, ic.key_ordinal
            """
        ),
        (
            "Check constraints",
            """
            SELECT t.name AS table_name, cc.name AS constraint_name, cc.definition,
                cc.is_not_trusted, cc.is_disabled, cc.is_not_for_replication
            FROM sys.tables t
            JOIN sys.check_constraints cc ON cc.parent_object_id = t.object_id
            WHERE SCHEMA_NAME(t.schema_id) = 'o28'
            ORDER BY t.name, cc.name
            """
        ),
        (
            "Non-key indexes",
            """
            SELECT t.name AS table_name, i.name AS index_name, i.type_desc, i.is_unique,
                i.has_filter, i.filter_definition, i.fill_factor, i.is_padded, i.ignore_dup_key,
                i.allow_row_locks, i.allow_page_locks,
                COL_NAME(ic.object_id, ic.column_id) AS column_name,
                ic.key_ordinal, ic.is_descending_key, ic.is_included_column
            FROM sys.tables t
            JOIN sys.indexes i ON i.object_id = t.object_id
            JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
            WHERE SCHEMA_NAME(t.schema_id) = 'o28'
              AND i.index_id > 0
              AND i.is_primary_key = 0
              AND i.is_unique_constraint = 0
            ORDER BY t.name, i.name, ic.is_included_column, ic.key_ordinal, COL_NAME(ic.object_id, ic.column_id)
            """
        ),
        (
            "Foreign keys",
            """
            SELECT OBJECT_NAME(fk.parent_object_id) AS table_name, fk.name AS fk_name,
                OBJECT_SCHEMA_NAME(fk.referenced_object_id) AS referenced_schema,
                OBJECT_NAME(fk.referenced_object_id) AS referenced_table,
                fk.delete_referential_action_desc, fk.update_referential_action_desc,
                fk.is_not_trusted, fk.is_disabled, fk.is_not_for_replication,
                fc.constraint_column_id,
                COL_NAME(fc.parent_object_id, fc.parent_column_id) AS parent_column,
                COL_NAME(fc.referenced_object_id, fc.referenced_column_id) AS referenced_column
            FROM sys.foreign_keys fk
            JOIN sys.foreign_key_columns fc ON fc.constraint_object_id = fk.object_id
            WHERE SCHEMA_NAME(fk.schema_id) = 'o28'
            ORDER BY table_name, fk.name, fc.constraint_column_id
            """
        ),
        (
            "Triggers",
            """
            SELECT OBJECT_NAME(tr.parent_id) AS table_name, tr.name AS trigger_name,
                tr.is_instead_of_trigger, tr.is_disabled, tr.is_not_for_replication,
                te.type_desc AS event_type, m.uses_ansi_nulls, m.uses_quoted_identifier,
                TRIM(CHAR(10) + CHAR(13) + ' ' FROM REPLACE(m.definition, CHAR(13), '')) AS normalized_definition
            FROM sys.triggers tr
            JOIN sys.tables t ON t.object_id = tr.parent_id
            JOIN sys.trigger_events te ON te.object_id = tr.object_id
            JOIN sys.sql_modules m ON m.object_id = tr.object_id
            WHERE SCHEMA_NAME(t.schema_id) = 'o28'
            ORDER BY table_name, tr.name, te.type_desc
            """
        ),
        (
            "Views, procedures and functions",
            """
            SELECT o.type, o.name AS object_name, m.uses_ansi_nulls, m.uses_quoted_identifier,
                TRIM(CHAR(10) + CHAR(13) + ' ' FROM REPLACE(m.definition, CHAR(13), '')) AS normalized_definition
            FROM sys.objects o
            JOIN sys.sql_modules m ON m.object_id = o.object_id
            WHERE SCHEMA_NAME(o.schema_id) = 'o28'
              AND o.type IN ('V', 'P', 'FN', 'IF', 'TF')
            ORDER BY o.type, o.name
            """
        ),
        (
            "Module parameters",
            """
            SELECT o.type, o.name AS object_name, p.parameter_id, p.name AS parameter_name,
                TYPE_NAME(p.user_type_id) AS type_name, p.max_length, p.precision, p.scale,
                p.is_output
            FROM sys.objects o
            JOIN sys.parameters p ON p.object_id = o.object_id
            WHERE SCHEMA_NAME(o.schema_id) = 'o28'
              AND o.type IN ('P', 'FN', 'IF', 'TF')
            ORDER BY o.type, o.name, p.parameter_id
            """
        ),
        (
            "Extended properties",
            """
            SELECT ep.class_desc,
                OBJECT_NAME(ep.major_id) AS major_name,
                CASE
                    WHEN ep.class = 1 AND ep.minor_id > 0 THEN COL_NAME(ep.major_id, ep.minor_id)
                    WHEN ep.class = 7 THEN (SELECT i.name FROM sys.indexes i WHERE i.object_id = ep.major_id AND i.index_id = ep.minor_id)
                    ELSE NULL
                END AS minor_name,
                ep.name AS property_name,
                CONVERT(nvarchar(4000), ep.value) AS property_value
            FROM sys.extended_properties ep
            WHERE (ep.class = 1 AND OBJECT_SCHEMA_NAME(ep.major_id) = 'o28')
               OR (ep.class = 7 AND OBJECT_SCHEMA_NAME(ep.major_id) = 'o28')
            ORDER BY ep.class_desc, major_name, minor_name, ep.name
            """
        )
    ];
}
