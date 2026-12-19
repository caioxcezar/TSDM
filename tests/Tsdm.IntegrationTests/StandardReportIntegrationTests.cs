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
            foreach (var definition in StandardReportCatalog.All)
            {
                var context = new ReportContext("srv", definition.Scope == ReportScope.Database ? "master" : null);
                var data = await SqlReportRunner.RunAsync(definition, context, Open(limited, context), ct);
                Assert.Equal(ReportOutcome.PermissionDenied, data.Outcome);
                Assert.Contains("permission", data.Message, StringComparison.OrdinalIgnoreCase);
                Assert.Empty(data.Tables);
            }
        }
        finally
        {
            await ExecuteAsync(setup, $"""
                IF EXISTS (SELECT 1 FROM sys.dm_exec_sessions WHERE login_name = N'{login}')
                BEGIN
                    DECLARE @kill nvarchar(max) = N'';
                    SELECT @kill += N'KILL ' + CAST(session_id AS nvarchar(10)) + N';' FROM sys.dm_exec_sessions WHERE login_name = N'{login}';
                    EXEC (@kill);
                END;
                IF SUSER_ID(N'{login}') IS NOT NULL DROP LOGIN [{login}];
                """, ct);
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
