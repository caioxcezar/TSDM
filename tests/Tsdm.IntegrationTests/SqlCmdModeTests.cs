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
            SqlPools.ClearBeforeRollbackImmediate();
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

    private static IReadOnlyList<ScriptBatch> Split(string text, string? directory = null) =>
        SqlCmdScript.Split(text, "GO", _ => null, SqlCmdOptions.Default with { BaseDirectory = directory });

    [Fact]
    public async Task P2008_04_IncludedFileBatchesRunInPlace()
    {
        var directory = Directory.CreateTempSubdirectory("tsdm-sqlcmd-it-");
        try
        {
            File.WriteAllText(Path.Combine(directory.FullName, "other.sql"),
                "SELECT 'included' AS v;\nGO\n:setvar who later\nSELECT 'second' AS v;\n");
            await using var session = await Open();
            List<BatchEvent> events = [];
            var result = await BatchScriptRunner.RunAsync(session,
                Split("SELECT 'first' AS v;\nGO\n:r other.sql\nGO\nSELECT '$(who)' AS v;", directory.FullName),
                events.Add, cancellationToken: TestContext.Current.CancellationToken);
            Assert.Equal(BatchOutcome.Succeeded, result.Outcome);
            Assert.Equal(["first", "included", "second", "later"], events.OfType<Row>().Select(row => row.Cells[0]));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task P2008_05_OnErrorExitStopsAtTheFirstFailingBatch()
    {
        await using var session = await Open();
        List<BatchEvent> events = [];
        var result = await BatchScriptRunner.RunAsync(session,
            Split(":on error exit\nSELECT 1 AS v;\nGO\nSELECT * FROM dbo.tsdm_missing_table;\nGO\nSELECT 3 AS v;"),
            events.Add, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(BatchOutcome.Failed, result.Outcome);
        Assert.Equal(["1"], events.OfType<Row>().Select(row => row.Cells[0]));
        Assert.Equal(208, Assert.Single(events.OfType<Diagnostic>(), item => item.Severity > 10).Number);
        Assert.Contains(events, item => item is SqlCmdNotice { Kind: SqlCmdNoticeKind.StoppedOnError });
    }

    [Fact]
    public async Task P2008_06_ShellOutputArrivesWithTheRun()
    {
        await using var session = await Open();
        List<BatchEvent> events = [];
        await BatchScriptRunner.RunAsync(session, Split("!! echo hi\nSELECT 1 AS v;"), events.Add,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("hi", Assert.Single(events.OfType<SqlCmdOutput>()).Text);
        Assert.Single(events.OfType<Row>());
    }

    [Fact]
    public async Task P2008_07_ConnectRunsTheFollowingBatchesOnThatServer()
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        await using var session = await Open();
        var token = TestContext.Current.CancellationToken;
        var batches = Split(
            ":setvar pw \"" + password!.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"\n" +
            "SELECT CONVERT(nvarchar(20), SERVERPROPERTY('ProductMajorVersion')) AS v;\nGO\n" +
            ":connect 127.0.0.1,15422 -U sa -P \"$(pw)\"\n" +
            "SELECT CONVERT(nvarchar(20), SERVERPROPERTY('ProductMajorVersion')) AS v;\nUSE tempdb;");
        List<BatchEvent> events = [];
        var basis = new ConnectionProfile($"127.0.0.1,{Port}", "sa") { TrustServerCertificate = true };
        var result = await SqlCmdConnections.RunAsync(session, batches,
            async (connect, cancellationToken) =>
            {
                var profile = connect.ToProfile(basis);
                return await QuerySession.OpenAsync(profile.Server,
                    open => SqlConnections.OpenAsync(profile, connect.Password!, open), cancellationToken, profile);
            },
            (target, segment, receive) => BatchScriptRunner.RunAsync(target, segment, receive, cancellationToken: token),
            events.Add, token);

        Assert.Equal(BatchOutcome.Succeeded, result.Outcome);
        Assert.Equal(["14", "16"], events.OfType<Row>().Select(row => row.Cells[0]));
        Assert.Equal("127.0.0.1,15422", Assert.Single(events.OfType<SqlCmdNotice>()).Argument);
        Assert.DoesNotContain(events, item => item is DatabaseChanged);
        Assert.Equal("master", session.Database);
    }
}
