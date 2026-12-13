using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class LoginModelTests
{
    private static LoginSnapshot SqlLogin(
        string defaultDatabase = "master",
        bool policy = true,
        bool expiration = false,
        bool locked = false) => new(
        Name: "appuser",
        Authentication: LoginAuthentication.SqlServer,
        IsPolicyChecked: policy,
        IsExpirationChecked: expiration,
        IsMustChange: false,
        DefaultDatabase: defaultDatabase,
        DefaultLanguage: "us_english",
        ServerRoles: ["dbcreator"],
        Mappings: [new LoginUserMapping("Sales", "appuser", "dbo", ["db_datareader"])],
        IsConnectDenied: false,
        IsDisabled: false,
        IsLockedOut: locked);

    [Fact]
    public void DLG007_2_NewLoginDefaultsToSqlAuthenticationWithPolicyBoxesEnabledAndChecked()
    {
        var model = new LoginModel();

        Assert.True(model.IsNew);
        Assert.Equal(LoginAuthentication.SqlServer, model.Authentication);
        Assert.True(model.IsPasswordEnabled);
        Assert.True(model.EnforcePolicy);
        Assert.True(model.EnforceExpiration);
        Assert.True(model.MustChange);
        Assert.True(model.IsEnforcePolicyEnabled);
        Assert.True(model.IsEnforceExpirationEnabled);
        Assert.True(model.IsMustChangeEnabled);
        Assert.Equal("master", model.DefaultDatabase);
        Assert.Equal("<default>", model.DefaultLanguage);
    }

    [Fact]
    public void DLG007_3_UncheckingEnforcePolicyDisablesAndUnchecksDependents()
    {
        var model = new LoginModel { EnforcePolicy = false };

        Assert.False(model.EnforcePolicy);
        Assert.False(model.EnforceExpiration);
        Assert.False(model.MustChange);
        Assert.False(model.IsEnforceExpirationEnabled);
        Assert.False(model.IsMustChangeEnabled);

        // Dependents stay off when re-enabling the policy; they become editable again.
        model.EnforcePolicy = true;
        Assert.False(model.EnforceExpiration);
        Assert.True(model.IsEnforceExpirationEnabled);
        Assert.False(model.IsMustChangeEnabled);
    }

    [Fact]
    public void DLG007_5_UncheckingExpirationUnchecksAndDisablesMustChange()
    {
        var model = new LoginModel { EnforceExpiration = false };

        Assert.True(model.EnforcePolicy);
        Assert.False(model.MustChange);
        Assert.False(model.IsMustChangeEnabled);
    }

    [Fact]
    public void DLG007_WindowsAuthenticationDisablesPasswordGroupAndChecksPolicyBoxes()
    {
        var model = new LoginModel { EnforcePolicy = false };
        model.Authentication = LoginAuthentication.Windows;

        Assert.False(model.IsPasswordEnabled);
        Assert.False(model.IsEnforcePolicyEnabled);
        Assert.False(model.IsEnforceExpirationEnabled);
        Assert.False(model.IsMustChangeEnabled);
        Assert.True(model.EnforcePolicy && model.EnforceExpiration && model.MustChange);
        Assert.True(model.ShowWindowsHint);
    }

    [Fact]
    public void DLG007_4_MismatchedPasswordsFailValidation()
    {
        var model = new LoginModel { LoginName = "appuser", Password = "Secret#1", ConfirmPassword = "Secret#2" };

        Assert.Equal(LoginValidationErrorKind.PasswordMismatch, model.Validate());

        model.ConfirmPassword = "Secret#1";
        Assert.Null(model.Validate());
    }

    [Fact]
    public void DLG007_EmptyNameFailsValidation()
    {
        var model = new LoginModel { Password = "a", ConfirmPassword = "a" };
        Assert.Equal(LoginValidationErrorKind.EmptyLoginName, model.Validate());

        model.LoginName = new string('x', LoginModel.MaxLoginNameLength + 1);
        Assert.Equal(LoginValidationErrorKind.LoginNameTooLong, model.Validate());
    }

    [Fact]
    public void DLG007_5_NewSqlLoginBuildsCreateLoginStatement()
    {
        var model = new LoginModel
        {
            LoginName = "app]user",
            Password = "O'Brien#1",
            ConfirmPassword = "O'Brien#1",
            DefaultDatabase = "Sales",
            DefaultLanguage = "us_english"
        };

        var statement = Assert.Single(model.BuildStatements());
        Assert.Equal(
            "CREATE LOGIN [app]]user] WITH PASSWORD = N'O''Brien#1' MUST_CHANGE, DEFAULT_DATABASE = [Sales], " +
            "DEFAULT_LANGUAGE = [us_english], CHECK_EXPIRATION = ON, CHECK_POLICY = ON;",
            statement);
    }

    [Fact]
    public void DLG007_NewLoginWithoutPolicyOmitsMustChangeAndDefaultLanguage()
    {
        var model = new LoginModel { LoginName = "svc", Password = "p", ConfirmPassword = "p", EnforcePolicy = false };

        Assert.Equal(
            "CREATE LOGIN [svc] WITH PASSWORD = N'p', DEFAULT_DATABASE = [master], CHECK_EXPIRATION = OFF, CHECK_POLICY = OFF;",
            Assert.Single(model.BuildStatements()));
    }

    [Fact]
    public void DLG007_NewWindowsLoginUsesFromWindows()
    {
        var model = new LoginModel { LoginName = @"CORP\alice" };
        model.Authentication = LoginAuthentication.Windows;

        Assert.Equal(
            @"CREATE LOGIN [CORP\alice] FROM WINDOWS WITH DEFAULT_DATABASE = [master];",
            Assert.Single(model.BuildStatements()));
    }

    [Fact]
    public void DLG007_9_ScriptForNewLoginFollowsDocumentedOrder()
    {
        var model = new LoginModel
        {
            LoginName = "appuser",
            Password = "pw",
            ConfirmPassword = "pw",
            DefaultDatabase = "Sales",
            ServerRoles = ["dbcreator"],
            Mappings = [new LoginUserMapping("Sales", "appuser", "dbo", ["db_datareader", "public"])],
            IsConnectDenied = true,
            IsDisabled = true
        };

        var script = model.BuildScript("Warning: clear text.");
        var statements = model.BuildStatements();
        var roleChange = statements[4];
        Assert.Contains("u.name = N'appuser'", roleChange, StringComparison.Ordinal);
        Assert.Contains("p.name = N'appuser'", roleChange, StringComparison.Ordinal);
        Assert.Contains("THROW 50000", roleChange, StringComparison.Ordinal);
        Assert.EndsWith("ALTER ROLE [db_datareader] ADD MEMBER [appuser];", roleChange, StringComparison.Ordinal);
        Assert.Equal(
        [
            "CREATE LOGIN [appuser] WITH PASSWORD = N'pw' MUST_CHANGE, DEFAULT_DATABASE = [Sales], CHECK_EXPIRATION = ON, CHECK_POLICY = ON;",
            "ALTER SERVER ROLE [dbcreator] ADD MEMBER [appuser];",
            "USE [Sales];",
            "CREATE USER [appuser] FOR LOGIN [appuser] WITH DEFAULT_SCHEMA = [dbo];",
            roleChange,
            "USE [master];",
            "DENY CONNECT SQL TO [appuser];",
            "ALTER LOGIN [appuser] DISABLE;"
        ], statements);
        Assert.Equal(string.Join(Environment.NewLine, ["-- Warning: clear text.", .. statements, string.Empty]), script);
    }

    [Fact]
    public void DLG007_PublicRoleIsAlwaysPresentAndNeverScripted()
    {
        var model = new LoginModel { LoginName = "a", Password = "p", ConfirmPassword = "p", ServerRoles = [] };

        Assert.Contains(LoginModel.PublicRole, model.ServerRoles);
        Assert.DoesNotContain(model.BuildStatements(), statement => statement.Contains("SERVER ROLE", StringComparison.Ordinal));
    }

    [Fact]
    public void DLG007_10_ExistingLoginLoadsRolesMappingsAndStatusAndIsReadOnlyForNameAndAuthentication()
    {
        var model = new LoginModel();
        model.LoadExisting(SqlLogin() with { IsDisabled = true, IsConnectDenied = true });

        Assert.False(model.IsNew);
        Assert.False(model.IsLoginNameEditable);
        Assert.False(model.IsAuthenticationEditable);
        Assert.Equal(LoginModel.PasswordMask, model.Password);
        Assert.Equal(LoginModel.PasswordMask, model.ConfirmPassword);
        Assert.Contains("dbcreator", model.ServerRoles);
        Assert.Contains(LoginModel.PublicRole, model.ServerRoles);
        Assert.Equal("Sales", Assert.Single(model.Mappings).Database);
        Assert.True(model.IsDisabled);
        Assert.True(model.IsConnectDenied);
        Assert.False(model.HasChanges);
        Assert.Empty(model.BuildStatements());

        model.LoginName = "renamed";
        model.Authentication = LoginAuthentication.Windows;
        Assert.Equal("appuser", model.LoginName);
        Assert.Equal(LoginAuthentication.SqlServer, model.Authentication);
    }

    [Fact]
    public void DLG007_10_ChangingOnlyDefaultDatabaseScriptsSingleAlterLogin()
    {
        var model = new LoginModel();
        model.LoadExisting(SqlLogin());
        model.DefaultDatabase = "Sales";

        Assert.True(model.HasChanges);
        Assert.Equal("ALTER LOGIN [appuser] WITH DEFAULT_DATABASE = [Sales];", Assert.Single(model.BuildStatements()));
        Assert.Equal("ALTER LOGIN [appuser] WITH DEFAULT_DATABASE = [Sales];" + Environment.NewLine,
            model.BuildScript("ignored for existing logins"));
    }

    [Fact]
    public void DLG007_ExistingLoginPasswordChangeIsMaskedInScriptButSentOnApply()
    {
        var model = new LoginModel();
        model.LoadExisting(SqlLogin(locked: true));

        Assert.False(model.IsSpecifyOldPasswordEnabled);
        Assert.False(model.IsMustChangeEnabled);
        model.Password = "New#1";
        model.ConfirmPassword = "New#1";
        Assert.True(model.IsSpecifyOldPasswordEnabled);
        model.SpecifyOldPassword = true;
        Assert.Equal(LoginValidationErrorKind.EmptyOldPassword, model.Validate());
        model.OldPassword = "Old#1";
        Assert.Null(model.Validate());

        Assert.Equal("ALTER LOGIN [appuser] WITH PASSWORD = N'New#1' OLD_PASSWORD = N'Old#1';",
            Assert.Single(model.BuildStatements()));
        var script = model.BuildScript();
        Assert.DoesNotContain("New#1", script, StringComparison.Ordinal);
        Assert.DoesNotContain("Old#1", script, StringComparison.Ordinal);
        Assert.Contains("PASSWORD = N'********'", script, StringComparison.Ordinal);
    }

    [Fact]
    public void DLG007_NewPasswordForLockedLoginUnlocksIt()
    {
        var model = new LoginModel();
        model.LoadExisting(SqlLogin(locked: true, expiration: true));
        model.Password = "New#1";
        model.ConfirmPassword = "New#1";
        Assert.True(model.IsMustChangeEnabled);
        model.MustChange = true;

        Assert.Equal("ALTER LOGIN [appuser] WITH PASSWORD = N'New#1' MUST_CHANGE UNLOCK;", Assert.Single(model.BuildStatements()));
    }

    [Fact]
    public void DLG007_ExistingLoginPolicyChangesOrderPolicyAndExpiration()
    {
        var off = new LoginModel();
        off.LoadExisting(SqlLogin(policy: true, expiration: true));
        off.EnforcePolicy = false;
        Assert.Equal("ALTER LOGIN [appuser] WITH CHECK_EXPIRATION = OFF, CHECK_POLICY = OFF;", Assert.Single(off.BuildStatements()));

        var on = new LoginModel();
        on.LoadExisting(SqlLogin(policy: false, expiration: false));
        on.EnforcePolicy = true;
        on.EnforceExpiration = true;
        Assert.Equal("ALTER LOGIN [appuser] WITH CHECK_POLICY = ON, CHECK_EXPIRATION = ON;", Assert.Single(on.BuildStatements()));
    }

    [Fact]
    public void DLG007_CatalogAddsDefaultTokensAndKeepsCurrentValues()
    {
        var model = new LoginModel();
        model.ApplyCatalog(new LoginDialogCatalog(["Sales", "tempdb"], ["Deutsch", "us_english"], ["public", "sysadmin"]));

        Assert.Equal(["master", "Sales", "tempdb"], model.Databases);
        Assert.Equal(["<default>", "Deutsch", "us_english"], model.Languages);
        Assert.Equal(["public", "sysadmin"], model.AvailableServerRoles);
    }

    [Fact]
    public void DLG007_6_ServerRoleToggleAddsAndDropsMembersAndProtectsPublicAndSaSysadmin()
    {
        var created = new LoginModel { LoginName = "appuser", Password = "p", ConfirmPassword = "p" };
        Assert.False(created.IsServerRoleEditable(LoginModel.PublicRole));
        Assert.True(created.IsServerRoleEditable("dbcreator"));
        created.SetServerRole(LoginModel.PublicRole, false);
        Assert.Contains(LoginModel.PublicRole, created.ServerRoles);

        created.SetServerRole("dbcreator", true);
        Assert.Contains("ALTER SERVER ROLE [dbcreator] ADD MEMBER [appuser];", created.BuildStatements());
        created.SetServerRole("dbcreator", false);
        Assert.DoesNotContain(created.BuildStatements(), s => s.Contains("SERVER ROLE", StringComparison.Ordinal));

        var existing = new LoginModel();
        existing.LoadExisting(SqlLogin());
        existing.SetServerRole("dbcreator", false);
        existing.SetServerRole("bulkadmin", true);
        Assert.True(existing.HasChanges);
        Assert.Equal(
        [
            "ALTER SERVER ROLE [bulkadmin] ADD MEMBER [appuser];",
            "ALTER SERVER ROLE [dbcreator] DROP MEMBER [appuser];"
        ], existing.BuildStatements());

        existing.SetServerRole("bulkadmin", false);
        existing.SetServerRole("dbcreator", true);
        Assert.False(existing.HasChanges);
        Assert.Empty(existing.BuildStatements());

        var sa = new LoginModel();
        sa.LoadExisting(SqlLogin() with { Name = "sa", ServerRoles = [LoginModel.SysAdminRole] });
        Assert.False(sa.IsServerRoleEditable(LoginModel.PublicRole));
        Assert.False(sa.IsServerRoleEditable(LoginModel.SysAdminRole));
        Assert.True(sa.IsServerRoleEditable("dbcreator"));
        sa.SetServerRole(LoginModel.SysAdminRole, false);
        Assert.Contains(LoginModel.SysAdminRole, sa.ServerRoles);
        Assert.Empty(sa.BuildStatements());
    }

    [Fact]
    public void DLG007_8_ExistingLoginStatusChangesEmitConnectAndEnableDisableStatements()
    {
        var disable = new LoginModel();
        disable.LoadExisting(SqlLogin());
        disable.IsConnectDenied = true;
        disable.IsDisabled = true;
        Assert.True(disable.HasChanges);
        Assert.Equal(
        [
            "DENY CONNECT SQL TO [appuser];",
            "ALTER LOGIN [appuser] DISABLE;"
        ], disable.BuildStatements());

        var enable = new LoginModel();
        enable.LoadExisting(SqlLogin() with { IsConnectDenied = true, IsDisabled = true });
        enable.IsConnectDenied = false;
        enable.IsDisabled = false;
        Assert.True(enable.HasChanges);
        Assert.Equal(
        [
            "GRANT CONNECT SQL TO [appuser];",
            "ALTER LOGIN [appuser] ENABLE;"
        ], enable.BuildStatements());
    }

    [Fact]
    public void DLG007_ExistingLoginCombinedChangesFollowDocumentedOrder()
    {
        var model = new LoginModel();
        model.LoadExisting(SqlLogin());
        model.DefaultDatabase = "Sales";
        model.SetServerRole("bulkadmin", true);
        model.SetServerRole("dbcreator", false);
        model.IsConnectDenied = true;
        model.IsDisabled = true;

        Assert.Equal(
        [
            "ALTER LOGIN [appuser] WITH DEFAULT_DATABASE = [Sales];",
            "ALTER SERVER ROLE [bulkadmin] ADD MEMBER [appuser];",
            "ALTER SERVER ROLE [dbcreator] DROP MEMBER [appuser];",
            "DENY CONNECT SQL TO [appuser];",
            "ALTER LOGIN [appuser] DISABLE;"
        ], model.BuildStatements());
    }

    [Fact]
    public void DLG007_7_ExistingMappingsScriptOnlyChangedUsersAndRoles()
    {
        var model = new LoginModel();
        model.ApplyCatalog(new LoginDialogCatalog(["Sales", "Remove", "Owned", "Offline"], [], [], ["Offline"]));
        var snapshot = SqlLogin();
        model.LoadExisting(snapshot with
        {
            Sid = new byte[] { 0xDE, 0xAD },
            Mappings =
            [
                .. snapshot.Mappings,
                new("Remove", "olduser", "dbo", []),
                new("Owned", "dbo", "dbo", [])
            ]
        });

        model.SetMappingNames("Sales", "sales]user", "next]schema");
        model.SetDatabaseRole("Sales", "reporting", true);
        model.SetDatabaseRole("Sales", "db_datareader", false);
        model.SetDatabaseRole("Sales", "public", false);
        model.SetMapped("Remove", false);
        model.SetMapped("Owned", false);
        model.SetMapped("Offline", true);

        Assert.Equal("olduser", Assert.Single(model.RemovedMappings).UserName);
        Assert.Equal("dbo", model.FindMapping("Owned")!.UserName);
        Assert.Null(model.FindMapping("Offline"));
        var statements = model.BuildStatements();
        Assert.Equal(7, statements.Count);
        Assert.Equal("USE [Sales];", statements[0]);
        Assert.Equal("USE [Remove];", statements[4]);
        Assert.Equal("USE [master];", statements[6]);
        AssertGuardedMappingChange(statements[1], "appuser",
            "ALTER USER [appuser] WITH NAME = [sales]]user], DEFAULT_SCHEMA = [next]]schema];");
        AssertGuardedMappingChange(statements[2], "sales]user", "ALTER ROLE [reporting] ADD MEMBER [sales]]user];");
        AssertGuardedMappingChange(statements[3], "sales]user", "ALTER ROLE [db_datareader] DROP MEMBER [sales]]user];");
        AssertGuardedMappingChange(statements[5], "olduser", "DROP USER [olduser];");
    }

    private static void AssertGuardedMappingChange(string batch, string user, string change)
    {
        Assert.Contains($"u.name = N'{user}'", batch, StringComparison.Ordinal);
        Assert.Contains("p.name = N'appuser' AND p.sid = 0xDEAD", batch, StringComparison.Ordinal);
        Assert.Contains("THROW 50000", batch, StringComparison.Ordinal);
        Assert.EndsWith(change, batch, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DLG007_7_FailedRoleChangeKeepsOnlyUnappliedChangesPending()
    {
        var model = new LoginModel { LoginName = "appuser", Password = "Password#1", ConfirmPassword = "Password#1" };
        model.SetMapped("Sales", true);
        model.SetDatabaseRole("Sales", "reporting", true);

        await using var session = new RetrySession();
        var token = TestContext.Current.CancellationToken;
        var error = await Assert.ThrowsAsync<LoginStatementException>(() => model.ApplyAsync(session, token));
        Assert.False(model.IsNew);
        var pending = model.BuildStatements();
        Assert.Equal(3, pending.Count);
        Assert.Equal("USE [Sales];", pending[0]);
        Assert.Contains("u.name = N'appuser'", pending[1], StringComparison.Ordinal);
        Assert.EndsWith("ALTER ROLE [reporting] ADD MEMBER [appuser];", pending[1], StringComparison.Ordinal);
        Assert.Equal("USE [master];", pending[2]);
        Assert.Equal($"USE [Sales]; {pending[1]}", error.Statement);

        await model.ApplyAsync(session, token);
        Assert.False(model.HasChanges);
        Assert.Equal(3, session.Applied.Count);
        Assert.Single(session.Applied, sql => sql.StartsWith("CREATE LOGIN", StringComparison.Ordinal));
        Assert.Single(session.Applied, sql => sql.Contains("CREATE USER", StringComparison.Ordinal));
    }

    [Fact]
    public async Task DLG007_D39_PartialCreateScriptsAndRetriesAgainstTheCreatedLogin()
    {
        var model = new LoginModel { LoginName = "  appuser", Password = "Password#1", ConfirmPassword = "Password#1" };
        model.LoadSecurables([new(new(LoginSecurableKind.Server, "srv01"), [new("VIEW SERVER STATE")])]);
        model.SetSecurablePermission(Assert.Single(model.SecurablePermissions), LoginPermissionState.Grant);
        const string grant = "GRANT VIEW SERVER STATE TO [appuser];";
        await using var session = new RetrySession("GRANT VIEW SERVER STATE");
        var token = TestContext.Current.CancellationToken;

        var error = await Assert.ThrowsAsync<LoginStatementException>(() => model.ApplyAsync(session, token));
        Assert.Equal(grant, error.Statement);
        Assert.Equal(grant, model.BuildScript().Trim());
        Assert.Equal("appuser", model.LoginName);

        await model.ApplyAsync(session, token);
        Assert.Equal(2, session.Applied.Count);
        Assert.StartsWith("CREATE LOGIN [appuser]", session.Applied[0], StringComparison.Ordinal);
        Assert.Equal(grant, session.Applied[1]);
        Assert.False(model.HasChanges);
    }

    [Fact]
    public async Task DLG007_D39_ScriptsQuotedTargetsAndRetainsOnlyUnappliedEdits()
    {
        var model = new LoginModel();
        model.LoadExisting(SqlLogin() with { Name = "app]user", Sid = new byte[] { 0xCA, 0xFE } });
        model.LoadSecurables(
        [
            new(new(LoginSecurableKind.Endpoint, "pipe]endpoint"), [new("CONNECT", "grant]or", LoginPermissionState.GrantWithOption)]),
            new(new(LoginSecurableKind.Login, "target]login"), [new("VIEW DEFINITION")]),
            new(new(LoginSecurableKind.ServerRole, "report]role"), [new("ALTER")])
        ]);
        var permissions = model.SecurablePermissions;
        Assert.False(model.HasChanges);
        model.SetSecurablePermission(permissions[0], LoginPermissionState.None);
        model.SetSecurablePermission(permissions[0], LoginPermissionState.Grant);
        Assert.Equal(LoginPermissionState.GrantWithOption, permissions[0].State);
        Assert.False(model.HasChanges);

        model.SetSecurablePermission(permissions[0], LoginPermissionState.None);
        model.SetSecurablePermission(permissions[1], LoginPermissionState.Deny);
        model.SetSecurablePermission(permissions[2], LoginPermissionState.Grant);
        var script = model.BuildScript();
        Assert.Contains("sid = 0xCAFE", script, StringComparison.Ordinal);
        Assert.Contains("REVOKE CONNECT ON ENDPOINT::[pipe]]endpoint] FROM [app]]user] CASCADE AS [grant]]or];", script, StringComparison.Ordinal);
        Assert.Contains("DENY VIEW DEFINITION ON LOGIN::[target]]login] TO [app]]user];", script, StringComparison.Ordinal);
        Assert.Contains("GRANT ALTER ON SERVER ROLE::[report]]role] TO [app]]user];", script, StringComparison.Ordinal);

        await using var session = new RetrySession("DENY VIEW DEFINITION");
        var token = TestContext.Current.CancellationToken;
        await Assert.ThrowsAsync<LoginStatementException>(() => model.ApplyAsync(session, token));
        Assert.Equal(LoginPermissionState.None, permissions[0].Original.State);
        Assert.DoesNotContain("REVOKE", model.BuildScript(), StringComparison.Ordinal);
        await model.ApplyAsync(session, token);
        Assert.False(model.HasChanges);
        Assert.Equal(3, session.Applied.Count);
    }

    [Fact]
    public void DLG007_D39_ConnectSqlIsSharedWithStatusAndSecurablesPrecedeDisable()
    {
        var model = new LoginModel();
        model.LoadExisting(SqlLogin());
        model.IsConnectDenied = true;
        model.LoadSecurables(
        [
            new(new(LoginSecurableKind.Server, "srv01"), [new("CONNECT SQL", "sa", LoginPermissionState.Grant)])
        ]);
        var connect = Assert.Single(model.SecurablePermissions);
        Assert.Equal(LoginPermissionState.Deny, connect.State);
        model.IsDisabled = true;
        Assert.Equal(["DENY CONNECT SQL TO [appuser] AS [sa];", "ALTER LOGIN [appuser] DISABLE;"], model.BuildStatements());

        model.SetSecurablePermission(connect, LoginPermissionState.None);
        Assert.False(model.IsConnectDenied);
        Assert.Equal(["REVOKE CONNECT SQL FROM [appuser] AS [sa];", "ALTER LOGIN [appuser] DISABLE;"], model.BuildStatements());
        model.IsConnectDenied = true;
        model.IsConnectDenied = false;
        Assert.Equal(["ALTER LOGIN [appuser] DISABLE;"], model.BuildStatements());
    }

    [Theory]
    [InlineData(LoginPermissionState.None, "REVOKE VIEW ANY DATABASE FROM [appuser] CASCADE AS [sa];")]
    [InlineData(LoginPermissionState.Deny, "DENY VIEW ANY DATABASE TO [appuser] CASCADE AS [sa];")]
    public void DLG007_D39_RefreshSecurablesRebasesPendingEditOnRefreshedGrantOption(
        LoginPermissionState pendingState, string expectedStatement)
    {
        var server = new LoginSecurable(LoginSecurableKind.Server, "srv01");
        var model = new LoginModel();
        model.LoadExisting(SqlLogin());
        model.LoadSecurables([new(server, [new("VIEW ANY DATABASE", "sa", LoginPermissionState.Grant)])]);

        var edit = Assert.Single(model.SecurablePermissions);
        model.SetSecurablePermission(edit, pendingState);
        Assert.False(edit.RequiresCascade);

        model.RefreshSecurables([new(server, [new("VIEW ANY DATABASE", "sa", LoginPermissionState.GrantWithOption)])]);

        var rebased = Assert.Single(model.SecurablePermissions);
        Assert.Equal(LoginPermissionState.GrantWithOption, rebased.Original.State);
        Assert.Equal(pendingState, rebased.State);
        Assert.True(rebased.RequiresCascade);
        Assert.Equal([expectedStatement], model.BuildStatements());
        var script = model.BuildScript(cascadeWarning: "Cascade warning.");
        Assert.Contains("-- Cascade warning.", script, StringComparison.Ordinal);
        Assert.EndsWith(expectedStatement, script.Trim(), StringComparison.Ordinal);
    }

    [Fact]
    public void DLG007_D39_RefreshSecurablesDropsPendingRevokeWhenGrantIsAlreadyGone()
    {
        var server = new LoginSecurable(LoginSecurableKind.Server, "srv01");
        var model = new LoginModel();
        model.LoadExisting(SqlLogin());
        model.LoadSecurables([new(server, [new("VIEW ANY DATABASE", "sa", LoginPermissionState.Grant)])]);

        var edit = Assert.Single(model.SecurablePermissions);
        model.SetSecurablePermission(edit, LoginPermissionState.None);

        model.RefreshSecurables([new(server, [new("VIEW ANY DATABASE", null, LoginPermissionState.None)])]);

        var refreshed = Assert.Single(model.SecurablePermissions);
        Assert.Null(refreshed.Original.Grantor);
        Assert.Equal(LoginPermissionState.None, refreshed.Original.State);
        Assert.Equal(LoginPermissionState.None, refreshed.State);
        Assert.False(model.HasChanges);
        Assert.Empty(model.BuildStatements());

        model.SetSecurablePermission(refreshed, LoginPermissionState.Grant);
        Assert.Equal(["GRANT VIEW ANY DATABASE TO [appuser];"], model.BuildStatements());
    }

    [Fact]
    public void DLG007_D39_StatusRoundTripToDenyRestoresAllGrantorDenials()
    {
        var server = new LoginSecurable(LoginSecurableKind.Server, "srv01");
        var model = new LoginModel();
        model.LoadExisting(SqlLogin() with { IsConnectDenied = true });
        model.LoadSecurables(
        [
            new(server,
            [
                new("CONNECT SQL", "grantor_a", LoginPermissionState.Deny),
                new("CONNECT SQL", "grantor_b", LoginPermissionState.Deny)
            ])
        ]);

        model.IsConnectDenied = false;
        Assert.Equal(
        [
            "GRANT CONNECT SQL TO [appuser] AS [grantor_a];",
            "REVOKE CONNECT SQL FROM [appuser] AS [grantor_b];"
        ], model.BuildStatements());

        model.IsConnectDenied = true;
        Assert.True(model.IsConnectDenied);
        Assert.All(model.SecurablePermissions, permission => Assert.Equal(LoginPermissionState.Deny, permission.State));
        Assert.False(model.HasChanges);
        Assert.Empty(model.BuildStatements());
        Assert.Equal(string.Empty, model.BuildScript());
    }

    [Fact]
    public void DLG007_D39_RefreshSecurablesReconcilesPendingDenyFromBlankRowWithRefreshedGrantOption()
    {
        var server = new LoginSecurable(LoginSecurableKind.Server, "srv01");
        var model = new LoginModel();
        model.LoadExisting(SqlLogin());
        model.LoadSecurables([new(server, [new("VIEW ANY DATABASE")])]);

        var edit = Assert.Single(model.SecurablePermissions);
        model.SetSecurablePermission(edit, LoginPermissionState.Deny);
        Assert.False(edit.RequiresCascade);

        model.RefreshSecurables([new(server, [new("VIEW ANY DATABASE", "sa", LoginPermissionState.GrantWithOption)])]);

        var reconciled = Assert.Single(model.SecurablePermissions);
        Assert.Empty(model.SecurableConflicts);
        Assert.Equal("sa", reconciled.Original.Grantor);
        Assert.Equal(LoginPermissionState.GrantWithOption, reconciled.Original.State);
        Assert.Equal(LoginPermissionState.Deny, reconciled.State);
        Assert.True(reconciled.RequiresCascade);
        Assert.Equal(["DENY VIEW ANY DATABASE TO [appuser] CASCADE AS [sa];"], model.BuildStatements());
        var script = model.BuildScript(cascadeWarning: "Cascade warning.");
        Assert.Contains("-- Cascade warning.", script, StringComparison.Ordinal);
        Assert.EndsWith("DENY VIEW ANY DATABASE TO [appuser] CASCADE AS [sa];", script.Trim(), StringComparison.Ordinal);
    }

    [Fact]
    public void DLG007_D39_RefreshSecurablesSurfacesConflictWhenPendingDenyGainsMultipleGrantors()
    {
        var server = new LoginSecurable(LoginSecurableKind.Server, "srv01");
        var model = new LoginModel();
        model.LoadExisting(SqlLogin());
        model.LoadSecurables([new(server, [new("VIEW ANY DATABASE")])]);

        var edit = Assert.Single(model.SecurablePermissions);
        model.SetSecurablePermission(edit, LoginPermissionState.Deny);

        model.RefreshSecurables(
        [
            new(server,
            [
                new("VIEW ANY DATABASE", "grantor_a", LoginPermissionState.GrantWithOption),
                new("VIEW ANY DATABASE", "grantor_b", LoginPermissionState.Grant)
            ])
        ]);

        Assert.Equal(2, model.SecurablePermissions.Count);
        Assert.Empty(model.BuildStatements());
        Assert.True(model.HasChanges);
        var conflict = Assert.Single(model.SecurableConflicts);
        Assert.Equal(new LoginSecurableConflict(server, "VIEW ANY DATABASE", LoginPermissionState.Deny), conflict);

        var grantorA = Assert.Single(model.SecurablePermissions, row => row.Original.Grantor == "grantor_a");
        model.SetSecurablePermission(grantorA, LoginPermissionState.Deny);
        Assert.Empty(model.SecurableConflicts);
        Assert.True(grantorA.RequiresCascade);
        Assert.Equal(["DENY VIEW ANY DATABASE TO [appuser] CASCADE AS [grantor_a];"], model.BuildStatements());
    }

    [Fact]
    public void DLG007_D39_RefreshSecurablesSurfacesConflictWhenSelectedGrantorDisappearsAndAnotherHasGrantOption()
    {
        var server = new LoginSecurable(LoginSecurableKind.Server, "srv01");
        var model = new LoginModel();
        model.LoadExisting(SqlLogin());
        model.LoadSecurables(
        [
            new(server,
            [
                new("VIEW ANY DATABASE", "grantor_a", LoginPermissionState.Grant),
                new("VIEW ANY DATABASE", "grantor_b", LoginPermissionState.GrantWithOption)
            ])
        ]);

        var grantorA = Assert.Single(model.SecurablePermissions, row => row.Original.Grantor == "grantor_a");
        model.SetSecurablePermission(grantorA, LoginPermissionState.Deny);

        model.RefreshSecurables(
        [
            new(server, [new("VIEW ANY DATABASE", "grantor_b", LoginPermissionState.GrantWithOption)])
        ]);

        var remaining = Assert.Single(model.SecurablePermissions);
        Assert.Equal("grantor_b", remaining.Original.Grantor);
        Assert.Equal(LoginPermissionState.GrantWithOption, remaining.State);
        Assert.False(remaining.HasChanged);
        Assert.False(remaining.RequiresCascade);
        Assert.True(model.HasChanges);
        Assert.Empty(model.BuildStatements());
        Assert.Equal(string.Empty, model.BuildScript());
        var conflict = Assert.Single(model.SecurableConflicts);
        Assert.Equal(new LoginSecurableConflict(server, "VIEW ANY DATABASE", LoginPermissionState.Deny), conflict);
    }

    [Fact]
    public void DLG007_D39_RefreshSecurablesDoesNotReassignPendingGrantToOtherGrantorsDenial()
    {
        var server = new LoginSecurable(LoginSecurableKind.Server, "srv01");
        var model = new LoginModel();
        model.LoadExisting(SqlLogin());
        model.LoadSecurables([new(server, [new("VIEW ANY DATABASE")])]);

        var edit = Assert.Single(model.SecurablePermissions);
        model.SetSecurablePermission(edit, LoginPermissionState.Grant);
        Assert.Equal(["GRANT VIEW ANY DATABASE TO [appuser];"], model.BuildStatements());
        Assert.Equal("GRANT VIEW ANY DATABASE TO [appuser];", model.BuildScript().Trim());

        model.RefreshSecurables([new(server, [new("VIEW ANY DATABASE", "other_grantor", LoginPermissionState.Deny)])]);

        var refreshed = Assert.Single(model.SecurablePermissions);
        Assert.Equal("other_grantor", refreshed.Original.Grantor);
        Assert.Equal(LoginPermissionState.Deny, refreshed.Original.State);
        Assert.Equal(LoginPermissionState.Deny, refreshed.State);
        Assert.False(refreshed.HasChanged);
        Assert.True(model.HasChanges);
        Assert.Empty(model.BuildStatements());
        Assert.Equal(string.Empty, model.BuildScript());
        var conflict = Assert.Single(model.SecurableConflicts);
        Assert.Equal(new LoginSecurableConflict(server, "VIEW ANY DATABASE", LoginPermissionState.Grant), conflict);

        model.SetSecurablePermission(refreshed, LoginPermissionState.Grant);
        Assert.Empty(model.SecurableConflicts);
        Assert.Equal(["GRANT VIEW ANY DATABASE TO [appuser] AS [other_grantor];"], model.BuildStatements());
    }

    [Fact]
    public void DLG007_D39_SecurableTargetIdentityGuardsBothOkAndScriptAndRejectsReplacementOnRefresh()
    {
        var originalTarget = new LoginSecurable(LoginSecurableKind.Login, "target_login", "01020304");
        var replacementTarget = new LoginSecurable(LoginSecurableKind.Login, "target_login", "05060708");
        var model = new LoginModel();
        model.LoadExisting(SqlLogin() with { Sid = new byte[] { 0x0A, 0x0B } });
        model.LoadSecurables([new(originalTarget, [new("IMPERSONATE")])]);

        var edit = Assert.Single(model.SecurablePermissions);
        model.SetSecurablePermission(edit, LoginPermissionState.Grant);

        var statement = Assert.Single(model.BuildStatements());
        var script = model.BuildScript();
        foreach (var sql in new[] { statement, script })
        {
            Assert.Contains("WHERE name = N'appuser' AND sid = 0x0A0B", sql, StringComparison.Ordinal);
            Assert.Contains("WHERE name = N'target_login' AND type IN ('S','U','G','E','X','C','K') AND sid = 0x01020304", sql, StringComparison.Ordinal);
            Assert.Contains("GRANT IMPERSONATE ON LOGIN::[target_login] TO [appuser];", sql, StringComparison.Ordinal);
        }

        // Refreshing with a replacement login of the same name and a new SID must not rebase the edit.
        model.RefreshSecurables([new(replacementTarget, [new("IMPERSONATE")])]);

        var refreshedStatement = Assert.Single(model.BuildStatements());
        Assert.Contains("sid = 0x01020304", refreshedStatement, StringComparison.Ordinal);
        Assert.DoesNotContain("sid = 0x05060708", refreshedStatement, StringComparison.Ordinal);
    }

    [Fact]
    public void DLG007_D39_SecurableTargetIdentityGuardsNonLoginSecurables()
    {
        var role = new LoginSecurable(LoginSecurableKind.ServerRole, "reporting", "0xAABB");
        var endpoint = new LoginSecurable(LoginSecurableKind.Endpoint, "TSQL Default TCP", "4");
        var groupId = Guid.Parse("11111111-2222-3333-4444-555555555555");
        var group = new LoginSecurable(LoginSecurableKind.AvailabilityGroup, "ag_primary", groupId.ToString("D"));
        var model = new LoginModel();
        model.LoadExisting(SqlLogin());
        model.LoadSecurables(
        [
            new(role, [new("VIEW DEFINITION")]),
            new(endpoint, [new("CONNECT")]),
            new(group, [new("VIEW DEFINITION")])
        ]);

        foreach (var edit in model.SecurablePermissions)
            model.SetSecurablePermission(edit, LoginPermissionState.Grant);

        var statements = model.BuildStatements();
        Assert.Equal(3, statements.Count);
        Assert.Contains("WHERE name = N'reporting' AND type = 'R' AND sid = 0xAABB", statements[0], StringComparison.Ordinal);
        Assert.Contains("WHERE name = N'TSQL Default TCP' AND endpoint_id = 4", statements[1], StringComparison.Ordinal);
        Assert.Contains($"WHERE name = N'ag_primary' AND group_id = '{groupId:D}'", statements[2], StringComparison.Ordinal);
    }

    private sealed class RetrySession(string failingSql = "ALTER ROLE") : ILoginSession
    {
        private bool _fail = true;
        public List<string> Applied { get; } = [];

        public Task<IReadOnlyList<LoginSecurablePermissions>> LoadSecurablesAsync(string? loginName, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<LoginSecurablePermissions>>([]);

        public Task<IReadOnlyList<string>> LoadEffectivePermissionsAsync(string loginName, LoginSecurable securable, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<string>>([]);

        public Task<LoginDialogCatalog> LoadCatalogAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<LoginDatabaseMetadata> LoadDatabaseMetadataAsync(string database, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<LoginSnapshot?> LoadLoginAsync(string loginName, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task ApplyAsync(IReadOnlyList<string> statements, CancellationToken cancellationToken = default)
        {
            var statement = Assert.Single(statements);
            if (_fail && statement.Contains(failingSql, StringComparison.Ordinal))
            {
                _fail = false;
                throw new InvalidOperationException("Role change failed.");
            }
            Applied.Add(statement);
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
