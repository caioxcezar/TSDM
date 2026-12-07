namespace Tsdm.Core;

/// <summary>Output formats available for Results to Text (QE-008 §5).</summary>
public enum QueryTextOutputFormat
{
    ColumnAligned,
    CommaDelimited,
    TabDelimited,
    SpaceDelimited,
    CustomDelimiter
}

/// <summary>XML character limits available for Results to Grid (QE-008 §5).</summary>
public enum GridXmlSize
{
    OneMegabyte,
    TwoMegabytes,
    FiveMegabytes,
    Unlimited
}

/// <summary>Per-editor Query Options ▸ Results ▸ Grid state (QE-008 §5). Snapshotted from
/// <see cref="SettingsStore"/> defaults when an editor opens and applied to subsequent query runs.</summary>
public sealed record QueryGridResultOptions
{
    public const bool DefaultIncludeQuery = false;
    public const bool DefaultIncludeHeadersWhenDragging = false;
    public const bool DefaultRetainLineBreaksOnCopyOrSave = false;
    public const bool DefaultDiscardResultsAfterExecution = false;
    public const bool DefaultDisplayResultsInSeparateTab = false;
    public const bool DefaultSwitchToResultsTabAfterExecution = false;
    public const bool DefaultDisplayJsonAsHyperlink = true;
    public const bool DefaultQuoteCsvStrings = true;
    public const int DefaultMaxNonXmlCharacters = 65535;
    public const int MinimumMaxNonXmlCharacters = 1;
    public const int MaximumMaxNonXmlCharacters = 65535;
    public const GridXmlSize DefaultMaxXmlSize = GridXmlSize.TwoMegabytes;

    /// <summary>Supported XML data retrieval limits in display order (QE-008 §5 †).</summary>
    public static IReadOnlyList<GridXmlSize> XmlSizes { get; } =
    [
        GridXmlSize.OneMegabyte,
        GridXmlSize.TwoMegabytes,
        GridXmlSize.FiveMegabytes,
        GridXmlSize.Unlimited
    ];

    public bool IncludeQuery { get; init; } = DefaultIncludeQuery;
    public bool IncludeHeadersWhenDragging { get; init; } = DefaultIncludeHeadersWhenDragging;
    public bool RetainLineBreaksOnCopyOrSave { get; init; } = DefaultRetainLineBreaksOnCopyOrSave;
    public bool DiscardResultsAfterExecution { get; init; } = DefaultDiscardResultsAfterExecution;
    public bool DisplayResultsInSeparateTab { get; init; } = DefaultDisplayResultsInSeparateTab;
    public bool SwitchToResultsTabAfterExecution { get; init; } = DefaultSwitchToResultsTabAfterExecution;
    public bool DisplayJsonAsHyperlink { get; init; } = DefaultDisplayJsonAsHyperlink;
    public bool QuoteCsvStrings { get; init; } = DefaultQuoteCsvStrings;
    public int MaxNonXmlCharacters { get; init; } = DefaultMaxNonXmlCharacters;
    public GridXmlSize MaxXmlSize { get; init; } = DefaultMaxXmlSize;

    public static QueryGridResultOptions Default { get; } = new();

    public static QueryGridResultOptions FromDefaults(SettingsStore? settings)
    {
        if (settings is null)
            return Default;

        return Normalize(new QueryGridResultOptions
        {
            IncludeQuery = settings.Get(SettingsStore.QueryResultsGridIncludeQuery),
            IncludeHeadersWhenDragging = settings.Get(SettingsStore.QueryResultsGridIncludeHeadersWhenDragging),
            RetainLineBreaksOnCopyOrSave = settings.Get(SettingsStore.GridExportRetainLineBreaks),
            DiscardResultsAfterExecution = settings.Get(SettingsStore.QueryResultsGridDiscardResults),
            DisplayResultsInSeparateTab = settings.Get(SettingsStore.QueryResultsGridSeparateTab),
            SwitchToResultsTabAfterExecution = settings.Get(SettingsStore.QueryResultsGridSwitchToResultsTab),
            DisplayJsonAsHyperlink = settings.Get(SettingsStore.DisplayJsonAsHyperlink),
            QuoteCsvStrings = settings.Get(SettingsStore.GridExportQuoteCsv),
            MaxNonXmlCharacters = settings.Get(SettingsStore.QueryResultsGridMaxNonXmlCharacters),
            MaxXmlSize = settings.Get(SettingsStore.QueryResultsGridMaxXmlSize)
        });
    }

    public static QueryGridResultOptions Normalize(QueryGridResultOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options with
        {
            MaxNonXmlCharacters = Math.Clamp(options.MaxNonXmlCharacters, MinimumMaxNonXmlCharacters, MaximumMaxNonXmlCharacters),
            MaxXmlSize = Enum.IsDefined(options.MaxXmlSize) ? options.MaxXmlSize : DefaultMaxXmlSize
        };
    }

    /// <summary>Maximum character count for an <c>xml</c> cell, or <see langword="null"/> when Unlimited (RS-001 §7).</summary>
    public static int? MaxXmlCharacterLimit(GridXmlSize size) => size switch
    {
        GridXmlSize.OneMegabyte => 1 * 1024 * 1024,
        GridXmlSize.TwoMegabytes => 2 * 1024 * 1024,
        GridXmlSize.FiveMegabytes => 5 * 1024 * 1024,
        GridXmlSize.Unlimited => null,
        _ => 2 * 1024 * 1024
    };

    /// <summary>Applies the Non-XML / XML maximum character retrieval limits to a single cell value (RS-001 §5, §7).</summary>
    public string? TruncateValue(string? value, string? sqlType)
    {
        if (value is null)
            return null;

        if (string.Equals(sqlType, "xml", StringComparison.OrdinalIgnoreCase))
        {
            return MaxXmlCharacterLimit(MaxXmlSize) is int xmlLimit && value.Length > xmlLimit
                ? value[..xmlLimit]
                : value;
        }

        var nonXmlLimit = Math.Clamp(MaxNonXmlCharacters, MinimumMaxNonXmlCharacters, MaximumMaxNonXmlCharacters);
        return value.Length > nonXmlLimit ? value[..nonXmlLimit] : value;
    }

    /// <summary>Returns <paramref name="cells"/> unchanged when every value is within the retrieval limit,
    /// or a copy with oversized values truncated.</summary>
    public IReadOnlyList<string?> ApplyRowLimits(IReadOnlyList<string?> cells, IReadOnlyList<string> sqlTypes)
    {
        ArgumentNullException.ThrowIfNull(cells);
        ArgumentNullException.ThrowIfNull(sqlTypes);

        string?[]? truncated = null;
        var count = Math.Min(cells.Count, sqlTypes.Count);
        for (var i = 0; i < count; i++)
        {
            var original = cells[i];
            var limited = TruncateValue(original, sqlTypes[i]);
            if (ReferenceEquals(limited, original))
                continue;

            if (truncated is null)
            {
                truncated = new string?[cells.Count];
                for (var j = 0; j < cells.Count; j++)
                    truncated[j] = cells[j];
            }
            truncated[i] = limited;
        }
        return truncated ?? cells;
    }
}

/// <summary>Per-editor Query Options ▸ Results ▸ Text state (QE-008 §5). Snapshotted from
/// <see cref="SettingsStore"/> defaults when an editor opens and applied to subsequent query runs.</summary>
public sealed record QueryTextResultOptions
{
    public const QueryTextOutputFormat DefaultOutputFormat = QueryTextOutputFormat.ColumnAligned;
    public const string DefaultCustomDelimiter = "";
    public const bool DefaultIncludeHeaders = true;
    public const bool DefaultIncludeQuery = false;
    public const bool DefaultScrollAsReceived = true;
    public const bool DefaultRightAlignNumeric = false;
    public const bool DefaultDiscardResultsAfterExecution = false;
    public const bool DefaultDisplayStatusMessagesInSeparateTab = false;
    public const bool DefaultDisplayResultsInSeparateTab = false;
    public const bool DefaultSwitchToResultsTabAfterExecution = false;
    public const int DefaultMaxCharsPerColumn = TextResultFormatter.DefaultMaxCharsPerColumn;
    public const int MinimumMaxCharsPerColumn = TextResultFormatter.MinimumMaxCharsPerColumn;
    public const int MaximumMaxCharsPerColumn = TextResultFormatter.MaximumMaxCharsPerColumn;

    /// <summary>Supported output formats in display order (QE-008 §5 †).</summary>
    public static IReadOnlyList<QueryTextOutputFormat> OutputFormats { get; } =
    [
        QueryTextOutputFormat.ColumnAligned,
        QueryTextOutputFormat.CommaDelimited,
        QueryTextOutputFormat.TabDelimited,
        QueryTextOutputFormat.SpaceDelimited,
        QueryTextOutputFormat.CustomDelimiter
    ];

    public QueryTextOutputFormat OutputFormat { get; init; } = DefaultOutputFormat;
    public string CustomDelimiter { get; init; } = DefaultCustomDelimiter;
    public bool IncludeHeaders { get; init; } = DefaultIncludeHeaders;
    public bool IncludeQuery { get; init; } = DefaultIncludeQuery;
    public bool ScrollAsReceived { get; init; } = DefaultScrollAsReceived;
    public bool RightAlignNumeric { get; init; } = DefaultRightAlignNumeric;
    public bool DiscardResultsAfterExecution { get; init; } = DefaultDiscardResultsAfterExecution;
    public bool DisplayStatusMessagesInSeparateTab { get; init; } = DefaultDisplayStatusMessagesInSeparateTab;
    public bool DisplayResultsInSeparateTab { get; init; } = DefaultDisplayResultsInSeparateTab;
    public bool SwitchToResultsTabAfterExecution { get; init; } = DefaultSwitchToResultsTabAfterExecution;
    public int MaxCharsPerColumn { get; init; } = DefaultMaxCharsPerColumn;

    public static QueryTextResultOptions Default { get; } = new();

    public static QueryTextResultOptions FromDefaults(SettingsStore? settings)
    {
        if (settings is null)
            return Default;

        return Normalize(new QueryTextResultOptions
        {
            OutputFormat = settings.Get(SettingsStore.QueryResultsTextOutputFormat),
            CustomDelimiter = settings.Get(SettingsStore.QueryResultsTextCustomDelimiter),
            IncludeHeaders = settings.Get(SettingsStore.QueryResultsTextIncludeHeaders),
            IncludeQuery = settings.Get(SettingsStore.QueryResultsTextIncludeQuery),
            ScrollAsReceived = settings.Get(SettingsStore.ResultsToTextScrollAsReceived),
            RightAlignNumeric = settings.Get(SettingsStore.QueryResultsTextRightAlignNumeric),
            DiscardResultsAfterExecution = settings.Get(SettingsStore.QueryResultsTextDiscardResults),
            DisplayStatusMessagesInSeparateTab = settings.Get(SettingsStore.QueryResultsTextSeparateMessagesTab),
            DisplayResultsInSeparateTab = settings.Get(SettingsStore.QueryResultsTextSeparateTab),
            SwitchToResultsTabAfterExecution = settings.Get(SettingsStore.QueryResultsTextSwitchToResultsTab),
            MaxCharsPerColumn = settings.Get(SettingsStore.ResultsToTextMaxCharsPerColumn)
        });
    }

    public static QueryTextResultOptions Normalize(QueryTextResultOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var delimiter = options.CustomDelimiter ?? DefaultCustomDelimiter;
        if (delimiter.Length > 1)
            delimiter = delimiter[..1];

        return options with
        {
            OutputFormat = Enum.IsDefined(options.OutputFormat) ? options.OutputFormat : DefaultOutputFormat,
            CustomDelimiter = delimiter,
            MaxCharsPerColumn = Math.Clamp(options.MaxCharsPerColumn, MinimumMaxCharsPerColumn, MaximumMaxCharsPerColumn)
        };
    }

    /// <summary>Validates the 1-character custom delimiter when <see cref="QueryTextOutputFormat.CustomDelimiter"/>
    /// is selected (QE-008 §5). Returns a localization key on failure, or <see langword="null"/> when valid.</summary>
    public static string? ValidateCustomDelimiter(QueryTextOutputFormat format, string? value)
    {
        if (format != QueryTextOutputFormat.CustomDelimiter)
            return null;
        return value is { Length: > 1 } ? "OptionsQueryTextCustomDelimiterInvalid" : null;
    }
}
