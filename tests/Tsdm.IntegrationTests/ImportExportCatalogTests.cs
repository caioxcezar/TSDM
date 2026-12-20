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
            SqlPools.ClearBeforeRollbackImmediate();
            await ExecuteAsync(admin, $"ALTER DATABASE [{database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{database}];",
                CancellationToken.None);
        }
    }

    [Theory]
    [InlineData("127.0.0.1,15417")]
    [InlineData("127.0.0.1,15422")]
    [InlineData("127.0.0.1,15425")]
    public async Task P2010_6_ColumnMappingsIgnoreAColumn_TheCreatedTableAndCopiedRowsLeaveItOut(string server)
    {
        var password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL Server fixtures and export MSSQL_SA_PASSWORD.");
        var token = TestContext.Current.CancellationToken;
        var profile = new ConnectionProfile(server, "sa") { TrustServerCertificate = true };
        var database = $"TsdmP52_{Guid.NewGuid():N}";
        await using var admin = await SqlConnections.OpenAsync(profile, password!, token, pooled: false);
        await ExecuteAsync(admin, $"CREATE DATABASE [{database}];", token);
        try
        {
            await using var target = await SqlConnections.OpenAsync(profile with { Database = database }, password!, token, pooled: false);
            await ExecuteAsync(target, "CREATE SCHEMA Sales;", token);
            await ExecuteAsync(target, """
                CREATE TABLE Sales.Customer (CustomerID int IDENTITY NOT NULL PRIMARY KEY, AccountNumber varchar(10) NULL,
                    Name nvarchar(50) NOT NULL, Total decimal(9,2) NULL, Doubled AS Total * 2, Version rowversion);
                INSERT Sales.Customer (AccountNumber, Name, Total) VALUES ('AW1', N'Ada', 12.50), ('AW2', N'Grace', NULL);
                """, token);
            var catalog = new SqlImportExportCatalog(database, ct => SqlConnections.OpenAsync(profile, password!, ct, pooled: false));

            // Column Mappings reads a table's columns with identity and computed flags.
            var source = ImportExportSource.FromTable(new("Sales", "Customer"));
            var columns = await catalog.DescribeAsync(source, token);
            Assert.Equal(["CustomerID", "AccountNumber", "Name", "Total", "Doubled", "Version"], columns.Select(column => column.Name));
            Assert.Equal(["int", "varchar(10)", "nvarchar(50)", "decimal(9,2)"], columns.Take(4).Select(column => column.TypeName));
            Assert.Equal([true, false, false, false, false, false], columns.Select(column => column.IsIdentity));
            Assert.Equal([false, false, false, false, true, false], columns.Select(column => column.IsComputed));
            Assert.Equal([false, true, false, true], columns.Take(4).Select(column => column.Nullable));

            // An existing table maps by name; its computed and rowversion columns are not destinations.
            var existing = ImportExportColumnMappings.Create(source.DisplayName, columns, new("Sales", "Customer"), columns);
            Assert.Equal(["CustomerID", "AccountNumber", "Name", "Total"], existing.DestinationChoices);

            // P2-010 #6: a new table without the ignored column; the copied rows leave it out.
            var mappings = ImportExportColumnMappings.Create(source.DisplayName, columns, new("dbo", "CustomerNew"), null)
                .WithDestination(1, null).WithDestination(4, null);
            await ExecuteAsync(target, mappings.CreateTableSql!, token);
            var copied = mappings.Copied;
            var rows = new List<object?[]>();
            await catalog.ReadAsync(source, null, _ => { }, row => rows.Add(mappings.Project(row)), token);
            foreach (var row in rows)
            {
                await using var insert = target.CreateCommand();
                insert.CommandText = $"INSERT [dbo].[CustomerNew] ({string.Join(", ", copied.Select(column => $"[{column.Destination}]"))}) " +
                    $"VALUES ({string.Join(", ", copied.Select((_, index) => $"@p{index}"))});";
                for (var index = 0; index < row.Length; index++)
                    insert.Parameters.AddWithValue($"@p{index}", row[index] ?? DBNull.Value);
                await insert.ExecuteNonQueryAsync(token);
            }

            var created = await catalog.DescribeAsync(ImportExportSource.FromTable(new("dbo", "CustomerNew")), token);
            Assert.Equal(["CustomerID", "Name", "Total", "Version"], created.Select(column => column.Name));
            Assert.Equal(["int", "nvarchar(50)", "decimal(9,2)", "binary(8)"], created.Select(column => column.TypeName));
            Assert.Equal([false, false, true, false], created.Select(column => column.Nullable));
            await using var check = target.CreateCommand();
            check.CommandText = "SELECT COUNT(*) FROM [dbo].[CustomerNew] WHERE Name IN (N'Ada', N'Grace');";
            Assert.Equal(2, (int)(await check.ExecuteScalarAsync(token))!);
        }
        finally
        {
            SqlPools.ClearBeforeRollbackImmediate();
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
