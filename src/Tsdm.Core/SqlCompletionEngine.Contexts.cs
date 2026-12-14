namespace Tsdm.Core;

// Grammar positions that take one specific kind of name (QE-004 §7 Completion list 2): USE, data types,
// column lists, UPDATE SET targets, OUTPUT inserted./deleted., EXEC parameters, columns of the query's
// sources in expressions and common table expressions.
public static partial class SqlCompletionEngine
{
    private const int SysSchemaId = 4;

    /// <summary>System type names offered when the metadata cache has not loaded <c>sys.types</c> yet.</summary>
    private static readonly string[] FallbackSystemTypes =
    [
        "bigint", "binary", "bit", "char", "date", "datetime", "datetime2", "datetimeoffset", "decimal",
        "float", "geography", "geometry", "hierarchyid", "image", "int", "money", "nchar", "ntext",
        "numeric", "nvarchar", "real", "smalldatetime", "smallint", "smallmoney", "sql_variant", "sysname",
        "text", "time", "timestamp", "tinyint", "uniqueidentifier", "varbinary", "varchar", "xml"
    ];

    private static readonly HashSet<string> DmlStatementWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "INSERT", "UPDATE", "DELETE", "MERGE"
    };

    private static readonly HashSet<string> SelectListTerminators = new(StringComparer.OrdinalIgnoreCase)
    {
        "FROM", "INTO", "WHERE", "GROUP", "HAVING", "ORDER", "UNION", "EXCEPT", "INTERSECT", "OPTION", "FOR"
    };

    private enum TypePosition
    {
        None,
        /// <summary><c>CAST(x AS |</c>, <c>CONVERT(|</c>: scalar types only.</summary>
        Conversion,
        /// <summary>Column definitions: scalar types, or AS for a computed column.</summary>
        Column,
        /// <summary><c>DECLARE @v |</c> and procedure or function parameters: scalar and table types.</summary>
        Declaration
    }

    private static bool TryPopulateGrammarContext(
        List<LexToken> tokens,
        int before,
        List<string> dotChain,
        List<LexToken> allTokens,
        string filterText,
        IntelliSenseCatalogSnapshot? snapshot,
        IntelliSenseDatabaseMetadata? effectiveDb,
        IReadOnlyDictionary<string, IReadOnlyList<string>> ctes,
        SqlVocabulary vocabulary,
        List<SqlCompletionItem> candidates,
        out SqlCompletionContextKind contextKind)
    {
        contextKind = SqlCompletionContextKind.None;
        if (dotChain.Count > 1)
            return false;

        var typePosition = DetectTypePosition(tokens, before);
        if (typePosition != TypePosition.None)
        {
            AddDataTypeItems(effectiveDb, dotChain.Count == 1 ? dotChain[0] : null,
                typePosition == TypePosition.Declaration, vocabulary, candidates);
            if (dotChain.Count == 0)
                AddTypePositionKeywords(tokens, before, typePosition, candidates);
            contextKind = SqlCompletionContextKind.DataType;
            return true;
        }

        if (dotChain.Count == 1)
        {
            if ((string.Equals(dotChain[0], "inserted", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(dotChain[0], "deleted", StringComparison.OrdinalIgnoreCase)) &&
                FindDmlTarget(tokens, before, allTokens, requireOutput: true) is { } outputTarget)
            {
                AddSourceColumns(outputTarget, ctes, snapshot, effectiveDb, vocabulary, candidates);
                contextKind = SqlCompletionContextKind.ObjectMembers;
                return true;
            }
            return false;
        }

        // USE database_name (not USE HINT/USE PLAN inside OPTION).
        if (before > 0 && IsWord(tokens[before - 1], "USE") &&
            (before == 1 || tokens[before - 2].Kind is not (LexTokenKind.OpenParen or LexTokenKind.Comma)))
        {
            AddDatabaseItems(snapshot, vocabulary, candidates);
            contextKind = SqlCompletionContextKind.Database;
            return true;
        }

        if (TryFindColumnListOwner(tokens, before, allTokens, out var owner, out var definedColumns))
        {
            if (definedColumns != null)
            {
                foreach (var column in definedColumns)
                    AddNamedColumnItem(column, vocabulary, candidates);
            }
            else if (owner is { } table)
            {
                AddSourceColumns(table, ctes, snapshot, effectiveDb, vocabulary, candidates);
            }
            contextKind = SqlCompletionContextKind.Columns;
            return true;
        }

        if (FindUpdateSetTarget(tokens, before, allTokens) is { } setTarget)
        {
            AddSourceColumns(setTarget, ctes, snapshot, effectiveDb, vocabulary, candidates);
            AddVariableItems(tokens, candidates);
            contextKind = SqlCompletionContextKind.Columns;
            return true;
        }

        if ((filterText.Length == 0 || filterText[0] == '@') &&
            TryAddExecParameters(tokens, before, snapshot, effectiveDb, candidates))
        {
            contextKind = SqlCompletionContextKind.Parameters;
            return true;
        }

        return false;
    }

    // ---- Data types ----

    private static TypePosition DetectTypePosition(List<LexToken> tokens, int before)
    {
        if (before <= 0)
            return TypePosition.None;

        var prev = tokens[before - 1];
        if (prev.Kind == LexTokenKind.OpenParen && before >= 2 &&
            (IsWord(tokens[before - 2], "CONVERT") || IsWord(tokens[before - 2], "TRY_CONVERT")))
            return TypePosition.Conversion;

        if (IsWord(prev, "AS"))
        {
            var open = FindUnclosedParen(tokens, before - 1);
            if (open > 0 && (IsWord(tokens[open - 1], "CAST") || IsWord(tokens[open - 1], "TRY_CAST")))
                return TypePosition.Conversion;
            if (before >= 2 && tokens[before - 2].Kind == LexTokenKind.Variable &&
                IsVariableDeclaration(tokens, before - 2))
                return TypePosition.Declaration;
            return TypePosition.None;
        }

        if (prev.Kind == LexTokenKind.Variable)
            return IsVariableDeclaration(tokens, before - 1) ? TypePosition.Declaration : TypePosition.None;

        if (IsSourceIdentifier(prev) && before >= 2)
        {
            var lead = tokens[before - 2];
            if (lead.Kind is LexTokenKind.OpenParen or LexTokenKind.Comma)
            {
                var open = lead.Kind == LexTokenKind.OpenParen ? before - 2 : FindUnclosedParen(tokens, before - 2);
                if (open >= 0 && IsTableDefinitionParen(tokens, open))
                    return TypePosition.Column;
            }
            // ALTER TABLE t ALTER COLUMN c | and ALTER TABLE t ADD c |
            if (IsWord(lead, "COLUMN") && before >= 3 && IsWord(tokens[before - 3], "ALTER"))
                return TypePosition.Column;
            if (IsWord(lead, "ADD") && FindAlterTableTarget(tokens, before - 2) != null)
                return TypePosition.Column;
        }

        return TypePosition.None;
    }

    /// <summary>True when the variable at <paramref name="variableIndex"/> is being declared by
    /// DECLARE or as a procedure or function parameter.</summary>
    private static bool IsVariableDeclaration(List<LexToken> tokens, int variableIndex)
    {
        if (variableIndex == 0)
            return false;
        var lead = tokens[variableIndex - 1];
        if (!IsWord(lead, "DECLARE") && lead.Kind is not (LexTokenKind.Comma or LexTokenKind.OpenParen) &&
            !IsSourceIdentifier(lead))
            return false;

        var depth = 0;
        var insideParen = false;
        for (var k = variableIndex - 1; k >= 0; k--)
        {
            var token = tokens[k];
            switch (token.Kind)
            {
                case LexTokenKind.Semicolon:
                    return false;
                case LexTokenKind.CloseParen:
                    depth++;
                    continue;
                case LexTokenKind.OpenParen:
                    if (depth > 0)
                        depth--;
                    else
                        insideParen = true;
                    continue;
            }
            if (depth > 0 || token.Kind != LexTokenKind.Word)
                continue;

            // AS after a parameter introduces its type; any other AS starts the module body.
            if (IsWord(token, "AS") && (k == 0 || tokens[k - 1].Kind != LexTokenKind.Variable))
                return false;
            if (IsWord(token, "DECLARE"))
                return !insideParen && (IsWord(lead, "DECLARE") || lead.Kind == LexTokenKind.Comma);
            if (IsWord(token, "PROC") || IsWord(token, "PROCEDURE") || IsWord(token, "FUNCTION"))
                return k > 0 && (IsWord(tokens[k - 1], "CREATE") || IsWord(tokens[k - 1], "ALTER"));
            if (StatementStarters.Contains(token.UnquotedText))
                return false;
        }
        return false;
    }

    /// <summary>True when the parenthesis at <paramref name="open"/> holds column definitions:
    /// CREATE TABLE name (, DECLARE @t [AS] TABLE (, RETURNS @t TABLE ( or CREATE TYPE name AS TABLE (.</summary>
    private static bool IsTableDefinitionParen(List<LexToken> tokens, int open)
    {
        if (open <= 0)
            return false;
        if (IsWord(tokens[open - 1], "TABLE"))
            return open >= 2 && (tokens[open - 2].Kind == LexTokenKind.Variable || IsWord(tokens[open - 2], "AS"));

        var chainStart = FindNameChainStart(tokens, open);
        return chainStart >= 2 && IsWord(tokens[chainStart - 1], "TABLE") && IsWord(tokens[chainStart - 2], "CREATE");
    }

    private static void AddDataTypeItems(
        IntelliSenseDatabaseMetadata? db,
        string? schema,
        bool allowTableTypes,
        SqlVocabulary vocabulary,
        List<SqlCompletionItem> candidates)
    {
        var anySystem = false;
        foreach (var type in db?.Types ?? [])
        {
            var isSystem = IsSystemType(type);
            anySystem |= isSystem;
            if (type.IsTableType && !allowTableTypes)
                continue;
            if (schema != null && !string.Equals(type.SchemaName, schema, StringComparison.OrdinalIgnoreCase))
                continue;

            // Unqualified user types resolve through the default schema, so insert others qualified.
            var name = isSystem ? type.Name : SqlIdentifierQuoting.FormatForInsertion(type.Name, isKeyword: false, vocabulary);
            var insert = isSystem || schema != null || string.Equals(type.SchemaName, "dbo", StringComparison.OrdinalIgnoreCase)
                ? name
                : $"{SqlIdentifierQuoting.FormatForInsertion(type.SchemaName, isKeyword: false, vocabulary)}.{name}";
            candidates.Add(new SqlCompletionItem(
                type.Name,
                insert,
                SqlCompletionItemKind.DataType,
                ObjectExplorerIcons.KeyFor(type.IsTableType ? ObjectExplorerNodeKind.TableType : ObjectExplorerNodeKind.DataType),
                isSystem ? null : type.SchemaName));
        }

        if (anySystem || schema != null)
            return;
        foreach (var name in FallbackSystemTypes)
        {
            candidates.Add(new SqlCompletionItem(
                name,
                name,
                SqlCompletionItemKind.DataType,
                ObjectExplorerIcons.KeyFor(ObjectExplorerNodeKind.DataType)));
        }
    }

    private static bool IsSystemType(IntelliSenseType type) =>
        type.SchemaId == SysSchemaId || string.Equals(type.SchemaName, "sys", StringComparison.OrdinalIgnoreCase);

    // Keywords that are valid instead of a type name, so an exact keyword is not replaced by a
    // type whose name merely contains it.
    private static void AddTypePositionKeywords(List<LexToken> tokens, int before, TypePosition position,
        List<SqlCompletionItem> candidates)
    {
        var afterAs = IsWord(tokens[before - 1], "AS");
        switch (position)
        {
            case TypePosition.Column:
                if (!afterAs)
                    AddKeywordItem("AS", candidates);
                break;
            case TypePosition.Declaration:
                if (!afterAs)
                    AddKeywordItem("AS", candidates);
                AddKeywordItem("CURSOR", candidates);
                AddKeywordItem("TABLE", candidates);
                break;
        }
    }

    // ---- Column lists ----

    /// <summary>Finds the table whose columns belong in the parenthesized name list at the caret:
    /// INSERT [INTO] t (, REFERENCES t (, CREATE INDEX ix ON t (, and constraint or index column lists
    /// (PRIMARY KEY, UNIQUE, FOREIGN KEY, INDEX ix, INCLUDE) of a table being created or altered.</summary>
    private static bool TryFindColumnListOwner(
        List<LexToken> tokens,
        int before,
        List<LexToken> allTokens,
        out TableSource? table,
        out IReadOnlyList<string>? definedColumns)
    {
        table = null;
        definedColumns = null;
        if (before == 0 || tokens[before - 1].Kind is not (LexTokenKind.OpenParen or LexTokenKind.Comma))
            return false;

        var open = tokens[before - 1].Kind == LexTokenKind.OpenParen ? before - 1 : FindUnclosedParen(tokens, before - 1);
        if (open <= 0)
            return false;
        for (var k = open + 1; k < before; k++)
        {
            if (tokens[k].Kind is not (LexTokenKind.Word or LexTokenKind.QuotedIdentifier or LexTokenKind.Comma))
                return false;
        }

        var chainStart = FindNameChainStart(tokens, open);
        if (chainStart > 0)
        {
            var lead = tokens[chainStart - 1];
            if (IsWord(lead, "INTO") || IsWord(lead, "INSERT") || IsWord(lead, "REFERENCES") ||
                (IsWord(lead, "ON") && chainStart >= 3 && IsWord(tokens[chainStart - 3], "INDEX")))
            {
                table = ReadNameChain(tokens, chainStart, out _);
                return table != null;
            }
        }

        // MERGE ... WHEN NOT MATCHED THEN INSERT (
        if (IsWord(tokens[open - 1], "INSERT"))
        {
            table = FindDmlTarget(tokens, open - 1, allTokens, requireOutput: false);
            return table != null;
        }

        if (!IsConstraintColumnListOpener(tokens, open))
            return false;

        var outer = FindUnclosedParen(tokens, open);
        if (outer > 0 && IsTableDefinitionParen(tokens, outer))
        {
            definedColumns = CollectDefinedColumns(allTokens, outer);
            return true;
        }
        table = FindAlterTableTarget(tokens, open) ?? FindCreateIndexTarget(tokens, open);
        return table != null;
    }

    private static bool IsConstraintColumnListOpener(List<LexToken> tokens, int open)
    {
        var opener = tokens[open - 1];
        if (IsWord(opener, "KEY"))
            return open >= 2 && (IsWord(tokens[open - 2], "PRIMARY") || IsWord(tokens[open - 2], "FOREIGN"));
        if (IsWord(opener, "UNIQUE") || IsWord(opener, "INCLUDE"))
            return true;
        if (IsWord(opener, "CLUSTERED") || IsWord(opener, "NONCLUSTERED"))
            return open >= 2 && (IsWord(tokens[open - 2], "KEY") || IsWord(tokens[open - 2], "UNIQUE") ||
                (open >= 3 && IsWord(tokens[open - 3], "INDEX")));
        // INDEX ix ( inside CREATE TABLE or a table variable.
        return IsSourceIdentifier(opener) && open >= 2 && IsWord(tokens[open - 2], "INDEX");
    }

    /// <summary>Column names defined at the top level of the table definition opened at <paramref name="open"/>.</summary>
    private static List<string> CollectDefinedColumns(List<LexToken> tokens, int open)
    {
        var columns = new List<string>();
        var depth = 0;
        var elementStart = true;
        for (var k = open + 1; k < tokens.Count; k++)
        {
            var token = tokens[k];
            if (token.Kind == LexTokenKind.OpenParen)
                depth++;
            else if (token.Kind == LexTokenKind.CloseParen && --depth < 0)
                break;

            if (depth == 0 && token.Kind == LexTokenKind.Comma)
            {
                elementStart = true;
                continue;
            }
            if (elementStart && depth == 0 && IsSourceIdentifier(token))
                columns.Add(token.UnquotedText);
            elementStart = false;
        }
        return columns;
    }

    private static TableSource? FindAlterTableTarget(List<LexToken> tokens, int end)
    {
        for (var k = end - 1; k >= 1; k--)
        {
            var token = tokens[k];
            if (token.Kind == LexTokenKind.Semicolon)
                return null;
            if (IsWord(token, "TABLE") && IsWord(tokens[k - 1], "ALTER"))
                return ReadNameChain(tokens, k + 1, out _);
            if (token.Kind == LexTokenKind.Word && StatementStarters.Contains(token.UnquotedText))
                return null;
        }
        return null;
    }

    private static TableSource? FindCreateIndexTarget(List<LexToken> tokens, int end)
    {
        for (var k = end - 1; k >= 2; k--)
        {
            var token = tokens[k];
            if (token.Kind == LexTokenKind.Semicolon)
                return null;
            if (IsWord(token, "ON") && IsSourceIdentifier(tokens[k - 1]) && IsWord(tokens[k - 2], "INDEX"))
                return ReadNameChain(tokens, k + 1, out _);
            if (token.Kind == LexTokenKind.Word && StatementStarters.Contains(token.UnquotedText))
                return null;
        }
        return null;
    }

    // ---- UPDATE SET, OUTPUT and DML targets ----

    /// <summary>The UPDATE (or MERGE) target when the caret starts an assignment in a SET list.</summary>
    private static TableSource? FindUpdateSetTarget(List<LexToken> tokens, int before, List<LexToken> allTokens)
    {
        if (before == 0)
            return null;

        var setIndex = -1;
        if (IsWord(tokens[before - 1], "SET"))
        {
            setIndex = before - 1;
        }
        else if (tokens[before - 1].Kind == LexTokenKind.Comma)
        {
            var depth = 0;
            var caseDepth = 0;
            for (var k = before - 2; k >= 0 && setIndex < 0; k--)
            {
                var token = tokens[k];
                if (token.Kind == LexTokenKind.Semicolon)
                    return null;
                if (token.Kind == LexTokenKind.CloseParen)
                {
                    depth++;
                    continue;
                }
                if (token.Kind == LexTokenKind.OpenParen)
                {
                    if (depth == 0)
                        return null;
                    depth--;
                    continue;
                }
                if (depth > 0 || token.Kind != LexTokenKind.Word)
                    continue;
                if (IsWord(token, "END"))
                {
                    caseDepth++;
                    continue;
                }
                if (IsWord(token, "CASE"))
                {
                    caseDepth--;
                    continue;
                }
                if (caseDepth > 0)
                    continue;
                if (IsWord(token, "SET"))
                    setIndex = k;
                else if (EndsSourceList(token) || IsWord(token, "FROM") || StatementStarters.Contains(token.UnquotedText))
                    return null;
            }
        }
        if (setIndex <= 0)
            return null;

        return FindDmlTarget(tokens, setIndex, allTokens, requireOutput: false, requireUpdate: true);
    }

    /// <summary>Scans back from <paramref name="end"/> for the INSERT, UPDATE, DELETE or MERGE statement it
    /// belongs to and returns its target, resolving an alias declared in the statement's FROM clause.</summary>
    private static TableSource? FindDmlTarget(
        List<LexToken> tokens,
        int end,
        List<LexToken> allTokens,
        bool requireOutput,
        bool requireUpdate = false)
    {
        var depth = 0;
        var caseDepth = 0;
        var sawOutput = false;
        for (var k = end - 1; k >= 0; k--)
        {
            var token = tokens[k];
            if (token.Kind == LexTokenKind.Semicolon)
                return null;
            if (token.Kind == LexTokenKind.CloseParen)
            {
                depth++;
                continue;
            }
            if (token.Kind == LexTokenKind.OpenParen)
            {
                if (depth == 0)
                {
                    // OUTPUT expressions can wrap inserted./deleted. in function calls or grouping
                    // parentheses; a subquery is a scope of its own.
                    if (requireOutput && !sawOutput &&
                        !(k + 1 < tokens.Count && IsWord(tokens[k + 1], "SELECT")))
                        continue;
                    return null;
                }
                depth--;
                continue;
            }
            if (depth > 0 || token.Kind != LexTokenKind.Word)
                continue;
            if (IsWord(token, "END"))
            {
                caseDepth++;
                continue;
            }
            if (IsWord(token, "CASE"))
            {
                caseDepth--;
                continue;
            }
            if (caseDepth > 0)
                continue;
            if (IsWord(token, "OUTPUT"))
            {
                sawOutput = true;
                continue;
            }

            if (DmlStatementWords.Contains(token.UnquotedText))
            {
                // MERGE's WHEN clauses run INSERT, UPDATE or DELETE without a target of their own.
                if (!TryReadDmlTarget(tokens, k, out var target))
                    continue;
                if (target == null || (requireOutput && !sawOutput))
                    return null;
                if (requireUpdate && !IsWord(token, "UPDATE") && !IsWord(token, "MERGE"))
                    return null;
                if (target.Value.Schema == null && target.Value.Database == null && target.Value.Name is { } name &&
                    FindAliasInQuery(allTokens, k, allTokens.Count, name) is { Name: not null } aliased)
                    return aliased;
                return target;
            }
            if (StatementStarters.Contains(token.UnquotedText) && !IsWord(token, "SET") && !IsWord(token, "WITH"))
                return null;
        }
        return null;
    }

    /// <summary>Reads the target after the DML keyword at <paramref name="index"/>. Returns false when the
    /// keyword has no target (a MERGE action); a variable or unreadable target yields a null source.</summary>
    private static bool TryReadDmlTarget(List<LexToken> tokens, int index, out TableSource? target)
    {
        target = null;
        var i = index + 1;
        if (i < tokens.Count && IsWord(tokens[i], "TOP"))
        {
            i++;
            if (i < tokens.Count && tokens[i].Kind == LexTokenKind.OpenParen)
                i = SkipParenthesized(tokens, i);
            if (i < tokens.Count && IsWord(tokens[i], "PERCENT"))
                i++;
        }
        var keyword = tokens[index];
        if (i < tokens.Count && (IsWord(keyword, "INSERT") || IsWord(keyword, "MERGE")) && IsWord(tokens[i], "INTO"))
            i++;
        else if (i < tokens.Count && IsWord(keyword, "DELETE") && IsWord(tokens[i], "FROM"))
            i++;

        if (i >= tokens.Count || IsWord(tokens[i], "OUTPUT") || IsWord(tokens[i], "WHEN"))
            return false;
        if (tokens[i].Kind == LexTokenKind.Variable)
            return true;
        if (!IsSourceIdentifier(tokens[i]))
            return false;
        target = ReadNameChain(tokens, i, out _);
        return true;
    }

    // ---- EXEC parameters ----

    private static bool TryAddExecParameters(
        List<LexToken> tokens,
        int before,
        IntelliSenseCatalogSnapshot? snapshot,
        IntelliSenseDatabaseMetadata? effectiveDb,
        List<SqlCompletionItem> candidates)
    {
        var exec = -1;
        var depth = 0;
        for (var k = before - 1; k >= 0 && exec < 0; k--)
        {
            var token = tokens[k];
            if (token.Kind == LexTokenKind.Semicolon)
                return false;
            if (token.Kind == LexTokenKind.CloseParen)
            {
                depth++;
                continue;
            }
            if (token.Kind == LexTokenKind.OpenParen)
            {
                if (depth == 0)
                    return false;
                depth--;
                continue;
            }
            if (depth > 0 || token.Kind != LexTokenKind.Word)
                continue;
            if (ProcedureIntroducers.Contains(token.UnquotedText))
                exec = k;
            else if (StatementStarters.Contains(token.UnquotedText))
                return false;
        }
        if (exec < 0)
            return false;

        var i = exec + 1;
        if (i + 1 < tokens.Count && tokens[i].Kind == LexTokenKind.Variable && IsOperator(tokens[i + 1], "="))
            i += 2;
        if (i >= before || !IsSourceIdentifier(tokens[i]))
            return false;
        var procedure = ReadNameChain(tokens, i, out var argsStart);
        if (procedure is not { Name: { } name } || argsStart > before ||
            (argsStart != before && tokens[before - 1].Kind != LexTokenKind.Comma))
            return false;

        var db = procedure.Value.Database == null
            ? effectiveDb
            : ResolveDatabaseMetadata(procedure.Value.Database, snapshot, effectiveDb);
        var target = db?.FindProcedure(name, procedure.Value.Schema);
        if (db == null || target == null)
            return false;

        var named = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var k = argsStart; k + 1 < before; k++)
        {
            if (tokens[k].Kind == LexTokenKind.Variable && IsOperator(tokens[k + 1], "="))
                named.Add(tokens[k].RawText);
        }

        foreach (var parameter in db.GetParameters(target.ObjectId))
        {
            if (string.IsNullOrEmpty(parameter.Name) || named.Contains(parameter.Name))
                continue;
            var type = parameter.FormatType();
            var detail = parameter.IsOutput ? $"{type} output" : type;
            candidates.Add(new SqlCompletionItem(
                parameter.Name,
                parameter.Name,
                SqlCompletionItemKind.Variable,
                ObjectExplorerIcons.KeyFor(parameter.IsOutput ? ObjectExplorerNodeKind.OutputParameter : ObjectExplorerNodeKind.Parameter),
                string.IsNullOrEmpty(detail) ? null : detail));
        }
        return true;
    }

    // ---- Expression columns ----

    /// <summary>Adds the columns of the enclosing query's sources (and an UPDATE or DELETE target) and all
    /// visible table aliases / source qualifiers for an unqualified expression position (QE-004 §7 Completion list 2).</summary>
    private static void AddScopeColumns(
        List<LexToken> allTokens,
        int caretIndex,
        IReadOnlyDictionary<string, IReadOnlyList<string>> ctes,
        IntelliSenseCatalogSnapshot? snapshot,
        IntelliSenseDatabaseMetadata? effectiveDb,
        SqlVocabulary vocabulary,
        List<SqlCompletionItem> candidates)
    {
        var lookupEnd = allTokens.Count;
        var addedColumns = false;
        var seenQualifiers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var scope in FindQueryScopes(allTokens, caretIndex))
        {
            if (scope.Start >= 0)
            {
                // Inside a join's ON clause only the sources to its left are visible.
                var scopeLookupEnd = scope.InSourceList ? Math.Min(lookupEnd, caretIndex) : lookupEnd;
                if (scopeLookupEnd > scope.Start)
                {
                    // A lookup inside a source list (ON clause, APPLY body) sees only its own
                    // comma-separated join group, matching SQL scoping and alias resolution.
                    var withinSourceList = scope.InSourceList || scopeLookupEnd < allTokens.Count;
                    var sources = EnumerateQualifiedSourcesInQuery(allTokens, scope.Start, scopeLookupEnd, withinSourceList);
                    foreach (var (source, qualifier) in sources)
                    {
                        if (!addedColumns)
                            AddSourceColumns(source, ctes, snapshot, effectiveDb, vocabulary, candidates);
                        if (!string.IsNullOrEmpty(qualifier) && seenQualifiers.Add(qualifier))
                            AddSourceQualifierItem(source, qualifier, ctes, snapshot, effectiveDb, vocabulary, candidates);
                    }

                    var start = allTokens[scope.Start];
                    if (!withinSourceList && (IsWord(start, "UPDATE") || IsWord(start, "DELETE")) &&
                        TryReadDmlTarget(allTokens, scope.Start, out var target) && target is { Name: { } targetName } dmlTarget)
                    {
                        var alreadyInSources = sources.Any(s =>
                            string.Equals(s.Qualifier, targetName, StringComparison.OrdinalIgnoreCase));
                        if (!alreadyInSources)
                        {
                            if (!addedColumns)
                                AddSourceColumns(dmlTarget, ctes, snapshot, effectiveDb, vocabulary, candidates);
                            if (seenQualifiers.Add(targetName))
                                AddSourceQualifierItem(dmlTarget, targetName, ctes, snapshot, effectiveDb, vocabulary, candidates);
                        }
                    }

                    addedColumns = true;
                }

                lookupEnd = allTokens.Count;
            }

            lookupEnd = Math.Min(lookupEnd, scope.OuterLookupEnd);
        }
    }

    private static void AddSourceQualifierItem(
        TableSource source,
        string qualifier,
        IReadOnlyDictionary<string, IReadOnlyList<string>> ctes,
        IntelliSenseCatalogSnapshot? snapshot,
        IntelliSenseDatabaseMetadata? effectiveDb,
        SqlVocabulary vocabulary,
        List<SqlCompletionItem> candidates)
    {
        var kind = SqlCompletionItemKind.Table;
        var iconKey = ObjectExplorerIcons.KeyFor(ObjectExplorerNodeKind.Table);
        string? detail = null;

        if (source.Name is { } name && !TryGetCteColumns(source, ctes, out _))
        {
            var db = source.Database == null
                ? effectiveDb
                : ResolveDatabaseMetadata(source.Database, snapshot, effectiveDb);
            var resolved = ResolveTableSourceObject(db, name, source.Schema);
            if (resolved != null)
            {
                (kind, iconKey) = MapObjectKind(resolved.Kind);
                detail = string.IsNullOrEmpty(resolved.SchemaName)
                    ? resolved.Name
                    : $"{resolved.SchemaName}.{resolved.Name}";
            }
            else
            {
                detail = string.IsNullOrEmpty(source.Schema) ? name : $"{source.Schema}.{name}";
            }
        }

        candidates.Add(new SqlCompletionItem(
            qualifier,
            SqlIdentifierQuoting.FormatForInsertion(qualifier, isKeyword: false, vocabulary),
            kind,
            iconKey,
            detail));
    }

    private static IntelliSenseObject? ResolveTableSourceObject(
        IntelliSenseDatabaseMetadata? db,
        string name,
        string? schema)
    {
        if (db == null)
            return null;
        IntelliSenseObject? fallback = null;
        foreach (var obj in db.FindObjects(name, schema))
        {
            if (!IsTableSourceObject(obj.Kind))
                continue;
            if (!string.IsNullOrEmpty(schema) || string.Equals(obj.SchemaName, "dbo", StringComparison.OrdinalIgnoreCase))
                return obj;
            fallback ??= obj;
        }
        return fallback;
    }

    /// <summary>Every named source and derived table in the FROM clause of the query starting at <paramref name="queryStart"/>.</summary>
    /// <summary>With <paramref name="lastJoinGroup"/>, only the comma-separated join group that
    /// <paramref name="lookupEnd"/> falls in (what a JOIN's ON clause or an APPLY body can see).</summary>
    private static List<TableSource> EnumerateSourcesInQuery(
        List<LexToken> tokens,
        int queryStart,
        int lookupEnd,
        bool lastJoinGroup = false) =>
        [.. EnumerateQualifiedSourcesInQuery(tokens, queryStart, lookupEnd, lastJoinGroup).Select(s => s.Source)];

    /// <summary>The query's sources in order, each with the name that qualifies its columns (its alias, or its
    /// own name when it has none). Two occurrences of the same table stay distinct through their qualifiers.</summary>
    private static List<(TableSource Source, string? Qualifier)> EnumerateQualifiedSourcesInQuery(
        List<LexToken> tokens,
        int queryStart,
        int lookupEnd,
        bool lastJoinGroup = false)
    {
        var sources = new List<(TableSource Source, string? Qualifier)>();
        var depth = 0;
        var joinGroupDepth = 0;
        var caseDepth = 0;
        var inSourceList = false;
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
                if (lastJoinGroup && nextSource)
                    sources.Clear();
                while (IsJoinGroupStart(tokens, i + 1))
                {
                    joinGroupDepth++;
                    i++;
                }
                if (ReadTableSource(tokens, i + 1, out var qualifier) is { } source &&
                    (source.Name != null || source.DerivedOpen >= 0 || qualifier != null))
                    sources.Add((source, qualifier));
            }
        }
        return sources;
    }

    private static void AddSourceColumns(
        TableSource source,
        IReadOnlyDictionary<string, IReadOnlyList<string>> ctes,
        IntelliSenseCatalogSnapshot? snapshot,
        IntelliSenseDatabaseMetadata? effectiveDb,
        SqlVocabulary vocabulary,
        List<SqlCompletionItem> candidates)
    {
        if (source.Name is not { } name)
            return;
        if (TryGetCteColumns(source, ctes, out var cteColumns))
        {
            foreach (var column in cteColumns)
                AddNamedColumnItem(column, vocabulary, candidates);
            return;
        }

        var db = source.Database == null ? effectiveDb : ResolveDatabaseMetadata(source.Database, snapshot, effectiveDb);
        if (db == null)
            return;
        foreach (var column in db.GetColumns(name, source.Schema))
            AddColumnItem(column, vocabulary, candidates);
    }

    private static bool TryGetCteColumns(
        TableSource source,
        IReadOnlyDictionary<string, IReadOnlyList<string>> ctes,
        out IReadOnlyList<string> columns)
    {
        columns = [];
        return source is { Schema: null, Database: null, Name: { } name } && ctes.TryGetValue(name, out columns!);
    }

    // ---- Common table expressions ----

    /// <summary>Common table expressions visible at <paramref name="caretIndex"/>, with their column names.</summary>
    private static Dictionary<string, IReadOnlyList<string>> CollectCtes(
        List<LexToken> tokens,
        int caretIndex,
        IntelliSenseCatalogSnapshot? snapshot,
        IntelliSenseDatabaseMetadata? effectiveDb)
    {
        var result = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
        var limit = Math.Min(caretIndex, tokens.Count);
        for (var i = 0; i < limit; i++)
        {
            if (!IsWord(tokens[i], "WITH") || !StartsCte(tokens, i + 1))
                continue;

            var visible = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
            var j = i + 1;
            while (j < tokens.Count && IsSourceIdentifier(tokens[j]))
            {
                var name = tokens[j++].UnquotedText;
                List<string>? explicitColumns = null;
                if (j < tokens.Count && tokens[j].Kind == LexTokenKind.OpenParen)
                {
                    var close = SkipParenthesized(tokens, j);
                    explicitColumns = [];
                    for (var k = j + 1; k < close - 1; k++)
                    {
                        if (IsSourceIdentifier(tokens[k]))
                            explicitColumns.Add(tokens[k].UnquotedText);
                    }
                    j = close;
                }
                if (j + 1 >= tokens.Count || !IsWord(tokens[j], "AS") || tokens[j + 1].Kind != LexTokenKind.OpenParen)
                    break;

                var bodyOpen = j + 1;
                var bodyEnd = SkipParenthesized(tokens, bodyOpen);
                visible[name] = explicitColumns ??
                    InferSelectColumns(tokens, bodyOpen + 1, Math.Min(bodyEnd, tokens.Count), visible, snapshot, effectiveDb);
                // Inside a CTE body the earlier CTEs and the CTE itself (recursion) are visible.
                if (caretIndex < bodyEnd)
                {
                    foreach (var (cte, columns) in visible)
                        result[cte] = columns;
                    return result;
                }
                j = bodyEnd;
                if (j < tokens.Count && tokens[j].Kind == LexTokenKind.Comma)
                {
                    j++;
                    continue;
                }

                if (caretIndex >= j && caretIndex <= FindCteStatementEnd(tokens, j))
                {
                    foreach (var (cte, columns) in visible)
                        result[cte] = columns;
                }
                break;
            }
            i = Math.Max(i, j - 1);
        }
        return result;
    }

    private static bool StartsCte(List<LexToken> tokens, int index)
    {
        if (index + 2 >= tokens.Count || !IsSourceIdentifier(tokens[index]))
            return false;
        var next = index + 1;
        if (tokens[next].Kind == LexTokenKind.OpenParen)
            next = SkipParenthesized(tokens, next);
        return next + 1 < tokens.Count && IsWord(tokens[next], "AS") && tokens[next + 1].Kind == LexTokenKind.OpenParen;
    }

    /// <summary>Index of the token that ends the statement using a CTE list, starting at its main statement.</summary>
    private static int FindCteStatementEnd(List<LexToken> tokens, int mainStart)
    {
        var depth = 0;
        var caseDepth = 0;
        string? main = null;
        var sawSelect = false;
        for (var k = mainStart; k < tokens.Count; k++)
        {
            var token = tokens[k];
            if (token.Kind == LexTokenKind.OpenParen)
            {
                depth++;
                continue;
            }
            if (token.Kind == LexTokenKind.CloseParen)
            {
                if (--depth < 0)
                    return k;
                continue;
            }
            if (depth > 0)
                continue;
            if (token.Kind == LexTokenKind.Semicolon)
                return k;
            if (token.Kind != LexTokenKind.Word)
                continue;

            var word = token.UnquotedText;
            if (IsWord(token, "CASE"))
            {
                caseDepth++;
                continue;
            }
            if (caseDepth > 0)
            {
                if (IsWord(token, "END"))
                    caseDepth--;
                continue;
            }
            if (main == null)
            {
                main = word;
                sawSelect = IsWord(token, "SELECT");
                continue;
            }

            var previous = tokens[k - 1];
            if (IsWord(token, "SELECT") || DmlStatementWords.Contains(word))
            {
                var afterSetOperator = (previous.Kind == LexTokenKind.Word && SetOperators.Contains(previous.UnquotedText)) ||
                    (IsWord(previous, "ALL") && k >= 2 && IsWord(tokens[k - 2], "UNION"));
                if (afterSetOperator)
                    continue;
                if (IsWord(token, "SELECT") && string.Equals(main, "INSERT", StringComparison.OrdinalIgnoreCase) && !sawSelect)
                {
                    sawSelect = true;
                    continue;
                }
                if (string.Equals(main, "MERGE", StringComparison.OrdinalIgnoreCase) && IsWord(previous, "THEN"))
                    continue;
                return k;
            }
            if (ProcedureIntroducers.Contains(word) && string.Equals(main, "INSERT", StringComparison.OrdinalIgnoreCase))
                continue;
            if (StatementStarters.Contains(word) && !IsWord(token, "SET") && !IsWord(token, "WITH"))
                return k;
        }
        return tokens.Count;
    }

    /// <summary>Output column names of the first SELECT in <c>tokens[start..end)</c>: aliases, column
    /// names, and the columns of the sources for <c>*</c>.</summary>
    private static List<string> InferSelectColumns(
        List<LexToken> tokens,
        int start,
        int end,
        IReadOnlyDictionary<string, IReadOnlyList<string>> visibleCtes,
        IntelliSenseCatalogSnapshot? snapshot,
        IntelliSenseDatabaseMetadata? effectiveDb)
    {
        var columns = new List<string>();
        if (!TryGetSelectItems(tokens, start, end, out var select, out var items))
            return columns;
        foreach (var (itemStart, itemEnd) in items)
            AddSelectItemColumns(tokens, select, end, itemStart, itemEnd, visibleCtes, snapshot, effectiveDb, columns);
        return columns;
    }

    /// <summary>Token ranges of the top-level select list items of the query body starting at
    /// <paramref name="start"/> (a CTE body or derived table), and the index of its SELECT keyword.</summary>
    private static bool TryGetSelectItems(
        List<LexToken> tokens,
        int start,
        int end,
        out int select,
        out List<(int Start, int End)> items)
    {
        items = [];
        select = start;
        while (select < end && tokens[select].Kind == LexTokenKind.OpenParen)
            select++;
        if (select >= end || !IsWord(tokens[select], "SELECT"))
            return false;

        var i = select + 1;
        if (i < end && (IsWord(tokens[i], "DISTINCT") || IsWord(tokens[i], "ALL")))
            i++;
        if (i < end && IsWord(tokens[i], "TOP"))
        {
            i++;
            i = i < end && tokens[i].Kind == LexTokenKind.OpenParen ? SkipParenthesized(tokens, i) : i + 1;
            if (i < end && IsWord(tokens[i], "PERCENT"))
                i++;
            if (i + 1 < end && IsWord(tokens[i], "WITH") && IsWord(tokens[i + 1], "TIES"))
                i += 2;
        }

        var itemStart = i;
        var depth = 0;
        for (; i < end; i++)
        {
            var token = tokens[i];
            if (token.Kind == LexTokenKind.OpenParen)
            {
                depth++;
                continue;
            }
            if (token.Kind == LexTokenKind.CloseParen)
            {
                if (--depth < 0)
                    break;
                continue;
            }
            if (depth > 0)
                continue;
            if (token.Kind == LexTokenKind.Comma)
            {
                items.Add((itemStart, i));
                itemStart = i + 1;
            }
            else if (token.Kind == LexTokenKind.Word && SelectListTerminators.Contains(token.UnquotedText))
            {
                break;
            }
        }
        items.Add((itemStart, i));
        return true;
    }

    private static void AddSelectItemColumns(
        List<LexToken> tokens,
        int select,
        int end,
        int itemStart,
        int itemEnd,
        IReadOnlyDictionary<string, IReadOnlyList<string>> visibleCtes,
        IntelliSenseCatalogSnapshot? snapshot,
        IntelliSenseDatabaseMetadata? effectiveDb,
        List<string> columns)
    {
        if (itemEnd <= itemStart)
            return;

        var depth = 0;
        for (var k = itemStart; k < itemEnd; k++)
        {
            var token = tokens[k];
            if (token.Kind == LexTokenKind.OpenParen)
                depth++;
            else if (token.Kind == LexTokenKind.CloseParen)
                depth--;
            else if (depth == 0 && IsWord(token, "AS") && k + 1 < itemEnd && IsSourceIdentifier(tokens[k + 1]))
            {
                AddDistinct(columns, tokens[k + 1].UnquotedText);
                return;
            }
        }

        // alias = expression
        if (itemEnd - itemStart >= 3 && IsSourceIdentifier(tokens[itemStart]) && IsOperator(tokens[itemStart + 1], "="))
        {
            AddDistinct(columns, tokens[itemStart].UnquotedText);
            return;
        }

        var last = tokens[itemEnd - 1];
        if (IsOperator(last, "*"))
        {
            var qualifier = itemEnd - itemStart == 3 && tokens[itemStart + 1].Kind == LexTokenKind.Dot
                ? tokens[itemStart].UnquotedText
                : null;
            var sources = EnumerateQualifiedSourcesInQuery(tokens, select, end)
                .Where(s => qualifier == null || string.Equals(s.Qualifier, qualifier, StringComparison.OrdinalIgnoreCase))
                .Select(s => s.Source)
                .ToList();
            // q.* in an APPLY body can name a source to the APPLY's left.
            if (sources.Count == 0 && qualifier != null &&
                FindVisibleStarSource(tokens, select, new TableSource(qualifier, null, null)) is { } visible)
                sources.Add(visible);
            foreach (var source in sources)
            {
                foreach (var column in GetSourceColumnNames(tokens, source, visibleCtes, snapshot, effectiveDb))
                    AddDistinct(columns, column);
            }
            return;
        }

        if (IsSourceIdentifier(last))
            AddDistinct(columns, last.UnquotedText);
    }

    /// <summary>The source an alias-qualified <c>q.*</c> names outside its own query, through the usual scope walk
    /// (an <c>APPLY</c> body sees the sources to its left in its join group; a derived table sees none).</summary>
    private static TableSource? FindVisibleStarSource(List<LexToken> tokens, int select, TableSource? qualifier) =>
        qualifier is { Schema: null, Database: null, Name: { } alias }
            ? FindAliasSource([.. tokens], select + 1, string.Empty, alias)
            : null;

    /// <summary>Output column names of a source, in order: a derived table's inferred or listed columns, CTE
    /// columns, or catalog columns by column id (the catalog reader keeps row order, which is unspecified).</summary>
    private static IEnumerable<string> GetSourceColumnNames(
        List<LexToken> tokens,
        TableSource source,
        IReadOnlyDictionary<string, IReadOnlyList<string>> ctes,
        IntelliSenseCatalogSnapshot? snapshot,
        IntelliSenseDatabaseMetadata? effectiveDb)
    {
        if (source.DerivedOpen < 0)
            return GetSourceColumnNames(source, ctes, snapshot, effectiveDb);
        return TryGetDerivedBody(tokens, source.DerivedOpen, out var bodyStart, out var bodyEnd, out var explicitColumns)
            ? explicitColumns ?? InferSelectColumns(tokens, bodyStart, bodyEnd, ctes, snapshot, effectiveDb)
            : [];
    }

    private static IEnumerable<string> GetSourceColumnNames(
        TableSource source,
        IReadOnlyDictionary<string, IReadOnlyList<string>> ctes,
        IntelliSenseCatalogSnapshot? snapshot,
        IntelliSenseDatabaseMetadata? effectiveDb)
    {
        if (source.Name is not { } name)
            return [];
        if (TryGetCteColumns(source, ctes, out var cteColumns))
            return cteColumns;
        var db = source.Database == null ? effectiveDb : ResolveDatabaseMetadata(source.Database, snapshot, effectiveDb);
        return db?.GetColumns(name, source.Schema).OrderBy(column => column.ColumnId).Select(column => column.Name) ?? [];
    }

    private static void AddDistinct(List<string> names, string name)
    {
        if (!names.Contains(name, StringComparer.OrdinalIgnoreCase))
            names.Add(name);
    }

    // ---- Shared helpers ----

    /// <summary>Index of the innermost parenthesis opened before <paramref name="end"/> and not yet closed,
    /// within the current statement, or -1.</summary>
    private static int FindUnclosedParen(List<LexToken> tokens, int end)
    {
        var depth = 0;
        for (var k = end - 1; k >= 0; k--)
        {
            switch (tokens[k].Kind)
            {
                case LexTokenKind.Semicolon:
                    return -1;
                case LexTokenKind.CloseParen:
                    depth++;
                    break;
                case LexTokenKind.OpenParen:
                    if (depth == 0)
                        return k;
                    depth--;
                    break;
            }
        }
        return -1;
    }

    /// <summary>Index of the first token of the dotted name that ends at <c>tokens[end - 1]</c>, or -1.</summary>
    private static int FindNameChainStart(List<LexToken> tokens, int end)
    {
        var k = end - 1;
        if (k < 0 || !IsSourceIdentifier(tokens[k]))
            return -1;
        while (k >= 2 && tokens[k - 1].Kind == LexTokenKind.Dot && IsSourceIdentifier(tokens[k - 2]))
            k -= 2;
        return k;
    }

    /// <summary>Reads <c>[database.][schema.]name</c> starting at <paramref name="start"/>.</summary>
    private static TableSource? ReadNameChain(List<LexToken> tokens, int start, out int next)
    {
        next = start;
        var parts = new List<string?>(3);
        while (next < tokens.Count && IsSourceIdentifier(tokens[next]))
        {
            parts.Add(tokens[next++].UnquotedText);
            // Consecutive dots omit a part, as in Sample..p (database, default schema, name).
            var dots = 0;
            while (next + dots < tokens.Count && tokens[next + dots].Kind == LexTokenKind.Dot)
                dots++;
            if (dots == 0 || parts.Count + dots > 4 || next + dots >= tokens.Count ||
                !IsSourceIdentifier(tokens[next + dots]))
                break;
            for (var omitted = 1; omitted < dots; omitted++)
                parts.Add(null);
            next += dots;
        }
        return parts.Count switch
        {
            0 => null,
            1 => new TableSource(parts[0], null, null),
            2 => new TableSource(parts[1], parts[0], null),
            _ => new TableSource(parts[^1], parts[^2], parts[^3])
        };
    }

    private static bool IsOperator(LexToken token, string text) =>
        token.Kind == LexTokenKind.Operator && token.RawText == text;

    private static void AddDatabaseItems(IntelliSenseCatalogSnapshot? snapshot, SqlVocabulary vocabulary,
        List<SqlCompletionItem> candidates)
    {
        if (snapshot == null)
            return;
        foreach (var dbName in snapshot.Databases)
        {
            candidates.Add(new SqlCompletionItem(
                dbName,
                SqlIdentifierQuoting.FormatForInsertion(dbName, isKeyword: false, vocabulary),
                SqlCompletionItemKind.Database,
                ObjectExplorerIcons.KeyFor(ObjectExplorerNodeKind.Database)));
        }
    }

    private static void AddVariableItems(List<LexToken> tokens, List<SqlCompletionItem> candidates)
    {
        foreach (var variable in ExtractDeclaredVariables(tokens))
        {
            candidates.Add(new SqlCompletionItem(
                variable,
                variable,
                SqlCompletionItemKind.Variable,
                ObjectExplorerIcons.KeyFor(ObjectExplorerNodeKind.Parameter)));
        }
    }

    private static void AddNamedColumnItem(string name, SqlVocabulary vocabulary, List<SqlCompletionItem> candidates) =>
        candidates.Add(new SqlCompletionItem(
            name,
            SqlIdentifierQuoting.FormatForInsertion(name, isKeyword: false, vocabulary),
            SqlCompletionItemKind.Column,
            ObjectExplorerIcons.KeyFor(ObjectExplorerNodeKind.Column)));
}
