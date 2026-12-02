using Microsoft.Data.SqlClient;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.IntegrationTests;

/// <summary>Server-side folder enumeration behind the DLG-005 path picker (§7.7).</summary>
public class ServerDirectoryIntegrationTests
{
    private static (ConnectionProfile Profile, string Password) Fixture(int port)
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var profile = new ConnectionProfile(FormattableString.Invariant($"127.0.0.1,{port}"), "sa")
        {
            TrustServerCertificate = true
        };
        return (profile, password!);
    }

    private static async Task<ObjectExplorerSession> OpenExplorer(ConnectionProfile profile, string password) =>
        await ObjectExplorerSession.OpenAsync(
            profile,
            token => SqlConnections.OpenAsync(profile, password, token, pooled: true),
            token => SqlConnections.OpenAsync(profile, password, token, pooled: false),
            TestContext.Current.CancellationToken);

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task DLG005_11_PathBrowseListsServerFoldersAndFilesOneLevelDeep(int port)
    {
        var token = TestContext.Current.CancellationToken;
        var (profile, password) = Fixture(port);
        await using var explorer = await OpenExplorer(profile, password);
        var taskSession = await explorer.OpenNewDatabaseSessionAsync(token);
        await using var session = taskSession.Connection;
        var defaults = await session.LoadDefaultsAsync(token);
        var dataPath = ServerPath.Parse(defaults.DefaultDataPath)!;

        // The parent of the default data folder lists that folder as a directory, and nothing deeper.
        var parent = dataPath.Components.Count > 1
            ? dataPath.Root + string.Join(dataPath.Separator, dataPath.Components.Take(dataPath.Components.Count - 1))
            : dataPath.Root;
        var parentEntries = await session.ListDirectoryAsync(parent, token);
        Assert.NotNull(parentEntries);
        Assert.Contains(parentEntries, e => e.IsDirectory && dataPath.NameComparer.Equals(e.Name, dataPath.Components[^1]));
        Assert.DoesNotContain(parentEntries, e => e.Name.Contains(dataPath.Separator, StringComparison.Ordinal));

        var dataEntries = await session.ListDirectoryAsync(defaults.DefaultDataPath, token);
        Assert.NotNull(dataEntries);
        Assert.Contains(dataEntries, e => !e.IsDirectory && dataPath.NameComparer.Equals(e.Name, "master.mdf"));
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task DLG005_11_DirectoryTreeFallbackMatchesFilesystemListing(int port)
    {
        var token = TestContext.Current.CancellationToken;
        var (profile, password) = Fixture(port);
        await using var connection = await SqlConnections.OpenAsync(profile, password, token, pooled: false);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT CONVERT(nvarchar(512), SERVERPROPERTY('InstanceDefaultDataPath'))";
        var dataPath = SqlNewDatabaseSession.NormalizeDirectory((string)(await command.ExecuteScalarAsync(token))!);

        // Other tests create and drop databases in the data folder concurrently, so compare the
        // stable parent folder in full and only the system database files inside the data folder.
        var parent = dataPath[..dataPath.LastIndexOf('/')];
        var parentFilesystem = await SqlServerDirectory.ListWithFilesystemAsync(connection, parent, token);
        var parentTree = await SqlServerDirectory.ListWithDirectoryTreeAsync(connection, parent, token);
        Assert.NotNull(parentFilesystem);
        Assert.NotNull(parentTree);
        Assert.Contains(new ServerFileSystemEntry(dataPath[(parent.Length + 1)..], true), parentTree);
        Assert.Equal(parentFilesystem.OrderBy(e => e.Name, StringComparer.Ordinal),
            parentTree.OrderBy(e => e.Name, StringComparer.Ordinal));

        string[] systemFiles = ["master.mdf", "mastlog.ldf", "model.mdf", "modellog.ldf", "msdbdata.mdf", "msdblog.ldf"];
        var filesystem = await SqlServerDirectory.ListWithFilesystemAsync(connection, dataPath, token);
        var directoryTree = await SqlServerDirectory.ListWithDirectoryTreeAsync(connection, dataPath, token);
        Assert.NotNull(filesystem);
        Assert.NotNull(directoryTree);
        foreach (var name in systemFiles)
        {
            Assert.Contains(new ServerFileSystemEntry(name, false), filesystem);
            Assert.Contains(new ServerFileSystemEntry(name, false), directoryTree);
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task DLG005_7_LoginWithoutBrowsePermissionGetsNoListing(int port)
    {
        var token = TestContext.Current.CancellationToken;
        var (profile, password) = Fixture(port);
        var login = $"tsdm_browse_{Guid.NewGuid():N}";
        var loginPassword = $"Tsdm#{Guid.NewGuid():N}";
        await using var admin = await SqlConnections.OpenAsync(profile, password, token, pooled: false);
        await Execute(admin, $"""
            CREATE LOGIN [{login}] WITH PASSWORD = N'{loginPassword}', CHECK_POLICY = OFF;
            USE master;
            CREATE USER [{login}] FOR LOGIN [{login}];
            DENY SELECT ON sys.dm_os_enumerate_filesystem TO [{login}];
            DENY EXECUTE ON sys.xp_dirtree TO [{login}];
            """, token);
        try
        {
            var limited = profile with { Login = login };
            await using var explorer = await ObjectExplorerSession.OpenAsync(
                limited,
                ct => SqlConnections.OpenAsync(limited, loginPassword, ct, pooled: false),
                ct => SqlConnections.OpenAsync(limited, loginPassword, ct, pooled: false),
                token);
            var taskSession = await explorer.OpenNewDatabaseSessionAsync(token);
            await using var session = taskSession.Connection;

            Assert.Null(await session.ListDirectoryAsync("/var/opt/mssql", token));
        }
        finally
        {
            // Don't clear all pools: parallel tests (such as SH002) assert connection reuse in their own
            // pools. The temporary login uses unpooled connections, but SQL Server finishes logout
            // asynchronously, so retry while DROP LOGIN reports 15434 (still logged in).
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    await Execute(admin, $"""
                        USE master;
                        IF USER_ID(N'{login}') IS NOT NULL DROP USER [{login}];
                        IF SUSER_ID(N'{login}') IS NOT NULL DROP LOGIN [{login}];
                        """, CancellationToken.None);
                    break;
                }
                catch (SqlException error) when (error.Number == 15434 && attempt < 40)
                {
                    await Task.Delay(250, CancellationToken.None);
                }
            }
        }
    }

    private static async Task Execute(SqlConnection connection, string sql, CancellationToken token)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(token);
    }
}
