using System.Diagnostics;
using System.Globalization;
using Microsoft.Data.SqlClient;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;
using static Tsdm.Data.BatchEvent;

namespace Tsdm.IntegrationTests;

public class BatchTests
{
    private static Task<SqlConnection> OpenFixture(int port, int executionTimeoutSeconds = 0)
    {
        string? password = Environment.GetEnvironmentVariable("MSSQL_SA_PASSWORD");
        Assert.SkipWhen(string.IsNullOrEmpty(password), "Start the SQL fixtures and export MSSQL_SA_PASSWORD.");
        return SqlConnections.OpenAsync(new ConnectionProfile($"127.0.0.1,{port}", "sa")
        {
            TrustServerCertificate = true,
            ExecutionTimeoutSeconds = executionTimeoutSeconds
        }, password!, TestContext.Current.CancellationToken);
    }

    private static string Fixture(string name) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", name + ".sql"));

    private static void CheckColumns(BatchEvent item, int set, string name)
    {
        var schema = Assert.IsType<Columns>(item);
        Assert.Equal(set, schema.Set);
        var column = Assert.Single(schema.Items);
        Assert.Equal((name, "int", (bool?)true), (column.Name, column.SqlType, column.Nullable));
    }

    private static void CheckRow(BatchEvent item, int set, string? value)
    {
        var row = Assert.IsType<Row>(item);
        Assert.Equal(set, row.Set);
        Assert.Equal(value, Assert.Single(row.Cells));
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task RS001_ExpressionWithoutAlias_ArrivesWithEmptyNameForNoColumnNameHeader(int port)
    {
        using var connection = await OpenFixture(port);
        List<BatchEvent> events = [];
        await SqlBatchExecutor.ExecuteAsync(connection, "SELECT 1 + 1, 2 AS named, CAST(NULL AS int);", events.Add,
            TestContext.Current.CancellationToken);
        var columns = Assert.IsType<Columns>(events[0]).Items;
        Assert.Equal(["", "named", ""], columns.Select(column => column.Name));
        Assert.Equal(["(No column name)", "named", "(No column name)"],
            columns.Select(column => ResultGridLayout.HeaderText(column.Name, "(No column name)")));
    }

    [Fact]
    public async Task RS001_11_SqlMetadataDescribesColumnTypesAndNullability()
    {
        using var connection = await OpenFixture(15417);
        List<BatchEvent> events = [];
        const string sql = """
            DECLARE @Columns TABLE (Name nvarchar(50) NULL, Body nvarchar(max) NOT NULL,
                                    Amount decimal(9,4) NOT NULL, Recorded time(3) NULL);
            SELECT Name, Body, Amount, Recorded FROM @Columns;
            """;
        await SqlBatchExecutor.ExecuteAsync(connection, sql, events.Add, TestContext.Current.CancellationToken);
        var columns = Assert.Single(events.OfType<Columns>()).Items;
        Assert.Equal(["nvarchar(50)", "nvarchar(max)", "decimal(9,4)", "time(3)"],
            columns.Select(column => column.TypeDeclaration));
        Assert.Equal(new bool?[] { true, false, false, true }, columns.Select(column => column.Nullable));
    }

    [Fact]
    public async Task RS003_ColumnMetadataAndPrintOrder_FormatAlignedText()
    {
        using var connection = await OpenFixture(15417);
        List<BatchEvent> events = [];
        const string sql = """
            PRINT 'before';
            SELECT CAST(42 AS int) AS n,
                   CAST('abcd' AS varchar(8)) AS s,
                   CAST(REPLICATE('x', 400) AS varchar(max)) AS m,
                   CAST(NULL AS int) AS nul;
            PRINT 'after';
            """;
        await SqlBatchExecutor.ExecuteAsync(connection, sql, events.Add, TestContext.Current.CancellationToken);

        int beforeIdx = events.FindIndex(e => e is Diagnostic { Text: "before" });
        int columnsIdx = events.FindIndex(e => e is Columns);
        int rowIdx = events.FindIndex(e => e is Row);
        int countIdx = events.FindIndex(e => e is RowCount { Count: 1 });
        int afterIdx = events.FindIndex(e => e is Diagnostic { Text: "after" });
        Assert.True(beforeIdx >= 0 && beforeIdx < columnsIdx && columnsIdx < rowIdx && rowIdx < countIdx && countIdx < afterIdx);

        var columns = ((Columns)events[columnsIdx]).Items;
        var row = ((Row)events[rowIdx]).Cells;
        Assert.Equal(8, columns[1].ColumnSize);
        Assert.Null(columns[2].ColumnSize);

        var textColumns = columns.Select(c => new TextResultColumn(c.Name, c.SqlType, c.ColumnSize, c.NumericPrecision, c.NumericScale)).ToArray();
        var defaultFormatter = new TextResultFormatter(textColumns);
        Assert.Equal([11, 8, 256, 11], defaultFormatter.Widths);
        var defaultRow = defaultFormatter.Row(row);
        Assert.Contains(new string('x', 256) + " NULL\n", defaultRow, StringComparison.Ordinal);

        var raisedFormatter = new TextResultFormatter(textColumns, maxCharsPerColumn: 1000);
        Assert.Equal([11, 8, 1000, 11], raisedFormatter.Widths);
        Assert.Contains(new string('x', 400), raisedFormatter.Row(row), StringComparison.Ordinal);
    }

    [Fact]
    public async Task D5_StreamsMessagesBeforeWaitAndPreservesServerErrorFields()
    {
        // SQL Server can end WAITFOR early under worker pressure. Hold an applock until the
        // streamed notice arrives so the test proves streaming without relying on wall-clock timing.
        using var blocker = await OpenFixture(15417);
        using var transaction = blocker.BeginTransaction();
        using var acquire = blocker.CreateCommand();
        acquire.Transaction = transaction;
        var resource = $"TSDM_D5_Stream_{Guid.NewGuid():N}";
        acquire.CommandText = $"""
            DECLARE @result int;
            EXEC @result = sys.sp_getapplock @Resource = N'{resource}',
                @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 0;
            SELECT @result;
            """;
        Assert.Equal(0, await acquire.ExecuteScalarAsync(TestContext.Current.CancellationToken));

        using var connection = await OpenFixture(15417);
        List<BatchEvent> events = [];
        var noticeArrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var sql = Fixture("D5").Replace(
            "WAITFOR DELAY '00:00:02';",
            $"EXEC sys.sp_getapplock @Resource = N'{resource}', @LockMode = 'Exclusive', @LockOwner = 'Session', @LockTimeout = 30000;",
            StringComparison.Ordinal);
        Assert.Contains(resource, sql, StringComparison.Ordinal);

        var execution = SqlBatchExecutor.ExecuteAsync(connection, sql, item =>
        {
            events.Add(item);
            if (item is Diagnostic { Text: "notice" }) noticeArrived.TrySetResult();
        }, TestContext.Current.CancellationToken);

        await noticeArrived.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.False(execution.IsCompleted);
        await transaction.RollbackAsync(TestContext.Current.CancellationToken);
        await execution;

        Assert.Collection(events,
            item => Assert.Equal(new Diagnostic(0, 0, 1, 2, null, "hello"), item),
            item => CheckColumns(item, 0, "a"),
            item => CheckRow(item, 0, null),
            item => Assert.Equal(new SetEnd(0), item),
            item => Assert.Equal(new RowCount(0, 1), item),
            item => Assert.Equal(new Diagnostic(50000, 0, 2, 4, null, "notice"), item),
            item => Assert.Equal(new Diagnostic(50000, 16, 3, 1, "#bad", "bad"), item),
            item => Assert.Equal(new BatchEnd(false), item));

        List<BatchEvent> next = [];
        await SqlBatchExecutor.ExecuteAsync(connection, "PRINT 'next'", next.Add, TestContext.Current.CancellationToken);
        Assert.Equal(8, events.Count);
        Assert.Collection(next, item => Assert.IsType<Diagnostic>(item),
            item => Assert.Equal(new BatchEnd(true), item));
    }

    [Fact]
    public async Task D6_EmptyAndPopulatedSetsBracketRowsAndInterleavedDmlCounts()
    {
        using var connection = await OpenFixture(15417);
        List<BatchEvent> events = [];
        await SqlBatchExecutor.ExecuteAsync(connection, Fixture("D6"), events.Add, TestContext.Current.CancellationToken);
        Assert.Collection(events,
            item => CheckColumns(item, 0, "i"),
            item => Assert.Equal(new SetEnd(0), item),
            item => Assert.Equal(new RowCount(0, 0), item),
            item => Assert.Equal(new RowCount(1, 2), item),
            item => Assert.Equal(new RowCount(2, 2), item),
            item => CheckColumns(item, 1, "i"),
            item => CheckRow(item, 1, "2"),
            item => CheckRow(item, 1, "3"),
            item => Assert.Equal(new SetEnd(1), item),
            item => Assert.Equal(new RowCount(3, 2), item),
            item => Assert.Equal(new BatchEnd(true), item));
    }

    [Fact]
    public async Task ConsumerFailureDuringProviderCallbackPropagatesAndDetaches()
    {
        using var connection = await OpenFixture(15417);
        var failure = new InvalidOperationException("Consumer stopped");
        var observed = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            SqlBatchExecutor.ExecuteAsync(connection, "PRINT 'first'", _ => throw failure, TestContext.Current.CancellationToken));
        Assert.Same(failure, observed);

        List<BatchEvent> next = [];
        await SqlBatchExecutor.ExecuteAsync(connection, "SELECT 1", next.Add, TestContext.Current.CancellationToken);
        Assert.Equal(new BatchEnd(true), next[^1]);
    }

    [Fact]
    public async Task QE003_FiveSecondExecutionTimeout_StopsBlockedBatchAndPreservesSession()
    {
        // SQL Server can end WAITFOR early under worker pressure. Hold a lock until the client times out.
        using var blocker = await OpenFixture(15417);
        using var transaction = blocker.BeginTransaction();
        using var acquire = blocker.CreateCommand();
        acquire.Transaction = transaction;
        var resource = $"TSDM_ExecutionTimeout_{Guid.NewGuid():N}";
        acquire.CommandText = $"""
            DECLARE @result int;
            EXEC @result = sys.sp_getapplock @Resource = N'{resource}',
                @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 0;
            SELECT @result;
            """;
        Assert.Equal(0, await acquire.ExecuteScalarAsync(TestContext.Current.CancellationToken));

        using var connection = await OpenFixture(15417, executionTimeoutSeconds: 5);
        var sessionId = connection.ClientConnectionId;
        List<BatchEvent> events = [];
        var timer = Stopwatch.StartNew();
        var result = await SqlBatchExecutor.ExecuteAsync(connection, $"""
            EXEC sys.sp_getapplock @Resource = N'{resource}',
                @LockMode = 'Exclusive', @LockOwner = 'Session', @LockTimeout = 30000;
            """, events.Add, TestContext.Current.CancellationToken);
        Assert.InRange(timer.Elapsed, TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(9));
        Assert.Equal(new BatchResult(BatchOutcome.TimedOut, true), result);
        // -2 is SqlClient's timeout number; its message text follows the client's UI culture.
        Assert.Contains(events.OfType<Diagnostic>(), item => item.Number == -2 && !string.IsNullOrWhiteSpace(item.Text));
        Assert.Equal(new BatchEnd(false), events[^1]);
        Assert.Equal(sessionId, connection.ClientConnectionId);
        await VerifyNextBatch(connection);
    }

    [Fact]
    public async Task CancelRunningCommand_StopsWaitAndPreservesOpenTransaction()
    {
        using var connection = await OpenFixture(15417);
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var execution = SqlBatchExecutor.ExecuteAsync(connection, """
            BEGIN TRANSACTION;
            RAISERROR ('waiting', 0, 1) WITH NOWAIT;
            WAITFOR DELAY '00:00:10';
            """, item =>
            {
                if (item is Diagnostic { Text: "waiting" }) waiting.TrySetResult();
            }, cancel.Token);
        await waiting.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        var timer = Stopwatch.StartNew();
        await cancel.CancelAsync();
        Assert.Equal(new BatchResult(BatchOutcome.Canceled, true), await execution);
        Assert.True(timer.Elapsed < TimeSpan.FromSeconds(5));
        using var status = connection.CreateCommand();
        status.CommandText = "SELECT @@TRANCOUNT";
        Assert.Equal(1, await status.ExecuteScalarAsync(TestContext.Current.CancellationToken));
        await VerifyNextBatch(connection);
    }

    [Fact]
    public async Task CancelBeforeExecution_SendsNoUserBatch()
    {
        using var connection = await OpenFixture(15417);
        var result = await SqlBatchExecutor.ExecuteAsync(connection, "CREATE TABLE #not_sent (i int)",
            _ => Assert.Fail("Canceled batch emitted an event."), new CancellationToken(true));
        Assert.Equal(new BatchResult(BatchOutcome.Canceled, true), result);
        using var status = connection.CreateCommand();
        status.CommandText = "SELECT OBJECT_ID('tempdb..#not_sent')";
        Assert.Equal(DBNull.Value, await status.ExecuteScalarAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task LostConnection_IsReportedAndClosedBeforeReuse()
    {
        using var connection = await OpenFixture(15417);
        using var controller = await OpenFixture(15417);
        using var kill = controller.CreateCommand();
        kill.CommandText = "KILL " + connection.ServerProcessId.ToString(CultureInfo.InvariantCulture);
        var waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        List<BatchEvent> events = [];
        var execution = SqlBatchExecutor.ExecuteAsync(connection, """
            RAISERROR ('waiting', 0, 1) WITH NOWAIT;
            WAITFOR DELAY '00:00:10';
            """, item =>
            {
                events.Add(item);
                if (item is Diagnostic { Text: "waiting" }) waiting.TrySetResult();
            }, TestContext.Current.CancellationToken);
        await waiting.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        await kill.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        Assert.Equal(new BatchResult(BatchOutcome.ConnectionLost, false, "master"), await execution);
        Assert.Equal(System.Data.ConnectionState.Closed, connection.State);
        Assert.Contains(events.OfType<Diagnostic>(), item => item.Severity >= 20);
        Assert.Equal(new BatchEnd(false), events[^1]);
    }

    [Fact]
    public async Task DLG002_SqlFailurePreservesServerDiagnostics()
    {
        await using var connection = await OpenFixture(15417);
        await using var command = connection.CreateCommand();
        command.CommandText = "THROW 50001, 'TSDM diagnostic fixture', 7;";
        var error = await Assert.ThrowsAsync<SqlException>(() =>
            command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken));

        var entries = OperationErrors.Capture(new InvalidOperationException("Save failed.", error));
        Assert.Collection(entries,
            outer => Assert.Equal("Save failed.", outer.Message),
            diagnostic =>
            {
                Assert.Equal("TSDM diagnostic fixture", diagnostic.Message);
                Assert.Equal(new ServerError(50001, 16, 7, "", 1), diagnostic.Server);
                Assert.Equal(1, diagnostic.Depth);
                Assert.False(string.IsNullOrWhiteSpace(diagnostic.StackTrace));
            });
    }

    private static async Task VerifyNextBatch(SqlConnection connection)
    {
        List<BatchEvent> next = [];
        Assert.Equal(new BatchResult(BatchOutcome.Succeeded, true),
            await SqlBatchExecutor.ExecuteAsync(connection, "SELECT 1 AS i", next.Add, TestContext.Current.CancellationToken));
        CheckRow(Assert.Single(next.OfType<Row>()), 0, "1");
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task D7_PreservesNullsAndFormatsEveryFixtureType(int port)
    {
        using var connection = await OpenFixture(port);
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("pt-BR");
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ar-SA");
        List<BatchEvent> events = [];
        await SqlBatchExecutor.ExecuteAsync(connection, Fixture("DisplayTypes"), events.Add, TestContext.Current.CancellationToken);
        Assert.Equal(new BatchEnd(true), events[^1]);
        var rows = events.OfType<Row>().ToArray();
        Assert.Equal(2, rows.Length);
        string[] expected = ["-2147483648", "1", "255", "-32768", "9223372036854775807",
            "9999999999999999999999999999.9999999999", "-12,34", "0,01", "1E+100", "-1,25",
            "0001-01-01", "23:59:59.9999999", "9999-12-31 00:00:00.0000000",
            "2020-01-01 01:02:03.0000000 +05:30", "1753-01-01 00:00:00.000", "1900-01-01 00:00:00",
            "C0C9B04B-C0D6-4E12-AF33-22C13D38904A", "a  ", "", "á  ", "漢", new string('x', 9000),
            "λ", "0x000100", "0x00FF", "<r />", "42", "/1/",
            "0xE6100000010C000000000000F03F0000000000000040", "0x00000000010C000000000000F03F0000000000000040"];
        if (port == 15425) expected = [.. expected, """{"edge":true}""", "[0,-1,1]"];
        Assert.Equal(expected.Length, rows[0].Cells.Count);
        Assert.All(rows[0].Cells, Assert.Null);
        Assert.Equal(expected, rows[1].Cells);
    }

    [Theory]
    [InlineData(15417, "pt-BR", "1234,56", "0,00", "1234567,891", "1,5")]
    [InlineData(15422, "en-US", "1234.56", "0.00", "1234567.891", "1.5")]
    [InlineData(15425, "pt-BR", "1234,56", "0,00", "1234567,891", "1,5")]
    public async Task RS001_DatetimeAndBinaryAreInvariant_MoneyAndFloatFollowLocale_DecimalUsesPoint(int port,
        string culture, string money, string zeroMoney, string floatValue, string realValue)
    {
        using var connection = await OpenFixture(port);
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
        List<BatchEvent> events = [];
        await SqlBatchExecutor.ExecuteAsync(connection, """
            SELECT CAST('2026-11-16T10:30:00' AS datetime), CAST('2026-11-16T14:22:33.123' AS datetime),
                CAST(0x89504E47 AS varbinary(10)), CAST(0x AS varbinary(10)),
                CAST(1234.56 AS money), CAST(0 AS money), CAST(99999.9999 AS money), CAST(-1234.5 AS smallmoney),
                CAST(1234567.891 AS float), CAST(1.5 AS real),
                CAST(0.125 AS decimal(9,4)), CAST(12.5 AS numeric(9,4));
            """, events.Add, TestContext.Current.CancellationToken);
        var separator = CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator;
        Assert.Equal(["2026-11-16 10:30:00.000", "2026-11-16 14:22:33.123", "0x89504E47", "0x",
            money, zeroMoney, $"99999{separator}9999", $"-1234{separator}50", floatValue, realValue,
            "0.1250", "12.5000"], Assert.Single(events.OfType<Row>()).Cells);
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task RS001_TimeDatetime2AndDatetimeoffset_ShowFractionToColumnScale(int port)
    {
        using var connection = await OpenFixture(port);
        List<BatchEvent> events = [];
        await SqlBatchExecutor.ExecuteAsync(connection, """
            DECLARE @t datetime2(7) = '2026-11-16T14:22:33.1234567';
            SELECT CAST(@t AS time(0)), CAST(@t AS time(3)), CAST(@t AS time),
                CAST(@t AS datetime2(0)), CAST(@t AS datetime2(4)), @t,
                CAST('2026-11-16T14:22:33.1234567+02:00' AS datetimeoffset(2)),
                CAST('2026-11-16T14:22:33-03:00' AS datetimeoffset(0));
            """, events.Add, TestContext.Current.CancellationToken);
        Assert.Equal(["14:22:33", "14:22:33.123", "14:22:33.1234567",
            "2026-11-16 14:22:33", "2026-11-16 14:22:33.1235", "2026-11-16 14:22:33.1234567",
            "2026-11-16 14:22:33.12 +02:00", "2026-11-16 14:22:33 -03:00"],
            Assert.Single(events.OfType<Row>()).Cells);
    }

    [Theory]
    [InlineData(15417)]
    [InlineData(15422)]
    [InlineData(15425)]
    public async Task RS001_10_XmlColumnsReportXmlTypeAndEngineSerializedValueThatLinks(int port)
    {
        using var connection = await OpenFixture(port);
        List<BatchEvent> events = [];
        string json = port == 15425 ? ", CAST(N'{\"a\":[1,2]}' AS json) AS j" : "";
        await SqlBatchExecutor.ExecuteAsync(connection,
            $"SELECT CAST('<a b=\"1\"/>' AS xml) AS x, N'{{\"a\":1}}' AS t, N'plain' AS p{json};",
            events.Add, TestContext.Current.CancellationToken);
        var columns = Assert.Single(events.OfType<Columns>()).Items;
        var cells = Assert.Single(events.OfType<Row>()).Cells;
        Assert.Equal("xml", columns[0].SqlType);
        Assert.Equal("<a b=\"1\" />", cells[0]);
        Assert.Equal(CellLinkKind.Xml, CellLink.Kind(columns[0].SqlType, cells[0], jsonInTextAsLink: true));
        Assert.Equal(CellLinkKind.Json, CellLink.Kind(columns[1].SqlType, cells[1], jsonInTextAsLink: true));
        Assert.Equal(CellLinkKind.None, CellLink.Kind(columns[1].SqlType, cells[1], jsonInTextAsLink: false));
        Assert.Equal(CellLinkKind.None, CellLink.Kind(columns[2].SqlType, cells[2], jsonInTextAsLink: true));
        if (port == 15425)
        {
            Assert.Equal("json", columns[3].SqlType);
            Assert.Equal(CellLinkKind.Json, CellLink.Kind(columns[3].SqlType, cells[3], jsonInTextAsLink: false));
        }
    }
}
