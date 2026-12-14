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

    [Fact]
    public void QE008_ResultsGridAndTextDefaultsMatchSpec()
    {
        var grid = QueryExecutionOptions.Default.Grid;
        Assert.False(grid.IncludeQuery);
        Assert.False(grid.IncludeHeadersWhenDragging);
        Assert.False(grid.RetainLineBreaksOnCopyOrSave);
        Assert.False(grid.DiscardResultsAfterExecution);
        Assert.False(grid.DisplayResultsInSeparateTab);
        Assert.False(grid.SwitchToResultsTabAfterExecution);
        Assert.True(grid.DisplayJsonAsHyperlink);
        Assert.True(grid.QuoteCsvStrings);
        Assert.Equal(65535, grid.MaxNonXmlCharacters);
        Assert.Equal(GridXmlSize.TwoMegabytes, grid.MaxXmlSize);

        var text = QueryExecutionOptions.Default.Text;
        Assert.Equal(QueryTextOutputFormat.ColumnAligned, text.OutputFormat);
        Assert.Equal(string.Empty, text.CustomDelimiter);
        Assert.True(text.IncludeHeaders);
        Assert.False(text.IncludeQuery);
        Assert.True(text.ScrollAsReceived);
        Assert.False(text.RightAlignNumeric);
        Assert.False(text.DiscardResultsAfterExecution);
        Assert.False(text.DisplayStatusMessagesInSeparateTab);
        Assert.False(text.DisplayResultsInSeparateTab);
        Assert.False(text.SwitchToResultsTabAfterExecution);
        Assert.Equal(256, text.MaxCharsPerColumn);
    }

    [Fact]
    public void QE008_ResultsOptionsNormalizationValidationAndGridTruncation()
    {
        var normalized = QueryExecutionOptions.Normalize(new QueryExecutionOptions
        {
            Grid = new QueryGridResultOptions
            {
                MaxNonXmlCharacters = 0,
                MaxXmlSize = (GridXmlSize)99
            },
            Text = new QueryTextResultOptions
            {
                OutputFormat = (QueryTextOutputFormat)99,
                CustomDelimiter = "||",
                MaxCharsPerColumn = 5
            }
        });

        Assert.Equal(1, normalized.Grid.MaxNonXmlCharacters);
        Assert.Equal(GridXmlSize.TwoMegabytes, normalized.Grid.MaxXmlSize);
        Assert.Equal(QueryTextOutputFormat.ColumnAligned, normalized.Text.OutputFormat);
        Assert.Equal("|", normalized.Text.CustomDelimiter);
        Assert.Equal(30, normalized.Text.MaxCharsPerColumn);

        var clampedHigh = QueryExecutionOptions.Normalize(new QueryExecutionOptions
        {
            Grid = new QueryGridResultOptions { MaxNonXmlCharacters = 999999 },
            Text = new QueryTextResultOptions { MaxCharsPerColumn = 99999 }
        });
        Assert.Equal(65535, clampedHigh.Grid.MaxNonXmlCharacters);
        Assert.Equal(8192, clampedHigh.Text.MaxCharsPerColumn);

        Assert.Null(QueryTextResultOptions.ValidateCustomDelimiter(QueryTextOutputFormat.ColumnAligned, "too long"));
        Assert.Null(QueryTextResultOptions.ValidateCustomDelimiter(QueryTextOutputFormat.CustomDelimiter, string.Empty));
        Assert.Null(QueryTextResultOptions.ValidateCustomDelimiter(QueryTextOutputFormat.CustomDelimiter, ";"));
        Assert.Equal("OptionsQueryTextCustomDelimiterInvalid",
            QueryTextResultOptions.ValidateCustomDelimiter(QueryTextOutputFormat.CustomDelimiter, ";;"));

        Assert.Equal(1 * 1024 * 1024, QueryGridResultOptions.MaxXmlCharacterLimit(GridXmlSize.OneMegabyte));
        Assert.Equal(2 * 1024 * 1024, QueryGridResultOptions.MaxXmlCharacterLimit(GridXmlSize.TwoMegabytes));
        Assert.Equal(5 * 1024 * 1024, QueryGridResultOptions.MaxXmlCharacterLimit(GridXmlSize.FiveMegabytes));
        Assert.Null(QueryGridResultOptions.MaxXmlCharacterLimit(GridXmlSize.Unlimited));

        var limits = new QueryGridResultOptions
        {
            MaxNonXmlCharacters = 5,
            MaxXmlSize = GridXmlSize.OneMegabyte
        };
        string?[] shortRow = ["abc", null, "<x/>"];
        string[] sqlTypes = ["nvarchar", "varchar", "xml"];
        Assert.Same(shortRow, limits.ApplyRowLimits(shortRow, sqlTypes));

        var longXml = new string('a', (1 * 1024 * 1024) + 10);
        var limitedRow = limits.ApplyRowLimits(["123456789", null, longXml], sqlTypes);
        Assert.Equal("12345", limitedRow[0]);
        Assert.Null(limitedRow[1]);
        Assert.Equal(1 * 1024 * 1024, limitedRow[2]!.Length);

        var unlimitedXml = limits with { MaxXmlSize = GridXmlSize.Unlimited };
        Assert.Equal(longXml.Length, unlimitedXml.TruncateValue(longXml, "xml")!.Length);
    }

    [Fact]
    public void QE008_7_ResetResultsPagesRestoresOnlyTargetPage()
    {
        var defaults = new QueryExecutionOptions
        {
            Grid = new QueryGridResultOptions
            {
                IncludeQuery = true,
                RetainLineBreaksOnCopyOrSave = true,
                DisplayJsonAsHyperlink = false,
                QuoteCsvStrings = false,
                MaxNonXmlCharacters = 120,
                MaxXmlSize = GridXmlSize.FiveMegabytes
            },
            Text = new QueryTextResultOptions
            {
                OutputFormat = QueryTextOutputFormat.TabDelimited,
                IncludeHeaders = false,
                ScrollAsReceived = false,
                DisplayStatusMessagesInSeparateTab = true,
                MaxCharsPerColumn = 512
            }
        };
        var edited = new QueryExecutionOptions
        {
            BatchSeparator = "RUN",
            Grid = new QueryGridResultOptions
            {
                IncludeQuery = false,
                RetainLineBreaksOnCopyOrSave = false,
                DisplayJsonAsHyperlink = true,
                QuoteCsvStrings = true,
                MaxNonXmlCharacters = 400,
                MaxXmlSize = GridXmlSize.Unlimited
            },
            Text = new QueryTextResultOptions
            {
                OutputFormat = QueryTextOutputFormat.CustomDelimiter,
                CustomDelimiter = ";",
                IncludeHeaders = true,
                ScrollAsReceived = true,
                DisplayStatusMessagesInSeparateTab = false,
                MaxCharsPerColumn = 64
            }
        };

        var resetGrid = edited.ResetResultsGridPage(defaults);
        Assert.Equal("RUN", resetGrid.BatchSeparator);
        Assert.Equal(defaults.Grid, resetGrid.Grid);
        Assert.Equal(edited.Text, resetGrid.Text);

        var resetText = edited.ResetResultsTextPage(defaults);
        Assert.Equal("RUN", resetText.BatchSeparator);
        Assert.Equal(edited.Grid, resetText.Grid);
        Assert.Equal(defaults.Text, resetText.Text);
    }

    [Fact]
    public void QE008_FromDefaultsReadsResultsGridAndTextAndEmitsNoSetSql()
    {
        var dir = Path.Combine(Path.GetTempPath(), "tsdm-query-results-options-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var paths = new AppPaths(dir, dir, dir, dir);
            var store = new SettingsStore(paths, _ => { });
            store.Set(SettingsStore.QueryResultsGridIncludeQuery, true);
            store.Set(SettingsStore.QueryResultsGridIncludeHeadersWhenDragging, true);
            store.Set(SettingsStore.GridExportRetainLineBreaks, true);
            store.Set(SettingsStore.QueryResultsGridDiscardResults, true);
            store.Set(SettingsStore.QueryResultsGridSeparateTab, true);
            store.Set(SettingsStore.QueryResultsGridSwitchToResultsTab, true);
            store.Set(SettingsStore.DisplayJsonAsHyperlink, false);
            store.Set(SettingsStore.GridExportQuoteCsv, false);
            store.Set(SettingsStore.QueryResultsGridMaxNonXmlCharacters, 2048);
            store.Set(SettingsStore.QueryResultsGridMaxXmlSize, GridXmlSize.FiveMegabytes);

            store.Set(SettingsStore.QueryResultsTextOutputFormat, QueryTextOutputFormat.CustomDelimiter);
            store.Set(SettingsStore.QueryResultsTextCustomDelimiter, "|");
            store.Set(SettingsStore.QueryResultsTextIncludeHeaders, false);
            store.Set(SettingsStore.QueryResultsTextIncludeQuery, true);
            store.Set(SettingsStore.ResultsToTextScrollAsReceived, false);
            store.Set(SettingsStore.QueryResultsTextRightAlignNumeric, true);
            store.Set(SettingsStore.QueryResultsTextDiscardResults, true);
            store.Set(SettingsStore.QueryResultsTextSeparateMessagesTab, true);
            store.Set(SettingsStore.QueryResultsTextSeparateTab, true);
            store.Set(SettingsStore.QueryResultsTextSwitchToResultsTab, true);
            store.Set(SettingsStore.ResultsToTextMaxCharsPerColumn, 1024);

            var snapshot = QueryExecutionOptions.FromDefaults(store);

            Assert.True(snapshot.Grid.IncludeQuery);
            Assert.True(snapshot.Grid.IncludeHeadersWhenDragging);
            Assert.True(snapshot.Grid.RetainLineBreaksOnCopyOrSave);
            Assert.True(snapshot.Grid.DiscardResultsAfterExecution);
            Assert.True(snapshot.Grid.DisplayResultsInSeparateTab);
            Assert.True(snapshot.Grid.SwitchToResultsTabAfterExecution);
            Assert.False(snapshot.Grid.DisplayJsonAsHyperlink);
            Assert.False(snapshot.Grid.QuoteCsvStrings);
            Assert.Equal(2048, snapshot.Grid.MaxNonXmlCharacters);
            Assert.Equal(GridXmlSize.FiveMegabytes, snapshot.Grid.MaxXmlSize);

            Assert.Equal(QueryTextOutputFormat.CustomDelimiter, snapshot.Text.OutputFormat);
            Assert.Equal("|", snapshot.Text.CustomDelimiter);
            Assert.False(snapshot.Text.IncludeHeaders);
            Assert.True(snapshot.Text.IncludeQuery);
            Assert.False(snapshot.Text.ScrollAsReceived);
            Assert.True(snapshot.Text.RightAlignNumeric);
            Assert.True(snapshot.Text.DiscardResultsAfterExecution);
            Assert.True(snapshot.Text.DisplayStatusMessagesInSeparateTab);
            Assert.True(snapshot.Text.DisplayResultsInSeparateTab);
            Assert.True(snapshot.Text.SwitchToResultsTabAfterExecution);
            Assert.Equal(1024, snapshot.Text.MaxCharsPerColumn);

            Assert.Empty(snapshot.BuildChangedSessionBatches(QueryExecutionOptions.Default));
        }
        finally
        {
            if (Directory.Exists(dir))
                Directory.Delete(dir, recursive: true);
        }
    }
}
