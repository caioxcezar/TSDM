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
        var context = new QuickInfoContext(snapshot, effectiveDb, ctes, start, token.Length);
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

    /// <summary>Columns of the enclosing query's sources and DML target. Expression parentheses (function
    /// arguments, grouping) are transparent; a correlated subquery falls back to its outer queries, while a
    /// derived table cannot see the sources beside it (same scope walk as alias resolution).</summary>
    private static SqlQuickInfo? FindScopeColumn(QuickInfoContext context, List<LexToken> allTokens, int index, string name)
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
                    foreach (var source in EnumerateSourcesInQuery(allTokens, scope.Start, scopeLookupEnd))
                    {
                        if (ResolveColumn(context, source, name) is { } column)
                            return column;
                    }

                    var start = allTokens[scope.Start];
                    if ((IsWord(start, "UPDATE") || IsWord(start, "DELETE")) &&
                        TryReadDmlTarget(allTokens, scope.Start, out var target) && target is { } dmlTarget &&
                        ResolveColumn(context, dmlTarget, name) is { } targetColumn)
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

    private static SqlQuickInfo? ResolveColumn(QuickInfoContext context, TableSource source, string name)
    {
        if (source.Name is not { } table)
            return null;
        if (TryGetCteColumns(source, context.Ctes, out var cteColumns))
        {
            foreach (var cteColumn in cteColumns)
            {
                if (string.Equals(cteColumn, name, StringComparison.OrdinalIgnoreCase))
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
