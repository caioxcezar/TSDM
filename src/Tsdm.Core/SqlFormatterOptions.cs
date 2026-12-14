namespace Tsdm.Core;

/// <summary>P2-018 §5 Formatting ▸ Keyword casing. The documented <c>.editorconfig</c> values are
/// Uppercase, Lowercase and PascalCase; Preserve is a TSDM engine value with no settings entry.</summary>
public enum SqlKeywordCasing
{
    Uppercase,
    Lowercase,
    Preserve,
    PascalCase
}

/// <summary>P2-018 §5 Indentation ▸ Indentation mode.</summary>
public enum SqlIndentationMode
{
    Spaces,
    Tabs
}

/// <summary>P2-018 §5 Formatting ▸ Comma placement in multiline lists.</summary>
public enum SqlCommaPlacement
{
    Trailing,
    Leading
}

/// <summary>P2-018 §5 General ▸ SQL version: the T-SQL grammar used to parse. Names match the
/// documented <c>sql_version</c> values.</summary>
public enum SqlFormatterVersion
{
    Sql80,
    Sql90,
    Sql100,
    Sql110,
    Sql120,
    Sql130,
    Sql140,
    Sql150,
    Sql160,
    Sql170
}

/// <summary>Style used by <see cref="SqlFormatter"/>. Defaults are the captured defaults of the
/// SQL Formatter options pages (P2-018 §5); <see cref="SqlFormatterSettings"/> fills them from the
/// settings and <c>.editorconfig</c> overrides.</summary>
public sealed record SqlFormatterOptions
{
    /// <summary>Documented range of Leading comma space count.</summary>
    public const int MinimumLeadingCommaSpaceCount = 0;

    public const int MaximumLeadingCommaSpaceCount = 1;

    /// <summary>Documented range of Indentation size.</summary>
    public const int MinimumIndentationSize = 1;

    public const int MaximumIndentationSize = 8;

    public static SqlFormatterOptions Default { get; } = new();

    public SqlFormatterVersion SqlVersion { get; init; } = SqlFormatterVersion.Sql170;

    /// <summary>Formats a <c>.sql</c> file before each save (P2-018 §7.4). Read by the editor, not the engine.</summary>
    public bool FormatOnSave { get; init; }

    public SqlKeywordCasing KeywordCasing { get; init; } = SqlKeywordCasing.Uppercase;

    public SqlCommaPlacement CommaPlacement { get; init; } = SqlCommaPlacement.Trailing;

    /// <summary>Spaces after a leading comma (0–1).</summary>
    public int LeadingCommaSpaceCount { get; init; } = 1;

    public int IndentationSize { get; init; } = 4;

    public SqlIndentationMode IndentationMode { get; init; } = SqlIndentationMode.Spaces;

    /// <summary>Puts the <c>AS</c> before a procedure, function, view or trigger body on its own line.</summary>
    public bool AsKeywordOnOwnLine { get; init; } = true;

    /// <summary>Aligns continuation lines of a clause body with its first item (Alignment ▸ Align clause bodies).</summary>
    public bool AlignClauseBodies { get; init; } = true;

    public bool MultilineSelectElementsList { get; init; } = true;

    public bool MultilineWherePredicatesList { get; init; } = true;

    public bool MultilineSetClauseItems { get; init; } = true;

    public bool MultilineGroupByElementsList { get; init; } = true;

    public bool MultilineHavingPredicatesList { get; init; } = true;

    public bool MultilineOrderByElementsList { get; init; } = true;

    public bool NewLineBeforeFromClause { get; init; } = true;

    /// <summary>Not among the captured rows (P2-018 §5 lists "…") but documented as
    /// <c>new_line_before_where_clause</c>, default on.</summary>
    public bool NewLineBeforeWhereClause { get; init; } = true;

    public bool NewLineBeforeGroupByClause { get; init; } = true;

    public bool NewLineBeforeHavingClause { get; init; } = true;

    public bool NewLineBeforeJoinClause { get; init; } = true;

    public bool NewLineBeforeOnClause { get; init; } = true;

    public bool NewLineBeforeOffsetClause { get; init; } = true;

    public bool NewLineBeforeOrderByClause { get; init; } = true;

    /// <summary>Spacing ▸ a space between a data type and its parameters: <c>VARCHAR (255)</c>.</summary>
    public bool SpaceBetweenDataTypeAndParameters { get; init; } = true;

    /// <summary>Spacing ▸ a space after each comma between data type parameters: <c>DECIMAL (10, 2)</c>.</summary>
    public bool SpaceBetweenParametersInDataType { get; init; } = true;
}
