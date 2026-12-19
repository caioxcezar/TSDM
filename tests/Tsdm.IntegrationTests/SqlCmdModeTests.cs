using Tsdm.Core;
using Tsdm.Data;
using Xunit;
using static Tsdm.Data.BatchEvent;

namespace Tsdm.IntegrationTests;

/// <summary>P2-008 SQLCMD mode against SQL Server 2017; the behavior is client-side and does not
/// differ by version.</summary>
public class SqlCmdModeTests
{
    private const int Port = 15417;

    private static async Task<QuerySession> Open()
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        var profile = new ConnectionProfile($"127.0.0.1,{Port}", "sa") { TrustServerCertificate = true };
        return await QuerySession.OpenAsync("fixture", token => SqlConnections.OpenAsync(profile, password!, token),
            TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task P2008_02_SetVarThenUse_SwitchesDatabase()
    {
        var database = "TsdmSqlCmd" + Guid.NewGuid().ToString("N")[..8];
        await using var session = await Open();
        await BatchScriptRunner.RunAsync(session, BatchSplitter.Split($"CREATE DATABASE [{database}];"), _ => { },
            cancellationToken: TestContext.Current.CancellationToken);
        try
        {
            List<BatchEvent> events = [];
            var result = await BatchScriptRunner.RunAsync(session,
                SqlCmdScript.Split($":setvar db {database}\nUSE $(db);\nGO\nSELECT DB_NAME();", "GO", _ => null),
                events.Add, cancellationToken: TestContext.Current.CancellationToken);
            Assert.Equal(BatchOutcome.Succeeded, result.Outcome);
            Assert.Equal(database, session.Database);
            Assert.Equal(database, Assert.Single(events.OfType<Row>()).Cells[0]);
        }
        finally
        {
            await BatchScriptRunner.RunAsync(session,
                BatchSplitter.Split($"USE master;\nALTER DATABASE [{database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;\nDROP DATABASE [{database}];"),
                _ => { }, cancellationToken: TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task P2008_03_UndefinedVariable_SendsNoBatch()
    {
        await using var session = await Open();
        List<BatchEvent> events = [];
        var result = await BatchScriptRunner.RunAsync(session,
            SqlCmdScript.Split("SELECT $(x) AS v;", "GO", _ => null), events.Add,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(BatchOutcome.Failed, result.Outcome);
        Assert.Equal(new ScriptIssue(SqlCmdIssueKind.UndefinedVariable, "x", 1), Assert.Single(events));
    }

    [Fact]
    public async Task P2008_09_ModeOff_SetVarIsASyntaxErrorOnTheServer()
    {
        await using var session = await Open();
        List<BatchEvent> events = [];
        var result = await BatchScriptRunner.RunAsync(session, BatchSplitter.Split(":setvar a b"), events.Add,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(BatchOutcome.Failed, result.Outcome);
        Assert.Equal(102, Assert.Single(events.OfType<Diagnostic>(), item => item.Severity > 10).Number);
    }
}
