using Microsoft.Data.SqlClient;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.IntegrationTests;

[Collection(nameof(DatabaseAccessScanCollection))]
public class LoginIntegrationTests
{
    private static Task<ObjectExplorerSession> Open(int port)
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        return Open(port, "sa", password!);
    }

    private static async Task<ObjectExplorerSession> Open(
        int port, string userName, string password, bool pooled = true)
    {
        var profile = new ConnectionProfile(FormattableString.Invariant($"127.0.0.1,{port}"), userName)
        {
            TrustServerCertificate = true
        };
        return await ObjectExplorerSession.OpenAsync(
            profile,
            token => SqlConnections.OpenAsync(profile, password, token, pooled: pooled),
            token => SqlConnections.OpenAsync(profile, password, token, pooled: false),
            TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task DLG007_7_MappingCreatesUserWithChosenSchemaAndRoleAndSupportsEditing(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port);
        await using var cleanup = await explorer.OpenQuerySessionAsync(token);
        var login = $"tsdm_mapping_{Guid.NewGuid():N}";
        var user = login + "_user";
        var renamed = login + "_renamed";
        const string schema = "future]schema";

        try
        {
            var opened = await explorer.OpenLoginSessionAsync(null, token);
            await using var session = opened.Connection;
            var model = new LoginModel { LoginName = login, Password = "Tsdm!Login#2026x", ConfirmPassword = "Tsdm!Login#2026x" };
            model.MustChange = false;
            model.ApplyCatalog(await session.LoadCatalogAsync(token));
            var metadata = await session.LoadDatabaseMetadataAsync("tempdb", token);
            Assert.Contains("dbo", metadata.Schemas);
            Assert.Contains("db_datareader", metadata.Roles);
            Assert.True(model.CanAccessDatabase("tempdb"));

            model.SetMapped("tempdb", true);
            model.SetMappingNames("tempdb", user, schema);
            model.SetDatabaseRole("tempdb", "db_datareader", true);
            await model.ApplyAsync(session, token);

            var snapshot = await session.LoadLoginAsync(login, token);
            Assert.NotNull(snapshot);
            var mapping = Assert.Single(snapshot.Mappings, mapping => mapping.Database == "tempdb");
            Assert.Equal(user, mapping.UserName);
            Assert.Equal(schema, mapping.DefaultSchema);
            Assert.Contains("db_datareader", mapping.Roles);

            model.LoadExisting(snapshot);
            model.SetMappingNames("tempdb", renamed, "dbo");
            model.SetDatabaseRole("tempdb", "db_datareader", false);
            model.SetDatabaseRole("tempdb", "db_datawriter", true);
            await model.ApplyAsync(session, token);
            var edited = Assert.Single((await session.LoadLoginAsync(login, token))!.Mappings, entry => entry.Database == "tempdb");
            Assert.Equal(renamed, edited.UserName);
            Assert.Equal("dbo", edited.DefaultSchema);
            Assert.Equal(["db_datawriter"], edited.Roles);

            model.SetMapped("tempdb", false);
            await model.ApplyAsync(session, token);
            Assert.DoesNotContain((await session.LoadLoginAsync(login, token))!.Mappings, entry => entry.Database == "tempdb");
        }
        finally
        {
            await cleanup.ExecuteAsync(
                $"""
                IF EXISTS (SELECT 1 FROM tempdb.sys.database_principals WHERE name = N'{user}')
                    EXEC (N'USE [tempdb]; DROP USER [{user}];');
                IF EXISTS (SELECT 1 FROM tempdb.sys.database_principals WHERE name = N'{renamed}')
                    EXEC (N'USE [tempdb]; DROP USER [{renamed}];');
                IF SUSER_ID(N'{login}') IS NOT NULL DROP LOGIN [{login}];
                """,
                _ => { },
                CancellationToken.None);
        }
    }

    [Theory]
    [InlineData(15417, false)]
    [InlineData(15417, true)]
    [InlineData(15422, false)]
    [InlineData(15422, true)]
    [InlineData(15425, false)]
    [InlineData(15425, true)]
    public async Task DLG007_7_StaleMappingChangesPreserveReplacementUserSchemaAndRoles(int port, bool runScript)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port);
        await using var otherSession = await explorer.OpenQuerySessionAsync(token);
        var login = $"tsdm_stale_{Guid.NewGuid():N}";
        var replacementLogin = login + "_replacement";
        var user = login + "_user";
        var renamed = user + "_renamed";

        try
        {
            await otherSession.ExecuteAsync(
                $"""
                CREATE LOGIN [{login}] WITH PASSWORD = N'Tsdm!Login#2026x';
                CREATE LOGIN [{replacementLogin}] WITH PASSWORD = N'Tsdm!Login#2026x';
                EXEC (N'USE [tempdb]; CREATE USER [{user}] FOR LOGIN [{login}];
                        ALTER ROLE [db_datareader] ADD MEMBER [{user}];');
                """, _ => { }, token);

            var opened = await explorer.OpenLoginSessionAsync(login, token);
            await using var session = opened.Connection;
            var snapshot = await session.LoadLoginAsync(login, token);
            Assert.NotNull(snapshot);
            Assert.Equal(user, Assert.Single(snapshot.Mappings, mapping => mapping.Database == "tempdb").UserName);
            var catalog = await session.LoadCatalogAsync(token);

            await otherSession.ExecuteAsync(
                $"""
                EXEC (N'USE [tempdb]; DROP USER [{user}];
                        CREATE USER [{user}] FOR LOGIN [{replacementLogin}] WITH DEFAULT_SCHEMA = [guest];
                        ALTER ROLE [db_datareader] ADD MEMBER [{user}];');
                """, _ => { }, token);

            Action<LoginModel>[] changes =
            [
                model => model.SetMapped("tempdb", false),
                model => model.SetMappingNames("tempdb", renamed, "dbo"),
                model => model.SetDatabaseRole("tempdb", "db_datawriter", true),
                model => model.SetDatabaseRole("tempdb", "db_datareader", false)
            ];
            foreach (var change in changes)
            {
                var model = new LoginModel();
                model.ApplyCatalog(catalog);
                model.LoadExisting(snapshot);
                change(model);
                var pending = model.BuildStatements();

                // Give the generated script its own session, as a query editor would.
                var error = runScript
                    ? await Record.ExceptionAsync(async () =>
                    {
                        var script = await explorer.OpenLoginSessionAsync(null, token);
                        await using var scriptSession = script.Connection;
                        await scriptSession.ApplyAsync([model.BuildScript()], token);
                    })
                    : await Record.ExceptionAsync(() => model.ApplyAsync(session, token));

                var replacement = await session.LoadLoginAsync(replacementLogin, token);
                Assert.NotNull(replacement);
                var mapping = Assert.Single(replacement.Mappings, entry => entry.Database == "tempdb");
                Assert.Equal(user, mapping.UserName);
                Assert.Equal("guest", mapping.DefaultSchema);
                Assert.Equal(["db_datareader"], mapping.Roles);
                var conflict = runScript ? error : Assert.IsType<LoginStatementException>(error).InnerException;
                Assert.NotNull(conflict);
                Assert.Contains("Reopen Login Properties", conflict.Message, StringComparison.Ordinal);
                Assert.Equal(pending, model.BuildStatements());
            }
        }
        finally
        {
            await otherSession.ExecuteAsync(
                $"""
                IF EXISTS (SELECT 1 FROM tempdb.sys.database_principals WHERE name = N'{user}')
                    EXEC (N'USE [tempdb]; DROP USER [{user}];');
                IF EXISTS (SELECT 1 FROM tempdb.sys.database_principals WHERE name = N'{renamed}')
                    EXEC (N'USE [tempdb]; DROP USER [{renamed}];');
                IF SUSER_ID(N'{login}') IS NOT NULL DROP LOGIN [{login}];
                IF SUSER_ID(N'{replacementLogin}') IS NOT NULL DROP LOGIN [{replacementLogin}];
                """, _ => { }, CancellationToken.None);
        }
    }

    [Theory]
    [InlineData(15417, false)]
    [InlineData(15417, true)]
    [InlineData(15422, false)]
    [InlineData(15422, true)]
    [InlineData(15425, false)]
    [InlineData(15425, true)]
    public async Task DLG007_7_NewMappingRoleAssignmentRejectsChangedLogin(int port, bool runScript)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port);
        await using var otherSession = await explorer.OpenQuerySessionAsync(token);
        var login = $"tsdm_new_mapping_{Guid.NewGuid():N}";
        var otherLogin = login + "_other";
        var user = login + "_user";

        try
        {
            await otherSession.ExecuteAsync(
                $"""
                CREATE LOGIN [{login}] WITH PASSWORD = N'Tsdm!Login#2026x';
                CREATE LOGIN [{otherLogin}] WITH PASSWORD = N'Tsdm!Login#2026x';
                """, _ => { }, token);

            var opened = await explorer.OpenLoginSessionAsync(login, token);
            await using var session = opened.Connection;
            var model = new LoginModel();
            model.ApplyCatalog(await session.LoadCatalogAsync(token));
            var snapshot = await session.LoadLoginAsync(login, token);
            Assert.NotNull(snapshot);
            Assert.DoesNotContain(snapshot.Mappings, mapping => mapping.Database == "tempdb");
            model.LoadExisting(snapshot);
            model.SetMapped("tempdb", true);
            model.SetMappingNames("tempdb", user, "dbo");
            model.SetDatabaseRole("tempdb", "db_datareader", true);

            // Run the intervening change on a separate connection after CREATE USER has committed.
            Task RemapUserAsync() => otherSession.ExecuteAsync(
                $"EXEC tempdb.sys.sp_executesql N'ALTER USER [{user}] WITH LOGIN = [{otherLogin}];';",
                _ => { }, token);

            Exception? conflict;
            if (runScript)
            {
                var openedScript = await explorer.OpenLoginSessionAsync(null, token);
                await using var scriptSession = openedScript.Connection;
                var script = model.BuildScript();
                var createUser = $"CREATE USER [{user}] FOR LOGIN [{login}] WITH DEFAULT_SCHEMA = [dbo];";
                var position = script.IndexOf(createUser, StringComparison.Ordinal);
                Assert.True(position >= 0);
                var afterCreate = position + createUser.Length;
                await scriptSession.ApplyAsync([script[..afterCreate]], token);
                await RemapUserAsync();
                conflict = await Record.ExceptionAsync(() => scriptSession.ApplyAsync([script[afterCreate..]], token));
            }
            else
            {
                await using var applySession = new InterleavedLoginSession(session, RemapUserAsync);
                var error = await Record.ExceptionAsync(() => model.ApplyAsync(applySession, token));
                conflict = Assert.IsType<LoginStatementException>(error).InnerException;
                var pending = model.BuildStatements();
                Assert.DoesNotContain(pending, sql => sql.Contains("CREATE USER", StringComparison.Ordinal));
                Assert.Contains(pending, sql => sql.Contains("ADD MEMBER", StringComparison.Ordinal));
            }

            var otherSnapshot = await session.LoadLoginAsync(otherLogin, token);
            Assert.NotNull(otherSnapshot);
            var mapping = Assert.Single(otherSnapshot.Mappings, entry => entry.Database == "tempdb");
            Assert.Equal(user, mapping.UserName);
            Assert.DoesNotContain("db_datareader", mapping.Roles);
            Assert.NotNull(conflict);
            Assert.Contains("Reopen Login Properties", conflict.Message, StringComparison.Ordinal);
        }
        finally
        {
            await otherSession.ExecuteAsync(
                $"""
                IF EXISTS (SELECT 1 FROM tempdb.sys.database_principals WHERE name = N'{user}')
                    EXEC (N'USE [tempdb]; DROP USER [{user}];');
                IF SUSER_ID(N'{login}') IS NOT NULL DROP LOGIN [{login}];
                IF SUSER_ID(N'{otherLogin}') IS NOT NULL DROP LOGIN [{otherLogin}];
                """, _ => { }, CancellationToken.None);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task DLG007_D39_ExplicitAndEffectivePermissionsReflectAppliedChangesAndScripts(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port);
        var taskSession = await explorer.OpenLoginSessionAsync(null, token);
        await using var session = taskSession.Connection;
        var login = $"tsdm_grantee_{Guid.NewGuid():N}";
        var role = $"tsdm_role_{Guid.NewGuid():N}";

        try
        {
            await session.ApplyAsync(
                [$"CREATE LOGIN [{login}] WITH PASSWORD = N'Tsdm!Login#2026x';", $"CREATE SERVER ROLE [{role}];"], token);
            var model = new LoginModel();
            model.LoadExisting((await session.LoadLoginAsync(login, token))!);
            model.LoadSecurables(await session.LoadSecurablesAsync(login, token));

            var viewState = Assert.Single(model.SecurablePermissions, edit =>
                edit.Securable.Kind == LoginSecurableKind.Server && edit.Original.Name == "VIEW SERVER STATE");
            var viewRole = Assert.Single(model.SecurablePermissions, edit =>
                edit.Securable.Kind == LoginSecurableKind.ServerRole && edit.Securable.Name == role && edit.Original.Name == "VIEW DEFINITION");
            Assert.False(string.IsNullOrWhiteSpace(viewRole.Securable.Identity));
            Assert.Equal(LoginPermissionState.None, viewState.State);
            Assert.DoesNotContain("VIEW SERVER STATE", await session.LoadEffectivePermissionsAsync(login, viewState.Securable, token));

            model.SetSecurablePermission(viewState, LoginPermissionState.Grant);
            model.SetSecurablePermission(viewRole, LoginPermissionState.Grant);
            await session.ApplyAsync([model.BuildScript()], token);
            Assert.Contains("VIEW SERVER STATE", await session.LoadEffectivePermissionsAsync(login, viewState.Securable, token));

            model.LoadSecurables(await session.LoadSecurablesAsync(login, token));
            viewState = Assert.Single(model.SecurablePermissions, edit =>
                edit.Securable.Kind == LoginSecurableKind.Server && edit.Original.Name == "VIEW SERVER STATE");
            viewRole = Assert.Single(model.SecurablePermissions, edit =>
                edit.Securable.Kind == LoginSecurableKind.ServerRole && edit.Securable.Name == role && edit.Original.Name == "VIEW DEFINITION");
            Assert.Equal(LoginPermissionState.Grant, viewState.State);
            Assert.Equal(LoginPermissionState.Grant, viewRole.State);
            Assert.NotNull(viewRole.Original.Grantor);

            model.SetSecurablePermission(viewState, LoginPermissionState.Deny);
            model.SetSecurablePermission(viewRole, LoginPermissionState.None);
            await model.ApplyAsync(session, token);
            var catalog = await session.LoadSecurablesAsync(login, token);
            Assert.Contains(catalog.Single(entry => entry.Object == viewState.Securable).Permissions,
                permission => permission.Name == "VIEW SERVER STATE" && permission.State == LoginPermissionState.Deny);
            Assert.Contains(catalog.Single(entry => entry.Object == viewRole.Securable).Permissions,
                permission => permission.Name == "VIEW DEFINITION" && permission.State == LoginPermissionState.None);
            Assert.DoesNotContain("VIEW SERVER STATE", await session.LoadEffectivePermissionsAsync(login, viewState.Securable, token));
        }
        finally
        {
            await session.ApplyAsync(
                [$"IF SUSER_ID(N'{login}') IS NOT NULL DROP LOGIN [{login}];",
                 $"IF SUSER_ID(N'{role}') IS NOT NULL DROP SERVER ROLE [{role}];"], CancellationToken.None);
        }
    }

    [Theory]
    [InlineData(15417, LoginPermissionState.Deny)]
    [InlineData(15422, LoginPermissionState.Deny)]
    [InlineData(15425, LoginPermissionState.Deny)]
    [InlineData(15417, LoginPermissionState.None)]
    [InlineData(15422, LoginPermissionState.None)]
    [InlineData(15425, LoginPermissionState.None)]
    public async Task DLG007_D39_DenyingOrRevokingGrantWithOptionRemovesTheDownstreamGrant(int port, LoginPermissionState state)
    {
        const string permission = "VIEW SERVER STATE";
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port);
        var taskSession = await explorer.OpenLoginSessionAsync(null, token);
        await using var session = taskSession.Connection;
        var login = $"tsdm_grantor_{Guid.NewGuid():N}";
        var downstream = $"tsdm_grantee_{Guid.NewGuid():N}";

        async Task<LoginPermission> ReadPermissionAsync(string principal, LoginSecurable server)
        {
            var catalog = await session.LoadSecurablesAsync(principal, token);
            return Assert.Single(catalog.Single(entry => entry.Object == server).Permissions, item => item.Name == permission);
        }

        try
        {
            await session.ApplyAsync(
                [$"CREATE LOGIN [{login}] WITH PASSWORD = N'Tsdm!Login#2026x';",
                 $"CREATE LOGIN [{downstream}] WITH PASSWORD = N'Tsdm!Login#2026x';",
                 $"GRANT {permission} TO [{login}] WITH GRANT OPTION;",
                 $"EXEC (N'GRANT {permission} TO [{downstream}];') AS LOGIN = N'{login}';"], token);
            var model = new LoginModel();
            model.LoadExisting((await session.LoadLoginAsync(login, token))!);
            model.LoadSecurables(await session.LoadSecurablesAsync(login, token));
            var edit = Assert.Single(model.SecurablePermissions, item =>
                item.Securable.Kind == LoginSecurableKind.Server && item.Original.Name == permission);
            Assert.Equal(LoginPermissionState.GrantWithOption, edit.Original.State);
            Assert.Equal(login, (await ReadPermissionAsync(downstream, edit.Securable)).Grantor);

            model.SetSecurablePermission(edit, state);
            var expectedStatement = state == LoginPermissionState.None
                ? $"REVOKE {permission} FROM [{login}] CASCADE AS "
                : $"DENY {permission} TO [{login}] CASCADE AS ";
            Assert.Contains(expectedStatement, model.BuildScript(), StringComparison.Ordinal);
            await model.ApplyAsync(session, token);

            Assert.Equal(state, (await ReadPermissionAsync(login, edit.Securable)).State);
            Assert.Equal(LoginPermissionState.None, (await ReadPermissionAsync(downstream, edit.Securable)).State);
        }
        finally
        {
            await session.ApplyAsync(
                [$"IF SUSER_ID(N'{downstream}') IS NOT NULL DROP LOGIN [{downstream}];",
                 $"IF SUSER_ID(N'{login}') IS NOT NULL DROP LOGIN [{login}];"], CancellationToken.None);
        }
    }

    [Theory]
    [InlineData(15417, false)]
    [InlineData(15417, true)]
    [InlineData(15422, false)]
    [InlineData(15422, true)]
    [InlineData(15425, false)]
    [InlineData(15425, true)]
    public async Task DLG007_D39_ReplacedTargetLoginWithSameNameRejectsStaleGrantInOkAndScript(int port, bool runScript)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port);
        await using var otherSession = await explorer.OpenQuerySessionAsync(token);
        var grantee = $"tsdm_grantee_{Guid.NewGuid():N}";
        var target = $"tsdm_target_{Guid.NewGuid():N}";

        try
        {
            await otherSession.ExecuteAsync(
                $"""
                CREATE LOGIN [{grantee}] WITH PASSWORD = N'Tsdm!Login#2026x', CHECK_POLICY = OFF;
                CREATE LOGIN [{target}] WITH PASSWORD = N'Tsdm!Login#2026x', CHECK_POLICY = OFF;
                """, _ => { }, token);

            var opened = await explorer.OpenLoginSessionAsync(grantee, token);
            await using var session = opened.Connection;
            var model = new LoginModel();
            model.LoadExisting((await session.LoadLoginAsync(grantee, token))!);
            model.LoadSecurables(await session.LoadSecurablesAsync(grantee, token));

            var impersonate = Assert.Single(model.SecurablePermissions, edit =>
                edit.Securable.Kind == LoginSecurableKind.Login && edit.Securable.Name == target && edit.Original.Name == "IMPERSONATE");
            var originalIdentity = impersonate.Securable.Identity;
            Assert.False(string.IsNullOrWhiteSpace(originalIdentity));
            model.SetSecurablePermission(impersonate, LoginPermissionState.Grant);

            // Replace the target login with a new login that reuses the same name but gets a different SID.
            await otherSession.ExecuteAsync(
                $"""
                DROP LOGIN [{target}];
                CREATE LOGIN [{target}] WITH PASSWORD = N'Tsdm!Login#2026x', CHECK_POLICY = OFF;
                """, _ => { }, token);

            var error = runScript
                ? await Record.ExceptionAsync(async () =>
                {
                    var openedScript = await explorer.OpenLoginSessionAsync(null, token);
                    await using var scriptSession = openedScript.Connection;
                    await scriptSession.ApplyAsync([model.BuildScript()], token);
                })
                : await Record.ExceptionAsync(() => model.ApplyAsync(session, token));

            var conflict = runScript ? error : Assert.IsType<LoginStatementException>(error).InnerException;
            Assert.NotNull(conflict);
            Assert.Contains("Reopen Login Properties", conflict.Message, StringComparison.Ordinal);

            var refreshed = await session.LoadSecurablesAsync(grantee, token);
            var replacement = Assert.Single(refreshed, entry =>
                entry.Object.Kind == LoginSecurableKind.Login && entry.Object.Name == target);
            Assert.NotEqual(originalIdentity, replacement.Object.Identity);
            Assert.Contains(replacement.Permissions, permission =>
                permission.Name == "IMPERSONATE" && permission.State == LoginPermissionState.None);
        }
        finally
        {
            await otherSession.ExecuteAsync(
                $"""
                IF SUSER_ID(N'{grantee}') IS NOT NULL DROP LOGIN [{grantee}];
                IF SUSER_ID(N'{target}') IS NOT NULL DROP LOGIN [{target}];
                """, _ => { }, CancellationToken.None);
        }
    }

    [Theory]
    [InlineData(15417, false)]
    [InlineData(15422, true)]
    [InlineData(15422, false)]
    [InlineData(15425, true)]
    [InlineData(15425, false)]
    public async Task DLG007_D39_RestrictedOperatorCanStillLoadSecurablesAndEditLoginOnAlwaysOnInstance(
        int port, bool denyPerformanceState)
    {
        var token = TestContext.Current.CancellationToken;
        await using var adminExplorer = await Open(port);
        var adminTaskSession = await adminExplorer.OpenLoginSessionAsync(null, token);
        await using var adminSession = adminTaskSession.Connection;

        var operatorLogin = $"tsdm_op_{Guid.NewGuid():N}";
        var operatorPassword = $"Tsdm!{Guid.NewGuid():N}9a";
        var targetLogin = $"tsdm_target_{Guid.NewGuid():N}";

        try
        {
            var setupStatements = new List<string>
            {
                $"CREATE LOGIN [{operatorLogin}] WITH PASSWORD = N'{operatorPassword}', CHECK_POLICY = OFF;",
                $"CREATE LOGIN [{targetLogin}] WITH PASSWORD = N'Tsdm!Login#2026x', CHECK_POLICY = OFF;",
                $"GRANT ALTER ANY LOGIN TO [{operatorLogin}];",
                $"GRANT VIEW SERVER STATE TO [{operatorLogin}];"
            };
            if (denyPerformanceState)
            {
                setupStatements.Add($"DENY VIEW SERVER PERFORMANCE STATE TO [{operatorLogin}];");
            }
            else
            {
                setupStatements.Add(
                    $"""
                    USE [master];
                    CREATE USER [{operatorLogin}] FOR LOGIN [{operatorLogin}];
                    DENY SELECT ON sys.dm_hadr_availability_replica_states TO [{operatorLogin}];
                    """);
            }
            await adminSession.ApplyAsync(setupStatements, token);

            await using var operatorExplorer = await Open(port, operatorLogin, operatorPassword, pooled: false);
            var operatorTaskSession = await operatorExplorer.OpenLoginSessionAsync(targetLogin, token);
            await using var operatorSession = operatorTaskSession.Connection;

            Assert.True(operatorTaskSession.CanAlter);
            var sqlSession = Assert.IsType<SqlLoginSession>(operatorSession);

            // Confirm the replica-state DMV is genuinely inaccessible to this operator.
            await Assert.ThrowsAsync<SqlException>(() =>
                sqlSession.ApplyAsync(["SELECT TOP (0) * FROM sys.dm_hadr_availability_replica_states;"], token));

            var snapshot = await sqlSession.LoadLoginAsync(targetLogin, token);
            Assert.NotNull(snapshot);

            var securables = await sqlSession.LoadSecurablesAsync(targetLogin, assumeHadrEnabled: true, token);
            Assert.Contains(securables, entry => entry.Object.Kind == LoginSecurableKind.Server);
            Assert.Contains(securables, entry =>
                entry.Object.Kind == LoginSecurableKind.Login && entry.Object.Name == targetLogin &&
                !string.IsNullOrWhiteSpace(entry.Object.Identity));
            Assert.DoesNotContain(securables, entry => entry.Object.Kind == LoginSecurableKind.AvailabilityGroup);

            var model = new LoginModel();
            model.LoadExisting(snapshot);
            model.LoadSecurables(securables);
            model.DefaultDatabase = "tempdb";
            model.IsDisabled = true;

            var script = model.BuildScript();
            Assert.Contains($"ALTER LOGIN [{targetLogin}] WITH DEFAULT_DATABASE = [tempdb];", script, StringComparison.Ordinal);
            Assert.Contains($"ALTER LOGIN [{targetLogin}] DISABLE;", script, StringComparison.Ordinal);

            await model.ApplyAsync(sqlSession, token);
            var updated = await sqlSession.LoadLoginAsync(targetLogin, token);
            Assert.NotNull(updated);
            Assert.Equal("tempdb", updated.DefaultDatabase);
            Assert.True(updated.IsDisabled);
        }
        finally
        {
            // Don't clear all pools or KILL sessions: parallel tests share this server. The operator's
            // connections are unpooled, but SQL Server finishes logout asynchronously, so retry while
            // DROP LOGIN reports 15434 (still logged in).
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    await adminSession.ApplyAsync(
                        [$"""
                          IF EXISTS (SELECT 1 FROM master.sys.database_principals WHERE name = N'{operatorLogin}')
                              EXEC (N'USE [master]; DROP USER [{operatorLogin}];');
                          """,
                         $"IF SUSER_ID(N'{operatorLogin}') IS NOT NULL DROP LOGIN [{operatorLogin}];",
                         $"IF SUSER_ID(N'{targetLogin}') IS NOT NULL DROP LOGIN [{targetLogin}];"],
                        CancellationToken.None);
                    break;
                }
                catch (SqlException error) when (error.Number == 15434 && attempt < 40)
                {
                    await Task.Delay(250, CancellationToken.None);
                }
            }
        }
    }

    private sealed class InterleavedLoginSession(ILoginSession session, Func<Task> afterCreateUser) : ILoginSession
    {
        public Task<IReadOnlyList<LoginSecurablePermissions>> LoadSecurablesAsync(string? loginName, CancellationToken cancellationToken = default) =>
            session.LoadSecurablesAsync(loginName, cancellationToken);

        public Task<IReadOnlyList<string>> LoadEffectivePermissionsAsync(string loginName, LoginSecurable securable, CancellationToken cancellationToken = default) =>
            session.LoadEffectivePermissionsAsync(loginName, securable, cancellationToken);

        public Task<LoginDialogCatalog> LoadCatalogAsync(CancellationToken cancellationToken = default) =>
            session.LoadCatalogAsync(cancellationToken);

        public Task<LoginDatabaseMetadata> LoadDatabaseMetadataAsync(string database, CancellationToken cancellationToken = default) =>
            session.LoadDatabaseMetadataAsync(database, cancellationToken);

        public Task<LoginSnapshot?> LoadLoginAsync(string loginName, CancellationToken cancellationToken = default) =>
            session.LoadLoginAsync(loginName, cancellationToken);

        public async Task ApplyAsync(IReadOnlyList<string> statements, CancellationToken cancellationToken = default)
        {
            var statement = Assert.Single(statements);
            await session.ApplyAsync(statements, cancellationToken);
            if (statement.Contains("CREATE USER", StringComparison.Ordinal))
                await afterCreateUser();
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task DLG007_5_9_10_CreateLoginWithRoleMappingAndStatusThenAlterOnlyDefaultDatabase(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port);
        await using var cleanup = await explorer.OpenQuerySessionAsync(token);
        var loginName = $"tsdm_login_{Guid.NewGuid():N}";

        try
        {
            var created = await explorer.OpenLoginSessionAsync(null, token);
            Assert.True(created.CanAlter);
            await using (var session = created.Connection)
            {
                var model = new LoginModel();
                model.ApplyCatalog(await session.LoadCatalogAsync(token));
                Assert.Contains("tempdb", model.Databases);
                Assert.Contains("English", model.Languages);
                Assert.Contains("dbcreator", model.AvailableServerRoles);

                model.LoginName = loginName;
                model.Password = "Tsdm!Login#2026x";
                model.ConfirmPassword = model.Password;
                model.ServerRoles = ["dbcreator"];
                model.Mappings = [new LoginUserMapping("tempdb", loginName, "dbo", ["db_datareader"])];
                model.IsDisabled = true;
                Assert.Null(model.Validate());

                await session.ApplyAsync(model.BuildStatements(), token);
            }

            var opened = await explorer.OpenLoginSessionAsync(loginName, token);
            Assert.True(opened.CanAlter);
            await using (var session = opened.Connection)
            {
                var snapshot = await session.LoadLoginAsync(loginName, token);
                Assert.NotNull(snapshot);
                Assert.Equal(LoginAuthentication.SqlServer, snapshot!.Authentication);
                Assert.True(snapshot.IsPolicyChecked);
                Assert.True(snapshot.IsExpirationChecked);
                Assert.True(snapshot.IsMustChange);
                Assert.True(snapshot.IsDisabled);
                Assert.False(snapshot.IsConnectDenied);
                Assert.Equal("master", snapshot.DefaultDatabase);
                Assert.Contains("dbcreator", snapshot.ServerRoles);
                var mapping = Assert.Single(snapshot.Mappings);
                Assert.Equal("tempdb", mapping.Database);
                Assert.Equal(loginName, mapping.UserName);
                Assert.Equal("dbo", mapping.DefaultSchema);
                Assert.Contains("db_datareader", mapping.Roles);

                var model = new LoginModel();
                model.ApplyCatalog(await session.LoadCatalogAsync(token));
                model.LoadExisting(snapshot);
                model.DefaultDatabase = "tempdb";
                var statement = Assert.Single(model.BuildStatements());
                Assert.Equal($"ALTER LOGIN [{loginName}] WITH DEFAULT_DATABASE = [tempdb];", statement);
                await session.ApplyAsync([statement], token);

                var reloaded = await session.LoadLoginAsync(loginName, token);
                Assert.Equal("tempdb", reloaded!.DefaultDatabase);
            }
        }
        finally
        {
            await cleanup.ExecuteAsync(
                $"""
                IF EXISTS (SELECT 1 FROM tempdb.sys.database_principals WHERE name = N'{loginName}')
                    EXEC (N'USE [tempdb]; DROP USER [{loginName}];');
                IF SUSER_ID(N'{loginName}') IS NOT NULL DROP LOGIN [{loginName}];
                """,
                _ => { },
                CancellationToken.None);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task DLG007_PolicyAndPasswordAlterStatementsAreAcceptedByTheEngine(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port);
        await using var cleanup = await explorer.OpenQuerySessionAsync(token);
        var loginName = $"tsdm_login_{Guid.NewGuid():N}";

        try
        {
            var taskSession = await explorer.OpenLoginSessionAsync(null, token);
            await using var session = taskSession.Connection;
            var model = new LoginModel { LoginName = loginName, Password = "Tsdm!Login#2026x", ConfirmPassword = "Tsdm!Login#2026x" };
            model.ApplyCatalog(await session.LoadCatalogAsync(token));
            model.MustChange = false;
            await session.ApplyAsync(model.BuildStatements(), token);

            // Turning the policy off also clears expiration in one ALTER LOGIN.
            var off = new LoginModel();
            off.LoadExisting((await session.LoadLoginAsync(loginName, token))!);
            off.EnforcePolicy = false;
            await session.ApplyAsync(off.BuildStatements(), token);
            var afterOff = (await session.LoadLoginAsync(loginName, token))!;
            Assert.False(afterOff.IsPolicyChecked);
            Assert.False(afterOff.IsExpirationChecked);

            // Policy and expiration back on with a new password that must change at next login.
            var on = new LoginModel();
            on.LoadExisting(afterOff);
            on.Password = "Tsdm!Login#2027y";
            on.ConfirmPassword = on.Password;
            on.EnforcePolicy = true;
            on.EnforceExpiration = true;
            on.MustChange = true;
            await session.ApplyAsync(on.BuildStatements(), token);
            var afterOn = (await session.LoadLoginAsync(loginName, token))!;
            Assert.True(afterOn.IsPolicyChecked);
            Assert.True(afterOn.IsExpirationChecked);
            Assert.True(afterOn.IsMustChange);
        }
        finally
        {
            await cleanup.ExecuteAsync(
                $"IF SUSER_ID(N'{loginName}') IS NOT NULL DROP LOGIN [{loginName}];",
                _ => { },
                CancellationToken.None);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task DLG007_6_8_AlterServerRolesAndStatusAndReflectDisabledBadgeInExplorer(int port)
    {
        var token = TestContext.Current.CancellationToken;
        await using var explorer = await Open(port);
        await using var cleanup = await explorer.OpenQuerySessionAsync(token);
        var loginName = $"tsdm_login_{Guid.NewGuid():N}";

        try
        {
            var createSession = await explorer.OpenLoginSessionAsync(null, token);
            await using (var session = createSession.Connection)
            {
                var created = new LoginModel
                {
                    LoginName = loginName,
                    Password = "Tsdm!Login#2026x",
                    ConfirmPassword = "Tsdm!Login#2026x"
                };
                created.ApplyCatalog(await session.LoadCatalogAsync(token));
                created.MustChange = false;
                await session.ApplyAsync(created.BuildStatements(), token);
            }

            // Add dbcreator, deny CONNECT SQL, and disable login.
            var editSession = await explorer.OpenLoginSessionAsync(loginName, token);
            await using (var session = editSession.Connection)
            {
                var model = new LoginModel();
                model.ApplyCatalog(await session.LoadCatalogAsync(token));
                model.LoadExisting((await session.LoadLoginAsync(loginName, token))!);
                model.SetServerRole("dbcreator", true);
                model.IsConnectDenied = true;
                model.IsDisabled = true;

                await session.ApplyAsync(model.BuildStatements(), token);

                var reloaded = (await session.LoadLoginAsync(loginName, token))!;
                Assert.Contains("dbcreator", reloaded.ServerRoles);
                Assert.True(reloaded.IsConnectDenied);
                Assert.True(reloaded.IsDisabled);
            }

            // Verify Object Explorer reports DisabledLogin after refresh.
            var tree = new ObjectExplorerModel();
            var (root, _) = tree.ConnectServer(explorer);
            var security = root.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Security);
            await tree.LoadNodeAsync(security);
            var loginsFolder = security.Children.Single(child => child.FolderKind == ObjectExplorerFolderKind.Logins);
            await tree.LoadNodeAsync(loginsFolder);
            var disabledNode = loginsFolder.Children.Single(child =>
                string.Equals(child.ObjectName, loginName, StringComparison.OrdinalIgnoreCase));
            Assert.Equal(ObjectExplorerNodeKind.DisabledLogin, disabledNode.Kind);

            // Drop dbcreator, grant CONNECT SQL, and re-enable login.
            var restoreSession = await explorer.OpenLoginSessionAsync(loginName, token);
            await using (var session = restoreSession.Connection)
            {
                var model = new LoginModel();
                model.ApplyCatalog(await session.LoadCatalogAsync(token));
                model.LoadExisting((await session.LoadLoginAsync(loginName, token))!);
                model.SetServerRole("dbcreator", false);
                model.IsConnectDenied = false;
                model.IsDisabled = false;

                await session.ApplyAsync(model.BuildStatements(), token);

                var reloaded = (await session.LoadLoginAsync(loginName, token))!;
                Assert.DoesNotContain("dbcreator", reloaded.ServerRoles);
                Assert.False(reloaded.IsConnectDenied);
                Assert.False(reloaded.IsDisabled);
            }

            await tree.RefreshAndSelectLoginAsync(root, loginName);
            var enabledNode = loginsFolder.Children.Single(child =>
                string.Equals(child.ObjectName, loginName, StringComparison.OrdinalIgnoreCase));
            Assert.Equal(ObjectExplorerNodeKind.Login, enabledNode.Kind);
        }
        finally
        {
            await cleanup.ExecuteAsync(
                $"IF SUSER_ID(N'{loginName}') IS NOT NULL DROP LOGIN [{loginName}];",
                _ => { },
                CancellationToken.None);
        }
    }
}
