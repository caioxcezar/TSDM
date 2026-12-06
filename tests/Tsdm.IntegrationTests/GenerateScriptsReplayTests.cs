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

/// <summary>D-36: Generate Scripts runs SMO generation in dependency order and the script for the
/// entire database replays on an empty server (DLG-009 §7 rules 4–5, §11 #9).</summary>
[Collection(nameof(SmoScriptingCollection))]
public partial class GenerateScriptsReplayTests
{
    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task DLG009_9_EntireDatabaseToNewQueryWindowRecreatesTablesViewsAndProcedures(int port)
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var cancellation = TestContext.Current.CancellationToken;
        var profile = CreateProfile(port);
        await using var sql = await SqlConnections.OpenAsync(profile, password!, cancellation);

        string dbName = $"TsdmD36Db{Guid.NewGuid():N}";
        bool exists = false;
        try
        {
            await ExecuteAsync(sql, $"CREATE DATABASE [{dbName}]", cancellation);
            exists = true;
            await SeedAsync(sql, dbName, cancellation);
            var expected = await SnapshotCatalogAsync(sql, cancellation);
            sql.ChangeDatabase("master");

            // Wizard defaults for "Script entire database" with Open in new query window (DLG-009 §5).
            var selection = new GenerateScriptsSelectionSnapshot(dbName, GenerateScriptsSelectionMode.EntireDatabase, [], []);
            var options = CreateOptions(GenerateScriptsSelectionMode.EntireDatabase);
            var progress = new List<GenerateScriptsGenerationProgress>();
            var result = await GenerateAsync(profile, dbName, password!, selection, options, progress, cancellation);

            Assert.False(result.HasErrors);
            Assert.Equal(GenerateScriptsGenerationStage.GettingObjectList, progress[0].Stage);
            Assert.Contains(progress, p => p.Unit is { ObjectName: "uspGetOrders" });
            AssertCreatedBefore(result, "Customers", "Orders");
            AssertCreatedBefore(result, "fnTax", "Orders");
            AssertCreatedBefore(result, "Orders", "OrderLines");
            AssertCreatedBefore(result, "vCustomers", "vOrderTotals");
            AssertCreatedBefore(result, "fnOrdersFor", "uspGetOrders");
            AssertCreatedBefore(result, "vOrderTotals", "uspGetOrders");
            // Foreign keys follow every table, so the hr.Departments/hr.Employees cycle replays.
            int lastObject = result.Units.ToList().FindLastIndex(u => u.Kind == GenerateScriptsUnitKind.Object);
            int firstForeignKey = result.Units.ToList().FindIndex(u => u.Kind == GenerateScriptsUnitKind.ForeignKey);
            Assert.True(firstForeignKey > lastObject, "Foreign keys must follow every table.");
            Assert.Equal(4, result.Units.Count(u => u.Kind == GenerateScriptsUnitKind.ForeignKey));

            string script = result.ToScript();
            Assert.StartsWith("USE [master]\nGO\n", script, StringComparison.Ordinal);
            Assert.Contains($"CREATE DATABASE [{dbName}]", script, StringComparison.Ordinal);
            Assert.Contains($"USE [{dbName}]\nGO\n", script, StringComparison.Ordinal);

            // Replay on an empty server: drop the source and run the script top to bottom.
            await DropDatabaseAsync(sql, dbName);
            exists = false;
            await ExecuteScriptAsync(sql, script, cancellation);
            exists = true;

            sql.ChangeDatabase(dbName);
            var actual = await SnapshotCatalogAsync(sql, cancellation);
            AssertCatalogEqual(expected, actual, port);

            // The recreated objects run.
            await ExecuteAsync(sql, """
                INSERT dbo.Customers (CustomerId, Code, Name) VALUES (1, 'C1', N'Orlando');
                INSERT sales.Orders (OrderId, CustomerId, Amount) VALUES (10, 1, 100.00);
                INSERT sales.OrderLines (OrderId, LineNumber, Qty) VALUES (10, 1, 3);
                """, cancellation);
            object? total = await ScalarAsync(sql, "EXEC sales.uspGetOrders @CustomerId = 1", cancellation);
            Assert.Equal(110.00m, Convert.ToDecimal(total, CultureInfo.InvariantCulture));
        }
        finally
        {
            if (exists)
                await DropDatabaseAsync(sql, dbName);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task D36_DropAndCreateWithTriggersDropsInReverseOrderAndReplays(int port)
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var cancellation = TestContext.Current.CancellationToken;
        var profile = CreateProfile(port);
        await using var sql = await SqlConnections.OpenAsync(profile, password!, cancellation);

        string source = $"TsdmD36Src{Guid.NewGuid():N}";
        string target = $"TsdmD36Tgt{Guid.NewGuid():N}";
        var created = new List<string>();
        try
        {
            foreach (string name in new[] { source, target })
            {
                await ExecuteAsync(sql, $"CREATE DATABASE [{name}]", cancellation);
                created.Add(name);
            }
            await SeedAsync(sql, source, cancellation);
            await ExecuteAsync(sql, """
                CREATE TRIGGER sales.trOrdersAudit ON sales.Orders AFTER INSERT AS
                BEGIN
                    SET NOCOUNT ON;
                    UPDATE o SET Amount = o.Amount FROM sales.Orders o JOIN inserted i ON i.OrderId = o.OrderId;
                END
                """, cancellation);
            var expected = await SnapshotCatalogAsync(sql, cancellation);
            sql.ChangeDatabase("master");

            // Specific objects without the database: schemas, type, tables, views, functions, procedure.
            var selection = new GenerateScriptsSelectionSnapshot(
                source,
                GenerateScriptsSelectionMode.SpecificObjects,
                [
                    GenerateScriptsObjectCategory.Schemas,
                    GenerateScriptsObjectCategory.UserDefinedDataTypes,
                    GenerateScriptsObjectCategory.Tables,
                    GenerateScriptsObjectCategory.Views,
                    GenerateScriptsObjectCategory.UserDefinedFunctions,
                    GenerateScriptsObjectCategory.StoredProcedures
                ],
                []);
            var options = CreateOptions(GenerateScriptsSelectionMode.SpecificObjects) with
            {
                Advanced = CreateOptions(GenerateScriptsSelectionMode.SpecificObjects).Advanced with
                {
                    ScriptTriggers = true,
                    ScriptIndexes = true,
                    ScriptUseDatabase = false,
                    ScriptDropAndCreate = GenerateScriptsDropAndCreate.ScriptDropAndCreate,
                    CheckForObjectExistence = true
                }
            };
            var result = await GenerateAsync(profile, source, password!, selection, options, null, cancellation);
            Assert.False(result.HasErrors);
            Assert.DoesNotContain(result.Units, u => u.Kind == GenerateScriptsUnitKind.DatabaseContext);

            string script = result.ToScript();
            int dropTable = script.IndexOf("DROP TABLE", StringComparison.Ordinal);
            int dropForeignKey = script.IndexOf("DROP CONSTRAINT", StringComparison.Ordinal);
            int dropProcedure = script.IndexOf("DROP PROCEDURE", StringComparison.Ordinal);
            int createSchema = script.IndexOf("CREATE SCHEMA", StringComparison.Ordinal);
            int createTrigger = script.IndexOf("CREATE TRIGGER", StringComparison.Ordinal);
            int lastCreateTable = script.LastIndexOf("CREATE TABLE", StringComparison.Ordinal);
            Assert.True(dropForeignKey >= 0 && dropForeignKey < dropTable, "Foreign keys drop before tables.");
            Assert.True(dropProcedure >= 0 && dropProcedure < dropTable, "Procedures drop before tables.");
            Assert.True(dropTable < createSchema, "The DROP pass runs before the CREATE pass.");
            Assert.True(createTrigger > lastCreateTable, "DML triggers follow every table.");

            // The guarded script replays on an empty database and again over the replayed objects.
            sql.ChangeDatabase(target);
            await ExecuteScriptAsync(sql, script, cancellation);
            await ExecuteScriptAsync(sql, script, cancellation);
            var actual = await SnapshotCatalogAsync(sql, cancellation);
            AssertCatalogEqual(expected, actual, port);
        }
        finally
        {
            foreach (string name in created)
                await DropDatabaseAsync(sql, name);
        }
    }

    private static GenerateScriptsOptionsSnapshot CreateOptions(GenerateScriptsSelectionMode mode)
    {
        var model = new GenerateScriptsOptionsModel(mode, GenerateScriptsSourceTargetInfo.FromServerFacts(null))
        {
            Target = GenerateScriptsTargetKind.NewQueryWindow
        };
        return model.CreateSnapshot();
    }

    private static async Task<GenerateScriptsGenerationResult> GenerateAsync(
        ConnectionProfile profile,
        string database,
        string password,
        GenerateScriptsSelectionSnapshot selection,
        GenerateScriptsOptionsSnapshot options,
        List<GenerateScriptsGenerationProgress>? progress,
        CancellationToken cancellation)
    {
        var generator = new SmoGenerateScriptsGenerator(async token =>
        {
            var connection = CreateScriptingConnection(profile, database, password);
            await connection.OpenAsync(token);
            return connection;
        });
        var reporter = progress is null ? null : new SynchronousProgress(progress);
        return await generator.GenerateAsync(selection, options, reporter, cancellation);
    }

    private static void AssertCreatedBefore(GenerateScriptsGenerationResult result, string first, string second)
    {
        var units = result.Units.ToList();
        int firstIndex = units.FindIndex(u => u.ObjectName == first && u.Kind == GenerateScriptsUnitKind.Object);
        int secondIndex = units.FindIndex(u => u.ObjectName == second && u.Kind == GenerateScriptsUnitKind.Object);
        Assert.True(firstIndex >= 0 && secondIndex >= 0, $"Expected {first} and {second} in the output.");
        Assert.True(firstIndex < secondIndex, $"Expected {first} before {second}.");
    }

    private static void AssertCatalogEqual((string Section, string Json)[] expected, (string Section, string Json)[] actual, int port)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.True(
                string.Equals(expected[i].Json, actual[i].Json, StringComparison.Ordinal),
                $"Catalog mismatch in '{expected[i].Section}' on port {port}:\nExpected: {expected[i].Json}\nActual:   {actual[i].Json}");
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

    private static async Task SeedAsync(SqlConnection sql, string database, CancellationToken cancellation)
    {
        sql.ChangeDatabase(database);
        foreach (string batch in FixtureBatches)
            await ExecuteAsync(sql, batch, cancellation);
    }

    private static async Task DropDatabaseAsync(SqlConnection sql, string name)
    {
        sql.ChangeDatabase("master");
        SqlPools.ClearBeforeRollbackImmediate();
        await ExecuteAsync(sql, $"IF DB_ID(N'{name}') IS NOT NULL BEGIN ALTER DATABASE [{name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{name}]; END", CancellationToken.None);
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

    private sealed class SynchronousProgress(List<GenerateScriptsGenerationProgress> reports)
        : IProgress<GenerateScriptsGenerationProgress>
    {
        public void Report(GenerateScriptsGenerationProgress value)
        {
            lock (reports)
                reports.Add(value);
        }
    }

    private static readonly string[] FixtureBatches =
    [
        "CREATE SCHEMA sales",
        "CREATE SCHEMA hr",
        "CREATE TYPE dbo.Code FROM varchar(20) NOT NULL",
        """
        CREATE FUNCTION dbo.fnTax (@amount money) RETURNS money WITH SCHEMABINDING
        AS BEGIN RETURN @amount * 0.10; END
        """,
        """
        CREATE TABLE dbo.Customers (
            CustomerId int NOT NULL CONSTRAINT PK_Customers PRIMARY KEY,
            Code dbo.Code,
            Name nvarchar(100) NOT NULL CONSTRAINT DF_Customers_Name DEFAULT (N'')
        )
        """,
        """
        CREATE TABLE sales.Orders (
            OrderId int NOT NULL CONSTRAINT PK_Orders PRIMARY KEY,
            CustomerId int NOT NULL CONSTRAINT FK_Orders_Customers REFERENCES dbo.Customers (CustomerId),
            Amount money NOT NULL CONSTRAINT CK_Orders_Amount CHECK (Amount >= 0),
            Tax AS dbo.fnTax(Amount)
        );
        CREATE INDEX IX_Orders_Customer ON sales.Orders (CustomerId);
        """,
        """
        CREATE TABLE sales.OrderLines (
            OrderId int NOT NULL CONSTRAINT FK_OrderLines_Orders REFERENCES sales.Orders (OrderId) ON DELETE CASCADE,
            LineNumber int NOT NULL,
            Qty int NOT NULL,
            CONSTRAINT PK_OrderLines PRIMARY KEY (OrderId, LineNumber)
        )
        """,
        """
        CREATE TABLE hr.Departments (
            DepartmentId int NOT NULL CONSTRAINT PK_Departments PRIMARY KEY,
            ManagerId int NULL
        );
        CREATE TABLE hr.Employees (
            EmployeeId int NOT NULL CONSTRAINT PK_Employees PRIMARY KEY,
            DepartmentId int NOT NULL CONSTRAINT FK_Employees_Departments REFERENCES hr.Departments (DepartmentId)
        );
        ALTER TABLE hr.Departments ADD CONSTRAINT FK_Departments_Manager FOREIGN KEY (ManagerId) REFERENCES hr.Employees (EmployeeId);
        """,
        "CREATE VIEW dbo.vCustomers AS SELECT CustomerId, Name FROM dbo.Customers",
        """
        CREATE VIEW sales.vOrderTotals AS
        SELECT c.CustomerId, c.Name, SUM(o.Amount + o.Tax) AS Total
        FROM dbo.vCustomers AS c JOIN sales.Orders AS o ON o.CustomerId = c.CustomerId
        GROUP BY c.CustomerId, c.Name
        """,
        """
        CREATE FUNCTION sales.fnOrdersFor (@customerId int) RETURNS TABLE WITH SCHEMABINDING
        AS RETURN SELECT OrderId, Amount FROM sales.Orders WHERE CustomerId = @customerId
        """,
        """
        CREATE PROCEDURE sales.uspGetOrders @CustomerId int AS
        BEGIN
            SET NOCOUNT ON;
            SELECT t.Total FROM sales.vOrderTotals AS t
            WHERE t.CustomerId = @CustomerId AND EXISTS (SELECT 1 FROM sales.fnOrdersFor(@CustomerId));
        END
        """
    ];

    private static readonly (string Section, string Query)[] CatalogQueries =
    [
        ("schemas", "SELECT name FROM sys.schemas WHERE schema_id BETWEEN 5 AND 16383 ORDER BY name"),
        ("types", """
            SELECT SCHEMA_NAME(schema_id) AS s, name, TYPE_NAME(system_type_id) AS base, max_length, is_nullable
            FROM sys.types WHERE is_user_defined = 1 ORDER BY s, name
            """),
        ("objects", """
            SELECT SCHEMA_NAME(schema_id) AS s, name, type FROM sys.objects
            WHERE is_ms_shipped = 0 ORDER BY s, name
            """),
        ("columns", """
            SELECT OBJECT_SCHEMA_NAME(c.object_id) AS s, OBJECT_NAME(c.object_id) AS o, c.column_id, c.name,
                   TYPE_NAME(c.user_type_id) AS t, c.max_length, c.precision, c.scale, c.is_nullable,
                   c.is_identity, c.is_computed, cc.definition AS computed
            FROM sys.columns c JOIN sys.objects ob ON ob.object_id = c.object_id
            LEFT JOIN sys.computed_columns cc ON cc.object_id = c.object_id AND cc.column_id = c.column_id
            WHERE ob.is_ms_shipped = 0 AND ob.type IN ('U', 'V', 'IF', 'TF')
            ORDER BY s, o, c.column_id
            """),
        ("foreign_keys", """
            SELECT fk.name, OBJECT_SCHEMA_NAME(fk.parent_object_id) AS ps, OBJECT_NAME(fk.parent_object_id) AS p,
                   OBJECT_SCHEMA_NAME(fk.referenced_object_id) AS rs, OBJECT_NAME(fk.referenced_object_id) AS r,
                   fk.delete_referential_action, fk.update_referential_action, fk.is_disabled, fk.is_not_trusted,
                   (SELECT COL_NAME(fkc.parent_object_id, fkc.parent_column_id) AS c
                    FROM sys.foreign_key_columns fkc WHERE fkc.constraint_object_id = fk.object_id
                    ORDER BY fkc.constraint_column_id FOR JSON PATH) AS cols
            FROM sys.foreign_keys fk ORDER BY fk.name
            """),
        ("constraints", """
            SELECT name, definition FROM sys.check_constraints
            UNION ALL SELECT name, definition FROM sys.default_constraints
            ORDER BY name
            """),
        ("indexes", """
            SELECT OBJECT_SCHEMA_NAME(i.object_id) AS s, OBJECT_NAME(i.object_id) AS o, i.name, i.type_desc,
                   i.is_unique, i.is_primary_key,
                   (SELECT COL_NAME(ic.object_id, ic.column_id) AS c, ic.is_included_column
                    FROM sys.index_columns ic WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id
                    ORDER BY ic.key_ordinal, ic.index_column_id FOR JSON PATH) AS cols
            FROM sys.indexes i JOIN sys.objects ob ON ob.object_id = i.object_id
            WHERE ob.is_ms_shipped = 0 AND i.index_id > 0 ORDER BY s, o, i.name
            """),
        // With Check for object existence, SMO creates modules through sp_executesql and quotes
        // the header names, so brackets are ignored (the fixture bodies have none).
        ("modules", """
            SELECT OBJECT_SCHEMA_NAME(m.object_id) AS s, OBJECT_NAME(m.object_id) AS o,
                   TRIM(CHAR(10) + CHAR(13) + ' ' FROM REPLACE(REPLACE(REPLACE(m.definition, CHAR(13), ''), '[', ''), ']', '')) AS definition,
                   m.uses_ansi_nulls, m.uses_quoted_identifier, m.is_schema_bound
            FROM sys.sql_modules m JOIN sys.objects ob ON ob.object_id = m.object_id
            WHERE ob.is_ms_shipped = 0 ORDER BY s, o
            """)
    ];
}
