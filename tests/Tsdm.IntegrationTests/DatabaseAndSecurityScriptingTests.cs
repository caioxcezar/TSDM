using System.Text;
using Microsoft.Data.SqlClient;
using Microsoft.SqlServer.Management.Common;
using Microsoft.SqlServer.Management.Smo;
using Tsdm.Core;
using Tsdm.Data;
using Tsdm.Scripting;
using Xunit;

namespace Tsdm.IntegrationTests;

/// <summary>O-31: Verify SMO scripts and catalog equivalence for databases, logins, server roles,
/// database users, database roles and schemas (OE-006 §5, §9).</summary>
[Collection(nameof(SmoScriptingCollection))]
public class DatabaseAndSecurityScriptingTests
{
    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task O31_DatabaseCreateDropAndDropAndCreateReplay(int port)
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var cancellation = TestContext.Current.CancellationToken;
        var profile = CreateProfile(port);
        await using var sql = await SqlConnections.OpenAsync(profile, password!, cancellation);

        string dbName = $"TsdmO31Db_{Guid.NewGuid():N}";
        bool created = false;
        try
        {
            await ExecuteAsync(sql, $"CREATE DATABASE [{dbName}]", cancellation);
            created = true;
            await ExecuteAsync(sql, $"ALTER DATABASE [{dbName}] SET RECOVERY SIMPLE WITH NO_WAIT", cancellation);
            await ExecuteAsync(sql, $"ALTER DATABASE [{dbName}] SET ALLOW_SNAPSHOT_ISOLATION ON", cancellation);
            SqlPools.ClearBeforeRollbackImmediate();
            await ExecuteAsync(sql, $"ALTER DATABASE [{dbName}] SET READ_COMMITTED_SNAPSHOT ON WITH ROLLBACK IMMEDIATE", cancellation);
            await ExecuteAsync(sql, $"ALTER DATABASE [{dbName}] SET PAGE_VERIFY CHECKSUM WITH NO_WAIT", cancellation);

            // Add a user table to verify OE-006 §9: database script contains only database + options, not its objects.
            sql.ChangeDatabase(dbName);
            await ExecuteAsync(sql, "CREATE TABLE dbo.ShouldNotAppearInDbScript (Id int NOT NULL)", cancellation);
            sql.ChangeDatabase("master");

            string expectedMetadata = await SnapshotQueryAsync(sql, DatabaseMetadataQuery, dbName, cancellation);
            string expectedFiles = await SnapshotQueryAsync(sql, DatabaseFilesQuery, dbName, cancellation);

            string createScript;
            string createWithoutUse;
            string dropScript;
            string guardedDropScript;
            string dropAndCreateScript;

            await using (var scriptingConnection = CreateScriptingConnection(profile, "master", password!))
            {
                var server = new Server(new ServerConnection(scriptingConnection));
                createScript = SmoScripter.ScriptDatabase(server, dbName, ScriptingSettings.Default, SmoDdlAction.Create);
                createWithoutUse = SmoScripter.ScriptDatabase(
                    server,
                    dbName,
                    ScriptingSettings.Default with { ScriptUseDatabase = false },
                    SmoDdlAction.Create);
                dropScript = SmoScripter.ScriptDatabase(server, dbName, ScriptingSettings.Default, SmoDdlAction.Drop);
                guardedDropScript = SmoScripter.ScriptDatabase(
                    server,
                    dbName,
                    ScriptingSettings.Default with { CheckObjectExistence = true },
                    SmoDdlAction.Drop);
                dropAndCreateScript = SmoScripter.ScriptDatabase(server, dbName, ScriptingSettings.Default, SmoDdlAction.DropAndCreate);
            }

            // OE-006 §9: USE [master], CREATE DATABASE with PRIMARY/LOG ON, ALTER DATABASE SET options, no child objects.
            Assert.StartsWith("USE [master]\nGO\n", createScript, StringComparison.Ordinal);
            Assert.DoesNotContain("USE [master]", createWithoutUse, StringComparison.OrdinalIgnoreCase);
            Assert.Contains($"CREATE DATABASE [{dbName}]", createScript, StringComparison.Ordinal);
            Assert.Contains("PRIMARY", createScript, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("LOG ON", createScript, StringComparison.OrdinalIgnoreCase);
            Assert.Contains($"ALTER DATABASE [{dbName}] SET RECOVERY SIMPLE", createScript, StringComparison.OrdinalIgnoreCase);
            Assert.Contains($"ALTER DATABASE [{dbName}] SET ALLOW_SNAPSHOT_ISOLATION ON", createScript, StringComparison.OrdinalIgnoreCase);
            Assert.Contains($"ALTER DATABASE [{dbName}] SET READ_COMMITTED_SNAPSHOT ON", createScript, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("ShouldNotAppearInDbScript", createScript, StringComparison.Ordinal);

            // DROP And CREATE has DROP before CREATE and a single USE [master] batch.
            var dcBatches = BatchSplitter.Split(dropAndCreateScript);
            Assert.Single(dcBatches, b => b.Text.TrimStart().StartsWith("USE ", StringComparison.OrdinalIgnoreCase));
            int dropIdx = dropAndCreateScript.IndexOf("DROP DATABASE", StringComparison.OrdinalIgnoreCase);
            int createIdx = dropAndCreateScript.IndexOf("CREATE DATABASE", StringComparison.OrdinalIgnoreCase);
            Assert.True(dropIdx >= 0 && createIdx > dropIdx, "Expected DROP DATABASE before CREATE DATABASE.");

            // Drop the source database using the scripted DROP, then replay CREATE and verify catalog equivalence.
            SqlPools.ClearBeforeRollbackImmediate();
            await ExecuteAsync(sql, $"ALTER DATABASE [{dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE", cancellation);
            await ExecuteScriptAsync(sql, dropScript, cancellation);
            Assert.Equal(DBNull.Value, await ScalarAsync(sql, $"SELECT DB_ID(N'{dbName}')", cancellation));

            await ExecuteScriptAsync(sql, createScript, cancellation);
            Assert.Equal(expectedMetadata, await SnapshotQueryAsync(sql, DatabaseMetadataQuery, dbName, cancellation));
            Assert.Equal(expectedFiles, await SnapshotQueryAsync(sql, DatabaseFilesQuery, dbName, cancellation));

            // Child table was not part of the database-only script.
            Assert.Equal(DBNull.Value, await ScalarAsync(sql, $"SELECT OBJECT_ID(N'[{dbName}].dbo.ShouldNotAppearInDbScript')", cancellation));

            // Drop via scripted DROP and verify guarded DROP is idempotent.
            SqlPools.ClearBeforeRollbackImmediate();
            await ExecuteAsync(sql, $"ALTER DATABASE [{dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE", cancellation);
            await ExecuteScriptAsync(sql, dropScript, cancellation);
            created = false;
            await ExecuteScriptAsync(sql, guardedDropScript, cancellation);
            Assert.Equal(DBNull.Value, await ScalarAsync(sql, $"SELECT DB_ID(N'{dbName}')", cancellation));
        }
        finally
        {
            if (created)
                await DropDatabasesAsync(sql, [dbName]);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task O31_LoginAndServerRoleCreateDropAndReplay(int port)
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var cancellation = TestContext.Current.CancellationToken;
        var profile = CreateProfile(port);
        await using var sql = await SqlConnections.OpenAsync(profile, password!, cancellation);

        string suffix = Guid.NewGuid().ToString("N")[..12];
        string dbName = $"TsdmO31LoginDb_{suffix}";
        string loginName = $"TsdmO31Login_{suffix}";
        string bracketLoginName = $"TsdmO31]Login_{suffix}";
        string serverRoleName = $"TsdmO31SrvRole_{suffix}";
        const string originalPassword = "Tsdm!OriginalPass99";

        var createdDatabases = new List<string>();
        var createdLogins = new List<string>();
        var createdServerRoles = new List<string>();
        try
        {
            await CreateDatabasesAsync(sql, [dbName], createdDatabases, cancellation);

            await ExecuteAsync(sql, $"""
                CREATE LOGIN [{loginName}]
                WITH PASSWORD = N'{originalPassword}',
                     DEFAULT_DATABASE = [{dbName}],
                     DEFAULT_LANGUAGE = [us_english],
                     CHECK_EXPIRATION = OFF,
                     CHECK_POLICY = OFF
                """, cancellation);
            createdLogins.Add(loginName);

            string escapedBracketLogin = bracketLoginName.Replace("]", "]]", StringComparison.Ordinal);
            await ExecuteAsync(sql, $"""
                CREATE LOGIN [{escapedBracketLogin}]
                WITH PASSWORD = N'{originalPassword}',
                     DEFAULT_DATABASE = [master],
                     CHECK_EXPIRATION = OFF,
                     CHECK_POLICY = OFF
                """, cancellation);
            createdLogins.Add(bracketLoginName);

            await ExecuteAsync(sql, $"CREATE SERVER ROLE [{serverRoleName}]", cancellation);
            createdServerRoles.Add(serverRoleName);
            await ExecuteAsync(sql, $"ALTER SERVER ROLE [{serverRoleName}] ADD MEMBER [{loginName}]", cancellation);

            string expectedLogin = await SnapshotQueryAsync(sql, LoginMetadataQuery, loginName, cancellation);
            string expectedBracketLogin = await SnapshotQueryAsync(sql, LoginMetadataQuery, bracketLoginName, cancellation);
            string expectedServerRole = await SnapshotQueryAsync(sql, ServerRoleMetadataQuery, serverRoleName, cancellation);
            string expectedServerRoleMembers = await SnapshotQueryAsync(sql, ServerRoleMembersQuery, serverRoleName, cancellation);

            string loginCreate;
            string loginDrop;
            string loginGuardedDrop;
            string loginDropAndCreate;
            string bracketLoginCreate;
            string bracketLoginDrop;
            string roleCreate;
            string roleDrop;
            string roleGuardedDrop;
            string roleDropAndCreate;

            await using (var scriptingConnection = CreateScriptingConnection(profile, "master", password!))
            {
                var server = new Server(new ServerConnection(scriptingConnection));
                loginCreate = SmoScripter.ScriptLogin(server, loginName, ScriptingSettings.Default, SmoDdlAction.Create);
                loginDrop = SmoScripter.ScriptLogin(server, loginName, ScriptingSettings.Default, SmoDdlAction.Drop);
                loginGuardedDrop = SmoScripter.ScriptLogin(
                    server,
                    loginName,
                    ScriptingSettings.Default with { CheckObjectExistence = true },
                    SmoDdlAction.Drop);
                loginDropAndCreate = SmoScripter.ScriptLogin(server, loginName, ScriptingSettings.Default, SmoDdlAction.DropAndCreate);

                bracketLoginCreate = SmoScripter.ScriptLogin(server, bracketLoginName, ScriptingSettings.Default, SmoDdlAction.Create);
                bracketLoginDrop = SmoScripter.ScriptLogin(server, bracketLoginName, ScriptingSettings.Default, SmoDdlAction.Drop);

                roleCreate = SmoScripter.ScriptServerRole(server, serverRoleName, ScriptingSettings.Default, SmoDdlAction.Create);
                roleDrop = SmoScripter.ScriptServerRole(server, serverRoleName, ScriptingSettings.Default, SmoDdlAction.Drop);
                roleGuardedDrop = SmoScripter.ScriptServerRole(
                    server,
                    serverRoleName,
                    ScriptingSettings.Default with { CheckObjectExistence = true },
                    SmoDdlAction.Drop);
                roleDropAndCreate = SmoScripter.ScriptServerRole(server, serverRoleName, ScriptingSettings.Default, SmoDdlAction.DropAndCreate);
            }

            // OE-006 §9: Login script uses a random placeholder password, warns in a comment, and scripts ALTER LOGIN DISABLE.
            Assert.Contains($"CREATE LOGIN [{loginName}] WITH PASSWORD=N'", loginCreate, StringComparison.Ordinal);
            Assert.DoesNotContain(originalPassword, loginCreate, StringComparison.Ordinal);
            Assert.Contains($"DEFAULT_DATABASE=[{dbName}]", loginCreate, StringComparison.Ordinal);
            Assert.Contains("CHECK_EXPIRATION=OFF", loginCreate, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("CHECK_POLICY=OFF", loginCreate, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("random password", loginCreate, StringComparison.OrdinalIgnoreCase);
            Assert.Contains($"ALTER LOGIN [{loginName}] DISABLE", loginCreate, StringComparison.OrdinalIgnoreCase);

            // Bracket-doubling in login name (OE-006 §11 #14).
            Assert.Contains($"CREATE LOGIN [{escapedBracketLogin}]", bracketLoginCreate, StringComparison.Ordinal);
            Assert.Contains($"ALTER LOGIN [{escapedBracketLogin}] DISABLE", bracketLoginCreate, StringComparison.OrdinalIgnoreCase);

            // DROP And CREATE ordering for Login and Server Role.
            int loginDropIdx = loginDropAndCreate.IndexOf("DROP LOGIN", StringComparison.OrdinalIgnoreCase);
            int loginCreateIdx = loginDropAndCreate.IndexOf("CREATE LOGIN", StringComparison.OrdinalIgnoreCase);
            Assert.True(loginDropIdx >= 0 && loginCreateIdx > loginDropIdx, "Expected DROP LOGIN before CREATE LOGIN.");

            int roleDropIdx = roleDropAndCreate.IndexOf("DROP SERVER ROLE", StringComparison.OrdinalIgnoreCase);
            int roleCreateIdx = roleDropAndCreate.IndexOf("CREATE SERVER ROLE", StringComparison.OrdinalIgnoreCase);
            Assert.True(roleDropIdx >= 0 && roleCreateIdx > roleDropIdx, "Expected DROP SERVER ROLE before CREATE SERVER ROLE.");

            // Drop server role & logins using scripted DROPs, then replay CREATEs and verify metadata.
            await ExecuteScriptAsync(sql, roleDrop, cancellation);
            await ExecuteScriptAsync(sql, roleGuardedDrop, cancellation); // idempotent
            await ExecuteScriptAsync(sql, loginDrop, cancellation);
            await ExecuteScriptAsync(sql, loginGuardedDrop, cancellation); // idempotent
            await ExecuteScriptAsync(sql, bracketLoginDrop, cancellation);

            Assert.Equal(DBNull.Value, await ScalarAsync(sql, $"SELECT SUSER_ID(N'{loginName}')", cancellation));
            Assert.Equal(DBNull.Value, await ScalarAsync(sql, $"SELECT SUSER_ID(N'{serverRoleName}')", cancellation));

            // Replay server role before login because SMO scripts server-role membership on the login.
            await ExecuteScriptAsync(sql, roleCreate, cancellation);
            await ExecuteScriptAsync(sql, loginCreate, cancellation);
            await ExecuteScriptAsync(sql, bracketLoginCreate, cancellation);

            // Verify catalog metadata and server-role membership match, and replayed SQL logins are disabled per OE-006 §9.
            Assert.Equal(expectedLogin, await SnapshotQueryAsync(sql, LoginMetadataQuery, loginName, cancellation));
            Assert.Equal(expectedBracketLogin, await SnapshotQueryAsync(sql, LoginMetadataQuery, bracketLoginName, cancellation));
            Assert.Equal(expectedServerRole, await SnapshotQueryAsync(sql, ServerRoleMetadataQuery, serverRoleName, cancellation));
            Assert.Equal(expectedServerRoleMembers, await SnapshotQueryAsync(sql, ServerRoleMembersQuery, serverRoleName, cancellation));
            Assert.Equal(true, await ScalarAsync(sql, $"SELECT is_disabled FROM sys.server_principals WHERE name = N'{loginName}'", cancellation));
            Assert.Equal(true, await ScalarAsync(sql, $"SELECT is_disabled FROM sys.server_principals WHERE name = N'{bracketLoginName}'", cancellation));
        }
        finally
        {
            await DropLoginsAsync(sql, createdLogins);
            await DropServerRolesAsync(sql, createdServerRoles);
            await DropDatabasesAsync(sql, createdDatabases);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task O31_DatabaseUsersRolesAndSchemasReplay(int port)
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var cancellation = TestContext.Current.CancellationToken;
        var profile = CreateProfile(port);
        await using var sql = await SqlConnections.OpenAsync(profile, password!, cancellation);

        string suffix = Guid.NewGuid().ToString("N")[..12];
        string source = $"TsdmO31Src_{suffix}";
        string target = $"TsdmO31Tgt_{suffix}";
        string loginName = $"TsdmO31Mapped_{suffix}";
        var createdDatabases = new List<string>();
        var createdLogins = new List<string>();
        try
        {
            await CreateDatabasesAsync(sql, [source, target], createdDatabases, cancellation);
            await ExecuteAsync(sql, $"""
                CREATE LOGIN [{loginName}]
                WITH PASSWORD = N'Tsdm!MappedPass99',
                     CHECK_EXPIRATION = OFF,
                     CHECK_POLICY = OFF
                """, cancellation);
            createdLogins.Add(loginName);

            sql.ChangeDatabase(source);
            await ExecuteAsync(sql, "CREATE SCHEMA [o31_app]", cancellation);
            await ExecuteAsync(sql, "CREATE SCHEMA [o31]]bracket]", cancellation);
            await ExecuteAsync(sql, $"CREATE USER [o31_login_user] FOR LOGIN [{loginName}] WITH DEFAULT_SCHEMA = [o31_app]", cancellation);
            await ExecuteAsync(sql, "CREATE USER [o31_nologin_user] WITHOUT LOGIN WITH DEFAULT_SCHEMA = [o31_app]", cancellation);
            await ExecuteAsync(sql, "CREATE ROLE [o31_reader] AUTHORIZATION [dbo]", cancellation);
            await ExecuteAsync(sql, "CREATE ROLE [o31_writer] AUTHORIZATION [o31_login_user]", cancellation);
            await ExecuteAsync(sql, "ALTER ROLE [o31_reader] ADD MEMBER [o31_login_user]", cancellation);
            await ExecuteAsync(sql, "ALTER ROLE [o31_reader] ADD MEMBER [o31_nologin_user]", cancellation);
            await ExecuteAsync(sql, "CREATE SCHEMA [o31_owned] AUTHORIZATION [o31_nologin_user]", cancellation);
            await ExecuteAsync(sql, "GRANT SELECT ON SCHEMA::[o31_app] TO [o31_reader]", cancellation);

            string[] expected = await SnapshotDatabaseSecurityAsync(sql, cancellation);

            await using var scriptingConnection = CreateScriptingConnection(profile, source, password!);
            var server = new Server(new ServerConnection(scriptingConnection));
            var replaySettings = ScriptingSettings.Default with { ScriptUseDatabase = false, ScriptOwner = true };

            // Verify USE [<source>] is emitted by default and omitted when ScriptUseDatabase is false.
            string schemaDefault = SmoScripter.ScriptSchema(server, source, "o31_app", ScriptingSettings.Default);
            Assert.StartsWith($"USE [{source}]\nGO\n", schemaDefault, StringComparison.Ordinal);

            string userDefault = SmoScripter.ScriptUser(server, source, "o31_login_user", ScriptingSettings.Default);
            Assert.StartsWith($"USE [{source}]\nGO\n", userDefault, StringComparison.Ordinal);

            string roleDefault = SmoScripter.ScriptDatabaseRole(server, source, "o31_reader", ScriptingSettings.Default);
            Assert.StartsWith($"USE [{source}]\nGO\n", roleDefault, StringComparison.Ordinal);

            // Verify ScriptOwner toggles AUTHORIZATION on schemas and roles (DLG-010 default is false).
            string ownedSchemaNoOwner = SmoScripter.ScriptSchema(server, source, "o31_owned", ScriptingSettings.Default with { ScriptUseDatabase = false, ScriptOwner = false });
            string ownedSchemaWithOwner = SmoScripter.ScriptSchema(server, source, "o31_owned", replaySettings);
            Assert.DoesNotContain("AUTHORIZATION [o31_nologin_user]", ownedSchemaNoOwner, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("AUTHORIZATION [o31_nologin_user]", ownedSchemaWithOwner, StringComparison.OrdinalIgnoreCase);

            // Verify bracket-doubling on schema name containing ']'.
            string bracketSchemaScript = SmoScripter.ScriptSchema(server, source, "o31]bracket", replaySettings);
            Assert.Contains("CREATE SCHEMA [o31]]bracket]", bracketSchemaScript, StringComparison.Ordinal);

            // Verify ScriptPermissions toggles schema permission output.
            string schemaNoPerms = SmoScripter.ScriptSchema(server, source, "o31_app", replaySettings with { ScriptPermissions = false });
            string schemaWithPerms = SmoScripter.ScriptSchema(server, source, "o31_app", replaySettings with { ScriptPermissions = true });
            Assert.DoesNotContain("GRANT SELECT ON SCHEMA::[o31_app]", schemaNoPerms, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("GRANT SELECT ON SCHEMA::[o31_app]", schemaWithPerms, StringComparison.OrdinalIgnoreCase);

            // Verify SMO scripts database role memberships on User scripts (OE-006 §9 sys.database_role_members).
            string loginUserScript = SmoScripter.ScriptUser(server, source, "o31_login_user", replaySettings);
            string noLoginUserScript = SmoScripter.ScriptUser(server, source, "o31_nologin_user", replaySettings);
            Assert.Contains("ALTER ROLE [o31_reader] ADD MEMBER [o31_login_user]", loginUserScript, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("ALTER ROLE [o31_reader] ADD MEMBER [o31_nologin_user]", noLoginUserScript, StringComparison.OrdinalIgnoreCase);

            // Replay in dependency order onto empty target database:
            // schemas and dbo-owned roles first, then users (which add their memberships to o31_reader),
            // then user-owned roles and schemas.
            string[] createScripts =
            [
                SmoScripter.ScriptSchema(server, source, "o31_app", replaySettings),
                bracketSchemaScript,
                SmoScripter.ScriptDatabaseRole(server, source, "o31_reader", replaySettings),
                loginUserScript,
                noLoginUserScript,
                SmoScripter.ScriptDatabaseRole(server, source, "o31_writer", replaySettings),
                ownedSchemaWithOwner
            ];

            sql.ChangeDatabase(target);
            foreach (string script in createScripts)
                await ExecuteScriptAsync(sql, script, cancellation);

            Assert.Equal(expected, await SnapshotDatabaseSecurityAsync(sql, cancellation));

            // Verify DROP And CREATE ordering and single USE batch for user, database role, and schema.
            (string Script, string DropKeyword, string CreateKeyword)[] dropAndCreates =
            [
                (SmoScripter.ScriptSchema(server, source, "o31_owned", ScriptingSettings.Default, SmoDdlAction.DropAndCreate), "DROP SCHEMA", "CREATE SCHEMA"),
                (SmoScripter.ScriptDatabaseRole(server, source, "o31_writer", ScriptingSettings.Default, SmoDdlAction.DropAndCreate), "DROP ROLE", "CREATE ROLE"),
                (SmoScripter.ScriptUser(server, source, "o31_nologin_user", ScriptingSettings.Default, SmoDdlAction.DropAndCreate), "DROP USER", "CREATE USER")
            ];
            foreach (var item in dropAndCreates)
            {
                var batches = BatchSplitter.Split(item.Script);
                Assert.Single(batches, b => b.Text.TrimStart().StartsWith("USE ", StringComparison.OrdinalIgnoreCase));
                int dropIdx = item.Script.IndexOf(item.DropKeyword, StringComparison.OrdinalIgnoreCase);
                int createIdx = item.Script.IndexOf(item.CreateKeyword, StringComparison.OrdinalIgnoreCase);
                Assert.True(dropIdx >= 0 && createIdx > dropIdx, $"Expected {item.DropKeyword} before {item.CreateKeyword}.");
            }

            // Replay DROP and guarded DROP in reverse dependency order on target.
            var guardedDrop = replaySettings with { CheckObjectExistence = true };
            (SmoObjectFamily Family, string Name)[] dropOrder =
            [
                (SmoObjectFamily.Schema, "o31_owned"),
                (SmoObjectFamily.DatabaseRole, "o31_writer"),
                (SmoObjectFamily.User, "o31_nologin_user"),
                (SmoObjectFamily.User, "o31_login_user"),
                (SmoObjectFamily.DatabaseRole, "o31_reader"),
                (SmoObjectFamily.Schema, "o31]bracket"),
                (SmoObjectFamily.Schema, "o31_app")
            ];
            foreach (var (family, name) in dropOrder)
            {
                var objTarget = new SmoObjectTarget(family, source, name);
                string drop = SmoScripter.ScriptObject(server, objTarget, replaySettings, SmoDdlAction.Drop);
                await ExecuteScriptAsync(sql, drop, cancellation);

                // Guarded DROP succeeds idempotently when already dropped.
                string idempotentDrop = SmoScripter.ScriptObject(server, objTarget, guardedDrop, SmoDdlAction.Drop);
                await ExecuteScriptAsync(sql, idempotentDrop, cancellation);
            }

            Assert.Equal(0, await ScalarAsync(sql, "SELECT COUNT(*) FROM sys.schemas WHERE name LIKE N'o31%'", cancellation));
            Assert.Equal(0, await ScalarAsync(sql, "SELECT COUNT(*) FROM sys.database_principals WHERE name LIKE N'o31%'", cancellation));
        }
        finally
        {
            await DropDatabasesAsync(sql, createdDatabases);
            await DropLoginsAsync(sql, createdLogins);
        }
    }

    private static ConnectionProfile CreateProfile(int port) =>
        new(FormattableString.Invariant($"127.0.0.1,{port}"), "sa")
        {
            TrustServerCertificate = true
        };

    private static SqlConnection CreateScriptingConnection(ConnectionProfile profile, string database, string password) =>
        new(new SqlConnectionStringBuilder
        {
            DataSource = profile.Server,
            InitialCatalog = database,
            UserID = profile.Login,
            Password = password,
            TrustServerCertificate = true,
            Pooling = false
        }.ConnectionString);

    private static async Task CreateDatabasesAsync(SqlConnection sql, string[] names, List<string> created, CancellationToken cancellation)
    {
        foreach (string name in names)
        {
            await ExecuteAsync(sql, $"CREATE DATABASE [{name}]", cancellation);
            created.Add(name);
        }
    }

    private static async Task DropDatabasesAsync(SqlConnection sql, List<string> created)
    {
        sql.ChangeDatabase("master");
        foreach (string name in created)
        {
            SqlPools.ClearBeforeRollbackImmediate();
            await ExecuteAsync(sql, $"""
                IF DB_ID(N'{name}') IS NOT NULL
                BEGIN
                    ALTER DATABASE [{name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                    DROP DATABASE [{name}];
                END
                """, CancellationToken.None);
        }
    }

    private static async Task DropLoginsAsync(SqlConnection sql, List<string> logins)
    {
        sql.ChangeDatabase("master");
        foreach (string name in logins)
        {
            string escaped = name.Replace("]", "]]", StringComparison.Ordinal);
            string literal = name.Replace("'", "''", StringComparison.Ordinal);
            await ExecuteAsync(sql, $"IF SUSER_ID(N'{literal}') IS NOT NULL DROP LOGIN [{escaped}]", CancellationToken.None);
        }
    }

    private static async Task DropServerRolesAsync(SqlConnection sql, List<string> roles)
    {
        sql.ChangeDatabase("master");
        foreach (string name in roles)
        {
            string escaped = name.Replace("]", "]]", StringComparison.Ordinal);
            string literal = name.Replace("'", "''", StringComparison.Ordinal);
            await ExecuteAsync(sql, $"IF SUSER_ID(N'{literal}') IS NOT NULL DROP SERVER ROLE [{escaped}]", CancellationToken.None);
        }
    }

    private static async Task ExecuteScriptAsync(SqlConnection sql, string script, CancellationToken cancellation)
    {
        foreach (var batch in BatchSplitter.Split(script))
            await ExecuteAsync(sql, batch.Text, cancellation);
    }

    private static async Task ExecuteAsync(SqlConnection sql, string batch, CancellationToken cancellation)
    {
        await using var command = new SqlCommand(batch, sql);
        await command.ExecuteNonQueryAsync(cancellation);
    }

    private static async Task<object?> ScalarAsync(SqlConnection sql, string batch, CancellationToken cancellation)
    {
        await using var command = new SqlCommand(batch, sql);
        return await command.ExecuteScalarAsync(cancellation);
    }

    private static async Task<string> SnapshotQueryAsync(SqlConnection sql, string query, string nameParameter, CancellationToken cancellation)
    {
        await using var command = new SqlCommand(query + " FOR JSON PATH, INCLUDE_NULL_VALUES", sql);
        command.Parameters.AddWithValue("@name", nameParameter);
        await using var reader = await command.ExecuteReaderAsync(cancellation);
        var json = new StringBuilder();
        while (await reader.ReadAsync(cancellation))
            json.Append(reader.GetString(0));
        return json.ToString();
    }

    private static async Task<string[]> SnapshotDatabaseSecurityAsync(SqlConnection sql, CancellationToken cancellation)
    {
        var snapshots = new List<string>();
        foreach (string query in DatabaseSecurityCatalogQueries)
        {
            await using var command = new SqlCommand(query + " FOR JSON PATH, INCLUDE_NULL_VALUES", sql);
            await using var reader = await command.ExecuteReaderAsync(cancellation);
            var json = new StringBuilder();
            while (await reader.ReadAsync(cancellation))
                json.Append(reader.GetString(0));
            snapshots.Add(json.ToString());
        }
        return snapshots.ToArray();
    }

    private const string DatabaseMetadataQuery = """
        SELECT name, compatibility_level, collation_name, recovery_model_desc,
            page_verify_option_desc, snapshot_isolation_state_desc,
            is_read_committed_snapshot_on, is_auto_close_on, is_auto_shrink_on,
            is_auto_create_stats_on, is_auto_update_stats_on
        FROM sys.databases
        WHERE name = @name
        """;

    private const string DatabaseFilesQuery = """
        SELECT f.name, f.type_desc, f.size, f.max_size, f.growth, f.is_percent_growth
        FROM sys.master_files f
        JOIN sys.databases d ON d.database_id = f.database_id
        WHERE d.name = @name
        ORDER BY f.file_id
        """;

    private const string LoginMetadataQuery = """
        SELECT p.name, p.type, p.type_desc, p.default_database_name, p.default_language_name,
            l.is_policy_checked, l.is_expiration_checked
        FROM sys.server_principals p
        JOIN sys.sql_logins l ON l.principal_id = p.principal_id
        WHERE p.name = @name
        """;

    private const string ServerRoleMetadataQuery = """
        SELECT p.name, p.type, p.type_desc, SUSER_SNAME(p.owning_principal_id) AS owner_name
        FROM sys.server_principals p
        WHERE p.name = @name AND p.type = 'R'
        """;

    private const string ServerRoleMembersQuery = """
        SELECT r.name AS role_name, m.name AS member_name
        FROM sys.server_role_members rm
        JOIN sys.server_principals r ON r.principal_id = rm.role_principal_id
        JOIN sys.server_principals m ON m.principal_id = rm.member_principal_id
        WHERE r.name = @name
        ORDER BY m.name
        """;

    private static readonly string[] DatabaseSecurityCatalogQueries =
    [
        // Schemas and their owners
        """
        SELECT s.name, USER_NAME(s.principal_id) AS owner_name
        FROM sys.schemas s
        WHERE s.name LIKE N'o31%'
        ORDER BY s.name
        """,
        // Database users and roles (type, default schema, owner, mapped login name)
        """
        SELECT p.name, p.type, p.type_desc, p.default_schema_name,
            USER_NAME(p.owning_principal_id) AS owner_name,
            SUSER_SNAME(p.sid) AS login_name
        FROM sys.database_principals p
        WHERE p.name LIKE N'o31%'
        ORDER BY p.type, p.name
        """,
        // Database role memberships
        """
        SELECT r.name AS role_name, m.name AS member_name
        FROM sys.database_role_members rm
        JOIN sys.database_principals r ON r.principal_id = rm.role_principal_id
        JOIN sys.database_principals m ON m.principal_id = rm.member_principal_id
        WHERE r.name LIKE N'o31%'
        ORDER BY r.name, m.name
        """
    ];
}
