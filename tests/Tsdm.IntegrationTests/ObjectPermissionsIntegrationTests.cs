using Microsoft.Data.SqlClient;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.IntegrationTests;

public class ObjectPermissionsIntegrationTests
{
    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task D40_ExplicitAndEffectivePermissionsStayWithinEachSecurable(int port)
    {
        var password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var token = TestContext.Current.CancellationToken;
        var profile = new ConnectionProfile(FormattableString.Invariant($"127.0.0.1,{port}"), "sa") { TrustServerCertificate = true };
        await using var explorer = await ObjectExplorerSession.OpenAsync(profile,
            ct => SqlConnections.OpenAsync(profile, password!, ct, pooled: true),
            ct => SqlConnections.OpenAsync(profile, password!, ct, pooled: false), token);
        await using var admin = await explorer.OpenScriptingConnectionAsync(token);

        var (database, login) = ($"tsdm_d40_{Guid.NewGuid():N}", $"tsdm_login_{Guid.NewGuid():N}");
        await Execute(admin, $"CREATE DATABASE [{database}];", token);
        try
        {
            await Execute(admin, $"CREATE LOGIN [{login}] WITH PASSWORD = N'Tsdm!{Guid.NewGuid():N}A9', CHECK_POLICY = OFF;", token);
            await admin.ChangeDatabaseAsync(database, token);
            await Execute(admin, $"""
                CREATE USER [permission_user] FOR LOGIN [{login}];
                CREATE TABLE dbo.Target (Id int NOT NULL, Notes nvarchar(50));
                CREATE TABLE dbo.Other (Id int NOT NULL);
                GRANT UPDATE ON dbo.Other TO [permission_user];
                """, token);
            await admin.ChangeDatabaseAsync("master", token);

            var server = await explorer.OpenServerPropertiesSessionAsync(token);
            await using var serverSession = server.Connection;
            var serverSource = await GrantAsync(serverSession, login, "VIEW SERVER STATE", null, token);
            Assert.DoesNotContain(serverSource.Principals, principal => principal.Name == "permission_user");
            Assert.DoesNotContain("SELECT", serverSource.Available);

            var db = await explorer.OpenDatabasePropertiesSessionAsync(database, token);
            await using var databaseSession = db.Connection;
            var databaseSource = await GrantAsync(databaseSession, "permission_user", "VIEW DEFINITION", null, token);
            Assert.DoesNotContain(databaseSource.Principals, principal => principal.Name == login);
            Assert.DoesNotContain(databaseSource.Explicit, row => row.Permission.Name == "UPDATE");
            Assert.DoesNotContain("VIEW SERVER STATE", databaseSource.Available);

            var table = await explorer.OpenTablePropertiesSessionAsync(database, "dbo", "Target", token);
            await using var tableSession = table.Connection;
            var tableSource = await GrantAsync(tableSession, "permission_user", "SELECT", "Notes", token);
            Assert.Equal(["Id", "Notes"], tableSource.Columns);
            Assert.DoesNotContain(tableSource.Explicit, row => row.Permission.Name == "UPDATE");
            Assert.DoesNotContain("CONNECT", tableSource.Available);
            Assert.DoesNotContain("EXECUTE", tableSource.Available);
            Assert.DoesNotContain("RECEIVE", tableSource.Available);
            var tablePrincipal = Assert.Single(tableSource.Principals, principal => principal.Name == "permission_user");
            var effective = await tableSession.LoadEffectiveObjectPermissionsAsync(tablePrincipal, token);
            Assert.Contains(effective, row => row.Name == "SELECT" && row.Column == "Notes");
            Assert.DoesNotContain(effective, row => row.Name == "SELECT" && row.Column == "Id");
        }
        finally
        {
            await Execute(admin, $"DROP DATABASE [{database}]; IF SUSER_ID(N'{login}') IS NOT NULL DROP LOGIN [{login}];",
                CancellationToken.None);
        }
    }

    private static async Task<ObjectPermissionSnapshot> GrantAsync(IObjectPermissionsSession session, string name,
        string permission, string? column, CancellationToken token)
    {
        var model = new ObjectPermissionsModel();
        var source = await session.LoadObjectPermissionsAsync(token);
        model.Load(source);
        var principal = Assert.Single(source.Principals, principal => principal.Name == name);
        var edit = Assert.Single(model.ForPrincipal(principal, column), edit => edit.Original.Name == permission);
        edit.Set(LoginPermissionState.Grant);
        Assert.True(model.HasChanges);
        await model.ApplyAsync(session, token);
        Assert.False(model.HasChanges);
        var changed = await session.LoadObjectPermissionsAsync(token);
        Assert.Contains(changed.Explicit, row => row.PrincipalId == principal.Id && row.Column == column &&
            row.Permission.Name == permission && row.Permission.State == LoginPermissionState.Grant);
        return changed;
    }

    private static async Task Execute(SqlConnection connection, string sql, CancellationToken token)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(token);
    }
}
