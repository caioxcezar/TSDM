using System.Globalization;

namespace Tsdm.Core;

/// <summary>The SQL Formatter settings (DLG-010 ▸ SQL Formatter, P2-018 §5) and their
/// <c>.editorconfig</c> keys. <see cref="Resolve"/> applies the settings, then the
/// <c>[*.sql]</c> keys that apply to the file, which take precedence (P2-018 §7.5).</summary>
public static class SqlFormatterSettings
{
    private const string Prefix = "sqlFormatter.";

    public static readonly Setting<SqlFormatterVersion> SqlVersion = new(Prefix + "general.sqlVersion", SqlFormatterVersion.Sql170);

    public static readonly Setting<bool> AlignClauseBodies = new(Prefix + "alignment.alignClauseBodies", true);

    public static readonly Setting<bool> FormatOnSave = new(Prefix + "formatting.formatOnSave", false);
    public static readonly Setting<bool> AsKeywordOnOwnLine = new(Prefix + "formatting.asKeywordOnOwnLine", true);
    public static readonly Setting<SqlKeywordCasing> KeywordCasing = new(Prefix + "formatting.keywordCasing", SqlKeywordCasing.Uppercase);
    public static readonly Setting<SqlCommaPlacement> CommaPlacement = new(Prefix + "formatting.commaPlacement", SqlCommaPlacement.Trailing);
    public static readonly Setting<int> LeadingCommaSpaceCount = new(Prefix + "formatting.leadingCommaSpaceCount", 1);

    public static readonly Setting<int> IndentationSize = new(Prefix + "indentation.indentationSize", 4);
    public static readonly Setting<SqlIndentationMode> IndentationMode = new(Prefix + "indentation.indentationMode", SqlIndentationMode.Spaces);

    public static readonly Setting<bool> MultilineSetClauseItems = new(Prefix + "multiline.setClauseItems", true);
    public static readonly Setting<bool> MultilineSelectElementsList = new(Prefix + "multiline.selectElementsList", true);
    public static readonly Setting<bool> MultilineWherePredicatesList = new(Prefix + "multiline.wherePredicatesList", true);
    public static readonly Setting<bool> MultilineGroupByElementsList = new(Prefix + "multiline.groupByElementsList", true);
    public static readonly Setting<bool> MultilineHavingPredicatesList = new(Prefix + "multiline.havingPredicatesList", true);
    public static readonly Setting<bool> MultilineOrderByElementsList = new(Prefix + "multiline.orderByElementsList", true);

    public static readonly Setting<bool> NewLineBeforeFromClause = new(Prefix + "newLine.beforeFromClause", true);
    public static readonly Setting<bool> NewLineBeforeGroupByClause = new(Prefix + "newLine.beforeGroupByClause", true);
    public static readonly Setting<bool> NewLineBeforeHavingClause = new(Prefix + "newLine.beforeHavingClause", true);
    public static readonly Setting<bool> NewLineBeforeJoinClause = new(Prefix + "newLine.beforeJoinClause", true);
    public static readonly Setting<bool> NewLineBeforeOnClause = new(Prefix + "newLine.beforeOnClause", true);
    public static readonly Setting<bool> NewLineBeforeOffsetClause = new(Prefix + "newLine.beforeOffsetClause", true);
    public static readonly Setting<bool> NewLineBeforeOrderByClause = new(Prefix + "newLine.beforeOrderByClause", true);
    public static readonly Setting<bool> NewLineBeforeWhereClause = new(Prefix + "newLine.beforeWhereClause", true);

    public static readonly Setting<bool> SpaceBetweenDataTypeAndParameters = new(Prefix + "spacing.dataTypeAndParameters", true);
    public static readonly Setting<bool> SpaceBetweenParametersInDataType = new(Prefix + "spacing.parametersInDataType", true);

    private sealed record Entry(
        string EditorConfigKey,
        Func<SettingsStore, SqlFormatterOptions, SqlFormatterOptions> FromStore,
        Func<SqlFormatterOptions, string, SqlFormatterOptions?> FromValue);

    private static readonly Entry[] Entries =
    [
        Choice("sql_version", SqlVersion, (o, v) => o with { SqlVersion = v }),
        Flag("align_clause_bodies", AlignClauseBodies, (o, v) => o with { AlignClauseBodies = v }),
        Flag("format_on_save", FormatOnSave, (o, v) => o with { FormatOnSave = v }),
        Flag("as_keyword_on_own_line", AsKeywordOnOwnLine, (o, v) => o with { AsKeywordOnOwnLine = v }),
        Choice("keyword_casing", KeywordCasing, (o, v) => o with { KeywordCasing = v },
            SqlKeywordCasing.Uppercase, SqlKeywordCasing.Lowercase, SqlKeywordCasing.PascalCase),
        Choice("comma_placement", CommaPlacement, (o, v) => o with { CommaPlacement = v }),
        Number("leading_comma_space_count", LeadingCommaSpaceCount,
            SqlFormatterOptions.MinimumLeadingCommaSpaceCount, SqlFormatterOptions.MaximumLeadingCommaSpaceCount,
            (o, v) => o with { LeadingCommaSpaceCount = v }),
        Number("indentation_size", IndentationSize,
            SqlFormatterOptions.MinimumIndentationSize, SqlFormatterOptions.MaximumIndentationSize,
            (o, v) => o with { IndentationSize = v }),
        Choice("indentation_mode", IndentationMode, (o, v) => o with { IndentationMode = v }),
        Flag("multiline_set_clause_items", MultilineSetClauseItems, (o, v) => o with { MultilineSetClauseItems = v }),
        Flag("multiline_select_elements_list", MultilineSelectElementsList, (o, v) => o with { MultilineSelectElementsList = v }),
        Flag("multiline_where_predicates_list", MultilineWherePredicatesList, (o, v) => o with { MultilineWherePredicatesList = v }),
        Flag("multiline_group_by_elements_list", MultilineGroupByElementsList, (o, v) => o with { MultilineGroupByElementsList = v }),
        Flag("multiline_having_predicates_list", MultilineHavingPredicatesList, (o, v) => o with { MultilineHavingPredicatesList = v }),
        Flag("multiline_order_by_elements_list", MultilineOrderByElementsList, (o, v) => o with { MultilineOrderByElementsList = v }),
        Flag("new_line_before_from_clause", NewLineBeforeFromClause, (o, v) => o with { NewLineBeforeFromClause = v }),
        Flag("new_line_before_group_by_clause", NewLineBeforeGroupByClause, (o, v) => o with { NewLineBeforeGroupByClause = v }),
        Flag("new_line_before_having_clause", NewLineBeforeHavingClause, (o, v) => o with { NewLineBeforeHavingClause = v }),
        Flag("new_line_before_join_clause", NewLineBeforeJoinClause, (o, v) => o with { NewLineBeforeJoinClause = v }),
        Flag("new_line_before_on_clause", NewLineBeforeOnClause, (o, v) => o with { NewLineBeforeOnClause = v }),
        Flag("new_line_before_offset_clause", NewLineBeforeOffsetClause, (o, v) => o with { NewLineBeforeOffsetClause = v }),
        Flag("new_line_before_order_by_clause", NewLineBeforeOrderByClause, (o, v) => o with { NewLineBeforeOrderByClause = v }),
        Flag("new_line_before_where_clause", NewLineBeforeWhereClause, (o, v) => o with { NewLineBeforeWhereClause = v }),
        Flag("space_between_data_type_and_parameters", SpaceBetweenDataTypeAndParameters,
            (o, v) => o with { SpaceBetweenDataTypeAndParameters = v }),
        Flag("space_between_parameters_in_data_type", SpaceBetweenParametersInDataType,
            (o, v) => o with { SpaceBetweenParametersInDataType = v })
    ];

    private static readonly Dictionary<string, Entry> EntriesByKey =
        Entries.ToDictionary(e => e.EditorConfigKey, StringComparer.OrdinalIgnoreCase);

    /// <summary>The documented <c>.editorconfig</c> keys TSDM applies.</summary>
    public static IReadOnlyCollection<string> EditorConfigKeys => EntriesByKey.Keys;

    /// <summary>The options saved in <paramref name="settings"/>, or the defaults without a store.</summary>
    public static SqlFormatterOptions FromSettings(SettingsStore? settings)
    {
        var options = SqlFormatterOptions.Default;
        if (settings == null)
            return options;
        foreach (var entry in Entries)
            options = entry.FromStore(settings, options);
        return options;
    }

    /// <summary>Applies the formatter keys among <paramref name="properties"/> to <paramref name="options"/>.
    /// Unknown keys and values that do not parse are ignored.</summary>
    public static SqlFormatterOptions ApplyEditorConfig(SqlFormatterOptions options, IReadOnlyDictionary<string, string> properties)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(properties);
        foreach (var (key, value) in properties)
        {
            if (EntriesByKey.TryGetValue(key, out var entry) && entry.FromValue(options, value.Trim()) is { } applied)
                options = applied;
        }

        return options;
    }

    /// <summary>The options for a document: the settings, overridden by the <c>.editorconfig</c>
    /// files that apply to <paramref name="filePath"/> when it is a saved file.</summary>
    public static SqlFormatterOptions Resolve(SettingsStore? settings, string? filePath)
    {
        var options = FromSettings(settings);
        if (string.IsNullOrEmpty(filePath))
            return options;
        return ApplyEditorConfig(options, EditorConfig.GetProperties(filePath));
    }

    /// <summary>Format on save applies to <c>.sql</c> files (P2-018 §7.4).</summary>
    public static bool IsFormatOnSaveTarget(string? filePath) =>
        !string.IsNullOrEmpty(filePath) && string.Equals(Path.GetExtension(filePath), ".sql", StringComparison.OrdinalIgnoreCase);

    private static Entry Flag(string key, Setting<bool> setting, Func<SqlFormatterOptions, bool, SqlFormatterOptions> apply) =>
        new(key,
            (store, options) => apply(options, store.Get(setting)),
            (options, text) => bool.TryParse(text, out var value) ? apply(options, value) : null);

    private static Entry Number(string key, Setting<int> setting, int min, int max, Func<SqlFormatterOptions, int, SqlFormatterOptions> apply) =>
        new(key,
            (store, options) => apply(options, Math.Clamp(store.Get(setting), min, max)),
            (options, text) => int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) && value >= min && value <= max
                ? apply(options, value)
                : null);

    private static Entry Choice<TEnum>(string key, Setting<TEnum> setting,
        Func<SqlFormatterOptions, TEnum, SqlFormatterOptions> apply,
        params TEnum[] allowed)
        where TEnum : struct, Enum
    {
        var values = allowed.Length > 0 ? allowed : Enum.GetValues<TEnum>();
        var allowedSet = new HashSet<TEnum>(values);
        var byName = values.ToDictionary(v => Enum.GetName(v)!, StringComparer.OrdinalIgnoreCase);
        return new(key,
            (store, options) => store.Get(setting) is var value && allowedSet.Contains(value) ? apply(options, value) : options,
            // Match documented names explicitly so numbers, flag combinations and engine-only values are ignored.
            (options, text) => byName.TryGetValue(text, out var value) ? apply(options, value) : null);
    }
}
