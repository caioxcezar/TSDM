using System.Globalization;

namespace Tsdm.Core;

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

    public int RowCount { get; init; } = DefaultRowCount;
    public int TextSize { get; init; } = DefaultTextSize;
    public int ExecutionTimeoutSeconds { get; init; } = DefaultExecutionTimeoutSeconds;
    public string BatchSeparator { get; init; } = DefaultBatchSeparator;
    public bool CheckOpenTransactionsOnClose { get; init; } = DefaultCheckOpenTransactionsOnClose;

    public static QueryExecutionOptions Default { get; } = new();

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
            CheckOpenTransactionsOnClose = settings.Get(SettingsStore.CheckOpenTransactionsOnClose)
        });
    }

    /// <summary>Clamps numeric settings to their valid ranges and falls back to the default
    /// batch separator when invalid (QE-008 §7 rule 4).</summary>
    public static QueryExecutionOptions Normalize(QueryExecutionOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var separator = ValidateBatchSeparator(options.BatchSeparator) is null
            ? options.BatchSeparator
            : DefaultBatchSeparator;
        return options with
        {
            RowCount = Math.Clamp(options.RowCount, MinimumRowCount, MaximumRowCount),
            TextSize = Math.Clamp(options.TextSize, MinimumTextSize, MaximumTextSize),
            ExecutionTimeoutSeconds = Math.Clamp(options.ExecutionTimeoutSeconds, MinimumExecutionTimeoutSeconds, MaximumExecutionTimeoutSeconds),
            BatchSeparator = separator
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

    /// <summary>Builds the full session SET batch applied on connect, change connection, or reconnect
    /// (QE-008 §7 rule 8, §9).</summary>
    public string BuildFullSessionSql()
    {
        var normalized = Normalize(this);
        return string.Create(CultureInfo.InvariantCulture,
            $"SET ROWCOUNT {normalized.RowCount};\nSET TEXTSIZE {normalized.TextSize};");
    }

    /// <summary>Builds a SET batch containing only the session options that changed relative to
    /// <paramref name="previous"/> (QE-008 §7 rule 2). Returns an empty string when no server-side
    /// SET option changed.</summary>
    public string BuildChangedSessionSql(QueryExecutionOptions previous)
    {
        ArgumentNullException.ThrowIfNull(previous);
        var current = Normalize(this);
        var prior = Normalize(previous);
        List<string> statements = [];
        if (current.RowCount != prior.RowCount)
            statements.Add(string.Create(CultureInfo.InvariantCulture, $"SET ROWCOUNT {current.RowCount};"));
        if (current.TextSize != prior.TextSize)
            statements.Add(string.Create(CultureInfo.InvariantCulture, $"SET TEXTSIZE {current.TextSize};"));
        return string.Join('\n', statements);
    }
}
