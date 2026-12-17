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
    public async Task D42_LoadsWorkerThreadsAndVisibleProcessorTopologyFromSqlServer(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port);
        var taskSession = await explorer.OpenServerPropertiesSessionAsync(token);
        await using var session = taskSession.Connection;

        var configuration = await session.LoadConfigurationAsync(token);
        Assert.Contains(configuration.Options, option => option.Name == ServerConfigurationNames.MaxWorkerThreads && option.Value >= 0);
        var processors = Assert.IsType<ServerProcessorTopology>(configuration.Processors);
        Assert.NotEmpty(processors.Processors);
        Assert.Contains(processors.Processors, processor => processor.IsOnline && processor.Id >= 0);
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

            var configuration = await session.LoadConfigurationAsync(token);
            Assert.NotEmpty(configuration.Options);
            Assert.NotNull(configuration.Security?.AuthenticationMode);
            Assert.NotEmpty(configuration.Advanced!.Languages);
        }
        finally
        {
            await adminQuery.ExecuteAsync(
                $"IF SUSER_ID(N'{loginName}') IS NOT NULL DROP LOGIN [{loginName}];",
                _ => { },
                CancellationToken.None);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task DLG003_5_OkAppliesMaxServerMemoryAndReopeningShowsTheNewConfiguredValue(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port);

        var first = await explorer.OpenServerPropertiesSessionAsync(token);
        await using var firstSession = first.Connection;
        var snapshot = await firstSession.LoadConfigurationAsync(token);
        var model = new ServerConfigurationModel();
        model.Load(snapshot);
        Assert.All(ServerConfigurationNames.Editable, name => Assert.NotNull(model.GetOption(name)));
        Assert.False(string.IsNullOrWhiteSpace(snapshot.Locations.Data));
        Assert.False(string.IsNullOrWhiteSpace(snapshot.Locations.Log));

        var original = model.GetValue(ServerConfigurationNames.MaxServerMemory);
        var changed = original == 2147483647 ? 2147483646 : original + 1;
        model.SetValue(ServerConfigurationNames.MaxServerMemory, changed);
        Assert.Null(model.Validate(ServerConfigurationNames.MemoryPage, key => key));

        try
        {
            await firstSession.ApplyAsync(model.BuildScript()!, token);

            var second = await explorer.OpenServerPropertiesSessionAsync(token);
            await using var secondSession = second.Connection;
            var reopened = new ServerConfigurationModel();
            reopened.Load(await secondSession.LoadConfigurationAsync(token));
            Assert.Equal(changed, reopened.GetValue(ServerConfigurationNames.MaxServerMemory));
            Assert.Equal(changed, reopened.GetRunningValue(ServerConfigurationNames.MaxServerMemory));
            Assert.Equal(
                model.GetOption(ServerConfigurationNames.ShowAdvancedOptions)!.Value,
                reopened.GetValue(ServerConfigurationNames.ShowAdvancedOptions));
        }
        finally
        {
            var restore = new ServerConfigurationModel();
            restore.Load(await firstSession.LoadConfigurationAsync(CancellationToken.None));
            restore.SetValue(ServerConfigurationNames.MaxServerMemory, original);
            if (restore.BuildScript() is { } script)
                await firstSession.ApplyAsync(script, CancellationToken.None);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task DLG003_11_LoadsSecurityAndAdvancedFactsAndAppliesSecurityOptions(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port);
        var taskSession = await explorer.OpenServerPropertiesSessionAsync(token);
        await using var session = taskSession.Connection;

        var snapshot = await session.LoadConfigurationAsync(token);
        var model = new ServerConfigurationModel();
        model.Load(snapshot);
        Assert.NotNull(snapshot.Security?.AuthenticationMode);
        Assert.NotNull(snapshot.Security?.LoginAuditing);
        Assert.Contains(snapshot.Advanced!.Languages, language => language.Id == 0);
        Assert.All(ServerConfigurationNames.SecurityPage, name => Assert.NotNull(model.GetOption(name)));
        var advanced = new ServerAdvancedGridModel(model).Build(key => key, running: false);
        Assert.All(advanced.Where(entry => entry.Id is not "FilestreamShareName" and not "FullTextUpgradeOption"),
            entry => Assert.NotEqual(PropertyEditorKind.ReadOnly, entry.Editor));

        var chaining = model.GetValue(ServerConfigurationNames.CrossDbOwnershipChaining);
        var cost = model.GetValue(ServerConfigurationNames.CostThresholdForParallelism);
        model.SetValue(ServerConfigurationNames.CrossDbOwnershipChaining, chaining == 0 ? 1 : 0);
        model.SetValue(ServerConfigurationNames.CostThresholdForParallelism, cost + 1);
        try
        {
            await session.ApplyAsync(model.BuildScript(includeSecrets: true)!, token);
            var reopened = new ServerConfigurationModel();
            reopened.Load(await session.LoadConfigurationAsync(token));
            Assert.Equal(chaining == 0 ? 1 : 0, reopened.GetValue(ServerConfigurationNames.CrossDbOwnershipChaining));
            Assert.Equal(cost + 1, reopened.GetRunningValue(ServerConfigurationNames.CostThresholdForParallelism));
        }
        finally
        {
            var restore = new ServerConfigurationModel();
            restore.Load(await session.LoadConfigurationAsync(CancellationToken.None));
            restore.SetValue(ServerConfigurationNames.CrossDbOwnershipChaining, chaining);
            restore.SetValue(ServerConfigurationNames.CostThresholdForParallelism, cost);
            if (restore.BuildScript() is { } script)
                await session.ApplyAsync(script, CancellationToken.None);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task DLG003_7_5_LinuxEngineRejectsLoginAuditingWriteAndTheWriteCheckReportsIt(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port);
        var taskSession = await explorer.OpenServerPropertiesSessionAsync(token);
        await using var session = taskSession.Connection;

        var model = new ServerConfigurationModel();
        model.Load(await session.LoadConfigurationAsync(token));
        var original = model.LoginAuditing!.Value;
        model.LoginAuditing = original == ServerLoginAuditing.Both ? ServerLoginAuditing.FailedOnly : ServerLoginAuditing.Both;
        Assert.True(model.RequiresRestart);
        // The extended procedure fails on Linux-hosted engines; the dialog re-reads the value to explain it.
        await Assert.ThrowsAnyAsync<Exception>(() => session.ApplyAsync(model.BuildScript(includeSecrets: true)!, token));
        var reloaded = await session.LoadConfigurationAsync(token);
        Assert.Equal(original, reloaded.Security!.LoginAuditing);
        Assert.False(model.IsStartupSecurityKept(reloaded.Security));
    }
}
