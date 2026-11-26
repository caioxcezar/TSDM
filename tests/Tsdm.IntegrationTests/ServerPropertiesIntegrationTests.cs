using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.IntegrationTests;

public class ServerPropertiesIntegrationTests
{
    private static async Task<ObjectExplorerSession> Open(int port, string login = "sa", string? passwordOverride = null)
    {
        string? password = passwordOverride ?? Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var profile = new ConnectionProfile(FormattableString.Invariant($"127.0.0.1,{port}"), login)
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
    public async Task DLG003_2_AdminLoadsAllGeneralIdentityFieldsAndCanAlter(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port);
        var taskSession = await explorer.OpenServerPropertiesSessionAsync(token);
        await using var session = taskSession.Connection;

        Assert.True(taskSession.CanAlter);

        var general = await session.LoadGeneralAsync(token);
        Assert.False(string.IsNullOrWhiteSpace(general.Name));
        Assert.StartsWith("Microsoft SQL Server ", general.Product, StringComparison.Ordinal);
        Assert.False(string.IsNullOrWhiteSpace(general.OperatingSystem));
        Assert.False(string.IsNullOrWhiteSpace(general.Platform));
        Assert.False(string.IsNullOrWhiteSpace(general.Version));
        Assert.False(string.IsNullOrWhiteSpace(general.Language));
        Assert.True(general.MemoryMb is > 0);
        Assert.True(general.Processors is > 0);
        Assert.False(string.IsNullOrWhiteSpace(general.RootDirectory));
        Assert.False(string.IsNullOrWhiteSpace(general.ServerCollation));
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task DLG003_8_NonAdminLoginCannotAlterAndStillLoadsGeneralProperties(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var adminExplorer = await Open(port);
        await using var adminQuery = await adminExplorer.OpenQuerySessionAsync(token);

        var loginName = $"tsdm_nonadmin_{Guid.NewGuid():N}";
        var loginPassword = $"Tsdm!{Guid.NewGuid():N}9a";

        try
        {
            await adminQuery.ExecuteAsync(
                $"CREATE LOGIN [{loginName}] WITH PASSWORD = N'{loginPassword}', CHECK_POLICY = OFF;",
                _ => { },
                token);

            await using var restrictedExplorer = await Open(port, loginName, loginPassword);
            var taskSession = await restrictedExplorer.OpenServerPropertiesSessionAsync(token);
            await using var session = taskSession.Connection;

            Assert.False(taskSession.CanAlter);

            var general = await session.LoadGeneralAsync(token);
            Assert.False(string.IsNullOrWhiteSpace(general.Name));
            Assert.StartsWith("Microsoft SQL Server ", general.Product, StringComparison.Ordinal);
            Assert.False(string.IsNullOrWhiteSpace(general.Version));
            Assert.False(string.IsNullOrWhiteSpace(general.Language));
            Assert.False(string.IsNullOrWhiteSpace(general.ServerCollation));
        }
        finally
        {
            await adminQuery.ExecuteAsync(
                $"IF SUSER_ID(N'{loginName}') IS NOT NULL DROP LOGIN [{loginName}];",
                _ => { },
                CancellationToken.None);
        }
    }
}
