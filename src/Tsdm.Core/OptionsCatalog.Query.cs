using static Tsdm.Core.OptionsSettingDescriptor;

namespace Tsdm.Core;

public static partial class OptionsCatalog
{
    private static OptionsCategory BuildQueryExecutionCategory() =>
        new("queryExecution", "OptionsGroupQueryExecution",
        [
            new OptionsCategory("queryExecution.general", "OptionsPageGeneral", settings:
            [
                Integer(SettingsStore.QueryExecutionRowCount, "OptionsQueryRowCount",
                    QueryExecutionOptions.MinimumRowCount, QueryExecutionOptions.MaximumRowCount, "QueryOptionsRowCountCaption"),
                Integer(SettingsStore.QueryExecutionTextSize, "OptionsQueryTextSize",
                    QueryExecutionOptions.MinimumTextSize, QueryExecutionOptions.MaximumTextSize, "QueryOptionsTextSizeCaption"),
                Integer(SettingsStore.QueryExecutionTimeoutSeconds, "OptionsQueryTimeout",
                    QueryExecutionOptions.MinimumExecutionTimeoutSeconds, QueryExecutionOptions.MaximumExecutionTimeoutSeconds,
                    "QueryOptionsExecutionTimeoutCaption"),
                Text(SettingsStore.QueryExecutionBatchSeparator, "OptionsQueryBatchSeparator", "QueryOptionsBatchSeparatorCaption",
                    validate: QueryExecutionOptions.ValidateBatchSeparator),
                Boolean(SettingsStore.QueryOpenSqlCmdMode, "OptionsQueryOpenSqlCmdMode"),
                Boolean(SettingsStore.QueryIncludeActualExecutionPlan, "OptionsQueryIncludeActualExecutionPlan"),
                Boolean(SettingsStore.QueryIncludeClientStatistics, "OptionsQueryIncludeClientStatistics"),
                Boolean(SettingsStore.QueryIncludeLiveQueryStatistics, "OptionsQueryIncludeLiveQueryStatistics"),
                Boolean(SettingsStore.PromptToSaveUnsavedQueries, "OptionsQueryPromptToSave"),
                Boolean(SettingsStore.CheckOpenTransactionsOnClose, "QueryOptionsCheckOpenTransactions")
            ]),
            new OptionsCategory("queryExecution.advanced", "OptionsPageAdvanced", settings:
            [
                Boolean(SettingsStore.QuerySetNoCount, "QueryOptionsSetNoCount"),
                Boolean(SettingsStore.QuerySetNoExec, "QueryOptionsSetNoExec"),
                Boolean(SettingsStore.QuerySetParseOnly, "QueryOptionsSetParseOnly"),
                Boolean(SettingsStore.QuerySetConcatNullYieldsNull, "QueryOptionsSetConcatNullYieldsNull"),
                Boolean(SettingsStore.QuerySetXactAbort, "OptionsQuerySetXactAbort"),
                Boolean(SettingsStore.QuerySetArithAbort, "QueryOptionsSetArithAbort"),
                Boolean(SettingsStore.QuerySetShowplanText, "QueryOptionsSetShowplanText"),
                Boolean(SettingsStore.QuerySetStatisticsTime, "QueryOptionsSetStatisticsTime"),
                Boolean(SettingsStore.QuerySetStatisticsIo, "QueryOptionsSetStatisticsIo"),
                Choice(SettingsStore.QueryTransactionIsolationLevel, "OptionsQueryIsolationLevel",
                    QueryExecutionOptions.TransactionIsolationLevels.Select(level =>
                        new OptionsChoiceOption(level.ToString(), null)
                        {
                            DisplayValue = QueryExecutionOptions.FormatIsolationLevel(level)
                        }).ToArray()),
                Choice(SettingsStore.QueryDeadlockPriority, "OptionsQueryDeadlockPriority",
                    QueryExecutionOptions.DeadlockPriorities.Select(priority =>
                        new OptionsChoiceOption(priority.ToString(), null)
                        {
                            DisplayValue = QueryExecutionOptions.FormatDeadlockPriority(priority)
                        }).ToArray()),
                Integer(SettingsStore.QueryLockTimeoutMilliseconds, "OptionsQueryLockTimeout",
                    QueryExecutionOptions.MinimumLockTimeoutMilliseconds, QueryExecutionOptions.MaximumLockTimeoutMilliseconds,
                    "OptionsQueryLockTimeoutDescription"),
                Integer(SettingsStore.QueryGovernorCostLimit, "OptionsQueryGovernorCostLimit",
                    QueryExecutionOptions.MinimumQueryGovernorCostLimit, QueryExecutionOptions.MaximumQueryGovernorCostLimit),
                Boolean(SettingsStore.SuppressProviderMessageHeaders, "OptionsSettingSuppressProviderHeaders",
                    "OptionsSettingSuppressProviderHeadersDescription"),
                Boolean(SettingsStore.QueryDisconnectAfterExecution, "QueryOptionsDisconnectAfterExecution"),
                Boolean(SettingsStore.ShowCompletionTime, "OptionsSettingShowCompletionTime",
                    "OptionsSettingShowCompletionTimeDescription"),
                Boolean(SettingsStore.QuerySuppressUnsupportedSettingErrors, "QueryOptionsSuppressUnsupportedSettingErrors"),
                Boolean(new Setting<bool>("queryExecution.advanced.enableAlwaysEncryptedParameterization", false),
                    "QueryOptionsEnableAlwaysEncryptedParameterization", isEnabled: _ => false)
            ]),
            new OptionsCategory("queryExecution.ansi", "OptionsPageAnsi", settings:
            [
                BooleanGroup("queryExecution.ansi.defaults", "OptionsQueryAnsiDefaults",
                [
                    SettingsStore.QuerySetQuotedIdentifier,
                    SettingsStore.QuerySetAnsiNullDfltOn,
                    SettingsStore.QuerySetImplicitTransactions,
                    SettingsStore.QuerySetCursorCloseOnCommit,
                    SettingsStore.QuerySetAnsiPadding,
                    SettingsStore.QuerySetAnsiWarnings,
                    SettingsStore.QuerySetAnsiNulls
                ]),
                Boolean(SettingsStore.QuerySetQuotedIdentifier, "OptionsQueryQuotedIdentifier", isIndented: true),
                Boolean(SettingsStore.QuerySetAnsiNullDfltOn, "QueryOptionsSetAnsiNullDfltOn", isIndented: true),
                Boolean(SettingsStore.QuerySetImplicitTransactions, "QueryOptionsSetImplicitTransactions", isIndented: true),
                Boolean(SettingsStore.QuerySetCursorCloseOnCommit, "QueryOptionsSetCursorCloseOnCommit", isIndented: true),
                Boolean(SettingsStore.QuerySetAnsiPadding, "QueryOptionsSetAnsiPadding", isIndented: true),
                Boolean(SettingsStore.QuerySetAnsiWarnings, "QueryOptionsSetAnsiWarnings", isIndented: true),
                Boolean(SettingsStore.QuerySetAnsiNulls, "QueryOptionsSetAnsiNulls", isIndented: true)
            ])
        ]);

    private static OptionsCategory BuildQueryResultsCategory() =>
        new("queryResults", "OptionsGroupQueryResults",
        [
            new OptionsCategory("queryResults.general", "OptionsPageGeneral", settings:
            [
                Choice(SettingsStore.QueryResultsDestination, "OptionsQueryResultsDestination",
                [
                    new(nameof(ResultDestination.Grid), "OptionsQueryResultsDestinationGrid"),
                    new(nameof(ResultDestination.Text), "OptionsQueryResultsDestinationText"),
                    new(nameof(ResultDestination.File), "OptionsQueryResultsDestinationFile")
                ], "OptionsQueryResultsDestinationDescription"),
                Text(SettingsStore.QueryResultsDirectory, "OptionsQueryResultsDirectory", "OptionsQueryResultsDirectoryDescription",
                    validate: path => path.Length == 0 || Path.IsPathFullyQualified(path) ? null : "OptionsQueryResultsDirectoryInvalid",
                    browseForDirectory: true)
            ]),
            new OptionsCategory("queryResults.grid", "OptionsPageResultsToGrid", settings:
            [
                Boolean(SettingsStore.QueryResultsGridIncludeQuery, "OptionsQueryResultsIncludeQuery"),
                Boolean(SettingsStore.QueryResultsGridIncludeHeadersWhenDragging, "OptionsQueryGridIncludeHeadersWhenDragging"),
                Boolean(SettingsStore.GridExportIncludeHeaders, "OptionsQueryGridIncludeHeadersWhenSaving"),
                Boolean(SettingsStore.GridExportRetainLineBreaks, "OptionsQueryGridRetainLineBreaks"),
                Boolean(SettingsStore.QueryResultsGridDiscardResults, "OptionsQueryGridDiscardResults"),
                Boolean(SettingsStore.QueryResultsGridSeparateTab, "OptionsQueryResultsSeparateTab"),
                Boolean(SettingsStore.QueryResultsGridSwitchToResultsTab, "OptionsQueryResultsSwitchToTab",
                    isIndented: true, isEnabled: store => store.Get(SettingsStore.QueryResultsGridSeparateTab)),
                Boolean(SettingsStore.DisplayJsonAsHyperlink, "OptionsSettingDisplayJsonAsHyperlink",
                    "OptionsSettingDisplayJsonAsHyperlinkDescription"),
                Boolean(SettingsStore.GridExportQuoteCsv, "QueryOptionsGridQuoteCsv"),
                Integer(SettingsStore.QueryResultsGridMaxNonXmlCharacters, "OptionsQueryGridMaxNonXmlCharacters",
                    QueryGridResultOptions.MinimumMaxNonXmlCharacters, QueryGridResultOptions.MaximumMaxNonXmlCharacters),
                Choice(SettingsStore.QueryResultsGridMaxXmlSize, "OptionsQueryGridMaxXmlSize",
                [
                    new(nameof(GridXmlSize.OneMegabyte), "OptionsQueryGridXmlOneMegabyte"),
                    new(nameof(GridXmlSize.TwoMegabytes), "OptionsQueryGridXmlTwoMegabytes"),
                    new(nameof(GridXmlSize.FiveMegabytes), "OptionsQueryGridXmlFiveMegabytes"),
                    new(nameof(GridXmlSize.Unlimited), "OptionsQueryGridXmlUnlimited")
                ])
            ]),
            new OptionsCategory("queryResults.text", "OptionsPageResultsToText", settings:
            [
                Choice(SettingsStore.QueryResultsTextOutputFormat, "OptionsQueryTextOutputFormat",
                [
                    new(nameof(QueryTextOutputFormat.ColumnAligned), "OptionsQueryTextColumnAligned"),
                    new(nameof(QueryTextOutputFormat.CommaDelimited), "OptionsQueryTextCommaDelimited"),
                    new(nameof(QueryTextOutputFormat.TabDelimited), "OptionsQueryTextTabDelimited"),
                    new(nameof(QueryTextOutputFormat.SpaceDelimited), "OptionsQueryTextSpaceDelimited"),
                    new(nameof(QueryTextOutputFormat.CustomDelimiter), "OptionsQueryTextCustomDelimiter")
                ]),
                Text(SettingsStore.QueryResultsTextCustomDelimiter, "OptionsQueryTextCustomDelimiter", isIndented: true,
                    isEnabled: store => store.Get(SettingsStore.QueryResultsTextOutputFormat) == QueryTextOutputFormat.CustomDelimiter,
                    validate: text => text.Length <= 1 ? null : "OptionsQueryTextCustomDelimiterInvalid"),
                Boolean(SettingsStore.QueryResultsTextRightAlignNumeric, "OptionsQueryTextRightAlignNumeric", isIndented: true),
                Boolean(SettingsStore.QueryResultsTextIncludeHeaders, "OptionsQueryTextIncludeHeaders"),
                Boolean(SettingsStore.QueryResultsTextIncludeQuery, "OptionsQueryResultsIncludeQuery"),
                Boolean(SettingsStore.ResultsToTextScrollAsReceived, "OptionsSettingTextScrollAsReceived"),
                Boolean(SettingsStore.QueryResultsTextDiscardResults, "OptionsQueryTextDiscardResults"),
                Boolean(SettingsStore.QueryResultsTextSeparateMessagesTab, "OptionsQueryTextSeparateMessagesTab"),
                Boolean(SettingsStore.QueryResultsTextSeparateTab, "OptionsQueryResultsSeparateTab"),
                Boolean(SettingsStore.QueryResultsTextSwitchToResultsTab, "OptionsQueryResultsSwitchToTab",
                    isIndented: true, isEnabled: store => store.Get(SettingsStore.QueryResultsTextSeparateTab)),
                Integer(SettingsStore.ResultsToTextMaxCharsPerColumn, "OptionsSettingTextMaxCharsPerColumn",
                    TextResultFormatter.MinimumMaxCharsPerColumn, TextResultFormatter.MaximumMaxCharsPerColumn)
            ]),
            new OptionsCategory("queryResults.multiserver", "OptionsPageMultiserverResults", settings:
            [
                Boolean(SettingsStore.QueryResultsMultiserverAddLoginName, "OptionsQueryMultiserverAddLoginName",
                    "OptionsQueryMultiserverAddLoginNameDescription"),
                Boolean(SettingsStore.QueryResultsMultiserverAddServerName, "OptionsQueryMultiserverAddServerName",
                    "OptionsQueryMultiserverAddServerNameDescription"),
                Boolean(SettingsStore.QueryResultsMultiserverMergeResults, "OptionsQueryMultiserverMergeResults",
                    "OptionsQueryMultiserverMergeResultsDescription")
            ])
        ]);
}
