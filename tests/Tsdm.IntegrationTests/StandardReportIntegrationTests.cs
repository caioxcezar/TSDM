using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.IntegrationTests;

/// <summary>P2-016 §7: built-in reports run read-only on a dedicated connection; a login without the
/// needed permission gets a permission-denied result instead of an exception.</summary>
public class StandardReportIntegrationTests
{
    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task P2016_BuiltInReportsRunAndRefreshReturnsNewData(int port)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var explorer = await OpenExplorerAsync(port);
        foreach (var definition in StandardReportCatalog.All)
        {
            var context = new ReportContext("srv", definition.Scope == ReportScope.Database ? "master" : null);
            var first = await SqlReportRunner.RunAsync(definition, context, Open(explorer, context), ct);
            Assert.Equal(ReportOutcome.Completed, first.Outcome);
            Assert.Equal(definition.Queries.Select(query => query.Name).Order(), first.Tables.Keys.Order());
            Assert.All(definition.Blocks.Where(block => block.Query != null), block =>
                Assert.All(block.Items, field => Assert.Contains(field.Column, first.Table(block.Query)!.Columns, StringComparer.OrdinalIgnoreCase)));

            var second = await SqlReportRunner.RunAsync(definition, context, Open(explorer, context), ct);
            Assert.True(second.Timestamp >= first.Timestamp);
        }

        var connections = StandardReportCatalog.Find("ActivityTopConnections")!;
        var data = await SqlReportRunner.RunAsync(connections, new ReportContext("srv"), Open(explorer, new("srv")), ct);
        Assert.True(Convert.ToInt32(data.Table("summary")!.Value(0, "connection_count"), System.Globalization.CultureInfo.InvariantCulture) >= 1);
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task P2016_5_LoginWithoutViewServerStateGetsPermissionDenied(int port)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var admin = await OpenExplorerAsync(port);
        await using var setup = await admin.OpenQuerySessionAsync("master", ct);
        var login = $"tsdm_p44_{Guid.NewGuid():N}";
        var password = $"Tsdm!{Guid.NewGuid():N}";
        try
        {
            await ExecuteAsync(setup, $"CREATE LOGIN [{login}] WITH PASSWORD = N'{password}', CHECK_POLICY = OFF;", ct);
            await using var limited = await OpenExplorerAsync(port, login, password);
            // Reports over views that fall back to the caller's own rows (sessions, requests, physical stats) or
            // that need no permission (msdb backup history) may complete; the rest are denied, never thrown.
            string[] mayComplete =
            [
                "AllBlockingTransactions", "BackupAndRestoreEvents", "IndexPhysicalStatistics", "UserStatistics",
                "ActivityAllBlockingTransactions", "ActivityAllSessions", "ActivityTopSessions"
            ];
            var unexpected = new List<string>();
            foreach (var definition in StandardReportCatalog.All)
            {
                var context = new ReportContext("srv", definition.Scope == ReportScope.Database ? "master" : null);
                var data = await SqlReportRunner.RunAsync(definition, context, Open(limited, context), ct);
                if (mayComplete.Contains(definition.Id) && data.Outcome == ReportOutcome.Completed)
                    continue;
                if (data.Outcome != ReportOutcome.PermissionDenied)
                {
                    unexpected.Add(definition.Id);
                    continue;
                }
                Assert.Contains("permission", data.Message, StringComparison.OrdinalIgnoreCase);
                Assert.Empty(data.Tables);
            }
            Assert.Empty(unexpected);
        }
        finally
        {
            // SQL Server finishes session teardown and KILL asynchronously, so guard KILL against
            // already-closed sessions and retry while DROP LOGIN reports 15434 (still logged in).
            for (var attempt = 1; ; attempt++)
            {
                var stillLoggedIn = false;
                var result = await setup.ExecuteAsync($"""
                    DECLARE @kill nvarchar(max) = N'';
                    SELECT @kill += N'BEGIN TRY KILL ' + CAST(session_id AS nvarchar(10)) + N'; END TRY BEGIN CATCH END CATCH;'
                    FROM sys.dm_exec_sessions WHERE login_name = N'{login}';
                    IF LEN(@kill) > 0 EXEC (@kill);
                    IF SUSER_ID(N'{login}') IS NOT NULL DROP LOGIN [{login}];
                    """,
                    ev =>
                    {
                        if (ev is BatchEvent.Diagnostic { Number: 15434 })
                            stillLoggedIn = true;
                    },
                    CancellationToken.None);
                if (result.Outcome == BatchOutcome.Succeeded)
                    break;
                if (!stillLoggedIn || attempt >= 40)
                {
                    Assert.Equal(BatchOutcome.Succeeded, result.Outcome);
                    break;
                }
                await Task.Delay(250, CancellationToken.None);
            }
        }
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task P2016_2_3_DiskUsageMatchesDatabaseFilesAndTopTablesAreOrderedByReservedSpace(int port)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var explorer = await OpenExplorerAsync(port);
        Assert.True(explorer.Facts.DefaultTraceEnabled);
        await using var setup = await explorer.OpenQuerySessionAsync("master", ct);
        var database = $"tsdm_p45_{Guid.NewGuid():N}"[..20];
        try
        {
            await ExecuteAsync(setup, $"""
                CREATE DATABASE [{database}];
                EXEC (N'USE [{database}];
                    CREATE TABLE dbo.Small (id int NOT NULL PRIMARY KEY);
                    CREATE TABLE dbo.Big (id int NOT NULL PRIMARY KEY, filler char(2000) NOT NULL DEFAULT ''x'');
                    INSERT dbo.Small (id) SELECT TOP (10) ROW_NUMBER() OVER (ORDER BY (SELECT 1)) FROM sys.all_objects;
                    INSERT dbo.Big (id) SELECT TOP (500) ROW_NUMBER() OVER (ORDER BY (SELECT 1)) FROM sys.all_objects;');
                """, ct);
            var context = new ReportContext("srv", database);

            var disk = await SqlReportRunner.RunAsync(StandardReportCatalog.Find("DiskUsage")!, context, Open(explorer, context), ct);
            Assert.Equal(ReportOutcome.Completed, disk.Outcome);
            var files = disk.Table("files")!;
            decimal Sum(Func<int, bool> include) => Enumerable.Range(0, files.Rows.Count).Where(include)
                .Sum(row => Convert.ToDecimal(files.Value(row, "reserved_mb"), System.Globalization.CultureInfo.InvariantCulture));
            var summary = disk.Table("summary")!;
            decimal Value(string column) => Convert.ToDecimal(summary.Value(0, column), System.Globalization.CultureInfo.InvariantCulture);
            Assert.Equal(Sum(_ => true), Value("total_mb"), 1);
            Assert.Equal(Sum(row => (string)files.Value(row, "type_desc")! != "LOG"), Value("data_mb"), 1);
            Assert.Equal(Sum(row => (string)files.Value(row, "type_desc")! == "LOG"), Value("log_mb"), 1);
            Assert.Equal(["ReportSpaceUsed", "ReportSpaceUnused"],
                Enumerable.Range(0, 2).Select(row => (string)disk.Table("dataSpace")!.Value(row, "label")!));
            Assert.Equal(2, disk.Table("logSpace")!.Rows.Count);

            var top = await SqlReportRunner.RunAsync(StandardReportCatalog.Find("DiskUsageByTopTables")!, context, Open(explorer, context), ct);
            var tables = top.Table("tables")!;
            Assert.Equal(["dbo.Big", "dbo.Small"], Enumerable.Range(0, tables.Rows.Count).Select(row => (string)tables.Value(row, "table_name")!));
            Assert.Equal([500L, 10L], Enumerable.Range(0, tables.Rows.Count).Select(row => Convert.ToInt64(tables.Value(row, "row_count"),
                System.Globalization.CultureInfo.InvariantCulture)));
        }
        finally
        {
            SqlPools.ClearBeforeRollbackImmediate();
            await ExecuteAsync(setup, $"IF DB_ID(N'{database}') IS NOT NULL BEGIN ALTER DATABASE [{database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{database}]; END;", ct);
        }
    }

    private static Func<CancellationToken, Task<Microsoft.Data.SqlClient.SqlConnection>> Open(ObjectExplorerSession session, ReportContext context) =>
        token => context.Database is { } database
            ? session.OpenScriptingConnectionAsync(database, token)
            : session.OpenScriptingConnectionAsync(token);

    private static async Task ExecuteAsync(IQuerySession session, string sql, CancellationToken cancellationToken)
    {
        var result = await session.ExecuteAsync(sql, _ => { }, cancellationToken);
        Assert.Equal(BatchOutcome.Succeeded, result.Outcome);
    }

    private static async Task<ObjectExplorerSession> OpenExplorerAsync(int port, string login = "sa", string? password = null)
    {
        password ??= Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var profile = new ConnectionProfile(FormattableString.Invariant($"127.0.0.1,{port}"), login)
        {
            TrustServerCertificate = true
        };
        return await ObjectExplorerSession.OpenAsync(
            profile,
            token => SqlConnections.OpenAsync(profile, password!, token, pooled: false),
            token => SqlConnections.OpenAsync(profile, password!, token, pooled: false),
            TestContext.Current.CancellationToken);
    }
}
