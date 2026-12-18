using Microsoft.Data.SqlClient;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.IntegrationTests;

public class FlatFileCatalogTests
{
    [Theory]
    [InlineData("success", "10002;\"last;value\"")]
    [InlineData("conversion", "not an int;bad")]
    [InlineData("overlong conversion", "")]
    [InlineData("length", "10002;description too long for the edited column")]
    [InlineData("duplicate key", "2;duplicate")]
    [InlineData("wrong field count", "10002;extra;field")]
    [InlineData("cancel", "10002;cancel")]
    public async Task P26_FinishImportsAllBatchesOrRollsBackWithTheRejectedRecord(string outcome, string lastRow)
    {
        var password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL Server 2017 fixture and export MSSQL_SA_PASSWORD.");
        var token = TestContext.Current.CancellationToken;
        var profile = new ConnectionProfile("127.0.0.1,15417", "sa") { TrustServerCertificate = true };
        var database = $"TsdmP26_{Guid.NewGuid():N}";
        var directory = Directory.CreateTempSubdirectory("tsdm-p26-integration-");
        var path = Path.Combine(directory.FullName, "records.csv");
        await using var admin = await SqlConnections.OpenAsync(profile, password!, token, pooled: false);
        await ExecuteAsync(admin, $"CREATE DATABASE [{database}];", token);
        try
        {
            var input = Enumerable.Range(2, 10_000).Select(row => FormattableString.Invariant($"{row};"));
            if (outcome == "overlong conversion")
                lastRow = new string('x', 9_000) + ";bad";
            bool hasValidRowBeforeFailure = outcome is "conversion" or "overlong conversion" or "duplicate key";
            string[] tail = hasValidRowBeforeFailure ? ["10002;valid", lastRow] : [lastRow];
            await File.WriteAllLinesAsync(path, ["Number;Description", .. input, .. tail], System.Text.Encoding.Unicode, token);
            var sample = FlatFileSample.Read(path, token);
            Assert.Equal(';', sample.Format.Delimiter);
            Assert.True(sample.Format.HasHeader);
            Assert.True(sample.Columns[1].AllowNulls);

            await using var session = await ObjectExplorerSession.OpenAsync(profile,
                ct => SqlConnections.OpenAsync(profile, password!, ct, pooled: false),
                ct => SqlConnections.OpenAsync(profile, password!, ct, pooled: false), token);
            var catalog = session.CreateFlatFileCatalog(database);
            var request = new FlatFileImportRequest(path, "dbo", "Import]Table", sample,
                [new("Key]Id", "int", false, true), new("Description", "nvarchar(10)", true, false)]);
            var progress = new List<long>();

            if (outcome == "success")
            {
                await catalog.ImportAsync(request, progress.Add, token);
                Assert.Equal([10_000L, 10_001L], progress);
                Assert.False(await catalog.IsTableNameAvailableAsync("dbo", request.Table, token));
                await using var target = await SqlConnections.OpenAsync(profile with { Database = database }, password!, token, pooled: false);
                await using var query = target.CreateCommand();
                query.CommandText = "SELECT COUNT(*), COUNT([Description]), MAX([Description]), MAX([Key]]Id]) FROM dbo.[Import]]Table];";
                await using var result = await query.ExecuteReaderAsync(token);
                Assert.True(await result.ReadAsync(token));
                Assert.Equal(10_001, result.GetInt32(0));
                Assert.Equal(1, result.GetInt32(1));
                Assert.Equal("last;value", result.GetString(2));
                Assert.Equal(10_002, result.GetInt32(3));
            }
            else if (outcome == "cancel")
            {
                using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => catalog.ImportAsync(request, count =>
                {
                    progress.Add(count);
                    stop.Cancel();
                }, stop.Token));
                Assert.Equal([10_000L], progress);
                Assert.True(await catalog.IsTableNameAvailableAsync("dbo", request.Table, token));
            }
            else
            {
                var error = await Assert.ThrowsAsync<FlatFileRowException>(() => catalog.ImportAsync(request, progress.Add, token));
                Assert.Equal(hasValidRowBeforeFailure ? 10_002L : 10_001L, error.RowNumber);
                Assert.Equal(lastRow.Split(';'), error.Values);
                Assert.Equal([10_000L], progress);
                Assert.True(await catalog.IsTableNameAvailableAsync("dbo", request.Table, token));
            }
        }
        finally
        {
            directory.Delete(recursive: true);
            await ExecuteAsync(admin, $"DROP DATABASE [{database}];", CancellationToken.None);
        }
    }

    [Fact]
    public async Task P25_ExistingTableBlocksItsNameInTheSelectedDatabaseAndSchema()
    {
        var password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL Server 2017 fixture and export MSSQL_SA_PASSWORD.");
        var token = TestContext.Current.CancellationToken;
        var profile = new ConnectionProfile("127.0.0.1,15417", "sa") { TrustServerCertificate = true };
        var database = $"TsdmP25_{Guid.NewGuid():N}";
        await using var admin = await SqlConnections.OpenAsync(profile, password!, token, pooled: false);
        await ExecuteAsync(admin, $"CREATE DATABASE [{database}] COLLATE Latin1_General_100_CI_AS;", token);
        try
        {
            await using (var target = await SqlConnections.OpenAsync(
                profile with { Database = database }, password!, token, pooled: false))
            {
                await ExecuteAsync(target, "CREATE SCHEMA [incoming];", token);
                await ExecuteAsync(target, "CREATE TABLE dbo.[Today's data] (Id int);", token);
            }

            await using var session = await ObjectExplorerSession.OpenAsync(profile,
                ct => SqlConnections.OpenAsync(profile, password!, ct, pooled: true),
                ct => SqlConnections.OpenAsync(profile, password!, ct, pooled: false), token,
                openScripting: (name, ct) => SqlConnections.OpenAsync(
                    profile with { Database = name }, password!, ct, pooled: false));

            var catalog = session.CreateFlatFileCatalog(database);
            Assert.Contains("incoming", await catalog.ReadSchemasAsync(token));
            Assert.False(await catalog.IsTableNameAvailableAsync("dbo", "today's DATA", token));
            Assert.True(await catalog.IsTableNameAvailableAsync("incoming", "today's DATA", token));
            Assert.True(await catalog.IsTableNameAvailableAsync("dbo", "New table", token));
            Assert.False(await catalog.IsTableNameAvailableAsync("missing", "New table", token));
        }
        finally
        {
            await ExecuteAsync(admin, $"DROP DATABASE [{database}];", CancellationToken.None);
        }
    }

    private static async Task ExecuteAsync(SqlConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
