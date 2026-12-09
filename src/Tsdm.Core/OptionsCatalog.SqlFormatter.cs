using static Tsdm.Core.OptionsSettingDescriptor;

namespace Tsdm.Core;

public static partial class OptionsCatalog
{
    public const string SqlFormatterId = "sqlFormatter";

    /// <summary>SQL Formatter pages (DLG-010, P2-018 §5) with the captured labels, descriptions and
    /// defaults. Only the settings the formatter applies are listed; P2-018 §5 names the rest.</summary>
    private static OptionsCategory BuildSqlFormatterCategory() =>
        new(SqlFormatterId, "OptionsGroupSqlFormatter",
        [
            new OptionsCategory("sqlFormatter.alignment", "OptionsPageAlignment", settings:
            [
                Boolean(SqlFormatterSettings.AlignClauseBodies, "OptionsFormatterAlignClauseBodies",
                    "OptionsFormatterAlignClauseBodiesDescription")
            ]),
            new OptionsCategory("sqlFormatter.formatting", "OptionsPageFormatting", settings:
            [
                Boolean(SqlFormatterSettings.FormatOnSave, "OptionsFormatterFormatOnSave",
                    "OptionsFormatterFormatOnSaveDescription"),
                Boolean(SqlFormatterSettings.AsKeywordOnOwnLine, "OptionsFormatterAsKeywordOnOwnLine",
                    "OptionsFormatterAsKeywordOnOwnLineDescription"),
                Choice(SqlFormatterSettings.KeywordCasing, "OptionsFormatterKeywordCasing",
                [
                    new OptionsChoiceOption(nameof(SqlKeywordCasing.Uppercase), "OptionsFormatterCasingUppercase"),
                    new OptionsChoiceOption(nameof(SqlKeywordCasing.Lowercase), "OptionsFormatterCasingLowercase"),
                    new OptionsChoiceOption(nameof(SqlKeywordCasing.PascalCase), "OptionsFormatterCasingPascalCase")
                ], "OptionsFormatterKeywordCasingDescription"),
                Choice(SqlFormatterSettings.CommaPlacement, "OptionsFormatterCommaPlacement",
                [
                    new OptionsChoiceOption(nameof(SqlCommaPlacement.Trailing), "OptionsFormatterCommaTrailing"),
                    new OptionsChoiceOption(nameof(SqlCommaPlacement.Leading), "OptionsFormatterCommaLeading")
                ], "OptionsFormatterCommaPlacementDescription"),
                Integer(SqlFormatterSettings.LeadingCommaSpaceCount, "OptionsFormatterLeadingCommaSpaceCount",
                    SqlFormatterOptions.MinimumLeadingCommaSpaceCount, SqlFormatterOptions.MaximumLeadingCommaSpaceCount,
                    "OptionsFormatterLeadingCommaSpaceCountDescription")
            ]),
            new OptionsCategory("sqlFormatter.general", "OptionsPageGeneral", settings:
            [
                Choice(SqlFormatterSettings.SqlVersion, "OptionsFormatterSqlVersion",
                    Enum.GetValues<SqlFormatterVersion>().Reverse()
                        .Select(version => new OptionsChoiceOption(version.ToString(), "OptionsFormatter" + version))
                        .ToArray(),
                    "OptionsFormatterSqlVersionDescription")
            ]),
            new OptionsCategory("sqlFormatter.indentation", "OptionsPageIndentation", settings:
            [
                Integer(SqlFormatterSettings.IndentationSize, "OptionsFormatterIndentationSize",
                    SqlFormatterOptions.MinimumIndentationSize, SqlFormatterOptions.MaximumIndentationSize,
                    "OptionsFormatterIndentationSizeDescription"),
                Choice(SqlFormatterSettings.IndentationMode, "OptionsFormatterIndentationMode",
                [
                    new OptionsChoiceOption(nameof(SqlIndentationMode.Spaces), "OptionsFormatterIndentationSpaces"),
                    new OptionsChoiceOption(nameof(SqlIndentationMode.Tabs), "OptionsFormatterIndentationTabs")
                ], "OptionsFormatterIndentationModeDescription")
            ]),
            new OptionsCategory("sqlFormatter.multiline", "OptionsPageMultiline", settings:
            [
                Boolean(SqlFormatterSettings.MultilineSelectElementsList, "OptionsFormatterMultilineSelectElements",
                    "OptionsFormatterMultilineSelectElementsDescription"),
                Boolean(SqlFormatterSettings.MultilineSetClauseItems, "OptionsFormatterMultilineSetClauseItems",
                    "OptionsFormatterMultilineSetClauseItemsDescription"),
                Boolean(SqlFormatterSettings.MultilineWherePredicatesList, "OptionsFormatterMultilineWherePredicates",
                    "OptionsFormatterMultilineWherePredicatesDescription"),
                Boolean(SqlFormatterSettings.MultilineGroupByElementsList, "OptionsFormatterMultilineGroupByElements",
                    "OptionsFormatterMultilineGroupByElementsDescription"),
                Boolean(SqlFormatterSettings.MultilineHavingPredicatesList, "OptionsFormatterMultilineHavingPredicates",
                    "OptionsFormatterMultilineHavingPredicatesDescription"),
                Boolean(SqlFormatterSettings.MultilineOrderByElementsList, "OptionsFormatterMultilineOrderByElements",
                    "OptionsFormatterMultilineOrderByElementsDescription")
            ]),
            new OptionsCategory("sqlFormatter.newLine", "OptionsPageNewLine", settings:
            [
                Boolean(SqlFormatterSettings.NewLineBeforeFromClause, "OptionsFormatterNewLineBeforeFrom"),
                Boolean(SqlFormatterSettings.NewLineBeforeGroupByClause, "OptionsFormatterNewLineBeforeGroupBy"),
                Boolean(SqlFormatterSettings.NewLineBeforeHavingClause, "OptionsFormatterNewLineBeforeHaving"),
                Boolean(SqlFormatterSettings.NewLineBeforeJoinClause, "OptionsFormatterNewLineBeforeJoin"),
                Boolean(SqlFormatterSettings.NewLineBeforeOnClause, "OptionsFormatterNewLineBeforeOn"),
                Boolean(SqlFormatterSettings.NewLineBeforeOffsetClause, "OptionsFormatterNewLineBeforeOffset"),
                Boolean(SqlFormatterSettings.NewLineBeforeOrderByClause, "OptionsFormatterNewLineBeforeOrderBy"),
                Boolean(SqlFormatterSettings.NewLineBeforeWhereClause, "OptionsFormatterNewLineBeforeWhere")
            ]),
            new OptionsCategory("sqlFormatter.spacing", "OptionsPageSpacing", settings:
            [
                Boolean(SqlFormatterSettings.SpaceBetweenDataTypeAndParameters, "OptionsFormatterSpaceDataTypeParameters",
                    "OptionsFormatterSpaceDataTypeParametersDescription"),
                Boolean(SqlFormatterSettings.SpaceBetweenParametersInDataType, "OptionsFormatterSpaceParametersInDataType",
                    "OptionsFormatterSpaceParametersInDataTypeDescription")
            ])
        ]);
}
