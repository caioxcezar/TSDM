namespace Tsdm.Core;

/// <summary>P2-018 §5 Formatting ▸ Keyword casing.</summary>
public enum SqlKeywordCasing
{
    Uppercase,
    Lowercase,
    Preserve
}

/// <summary>P2-018 §5 Indentation ▸ Indentation mode.</summary>
public enum SqlIndentationMode
{
    Spaces,
    Tabs
}

/// <summary>Style used by <see cref="SqlFormatter"/>. Defaults are the captured defaults of the
/// SQL Formatter options pages (P2-018 §5). The settings pages, <c>.editorconfig</c> overrides and
/// format on save that fill these values belong to P-64.</summary>
public sealed record SqlFormatterOptions
{
    public static SqlFormatterOptions Default { get; } = new();

    public SqlKeywordCasing KeywordCasing { get; init; } = SqlKeywordCasing.Uppercase;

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

    /// <summary>Not among the captured rows (P2-018 §5 lists "…") †; on to match the other clauses.</summary>
    public bool NewLineBeforeWhereClause { get; init; } = true;

    public bool NewLineBeforeGroupByClause { get; init; } = true;

    public bool NewLineBeforeHavingClause { get; init; } = true;

    public bool NewLineBeforeJoinClause { get; init; } = true;

    public bool NewLineBeforeOnClause { get; init; } = true;

    public bool NewLineBeforeOffsetClause { get; init; } = true;

    public bool NewLineBeforeOrderByClause { get; init; } = true;
}
