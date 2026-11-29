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
                await Assert.ThrowsAsync<SqlException>(() => session.ExecuteInTransactionAsync(batches, 30, token));

            await admin.ChangeDatabaseAsync(dbName, token);
            Assert.Null(await Scalar(admin, "SELECT OBJECT_ID(N'dbo.Customers');", token));
            await admin.ChangeDatabaseAsync("master", token);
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

    private static async Task DropDatabase(SqlConnection admin, string dbName)
    {
        if (admin.Database != "master")
            await admin.ChangeDatabaseAsync("master", CancellationToken.None);
        await Execute(admin,
            $"IF DB_ID(N'{dbName}') IS NOT NULL BEGIN ALTER DATABASE [{dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{dbName}]; END;",
            CancellationToken.None);
    }
}
