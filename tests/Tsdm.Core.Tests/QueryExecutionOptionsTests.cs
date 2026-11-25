using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class QueryExecutionOptionsTests
{
    [Fact]
    public void QE008_2_DefaultValuesMatchSpec()
    {
        var defaults = QueryExecutionOptions.Default;

        Assert.Equal(0, defaults.RowCount);
        Assert.Equal(2147483647, defaults.TextSize);
        Assert.Equal(0, defaults.ExecutionTimeoutSeconds);
        Assert.Equal("GO", defaults.BatchSeparator);
        Assert.True(defaults.CheckOpenTransactionsOnClose);
    }

    [Theory]
    [InlineData("", "QueryOptionsBatchSeparatorEmpty")]
    [InlineData("   ", "QueryOptionsBatchSeparatorEmpty")]
    [InlineData(null, "QueryOptionsBatchSeparatorEmpty")]
    [InlineData("GO NOW", "QueryOptionsBatchSeparatorSpaces")]
    [InlineData("RUN\t", "QueryOptionsBatchSeparatorSpaces")]
    [InlineData("RUN", null)]
    [InlineData("GO", null)]
    [InlineData("/", null)]
    public void QE008_ValidateBatchSeparatorChecksEmptyAndSpaces(string? separator, string? expectedErrorKey)
    {
        Assert.Equal(expectedErrorKey, QueryExecutionOptions.ValidateBatchSeparator(separator));
    }

    [Fact]
    public void QE008_NormalizeClampsNegativeNumbersAndInvalidSeparator()
    {
        var normalized = QueryExecutionOptions.Normalize(new QueryExecutionOptions
        {
            RowCount = -5,
            TextSize = -10,
            ExecutionTimeoutSeconds = -1,
            BatchSeparator = "bad sep"
        });

        Assert.Equal(0, normalized.RowCount);
        Assert.Equal(0, normalized.TextSize);
        Assert.Equal(0, normalized.ExecutionTimeoutSeconds);
        Assert.Equal("GO", normalized.BatchSeparator);
    }

    [Fact]
    public void QE008_BuildFullAndChangedSessionSqlEmitExpectedSetStatements()
    {
        var initial = QueryExecutionOptions.Default;
        Assert.Equal("SET ROWCOUNT 0;\nSET TEXTSIZE 2147483647;", initial.BuildFullSessionSql());

        var rowCountOnly = initial with { RowCount = 5 };
        Assert.Equal("SET ROWCOUNT 5;", rowCountOnly.BuildChangedSessionSql(initial));

        var textSizeOnly = initial with { TextSize = 65536 };
        Assert.Equal("SET TEXTSIZE 65536;", textSizeOnly.BuildChangedSessionSql(initial));

        var bothChanged = initial with { RowCount = 10, TextSize = 4096 };
        Assert.Equal("SET ROWCOUNT 10;\nSET TEXTSIZE 4096;", bothChanged.BuildChangedSessionSql(initial));

        var clientOnlyChanged = initial with { ExecutionTimeoutSeconds = 30, BatchSeparator = "RUN", CheckOpenTransactionsOnClose = false };
        Assert.Equal(string.Empty, clientOnlyChanged.BuildChangedSessionSql(initial));
    }

    [Fact]
    public void QE008_7_ResetGeneralPageRestoresDefaults()
    {
        var customDefaults = new QueryExecutionOptions
        {
            RowCount = 25,
            TextSize = 8192,
            ExecutionTimeoutSeconds = 15,
            BatchSeparator = "RUN",
            CheckOpenTransactionsOnClose = false
        };
        var edited = new QueryExecutionOptions
        {
            RowCount = 5,
            TextSize = 1024,
            ExecutionTimeoutSeconds = 60,
            BatchSeparator = "END",
            CheckOpenTransactionsOnClose = true
        };

        var reset = edited.ResetGeneralPage(customDefaults);

        Assert.Equal(customDefaults, reset);
    }

    [Fact]
    public void QE008_FromDefaultsReadsSettingsStore()
    {
        var dir = Path.Combine(Path.GetTempPath(), "tsdm-query-options-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var paths = new AppPaths(dir, dir, dir, dir);
            var store = new SettingsStore(paths, _ => { });
            store.Set(SettingsStore.QueryExecutionRowCount, 12);
            store.Set(SettingsStore.QueryExecutionTextSize, 16384);
            store.Set(SettingsStore.QueryExecutionTimeoutSeconds, 45);
            store.Set(SettingsStore.QueryExecutionBatchSeparator, "RUN");
            store.Set(SettingsStore.CheckOpenTransactionsOnClose, false);

            var snapshot = QueryExecutionOptions.FromDefaults(store);

            Assert.Equal(12, snapshot.RowCount);
            Assert.Equal(16384, snapshot.TextSize);
            Assert.Equal(45, snapshot.ExecutionTimeoutSeconds);
            Assert.Equal("RUN", snapshot.BatchSeparator);
            Assert.False(snapshot.CheckOpenTransactionsOnClose);
        }
        finally
        {
            if (Directory.Exists(dir))
                Directory.Delete(dir, recursive: true);
        }
    }
}
