using Microsoft.Data.SqlClient;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.IntegrationTests;

public class TableDesignerIntegrationTests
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

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task D32_RelationshipDraftAppliesInTheTableDatabase(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port);
        await using var admin = await explorer.OpenScriptingConnectionAsync(token);
        var dbName = $"tsdm_d32_{Guid.NewGuid():N}";
        await Execute(admin, $"CREATE DATABASE [{dbName}];", token);
        try
        {
            await admin.ChangeDatabaseAsync(dbName, token);
            await Execute(admin, "CREATE TABLE dbo.Accounts (Id int PRIMARY KEY); CREATE TABLE dbo.Customers (Id int NOT NULL);", token);
            await using var session = await explorer.OpenTableDesignerSessionAsync(dbName, token);
            var table = Assert.IsType<TableDesignerTable>(await session.LoadTableAsync("dbo", "Customers", token));
            var tables = await session.LoadRelationshipTablesAsync(token);
            Assert.Contains(tables, candidate => candidate.Name == "Accounts" && candidate.Columns.SequenceEqual(["Id"]));
            var model = TableDesignerModel.OpenExisting("srv", dbName, "dbo", "Customers", table);
            var draft = new TableDesignerForeignKey("FK_Customers_Accounts", "dbo", "Customers", ["Id"],
                "dbo", "Accounts", ["Id"], DeleteAction: "CASCADE", Description: "Customer's account");
            model.SetRelationshipChanges([new(null, draft)], []);
            await session.SaveChangesAsync("dbo", "Customers", TableDesignerScript.PlanChanges(model).Batches, 30, token);

            var source = await session.LoadRecreationSourceAsync("dbo", "Customers", token);
            var stored = Assert.Single(source!.ForeignKeys!);
            Assert.Equal("CASCADE", stored.DeleteAction);
            Assert.Equal(["Id"], stored.Columns);
            Assert.Equal("Customer's account", Assert.Single(source.ExtendedProperties!, property =>
                property.Level2Name == stored.Name).Value);

            model.CompleteSave("Customers");
            model.SetRelationshipChanges([new(stored, null)], source.ExtendedProperties!);
            await session.SaveChangesAsync("dbo", "Customers", TableDesignerScript.PlanChanges(model).Batches, 30, token);
            Assert.Empty((await session.LoadRecreationSourceAsync("dbo", "Customers", token))!.ForeignKeys!);
        }
        finally
        {
            await DropDatabase(admin, dbName);
        }
    }

    private static TableDesignerModel CustomersModel(string databaseName)
    {
        var model = new TableDesignerModel("srv", databaseName, TableDesignerModel.DefaultNewTableName(1));
        model.CommitColumnName(0, "CustomerId");
        model.CommitDataType(0, "int");
        model.SetIsIdentity(0, true);
        model.SelectRow(0);
        model.TogglePrimaryKey();
        model.CommitColumnName(1, "Name");
        model.CommitDataType(1, "nvarchar(50)");
        model.SetDescription(1, "Customer's name");
        model.TableName = "Customers";
        return model;
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task DLG008_7_SaveNewTableCreatesTableWithPrimaryKeyInTargetDatabase(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port);
        await using var admin = await explorer.OpenScriptingConnectionAsync(token);
        var dbName = $"tsdm_d28_{Guid.NewGuid():N}";
        await Execute(admin, $"CREATE DATABASE [{dbName}];", token);
        try
        {
            var model = CustomersModel(dbName);
            await using (var session = await explorer.OpenTableDesignerSessionAsync(dbName, token))
                await session.ExecuteInTransactionAsync(TableDesignerScript.NewTableBatches(model), 30, token);

            await admin.ChangeDatabaseAsync(dbName, token);
            Assert.Equal("PK_Customers", await Scalar(admin, """
                SELECT kc.name FROM sys.key_constraints AS kc
                WHERE kc.parent_object_id = OBJECT_ID(N'dbo.Customers') AND kc.type = 'PK';
                """, token));
            Assert.Equal("CustomerId", await Scalar(admin, """
                SELECT c.name FROM sys.index_columns AS ic
                JOIN sys.indexes AS i ON i.object_id = ic.object_id AND i.index_id = ic.index_id
                JOIN sys.columns AS c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
                WHERE i.object_id = OBJECT_ID(N'dbo.Customers') AND i.is_primary_key = 1 AND i.type = 1;
                """, token));
            Assert.Equal(false, await Scalar(admin,
                "SELECT is_nullable FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Customers') AND name = N'CustomerId';", token));
            Assert.Equal(true, await Scalar(admin,
                "SELECT is_identity FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Customers') AND name = N'CustomerId';", token));
            Assert.Equal("Customer's name", await Scalar(admin, """
                SELECT CONVERT(nvarchar(4000), ep.value) FROM sys.extended_properties AS ep
                JOIN sys.columns AS c ON c.object_id = ep.major_id AND c.column_id = ep.minor_id
                WHERE ep.major_id = OBJECT_ID(N'dbo.Customers') AND c.name = N'Name' AND ep.name = N'MS_Description';
                """, token));
            await admin.ChangeDatabaseAsync("master", token);
        }
        finally
        {
            await DropDatabase(admin, dbName);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task DLG008_11_FailingSaveRollsBackTheWholeCreation(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port);
        await using var admin = await explorer.OpenScriptingConnectionAsync(token);
        var dbName = $"tsdm_d28_{Guid.NewGuid():N}";
        await Execute(admin, $"CREATE DATABASE [{dbName}];", token);
        try
        {
            var batches = TableDesignerScript.NewTableBatches(CustomersModel(dbName)).ToList();
            batches.Add("ALTER TABLE dbo.Customers ADD CONSTRAINT PK_Again PRIMARY KEY CLUSTERED (Missing)\n");

            await using (var session = await explorer.OpenTableDesignerSessionAsync(dbName, token))
            {
                var failure = await Assert.ThrowsAsync<TableDesignerBatchException>(
                    () => session.ExecuteInTransactionAsync(batches, 30, token));
                Assert.IsType<SqlException>(failure.InnerException);
            }

            await admin.ChangeDatabaseAsync(dbName, token);
            Assert.Null(await Scalar(admin, "SELECT OBJECT_ID(N'dbo.Customers');", token));
            await admin.ChangeDatabaseAsync("master", token);
        }
        finally
        {
            await DropDatabase(admin, dbName);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task DLG008_8_DesignLoadsMetadataAndAppendPreservesTableIdentityAndData(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port);
        await using var admin = await explorer.OpenScriptingConnectionAsync(token);
        var dbName = $"tsdm_d29_{Guid.NewGuid():N}";
        await Execute(admin, $"CREATE DATABASE [{dbName}];", token);
        try
        {
            await admin.ChangeDatabaseAsync(dbName, token);
            await Execute(admin, "CREATE TYPE dbo.Label FROM nvarchar(20);", token);
            await Execute(admin, """
                CREATE TABLE dbo.Customers (
                    CustomerId int IDENTITY (4, 2) NOT NULL CONSTRAINT CustomerKey PRIMARY KEY NONCLUSTERED,
                    Name nvarchar(50) NULL CONSTRAINT DefaultCustomerName DEFAULT (N'Unknown'),
                    Label dbo.Label NULL,
                    [Name Length] AS len(Name) PERSISTED);
                CREATE INDEX IX_Customers_Name ON dbo.Customers(Name);
                EXEC sys.sp_addextendedproperty N'MS_Description', N'Customer name',
                    N'SCHEMA', N'dbo', N'TABLE', N'Customers', N'COLUMN', N'Name';
                INSERT INTO dbo.Customers(Name) VALUES (N'Ada');
                """, token);
            var objectId = await Scalar(admin, "SELECT OBJECT_ID(N'dbo.Customers');", token);

            await using var session = await explorer.OpenTableDesignerSessionAsync(dbName, token);
            var table = Assert.IsType<TableDesignerTable>(await session.LoadTableAsync("dbo", "Customers", token));
            Assert.False(table.IsReadOnly);
            Assert.Equal("CustomerKey", table.PrimaryKeyName);
            Assert.Equal(["CustomerId"], table.PrimaryKeyColumns);
            Assert.Collection(table.Columns,
                id =>
                {
                    Assert.Equal("CustomerId", id.Name);
                    Assert.True(id.IsIdentity);
                    Assert.Equal(4, id.IdentitySeed);
                    Assert.Equal(2, id.IdentityIncrement);
                },
                name =>
                {
                    Assert.Equal("nvarchar(50)", name.DataType);
                    Assert.Equal("DefaultCustomerName", name.DefaultConstraint);
                    Assert.Equal("Customer name", name.Description);
                },
                label => Assert.Equal("Label:dbo", label.DataType),
                computed =>
                {
                    Assert.NotEmpty(computed.ComputedFormula);
                    Assert.True(computed.IsPersisted);
                });

            var model = TableDesignerModel.OpenExisting("srv", dbName, "dbo", "Customers", table);
            model.CommitColumnName(4, "Email");
            model.CommitDataType(4, "nvarchar(256)");
            var plan = TableDesignerScript.PlanChanges(model);
            Assert.False(plan.RequiresRecreation);
            Assert.Equal("ALTER TABLE dbo.Customers ADD Email nvarchar(256) NULL\n", Assert.Single(plan.Batches));
            await session.SaveChangesAsync(model.SchemaName, model.TableName, plan.Batches, 30, token);

            Assert.Equal(objectId, await Scalar(admin, "SELECT OBJECT_ID(N'dbo.Customers');", token));
            Assert.Equal("Ada", await Scalar(admin, "SELECT Name FROM dbo.Customers WHERE CustomerId = 4;", token));
            Assert.Equal((short)512, await Scalar(admin, "SELECT COL_LENGTH(N'dbo.Customers', N'Email');", token));
            Assert.Equal(2, await Scalar(admin, """
                SELECT COUNT(*) FROM sys.indexes
                WHERE object_id = OBJECT_ID(N'dbo.Customers') AND name IN (N'CustomerKey', N'IX_Customers_Name');
                """, token));
        }
        finally
        {
            await DropDatabase(admin, dbName);
        }
    }

    [Theory]
    [InlineData(15417, false)]
    [InlineData(15417, true)]
    [InlineData(15422, false)]
    [InlineData(15422, true)]
    [InlineData(15425, false)]
    [InlineData(15425, true)]
    public async Task DLG008_8_AppendWithDefaultCanBeSavedAndItsDefaultRemovedInTheNextSave(int port, bool rename)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port);
        await using var admin = await explorer.OpenScriptingConnectionAsync(token);
        var dbName = $"tsdm_d29_{Guid.NewGuid():N}";
        await Execute(admin, $"CREATE DATABASE [{dbName}];", token);
        try
        {
            await admin.ChangeDatabaseAsync(dbName, token);
            await Execute(admin, """
                CREATE TABLE dbo.Customers (Name int NULL CONSTRAINT DF_Customers_Name DEFAULT (7));
                """, token);
            await using var session = await explorer.OpenTableDesignerSessionAsync(dbName, token);
            var table = Assert.IsType<TableDesignerTable>(await session.LoadTableAsync("dbo", "Customers", token));
            var model = TableDesignerModel.OpenExisting("srv", dbName, "dbo", "Customers", table);

            var columnName = rename ? "Name" : new string('N', 120);
            if (rename)
                Assert.True(model.CommitColumnName(0, "FullName").Succeeded);
            Assert.True(model.CommitColumnName(1, columnName).Succeeded);
            Assert.True(model.CommitDataType(1, "int").Succeeded);
            Assert.True(model.SetDefaultValue(1, "(0)").Succeeded);

            var plan = TableDesignerScript.PlanChanges(model);
            Assert.False(plan.RequiresRecreation);
            Assert.Equal(rename ? 2 : 1, plan.Batches.Count);
            Assert.Equal($"ALTER TABLE dbo.Customers ADD {columnName} int NULL DEFAULT (0)\n", plan.Batches[^1]);
            var defaults = await session.SaveChangesAsync(model.SchemaName, model.TableName, plan.Batches, 30, token);
            model.CompleteSave(model.TableName, defaults);
            Assert.False(model.IsModified);

            var saved = Assert.IsType<TableDesignerTable>(await session.LoadTableAsync("dbo", "Customers", token));
            var actualConstraint = Assert.IsType<string>(saved.Columns[1].DefaultConstraint);
            Assert.Equal(actualConstraint, defaults[columnName]);
            Assert.Equal("DF_Customers_Name", saved.Columns[0].DefaultConstraint);
            Assert.Equal(0, await Scalar(admin, $"""
                INSERT INTO dbo.Customers DEFAULT VALUES;
                SELECT [{columnName}] FROM dbo.Customers;
                """, token));

            Assert.True(model.SetDefaultValue(1, "").Succeeded);
            plan = TableDesignerScript.PlanChanges(model);
            Assert.Equal($"ALTER TABLE dbo.Customers DROP CONSTRAINT {TableDesignerScript.Identifier(actualConstraint)}\n",
                Assert.Single(plan.Batches));
            defaults = await session.SaveChangesAsync(model.SchemaName, model.TableName, plan.Batches, 30, token);
            model.CompleteSave(model.TableName, defaults);
            saved = Assert.IsType<TableDesignerTable>(await session.LoadTableAsync("dbo", "Customers", token));
            Assert.Equal("DF_Customers_Name", saved.Columns[0].DefaultConstraint);
            Assert.Null(saved.Columns[1].DefaultConstraint);
        }
        finally
        {
            await DropDatabase(admin, dbName);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task DLG008_11_DefaultMetadataReadFailureRollsBackAllAlterStatements(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port);
        await using var admin = await explorer.OpenScriptingConnectionAsync(token);
        var dbName = $"tsdm_d29_{Guid.NewGuid():N}";
        await Execute(admin, $"CREATE DATABASE [{dbName}];", token);
        try
        {
            await admin.ChangeDatabaseAsync(dbName, token);
            await Execute(admin, """
                CREATE TABLE dbo.Customers (Id int NOT NULL);
                CREATE USER Designer WITHOUT LOGIN;
                GRANT ALTER ON dbo.Customers TO Designer;
                DENY SELECT ON sys.default_constraints TO Designer;
                """, token);

            var connection = await explorer.OpenScriptingConnectionAsync(token);
            await using var session = new SqlTableDesignerSession(connection);
            await connection.ChangeDatabaseAsync(dbName, token);
            await Execute(connection, "EXECUTE AS USER = N'Designer';", token);
            string[] batches =
            [
                "ALTER TABLE dbo.Customers ADD Email nvarchar(256) NULL;",
                "ALTER TABLE dbo.Customers ADD Flag int NULL DEFAULT (0);"
            ];

            var failure = await Assert.ThrowsAsync<TableDesignerBatchException>(
                () => session.SaveChangesAsync("dbo", "Customers", batches, 30, token));
            Assert.Equal(batches.Length, failure.BatchIndex);
            var error = Assert.IsType<SqlException>(failure.InnerException);
            Assert.Equal(229, error.Number);
            Assert.Contains("default_constraints", error.Message, StringComparison.Ordinal);
            Assert.Null(await Scalar(admin, "SELECT COL_LENGTH(N'dbo.Customers', N'Email');", token));
            Assert.Null(await Scalar(admin, "SELECT COL_LENGTH(N'dbo.Customers', N'Flag');", token));

            await Execute(connection, "REVERT;", token);
            var defaults = await session.SaveChangesAsync("dbo", "Customers", batches, 30, token);
            Assert.True(defaults.ContainsKey("Flag"));
        }
        finally
        {
            await DropDatabase(admin, dbName);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task DLG008_11_FailingAlterRollsBackEarlierStatementsAndCanBeRetried(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port);
        await using var admin = await explorer.OpenScriptingConnectionAsync(token);
        var dbName = $"tsdm_d29_{Guid.NewGuid():N}";
        await Execute(admin, $"CREATE DATABASE [{dbName}];", token);
        try
        {
            await admin.ChangeDatabaseAsync(dbName, token);
            await Execute(admin, """
                CREATE TABLE dbo.Customers (Id int NOT NULL);
                INSERT INTO dbo.Customers VALUES (7);
                """, token);

            await using var session = await explorer.OpenTableDesignerSessionAsync(dbName, token);
            var table = Assert.IsType<TableDesignerTable>(await session.LoadTableAsync("dbo", "Customers", token));
            var model = TableDesignerModel.OpenExisting("srv", dbName, "dbo", "Customers", table);
            model.CommitColumnName(0, "CustomerId");
            model.CommitColumnName(1, "Email");
            model.CommitColumnName(2, "Flag");
            model.CommitDataType(2, "int");
            model.SetAllowNulls(2, false);
            var plan = TableDesignerScript.PlanChanges(model);

            var failure = await Assert.ThrowsAsync<TableDesignerBatchException>(
                () => session.SaveChangesAsync(model.SchemaName, model.TableName, plan.Batches, 30, token));
            Assert.Equal(2, failure.BatchIndex);
            Assert.IsType<SqlException>(failure.InnerException);
            Assert.Equal(7, await Scalar(admin, "SELECT Id FROM dbo.Customers;", token));
            Assert.Null(await Scalar(admin, "SELECT COL_LENGTH(N'dbo.Customers', N'CustomerId');", token));
            Assert.Null(await Scalar(admin, "SELECT COL_LENGTH(N'dbo.Customers', N'Email');", token));
            Assert.Null(await Scalar(admin, "SELECT COL_LENGTH(N'dbo.Customers', N'Flag');", token));

            model.SetAllowNulls(2, true);
            await session.SaveChangesAsync(model.SchemaName, model.TableName, TableDesignerScript.PlanChanges(model).Batches, 30, token);
            Assert.Equal(7, await Scalar(admin, "SELECT CustomerId FROM dbo.Customers;", token));
            Assert.Equal((short)4, await Scalar(admin, "SELECT COL_LENGTH(N'dbo.Customers', N'Flag');", token));
        }
        finally
        {
            await DropDatabase(admin, dbName);
        }
    }

    [Fact]
    public async Task ExistingDesignerAltersColumnPropertiesAndUsesTheLastSuccessfulBaseline()
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(15417);
        await using var admin = await explorer.OpenScriptingConnectionAsync(token);
        var dbName = $"tsdm_d29_{Guid.NewGuid():N}";
        await Execute(admin, $"CREATE DATABASE [{dbName}];", token);
        try
        {
            await admin.ChangeDatabaseAsync(dbName, token);
            await Execute(admin, """
                CREATE TABLE dbo.[Customer Table] (
                    Id int NOT NULL, [Display.Name] nvarchar(50) NULL CONSTRAINT CustomerDefault DEFAULT N'Ada',
                    Obsolete int NULL CONSTRAINT ObsoleteDefault DEFAULT 0);
                EXEC sys.sp_addextendedproperty N'MS_Description', N'',
                    N'SCHEMA', N'dbo', N'TABLE', N'Customer Table', N'COLUMN', N'Display.Name';
                """, token);

            await using var session = await explorer.OpenTableDesignerSessionAsync(dbName, token);
            var table = Assert.IsType<TableDesignerTable>(await session.LoadTableAsync("dbo", "Customer Table", token));
            var model = TableDesignerModel.OpenExisting("srv", dbName, "dbo", "Customer Table", table);
            model.CommitColumnName(1, "Customer Name");
            model.CommitDataType(1, "nvarchar(100)");
            model.SetDefaultValue(1, "(N'Grace')");
            model.SetDescription(1, "Customer's name");
            model.DeleteColumns([2]);
            model.CommitColumnName(2, "Email");
            model.SelectRow(0);
            model.TogglePrimaryKey();

            var plan = TableDesignerScript.PlanChanges(model);
            Assert.False(plan.RequiresRecreation);
            var defaults = await session.SaveChangesAsync(model.SchemaName, model.TableName, plan.Batches, 30, token);
            model.CompleteSave(model.TableName, defaults);
            Assert.Empty(TableDesignerScript.PlanChanges(model).Batches);
            Assert.Equal((short)200, await Scalar(admin, "SELECT COL_LENGTH(N'dbo.[Customer Table]', N'Customer Name');", token));
            Assert.Null(await Scalar(admin, "SELECT COL_LENGTH(N'dbo.[Customer Table]', N'Obsolete');", token));
            Assert.Equal("Grace", await Scalar(admin, """
                INSERT INTO dbo.[Customer Table](Id) VALUES (1);
                SELECT [Customer Name] FROM dbo.[Customer Table] WHERE Id = 1;
                """, token));
            var saved = Assert.IsType<TableDesignerTable>(await session.LoadTableAsync("dbo", "Customer Table", token));
            Assert.Equal(["Id"], saved.PrimaryKeyColumns);
            Assert.Equal("Customer's name", saved.Columns[1].Description);

            model.SetDescription(1, "");
            model.SetDefaultValue(1, "");
            model.TogglePrimaryKey();
            plan = TableDesignerScript.PlanChanges(model);
            await session.SaveChangesAsync(model.SchemaName, model.TableName, plan.Batches, 30, token);
            saved = Assert.IsType<TableDesignerTable>(await session.LoadTableAsync("dbo", "Customer Table", token));
            Assert.Null(saved.PrimaryKeyName);
            Assert.Null(saved.Columns[1].DefaultConstraint);
            Assert.False(saved.Columns[1].HasDescription);
        }
        finally
        {
            await DropDatabase(admin, dbName);
        }
    }

    private static async Task CreateRecreationFixture(SqlConnection admin, CancellationToken token)
    {
        await Execute(admin, """
            CREATE TABLE dbo.Customers (
                CustomerId int NOT NULL IDENTITY (5, 1) CONSTRAINT PK_Customers PRIMARY KEY CLUSTERED,
                Name nvarchar(100) NOT NULL CONSTRAINT DF_Customers_Name DEFAULT (N'unknown'),
                Score int NULL CONSTRAINT CK_Customers_Score CHECK (Score >= 0),
                Code char(4) NULL CONSTRAINT UQ_Customers_Code UNIQUE,
                Version rowversion);
            CREATE INDEX IX_Customers_Name ON dbo.Customers (Name DESC) INCLUDE (Score) WHERE Score > 0;
            CREATE TABLE dbo.Orders (
                OrderId int NOT NULL PRIMARY KEY,
                CustomerId int NOT NULL CONSTRAINT FK_Orders_Customers REFERENCES dbo.Customers (CustomerId) ON DELETE CASCADE);
            CREATE ROLE reader;
            GRANT SELECT ON dbo.Customers TO reader;
            DENY UPDATE ON dbo.Customers (Score) TO reader;
            EXECUTE sys.sp_addextendedproperty N'MS_Description', N'Customer table', N'SCHEMA', N'dbo', N'TABLE', N'Customers';
            EXECUTE sys.sp_addextendedproperty N'MS_Description', N'Display name', N'SCHEMA', N'dbo', N'TABLE', N'Customers',
                N'COLUMN', N'Name';
            INSERT INTO dbo.Customers (Name, Score, Code) VALUES (N'Ada', 3, 'A1'), (N'Grace', 0, 'G1');
            INSERT INTO dbo.Orders (OrderId, CustomerId) VALUES (1, 6);
            """, token);
        await Execute(admin, "CREATE TRIGGER dbo.TR_Customers ON dbo.Customers AFTER INSERT AS SET NOCOUNT ON;", token);
        await Execute(admin, "DISABLE TRIGGER dbo.TR_Customers ON dbo.Customers;", token);
    }

    private static TableDesignerModel InsertEmailInTheMiddle(TableDesignerModel model)
    {
        var row = model.InsertColumnAbove(1);
        Assert.True(model.CommitColumnName(row, "Email").Succeeded);
        Assert.True(model.CommitDataType(row, "nvarchar(256)").Succeeded);
        return model;
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task DLG008_9_InsertInTheMiddleRebuildsTheTableAndPreservesDataAndDependents(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port);
        await using var admin = await explorer.OpenScriptingConnectionAsync(token);
        var dbName = $"tsdm_d30_{Guid.NewGuid():N}";
        await Execute(admin, $"CREATE DATABASE [{dbName}];", token);
        try
        {
            await admin.ChangeDatabaseAsync(dbName, token);
            await CreateRecreationFixture(admin, token);
            await using var session = await explorer.OpenTableDesignerSessionAsync(dbName, token);
            var table = Assert.IsType<TableDesignerTable>(await session.LoadTableAsync("dbo", "Customers", token));
            var model = InsertEmailInTheMiddle(TableDesignerModel.OpenExisting("srv", dbName, "dbo", "Customers", table));
            Assert.True(model.CommitColumnName(3, "Rating").Succeeded);
            Assert.True(TableDesignerScript.PlanChanges(model).RequiresRecreation);

            var source = Assert.IsType<TableDesignerRecreationSource>(
                await session.LoadRecreationSourceAsync("dbo", "Customers", token));
            Assert.Equal(TableDesignerRecreationBlocker.None, source.Blocker);
            var batches = TableDesignerScript.PlanRecreation(model, source);
            var defaults = await session.SaveChangesAsync(model.SchemaName, model.TableName, batches, 30, token);
            model.CompleteSave(model.TableName, defaults);

            Assert.Equal("CustomerId,Email,Name,Rating,Code,Version", await Scalar(admin, """
                SELECT STUFF((SELECT N',' + name FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Customers')
                    ORDER BY column_id FOR XML PATH('')), 1, 1, N'');
                """, token));
            Assert.Equal("5:Ada:3:A1|6:Grace:0:G1", await Scalar(admin, """
                SELECT STUFF((SELECT N'|' + CONCAT(CustomerId, N':', Name, N':', Rating, N':', RTRIM(Code))
                    FROM dbo.Customers WHERE Email IS NULL ORDER BY CustomerId FOR XML PATH('')), 1, 1, N'');
                """, token));
            Assert.Null(await Scalar(admin, "SELECT OBJECT_ID(N'dbo.Tmp_Customers');", token));
            Assert.Equal(7, await Scalar(admin, """
                INSERT INTO dbo.Customers (Email) VALUES (N'x@example.com');
                SELECT CONVERT(int, SCOPE_IDENTITY());
                """, token));
            Assert.Equal("unknown", await Scalar(admin, "SELECT Name FROM dbo.Customers WHERE CustomerId = 7;", token));
            Assert.Equal("DF_Customers_Name", defaults["Name"]);
            Assert.Equal("CK_Customers_Score:([Rating]>=(0))", await Scalar(admin, """
                SELECT name + N':' + definition FROM sys.check_constraints WHERE parent_object_id = OBJECT_ID(N'dbo.Customers');
                """, token));
            Assert.Equal("IX_Customers_Name,PK_Customers,UQ_Customers_Code", await Scalar(admin, """
                SELECT STUFF((SELECT N',' + name FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.Customers')
                    AND name IS NOT NULL ORDER BY name FOR XML PATH('')), 1, 1, N'');
                """, token));
            Assert.Equal("([Rating]>(0))|Rating", await Scalar(admin, """
                SELECT i.filter_definition + N'|' + c.name FROM sys.indexes AS i
                JOIN sys.index_columns AS ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.is_included_column = 1
                JOIN sys.columns AS c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
                WHERE i.object_id = OBJECT_ID(N'dbo.Customers') AND i.name = N'IX_Customers_Name';
                """, token));
            Assert.Equal("CASCADE", await Scalar(admin, """
                SELECT delete_referential_action_desc FROM sys.foreign_keys
                WHERE name = N'FK_Orders_Customers' AND referenced_object_id = OBJECT_ID(N'dbo.Customers') AND is_not_trusted = 0;
                """, token));
            Assert.Equal(true, await Scalar(admin, """
                SELECT is_disabled FROM sys.triggers WHERE name = N'TR_Customers' AND parent_id = OBJECT_ID(N'dbo.Customers');
                """, token));
            Assert.Equal("DENY UPDATE Rating|GRANT SELECT ", await Scalar(admin, """
                SELECT STUFF((SELECT N'|' + p.state_desc + N' ' + p.permission_name + N' ' + COALESCE(c.name, N'')
                    FROM sys.database_permissions AS p
                    LEFT JOIN sys.columns AS c ON c.object_id = p.major_id AND c.column_id = p.minor_id
                    WHERE p.class = 1 AND p.major_id = OBJECT_ID(N'dbo.Customers')
                    ORDER BY p.state_desc FOR XML PATH('')), 1, 1, N'');
                """, token));
            Assert.Equal("Customer table|Display name", await Scalar(admin, """
                SELECT STUFF((SELECT N'|' + CONVERT(nvarchar(4000), value) FROM sys.extended_properties
                    WHERE class = 1 AND major_id = OBJECT_ID(N'dbo.Customers') ORDER BY minor_id FOR XML PATH('')), 1, 1, N'');
                """, token));
            Assert.Equal(1, await Scalar(admin, "SELECT COUNT(*) FROM dbo.Orders WHERE CustomerId = 6;", token));

            var reloaded = Assert.IsType<TableDesignerTable>(await session.LoadTableAsync("dbo", "Customers", token));
            Assert.Equal(["CustomerId", "Email", "Name", "Rating", "Code", "Version"], reloaded.Columns.Select(column => column.Name));
            Assert.Equal("Display name", reloaded.Columns[2].Description);
            Assert.Empty(TableDesignerScript.PlanChanges(model).Batches);
        }
        finally
        {
            await DropDatabase(admin, dbName);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task DLG008_11_FailedRebuildRollsBackAndLeavesTheTableIntact(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port);
        await using var admin = await explorer.OpenScriptingConnectionAsync(token);
        var dbName = $"tsdm_d30_{Guid.NewGuid():N}";
        await Execute(admin, $"CREATE DATABASE [{dbName}];", token);
        try
        {
            await admin.ChangeDatabaseAsync(dbName, token);
            await CreateRecreationFixture(admin, token);
            var objectId = await Scalar(admin, "SELECT OBJECT_ID(N'dbo.Customers');", token);
            await using var session = await explorer.OpenTableDesignerSessionAsync(dbName, token);
            var table = Assert.IsType<TableDesignerTable>(await session.LoadTableAsync("dbo", "Customers", token));
            var model = InsertEmailInTheMiddle(TableDesignerModel.OpenExisting("srv", dbName, "dbo", "Customers", table));
            model.SetAllowNulls(1, false);
            var source = Assert.IsType<TableDesignerRecreationSource>(
                await session.LoadRecreationSourceAsync("dbo", "Customers", token));
            var batches = TableDesignerScript.PlanRecreation(model, source);

            var error = await Assert.ThrowsAsync<TableDesignerBatchException>(() =>
                session.SaveChangesAsync(model.SchemaName, model.TableName, batches, 30, token));
            Assert.StartsWith("SET IDENTITY_INSERT", batches[error.BatchIndex], StringComparison.Ordinal);

            Assert.Equal(objectId, await Scalar(admin, "SELECT OBJECT_ID(N'dbo.Customers');", token));
            Assert.Null(await Scalar(admin, "SELECT OBJECT_ID(N'dbo.Tmp_Customers');", token));
            Assert.Equal(2, await Scalar(admin, "SELECT COUNT(*) FROM dbo.Customers;", token));
            Assert.NotNull(await Scalar(admin, "SELECT OBJECT_ID(N'dbo.FK_Orders_Customers');", token));
            Assert.NotNull(await Scalar(admin, "SELECT OBJECT_ID(N'dbo.DF_Customers_Name');", token));
        }
        finally
        {
            await DropDatabase(admin, dbName);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task DLG008_9_SchemaBoundReferenceBlocksTheRebuild(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port);
        await using var admin = await explorer.OpenScriptingConnectionAsync(token);
        var dbName = $"tsdm_d30_{Guid.NewGuid():N}";
        await Execute(admin, $"CREATE DATABASE [{dbName}];", token);
        try
        {
            await admin.ChangeDatabaseAsync(dbName, token);
            await CreateRecreationFixture(admin, token);
            await using var session = await explorer.OpenTableDesignerSessionAsync(dbName, token);
            var source = Assert.IsType<TableDesignerRecreationSource>(
                await session.LoadRecreationSourceAsync("dbo", "Customers", token));
            Assert.Equal(TableDesignerRecreationBlocker.None, source.Blocker);

            await Execute(admin, "CREATE VIEW dbo.CustomerNames WITH SCHEMABINDING AS SELECT Name FROM dbo.Customers;", token);
            source = Assert.IsType<TableDesignerRecreationSource>(
                await session.LoadRecreationSourceAsync("dbo", "Customers", token));
            Assert.Equal(TableDesignerRecreationBlocker.SchemaBoundReference, source.Blocker);
            Assert.Null(await session.LoadRecreationSourceAsync("dbo", "Missing", token));
        }
        finally
        {
            await DropDatabase(admin, dbName);
        }
    }

    private static async Task Execute(SqlConnection connection, string sql, CancellationToken token)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(token);
    }

    private static async Task<object?> Scalar(SqlConnection connection, string sql, CancellationToken token)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        var value = await command.ExecuteScalarAsync(token);
        return value is DBNull ? null : value;
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task D33_SavesAndRemovesIndexAndCheckDefinitions(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port);
        await using var admin = await explorer.OpenScriptingConnectionAsync(token);
        var dbName = $"tsdm_d33_{Guid.NewGuid():N}";
        await Execute(admin, $"CREATE DATABASE [{dbName}];", token);
        try
        {
            var model = CustomersModel(dbName);
            var index = new TableDesignerIndexDefinition("IX_Customers_Name",
                [new("Name", IsDescending: true), new("CustomerId", IsIncluded: true)],
                Filter: "Name IS NOT NULL", FillFactor: 75, StatisticsNoRecompute: true, Description: "Name search");
            var check = new TableDesignerCheckConstraint("CK_Customers_Name", "LEN(Name) > 0",
                IsNotTrusted: true, Description: "Nonempty name");
            model.SetIndexChanges([new(null, index)], []);
            model.SetCheckChanges([new(null, check)], []);
            await using var session = await explorer.OpenTableDesignerSessionAsync(dbName, token);
            await session.ExecuteInTransactionAsync(TableDesignerScript.NewTableBatches(model), 30, token);

            var source = (await session.LoadRecreationSourceAsync("dbo", "Customers", token))!;
            var storedIndex = Assert.Single(source.Indexes!, item => item.Name == index.Name);
            Assert.Equal(index.Columns, storedIndex.Columns);
            Assert.Equal(75, storedIndex.FillFactor);
            Assert.True(storedIndex.StatisticsNoRecompute);
            Assert.Contains("IS NOT NULL", storedIndex.Filter, StringComparison.Ordinal);
            var storedCheck = Assert.Single(source.CheckConstraints!);
            Assert.True(storedCheck.IsNotTrusted);
            Assert.Contains(source.ExtendedProperties!, property => property.Level2Name == index.Name && property.Value == "Name search");

            model.CompleteSave("Customers");
            model.SetIndexChanges([new(storedIndex, null)], source.ExtendedProperties!);
            model.SetCheckChanges([new(storedCheck, null)], source.ExtendedProperties!);
            await session.SaveChangesAsync("dbo", "Customers", TableDesignerScript.PlanChanges(model).Batches, 30, token);
            var updated = (await session.LoadRecreationSourceAsync("dbo", "Customers", token))!;
            Assert.DoesNotContain(updated.Indexes!, item => item.Name == index.Name);
            Assert.Empty(updated.CheckConstraints!);
        }
        finally
        {
            await DropDatabase(admin, dbName);
        }
    }

    private static async Task DropDatabase(SqlConnection admin, string dbName)
    {
        if (admin.Database != "master")
            await admin.ChangeDatabaseAsync("master", CancellationToken.None);
        SqlPools.ClearBeforeRollbackImmediate();
        await Execute(admin,
            $"IF DB_ID(N'{dbName}') IS NOT NULL BEGIN ALTER DATABASE [{dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{dbName}]; END;",
            CancellationToken.None);
    }
}
