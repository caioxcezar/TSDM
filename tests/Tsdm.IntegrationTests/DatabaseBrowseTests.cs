using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.IntegrationTests;

public class DatabaseBrowseTests
{
    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task C11_BrowseCatalogReturnsDatabasesAndTheChosenDatabaseCanBeOpened(int port)
    {
        var password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var token = TestContext.Current.CancellationToken;
        var profile = new ConnectionProfile(FormattableString.Invariant($"127.0.0.1,{port}"), "sa")
        {
            TrustServerCertificate = true
        };

        var databases = await SqlConnections.BrowseDatabasesAsync(
            cancellation => SqlConnections.OpenAsync(profile, password!, cancellation), token);
        Assert.Contains("master", databases);
        var chosen = Assert.Single(databases, name => name == "tempdb");

        await using var connection = await SqlConnections.OpenAsync(profile with { Database = chosen }, password!, token);
        Assert.Equal("tempdb", connection.Database);
    }
}
