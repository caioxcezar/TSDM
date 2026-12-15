using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.IntegrationTests;

public partial class GenerateScriptsReplayTests
{
    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task DLG009_10_SchemaAndDataReplaysTypedRowsAndIdentityValues(int port)
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var cancellation = TestContext.Current.CancellationToken;
        var profile = CreateProfile(port);
        await using var sql = await SqlConnections.OpenAsync(profile, password!, cancellation);

        string source = $"TsdmD38Src{Guid.NewGuid():N}";
        string target = $"TsdmD38Tgt{Guid.NewGuid():N}";
        try
        {
            await ExecuteAsync(sql, $"CREATE DATABASE [{source}]", cancellation);
            await ExecuteAsync(sql, $"CREATE DATABASE [{target}]", cancellation);
            sql.ChangeDatabase(source);
            await ExecuteAsync(sql, """
                CREATE TABLE dbo.Items (
                    Id int IDENTITY(10, 7) PRIMARY KEY,
                    Label nvarchar(100) NULL,
                    Payload varbinary(8) NOT NULL,
                    CreatedAt datetime2(7) NOT NULL,
                    NextId AS Id + 1
                );
                CREATE TABLE dbo.ItemDetails (ItemId int NOT NULL REFERENCES dbo.Items (Id));
                CREATE TABLE dbo.EmptyItems (Id int IDENTITY PRIMARY KEY);
                SET IDENTITY_INSERT dbo.Items ON;
                WITH RowsToCopy AS (
                    SELECT 1 AS N UNION ALL SELECT N + 1 FROM RowsToCopy WHERE N < 101
                )
                INSERT dbo.Items (Id, Label, Payload, CreatedAt)
                SELECT 1000 + N, CASE N
                        WHEN 1 THEN NULL
                        WHEN 2 THEN N'First line' + NCHAR(13) + NCHAR(10) + N'GO' + NCHAR(10) + N'Last line'
                        ELSE N'東京 O''Brien'
                    END,
                    0x00A1FF, CAST('2024-03-14T09:12:00.1234567' AS datetime2)
                FROM RowsToCopy OPTION (MAXRECURSION 0);
                SET IDENTITY_INSERT dbo.Items OFF;
                INSERT dbo.ItemDetails (ItemId) VALUES (1001);
                """, cancellation);
            string rowsQuery = """
                SELECT (SELECT Id, Label, Payload, CreatedAt, NextId FROM dbo.Items
                        ORDER BY Id FOR JSON PATH, INCLUDE_NULL_VALUES)
                """;
            string expected = Assert.IsType<string>(await ScalarAsync(sql, rowsQuery, cancellation));

            var selection = new GenerateScriptsSelectionSnapshot(
                source, GenerateScriptsSelectionMode.SpecificObjects, [GenerateScriptsObjectCategory.Tables], []);
            var defaults = CreateOptions(selection.Mode);
            var options = defaults with
            {
                Advanced = defaults.Advanced with
                {
                    ScriptUseDatabase = false,
                    TypesOfDataToScript = GenerateScriptsDataTypes.SchemaAndData
                }
            };
            var result = await GenerateAsync(profile, source, password!, selection, options, null, cancellation);
            Assert.False(result.HasErrors);
            var table = Assert.Single(result.Units, unit => unit.ObjectName == "Items");
            string script = result.ToScript();
            Assert.Contains("SET IDENTITY_INSERT [dbo].[Items] ON", script, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("SET IDENTITY_INSERT [dbo].[Items] OFF", script, StringComparison.OrdinalIgnoreCase);
            Assert.Equal([100, 1], table.Batches
                .Select(batch => batch.Split('\n').Count(line => line.StartsWith("INSERT ", StringComparison.OrdinalIgnoreCase)))
                .Where(count => count > 0));
            Assert.DoesNotContain(result.Units.Single(unit => unit.ObjectName == "EmptyItems").Batches,
                batch => batch.Contains("IDENTITY_INSERT", StringComparison.OrdinalIgnoreCase));

            sql.ChangeDatabase(target);
            await ExecuteScriptAsync(sql, script, cancellation);
            Assert.Equal(expected, Assert.IsType<string>(await ScalarAsync(sql, rowsQuery, cancellation)));
            Assert.Equal(1001, await ScalarAsync(sql, "SELECT ItemId FROM dbo.ItemDetails", cancellation));
            Assert.Equal(1108, await ScalarAsync(sql, """
                INSERT dbo.Items (Payload, CreatedAt) VALUES (0x00, SYSUTCDATETIME());
                SELECT CAST(SCOPE_IDENTITY() AS int);
                """, cancellation));

            var files = GenerateScriptsFileTarget.BuildFiles(result, options with
            {
                FileMode = GenerateScriptsFileMode.OneFilePerObject,
                OutputPath = "scripts"
            });
            var tableFile = Assert.Single(files, file => Path.GetFileName(file.Path) == "dbo.Items.Table.sql");
            Assert.Equal(new GenerateScriptsGenerationResult(source, [table]).ToScript(), tableFile.Text);
        }
        finally
        {
            await DropDatabaseAsync(sql, target);
            await DropDatabaseAsync(sql, source);
        }
    }

    [Fact]
    public async Task D38_DataOnlyDropAndCreateReplacesRowsAndKeepsExistingSchema()
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var cancellation = TestContext.Current.CancellationToken;
        var profile = CreateProfile(15417);
        await using var sql = await SqlConnections.OpenAsync(profile, password!, cancellation);
        string database = $"TsdmD38Data{Guid.NewGuid():N}";
        try
        {
            await ExecuteAsync(sql, $"CREATE DATABASE [{database}]", cancellation);
            sql.ChangeDatabase(database);
            await ExecuteAsync(sql, """
                CREATE TABLE dbo.Items (Id int IDENTITY PRIMARY KEY, Value int NOT NULL);
                INSERT dbo.Items (Value) VALUES (42);
                """, cancellation);
            await ExecuteAsync(sql, "CREATE VIEW dbo.vItems AS SELECT Value FROM dbo.Items", cancellation);

            var selection = new GenerateScriptsSelectionSnapshot(database, GenerateScriptsSelectionMode.EntireDatabase, [], []);
            var defaults = CreateOptions(selection.Mode);
            var options = defaults with
            {
                Advanced = defaults.Advanced with
                {
                    TypesOfDataToScript = GenerateScriptsDataTypes.DataOnly,
                    ScriptDropAndCreate = GenerateScriptsDropAndCreate.ScriptDropAndCreate
                }
            };
            var result = await GenerateAsync(profile, database, password!, selection, options, null, cancellation);
            Assert.All(result.Units, unit =>
            {
                if (unit.Kind != GenerateScriptsUnitKind.DatabaseContext)
                    Assert.Equal("Items", unit.ObjectName);
            });
            string script = result.ToScript();
            Assert.DoesNotContain("DROP ", script, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("CREATE ", script, StringComparison.OrdinalIgnoreCase);

            await ExecuteAsync(sql, "UPDATE dbo.Items SET Value = 99", cancellation);
            await ExecuteScriptAsync(sql, script, cancellation);
            Assert.Equal(42, await ScalarAsync(sql, "SELECT Value FROM dbo.vItems", cancellation));
            Assert.Equal(1, await ScalarAsync(sql, "SELECT COUNT(*) FROM dbo.Items WHERE Id = 1", cancellation));
            Assert.Equal(1, await ScalarAsync(sql, "SELECT COUNT(*) FROM dbo.Items", cancellation));
        }
        finally
        {
            await DropDatabaseAsync(sql, database);
        }
    }
}
