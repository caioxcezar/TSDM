using System.Text;

namespace Tsdm.Core;

/// <summary>What a Quick Info tooltip describes (QE-004 §7 Quick info).</summary>
public enum SqlQuickInfoKind
{
    Column,
    Table,
    View,
    Procedure,
    Function,
    Synonym,
    Schema,
    Database,
    Variable
}

/// <summary>Resolved declaration for the identifier under the pointer or caret (QE-004 §4, §7 Quick info).
/// Presentation words ("column", "not null") are added by the UI from resources; everything here is SQL.</summary>
/// <param name="Kind">Declaration kind.</param>
/// <param name="Name">Display name: a column or variable name, or a (schema-)qualified object name.</param>
/// <param name="DataType">Column or variable data type definition (for example <c>nvarchar(50)</c>), or the
/// formatted parameter list and return type of a procedure or function; null when not known.</param>
/// <param name="IsNullable">Column nullability, when known from the catalog.</param>
/// <param name="Start">Start offset of the hovered identifier in the script.</param>
/// <param name="Length">Length of the hovered identifier.</param>
public sealed record SqlQuickInfo(
    SqlQuickInfoKind Kind,
    string Name,
    string? DataType,
    bool? IsNullable,
    int Start,
    int Length);

public static partial class SqlCompletionEngine
{
    /// <summary>Resolves the identifier at <paramref name="offset"/> against the IntelliSense cache, the
    /// script's own declarations and the statement's table sources (QE-004 §7 Quick info). Returns null when
    /// the offset is not on an identifier, is inside a comment or string literal, or nothing matches.</summary>
    public static SqlQuickInfo? GetQuickInfo(
        string scriptText,
        int offset,
        IntelliSenseCatalogSnapshot? snapshot,
        string batchSeparator = BatchSplitter.DefaultSeparator,
        int? engineMajorVersion = null)
    {
        if (string.IsNullOrEmpty(scriptText) || offset < 0 || offset > scriptText.Length)
            return null;

        var (batchStart, batchEnd) = FindCurrentBatch(scriptText, offset, batchSeparator);
        if (batchEnd <= batchStart)
            return null;
        var allTokens = TokenizeForCompletion(scriptText[batchStart..batchEnd]);
        var relative = offset - batchStart;
        var index = FindTokenAt(allTokens, relative);
        if (index < 0)
            return null;

        var token = allTokens[index];
        var start = batchStart + token.Start;
        if (IsInsideCommentOrString(scriptText, start))
            return null;

        var prefix = allTokens.GetRange(0, index);
        if (IsInsideUnsupportedBody(prefix))
            return null;

        if (token.Kind == LexTokenKind.Variable)
            return ResolveVariable(allTokens, index, start);

        // The dot-qualified chain ending at the hovered name, and whether the name itself qualifies a later part.
        var chain = new List<string>();
        var chainStart = index;
        while (chainStart >= 2 && allTokens[chainStart - 1].Kind == LexTokenKind.Dot &&
               allTokens[chainStart - 2].Kind is LexTokenKind.Word or LexTokenKind.QuotedIdentifier)
        {
            chainStart -= 2;
            chain.Insert(0, allTokens[chainStart].UnquotedText);
        }
        var isQualifier = index + 1 < allTokens.Count && allTokens[index + 1].Kind == LexTokenKind.Dot;
        var name = token.UnquotedText;
        if (token.Kind == LexTokenKind.Word && chain.Count == 0 && !isQualifier && IsReservedKeyword(name))
            return null;

        var effectiveDb = snapshot?.GetEffectiveDatabase(
            scriptText,
            start,
            batchSeparator: batchSeparator,
            engineMajorVersion: engineMajorVersion);
        var ctes = CollectCtes(allTokens, chainStart, snapshot, effectiveDb);
        var context = new QuickInfoContext(snapshot, effectiveDb, ctes, allTokens, index, start, token.Length);
        var chainPrefix = allTokens.GetRange(0, chainStart);

        if (isQualifier)
            return ResolveQualifier(context, allTokens, chainStart, chain, name);
        if (chain.Count > 0)
            return ResolveQualifiedName(context, chainPrefix, allTokens, chainStart, chain, name);
        return ResolveUnqualifiedName(context, prefix, allTokens, index, name);
    }

    private readonly record struct QuickInfoContext(
        IntelliSenseCatalogSnapshot? Snapshot,
        IntelliSenseDatabaseMetadata? EffectiveDb,
        IReadOnlyDictionary<string, IReadOnlyList<string>> Ctes,
        List<LexToken> Tokens,
        int TokenIndex,
        int Start,
        int Length);

    private static int FindTokenAt(List<LexToken> tokens, int offset)
    {
        for (var i = 0; i < tokens.Count; i++)
        {
            var token = tokens[i];
            if (token.Start > offset)
                break;
            if (offset < token.End && token.Kind is LexTokenKind.Word or LexTokenKind.QuotedIdentifier or LexTokenKind.Variable)
                return i;
        }
        return -1;
    }

    /// <summary>A name followed by a dot: an alias, CTE, schema, database or object that qualifies a later part.</summary>
    private static SqlQuickInfo? ResolveQualifier(
        QuickInfoContext context,
        List<LexToken> allTokens,
        int chainStart,
        List<string> chain,
        string name)
    {
        if (chain.Count == 0)
        {
            if (FindAliasSource([.. allTokens], chainStart, string.Empty, name) is { Name: not null } aliased &&
                !(aliased.Schema == null && aliased.Database == null && context.Ctes.ContainsKey(aliased.Name!)))
            {
                if (ResolveObject(context, aliased) is { } aliasedObject)
                    return aliasedObject;
            }

            if (context.EffectiveDb is { } db && IsKnownSchema(db, name))
                return Info(context, SqlQuickInfoKind.Schema, name);
            if (context.Snapshot is { } snapshot && IsKnownDatabase(snapshot, name))
                return Info(context, SqlQuickInfoKind.Database, name);
            return ResolveObject(context, new TableSource(name, null, null));
        }

        // database.schema. or schema.object.
        if (chain.Count == 1)
        {
            if (context.Snapshot is { } snapshot && IsKnownDatabase(snapshot, chain[0]) &&
                (context.EffectiveDb is not { } db || !IsKnownSchema(db, chain[0])))
                return Info(context, SqlQuickInfoKind.Schema, name);
            return ResolveObject(context, new TableSource(name, chain[0], null));
        }

        return chain.Count == 2 ? ResolveObject(context, new TableSource(name, chain[1], chain[0])) : null;
    }

    private static SqlQuickInfo? ResolveQualifiedName(
        QuickInfoContext context,
        List<LexToken> chainPrefix,
        List<LexToken> allTokens,
        int chainStart,
        List<string> chain,
        string name)
    {
        if (chain.Count == 1)
        {
            var qualifier = chain[0];
            if ((string.Equals(qualifier, "inserted", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(qualifier, "deleted", StringComparison.OrdinalIgnoreCase)) &&
                FindDmlTarget(chainPrefix, chainStart, allTokens, requireOutput: true) is { } outputTarget &&
                ResolveColumn(context, outputTarget, name) is { } outputColumn)
                return outputColumn;

            if (FindAliasSource([.. allTokens], chainStart, string.Empty, qualifier) is { } source)
                return ResolveColumn(context, source, name);
            if (context.Ctes.ContainsKey(qualifier))
                return ResolveColumn(context, new TableSource(qualifier, null, null), name);

            // schema.object (in an object position, or when no table of that name has the column).
            if (context.EffectiveDb is { } db && IsKnownSchema(db, qualifier) &&
                ResolveObject(context, new TableSource(name, qualifier, null)) is { } schemaObject)
                return schemaObject;
            if (ResolveColumn(context, new TableSource(qualifier, null, null), name) is { } tableColumn)
                return tableColumn;
            return null;
        }

        if (chain.Count == 2)
        {
            // schema.table.column, or database.schema.object.
            if (ResolveColumn(context, new TableSource(chain[1], chain[0], null), name) is { } column)
                return column;
            return ResolveObject(context, new TableSource(name, chain[1], chain[0]));
        }

        return chain.Count == 3 ? ResolveColumn(context, new TableSource(chain[2], chain[1], chain[0]), name) : null;
    }

    private static SqlQuickInfo? ResolveUnqualifiedName(
        QuickInfoContext context,
        List<LexToken> prefix,
        List<LexToken> allTokens,
        int index,
        string name)
    {
        // Database names after USE.
        if (index > 0 && IsWord(prefix[index - 1], "USE") && context.Snapshot is { } useSnapshot &&
            IsKnownDatabase(useSnapshot, name))
            return Info(context, SqlQuickInfoKind.Database, name);

        // Column lists (INSERT INTO t (a, b), REFERENCES t (a), CREATE INDEX … ON t (a)) and SET assignments.
        if (TryFindColumnListOwner(prefix, index, allTokens, out var owner, out var definedColumns))
        {
            if (owner is { } listOwner && ResolveColumn(context, listOwner, name) is { } listColumn)
                return listColumn;
            if (definedColumns != null &&
                FindCreateTableTarget(prefix, index) is { } created &&
                ResolveColumn(context, created, name) is { } definedColumn)
                return definedColumn;
        }
        if (FindUpdateSetTarget(prefix, index, allTokens) is { } setTarget &&
            ResolveColumn(context, setTarget, name) is { } setColumn)
            return setColumn;

        var clause = DetectClause(prefix, index, out var afterObjectInTableSource);
        var objectPosition = clause is ClauseKind.TableSource or ClauseKind.Procedure or ClauseKind.ProcedureTarget
            or ClauseKind.ViewTarget && !afterObjectInTableSource;
        if (!objectPosition && FindOrderByAliasColumn(context, allTokens, index, name) is { } aliasColumn)
            return aliasColumn;
        if (!objectPosition && FindScopeColumn(context, allTokens, index, name) is { } scopeColumn)
            return scopeColumn;

        // A source's alias resolves to the source itself.
        if (!objectPosition && FindAliasSource([.. allTokens], index, string.Empty, name) is { Name: not null } aliased &&
            !string.Equals(aliased.Name, name, StringComparison.OrdinalIgnoreCase) &&
            ResolveObject(context, aliased) is { } aliasedObject)
            return aliasedObject with { Start = context.Start, Length = context.Length };

        if (ResolveObject(context, new TableSource(name, null, null)) is { } obj)
            return obj;
        if (context.EffectiveDb is { } db && IsKnownSchema(db, name))
            return Info(context, SqlQuickInfoKind.Schema, name);
        if (context.Snapshot is { } snapshot && IsKnownDatabase(snapshot, name))
            return Info(context, SqlQuickInfoKind.Database, name);
        return null;
    }

    /// <summary>A bare <c>ORDER BY</c> item that names a select list alias binds to that select item before the
    /// sources' columns: the projected catalog column, or only the name for a computed item.</summary>
    private static SqlQuickInfo? FindOrderByAliasColumn(QuickInfoContext context, List<LexToken> tokens, int index, string name)
    {
        if (index == 0)
            return null;

        // Only a whole ORDER BY item can name an alias; an expression binds to the sources.
        var previous = tokens[index - 1];
        if (!IsWord(previous, "BY") && previous.Kind != LexTokenKind.Comma)
            return null;
        if (index + 1 < tokens.Count && tokens[index + 1] is var next &&
            !(next.Kind is LexTokenKind.Comma or LexTokenKind.Semicolon or LexTokenKind.CloseParen ||
              (next.Kind == LexTokenKind.Word && !IsWord(next, "COLLATE"))))
            return null;

        // … UNION (SELECT …) ORDER BY or (SELECT … UNION SELECT …) ORDER BY: the query expression ends in a
        // parenthesized operand, so the scope walk has already left it. The first operand names the result.
        if (FindOrderByKeyword(tokens, index) is var order and > 0 &&
            tokens[order - 1].Kind == LexTokenKind.CloseParen &&
            FindMatchingOpenParen(tokens, order - 1) is var open and >= 0 &&
            IsParenthesizedQuery(tokens, open))
        {
            var first = IsAfterSetOperator(tokens, open) ? FindFirstSetOperand(tokens, open) : open;
            return first >= 0 && TryGetSelectItems(tokens, first, tokens.Count, out var setSelect, out var setItems)
                ? ResolveSetOutputColumn(context, setSelect, setItems, name)
                : null;
        }

        var scope = FindQueryScopes(tokens, index).Peek();
        if (scope.Start < 0 || !IsWord(tokens[scope.Start], "SELECT"))
            return null;

        var depth = 0;
        var inOrderBy = false;
        for (var k = scope.Start + 1; k < index; k++)
        {
            var token = tokens[k];
            if (token.Kind == LexTokenKind.OpenParen)
                depth++;
            else if (token.Kind == LexTokenKind.CloseParen)
                depth--;
            else if (depth == 0 && IsWord(token, "BY") && IsWord(tokens[k - 1], "ORDER"))
                inOrderBy = true;
        }
        // After a set operator the ORDER BY sorts the whole result, whose columns are named by the first operand.
        var setStart = IsAfterSetOperator(tokens, scope.Start) ? FindFirstSetOperand(tokens, scope.Start) : scope.Start;
        if (!inOrderBy || depth != 0 || setStart < 0 ||
            !TryGetSelectItems(tokens, setStart, tokens.Count, out var select, out var items))
            return null;
        if (setStart != scope.Start)
            return ResolveSetOutputColumn(context, select, items, name);

        foreach (var (itemStart, itemEnd) in items)
        {
            if (TryReadDirectColumn(tokens, itemStart, itemEnd, out var qualifier, out var sourceColumn, out var outputName))
            {
                if (sourceColumn == null || !string.Equals(outputName, name, StringComparison.OrdinalIgnoreCase))
                    continue;
                return ResolveColumnInBody(context, select, qualifier, sourceColumn, -1) is { } projected
                    ? projected with { Name = outputName ?? name }
                    : null;
            }
            if (TryReadComputedAlias(tokens, itemStart, itemEnd) is { } alias &&
                string.Equals(alias, name, StringComparison.OrdinalIgnoreCase))
                return Info(context, SqlQuickInfoKind.Column, alias);
        }
        return null;
    }

    /// <summary>A set result's output column <paramref name="name"/>, named by the first operand's select list:
    /// the catalog column that operand projects directly, only the name when it is computed, or null when the
    /// result has no such column.</summary>
    private static SqlQuickInfo? ResolveSetOutputColumn(
        QuickInfoContext context,
        int select,
        List<(int Start, int End)> items,
        string name)
    {
        foreach (var item in ExpandSelectItems(context, select, items, 0))
        {
            if (item.UnknownStar)
                return null;
            if (!string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase))
                continue;
            var origin = item.StarSource is { } starSource
                ? ResolveColumn(context, starSource, item.SourceColumn!, 1)
                : item.SourceColumn is { } sourceColumn
                    ? ResolveColumnInBody(context, select, item.Qualifier, sourceColumn, 0)
                    : null;
            return origin is { } projected
                ? projected with { Name = item.Name! }
                : Info(context, SqlQuickInfoKind.Column, item.Name!);
        }
        return null;
    }

    private static bool IsAfterSetOperator(List<LexToken> tokens, int index) =>
        index > 0 && tokens[index - 1] is var before &&
        ((IsWord(before, "ALL") && index > 1 && IsWord(tokens[index - 2], "UNION")) ||
         (before.Kind == LexTokenKind.Word && SetOperators.Contains(before.UnquotedText)));

    /// <summary>Start of the first operand of the set operation whose later operand starts at
    /// <paramref name="operandStart"/>: its SELECT, or the opening parenthesis of a parenthesized operand;
    /// -1 when it cannot be found.</summary>
    private static int FindFirstSetOperand(List<LexToken> tokens, int operandStart)
    {
        var start = operandStart;
        while (IsAfterSetOperator(tokens, start))
        {
            var setOperator = IsWord(tokens[start - 1], "ALL") ? start - 2 : start - 1;
            var previous = -1;
            var depth = 0;
            for (var k = setOperator - 1; k >= 0; k--)
            {
                var token = tokens[k];
                if (token.Kind == LexTokenKind.CloseParen)
                    depth++;
                else if (token.Kind == LexTokenKind.OpenParen && --depth < 0)
                    break;
                else if (depth > 0)
                    continue;
                else if (token.Kind == LexTokenKind.Semicolon ||
                    (token.Kind == LexTokenKind.Word && SetOperators.Contains(token.UnquotedText)))
                    break;
                else if (IsWord(token, "SELECT"))
                {
                    previous = k;
                    break;
                }
            }
            // (SELECT …) UNION SELECT …: the operand is the parenthesized query.
            if (previous < 0 && setOperator > 0 && tokens[setOperator - 1].Kind == LexTokenKind.CloseParen)
                previous = FindMatchingOpenParen(tokens, setOperator - 1);
            if (previous < 0)
                return -1;
            start = previous;
        }
        return start;
    }

    /// <summary>The ORDER keyword of the ORDER BY clause that the sort item at <paramref name="index"/> belongs
    /// to at the same nesting level, or -1.</summary>
    private static int FindOrderByKeyword(List<LexToken> tokens, int index)
    {
        var depth = 0;
        for (var k = index - 1; k > 0; k--)
        {
            var token = tokens[k];
            if (token.Kind == LexTokenKind.CloseParen)
                depth++;
            else if (token.Kind == LexTokenKind.OpenParen && --depth < 0)
                return -1;
            else if (depth > 0)
                continue;
            else if (token.Kind == LexTokenKind.Semicolon || IsWord(token, "SELECT") || IsWord(token, "FROM") ||
                (token.Kind == LexTokenKind.Word && SetOperators.Contains(token.UnquotedText)))
                return -1;
            else if (IsWord(token, "BY") && IsWord(tokens[k - 1], "ORDER"))
                return k - 1;
        }
        return -1;
    }

    /// <summary>Whether the parenthesis at <paramref name="open"/> encloses a query expression that stands as a
    /// statement or set operand, unlike a subquery in an expression (<c>IN (SELECT …)</c>).</summary>
    private static bool IsParenthesizedQuery(List<LexToken> tokens, int open)
    {
        if (open + 1 >= tokens.Count ||
            !(IsWord(tokens[open + 1], "SELECT") || tokens[open + 1].Kind == LexTokenKind.OpenParen))
            return false;
        if (open == 0 || IsAfterSetOperator(tokens, open))
            return true;
        var before = tokens[open - 1];
        return before.Kind is LexTokenKind.Semicolon or LexTokenKind.OpenParen or LexTokenKind.CloseParen ||
            IsWord(before, "BEGIN") || IsWord(before, "ELSE");
    }

    private static int FindMatchingOpenParen(List<LexToken> tokens, int close)
    {
        var depth = 0;
        for (var k = close; k >= 0; k--)
        {
            if (tokens[k].Kind == LexTokenKind.CloseParen)
                depth++;
            else if (tokens[k].Kind == LexTokenKind.OpenParen && --depth == 0)
                return k;
        }
        return -1;
    }

    /// <summary>The alias of a computed select item (<c>expr AS a</c>, <c>a = expr</c>, <c>expr a</c>), or null.</summary>
    private static string? TryReadComputedAlias(List<LexToken> tokens, int start, int end)
    {
        if (end - start < 2)
            return null;
        if (end - start >= 3 && IsSourceIdentifier(tokens[start]) && IsOperator(tokens[start + 1], "="))
            return tokens[start].UnquotedText;
        var last = tokens[end - 1];
        if (!IsSourceIdentifier(last))
            return null;
        var beforeLast = tokens[end - 2];
        return IsWord(beforeLast, "AS") ||
            beforeLast.Kind is LexTokenKind.CloseParen or LexTokenKind.Number or LexTokenKind.String or LexTokenKind.Word or
                LexTokenKind.QuotedIdentifier
            ? last.UnquotedText
            : null;
    }

    /// <summary>Columns of the enclosing query's sources and DML target. Expression parentheses (function
    /// arguments, grouping) are transparent; a correlated subquery falls back to its outer queries, while a
    /// derived table cannot see the sources beside it (same scope walk as alias resolution).</summary>
    private static SqlQuickInfo? FindScopeColumn(
        QuickInfoContext context,
        List<LexToken> allTokens,
        int index,
        string name,
        int depth = 0)
    {
        var lookupEnd = allTokens.Count;
        foreach (var scope in FindQueryScopes(allTokens, index))
        {
            if (scope.Start >= 0)
            {
                // Inside a join's ON clause only the sources to its left are visible.
                var scopeLookupEnd = scope.InSourceList ? Math.Min(lookupEnd, index) : lookupEnd;
                if (scopeLookupEnd > scope.Start)
                {
                    // A lookup that ends inside the source list (an ON clause, an APPLY body) sees only its own
                    // comma-separated join group, as alias resolution does.
                    var withinSourceList = scopeLookupEnd < allTokens.Count;
                    foreach (var source in EnumerateSourcesInQuery(allTokens, scope.Start, scopeLookupEnd, withinSourceList))
                    {
                        if (ResolveColumn(context, source, name, depth) is { } column)
                            return column;
                    }

                    var start = allTokens[scope.Start];
                    if ((IsWord(start, "UPDATE") || IsWord(start, "DELETE")) &&
                        TryReadDmlTarget(allTokens, scope.Start, out var target) && target is { } dmlTarget &&
                        ResolveColumn(context, dmlTarget, name, depth) is { } targetColumn)
                        return targetColumn;
                }

                lookupEnd = allTokens.Count;
            }

            lookupEnd = Math.Min(lookupEnd, scope.OuterLookupEnd);
        }
        return null;
    }

    private static TableSource? FindCreateTableTarget(List<LexToken> tokens, int end)
    {
        for (var k = Math.Min(end, tokens.Count) - 1; k >= 1; k--)
        {
            if (IsWord(tokens[k], "TABLE") && IsWord(tokens[k - 1], "CREATE") && k + 1 < tokens.Count &&
                IsSourceIdentifier(tokens[k + 1]))
                return ReadNameChain(tokens, k + 1, out _);
        }
        return null;
    }

    private static SqlQuickInfo? ResolveColumn(QuickInfoContext context, TableSource source, string name, int cteDepth = 0)
    {
        if (source.DerivedOpen >= 0)
            return ResolveDerivedColumn(context, source, name, cteDepth);
        if (source.Name is not { } table)
            return null;
        if (TryGetCteColumns(source, context.Ctes, out var cteColumns))
        {
            foreach (var cteColumn in cteColumns)
            {
                if (!string.Equals(cteColumn, name, StringComparison.OrdinalIgnoreCase))
                    continue;
                // A column the CTE projects directly from a table keeps that column's type and nullability.
                if (ResolveCteColumnOrigin(context, table, cteColumn, cteDepth) is { } origin)
                    return origin with { Name = cteColumn };
                return Info(context, SqlQuickInfoKind.Column, cteColumn);
            }
            return null;
        }

        var db = source.Database == null
            ? context.EffectiveDb
            : ResolveDatabaseMetadata(source.Database, context.Snapshot, context.EffectiveDb);
        if (db == null)
            return null;
        foreach (var column in db.GetColumns(table, source.Schema))
        {
            if (string.Equals(column.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                var type = column.FormatType();
                return new SqlQuickInfo(
                    SqlQuickInfoKind.Column,
                    column.Name,
                    type.Length > 0 ? type : null,
                    column.IsNullable,
                    context.Start,
                    context.Length);
            }
        }
        return null;
    }

    /// <summary>The catalog column behind a CTE column when the CTE's first SELECT projects it directly
    /// (<c>Name</c>, <c>c.Name</c>, <c>c.Name AS n</c>, <c>n = c.Name</c>, <c>*</c>); null for computed
    /// columns.</summary>
    private static SqlQuickInfo? ResolveCteColumnOrigin(QuickInfoContext context, string cte, string column, int depth) =>
        TryFindCteDefinition(context.Tokens, context.TokenIndex, cte, out var explicitColumns, out var bodyStart, out var bodyEnd)
            ? ResolveProjectedColumn(context, bodyStart, bodyEnd, explicitColumns, column, depth)
            : null;

    /// <summary>A column of a derived table: the catalog column it projects directly, or only its name when it
    /// is computed; null when the derived table has no such column.</summary>
    private static SqlQuickInfo? ResolveDerivedColumn(QuickInfoContext context, TableSource source, string name, int depth)
    {
        if (!TryGetDerivedBody(context.Tokens, source.DerivedOpen, out var bodyStart, out var bodyEnd, out var explicitColumns))
            return null;
        var outputs = explicitColumns ??
            InferSelectColumns(context.Tokens, bodyStart, bodyEnd, context.Ctes, context.Snapshot, context.EffectiveDb);
        var column = outputs.FirstOrDefault(c => string.Equals(c, name, StringComparison.OrdinalIgnoreCase));
        if (column == null)
            return null;
        if (ResolveProjectedColumn(context, bodyStart, bodyEnd, explicitColumns, column, depth) is { } origin)
            return origin with { Name = column };
        return Info(context, SqlQuickInfoKind.Column, column);
    }

    /// <summary>Body bounds of the derived table opened at <paramref name="open"/> and the column list after its
    /// alias (<c>(SELECT …) AS d (a, b)</c>), if any.</summary>
    private static bool TryGetDerivedBody(
        List<LexToken> tokens,
        int open,
        out int bodyStart,
        out int bodyEnd,
        out List<string>? explicitColumns)
    {
        explicitColumns = null;
        bodyStart = open + 1;
        bodyEnd = -1;
        if (open < 0 || open >= tokens.Count || tokens[open].Kind != LexTokenKind.OpenParen)
            return false;

        var close = SkipParenthesized(tokens, open);
        bodyEnd = Math.Min(close, tokens.Count);
        var k = close;
        if (k < tokens.Count && IsWord(tokens[k], "AS"))
            k++;
        if (k + 1 < tokens.Count && IsSourceIdentifier(tokens[k]) && tokens[k + 1].Kind == LexTokenKind.OpenParen)
        {
            var listClose = SkipParenthesized(tokens, k + 1);
            explicitColumns = [];
            for (var c = k + 2; c < listClose - 1; c++)
            {
                if (IsSourceIdentifier(tokens[c]))
                    explicitColumns.Add(tokens[c].UnquotedText);
            }
        }
        return true;
    }

    /// <summary>One output column of a select list, with <c>*</c> expanded to its sources' columns in order.
    /// <paramref name="Name"/> is null for a computed column without an alias. <paramref name="UnknownStar"/>
    /// marks a <c>*</c> (or one of its sources) whose columns are not known, so later positions are unknown.</summary>
    private readonly record struct ProjectedColumn(
        string? Name,
        TableSource? Qualifier,
        string? SourceColumn,
        TableSource? StarSource,
        bool UnknownStar = false);

    /// <summary>The catalog column behind output <paramref name="column"/> of the first SELECT in a CTE or derived
    /// table body when it is projected directly; explicit column names match by expanded position.</summary>
    private static SqlQuickInfo? ResolveProjectedColumn(
        QuickInfoContext context,
        int bodyStart,
        int bodyEnd,
        List<string>? explicitColumns,
        string column,
        int depth)
    {
        const int MaxProjectionDepth = 8;
        var tokens = context.Tokens;
        if (depth >= MaxProjectionDepth || !TryGetSelectItems(tokens, bodyStart, bodyEnd, out var select, out var items))
            return null;

        var position = -1;
        if (explicitColumns != null)
        {
            position = explicitColumns.FindIndex(c => string.Equals(c, column, StringComparison.OrdinalIgnoreCase));
            if (position < 0)
                return null;
        }

        var projected = ExpandSelectItems(context, select, items, depth);
        for (var n = 0; n < projected.Count; n++)
        {
            var item = projected[n];
            if (item.UnknownStar)
            {
                // Positions after a * with unknown columns are unknown; a name can still match its source.
                if (position >= 0)
                    return null;
                var found = item.StarSource is { } unknownSource
                    ? ResolveColumn(context, unknownSource, column, depth + 1)
                    : ResolveColumnInBody(context, select, item.Qualifier, column, depth);
                if (found != null)
                    return found;
                continue;
            }

            if (position >= 0 ? n != position : !string.Equals(item.Name, column, StringComparison.OrdinalIgnoreCase))
                continue;
            if (item.StarSource is { } starSource)
                return ResolveColumn(context, starSource, item.SourceColumn!, depth + 1);
            return item.SourceColumn is { } sourceColumn
                ? ResolveColumnInBody(context, select, item.Qualifier, sourceColumn, depth)
                : null;
        }
        return null;
    }

    private static List<ProjectedColumn> ExpandSelectItems(
        QuickInfoContext context,
        int select,
        List<(int Start, int End)> items,
        int depth)
    {
        var tokens = context.Tokens;
        var projected = new List<ProjectedColumn>();
        foreach (var (itemStart, itemEnd) in items)
        {
            if (!TryReadDirectColumn(tokens, itemStart, itemEnd, out var qualifier, out var sourceColumn, out var outputName))
            {
                var names = new List<string>();
                AddSelectItemColumns(
                    tokens, select, tokens.Count, itemStart, itemEnd, context.Ctes, context.Snapshot, context.EffectiveDb, names);
                projected.Add(new ProjectedColumn(names.Count > 0 ? names[0] : null, null, null, null));
                continue;
            }
            if (sourceColumn != null)
            {
                projected.Add(new ProjectedColumn(outputName, qualifier, sourceColumn, null));
                continue;
            }

            var sources = EnumerateQualifiedSourcesInQuery(tokens, select, tokens.Count)
                .Where(s => qualifier is not { } q || MatchesStarQualifier(s.Source, s.Qualifier, q))
                .Select(s => s.Source)
                .ToList();
            // q.* in an APPLY body can name a source to the APPLY's left.
            if (sources.Count == 0 && FindVisibleStarSource(tokens, select, qualifier) is { } visible)
                sources.Add(visible);
            var matched = false;
            foreach (var source in sources)
            {
                matched = true;
                var columns = GetSourceColumnNames(tokens, source, context.Ctes, context.Snapshot, context.EffectiveDb)
                    .ToList();
                if (columns.Count == 0)
                {
                    projected.Add(new ProjectedColumn(null, null, null, source, UnknownStar: true));
                    continue;
                }
                foreach (var name in columns)
                    projected.Add(new ProjectedColumn(name, null, name, source));
            }
            if (!matched)
                projected.Add(new ProjectedColumn(null, qualifier, null, null, UnknownStar: true));
        }
        return projected;
    }

    /// <summary>Whether <c>q.*</c> expands <paramref name="source"/>. A bare qualifier matches the source's alias
    /// (or its name when unaliased), so each occurrence of a self-joined table expands only through its own alias.</summary>
    private static bool MatchesStarQualifier(TableSource source, string? sourceQualifier, TableSource qualifier)
    {
        if (qualifier is { Schema: null, Database: null, Name: { } alias })
            return string.Equals(sourceQualifier, alias, StringComparison.OrdinalIgnoreCase);
        return string.Equals(source.Name, qualifier.Name, StringComparison.OrdinalIgnoreCase) &&
            (qualifier.Schema == null || string.Equals(source.Schema, qualifier.Schema, StringComparison.OrdinalIgnoreCase)) &&
            (qualifier.Database == null || string.Equals(source.Database, qualifier.Database, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Resolves a column referenced in the query whose SELECT is at <paramref name="select"/>, through
    /// <paramref name="qualifier"/> (an alias or table name) or the query's sources.</summary>
    private static SqlQuickInfo? ResolveColumnInBody(
        QuickInfoContext context,
        int select,
        TableSource? qualifier,
        string column,
        int depth)
    {
        // Resolve from just inside the SELECT with the usual scope walk: the body's own sources first, then
        // whatever the body can see outside (an APPLY body sees the sources to its left; a derived table, none).
        var tokens = context.Tokens;
        if (qualifier is { } q)
        {
            var source = q.Schema == null && q.Database == null && q.Name is { } alias &&
                FindAliasSource([.. tokens], select + 1, string.Empty, alias) is { } aliased
                ? aliased
                : q;
            return ResolveColumn(context, source, column, depth + 1);
        }

        return FindScopeColumn(context, tokens, select + 1, column, depth + 1);
    }

    /// <summary>Reads a select list item that is a bare column reference, optionally qualified and aliased,
    /// or a star. <paramref name="column"/> is null for a star.</summary>
    private static bool TryReadDirectColumn(
        List<LexToken> tokens,
        int start,
        int end,
        out TableSource? qualifier,
        out string? column,
        out string? outputName)
    {
        qualifier = null;
        column = null;
        outputName = null;
        if (end - start >= 3 && IsSourceIdentifier(tokens[start]) && IsOperator(tokens[start + 1], "="))
        {
            outputName = tokens[start].UnquotedText;
            start += 2;
        }
        else if (end - start >= 3 && IsWord(tokens[end - 2], "AS") && IsSourceIdentifier(tokens[end - 1]))
        {
            outputName = tokens[end - 1].UnquotedText;
            end -= 2;
        }
        else if (end - start >= 2 && IsSourceIdentifier(tokens[end - 1]) && IsSourceIdentifier(tokens[end - 2]))
        {
            outputName = tokens[end - 1].UnquotedText;
            end--;
        }

        // name, or up to three dot-separated qualifiers before it.
        var parts = new List<string>();
        for (var k = start; k < end; k++)
        {
            var expectName = (k - start) % 2 == 0;
            var token = tokens[k];
            if (expectName && IsOperator(token, "*") && k == end - 1)
            {
                if (outputName != null || parts.Count > 3)
                    return false;
                qualifier = ToSource(parts);
                return true;
            }
            if (expectName ? !IsSourceIdentifier(token) : token.Kind != LexTokenKind.Dot)
                return false;
            if (expectName)
                parts.Add(token.UnquotedText);
        }
        if ((end - start) % 2 == 0 || parts.Count is 0 or > 4)
            return false;

        column = parts[^1];
        outputName ??= column;
        parts.RemoveAt(parts.Count - 1);
        qualifier = ToSource(parts);
        return true;

        static TableSource? ToSource(List<string> names) => names.Count switch
        {
            0 => null,
            1 => new TableSource(names[0], null, null),
            2 => new TableSource(names[1], names[0], null),
            _ => new TableSource(names[^1], names[^2], names[^3])
        };
    }

    /// <summary>Finds the last definition of CTE <paramref name="name"/> before <paramref name="beforeIndex"/>.</summary>
    private static bool TryFindCteDefinition(
        List<LexToken> tokens,
        int beforeIndex,
        string name,
        out List<string>? explicitColumns,
        out int bodyStart,
        out int bodyEnd)
    {
        explicitColumns = null;
        bodyStart = bodyEnd = -1;
        var found = false;
        var limit = Math.Min(beforeIndex, tokens.Count);
        for (var i = 0; i < limit; i++)
        {
            if (!IsWord(tokens[i], "WITH") || !StartsCte(tokens, i + 1))
                continue;

            var j = i + 1;
            while (j < limit && IsSourceIdentifier(tokens[j]))
            {
                var cteName = tokens[j++].UnquotedText;
                List<string>? columns = null;
                if (j < tokens.Count && tokens[j].Kind == LexTokenKind.OpenParen)
                {
                    var close = SkipParenthesized(tokens, j);
                    columns = [];
                    for (var k = j + 1; k < close - 1; k++)
                    {
                        if (IsSourceIdentifier(tokens[k]))
                            columns.Add(tokens[k].UnquotedText);
                    }
                    j = close;
                }
                if (j + 1 >= tokens.Count || !IsWord(tokens[j], "AS") || tokens[j + 1].Kind != LexTokenKind.OpenParen)
                    break;

                var open = j + 1;
                var bodyClose = SkipParenthesized(tokens, open);
                if (string.Equals(cteName, name, StringComparison.OrdinalIgnoreCase))
                {
                    explicitColumns = columns;
                    bodyStart = open + 1;
                    bodyEnd = Math.Min(bodyClose, tokens.Count);
                    found = true;
                }
                j = bodyClose;
                if (j < tokens.Count && tokens[j].Kind == LexTokenKind.Comma)
                {
                    j++;
                    continue;
                }
                break;
            }
            i = Math.Max(i, j - 1);
        }
        return found;
    }

    private static SqlQuickInfo? ResolveObject(QuickInfoContext context, TableSource source)
    {
        if (source.Name is not { } name)
            return null;
        var db = source.Database == null
            ? context.EffectiveDb
            : ResolveDatabaseMetadata(source.Database, context.Snapshot, context.EffectiveDb);
        if (db == null)
            return null;

        var matches = db.FindObjects(name, source.Schema);
        if (matches.Count == 0)
            return null;
        var obj = PreferredObject(matches, source.Schema);
        var kind = obj.Kind switch
        {
            IntelliSenseObjectKind.UserTable or IntelliSenseObjectKind.SystemTable => SqlQuickInfoKind.Table,
            IntelliSenseObjectKind.View => SqlQuickInfoKind.View,
            IntelliSenseObjectKind.StoredProcedure or IntelliSenseObjectKind.ClrStoredProcedure
                or IntelliSenseObjectKind.ExtendedStoredProcedure => SqlQuickInfoKind.Procedure,
            IntelliSenseObjectKind.Synonym => SqlQuickInfoKind.Synonym,
            _ => SqlQuickInfoKind.Function
        };

        var qualified = string.IsNullOrEmpty(obj.SchemaName) ? obj.Name : $"{obj.SchemaName}.{obj.Name}";
        if (source.Database != null)
            qualified = $"{source.Database}.{qualified}";
        var signature = kind is SqlQuickInfoKind.Procedure or SqlQuickInfoKind.Function
            ? FormatSignature(db.GetParameters(obj.ObjectId), kind == SqlQuickInfoKind.Function)
            : null;
        return new SqlQuickInfo(kind, qualified, signature, null, context.Start, context.Length);
    }

    private static IntelliSenseObject PreferredObject(IReadOnlyList<IntelliSenseObject> matches, string? schema)
    {
        var best = matches[0];
        var bestScore = int.MinValue;
        foreach (var candidate in matches)
        {
            var score = (candidate.IsFromScript ? 100 : 0) + (candidate.IsSystem ? 0 : 10) +
                (schema == null && string.Equals(candidate.SchemaName, "dbo", StringComparison.OrdinalIgnoreCase) ? 20 : 0);
            if (score > bestScore)
            {
                bestScore = score;
                best = candidate;
            }
        }
        return best;
    }

    /// <summary>Formats a procedure or function parameter list as T-SQL, for example
    /// <c>(@Id int, @Total money OUTPUT) RETURNS int</c>. Parameter 0 is a function's return value.</summary>
    internal static string? FormatSignature(IReadOnlyList<IntelliSenseParameter> parameters, bool isFunction)
    {
        var builder = new StringBuilder();
        string? returns = null;
        var first = true;
        builder.Append('(');
        foreach (var parameter in parameters.OrderBy(p => p.ParameterId))
        {
            if (parameter.ParameterId == 0)
            {
                returns = parameter.FormatType();
                continue;
            }
            if (!first)
                builder.Append(", ");
            first = false;
            builder.Append(parameter.Name).Append(' ').Append(parameter.FormatType());
            if (parameter.IsOutput)
                builder.Append(" OUTPUT");
        }
        builder.Append(')');
        if (isFunction && !string.IsNullOrEmpty(returns))
            builder.Append(" RETURNS ").Append(returns);
        return builder.ToString();
    }

    /// <summary>The declared type of a variable or parameter (<c>DECLARE @v int</c>, <c>@p varchar(10)</c> in a
    /// procedure header, <c>DECLARE @t TABLE (…)</c>).</summary>
    private static SqlQuickInfo? ResolveVariable(
        List<LexToken> allTokens,
        int index,
        int start)
    {
        var name = allTokens[index].RawText;
        if (name.StartsWith("@@", StringComparison.Ordinal))
            return null;

        for (var i = 0; i < allTokens.Count; i++)
        {
            if (allTokens[i].Kind != LexTokenKind.Variable ||
                !string.Equals(allTokens[i].RawText, name, StringComparison.OrdinalIgnoreCase))
                continue;
            if (ReadDeclaredType(allTokens, i + 1) is { } type)
                return new SqlQuickInfo(SqlQuickInfoKind.Variable, allTokens[i].RawText, type, null, start, allTokens[index].Length);
        }
        return null;
    }

    private static string? ReadDeclaredType(List<LexToken> tokens, int i)
    {
        if (i < tokens.Count && IsWord(tokens[i], "AS"))
            i++;
        if (i >= tokens.Count || tokens[i].Kind is not (LexTokenKind.Word or LexTokenKind.QuotedIdentifier))
            return null;
        var first = tokens[i];
        if (IsWord(first, "TABLE") || IsWord(first, "CURSOR"))
            return first.UnquotedText.ToLowerInvariant();
        // A declared type is a (schema-qualified) name, never an operator keyword such as IS or IN.
        if (first.Kind == LexTokenKind.Word && !IsTypeName(first.UnquotedText))
            return null;

        var end = i;
        while (end + 2 < tokens.Count && tokens[end + 1].Kind == LexTokenKind.Dot &&
               tokens[end + 2].Kind is LexTokenKind.Word or LexTokenKind.QuotedIdentifier)
            end += 2;
        if (end + 1 < tokens.Count && tokens[end + 1].Kind == LexTokenKind.OpenParen)
            end = SkipParenthesized(tokens, end + 1) - 1;
        if (end >= tokens.Count)
            return null;

        var builder = new StringBuilder();
        for (var k = i; k <= end; k++)
        {
            var part = tokens[k];
            if (part.Kind == LexTokenKind.Comma)
                builder.Append(", ");
            else
            {
                if (builder.Length > 0 && part.Kind is LexTokenKind.Word or LexTokenKind.Number or LexTokenKind.QuotedIdentifier &&
                    tokens[k - 1].Kind is LexTokenKind.Word or LexTokenKind.Number or LexTokenKind.QuotedIdentifier)
                    builder.Append(' ');
                builder.Append(part.RawText);
            }
        }
        return builder.ToString();
    }

    private static bool IsTypeName(string word) =>
        !IsReservedKeyword(word) || FallbackSystemTypes.Contains(word, StringComparer.OrdinalIgnoreCase);

    private static SqlQuickInfo Info(QuickInfoContext context, SqlQuickInfoKind kind, string name) =>
        new(kind, name, null, null, context.Start, context.Length);
}
