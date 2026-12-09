using System.Collections.Concurrent;
using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace Tsdm.Core;

/// <summary>Configurable IntelliSense completion behavior parameters.
/// Centralizes OQ-022 best guesses (trigger length and contains vs. prefix filtering) so they are
/// easy to adjust if settled differently later (QE-004 §4, §5, §7).</summary>
public sealed record SqlCompletionPolicy
{
    public static SqlCompletionPolicy Default { get; } = new();

    /// <summary>Minimum identifier characters typed before auto-opening the completion list (OQ-022 †).</summary>
    public int MinTriggerCharacters { get; init; } = 1;

    /// <summary>When true, filters items containing the typed text with prefix matches ranked first (OQ-022 †).
    /// When false, restricts to prefix matches only.</summary>
    public bool UseContainsFilter { get; init; } = true;

    /// <summary>Maximum visible rows in the completion popup before scrolling (QE-004 §4).</summary>
    public int MaxVisibleRows { get; init; } = 9;

    /// <summary>Minimum popup width in DIPs (QE-004 §4).</summary>
    public double MinPopupWidth { get; init; } = 250;

    /// <summary>Maximum popup width in DIPs (QE-004 §4).</summary>
    public double MaxPopupWidth { get; init; } = 500;

    /// <summary>Popup opacity while Ctrl is held to inspect text underneath (QE-004 §7.6 †).</summary>
    public double CtrlHeldOpacity { get; init; } = 0.35;

    /// <summary>Whether built-in function names are inserted in upper case (QE-004 §5 default: Upper case).</summary>
    public bool UpperCaseBuiltInFunctions { get; init; } = true;

    /// <summary>Characters that commit the selected completion item and are then inserted (QE-004 §7.4).</summary>
    /// <summary>QE-004 §5: how long the pointer rests on an identifier before Quick Info opens.</summary>
    public TimeSpan QuickInfoHoverDelay { get; init; } = TimeSpan.FromMilliseconds(500);

    public static bool IsCommitCharacter(char c) => c is ' ' or ',' or '(' or '.' or ';';
}

/// <summary>Category of a completion list entry.</summary>
public enum SqlCompletionItemKind
{
    Keyword,
    Database,
    Schema,
    Table,
    SystemTable,
    View,
    StoredProcedure,
    ScalarFunction,
    TableValuedFunction,
    Synonym,
    Column,
    Variable,
    SystemFunction,
    DataType
}

/// <summary>One entry in the IntelliSense completion list (QE-004 §4, §7).</summary>
public sealed record SqlCompletionItem(
    string Label,
    string InsertText,
    SqlCompletionItemKind Kind,
    string IconKey,
    string? Detail = null);

/// <summary>SQL syntactic context detected at the caret.</summary>
public enum SqlCompletionContextKind
{
    None,
    SchemaObjects,
    DatabaseSchemas,
    ObjectMembers,
    TableSource,
    Procedure,
    Expression,
    General,
    AliasMembers,
    /// <summary>Database names only (after USE).</summary>
    Database,
    /// <summary>System and user-defined data types.</summary>
    DataType,
    /// <summary>Columns of one specific table (column lists, UPDATE SET targets).</summary>
    Columns,
    /// <summary>Parameters of the procedure being executed.</summary>
    Parameters
}

/// <summary>Result of evaluating completion candidates at a caret offset.</summary>
public sealed record SqlCompletionResult(
    SqlCompletionContextKind ContextKind,
    int ReplaceStart,
    int ReplaceLength,
    string FilterText,
    IReadOnlyList<SqlCompletionItem> Items,
    int BestMatchIndex)
{
    public static SqlCompletionResult Empty(int caretOffset) =>
        new(SqlCompletionContextKind.None, caretOffset, 0, string.Empty, [], -1);

    public bool HasItems => Items.Count > 0;

    public SqlCompletionItem? GetUniquePrefixMatch()
    {
        if (FilterText.Length == 0)
            return null;

        SqlCompletionItem? match = null;
        foreach (var item in Items)
        {
            if (!item.Label.StartsWith(FilterText, StringComparison.OrdinalIgnoreCase))
                continue;
            if (match != null)
                return null;
            match = item;
        }
        return match;
    }
}

/// <summary>Pure T-SQL completion engine combining lexical context, <see cref="SqlVocabulary"/>,
/// and <see cref="IntelliSenseCatalogSnapshot"/> (QE-004 §7, ADR-0003).</summary>
public static partial class SqlCompletionEngine
{
    private enum LexTokenKind
    {
        Word,
        QuotedIdentifier,
        Variable,
        Number,
        Dot,
        Comma,
        OpenParen,
        CloseParen,
        Semicolon,
        Operator,
        String,
        Comment
    }

    private readonly record struct LexToken(int Start, int Length, LexTokenKind Kind, string RawText, string UnquotedText)
    {
        public int End => Start + Length;
    }

    private enum ClauseKind
    {
        General,
        TableSource,
        Procedure,
        Expression,
        /// <summary>ALTER/DROP PROCEDURE: user procedures only.</summary>
        ProcedureTarget,
        /// <summary>ALTER/DROP VIEW: views only.</summary>
        ViewTarget
    }

    private static readonly HashSet<string> TableSourceIntroducers = new(StringComparer.OrdinalIgnoreCase)
    {
        "FROM", "JOIN", "INTO", "UPDATE", "APPLY", "MERGE"
    };

    private static readonly HashSet<string> ProcedureIntroducers = new(StringComparer.OrdinalIgnoreCase)
    {
        "EXEC", "EXECUTE"
    };

    private static readonly HashSet<string> SourceListTerminators = new(StringComparer.OrdinalIgnoreCase)
    {
        "WHERE", "GROUP", "HAVING", "ORDER", "OPTION", "FOR", "OFFSET", "OUTPUT", "SET", "WHEN"
    };

    private static readonly HashSet<string> SetOperators = new(StringComparer.OrdinalIgnoreCase)
    {
        "UNION", "EXCEPT", "INTERSECT"
    };

    private static readonly HashSet<string> ExpressionIntroducers = new(StringComparer.OrdinalIgnoreCase)
    {
        "SELECT", "WHERE", "ON", "HAVING", "SET", "VALUES", "AND", "OR", "NOT",
        "CASE", "WHEN", "THEN", "ELSE", "RETURN", "IF", "WHILE", "PRINT", "BY",
        "DISTINCT", "TOP", "ALL", "IN", "IS", "LIKE", "BETWEEN", "EXISTS"
    };

    private static readonly HashSet<string> StatementStarters = new(StringComparer.OrdinalIgnoreCase)
    {
        "SELECT", "INSERT", "UPDATE", "DELETE", "MERGE", "EXEC", "EXECUTE",
        "CREATE", "ALTER", "DROP", "TRUNCATE", "DECLARE", "SET", "USE",
        "WITH", "BEGIN", "END", "IF", "ELSE", "WHILE", "RETURN", "PRINT",
        "GRANT", "REVOKE", "DENY", "BEGIN", "COMMIT", "ROLLBACK", "SAVE"
    };

    private static readonly string[] TableSourceFollowUpKeywords =
    [
        "AS", "INNER", "LEFT", "RIGHT", "FULL", "CROSS", "OUTER", "JOIN",
        "WHERE", "ON", "GROUP", "ORDER", "HAVING", "UNION", "EXCEPT", "INTERSECT", "SET"
    ];

    /// <summary>Returns true when typing <paramref name="typedChar"/> at <paramref name="caretOffset"/>
    /// should automatically open or refresh the completion list (QE-004 §7.1, OQ-022).</summary>
    public static bool ShouldAutoTrigger(
        string scriptText,
        int caretOffset,
        char typedChar,
        SqlCompletionPolicy? policy = null)
    {
        policy ??= SqlCompletionPolicy.Default;
        if (string.IsNullOrEmpty(scriptText) || caretOffset <= 0 || caretOffset > scriptText.Length)
            return false;

        if (typedChar == '.')
            return !IsInsideCommentOrString(scriptText, caretOffset);

        if (!IsIdentifierTriggerChar(typedChar))
            return false;

        if (IsInsideCommentOrString(scriptText, caretOffset))
            return false;

        var (_, _, filterText, isNumericLiteral) = ExtractReplacementSpan(scriptText, caretOffset);
        if (isNumericLiteral)
            return false;

        return filterText.Length >= Math.Max(1, policy.MinTriggerCharacters);
    }

    /// <summary>Computes completion items for <paramref name="scriptText"/> at <paramref name="caretOffset"/>.</summary>
    public static SqlCompletionResult Complete(
        string scriptText,
        int caretOffset,
        IntelliSenseCatalogSnapshot? snapshot,
        SqlVocabulary? vocabulary = null,
        SqlCompletionPolicy? policy = null,
        string batchSeparator = BatchSplitter.DefaultSeparator,
        int? engineMajorVersion = null)
    {
        scriptText ??= string.Empty;
        caretOffset = Math.Clamp(caretOffset, 0, scriptText.Length);
        vocabulary ??= SqlVocabulary.ForEngineVersion(engineMajorVersion);
        policy ??= SqlCompletionPolicy.Default;

        if (IsInsideCommentOrString(scriptText, caretOffset))
            return SqlCompletionResult.Empty(caretOffset);

        var (replaceStart, replaceLength, filterText, isNumericLiteral) = ExtractReplacementSpan(scriptText, caretOffset);
        if (isNumericLiteral)
            return SqlCompletionResult.Empty(caretOffset);

        var (batchStart, batchEnd) = FindCurrentBatch(scriptText, replaceStart, batchSeparator);
        var batchPrefix = scriptText[batchStart..replaceStart];
        var tokens = TokenizeForCompletion(batchPrefix);

        if (IsInsideUnsupportedBody(tokens))
            return SqlCompletionResult.Empty(caretOffset);

        var effectiveDb = snapshot?.GetEffectiveDatabase(
            scriptText,
            caretOffset,
            batchSeparator: batchSeparator,
            engineMajorVersion: engineMajorVersion);

        var dotChain = ExtractDotQualifierChain(tokens, out var tokensBeforeChain);
        var clause = DetectClause(tokens, tokensBeforeChain, out var afterObjectInTableSource, out var inParenthesizedTableSource);
        var remainingBatch = scriptText[replaceStart..batchEnd];
        List<LexToken> allTokens = [.. tokens, .. TokenizeForCompletion(remainingBatch)];
        var ctes = CollectCtes(allTokens, tokensBeforeChain, snapshot, effectiveDb);

        List<SqlCompletionItem> candidates = [];
        SqlCompletionContextKind contextKind;

        if (TryPopulateGrammarContext(tokens, tokensBeforeChain, dotChain, allTokens, filterText, snapshot,
                effectiveDb, ctes, vocabulary, candidates, out var grammarContext))
        {
            contextKind = grammarContext;
        }
        else if (dotChain.Count == 1 && clause is not (ClauseKind.Procedure or ClauseKind.ProcedureTarget or ClauseKind.ViewTarget) &&
            (clause != ClauseKind.TableSource || afterObjectInTableSource) &&
            FindAliasSource([.. tokens], tokensBeforeChain, remainingBatch, dotChain[0]) is { } source)
        {
            AddSourceColumns(source, ctes, snapshot, effectiveDb, vocabulary, candidates);
            contextKind = SqlCompletionContextKind.AliasMembers;
        }
        else if (dotChain.Count == 1 && clause != ClauseKind.Procedure &&
            TryGetCteColumns(new TableSource(dotChain[0], null, null), ctes, out var cteColumns))
        {
            foreach (var column in cteColumns)
                AddNamedColumnItem(column, vocabulary, candidates);
            contextKind = SqlCompletionContextKind.ObjectMembers;
        }
        else if (dotChain.Count > 0)
        {
            contextKind = PopulateDotQualifiedCandidates(
                dotChain,
                clause,
                snapshot,
                effectiveDb,
                vocabulary,
                candidates);
        }
        else
        {
            contextKind = PopulateUnqualifiedCandidates(
                clause,
                afterObjectInTableSource,
                inParenthesizedTableSource,
                tokens,
                snapshot,
                effectiveDb,
                vocabulary,
                policy,
                candidates);
            if (clause == ClauseKind.Expression)
                AddScopeColumns(allTokens, tokens.Count, ctes, snapshot, effectiveDb, vocabulary, candidates);
            else if (clause == ClauseKind.TableSource)
            {
                foreach (var cte in ctes.Keys)
                {
                    candidates.Add(new SqlCompletionItem(
                        cte,
                        SqlIdentifierQuoting.FormatForInsertion(cte, isKeyword: false, vocabulary),
                        SqlCompletionItemKind.Table,
                        ObjectExplorerIcons.KeyFor(ObjectExplorerNodeKind.Table)));
                }
                if (tokens.Count > 0 && IsWord(tokens[^1], "INSERT"))
                    AddKeywordItem("INTO", candidates);
            }
        }

        if (candidates.Count == 0)
            return new SqlCompletionResult(contextKind, replaceStart, replaceLength, filterText, [], -1);

        var filtered = FilterAndRank(candidates, filterText, contextKind, policy);
        return new SqlCompletionResult(
            contextKind,
            replaceStart,
            replaceLength,
            filterText,
            filtered,
            filtered.Count > 0 ? 0 : -1);
    }

    /// <summary>A table source. <paramref name="DerivedOpen"/> is the token index of a derived table's opening
    /// parenthesis (its <paramref name="Name"/> is null), or -1.</summary>
    private readonly record struct TableSource(string? Name, string? Schema, string? Database, int DerivedOpen = -1);

    private struct QueryScope(int outerLookupEnd)
    {
        public int Start = -1;
        public int CaseDepth;
        public int JoinGroupDepth;
        public bool InSourceList;
        public readonly int OuterLookupEnd = outerLookupEnd;
    }

    private static readonly ConcurrentDictionary<string, bool> ReservedKeywordCache = new(StringComparer.OrdinalIgnoreCase);

    private static TableSource? FindAliasSource(
        List<LexToken> tokens,
        int qualifierIndex,
        string remainingBatch,
        string qualifier)
    {
        tokens.AddRange(TokenizeForCompletion(remainingBatch));
        // A SELECT list can reference a later FROM clause. Check the innermost query first.
        var lookupEnd = tokens.Count;
        foreach (var scope in FindQueryScopes(tokens, qualifierIndex))
        {
            if (scope.Start >= 0)
            {
                var scopeLookupEnd = scope.InSourceList ? Math.Min(lookupEnd, qualifierIndex) : lookupEnd;
                if (scopeLookupEnd > scope.Start &&
                    FindAliasInQuery(tokens, scope.Start, scopeLookupEnd, qualifier) is { } source)
                    return source;

                lookupEnd = tokens.Count;
            }

            lookupEnd = Math.Min(lookupEnd, scope.OuterLookupEnd);
        }
        return null;
    }

    private static Stack<QueryScope> FindQueryScopes(List<LexToken> tokens, int before)
    {
        var scopes = new Stack<QueryScope>();
        var scope = new QueryScope(tokens.Count);
        for (var i = 0; i < before; i++)
        {
            var token = tokens[i];
            if (token.Kind == LexTokenKind.OpenParen)
            {
                var previous = i > 0 ? tokens[i - 1] : default;
                var startsSource = StartsSourceList(previous) ||
                    (scope.InSourceList && previous.Kind == LexTokenKind.Comma) ||
                    (scope.JoinGroupDepth > 0 && previous.Kind == LexTokenKind.OpenParen);
                if (startsSource && IsJoinGroupStart(tokens, i))
                {
                    scope.JoinGroupDepth++;
                    continue;
                }

                // A derived table cannot see sibling sources. APPLY can see sources to its left.
                var outerLookupEnd = tokens.Count;
                if (IsWord(previous, "APPLY"))
                    outerLookupEnd = i - 1;
                else if (startsSource)
                    outerLookupEnd = 0;
                else if (scope.InSourceList)
                    outerLookupEnd = i;
                scopes.Push(scope);
                scope = new QueryScope(outerLookupEnd);
            }
            else if (token.Kind == LexTokenKind.CloseParen)
            {
                if (scope.JoinGroupDepth > 0)
                    scope.JoinGroupDepth--;
                else if (scopes.TryPop(out var parent))
                    scope = parent;
            }
            else if (IsWord(token, "SELECT") || IsWord(token, "UPDATE") || IsWord(token, "DELETE"))
            {
                scope = new QueryScope(scope.OuterLookupEnd) { Start = i };
            }
            else if (IsQueryBoundary(token, ref scope.CaseDepth))
            {
                scope = new QueryScope(scope.OuterLookupEnd);
            }
            else if (scope.CaseDepth == 0)
            {
                if (StartsSourceList(token))
                    scope.InSourceList = true;
                else if (EndsSourceList(token))
                {
                    var afterTemporal = scope.InSourceList ? SkipTemporalClause(tokens, i) : i;
                    if (afterTemporal > i && afterTemporal <= before)
                        i = afterTemporal - 1;
                    else
                        scope.InSourceList = false;
                }
            }
        }
        scopes.Push(scope);
        return scopes;
    }

    private static TableSource? FindAliasInQuery(
        List<LexToken> tokens,
        int queryStart,
        int lookupEnd,
        string qualifier)
    {
        var depth = 0;
        var joinGroupDepth = 0;
        var caseDepth = 0;
        var inSourceList = false;
        var withinSourceList = lookupEnd < tokens.Count;
        TableSource? match = null;
        for (var i = queryStart + 1; i < lookupEnd; i++)
        {
            var token = tokens[i];
            if (token.Kind == LexTokenKind.OpenParen)
                depth++;
            else if (token.Kind == LexTokenKind.CloseParen)
            {
                if (depth == 0 && joinGroupDepth > 0)
                {
                    joinGroupDepth--;
                    continue;
                }
                depth--;
            }
            if (depth < 0)
                break;
            if (depth != 0)
                continue;

            if (IsQueryBoundary(token, ref caseDepth))
                break;
            if (caseDepth > 0)
                continue;

            if (EndsSourceList(token))
            {
                var afterTemporal = inSourceList ? SkipTemporalClause(tokens, i) : i;
                if (afterTemporal > i)
                {
                    i = afterTemporal - 1;
                    continue;
                }
                inSourceList = false;
            }

            var nextSource = inSourceList && token.Kind == LexTokenKind.Comma;
            if (StartsSourceList(token) || nextSource)
            {
                inSourceList = true;
                // JOIN and APPLY can only see sources in their own comma-separated join group.
                if (withinSourceList && nextSource)
                    match = null;
                // Parenthesized joins keep their table aliases in the enclosing query.
                while (IsJoinGroupStart(tokens, i + 1))
                {
                    joinGroupDepth++;
                    i++;
                }
                match ??= ReadAliasedTableSource(tokens, i + 1, qualifier);
                if (!withinSourceList && match != null)
                    return match;
            }
        }
        return match;
    }

    private static bool StartsSourceList(LexToken token) =>
        IsWord(token, "FROM") || IsWord(token, "JOIN") || IsWord(token, "APPLY");

    private static bool IsJoinGroupStart(List<LexToken> tokens, int index)
    {
        if (index + 1 >= tokens.Count || tokens[index].Kind != LexTokenKind.OpenParen)
            return false;

        var inner = index;
        while (inner + 1 < tokens.Count && tokens[inner + 1].Kind == LexTokenKind.OpenParen)
            inner++;
        if (inner + 1 >= tokens.Count)
            return false;
        if (!IsWord(tokens[inner + 1], "SELECT") && !IsWord(tokens[inner + 1], "VALUES"))
            return true;
        if (inner == index)
            return false;

        // A nested query can be wrapped in extra parentheses or be the first source in a join.
        var afterQuery = SkipParenthesized(tokens, inner);
        while (inner > index && afterQuery < tokens.Count)
        {
            var next = tokens[afterQuery];
            inner--;
            if (next.Kind == LexTokenKind.CloseParen)
                afterQuery++;
            else if (next.Kind == LexTokenKind.Word && SetOperators.Contains(next.UnquotedText))
                afterQuery = SkipParenthesized(tokens, inner);
            else
                return true;
        }
        return false;
    }

    private static bool EndsSourceList(LexToken token) =>
        token.Kind == LexTokenKind.Word && SourceListTerminators.Contains(token.UnquotedText);

    private static bool IsQueryBoundary(LexToken token, ref int caseDepth)
    {
        if (token.Kind == LexTokenKind.Semicolon)
            return true;
        if (token.Kind != LexTokenKind.Word)
            return false;

        if (IsWord(token, "CASE"))
            caseDepth++;
        if (caseDepth > 0)
        {
            if (IsWord(token, "END"))
            {
                caseDepth--;
                return false;
            }
            if (IsWord(token, "ELSE"))
                return false;
        }

        // SET continues UPDATE and WITH can introduce a table hint.
        return SetOperators.Contains(token.UnquotedText) ||
               (StatementStarters.Contains(token.UnquotedText) && !IsWord(token, "SET") && !IsWord(token, "WITH"));
    }

    private static TableSource? ReadAliasedTableSource(
        List<LexToken> tokens,
        int index,
        string qualifier) =>
        ReadTableSource(tokens, index, out var sourceQualifier) is { } source &&
        string.Equals(sourceQualifier, qualifier, StringComparison.OrdinalIgnoreCase)
            ? source
            : null;

    /// <summary>Reads the table source at <paramref name="index"/> and the name that qualifies its
    /// columns (its alias, or its own name when it has none).</summary>
    private static TableSource? ReadTableSource(List<LexToken> tokens, int index, out string? sourceQualifier)
    {
        sourceQualifier = null;
        if (index >= tokens.Count)
            return null;

        string? name = null;
        string? schema = null;
        string? database = null;
        if (IsSourceIdentifier(tokens[index]))
        {
            name = tokens[index++].UnquotedText;
            while (index < tokens.Count && tokens[index].Kind == LexTokenKind.Dot)
            {
                if (database != null)
                    return null;
                database = schema;
                schema = name;
                index++;
                // Consecutive dots in database..table omit the schema.
                name = index < tokens.Count && IsSourceIdentifier(tokens[index])
                    ? tokens[index++].UnquotedText
                    : null;
            }
            if (name == null)
                return null;

            index = SkipTemporalClause(tokens, index);
        }
        else if (tokens[index].Kind == LexTokenKind.Variable)
            index++;
        else if (tokens[index].Kind != LexTokenKind.OpenParen)
            return null;

        // Local aliases hide outer ones even when their columns are unavailable in the catalog. A table-valued
        // function call keeps its name, so its catalog result columns resolve like a table's.
        var derivedOpen = -1;
        if (index < tokens.Count && tokens[index].Kind == LexTokenKind.OpenParen)
        {
            if (name == null)
                derivedOpen = index;
            index = SkipParenthesized(tokens, index);
        }

        var explicitAlias = index < tokens.Count && IsWord(tokens[index], "AS");
        if (explicitAlias)
            index++;
        sourceQualifier = index < tokens.Count && IsSourceIdentifier(tokens[index])
            ? tokens[index].UnquotedText
            : explicitAlias ? null : name;
        return new TableSource(name, schema, database, derivedOpen);
    }

    private static int SkipParenthesized(List<LexToken> tokens, int index)
    {
        var depth = 0;
        do
        {
            switch (tokens[index++].Kind)
            {
                case LexTokenKind.OpenParen: depth++; break;
                case LexTokenKind.CloseParen: depth--; break;
            }
        } while (depth > 0 && index < tokens.Count);
        return index;
    }

    private static int SkipTemporalClause(List<LexToken> tokens, int index)
    {
        if (index + 2 >= tokens.Count ||
            !IsWord(tokens[index], "FOR") || !IsWord(tokens[index + 1], "SYSTEM_TIME"))
            return index;

        var mode = tokens[index + 2];
        if (IsWord(mode, "ALL"))
            return index + 3;

        if (index + 4 < tokens.Count && IsWord(mode, "AS") &&
            IsWord(tokens[index + 3], "OF") && IsTemporalBound(tokens[index + 4]))
            return index + 5;

        if (index + 5 < tokens.Count && IsTemporalBound(tokens[index + 3]) && IsTemporalBound(tokens[index + 5]))
        {
            var separator = tokens[index + 4];
            if ((IsWord(mode, "FROM") && IsWord(separator, "TO")) ||
                (IsWord(mode, "BETWEEN") && IsWord(separator, "AND")))
                return index + 6;
        }

        if (index + 8 < tokens.Count && IsWord(mode, "CONTAINED") && IsWord(tokens[index + 3], "IN") &&
            tokens[index + 4].Kind == LexTokenKind.OpenParen && IsTemporalBound(tokens[index + 5]) &&
            tokens[index + 6].Kind == LexTokenKind.Comma && IsTemporalBound(tokens[index + 7]) &&
            tokens[index + 8].Kind == LexTokenKind.CloseParen)
            return index + 9;

        return index;
    }

    private static bool IsTemporalBound(LexToken token) =>
        token.Kind is LexTokenKind.String or LexTokenKind.Variable;

    private static bool IsWord(LexToken token, string word) =>
        token.Kind == LexTokenKind.Word && string.Equals(token.UnquotedText, word, StringComparison.OrdinalIgnoreCase);

    private static bool IsSourceIdentifier(LexToken token) =>
        token.Kind == LexTokenKind.QuotedIdentifier ||
        (token.Kind == LexTokenKind.Word && !IsReservedKeyword(token.UnquotedText));

    private static bool IsReservedKeyword(string word) =>
        ReservedKeywordCache.GetOrAdd(word, static candidate =>
        {
            var parser = new TSql170Parser(initialQuotedIdentifiers: true);
            using var reader = new StringReader(candidate);
            var tokens = parser.GetTokenStream(reader, out _);
            return tokens is not [{ TokenType: TSqlTokenType.Identifier }, { TokenType: TSqlTokenType.EndOfFile }];
        });

    private static SqlCompletionContextKind PopulateDotQualifiedCandidates(
        List<string> dotChain,
        ClauseKind clause,
        IntelliSenseCatalogSnapshot? snapshot,
        IntelliSenseDatabaseMetadata? effectiveDb,
        SqlVocabulary vocabulary,
        List<SqlCompletionItem> candidates)
    {
        if (dotChain.Count >= 2)
        {
            var dbName = dotChain[^2];
            var schemaName = dotChain[^1];
            var dbMetadata = ResolveDatabaseMetadata(dbName, snapshot, effectiveDb);
            if (dbMetadata != null)
            {
                AddSchemaObjects(dbMetadata, schemaName, clause, vocabulary, candidates);
                return SqlCompletionContextKind.SchemaObjects;
            }
            return SqlCompletionContextKind.SchemaObjects;
        }

        var qualifier = dotChain[0];

        // 1. Check if qualifier is a schema in the current effective database.
        if (effectiveDb != null && IsKnownSchema(effectiveDb, qualifier))
        {
            AddSchemaObjects(effectiveDb, qualifier, clause, vocabulary, candidates);
            return SqlCompletionContextKind.SchemaObjects;
        }

        // 2. Check if qualifier is a database name.
        if (snapshot != null && IsKnownDatabase(snapshot, qualifier))
        {
            var dbMetadata = ResolveDatabaseMetadata(qualifier, snapshot, effectiveDb);
            if (dbMetadata != null && dbMetadata.Schemas.Count > 0)
            {
                foreach (var schema in dbMetadata.Schemas)
                    AddSchemaItem(schema.Name, vocabulary, candidates);
            }
            else
            {
                AddSchemaItem("dbo", vocabulary, candidates);
            }
            return SqlCompletionContextKind.DatabaseSchemas;
        }

        // 3. Check if qualifier is a table or view in the current effective database.
        if (effectiveDb != null)
        {
            var columns = effectiveDb.GetColumns(qualifier);
            if (columns.Count > 0)
            {
                foreach (var column in columns)
                    AddColumnItem(column, vocabulary, candidates);
                return SqlCompletionContextKind.ObjectMembers;
            }
        }

        return SqlCompletionContextKind.None;
    }

    private static SqlCompletionContextKind PopulateUnqualifiedCandidates(
        ClauseKind clause,
        bool afterObjectInTableSource,
        bool inParenthesizedTableSource,
        List<LexToken> tokens,
        IntelliSenseCatalogSnapshot? snapshot,
        IntelliSenseDatabaseMetadata? effectiveDb,
        SqlVocabulary vocabulary,
        SqlCompletionPolicy policy,
        List<SqlCompletionItem> candidates)
    {
        switch (clause)
        {
            case ClauseKind.TableSource:
                if (afterObjectInTableSource)
                {
                    foreach (var kw in TableSourceFollowUpKeywords)
                        AddKeywordItem(kw, candidates);
                    // Without ';' the next statement can start right after the source.
                    foreach (var kw in StatementStarters)
                        AddKeywordItem(kw, candidates);
                }
                else if (inParenthesizedTableSource)
                {
                    AddKeywordItem("SELECT", candidates);
                    AddKeywordItem("VALUES", candidates);
                }
                AddDatabaseAndSchemaItems(snapshot, effectiveDb, vocabulary, candidates);
                if (effectiveDb != null)
                {
                    foreach (var obj in effectiveDb.Objects)
                    {
                        if (IsTableSourceObject(obj.Kind))
                            AddObjectItem(obj, vocabulary, candidates);
                    }
                }
                return SqlCompletionContextKind.TableSource;

            case ClauseKind.Procedure:
                AddDatabaseAndSchemaItems(snapshot, effectiveDb, vocabulary, candidates);
                if (effectiveDb != null)
                {
                    foreach (var obj in effectiveDb.Objects)
                    {
                        if (IsProcedureObject(obj.Kind))
                            AddObjectItem(obj, vocabulary, candidates);
                    }
                }
                foreach (var proc in vocabulary.StoredProcedures)
                {
                    candidates.Add(new SqlCompletionItem(
                        proc,
                        SqlIdentifierQuoting.FormatForInsertion(proc, isKeyword: false, vocabulary),
                        SqlCompletionItemKind.StoredProcedure,
                        ObjectExplorerIcons.KeyFor(ObjectExplorerNodeKind.StoredProcedure)));
                }
                return SqlCompletionContextKind.Procedure;

            case ClauseKind.ProcedureTarget or ClauseKind.ViewTarget:
                if (effectiveDb != null)
                {
                    foreach (var schema in effectiveDb.Schemas)
                        AddSchemaItem(schema.Name, vocabulary, candidates);
                    foreach (var obj in effectiveDb.Objects)
                    {
                        var include = clause == ClauseKind.ProcedureTarget
                            ? IsProcedureObject(obj.Kind) && !obj.IsSystem
                            : obj.Kind == IntelliSenseObjectKind.View && !obj.IsSystem;
                        if (include)
                            AddObjectItem(obj, vocabulary, candidates);
                    }
                }
                return clause == ClauseKind.ProcedureTarget
                    ? SqlCompletionContextKind.Procedure
                    : SqlCompletionContextKind.TableSource;

            case ClauseKind.Expression:
                foreach (var variable in ExtractDeclaredVariables(tokens))
                {
                    candidates.Add(new SqlCompletionItem(
                        variable,
                        variable,
                        SqlCompletionItemKind.Variable,
                        ObjectExplorerIcons.KeyFor(ObjectExplorerNodeKind.Parameter)));
                }
                if (effectiveDb != null)
                {
                    foreach (var schema in effectiveDb.Schemas)
                        AddSchemaItem(schema.Name, vocabulary, candidates);
                    foreach (var obj in effectiveDb.Objects)
                    {
                        if (IsScalarFunctionObject(obj.Kind))
                            AddObjectItem(obj, vocabulary, candidates);
                    }
                }
                AddBuiltInFunctions(vocabulary, policy, candidates);
                AddVocabularyKeywords(vocabulary, candidates);
                return SqlCompletionContextKind.Expression;

            default:
                AddVocabularyKeywords(vocabulary, candidates);
                return SqlCompletionContextKind.General;
        }
    }

    private static void AddSchemaObjects(
        IntelliSenseDatabaseMetadata db,
        string schemaName,
        ClauseKind clause,
        SqlVocabulary vocabulary,
        List<SqlCompletionItem> candidates)
    {
        var objects = db.GetObjectsInSchema(schemaName);
        foreach (var obj in objects)
        {
            var include = clause switch
            {
                ClauseKind.TableSource => IsTableSourceObject(obj.Kind),
                ClauseKind.Procedure or ClauseKind.ProcedureTarget => IsProcedureObject(obj.Kind),
                ClauseKind.ViewTarget => obj.Kind == IntelliSenseObjectKind.View,
                ClauseKind.Expression => IsScalarFunctionObject(obj.Kind) || IsTableSourceObject(obj.Kind),
                _ => true
            };
            if (include)
                AddObjectItem(obj, vocabulary, candidates);
        }
    }

    private static void AddDatabaseAndSchemaItems(
        IntelliSenseCatalogSnapshot? snapshot,
        IntelliSenseDatabaseMetadata? effectiveDb,
        SqlVocabulary vocabulary,
        List<SqlCompletionItem> candidates)
    {
        if (effectiveDb != null)
        {
            foreach (var schema in effectiveDb.Schemas)
                AddSchemaItem(schema.Name, vocabulary, candidates);
        }
        if (snapshot != null)
        {
            foreach (var dbName in snapshot.Databases)
            {
                candidates.Add(new SqlCompletionItem(
                    dbName,
                    SqlIdentifierQuoting.FormatForInsertion(dbName, isKeyword: false, vocabulary),
                    SqlCompletionItemKind.Database,
                    ObjectExplorerIcons.KeyFor(ObjectExplorerNodeKind.Database)));
            }
        }
    }

    private static void AddSchemaItem(string schemaName, SqlVocabulary vocabulary, List<SqlCompletionItem> candidates) =>
        candidates.Add(new SqlCompletionItem(
            schemaName,
            SqlIdentifierQuoting.FormatForInsertion(schemaName, isKeyword: false, vocabulary),
            SqlCompletionItemKind.Schema,
            ObjectExplorerIcons.KeyFor(ObjectExplorerNodeKind.Schema)));

    private static void AddObjectItem(IntelliSenseObject obj, SqlVocabulary vocabulary, List<SqlCompletionItem> candidates)
    {
        var (kind, iconKey) = MapObjectKind(obj.Kind);
        candidates.Add(new SqlCompletionItem(
            obj.Name,
            SqlIdentifierQuoting.FormatForInsertion(obj.Name, isKeyword: false, vocabulary),
            kind,
            iconKey,
            string.IsNullOrEmpty(obj.SchemaName) ? null : obj.SchemaName));
    }

    private static void AddColumnItem(IntelliSenseColumn column, SqlVocabulary vocabulary, List<SqlCompletionItem> candidates)
    {
        var typeText = column.FormatType();
        var detail = string.IsNullOrEmpty(typeText)
            ? null
            : $"{typeText}, {(column.IsNullable ? "null" : "not null")}";
        candidates.Add(new SqlCompletionItem(
            column.Name,
            SqlIdentifierQuoting.FormatForInsertion(column.Name, isKeyword: false, vocabulary),
            SqlCompletionItemKind.Column,
            ObjectExplorerIcons.KeyFor(ObjectExplorerNodeKind.Column),
            detail));
    }

    private static void AddBuiltInFunctions(
        SqlVocabulary vocabulary,
        SqlCompletionPolicy policy,
        List<SqlCompletionItem> candidates)
    {
        var iconKey = ObjectExplorerIcons.KeyFor(ObjectExplorerNodeKind.ScalarFunction);
        foreach (var fn in vocabulary.SystemFunctions)
        {
            var formatted = policy.UpperCaseBuiltInFunctions ? fn.ToUpperInvariant() : fn.ToLowerInvariant();
            candidates.Add(new SqlCompletionItem(
                formatted,
                formatted,
                SqlCompletionItemKind.SystemFunction,
                iconKey));
        }
    }

    private static void AddVocabularyKeywords(SqlVocabulary vocabulary, List<SqlCompletionItem> candidates)
    {
        foreach (var kw in vocabulary.Keywords)
            AddKeywordItem(kw, candidates);
        foreach (var op in vocabulary.Operators)
        {
            if (op.Length > 0 && char.IsLetter(op[0]))
                AddKeywordItem(op, candidates);
        }
    }

    private static void AddKeywordItem(string keyword, List<SqlCompletionItem> candidates)
    {
        var upper = keyword.ToUpperInvariant();
        candidates.Add(new SqlCompletionItem(
            upper,
            upper,
            SqlCompletionItemKind.Keyword,
            ObjectExplorerIcons.FallbackKey));
    }

    private static (SqlCompletionItemKind Kind, string IconKey) MapObjectKind(IntelliSenseObjectKind kind) => kind switch
    {
        IntelliSenseObjectKind.UserTable => (SqlCompletionItemKind.Table, ObjectExplorerIcons.KeyFor(ObjectExplorerNodeKind.Table)),
        IntelliSenseObjectKind.SystemTable => (SqlCompletionItemKind.SystemTable, ObjectExplorerIcons.KeyFor(ObjectExplorerNodeKind.SystemTable)),
        IntelliSenseObjectKind.View => (SqlCompletionItemKind.View, ObjectExplorerIcons.KeyFor(ObjectExplorerNodeKind.View)),
        IntelliSenseObjectKind.StoredProcedure or
        IntelliSenseObjectKind.ClrStoredProcedure or
        IntelliSenseObjectKind.ExtendedStoredProcedure => (SqlCompletionItemKind.StoredProcedure, ObjectExplorerIcons.KeyFor(ObjectExplorerNodeKind.StoredProcedure)),
        IntelliSenseObjectKind.ScalarFunction or
        IntelliSenseObjectKind.ClrScalarFunction => (SqlCompletionItemKind.ScalarFunction, ObjectExplorerIcons.KeyFor(ObjectExplorerNodeKind.ScalarFunction)),
        IntelliSenseObjectKind.InlineTableValuedFunction or
        IntelliSenseObjectKind.TableValuedFunction or
        IntelliSenseObjectKind.ClrTableValuedFunction => (SqlCompletionItemKind.TableValuedFunction, ObjectExplorerIcons.KeyFor(ObjectExplorerNodeKind.TableValuedFunction)),
        IntelliSenseObjectKind.Synonym => (SqlCompletionItemKind.Synonym, ObjectExplorerIcons.KeyFor(ObjectExplorerNodeKind.Synonym)),
        _ => (SqlCompletionItemKind.Table, ObjectExplorerIcons.FallbackKey)
    };

    private static bool IsTableSourceObject(IntelliSenseObjectKind kind) => kind is
        IntelliSenseObjectKind.UserTable or
        IntelliSenseObjectKind.SystemTable or
        IntelliSenseObjectKind.View or
        IntelliSenseObjectKind.InlineTableValuedFunction or
        IntelliSenseObjectKind.TableValuedFunction or
        IntelliSenseObjectKind.ClrTableValuedFunction or
        IntelliSenseObjectKind.Synonym;

    private static bool IsProcedureObject(IntelliSenseObjectKind kind) => kind is
        IntelliSenseObjectKind.StoredProcedure or
        IntelliSenseObjectKind.ClrStoredProcedure or
        IntelliSenseObjectKind.ExtendedStoredProcedure;

    private static bool IsScalarFunctionObject(IntelliSenseObjectKind kind) => kind is
        IntelliSenseObjectKind.ScalarFunction or
        IntelliSenseObjectKind.ClrScalarFunction;

    private static bool IsKnownSchema(IntelliSenseDatabaseMetadata db, string name)
    {
        foreach (var schema in db.Schemas)
        {
            if (string.Equals(schema.Name, name, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return db.GetObjectsInSchema(name).Count > 0;
    }

    private static bool IsKnownDatabase(IntelliSenseCatalogSnapshot snapshot, string name)
    {
        if (snapshot.LoadedDatabases.ContainsKey(name))
            return true;
        foreach (var db in snapshot.Databases)
        {
            if (string.Equals(db, name, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static IntelliSenseDatabaseMetadata? ResolveDatabaseMetadata(
        string databaseName,
        IntelliSenseCatalogSnapshot? snapshot,
        IntelliSenseDatabaseMetadata? effectiveDb)
    {
        if (effectiveDb != null &&
            string.Equals(effectiveDb.DatabaseName, databaseName, StringComparison.OrdinalIgnoreCase))
            return effectiveDb;

        return snapshot?.TryGetDatabase(databaseName);
    }

    private static IReadOnlyList<SqlCompletionItem> FilterAndRank(
        List<SqlCompletionItem> candidates,
        string filterText,
        SqlCompletionContextKind contextKind,
        SqlCompletionPolicy policy)
    {
        // Deduplicate by (Label, Kind) case-insensitively.
        var seen = new HashSet<(string Label, SqlCompletionItemKind Kind)>(LabelKindComparer.Instance);
        var ranked = new List<(SqlCompletionItem Item, int MatchRank, int KindRank)>(candidates.Count);

        foreach (var item in candidates)
        {
            if (!seen.Add((item.Label, item.Kind)))
                continue;

            int matchRank;
            if (string.IsNullOrEmpty(filterText))
            {
                matchRank = 0;
            }
            else if (string.Equals(item.Label, filterText, StringComparison.OrdinalIgnoreCase))
            {
                matchRank = 0;
            }
            else if (item.Label.StartsWith(filterText, StringComparison.OrdinalIgnoreCase))
            {
                matchRank = 1;
            }
            else if (policy.UseContainsFilter &&
                     item.Label.Contains(filterText, StringComparison.OrdinalIgnoreCase))
            {
                matchRank = 2;
            }
            else
            {
                continue;
            }

            ranked.Add((item, matchRank, KindPriority(item.Kind, contextKind)));
        }

        ranked.Sort((a, b) =>
        {
            var cmp = a.MatchRank.CompareTo(b.MatchRank);
            if (cmp != 0)
                return cmp;
            cmp = a.KindRank.CompareTo(b.KindRank);
            if (cmp != 0)
                return cmp;
            return StringComparer.OrdinalIgnoreCase.Compare(a.Item.Label, b.Item.Label);
        });

        var result = new SqlCompletionItem[ranked.Count];
        for (var i = 0; i < ranked.Count; i++)
            result[i] = ranked[i].Item;
        return result;
    }

    private static int KindPriority(SqlCompletionItemKind kind, SqlCompletionContextKind context) => context switch
    {
        SqlCompletionContextKind.SchemaObjects or SqlCompletionContextKind.TableSource => kind switch
        {
            SqlCompletionItemKind.Table or SqlCompletionItemKind.View or SqlCompletionItemKind.TableValuedFunction or SqlCompletionItemKind.Synonym => 0,
            SqlCompletionItemKind.Schema => 1,
            SqlCompletionItemKind.Database => 2,
            SqlCompletionItemKind.SystemTable => 3,
            _ => 4
        },
        SqlCompletionContextKind.Procedure => kind switch
        {
            SqlCompletionItemKind.StoredProcedure => 0,
            SqlCompletionItemKind.Schema => 1,
            SqlCompletionItemKind.Database => 2,
            _ => 3
        },
        SqlCompletionContextKind.Expression => kind switch
        {
            SqlCompletionItemKind.Column or SqlCompletionItemKind.Variable => 0,
            SqlCompletionItemKind.Table or SqlCompletionItemKind.SystemTable or SqlCompletionItemKind.View or SqlCompletionItemKind.TableValuedFunction or SqlCompletionItemKind.Synonym => 1,
            SqlCompletionItemKind.ScalarFunction or SqlCompletionItemKind.SystemFunction => 2,
            SqlCompletionItemKind.Schema => 3,
            SqlCompletionItemKind.Keyword => 4,
            _ => 5
        },
        SqlCompletionContextKind.DataType => kind == SqlCompletionItemKind.DataType ? 0 : 1,
        SqlCompletionContextKind.Columns => kind == SqlCompletionItemKind.Column ? 0 : 1,
        _ => 0
    };

    private static List<string> ExtractDotQualifierChain(List<LexToken> tokens, out int tokensBeforeChain)
    {
        var chain = new List<string>();
        tokensBeforeChain = tokens.Count;
        var index = tokens.Count - 1;
        if (index < 0 || tokens[index].Kind != LexTokenKind.Dot)
            return chain;

        while (index >= 1 && tokens[index].Kind == LexTokenKind.Dot)
        {
            var idToken = tokens[index - 1];
            if (idToken.Kind is not (LexTokenKind.Word or LexTokenKind.QuotedIdentifier))
                break;

            chain.Add(idToken.UnquotedText);
            tokensBeforeChain = index - 1;
            index -= 2;
        }

        chain.Reverse();
        return chain;
    }

    private static ClauseKind DetectClause(List<LexToken> tokens, int limit, out bool afterObjectInTableSource) =>
        DetectClause(tokens, limit, out afterObjectInTableSource, out _);

    private static ClauseKind DetectClause(
        List<LexToken> tokens,
        int limit,
        out bool afterObjectInTableSource,
        out bool inParenthesizedTableSource)
    {
        afterObjectInTableSource = false;
        inParenthesizedTableSource = false;
        if (limit <= 0)
            return ClauseKind.General;

        // Scan backward within the current statement (stopping at ';').
        var parenDepth = 0;
        var identifiersSeen = 0;
        var sawTrailingComma = false;

        for (var i = limit - 1; i >= 0; i--)
        {
            var token = tokens[i];
            if (token.Kind == LexTokenKind.Semicolon)
                break;

            if (token.Kind == LexTokenKind.CloseParen)
            {
                parenDepth++;
                continue;
            }
            if (token.Kind == LexTokenKind.OpenParen)
            {
                if (parenDepth > 0)
                {
                    parenDepth--;
                    if (parenDepth == 0)
                        identifiersSeen++;
                    continue;
                }
                if (DetectClause(tokens, i, out var beforeParenAfterObject, out _) == ClauseKind.TableSource &&
                    !beforeParenAfterObject)
                {
                    afterObjectInTableSource = identifiersSeen > 0 && !sawTrailingComma;
                    inParenthesizedTableSource = identifiersSeen == 0 && !sawTrailingComma;
                    return ClauseKind.TableSource;
                }
                // Inside an open parenthesis, e.g. WHERE (| or func(|
                return ClauseKind.Expression;
            }
            if (parenDepth > 0)
                continue;

            if (token.Kind == LexTokenKind.Comma)
            {
                if (identifiersSeen == 0)
                    sawTrailingComma = true;
                continue;
            }

            if (token.Kind == LexTokenKind.Operator)
            {
                // EXEC @rc = procedure; once the procedure is named, the procedure position has passed.
                if (token.RawText == "=" && i >= 2 && tokens[i - 1].Kind == LexTokenKind.Variable &&
                    tokens[i - 2].Kind == LexTokenKind.Word && ProcedureIntroducers.Contains(tokens[i - 2].UnquotedText))
                    return HasExecTarget(tokens, i - 2, limit) ? ClauseKind.General : ClauseKind.Procedure;
                return ClauseKind.Expression;
            }

            if (token.Kind == LexTokenKind.Word)
            {
                var word = token.UnquotedText;

                if (TableSourceIntroducers.Contains(word))
                {
                    afterObjectInTableSource = identifiersSeen > 0 && !sawTrailingComma;
                    return ClauseKind.TableSource;
                }

                if (ProcedureIntroducers.Contains(word))
                {
                    // Once EXEC names its procedure, later text (arguments or, without ';', the next
                    // statement) is no longer a procedure-name position.
                    return HasExecTarget(tokens, i, limit) ? ClauseKind.General : ClauseKind.Procedure;
                }

                if (identifiersSeen == 0 && DetectObjectTarget(tokens, i) is { } target)
                    return target;

                if (string.Equals(word, "TABLE", StringComparison.OrdinalIgnoreCase) && i > 0 &&
                    tokens[i - 1].Kind == LexTokenKind.Word &&
                    (string.Equals(tokens[i - 1].UnquotedText, "TRUNCATE", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(tokens[i - 1].UnquotedText, "DROP", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(tokens[i - 1].UnquotedText, "ALTER", StringComparison.OrdinalIgnoreCase)))
                {
                    return ClauseKind.TableSource;
                }

                if (string.Equals(word, "DELETE", StringComparison.OrdinalIgnoreCase))
                    return ClauseKind.TableSource;

                if (ExpressionIntroducers.Contains(word))
                    return ClauseKind.Expression;

                if (StatementStarters.Contains(word))
                    return ClauseKind.General;

                identifiersSeen++;
            }
            else if (token.Kind == LexTokenKind.QuotedIdentifier)
            {
                identifiersSeen++;
            }
        }

        return ClauseKind.General;
    }

    /// <summary>True when the EXEC at <paramref name="execIndex"/> is followed, before
    /// <paramref name="limit"/>, by its target: a procedure name, a variable holding one, or a
    /// parenthesized string. <c>EXEC @rc =</c> alone has no target yet.</summary>
    private static bool HasExecTarget(List<LexToken> tokens, int execIndex, int limit)
    {
        var i = execIndex + 1;
        if (i + 1 < limit && tokens[i].Kind == LexTokenKind.Variable && IsOperator(tokens[i + 1], "="))
            i += 2;
        return i < limit;
    }

    /// <summary>Clauses that name an existing object: INSERT |, REFERENCES |, ALTER/DROP PROCEDURE |,
    /// ALTER/DROP VIEW | and DROP ... IF EXISTS |.</summary>
    private static ClauseKind? DetectObjectTarget(List<LexToken> tokens, int index)
    {
        var token = tokens[index];
        if (IsWord(token, "INSERT") || IsWord(token, "REFERENCES"))
            return ClauseKind.TableSource;

        var kindIndex = index;
        if (IsWord(token, "EXISTS") && index >= 3 && IsWord(tokens[index - 1], "IF") && IsWord(tokens[index - 3], "DROP"))
            kindIndex = index - 2;
        else if (index == 0 || !(IsWord(tokens[index - 1], "ALTER") || IsWord(tokens[index - 1], "DROP")))
            return null;

        var kind = tokens[kindIndex];
        if (IsWord(kind, "PROC") || IsWord(kind, "PROCEDURE"))
            return ClauseKind.ProcedureTarget;
        if (IsWord(kind, "VIEW"))
            return ClauseKind.ViewTarget;
        if (IsWord(kind, "TABLE") && kindIndex != index)
            return ClauseKind.TableSource;
        return null;
    }

    private static ClauseKind DetectClause(List<LexToken> tokens, out bool afterObjectInTableSource) =>
        DetectClause(tokens, tokens.Count, out afterObjectInTableSource);

    private static IReadOnlyList<string> ExtractDeclaredVariables(List<LexToken> tokens)
    {
        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (var i = 0; i < tokens.Count; i++)
        {
            if (tokens[i].Kind == LexTokenKind.Word &&
                string.Equals(tokens[i].UnquotedText, "DECLARE", StringComparison.OrdinalIgnoreCase))
            {
                // Collect @var identifiers in this DECLARE statement until ';' or next statement starter.
                for (var j = i + 1; j < tokens.Count; j++)
                {
                    if (tokens[j].Kind == LexTokenKind.Semicolon)
                        break;
                    if (tokens[j].Kind == LexTokenKind.Word && StatementStarters.Contains(tokens[j].UnquotedText))
                        break;
                    if (tokens[j].Kind == LexTokenKind.Variable &&
                        tokens[j].RawText.Length > 1 &&
                        tokens[j].RawText[1] != '@' &&
                        seen.Add(tokens[j].RawText))
                    {
                        result.Add(tokens[j].RawText);
                    }
                }
            }
        }

        return result;
    }

    private static bool IsInsideUnsupportedBody(List<LexToken> tokens)
    {
        // QE-004 §7 Scope: Inside the body of CREATE/ALTER FUNCTION, no IntelliSense is offered.
        for (var i = 0; i < tokens.Count - 1; i++)
        {
            if (tokens[i].Kind != LexTokenKind.Word)
                continue;

            var w = tokens[i].UnquotedText;
            if (!string.Equals(w, "CREATE", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(w, "ALTER", StringComparison.OrdinalIgnoreCase))
                continue;

            var nextIdx = i + 1;
            if (nextIdx + 1 < tokens.Count &&
                tokens[nextIdx].Kind == LexTokenKind.Word &&
                string.Equals(tokens[nextIdx].UnquotedText, "OR", StringComparison.OrdinalIgnoreCase) &&
                tokens[nextIdx + 1].Kind == LexTokenKind.Word &&
                string.Equals(tokens[nextIdx + 1].UnquotedText, "ALTER", StringComparison.OrdinalIgnoreCase))
            {
                nextIdx += 2;
            }

            if (nextIdx < tokens.Count &&
                tokens[nextIdx].Kind == LexTokenKind.Word &&
                string.Equals(tokens[nextIdx].UnquotedText, "FUNCTION", StringComparison.OrdinalIgnoreCase))
            {
                // Once AS or BEGIN appears after CREATE/ALTER FUNCTION, we are inside the body.
                for (var j = nextIdx + 1; j < tokens.Count; j++)
                {
                    if (tokens[j].Kind == LexTokenKind.Word &&
                        (string.Equals(tokens[j].UnquotedText, "AS", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(tokens[j].UnquotedText, "BEGIN", StringComparison.OrdinalIgnoreCase)))
                        return true;
                }
            }
        }

        return false;
    }

    private static (int Start, int End) FindCurrentBatch(string scriptText, int offset, string batchSeparator)
    {
        var batches = BatchSplitter.Split(
            scriptText,
            string.IsNullOrWhiteSpace(batchSeparator) ? BatchSplitter.DefaultSeparator : batchSeparator);

        foreach (var batch in batches)
        {
            if (batch.Start > offset)
                break;
            if (offset <= batch.Start + batch.Length)
                return (batch.Start, batch.Start + batch.Length);
        }
        return (offset, offset);
    }

    private static bool IsInsideCommentOrString(string text, int caretOffset)
    {
        var state = SqlLexState.Initial;
        var pos = 0;
        while (pos < caretOffset)
        {
            var lineEnd = text.IndexOfAny(['\r', '\n'], pos);
            if (lineEnd < 0 || lineEnd >= caretOffset)
            {
                var linePrefix = text.AsSpan(pos, caretOffset - pos);
                return IsCaretInCommentOrStringOnLine(linePrefix, state);
            }

            var lineSpan = text.AsSpan(pos, lineEnd - pos);
            state = SqlTokenizer.ScanLineState(lineSpan, state);

            pos = lineEnd + 1;
            if (text[lineEnd] == '\r' && pos < text.Length && text[pos] == '\n')
                pos++;
        }

        return state.Mode is SqlLexMode.BlockComment or SqlLexMode.String;
    }

    private static bool IsCaretInCommentOrStringOnLine(ReadOnlySpan<char> linePrefix, SqlLexState startState)
    {
        var mode = startState.Mode;
        var depth = startState.CommentDepth;
        var i = 0;

        while (i < linePrefix.Length)
        {
            switch (mode)
            {
                case SqlLexMode.BlockComment:
                    if (linePrefix[i] == '/' && i + 1 < linePrefix.Length && linePrefix[i + 1] == '*')
                    {
                        depth++;
                        i += 2;
                    }
                    else if (linePrefix[i] == '*' && i + 1 < linePrefix.Length && linePrefix[i + 1] == '/')
                    {
                        depth--;
                        i += 2;
                        if (depth <= 0)
                        {
                            mode = SqlLexMode.Code;
                            depth = 0;
                        }
                    }
                    else
                    {
                        i++;
                    }
                    break;

                case SqlLexMode.String:
                    if (linePrefix[i] == '\'')
                    {
                        if (i + 1 < linePrefix.Length && linePrefix[i + 1] == '\'')
                            i += 2;
                        else
                        {
                            mode = SqlLexMode.Code;
                            i++;
                        }
                    }
                    else
                    {
                        i++;
                    }
                    break;

                case SqlLexMode.QuotedIdentifier:
                    if (linePrefix[i] == '"')
                    {
                        if (i + 1 < linePrefix.Length && linePrefix[i + 1] == '"')
                            i += 2;
                        else
                        {
                            mode = SqlLexMode.Code;
                            i++;
                        }
                    }
                    else
                    {
                        i++;
                    }
                    break;

                case SqlLexMode.BracketIdentifier:
                    if (linePrefix[i] == ']')
                    {
                        if (i + 1 < linePrefix.Length && linePrefix[i + 1] == ']')
                            i += 2;
                        else
                        {
                            mode = SqlLexMode.Code;
                            i++;
                        }
                    }
                    else
                    {
                        i++;
                    }
                    break;

                default:
                    var c = linePrefix[i];
                    var next = i + 1 < linePrefix.Length ? linePrefix[i + 1] : '\0';
                    if (c == '-' && next == '-')
                        return true;
                    if (c == '/' && next == '*')
                    {
                        mode = SqlLexMode.BlockComment;
                        depth = 1;
                        i += 2;
                    }
                    else if (c == '\'')
                    {
                        mode = SqlLexMode.String;
                        i++;
                    }
                    else if (c == '"')
                    {
                        mode = SqlLexMode.QuotedIdentifier;
                        i++;
                    }
                    else if (c == '[')
                    {
                        mode = SqlLexMode.BracketIdentifier;
                        i++;
                    }
                    else
                    {
                        i++;
                    }
                    break;
            }
        }

        return mode is SqlLexMode.BlockComment or SqlLexMode.String;
    }

    private static (int ReplaceStart, int ReplaceLength, string FilterText, bool IsNumericLiteral)
        ExtractReplacementSpan(string text, int caretOffset)
    {
        var lineStart = caretOffset;
        while (lineStart > 0 && text[lineStart - 1] is not ('\r' or '\n'))
            lineStart--;

        var lineEnd = caretOffset;
        while (lineEnd < text.Length && text[lineEnd] is not ('\r' or '\n'))
            lineEnd++;

        // Check if caret is inside a [bracketed] or "double-quoted" identifier on the current line.
        var mode = SqlLexMode.Code;
        var commentDepth = 0;
        var delimStart = -1;
        for (var i = lineStart; i < caretOffset;)
        {
            switch (mode)
            {
                case SqlLexMode.BlockComment:
                    if (text[i] == '/' && i + 1 < caretOffset && text[i + 1] == '*')
                    {
                        commentDepth++;
                        i += 2;
                    }
                    else if (text[i] == '*' && i + 1 < caretOffset && text[i + 1] == '/')
                    {
                        commentDepth--;
                        i += 2;
                        if (commentDepth <= 0)
                        {
                            mode = SqlLexMode.Code;
                            commentDepth = 0;
                        }
                    }
                    else
                    {
                        i++;
                    }
                    break;

                case SqlLexMode.String:
                    if (text[i] == '\'')
                    {
                        if (i + 1 < caretOffset && text[i + 1] == '\'')
                            i += 2;
                        else
                        {
                            mode = SqlLexMode.Code;
                            i++;
                        }
                    }
                    else
                    {
                        i++;
                    }
                    break;

                case SqlLexMode.BracketIdentifier:
                    if (text[i] == ']')
                    {
                        if (i + 1 < caretOffset && text[i + 1] == ']')
                            i += 2;
                        else
                        {
                            mode = SqlLexMode.Code;
                            delimStart = -1;
                            i++;
                        }
                    }
                    else
                    {
                        i++;
                    }
                    break;

                case SqlLexMode.QuotedIdentifier:
                    if (text[i] == '"')
                    {
                        if (i + 1 < caretOffset && text[i + 1] == '"')
                            i += 2;
                        else
                        {
                            mode = SqlLexMode.Code;
                            delimStart = -1;
                            i++;
                        }
                    }
                    else
                    {
                        i++;
                    }
                    break;

                default:
                    var c = text[i];
                    var next = i + 1 < caretOffset ? text[i + 1] : '\0';
                    if (c == '/' && next == '*')
                    {
                        mode = SqlLexMode.BlockComment;
                        commentDepth = 1;
                        i += 2;
                    }
                    else if (c == '\'')
                    {
                        mode = SqlLexMode.String;
                        i++;
                    }
                    else if (c == '[')
                    {
                        mode = SqlLexMode.BracketIdentifier;
                        delimStart = i;
                        i++;
                    }
                    else if (c == '"')
                    {
                        mode = SqlLexMode.QuotedIdentifier;
                        delimStart = i;
                        i++;
                    }
                    else
                    {
                        i++;
                    }
                    break;
            }
        }

        if (delimStart >= 0 && mode is SqlLexMode.BracketIdentifier or SqlLexMode.QuotedIdentifier)
        {
            var closeChar = mode == SqlLexMode.BracketIdentifier ? ']' : '"';
            var escapedClose = mode == SqlLexMode.BracketIdentifier ? "]]" : "\"\"";
            var closeStr = mode == SqlLexMode.BracketIdentifier ? "]" : "\"";
            var rawFilter = text[(delimStart + 1)..caretOffset].Replace(escapedClose, closeStr, StringComparison.Ordinal);
            var end = caretOffset;
            for (var i = caretOffset; i < lineEnd; i++)
            {
                if (mode == SqlLexMode.BracketIdentifier && text[i] == '[')
                    break;
                if (text[i] == closeChar)
                {
                    if (i + 1 < lineEnd && text[i + 1] == closeChar)
                    {
                        i++;
                        continue;
                    }
                    end = i + 1;
                    break;
                }
            }
            return (delimStart, end - delimStart, rawFilter, false);
        }

        var start = caretOffset;
        while (start > lineStart && IsIdentifierPartChar(text[start - 1]))
            start--;

        var identifierEnd = caretOffset;
        while (identifierEnd < lineEnd && IsIdentifierPartChar(text[identifierEnd]))
            identifierEnd++;

        var filterLength = caretOffset - start;
        var replaceLength = identifierEnd - start;
        if (replaceLength == 0)
            return (caretOffset, 0, string.Empty, false);

        var slice = text.Substring(start, filterLength);
        var allDigits = true;
        for (var i = start; i < identifierEnd; i++)
        {
            if (!char.IsAsciiDigit(text[i]))
            {
                allDigits = false;
                break;
            }
        }

        return (start, replaceLength, slice, allDigits);
    }

    private static List<LexToken> TokenizeForCompletion(string sql)
    {
        var tokens = new List<LexToken>();
        var i = 0;
        var len = sql.Length;

        while (i < len)
        {
            var c = sql[i];
            if (char.IsWhiteSpace(c))
            {
                i++;
                continue;
            }

            var next = i + 1 < len ? sql[i + 1] : '\0';

            // Line comment
            if (c == '-' && next == '-')
            {
                i += 2;
                while (i < len && sql[i] is not ('\r' or '\n'))
                    i++;
                continue;
            }

            // Nested block comment
            if (c == '/' && next == '*')
            {
                i += 2;
                var depth = 1;
                while (i < len && depth > 0)
                {
                    if (sql[i] == '/' && i + 1 < len && sql[i + 1] == '*')
                    {
                        depth++;
                        i += 2;
                    }
                    else if (sql[i] == '*' && i + 1 < len && sql[i + 1] == '/')
                    {
                        depth--;
                        i += 2;
                    }
                    else
                    {
                        i++;
                    }
                }
                continue;
            }

            // String literal
            if (c == '\'' || ((c is 'N' or 'n') && next == '\''))
            {
                var start = i;
                i += c == '\'' ? 1 : 2;
                while (i < len)
                {
                    if (sql[i] == '\'')
                    {
                        if (i + 1 < len && sql[i + 1] == '\'')
                            i += 2;
                        else
                        {
                            i++;
                            break;
                        }
                    }
                    else
                    {
                        i++;
                    }
                }
                var raw = sql[start..i];
                tokens.Add(new LexToken(start, i - start, LexTokenKind.String, raw, raw));
                continue;
            }

            // Bracketed identifier [...]
            if (c == '[')
            {
                var start = i++;
                while (i < len)
                {
                    if (sql[i] == ']')
                    {
                        if (i + 1 < len && sql[i + 1] == ']')
                            i += 2;
                        else
                        {
                            i++;
                            break;
                        }
                    }
                    else
                    {
                        i++;
                    }
                }
                var raw = sql[start..i];
                var inner = raw.Length >= 2 && raw[^1] == ']' ? raw[1..^1] : raw[1..];
                tokens.Add(new LexToken(start, i - start, LexTokenKind.QuotedIdentifier, raw,
                    inner.Replace("]]", "]", StringComparison.Ordinal)));
                continue;
            }

            // Double-quoted identifier "..."
            if (c == '"')
            {
                var start = i++;
                while (i < len)
                {
                    if (sql[i] == '"')
                    {
                        if (i + 1 < len && sql[i + 1] == '"')
                            i += 2;
                        else
                        {
                            i++;
                            break;
                        }
                    }
                    else
                    {
                        i++;
                    }
                }
                var raw = sql[start..i];
                var inner = raw.Length >= 2 && raw[^1] == '"' ? raw[1..^1] : raw[1..];
                tokens.Add(new LexToken(start, i - start, LexTokenKind.QuotedIdentifier, raw,
                    inner.Replace("\"\"", "\"", StringComparison.Ordinal)));
                continue;
            }

            // Variable @var / @@var
            if (c == '@')
            {
                var start = i++;
                if (i < len && sql[i] == '@')
                    i++;
                while (i < len && IsIdentifierPartChar(sql[i]))
                    i++;
                var raw = sql[start..i];
                tokens.Add(new LexToken(start, i - start, LexTokenKind.Variable, raw, raw));
                continue;
            }

            // Number
            if (char.IsAsciiDigit(c))
            {
                var start = i++;
                while (i < len && (char.IsAsciiDigit(sql[i]) || sql[i] == '.'))
                    i++;
                var raw = sql[start..i];
                tokens.Add(new LexToken(start, i - start, LexTokenKind.Number, raw, raw));
                continue;
            }

            // Word / identifier / temp table (#temp)
            if (char.IsLetter(c) || c is '_' or '#')
            {
                var start = i++;
                while (i < len && IsIdentifierPartChar(sql[i]))
                    i++;
                var raw = sql[start..i];
                tokens.Add(new LexToken(start, i - start, LexTokenKind.Word, raw, raw));
                continue;
            }

            // Punctuation & operators
            var punctKind = c switch
            {
                '.' => LexTokenKind.Dot,
                ',' => LexTokenKind.Comma,
                '(' => LexTokenKind.OpenParen,
                ')' => LexTokenKind.CloseParen,
                ';' => LexTokenKind.Semicolon,
                _ => LexTokenKind.Operator
            };
            var textChar = sql.Substring(i, 1);
            tokens.Add(new LexToken(i, 1, punctKind, textChar, textChar));
            i++;
        }

        return tokens;
    }

    private static bool IsIdentifierTriggerChar(char c) =>
        char.IsLetter(c) || c is '_' or '@' or '#';

    private static bool IsIdentifierPartChar(char c) =>
        char.IsLetterOrDigit(c) || c is '_' or '$' or '#' or '@';

    private sealed class LabelKindComparer : IEqualityComparer<(string Label, SqlCompletionItemKind Kind)>
    {
        public static LabelKindComparer Instance { get; } = new();

        public bool Equals((string Label, SqlCompletionItemKind Kind) x, (string Label, SqlCompletionItemKind Kind) y) =>
            x.Kind == y.Kind && string.Equals(x.Label, y.Label, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode((string Label, SqlCompletionItemKind Kind) obj) =>
            HashCode.Combine(StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Label), obj.Kind);
    }
}
