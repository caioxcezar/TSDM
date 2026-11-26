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

        Assert.False(defaults.SetNoCount);
        Assert.False(defaults.SetNoExec);
        Assert.False(defaults.SetParseOnly);
        Assert.True(defaults.SetConcatNullYieldsNull);
        Assert.False(defaults.SetXactAbort);
        Assert.True(defaults.SetArithAbort);
        Assert.False(defaults.SetShowplanText);
        Assert.False(defaults.SetStatisticsTime);
        Assert.False(defaults.SetStatisticsIo);
        Assert.Equal(TransactionIsolationLevelOption.ReadCommitted, defaults.TransactionIsolationLevel);
        Assert.Equal(DeadlockPriorityOption.Normal, defaults.DeadlockPriority);
        Assert.Equal(-1, defaults.LockTimeoutMilliseconds);
        Assert.Equal(0, defaults.QueryGovernorCostLimit);
        Assert.True(defaults.SuppressProviderMessageHeaders);
        Assert.False(defaults.DisconnectAfterExecution);
        Assert.True(defaults.ShowCompletionTime);
        Assert.False(defaults.SuppressUnsupportedSettingErrors);

        Assert.True(defaults.SetQuotedIdentifier);
        Assert.True(defaults.SetAnsiNullDfltOn);
        Assert.False(defaults.SetImplicitTransactions);
        Assert.False(defaults.SetCursorCloseOnCommit);
        Assert.True(defaults.SetAnsiPadding);
        Assert.True(defaults.SetAnsiWarnings);
        Assert.True(defaults.SetAnsiNulls);
        Assert.Null(defaults.AnsiDefaultsState);
    }

    [Fact]
    public void QE008_AnsiDefaultsStateReflectsAllOnAllOffAndMixed()
    {
        var allOn = QueryExecutionOptions.Default.WithAnsiDefaults(true);
        Assert.True(allOn.AnsiDefaultsState);
        Assert.True(allOn.SetQuotedIdentifier);
        Assert.True(allOn.SetAnsiNullDfltOn);
        Assert.True(allOn.SetImplicitTransactions);
        Assert.True(allOn.SetCursorCloseOnCommit);
        Assert.True(allOn.SetAnsiPadding);
        Assert.True(allOn.SetAnsiWarnings);
        Assert.True(allOn.SetAnsiNulls);

        var allOff = allOn.WithAnsiDefaults(false);
        Assert.False(allOff.AnsiDefaultsState);
        Assert.False(allOff.SetQuotedIdentifier);
        Assert.False(allOff.SetAnsiNullDfltOn);
        Assert.False(allOff.SetImplicitTransactions);
        Assert.False(allOff.SetCursorCloseOnCommit);
        Assert.False(allOff.SetAnsiPadding);
        Assert.False(allOff.SetAnsiWarnings);
        Assert.False(allOff.SetAnsiNulls);

        var mixed = allOff with { SetAnsiNulls = true };
        Assert.Null(mixed.AnsiDefaultsState);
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
    public void QE008_NormalizeClampsNegativeNumbersInvalidEnumsAndInvalidSeparator()
    {
        var normalized = QueryExecutionOptions.Normalize(new QueryExecutionOptions
        {
            RowCount = -5,
            TextSize = -10,
            ExecutionTimeoutSeconds = -1,
            BatchSeparator = "bad sep",
            LockTimeoutMilliseconds = -50,
            QueryGovernorCostLimit = -3,
            TransactionIsolationLevel = (TransactionIsolationLevelOption)999,
            DeadlockPriority = (DeadlockPriorityOption)999
        });

        Assert.Equal(0, normalized.RowCount);
        Assert.Equal(0, normalized.TextSize);
        Assert.Equal(0, normalized.ExecutionTimeoutSeconds);
        Assert.Equal("GO", normalized.BatchSeparator);
        Assert.Equal(-1, normalized.LockTimeoutMilliseconds);
        Assert.Equal(0, normalized.QueryGovernorCostLimit);
        Assert.Equal(TransactionIsolationLevelOption.ReadCommitted, normalized.TransactionIsolationLevel);
        Assert.Equal(DeadlockPriorityOption.Normal, normalized.DeadlockPriority);
    }

    [Fact]
    public void QE008_BuildFullSessionBatchesMatchesSpecAndIsolatesShowplan()
    {
        var initial = QueryExecutionOptions.Default;
        var defaultBatches = initial.BuildFullSessionBatches();
        var expectedDefault = string.Join('\n',
        [
            "SET ROWCOUNT 0;",
            "SET TEXTSIZE 2147483647;",
            "SET NOCOUNT OFF;",
            "SET CONCAT_NULL_YIELDS_NULL ON;",
            "SET ARITHABORT ON;",
            "SET LOCK_TIMEOUT -1;",
            "SET QUERY_GOVERNOR_COST_LIMIT 0;",
            "SET DEADLOCK_PRIORITY NORMAL;",
            "SET TRANSACTION ISOLATION LEVEL READ COMMITTED;",
            "SET ANSI_NULLS ON;",
            "SET ANSI_NULL_DFLT_ON ON;",
            "SET ANSI_PADDING ON;",
            "SET ANSI_WARNINGS ON;",
            "SET CURSOR_CLOSE_ON_COMMIT OFF;",
            "SET IMPLICIT_TRANSACTIONS OFF;",
            "SET QUOTED_IDENTIFIER ON;",
            "SET XACT_ABORT OFF;"
        ]);
        Assert.Equal([expectedDefault], defaultBatches);

        var withOptionalOn = initial with
        {
            SetStatisticsTime = true,
            SetStatisticsIo = true,
            SetNoExec = true,
            SetParseOnly = true,
            SetShowplanText = true
        };
        var batches = withOptionalOn.BuildFullSessionBatches();
        Assert.Equal(2, batches.Count);
        Assert.EndsWith(
            "SET STATISTICS TIME ON;\nSET STATISTICS IO ON;\nSET NOEXEC ON;\nSET PARSEONLY ON;",
            batches[0], StringComparison.Ordinal);
        Assert.Equal("SET SHOWPLAN_TEXT ON;", batches[1]);
    }

    [Fact]
    public void QE008_BuildChangedSessionBatchesEmitsOnlyDeltasAndOrdersSafely()
    {
        var initial = QueryExecutionOptions.Default;

        Assert.Equal(["SET ROWCOUNT 5;"], (initial with { RowCount = 5 }).BuildChangedSessionBatches(initial));
        Assert.Equal(["SET NOCOUNT ON;\nSET STATISTICS IO ON;"],
            (initial with { SetNoCount = true, SetStatisticsIo = true }).BuildChangedSessionBatches(initial));

        var clientOnlyChanged = initial with
        {
            ExecutionTimeoutSeconds = 30,
            BatchSeparator = "RUN",
            CheckOpenTransactionsOnClose = false,
            SuppressProviderMessageHeaders = false,
            DisconnectAfterExecution = true,
            ShowCompletionTime = false,
            SuppressUnsupportedSettingErrors = true
        };
        Assert.Empty(clientOnlyChanged.BuildChangedSessionBatches(initial));
        Assert.Equal(string.Empty, clientOnlyChanged.BuildChangedSessionSql(initial));

        // Turning SHOWPLAN_TEXT on alongside another change puts SHOWPLAN_TEXT in its own trailing batch.
        var enableShowplanAndNoCount = initial with { SetNoCount = true, SetShowplanText = true };
        Assert.Equal(["SET NOCOUNT ON;", "SET SHOWPLAN_TEXT ON;"],
            enableShowplanAndNoCount.BuildChangedSessionBatches(initial));

        // Changing another option while SHOWPLAN_TEXT is already on temporarily turns SHOWPLAN_TEXT off and back on.
        var changeUnderShowplan = enableShowplanAndNoCount with { SetXactAbort = true };
        Assert.Equal(["SET SHOWPLAN_TEXT OFF;", "SET XACT_ABORT ON;", "SET SHOWPLAN_TEXT ON;"],
            changeUnderShowplan.BuildChangedSessionBatches(enableShowplanAndNoCount));

        // Changing another option while NOEXEC/PARSEONLY are on disables them before applying and re-enables them after.
        var underNoExecParseOnly = initial with { SetNoExec = true, SetParseOnly = true };
        var changeUnderNoExec = underNoExecParseOnly with { SetArithAbort = false };
        Assert.Equal(
            ["SET PARSEONLY OFF;\nSET NOEXEC OFF;\nSET ARITHABORT OFF;\nSET NOEXEC ON;\nSET PARSEONLY ON;"],
            changeUnderNoExec.BuildChangedSessionBatches(underNoExecParseOnly));
    }

    [Fact]
    public void QE008_7_ResetPageRestoresOnlyTargetPage()
    {
        var customDefaults = new QueryExecutionOptions
        {
            RowCount = 25,
            TextSize = 8192,
            ExecutionTimeoutSeconds = 15,
            BatchSeparator = "RUN",
            CheckOpenTransactionsOnClose = false,
            SetNoCount = true,
            TransactionIsolationLevel = TransactionIsolationLevelOption.Serializable,
            DeadlockPriority = DeadlockPriorityOption.Low,
            LockTimeoutMilliseconds = 5000,
            QueryGovernorCostLimit = 42,
            ShowCompletionTime = false,
            SetImplicitTransactions = true
        };
        var edited = new QueryExecutionOptions
        {
            RowCount = 5,
            TextSize = 1024,
            ExecutionTimeoutSeconds = 60,
            BatchSeparator = "END",
            CheckOpenTransactionsOnClose = true,
            SetNoCount = false,
            SetXactAbort = true,
            TransactionIsolationLevel = TransactionIsolationLevelOption.Snapshot,
            DeadlockPriority = DeadlockPriorityOption.Normal,
            LockTimeoutMilliseconds = 100,
            QueryGovernorCostLimit = 9,
            ShowCompletionTime = true,
            SetImplicitTransactions = false,
            SetAnsiNulls = false
        };

        var resetGeneral = edited.ResetGeneralPage(customDefaults);
        Assert.Equal(25, resetGeneral.RowCount);
        Assert.Equal("RUN", resetGeneral.BatchSeparator);
        Assert.True(resetGeneral.SetXactAbort);
        Assert.False(resetGeneral.SetAnsiNulls);

        var resetAdvanced = edited.ResetAdvancedPage(customDefaults);
        Assert.Equal(5, resetAdvanced.RowCount);
        Assert.True(resetAdvanced.SetNoCount);
        Assert.False(resetAdvanced.SetXactAbort);
        Assert.Equal(TransactionIsolationLevelOption.Serializable, resetAdvanced.TransactionIsolationLevel);
        Assert.Equal(DeadlockPriorityOption.Low, resetAdvanced.DeadlockPriority);
        Assert.Equal(5000, resetAdvanced.LockTimeoutMilliseconds);
        Assert.Equal(42, resetAdvanced.QueryGovernorCostLimit);
        Assert.False(resetAdvanced.ShowCompletionTime);
        Assert.False(resetAdvanced.SetAnsiNulls);

        var resetAnsi = edited.ResetAnsiPage(customDefaults);
        Assert.Equal(5, resetAnsi.RowCount);
        Assert.True(resetAnsi.SetXactAbort);
        Assert.True(resetAnsi.SetImplicitTransactions);
        Assert.True(resetAnsi.SetAnsiNulls);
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
            store.Set(SettingsStore.ShowCompletionTime, false);
            store.Set(SettingsStore.SuppressProviderMessageHeaders, false);

            var snapshot = QueryExecutionOptions.FromDefaults(store);

            Assert.Equal(12, snapshot.RowCount);
            Assert.Equal(16384, snapshot.TextSize);
            Assert.Equal(45, snapshot.ExecutionTimeoutSeconds);
            Assert.Equal("RUN", snapshot.BatchSeparator);
            Assert.False(snapshot.CheckOpenTransactionsOnClose);
            Assert.False(snapshot.ShowCompletionTime);
            Assert.False(snapshot.SuppressProviderMessageHeaders);
        }
        finally
        {
            if (Directory.Exists(dir))
                Directory.Delete(dir, recursive: true);
        }
    }
}
