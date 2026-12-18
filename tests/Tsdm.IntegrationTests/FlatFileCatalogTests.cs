using Microsoft.Data.SqlClient;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.IntegrationTests;

public class FlatFileCatalogTests
{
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
