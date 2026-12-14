using Microsoft.Data.SqlClient;
using Microsoft.SqlServer.Management.Common;
using Microsoft.SqlServer.Management.Smo;
using Tsdm.Core;
using Tsdm.Data;
using Tsdm.Scripting;
using Xunit;

namespace Tsdm.IntegrationTests;

/// <summary>O-30: DML and EXECUTE template generation from live SMO metadata on SQL 2017/2022/2025
/// (OE-006 §5, §7, §9, §11 #7–#9, #12, #14).</summary>
[Collection(nameof(SmoScriptingCollection))]
public class DmlAndExecuteTemplateTests
{
    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task OE006_7_SelectTableAndViewFromLiveSmoMetadata(int port)
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var cancellation = TestContext.Current.CancellationToken;
        var profile = CreateProfile(port);
        await using var sql = await SqlConnections.OpenAsync(profile, password!, cancellation);

        string source = $"TsdmO30Sel{Guid.NewGuid():N}";
        var created = new List<string>();
        try
        {
            await CreateDatabaseAsync(sql, source, created, cancellation);
            await SeedFixtureAsync(sql, source, cancellation);

            await using var scriptingConnection = CreateScriptingConnection(profile, source, password!);
            var server = new Server(new ServerConnection(scriptingConnection));

            string tableSelect = SmoScripter.ScriptTableTemplate(
                server, source, "o30", "Order]Log", ScriptingSettings.Default, SmoTemplateAction.Select);

            string expectedTableSelect = $"""
                USE [{source}]
                GO

                SELECT [LogID]
                      ,[CreatedAt]
                      ,[UserName]
                      ,[Amount]
                      ,[Notes]
                      ,[Display]
                      ,[RowVer]
                      ,[Tag]]Value]
                  FROM [o30].[Order]]Log]
                GO

                """.ReplaceLineEndings("\n");

            Assert.Equal(expectedTableSelect, tableSelect);

            // Generated SELECT script executes cleanly against SQL Server.
            await ExecuteScriptAsync(sql, tableSelect, cancellation);

            string viewSelect = SmoScripter.ScriptViewTemplate(
                server, source, "o30", "RecentOrders", ScriptingSettings.Default, SmoTemplateAction.Select);

            Assert.Contains("SELECT [LogID]\n      ,[UserName]\n      ,[Amount]\n  FROM [o30].[RecentOrders]\n", viewSelect, StringComparison.Ordinal);
            await ExecuteScriptAsync(sql, viewSelect, cancellation);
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
    public async Task OE006_8_InsertUpdateDeleteFromLiveSmoMetadata(int port)
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var cancellation = TestContext.Current.CancellationToken;
        var profile = CreateProfile(port);
        await using var sql = await SqlConnections.OpenAsync(profile, password!, cancellation);

        string source = $"TsdmO30Dml{Guid.NewGuid():N}";
        var created = new List<string>();
        try
        {
            await CreateDatabaseAsync(sql, source, created, cancellation);
            await SeedFixtureAsync(sql, source, cancellation);

            await using var scriptingConnection = CreateScriptingConnection(profile, source, password!);
            var server = new Server(new ServerConnection(scriptingConnection));

            string insert = SmoScripter.ScriptTableTemplate(
                server, source, "o30", "Order]Log", ScriptingSettings.Default, SmoTemplateAction.Insert);

            // Identity ([LogID]), computed ([Display]), and rowversion ([RowVer]) are omitted.
            Assert.DoesNotContain("[LogID]", insert, StringComparison.Ordinal);
            Assert.DoesNotContain("[Display]", insert, StringComparison.Ordinal);
            Assert.DoesNotContain("[RowVer]", insert, StringComparison.Ordinal);

            // Writable columns are included with bracket-quoting and SMO-derived SQL types.
            Assert.Contains("([CreatedAt]\n", insert, StringComparison.Ordinal);
            Assert.Contains(",[UserName]\n", insert, StringComparison.Ordinal);
            Assert.Contains(",[Amount]\n", insert, StringComparison.Ordinal);
            Assert.Contains(",[Notes]\n", insert, StringComparison.Ordinal);
            Assert.Contains(",[Tag]]Value])\n", insert, StringComparison.Ordinal);
            Assert.Contains("<CreatedAt, datetime2(7),>", insert, StringComparison.Ordinal);
            Assert.Contains("<UserName, sysname,>", insert, StringComparison.Ordinal);
            Assert.Contains("<Amount, decimal(12,2),>", insert, StringComparison.Ordinal);
            Assert.Contains("<Notes, nvarchar(max),>", insert, StringComparison.Ordinal);
            Assert.Contains("<Tag]Value, nvarchar(50),>", insert, StringComparison.Ordinal);

            // Substituting concrete values into the generated INSERT template executes cleanly.
            string filledInsert = insert
                .Replace("<CreatedAt, datetime2(7),>", "'2026-11-24T12:00:00'", StringComparison.Ordinal)
                .Replace("<UserName, sysname,>", "N'alice'", StringComparison.Ordinal)
                .Replace("<Amount, decimal(12,2),>", "123.45", StringComparison.Ordinal)
                .Replace("<Notes, nvarchar(max),>", "N'first'", StringComparison.Ordinal)
                .Replace("<Tag]Value, nvarchar(50),>", "N'ok'", StringComparison.Ordinal);
            await ExecuteScriptAsync(sql, filledInsert, cancellation);

            // UPDATE omits non-writable columns too.
            string update = SmoScripter.ScriptTableTemplate(
                server, source, "o30", "Order]Log", ScriptingSettings.Default, SmoTemplateAction.Update);
            Assert.DoesNotContain("[LogID]", update, StringComparison.Ordinal);
            Assert.DoesNotContain("[Display]", update, StringComparison.Ordinal);
            Assert.DoesNotContain("[RowVer]", update, StringComparison.Ordinal);
            Assert.Contains("SET [CreatedAt] = <CreatedAt, datetime2(7),>", update, StringComparison.Ordinal);
            Assert.Contains("WHERE <Search Conditions,,>", update, StringComparison.Ordinal);

            string filledUpdate = update
                .Replace("<CreatedAt, datetime2(7),>", "'2026-11-24T13:00:00'", StringComparison.Ordinal)
                .Replace("<UserName, sysname,>", "N'bob'", StringComparison.Ordinal)
                .Replace("<Amount, decimal(12,2),>", "200.00", StringComparison.Ordinal)
                .Replace("<Notes, nvarchar(max),>", "N'updated'", StringComparison.Ordinal)
                .Replace("<Tag]Value, nvarchar(50),>", "N'v2'", StringComparison.Ordinal)
                .Replace("<Search Conditions,,>", "[LogID] = 1", StringComparison.Ordinal);
            await ExecuteScriptAsync(sql, filledUpdate, cancellation);

            // DELETE matches spec and executes when search condition is supplied.
            string delete = SmoScripter.ScriptTableTemplate(
                server, source, "o30", "Order]Log", ScriptingSettings.Default, SmoTemplateAction.Delete);
            Assert.Contains("DELETE FROM [o30].[Order]]Log]\n      WHERE <Search Conditions,,>\n", delete, StringComparison.Ordinal);

            string filledDelete = delete.Replace("<Search Conditions,,>", "[LogID] = 1", StringComparison.Ordinal);
            await ExecuteScriptAsync(sql, filledDelete, cancellation);

            // Temporal table: GENERATED ALWAYS AS ROW START/END columns are omitted from INSERT.
            string temporalInsert = SmoScripter.ScriptTableTemplate(
                server, source, "o30", "PriceHistory", ScriptingSettings.Default, SmoTemplateAction.Insert);
            Assert.Contains("[Sku]", temporalInsert, StringComparison.Ordinal);
            Assert.Contains("[Price]", temporalInsert, StringComparison.Ordinal);
            Assert.DoesNotContain("[ValidFrom]", temporalInsert, StringComparison.Ordinal);
            Assert.DoesNotContain("[ValidTo]", temporalInsert, StringComparison.Ordinal);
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
    public async Task OE006_9_ExecuteStoredProcedureFromLiveSmoMetadata(int port)
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var cancellation = TestContext.Current.CancellationToken;
        var profile = CreateProfile(port);
        await using var sql = await SqlConnections.OpenAsync(profile, password!, cancellation);

        string source = $"TsdmO30Exec{Guid.NewGuid():N}";
        var created = new List<string>();
        try
        {
            await CreateDatabaseAsync(sql, source, created, cancellation);
            await SeedFixtureAsync(sql, source, cancellation);

            await using var scriptingConnection = CreateScriptingConnection(profile, source, password!);
            var server = new Server(new ServerConnection(scriptingConnection));

            string twoParamExec = SmoScripter.ScriptStoredProcedureExecute(
                server, source, "o30", "GetBillOfMaterials", ScriptingSettings.Default);

            string expected = $"""
                USE [{source}]
                GO

                DECLARE @RC int
                DECLARE @StartProductID int
                DECLARE @CheckDate datetime

                -- TODO: Set parameter values here.

                EXECUTE @RC = [o30].[GetBillOfMaterials]
                   @StartProductID
                  ,@CheckDate
                GO

                """.ReplaceLineEndings("\n");

            Assert.Equal(expected, twoParamExec);

            // Generated EXECUTE template runs directly against SQL Server as valid T-SQL.
            await ExecuteScriptAsync(sql, twoParamExec, cancellation);

            // Procedure with OUTPUT and READONLY TVP parameters.
            string outAndTvpExec = SmoScripter.ScriptStoredProcedureExecute(
                server, source, "o30", "ProcessItems", ScriptingSettings.Default);

            Assert.Contains("DECLARE @Items [o30].[IdList]\n", outAndTvpExec, StringComparison.Ordinal);
            Assert.Contains("DECLARE @ProcessedCount int\n", outAndTvpExec, StringComparison.Ordinal);
            Assert.Contains("   @Items\n  ,@ProcessedCount OUTPUT\n", outAndTvpExec, StringComparison.Ordinal);
            await ExecuteScriptAsync(sql, outAndTvpExec, cancellation);

            // Turning off ScriptUseDatabase omits the USE batch.
            string noUse = SmoScripter.ScriptStoredProcedureExecute(
                server, source, "o30", "Ping", ScriptingSettings.Default with { ScriptUseDatabase = false });
            Assert.DoesNotContain("USE ", noUse, StringComparison.Ordinal);
            Assert.Contains("EXECUTE @RC = [o30].[Ping]\n", noUse, StringComparison.Ordinal);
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
    public async Task O30_SelectFunctionsAndMissingObjectHandling(int port)
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var cancellation = TestContext.Current.CancellationToken;
        var profile = CreateProfile(port);
        await using var sql = await SqlConnections.OpenAsync(profile, password!, cancellation);

        string source = $"TsdmO30Fn{Guid.NewGuid():N}";
        var created = new List<string>();
        try
        {
            await CreateDatabaseAsync(sql, source, created, cancellation);
            await SeedFixtureAsync(sql, source, cancellation);

            await using var scriptingConnection = CreateScriptingConnection(profile, source, password!);
            var server = new Server(new ServerConnection(scriptingConnection));

            string scalarSelect = SmoScripter.ScriptFunctionSelect(
                server, source, "o30", "CalcDiscount", ScriptingSettings.Default);
            Assert.Contains("SELECT [o30].[CalcDiscount] (\n   <@Amount, money,>\n  ,<@Rate, decimal(5,2),>)\n", scalarSelect, StringComparison.Ordinal);

            string filledScalar = scalarSelect
                .Replace("<@Amount, money,>", "100.00", StringComparison.Ordinal)
                .Replace("<@Rate, decimal(5,2),>", "0.10", StringComparison.Ordinal);
            await ExecuteScriptAsync(sql, filledScalar, cancellation);

            string tvfSelect = SmoScripter.ScriptFunctionSelect(
                server, source, "o30", "ListMinAmount", ScriptingSettings.Default);
            Assert.Contains("SELECT [LogID]\n      ,[Amount]\n  FROM [o30].[ListMinAmount] (\n   <@MinAmount, decimal(12,2),>)\n", tvfSelect, StringComparison.Ordinal);

            string filledTvf = tvfSelect.Replace("<@MinAmount, decimal(12,2),>", "0.00", StringComparison.Ordinal);
            await ExecuteScriptAsync(sql, filledTvf, cancellation);

            // Missing object reports SmoScriptingException.
            var ex = Assert.Throws<SmoScriptingException>(() =>
                SmoScripter.ScriptTableTemplate(server, source, "o30", "DoesNotExist", ScriptingSettings.Default, SmoTemplateAction.Select));
            Assert.Equal("Table", ex.ObjectType);
            Assert.Equal("o30.DoesNotExist", ex.ObjectName);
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

    private static async Task CreateDatabaseAsync(SqlConnection sql, string name, List<string> created, CancellationToken cancellation)
    {
        await using var cmd = sql.CreateCommand();
        cmd.CommandText = $"CREATE DATABASE [{name}];";
        await cmd.ExecuteNonQueryAsync(cancellation);
        created.Add(name);
    }

    private static async Task SeedFixtureAsync(SqlConnection sql, string database, CancellationToken cancellation)
    {
        string seedSql = $"""
            USE [{database}]
            GO
            CREATE SCHEMA [o30]
            GO
            CREATE TABLE [o30].[Order]]Log] (
                [LogID] int IDENTITY(1,1) NOT NULL CONSTRAINT [PK_OrderLog] PRIMARY KEY,
                [CreatedAt] datetime2(7) NOT NULL CONSTRAINT [DF_OrderLog_CreatedAt] DEFAULT (SYSUTCDATETIME()),
                [UserName] sysname NOT NULL,
                [Amount] decimal(12,2) NOT NULL,
                [Notes] nvarchar(max) NULL,
                [Display] AS ([UserName] + N':' + CONVERT(nvarchar(30), [Amount])),
                [RowVer] rowversion NOT NULL,
                [Tag]]Value] nvarchar(50) NULL
            );
            GO
            CREATE TABLE [o30].[PriceHistory] (
                [Sku] nvarchar(20) NOT NULL CONSTRAINT [PK_PriceHistory] PRIMARY KEY,
                [Price] money NOT NULL,
                [ValidFrom] datetime2(7) GENERATED ALWAYS AS ROW START NOT NULL,
                [ValidTo] datetime2(7) GENERATED ALWAYS AS ROW END NOT NULL,
                PERIOD FOR SYSTEM_TIME ([ValidFrom], [ValidTo])
            ) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = [o30].[PriceHistoryArchive]));
            GO
            CREATE VIEW [o30].[RecentOrders] AS
            SELECT [LogID], [UserName], [Amount]
            FROM [o30].[Order]]Log];
            GO
            CREATE TYPE [o30].[IdList] AS TABLE (
                [Id] int NOT NULL
            );
            GO
            CREATE PROCEDURE [o30].[GetBillOfMaterials]
                @StartProductID int = NULL,
                @CheckDate datetime = NULL
            AS
            BEGIN
                SET NOCOUNT ON;
                SELECT @StartProductID AS StartProductID, @CheckDate AS CheckDate;
            END
            GO
            CREATE PROCEDURE [o30].[ProcessItems]
                @Items [o30].[IdList] READONLY,
                @ProcessedCount int OUTPUT
            AS
            BEGIN
                SET NOCOUNT ON;
                SELECT @ProcessedCount = COUNT(*) FROM @Items;
            END
            GO
            CREATE PROCEDURE [o30].[Ping]
            AS
            BEGIN
                SET NOCOUNT ON;
                SELECT 1 AS Ok;
            END
            GO
            CREATE FUNCTION [o30].[CalcDiscount] (
                @Amount money,
                @Rate decimal(5,2)
            )
            RETURNS money
            AS
            BEGIN
                RETURN @Amount * @Rate;
            END
            GO
            CREATE FUNCTION [o30].[ListMinAmount] (
                @MinAmount decimal(12,2)
            )
            RETURNS TABLE
            AS
            RETURN (
                SELECT [LogID], [Amount]
                FROM [o30].[Order]]Log]
                WHERE [Amount] >= @MinAmount
            );
            GO
            """;

        await ExecuteScriptAsync(sql, seedSql, cancellation);
    }

    private static async Task ExecuteScriptAsync(SqlConnection sql, string script, CancellationToken cancellation)
    {
        foreach (var batch in BatchSplitter.Split(script))
        {
            if (string.IsNullOrWhiteSpace(batch.Text))
                continue;
            await using var cmd = sql.CreateCommand();
            cmd.CommandText = batch.Text;
            await cmd.ExecuteNonQueryAsync(cancellation);
        }
    }

    private static async Task DropDatabasesAsync(SqlConnection sql, List<string> names)
    {
        sql.ChangeDatabase("master");
        foreach (string name in names)
        {
            try
            {
                SqlPools.ClearBeforeRollbackImmediate();
                await using var cmd = sql.CreateCommand();
                cmd.CommandText = $"IF DB_ID(N'{name}') IS NOT NULL BEGIN ALTER DATABASE [{name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{name}]; END";
                await cmd.ExecuteNonQueryAsync(CancellationToken.None);
            }
            catch
            {
                // Best-effort cleanup of test databases.
            }
        }
    }
}
