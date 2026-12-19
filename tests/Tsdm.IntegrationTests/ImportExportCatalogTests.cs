using Microsoft.Data.SqlClient;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.IntegrationTests;

public class ImportExportCatalogTests
{
    [Theory]
    [InlineData("127.0.0.1,15417")]
    [InlineData("127.0.0.1,15422")]
    [InlineData("127.0.0.1,15425")]
    public async Task P2010_4_QuerySourceReadsExactlyTheQueryResult_ParseReportsSyntaxErrors(string server)
    {
        var password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL Server fixtures and export MSSQL_SA_PASSWORD.");
        var token = TestContext.Current.CancellationToken;
        var profile = new ConnectionProfile(server, "sa") { TrustServerCertificate = true };
        var database = $"TsdmP50_{Guid.NewGuid():N}";
        await using var admin = await SqlConnections.OpenAsync(profile, password!, token, pooled: false);
        await ExecuteAsync(admin, $"CREATE DATABASE [{database}];", token);
        try
        {
            await using (var target = await SqlConnections.OpenAsync(profile with { Database = database }, password!, token, pooled: false))
            {
                await ExecuteAsync(target, "CREATE SCHEMA Sales;", token);
                await ExecuteAsync(target, """
                    CREATE TABLE Sales.Customer (Id int NOT NULL PRIMARY KEY, Name nvarchar(50) NOT NULL, Total decimal(9,2) NULL);
                    INSERT Sales.Customer VALUES (1, N'Ada', 12.50), (2, N'Grace', NULL), (3, N'Linus', 4.00), (4, N'Zoë', 99.99);
                    """, token);
                await ExecuteAsync(target, "CREATE VIEW Sales.BigCustomer AS SELECT Id, Name FROM Sales.Customer WHERE Total > 10;", token);
            }

            var catalog = new SqlImportExportCatalog(database, ct => SqlConnections.OpenAsync(profile, password!, ct, pooled: false));

            // Select Source Tables and Views lists user tables and views with their schemas.
            Assert.Equal([new ImportExportTable("Sales", "BigCustomer", IsView: true), new ImportExportTable("Sales", "Customer")],
                await catalog.ListTablesAndViewsAsync(token));

            // Parse describes the result set of a valid statement and reports the engine's syntax error otherwise.
            const string query = "SET NOCOUNT ON; SELECT Name, Total * 2 AS Doubled FROM Sales.Customer WHERE Total IS NULL OR Total > 10 ORDER BY Name DESC;";
            var parsed = await catalog.ParseQueryAsync(query, token);
            Assert.True(parsed.Succeeded);
            Assert.Equal(["Name", "Doubled"], parsed.Columns.Select(column => column.Name));
            Assert.Equal("nvarchar(50)", parsed.Columns[0].TypeName);
            var invalid = await catalog.ParseQueryAsync("SELEC Name FROM Sales.Customer", token);
            Assert.False(invalid.Succeeded);
            Assert.Contains("Incorrect syntax", invalid.Error, StringComparison.Ordinal);
            var missing = await catalog.ParseQueryAsync("SELECT Nope FROM Sales.Customer", token);
            Assert.Contains("Nope", missing.Error, StringComparison.Ordinal);
            Assert.True((await catalog.ParseQueryAsync("UPDATE Sales.Customer SET Total = Total", token)).HasNoResultSet);

            // The query source yields exactly the query result: its columns, rows and order.
            IReadOnlyList<ImportExportColumn> columns = [];
            var rows = new List<object?[]>();
            var count = await catalog.ReadAsync(ImportExportSource.FromQuery(query), null, read => columns = read, rows.Add, token);
            Assert.Equal(3, count);
            Assert.Equal(["Name", "Doubled"], columns.Select(column => column.Name));
            Assert.Equal(["Zoë", "Grace", "Ada"], rows.Select(row => row[0]));
            Assert.Equal([199.98m, null, 25.00m], rows.Select(row => row[1]));

            // A table source copies every column and row; Preview stops at its row limit.
            rows.Clear();
            Assert.Equal(4, await catalog.ReadAsync(ImportExportSource.FromTable(new("Sales", "Customer")), null, _ => { }, rows.Add, token));
            Assert.Equal(3, rows[0].Length);
            rows.Clear();
            Assert.Equal(2, await catalog.ReadAsync(ImportExportSource.FromTable(new("Sales", "Customer")), 2, _ => { }, rows.Add, token));
            Assert.Equal(2, rows.Count);
        }
        finally
        {
            SqlConnection.ClearAllPools();
            await ExecuteAsync(admin, $"ALTER DATABASE [{database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{database}];",
                CancellationToken.None);
        }
    }

    private static async Task ExecuteAsync(SqlConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
