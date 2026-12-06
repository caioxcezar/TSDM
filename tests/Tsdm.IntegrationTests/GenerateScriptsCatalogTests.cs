using Microsoft.Data.SqlClient;
using Microsoft.SqlServer.Management.Common;
using Microsoft.SqlServer.Management.Smo;
using Tsdm.Core;
using Tsdm.Data;
using Tsdm.Scripting;
using Xunit;

namespace Tsdm.IntegrationTests;

/// <summary>D-34: Verify SMO Generate Scripts object category discovery, lazy object listing,
/// and URN resolution against SQL Server 2017/2022/2025 (DLG-009 §5, §7, §9).</summary>
[Collection(nameof(SmoScriptingCollection))]
public class GenerateScriptsCatalogTests
{
    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task D34_SmoCatalogDiscoversCategoriesListsSortedObjectsAndResolvesUrns(int port)
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var cancellation = TestContext.Current.CancellationToken;
        var profile = new ConnectionProfile($"127.0.0.1,{port}", "sa")
        {
            TrustServerCertificate = true
        };

        await using var sql = await SqlConnections.OpenAsync(profile, password!, cancellation);
        string dbName = $"TsdmD34Db_{Guid.NewGuid():N}";
        bool created = false;
        try
        {
            await ExecuteAsync(sql, $"CREATE DATABASE [{dbName}]", cancellation);
            created = true;

            sql.ChangeDatabase(dbName);
            await ExecuteAsync(sql, "CREATE SCHEMA sales;", cancellation);
            await ExecuteAsync(sql, "CREATE TABLE dbo.Orders (OrderId int PRIMARY KEY, Amount money NOT NULL);", cancellation);
            await ExecuteAsync(sql, "CREATE TABLE dbo.Customers (CustomerId int PRIMARY KEY, Name nvarchar(100) NOT NULL);", cancellation);
            await ExecuteAsync(sql, "CREATE TABLE sales.Invoices (InvoiceId int PRIMARY KEY);", cancellation);
            await ExecuteAsync(sql, "CREATE VIEW dbo.ActiveCustomers AS SELECT CustomerId, Name FROM dbo.Customers;", cancellation);
            await ExecuteAsync(sql, "CREATE PROCEDURE dbo.uspGetOrders AS BEGIN SET NOCOUNT ON; SELECT OrderId FROM dbo.Orders; END;", cancellation);
            sql.ChangeDatabase("master");

            var catalog = new SmoGenerateScriptsObjectCatalog(
                token => SqlConnections.OpenAsync(profile with { Database = dbName }, password!, token),
                dbName);

            var categories = await catalog.GetAvailableCategoriesAsync(cancellation);
            Assert.Contains(GenerateScriptsObjectCategory.Tables, categories);
            Assert.Contains(GenerateScriptsObjectCategory.Views, categories);
            Assert.Contains(GenerateScriptsObjectCategory.StoredProcedures, categories);
            Assert.Contains(GenerateScriptsObjectCategory.Schemas, categories);
            Assert.DoesNotContain(GenerateScriptsObjectCategory.FullTextCatalogs, categories);
            Assert.DoesNotContain(GenerateScriptsObjectCategory.Sequences, categories);

            var tables = await catalog.GetObjectsAsync(GenerateScriptsObjectCategory.Tables, cancellation);
            Assert.Equal(
                ["dbo.Customers", "dbo.Orders", "sales.Invoices"],
                tables.Select(t => t.DisplayName).ToArray());

            var views = await catalog.GetObjectsAsync(GenerateScriptsObjectCategory.Views, cancellation);
            Assert.Equal(["dbo.ActiveCustomers"], views.Select(v => v.DisplayName).ToArray());

            // Bind Choose Objects selection to SMO URNs (both specific objects and unloaded checked categories).
            var specificSelection = new GenerateScriptsSelectionSnapshot(
                dbName,
                GenerateScriptsSelectionMode.SpecificObjects,
                UnloadedCheckedCategories: [GenerateScriptsObjectCategory.StoredProcedures],
                CheckedObjects: [tables[0], tables[2]]);

            var specificUrns = await catalog.ResolveUrnsAsync(specificSelection, cancellation);
            Assert.Equal(3, specificUrns.Length);
            Assert.Contains(specificUrns, u => u.Type == "Table" && u.GetAttribute("Name") == "Customers");
            Assert.Contains(specificUrns, u => u.Type == "Table" && u.GetAttribute("Name") == "Invoices");
            Assert.Contains(specificUrns, u => u.Type == "StoredProcedure" && u.GetAttribute("Name") == "uspGetOrders");

            // Entire database selection includes the Database URN plus its user objects.
            var entireSelection = new GenerateScriptsSelectionSnapshot(
                dbName,
                GenerateScriptsSelectionMode.EntireDatabase,
                [],
                []);
            var entireUrns = await catalog.ResolveUrnsAsync(entireSelection, cancellation);
            Assert.Contains(entireUrns, u => u.Type == "Database" && u.GetAttribute("Name") == dbName);
            Assert.Contains(entireUrns, u => u.Type == "Table" && u.GetAttribute("Name") == "Orders");
            Assert.Contains(entireUrns, u => u.Type == "View" && u.GetAttribute("Name") == "ActiveCustomers");

            // Verify resolved URNs can be scripted by SmoScripter.
            await using var scriptConn = await SqlConnections.OpenAsync(profile with { Database = dbName }, password!, cancellation);
            var server = new Server(new ServerConnection(scriptConn));
            var script = SmoScripter.Script(server, specificUrns, ScriptingSettings.Default);
            Assert.Contains("CREATE TABLE [dbo].[Customers]", script, StringComparison.Ordinal);
            Assert.Contains("CREATE TABLE [sales].[Invoices]", script, StringComparison.Ordinal);
            Assert.Contains("CREATE PROCEDURE dbo.uspGetOrders", script, StringComparison.Ordinal);
        }
        finally
        {
            if (created)
            {
                try
                {
                    sql.ChangeDatabase("master");
                    SqlPools.ClearBeforeRollbackImmediate();
                    await ExecuteAsync(sql, $"ALTER DATABASE [{dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{dbName}];", CancellationToken.None);
                }
                catch
                {
                }
            }
        }
    }

    private static async Task ExecuteAsync(SqlConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var cmd = new SqlCommand(sql, connection);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }
}
