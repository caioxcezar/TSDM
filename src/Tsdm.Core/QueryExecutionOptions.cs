using System.Globalization;

namespace Tsdm.Core;

/// <summary>Transaction isolation level options for Query Options Execution ▸ Advanced (QE-008 §5 †).</summary>
public enum TransactionIsolationLevelOption
{
    ReadUncommitted,
    ReadCommitted,
    RepeatableRead,
    Serializable,
    Snapshot
}

/// <summary>Deadlock priority options for Query Options Execution ▸ Advanced (QE-008 §5 †).</summary>
public enum DeadlockPriorityOption
{
    Low,
    Normal
}

/// <summary>Per-editor Query Options state (QE-008). Captured from <see cref="SettingsStore"/>
/// defaults when an editor opens and edited independently per editor.</summary>
public sealed record QueryExecutionOptions
{
    public const int DefaultRowCount = 0;
    public const int MinimumRowCount = 0;
    public const int MaximumRowCount = int.MaxValue;

    public const int DefaultTextSize = 2147483647;
    public const int MinimumTextSize = 0;
    public const int MaximumTextSize = int.MaxValue;

    public const int DefaultExecutionTimeoutSeconds = 0;
    public const int MinimumExecutionTimeoutSeconds = 0;
    public const int MaximumExecutionTimeoutSeconds = int.MaxValue;

    public const string DefaultBatchSeparator = BatchSplitter.DefaultSeparator;
    public const bool DefaultCheckOpenTransactionsOnClose = true;

    public const bool DefaultSetNoCount = false;
    public const bool DefaultSetNoExec = false;
    public const bool DefaultSetParseOnly = false;
    public const bool DefaultSetConcatNullYieldsNull = true;
    public const bool DefaultSetXactAbort = false;
    public const bool DefaultSetArithAbort = true;
    public const bool DefaultSetShowplanText = false;
    public const bool DefaultSetStatisticsTime = false;
    public const bool DefaultSetStatisticsIo = false;
    public const TransactionIsolationLevelOption DefaultTransactionIsolationLevel = TransactionIsolationLevelOption.ReadCommitted;
    public const DeadlockPriorityOption DefaultDeadlockPriority = DeadlockPriorityOption.Normal;
    public const int DefaultLockTimeoutMilliseconds = -1;
    public const int MinimumLockTimeoutMilliseconds = -1;
    public const int MaximumLockTimeoutMilliseconds = int.MaxValue;
    public const int DefaultQueryGovernorCostLimit = 0;
    public const int MinimumQueryGovernorCostLimit = 0;
    public const int MaximumQueryGovernorCostLimit = int.MaxValue;
    public const bool DefaultSuppressProviderMessageHeaders = true;
    public const bool DefaultDisconnectAfterExecution = false;
    public const bool DefaultShowCompletionTime = true;
    public const bool DefaultSuppressUnsupportedSettingErrors = false;

    public const bool DefaultSetQuotedIdentifier = true;
    public const bool DefaultSetAnsiNullDfltOn = true;
    public const bool DefaultSetImplicitTransactions = false;
    public const bool DefaultSetCursorCloseOnCommit = false;
    public const bool DefaultSetAnsiPadding = true;
    public const bool DefaultSetAnsiWarnings = true;
    public const bool DefaultSetAnsiNulls = true;

    /// <summary>Supported isolation levels in display order (QE-008 §5 †).</summary>
    public static IReadOnlyList<TransactionIsolationLevelOption> TransactionIsolationLevels { get; } =
    [
        TransactionIsolationLevelOption.ReadUncommitted,
        TransactionIsolationLevelOption.ReadCommitted,
        TransactionIsolationLevelOption.RepeatableRead,
        TransactionIsolationLevelOption.Serializable,
        TransactionIsolationLevelOption.Snapshot
    ];

    /// <summary>Supported deadlock priorities in display order (QE-008 §5 †).</summary>
    public static IReadOnlyList<DeadlockPriorityOption> DeadlockPriorities { get; } =
    [
        DeadlockPriorityOption.Low,
        DeadlockPriorityOption.Normal
    ];

    // Execution ▸ General
    public int RowCount { get; init; } = DefaultRowCount;
    public int TextSize { get; init; } = DefaultTextSize;
    public int ExecutionTimeoutSeconds { get; init; } = DefaultExecutionTimeoutSeconds;
    public string BatchSeparator { get; init; } = DefaultBatchSeparator;
    public bool CheckOpenTransactionsOnClose { get; init; } = DefaultCheckOpenTransactionsOnClose;

    // Execution ▸ Advanced
    public bool SetNoCount { get; init; } = DefaultSetNoCount;
    public bool SetNoExec { get; init; } = DefaultSetNoExec;
    public bool SetParseOnly { get; init; } = DefaultSetParseOnly;
    public bool SetConcatNullYieldsNull { get; init; } = DefaultSetConcatNullYieldsNull;
    public bool SetXactAbort { get; init; } = DefaultSetXactAbort;
    public bool SetArithAbort { get; init; } = DefaultSetArithAbort;
    public bool SetShowplanText { get; init; } = DefaultSetShowplanText;
    public bool SetStatisticsTime { get; init; } = DefaultSetStatisticsTime;
    public bool SetStatisticsIo { get; init; } = DefaultSetStatisticsIo;
    public TransactionIsolationLevelOption TransactionIsolationLevel { get; init; } = DefaultTransactionIsolationLevel;
    public DeadlockPriorityOption DeadlockPriority { get; init; } = DefaultDeadlockPriority;
    public int LockTimeoutMilliseconds { get; init; } = DefaultLockTimeoutMilliseconds;
    public int QueryGovernorCostLimit { get; init; } = DefaultQueryGovernorCostLimit;
    public bool SuppressProviderMessageHeaders { get; init; } = DefaultSuppressProviderMessageHeaders;
    public bool DisconnectAfterExecution { get; init; } = DefaultDisconnectAfterExecution;
    public bool ShowCompletionTime { get; init; } = DefaultShowCompletionTime;
    public bool SuppressUnsupportedSettingErrors { get; init; } = DefaultSuppressUnsupportedSettingErrors;

    // Execution ▸ ANSI
    public bool SetQuotedIdentifier { get; init; } = DefaultSetQuotedIdentifier;
    public bool SetAnsiNullDfltOn { get; init; } = DefaultSetAnsiNullDfltOn;
    public bool SetImplicitTransactions { get; init; } = DefaultSetImplicitTransactions;
    public bool SetCursorCloseOnCommit { get; init; } = DefaultSetCursorCloseOnCommit;
    public bool SetAnsiPadding { get; init; } = DefaultSetAnsiPadding;
    public bool SetAnsiWarnings { get; init; } = DefaultSetAnsiWarnings;
    public bool SetAnsiNulls { get; init; } = DefaultSetAnsiNulls;

    // Results ▸ Grid / Text
    public QueryGridResultOptions Grid { get; init; } = QueryGridResultOptions.Default;
    public QueryTextResultOptions Text { get; init; } = QueryTextResultOptions.Default;

    // Results ▸ Multiserver
    public QueryMultiserverResultOptions Multiserver { get; init; } = QueryMultiserverResultOptions.Default;

    public static QueryExecutionOptions Default { get; } = new();

    /// <summary>Tri-state value for the <c>SET ANSI_DEFAULTS</c> master check box:
    /// <see langword="true"/> when all seven ANSI options are on, <see langword="false"/> when
    /// all seven are off, and <see langword="null"/> when mixed (QE-008 §5).</summary>
    public bool? AnsiDefaultsState
    {
        get
        {
            var allOn = SetQuotedIdentifier && SetAnsiNullDfltOn && SetImplicitTransactions &&
                SetCursorCloseOnCommit && SetAnsiPadding && SetAnsiWarnings && SetAnsiNulls;
            if (allOn)
                return true;
            var allOff = !SetQuotedIdentifier && !SetAnsiNullDfltOn && !SetImplicitTransactions &&
                !SetCursorCloseOnCommit && !SetAnsiPadding && !SetAnsiWarnings && !SetAnsiNulls;
            return allOff ? false : null;
        }
    }

    /// <summary>Returns a copy with all seven ANSI options set to <paramref name="enabled"/>.</summary>
    public QueryExecutionOptions WithAnsiDefaults(bool enabled) => this with
    {
        SetQuotedIdentifier = enabled,
        SetAnsiNullDfltOn = enabled,
        SetImplicitTransactions = enabled,
        SetCursorCloseOnCommit = enabled,
        SetAnsiPadding = enabled,
        SetAnsiWarnings = enabled,
        SetAnsiNulls = enabled
    };

    /// <summary>Snapshots the current Tools ▸ Options defaults for a newly opened query editor
    /// (QE-008 §7 rule 1).</summary>
    public static QueryExecutionOptions FromDefaults(SettingsStore? settings)
    {
        if (settings is null)
            return Default;

        return Normalize(new QueryExecutionOptions
        {
            RowCount = settings.Get(SettingsStore.QueryExecutionRowCount),
            TextSize = settings.Get(SettingsStore.QueryExecutionTextSize),
            ExecutionTimeoutSeconds = settings.Get(SettingsStore.QueryExecutionTimeoutSeconds),
            BatchSeparator = settings.Get(SettingsStore.QueryExecutionBatchSeparator),
            CheckOpenTransactionsOnClose = settings.Get(SettingsStore.CheckOpenTransactionsOnClose),
            SuppressProviderMessageHeaders = settings.Get(SettingsStore.SuppressProviderMessageHeaders),
            ShowCompletionTime = settings.Get(SettingsStore.ShowCompletionTime),
            SetNoCount = settings.Get(SettingsStore.QuerySetNoCount),
            SetNoExec = settings.Get(SettingsStore.QuerySetNoExec),
            SetParseOnly = settings.Get(SettingsStore.QuerySetParseOnly),
            SetConcatNullYieldsNull = settings.Get(SettingsStore.QuerySetConcatNullYieldsNull),
            SetXactAbort = settings.Get(SettingsStore.QuerySetXactAbort),
            SetArithAbort = settings.Get(SettingsStore.QuerySetArithAbort),
            SetShowplanText = settings.Get(SettingsStore.QuerySetShowplanText),
            SetStatisticsTime = settings.Get(SettingsStore.QuerySetStatisticsTime),
            SetStatisticsIo = settings.Get(SettingsStore.QuerySetStatisticsIo),
            TransactionIsolationLevel = settings.Get(SettingsStore.QueryTransactionIsolationLevel),
            DeadlockPriority = settings.Get(SettingsStore.QueryDeadlockPriority),
            LockTimeoutMilliseconds = settings.Get(SettingsStore.QueryLockTimeoutMilliseconds),
            QueryGovernorCostLimit = settings.Get(SettingsStore.QueryGovernorCostLimit),
            DisconnectAfterExecution = settings.Get(SettingsStore.QueryDisconnectAfterExecution),
            SuppressUnsupportedSettingErrors = settings.Get(SettingsStore.QuerySuppressUnsupportedSettingErrors),
            SetQuotedIdentifier = settings.Get(SettingsStore.QuerySetQuotedIdentifier),
            SetAnsiNullDfltOn = settings.Get(SettingsStore.QuerySetAnsiNullDfltOn),
            SetImplicitTransactions = settings.Get(SettingsStore.QuerySetImplicitTransactions),
            SetCursorCloseOnCommit = settings.Get(SettingsStore.QuerySetCursorCloseOnCommit),
            SetAnsiPadding = settings.Get(SettingsStore.QuerySetAnsiPadding),
            SetAnsiWarnings = settings.Get(SettingsStore.QuerySetAnsiWarnings),
            SetAnsiNulls = settings.Get(SettingsStore.QuerySetAnsiNulls),
            Grid = QueryGridResultOptions.FromDefaults(settings),
            Text = QueryTextResultOptions.FromDefaults(settings),
            Multiserver = QueryMultiserverResultOptions.FromDefaults(settings)
        });
    }

    /// <summary>Clamps numeric settings to their valid ranges and falls back to defaults for invalid
    /// enum or batch-separator values (QE-008 §7 rule 4).</summary>
    public static QueryExecutionOptions Normalize(QueryExecutionOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var separator = ValidateBatchSeparator(options.BatchSeparator) is null
            ? options.BatchSeparator
            : DefaultBatchSeparator;
        var isolation = Enum.IsDefined(options.TransactionIsolationLevel)
            ? options.TransactionIsolationLevel
            : DefaultTransactionIsolationLevel;
        var deadlockPriority = Enum.IsDefined(options.DeadlockPriority)
            ? options.DeadlockPriority
            : DefaultDeadlockPriority;
        return options with
        {
            RowCount = Math.Clamp(options.RowCount, MinimumRowCount, MaximumRowCount),
            TextSize = Math.Clamp(options.TextSize, MinimumTextSize, MaximumTextSize),
            ExecutionTimeoutSeconds = Math.Clamp(options.ExecutionTimeoutSeconds, MinimumExecutionTimeoutSeconds, MaximumExecutionTimeoutSeconds),
            BatchSeparator = separator,
            TransactionIsolationLevel = isolation,
            DeadlockPriority = deadlockPriority,
            LockTimeoutMilliseconds = Math.Clamp(options.LockTimeoutMilliseconds, MinimumLockTimeoutMilliseconds, MaximumLockTimeoutMilliseconds),
            QueryGovernorCostLimit = Math.Clamp(options.QueryGovernorCostLimit, MinimumQueryGovernorCostLimit, MaximumQueryGovernorCostLimit),
            Grid = QueryGridResultOptions.Normalize(options.Grid ?? QueryGridResultOptions.Default),
            Text = QueryTextResultOptions.Normalize(options.Text ?? QueryTextResultOptions.Default),
            Multiserver = options.Multiserver ?? QueryMultiserverResultOptions.Default
        };
    }

    /// <summary>Validates a batch separator value (QE-008 §5, §7 rule 4).
    /// Returns a localization key on failure, or <see langword="null"/> when valid.</summary>
    public static string? ValidateBatchSeparator(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return "QueryOptionsBatchSeparatorEmpty";
        if (value.Any(char.IsWhiteSpace))
            return "QueryOptionsBatchSeparatorSpaces";
        return null;
    }

    public static string FormatIsolationLevel(TransactionIsolationLevelOption level) => level switch
    {
        TransactionIsolationLevelOption.ReadUncommitted => "READ UNCOMMITTED",
        TransactionIsolationLevelOption.ReadCommitted => "READ COMMITTED",
        TransactionIsolationLevelOption.RepeatableRead => "REPEATABLE READ",
        TransactionIsolationLevelOption.Serializable => "SERIALIZABLE",
        TransactionIsolationLevelOption.Snapshot => "SNAPSHOT",
        _ => "READ COMMITTED"
    };

    public static string FormatDeadlockPriority(DeadlockPriorityOption priority) => priority switch
    {
        DeadlockPriorityOption.Low => "LOW",
        DeadlockPriorityOption.Normal => "NORMAL",
        _ => "NORMAL"
    };

    /// <summary>Resets only the Execution ▸ General page settings to <paramref name="defaults"/>
    /// (QE-008 §7 rule 3).</summary>
    public QueryExecutionOptions ResetGeneralPage(QueryExecutionOptions defaults)
    {
        ArgumentNullException.ThrowIfNull(defaults);
        var normalized = Normalize(defaults);
        return this with
        {
            RowCount = normalized.RowCount,
            TextSize = normalized.TextSize,
            ExecutionTimeoutSeconds = normalized.ExecutionTimeoutSeconds,
            BatchSeparator = normalized.BatchSeparator,
            CheckOpenTransactionsOnClose = normalized.CheckOpenTransactionsOnClose
        };
    }

    /// <summary>Resets only the Execution ▸ Advanced page settings to <paramref name="defaults"/>
    /// (QE-008 §7 rule 3).</summary>
    public QueryExecutionOptions ResetAdvancedPage(QueryExecutionOptions defaults)
    {
        ArgumentNullException.ThrowIfNull(defaults);
        var normalized = Normalize(defaults);
        return this with
        {
            SetNoCount = normalized.SetNoCount,
            SetNoExec = normalized.SetNoExec,
            SetParseOnly = normalized.SetParseOnly,
            SetConcatNullYieldsNull = normalized.SetConcatNullYieldsNull,
            SetXactAbort = normalized.SetXactAbort,
            SetArithAbort = normalized.SetArithAbort,
            SetShowplanText = normalized.SetShowplanText,
            SetStatisticsTime = normalized.SetStatisticsTime,
            SetStatisticsIo = normalized.SetStatisticsIo,
            TransactionIsolationLevel = normalized.TransactionIsolationLevel,
            DeadlockPriority = normalized.DeadlockPriority,
            LockTimeoutMilliseconds = normalized.LockTimeoutMilliseconds,
            QueryGovernorCostLimit = normalized.QueryGovernorCostLimit,
            SuppressProviderMessageHeaders = normalized.SuppressProviderMessageHeaders,
            DisconnectAfterExecution = normalized.DisconnectAfterExecution,
            ShowCompletionTime = normalized.ShowCompletionTime,
            SuppressUnsupportedSettingErrors = normalized.SuppressUnsupportedSettingErrors
        };
    }

    /// <summary>Resets only the Execution ▸ ANSI page settings to <paramref name="defaults"/>
    /// (QE-008 §7 rule 3).</summary>
    public QueryExecutionOptions ResetAnsiPage(QueryExecutionOptions defaults)
    {
        ArgumentNullException.ThrowIfNull(defaults);
        var normalized = Normalize(defaults);
        return this with
        {
            SetQuotedIdentifier = normalized.SetQuotedIdentifier,
            SetAnsiNullDfltOn = normalized.SetAnsiNullDfltOn,
            SetImplicitTransactions = normalized.SetImplicitTransactions,
            SetCursorCloseOnCommit = normalized.SetCursorCloseOnCommit,
            SetAnsiPadding = normalized.SetAnsiPadding,
            SetAnsiWarnings = normalized.SetAnsiWarnings,
            SetAnsiNulls = normalized.SetAnsiNulls
        };
    }

    /// <summary>Resets only the Results ▸ Grid page settings to <paramref name="defaults"/>
    /// (QE-008 §7 rule 3).</summary>
    public QueryExecutionOptions ResetResultsGridPage(QueryExecutionOptions defaults)
    {
        ArgumentNullException.ThrowIfNull(defaults);
        var normalized = Normalize(defaults);
        return this with { Grid = normalized.Grid };
    }

    /// <summary>Resets only the Results ▸ Text page settings to <paramref name="defaults"/>
    /// (QE-008 §7 rule 3).</summary>
    public QueryExecutionOptions ResetResultsTextPage(QueryExecutionOptions defaults)
    {
        ArgumentNullException.ThrowIfNull(defaults);
        var normalized = Normalize(defaults);
        return this with { Text = normalized.Text };
    }

    /// <summary>Builds the full session SET batches applied on connect, change connection, or reconnect
    /// (QE-008 §7 rule 8, §9). <c>SET SHOWPLAN_TEXT ON</c> is emitted in its own batch because SQL Server
    /// requires it to be the sole statement in the batch.</summary>
    public IReadOnlyList<string> BuildFullSessionBatches()
    {
        var n = Normalize(this);
        List<string> statements =
        [
            string.Create(CultureInfo.InvariantCulture, $"SET ROWCOUNT {n.RowCount};"),
            string.Create(CultureInfo.InvariantCulture, $"SET TEXTSIZE {n.TextSize};"),
            SetOnOff("NOCOUNT", n.SetNoCount),
            SetOnOff("CONCAT_NULL_YIELDS_NULL", n.SetConcatNullYieldsNull),
            SetOnOff("ARITHABORT", n.SetArithAbort),
            string.Create(CultureInfo.InvariantCulture, $"SET LOCK_TIMEOUT {n.LockTimeoutMilliseconds};"),
            string.Create(CultureInfo.InvariantCulture, $"SET QUERY_GOVERNOR_COST_LIMIT {n.QueryGovernorCostLimit};"),
            $"SET DEADLOCK_PRIORITY {FormatDeadlockPriority(n.DeadlockPriority)};",
            $"SET TRANSACTION ISOLATION LEVEL {FormatIsolationLevel(n.TransactionIsolationLevel)};",
            SetOnOff("ANSI_NULLS", n.SetAnsiNulls),
            SetOnOff("ANSI_NULL_DFLT_ON", n.SetAnsiNullDfltOn),
            SetOnOff("ANSI_PADDING", n.SetAnsiPadding),
            SetOnOff("ANSI_WARNINGS", n.SetAnsiWarnings),
            SetOnOff("CURSOR_CLOSE_ON_COMMIT", n.SetCursorCloseOnCommit),
            SetOnOff("IMPLICIT_TRANSACTIONS", n.SetImplicitTransactions),
            SetOnOff("QUOTED_IDENTIFIER", n.SetQuotedIdentifier),
            SetOnOff("XACT_ABORT", n.SetXactAbort)
        ];

        // QE-008 §9: STATISTICS TIME/IO, SHOWPLAN_TEXT, NOEXEC, PARSEONLY are sent only when on.
        if (n.SetStatisticsTime)
            statements.Add("SET STATISTICS TIME ON;");
        if (n.SetStatisticsIo)
            statements.Add("SET STATISTICS IO ON;");
        if (n.SetNoExec)
            statements.Add("SET NOEXEC ON;");
        if (n.SetParseOnly)
            statements.Add("SET PARSEONLY ON;");

        List<string> batches = [string.Join('\n', statements)];
        if (n.SetShowplanText)
            batches.Add("SET SHOWPLAN_TEXT ON;");
        return batches;
    }

    /// <summary>Builds the full session SET script applied on connect, change connection, or reconnect
    /// (QE-008 §7 rule 8, §9).</summary>
    public string BuildFullSessionSql() => string.Join('\n', BuildFullSessionBatches());

    /// <summary>Builds SET batches containing only the session options that changed relative to
    /// <paramref name="previous"/> (QE-008 §7 rule 2). Returns an empty list when no server-side
    /// SET option changed.</summary>
    public IReadOnlyList<string> BuildChangedSessionBatches(QueryExecutionOptions previous)
    {
        ArgumentNullException.ThrowIfNull(previous);
        var current = Normalize(this);
        var prior = Normalize(previous);

        List<string> regularChanges = [];
        if (current.RowCount != prior.RowCount)
            regularChanges.Add(string.Create(CultureInfo.InvariantCulture, $"SET ROWCOUNT {current.RowCount};"));
        if (current.TextSize != prior.TextSize)
            regularChanges.Add(string.Create(CultureInfo.InvariantCulture, $"SET TEXTSIZE {current.TextSize};"));
        if (current.SetNoCount != prior.SetNoCount)
            regularChanges.Add(SetOnOff("NOCOUNT", current.SetNoCount));
        if (current.SetConcatNullYieldsNull != prior.SetConcatNullYieldsNull)
            regularChanges.Add(SetOnOff("CONCAT_NULL_YIELDS_NULL", current.SetConcatNullYieldsNull));
        if (current.SetArithAbort != prior.SetArithAbort)
            regularChanges.Add(SetOnOff("ARITHABORT", current.SetArithAbort));
        if (current.LockTimeoutMilliseconds != prior.LockTimeoutMilliseconds)
            regularChanges.Add(string.Create(CultureInfo.InvariantCulture, $"SET LOCK_TIMEOUT {current.LockTimeoutMilliseconds};"));
        if (current.QueryGovernorCostLimit != prior.QueryGovernorCostLimit)
            regularChanges.Add(string.Create(CultureInfo.InvariantCulture, $"SET QUERY_GOVERNOR_COST_LIMIT {current.QueryGovernorCostLimit};"));
        if (current.DeadlockPriority != prior.DeadlockPriority)
            regularChanges.Add($"SET DEADLOCK_PRIORITY {FormatDeadlockPriority(current.DeadlockPriority)};");
        if (current.TransactionIsolationLevel != prior.TransactionIsolationLevel)
            regularChanges.Add($"SET TRANSACTION ISOLATION LEVEL {FormatIsolationLevel(current.TransactionIsolationLevel)};");
        if (current.SetAnsiNulls != prior.SetAnsiNulls)
            regularChanges.Add(SetOnOff("ANSI_NULLS", current.SetAnsiNulls));
        if (current.SetAnsiNullDfltOn != prior.SetAnsiNullDfltOn)
            regularChanges.Add(SetOnOff("ANSI_NULL_DFLT_ON", current.SetAnsiNullDfltOn));
        if (current.SetAnsiPadding != prior.SetAnsiPadding)
            regularChanges.Add(SetOnOff("ANSI_PADDING", current.SetAnsiPadding));
        if (current.SetAnsiWarnings != prior.SetAnsiWarnings)
            regularChanges.Add(SetOnOff("ANSI_WARNINGS", current.SetAnsiWarnings));
        if (current.SetCursorCloseOnCommit != prior.SetCursorCloseOnCommit)
            regularChanges.Add(SetOnOff("CURSOR_CLOSE_ON_COMMIT", current.SetCursorCloseOnCommit));
        if (current.SetImplicitTransactions != prior.SetImplicitTransactions)
            regularChanges.Add(SetOnOff("IMPLICIT_TRANSACTIONS", current.SetImplicitTransactions));
        if (current.SetQuotedIdentifier != prior.SetQuotedIdentifier)
            regularChanges.Add(SetOnOff("QUOTED_IDENTIFIER", current.SetQuotedIdentifier));
        if (current.SetXactAbort != prior.SetXactAbort)
            regularChanges.Add(SetOnOff("XACT_ABORT", current.SetXactAbort));
        if (current.SetStatisticsTime != prior.SetStatisticsTime)
            regularChanges.Add(SetOnOff("STATISTICS TIME", current.SetStatisticsTime));
        if (current.SetStatisticsIo != prior.SetStatisticsIo)
            regularChanges.Add(SetOnOff("STATISTICS IO", current.SetStatisticsIo));

        var noExecChanged = current.SetNoExec != prior.SetNoExec;
        var parseOnlyChanged = current.SetParseOnly != prior.SetParseOnly;
        var showplanChanged = current.SetShowplanText != prior.SetShowplanText;
        var hasNonShowplanWork = regularChanges.Count > 0 || noExecChanged || parseOnlyChanged;

        if (!hasNonShowplanWork && !showplanChanged)
            return [];

        List<string> batches = [];
        var turnedShowplanOff = false;
        if (prior.SetShowplanText && (!current.SetShowplanText || hasNonShowplanWork))
        {
            batches.Add("SET SHOWPLAN_TEXT OFF;");
            turnedShowplanOff = true;
        }

        if (hasNonShowplanWork)
        {
            List<string> statements = [];
            var turnedParseOnlyOff = false;
            var turnedNoExecOff = false;

            if (prior.SetParseOnly && (!current.SetParseOnly || regularChanges.Count > 0 || noExecChanged))
            {
                statements.Add("SET PARSEONLY OFF;");
                turnedParseOnlyOff = true;
            }
            if (prior.SetNoExec && (!current.SetNoExec || regularChanges.Count > 0))
            {
                statements.Add("SET NOEXEC OFF;");
                turnedNoExecOff = true;
            }

            statements.AddRange(regularChanges);

            if (current.SetNoExec && (!prior.SetNoExec || turnedNoExecOff))
                statements.Add("SET NOEXEC ON;");
            if (current.SetParseOnly && (!prior.SetParseOnly || turnedParseOnlyOff))
                statements.Add("SET PARSEONLY ON;");

            if (statements.Count > 0)
                batches.Add(string.Join('\n', statements));
        }

        if (current.SetShowplanText && (!prior.SetShowplanText || turnedShowplanOff))
            batches.Add("SET SHOWPLAN_TEXT ON;");

        return batches;
    }

    /// <summary>Builds a SET batch containing only the session options that changed relative to
    /// <paramref name="previous"/> (QE-008 §7 rule 2). Returns an empty string when no server-side
    /// SET option changed.</summary>
    public string BuildChangedSessionSql(QueryExecutionOptions previous) =>
        string.Join('\n', BuildChangedSessionBatches(previous));

    private static string SetOnOff(string optionName, bool enabled) =>
        enabled ? $"SET {optionName} ON;" : $"SET {optionName} OFF;";
}
