using System.Collections.Frozen;
using System.Text.Json;

namespace Tsdm.Core;

/// <summary>One piece of a formatted signature; <see cref="IsCurrent"/> marks the parameter shown in bold.</summary>
public readonly record struct SqlSignatureSegment(string Text, bool IsCurrent);

/// <summary>A function or procedure declaration shown by Parameter Info (QE-004 §4, §7 Parameter info).</summary>
/// <param name="Name">Display name (built-in functions in upper case, catalog objects schema-qualified).</param>
/// <param name="Parameters">Parameter declarations in order, such as <c>number int</c> or <c>@Id int OUTPUT</c>.</param>
/// <param name="Returns">Return type of a function, or null for procedures.</param>
/// <param name="IsProcedure">True for stored procedures, whose arguments follow the name without parentheses.</param>
/// <param name="IsVariadic">True when the last parameter repeats (<c>CONCAT</c>, <c>COALESCE</c>).</param>
public sealed record SqlParameterSignature(
    string Name,
    IReadOnlyList<string> Parameters,
    string? Returns,
    bool IsProcedure = false,
    bool IsVariadic = false)
{
    /// <summary>True when the signature has a parameter at <paramref name="index"/>.</summary>
    public bool Accepts(int index) => index < Parameters.Count || (IsVariadic && Parameters.Count > 0);

    /// <summary>The parameter index shown in bold for the argument at <paramref name="argumentIndex"/>, or -1.</summary>
    public int CurrentParameter(int argumentIndex) =>
        argumentIndex < 0 ? -1
        : argumentIndex < Parameters.Count ? argumentIndex
        : IsVariadic && Parameters.Count > 0 ? Parameters.Count - 1
        : -1;

    /// <summary>The full declaration, for example <c>DATEDIFF(datepart, startdate datetime, enddate datetime) RETURNS int</c>,
    /// split so that the parameter for <paramref name="argumentIndex"/> is its own segment.</summary>
    public IReadOnlyList<SqlSignatureSegment> Format(int argumentIndex)
    {
        var current = CurrentParameter(argumentIndex);
        var segments = new List<SqlSignatureSegment>();
        var pending = new System.Text.StringBuilder(Name);
        pending.Append(IsProcedure ? (Parameters.Count > 0 ? " " : string.Empty) : "(");
        for (var i = 0; i < Parameters.Count; i++)
        {
            if (i > 0)
                pending.Append(", ");
            var text = IsVariadic && i == Parameters.Count - 1 ? $"{Parameters[i]} [, ...]" : Parameters[i];
            if (i == current)
            {
                segments.Add(new SqlSignatureSegment(pending.ToString(), false));
                pending.Clear();
                segments.Add(new SqlSignatureSegment(text, true));
            }
            else
                pending.Append(text);
        }
        if (!IsProcedure)
            pending.Append(')');
        if (!string.IsNullOrEmpty(Returns))
            pending.Append(" RETURNS ").Append(Returns);
        if (pending.Length > 0)
            segments.Add(new SqlSignatureSegment(pending.ToString(), false));
        return segments;
    }

    public override string ToString() => string.Concat(Format(-1).Select(s => s.Text));
}

/// <summary>Parameter Info for the call around the caret (QE-004 §7 Parameter info).</summary>
/// <param name="Signatures">The overloads, at least one.</param>
/// <param name="ArgumentIndex">Zero-based argument the caret is in.</param>
/// <param name="SelectedSignature">The overload shown first: the first that accepts the current argument.</param>
/// <param name="CallStart">Script offset of the called name; identifies the call and anchors the tooltip.</param>
/// <param name="ArgumentListStart">Script offset where the call's argument list begins (right after <c>(</c> for a
/// function, or right after the white space following an <c>EXEC</c> procedure name), or -1 when unspecified.</param>
public sealed record SqlParameterInfo(
    IReadOnlyList<SqlParameterSignature> Signatures,
    int ArgumentIndex,
    int SelectedSignature,
    int CallStart,
    int ArgumentListStart = -1);

/// <summary>Built-in function signatures loaded from the embedded <c>function-signatures.json</c> table.</summary>
public static class SqlBuiltInSignatures
{
    private static readonly FrozenDictionary<string, IReadOnlyList<Entry>> Functions = Load();

    /// <summary>Names with a shipped signature.</summary>
    public static IEnumerable<string> Names => Functions.Keys;

    /// <summary>The overloads of built-in <paramref name="name"/> available on <paramref name="engineMajorVersion"/>
    /// (when the version is unknown, those of the latest engine: every overload except one superseded by a later
    /// engine's, such as <c>DATEADD</c> with <c>number int</c> before SQL Server 2025), or an empty list. A function that the versioned
    /// <see cref="SqlVocabulary"/> introduces after the oldest supported engine is hidden on older engines.</summary>
    public static IReadOnlyList<SqlParameterSignature> Find(string name, int? engineMajorVersion)
    {
        if (!Functions.TryGetValue(name, out var entries))
            return [];
        if (engineMajorVersion is { } engine && IntroducedIn(name) is { } introduced && engine < introduced)
            return [];
        var upper = name.ToUpperInvariant();
        return
        [
            .. entries
                .Where(entry => engineMajorVersion is { } version
                    ? (entry.MinVersion is not { } min || version >= min) && (entry.MaxVersion is not { } max || version <= max)
                    : entry.MaxVersion is null)
                .Select(entry => new SqlParameterSignature(upper, Parameters(entry), Returns(entry), IsVariadic: entry.Variadic))
        ];
    }

    /// <summary>Prefix of the Core resource keys that state an input-dependent return type.</summary>
    internal const string ReturnsRuleResourcePrefix = "ParameterInfoReturns";

    /// <summary>Prefix of the Core resource keys that state the accepted types of a parameter.</summary>
    internal const string ParameterRuleResourcePrefix = "ParameterInfoParameter";

    /// <summary>The parameter declarations as shipped, with a parameter that has a rule stated by its localized
    /// resource (<c>origin (same type as date)</c>), keeping the SQL parameter names invariant (ADR-0002).</summary>
    private static string[] Parameters(Entry entry) =>
    [
        .. (entry.Parameters ?? []).Select(parameter =>
            entry.ParameterRules is { } rules && rules.TryGetValue(parameter, out var rule)
                ? Localizer.CoreText(ParameterRuleResourcePrefix + rule.Rule, [parameter, .. rule.Arguments ?? []])
                : parameter)
    ];

    /// <summary>A fixed SQL return type as shipped, or the localized rule for one that depends on the arguments
    /// (<c>type of check_expression</c>), with SQL types and parameter names kept invariant (ADR-0002).</summary>
    private static string? Returns(Entry entry) =>
        entry.ReturnsRule is { } rule
            ? Localizer.CoreText(ReturnsRuleResourcePrefix + rule, [.. entry.ReturnsArguments ?? []])
            : entry.Returns;

    /// <summary>The first supported engine version whose vocabulary lists <paramref name="name"/> as a system
    /// function, or null when the function is not versioned there (present since the oldest supported engine or
    /// not listed at all).</summary>
    public static int? IntroducedIn(string name)
    {
        var versions = SqlVocabulary.SupportedVersions;
        if (!SqlVocabulary.ForEngineVersion(versions[^1]).IsSystemFunction(name) ||
            SqlVocabulary.ForEngineVersion(versions[0]).IsSystemFunction(name))
            return null;
        return versions.First(version => SqlVocabulary.ForEngineVersion(version).IsSystemFunction(name));
    }

    private static FrozenDictionary<string, IReadOnlyList<Entry>> Load()
    {
        using var stream = typeof(SqlBuiltInSignatures).Assembly
            .GetManifestResourceStream("Tsdm.Core.SqlVocabulary.function-signatures.json")
            ?? throw new InvalidDataException("Missing built-in function signature resource.");
        var data = JsonSerializer.Deserialize<Table>(stream, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? throw new InvalidDataException("Empty built-in function signature resource.");
        return data.Functions.ToFrozenDictionary(
            pair => pair.Key,
            pair => (IReadOnlyList<Entry>)pair.Value,
            StringComparer.OrdinalIgnoreCase);
    }

    private sealed record Table(Dictionary<string, Entry[]> Functions);

    /// <summary>One overload: <see cref="Returns"/> is a SQL type; <see cref="ReturnsRule"/> instead names the
    /// <c>ParameterInfoReturns…</c> resource that states an input-dependent type, formatted with
    /// <see cref="ReturnsArguments"/> (SQL types and parameter names). <see cref="ParameterRules"/> maps a
    /// parameter to the <c>ParameterInfoParameter…</c> resource that states its accepted types.
    /// <see cref="MinVersion"/> and <see cref="MaxVersion"/> bound the engines that have the overload.</summary>
    private sealed record Entry(
        string[]? Parameters,
        string? Returns,
        bool Variadic,
        int? MinVersion,
        int? MaxVersion = null,
        string? ReturnsRule = null,
        string[]? ReturnsArguments = null,
        Dictionary<string, ParameterRule>? ParameterRules = null);

    /// <summary>A <c>ParameterInfoParameter…</c> resource, formatted with the parameter name, then
    /// <see cref="Arguments"/>.</summary>
    private sealed record ParameterRule(string Rule, string[]? Arguments = null);
}

public static partial class SqlCompletionEngine
{
    /// <summary>Words that precede a parenthesis that is a definition or column list, never a call.</summary>
    private static readonly HashSet<string> DefinitionIntroducers = new(StringComparer.OrdinalIgnoreCase)
    {
        "FUNCTION", "PROCEDURE", "PROC", "TABLE", "VIEW", "TYPE", "INDEX", "INTO", "INSERT", "REFERENCES", "ON",
        "INCLUDE", "UPDATE", "MERGE", "KEY", "UNIQUE", "TRIGGER", "WITH"
    };

    /// <summary>Words whose <c>ON</c> starts a search condition (a join or MERGE predicate) rather than the table
    /// and column list of a DDL statement.</summary>
    private static readonly HashSet<string> PredicateOnIntroducers = new(StringComparer.OrdinalIgnoreCase)
    {
        "JOIN", "USING"
    };

    /// <summary>Words whose <c>ON</c> is followed by a column list (<c>CREATE INDEX ix ON t (</c>) or a partition
    /// scheme (<c>CREATE TABLE t (…) ON ps (</c>), or that end the search for a join predicate.</summary>
    private static readonly HashSet<string> DefinitionOnIntroducers = new(StringComparer.OrdinalIgnoreCase)
    {
        "CREATE", "ALTER", "INDEX", "STATISTICS", "TABLE", "TRIGGER", "GRANT", "DENY", "REVOKE", "SELECT", "WHERE", "SET",
        "VALUES"
    };

    /// <summary>Words after which a parenthesis is either a table-valued function call or a table hint, never a
    /// scalar call.</summary>
    private static readonly HashSet<string> TableValuedCallIntroducers = new(StringComparer.OrdinalIgnoreCase)
    {
        "FROM", "JOIN", "APPLY"
    };

    /// <summary>Statement keywords beyond <see cref="StatementStarters"/> that end the argument list of an
    /// <c>EXEC</c> written without a semicolon, including unreserved ones that only start a statement
    /// (<c>ENABLE TRIGGER</c>, <c>DISABLE TRIGGER</c>, <c>SEND</c>, <c>RECEIVE</c>).</summary>
    private static readonly HashSet<string> ExecArgumentTerminators = new(StringComparer.OrdinalIgnoreCase)
    {
        "WAITFOR", "THROW", "RAISERROR", "BREAK", "CONTINUE", "GOTO", "OPEN", "FETCH", "CLOSE", "DEALLOCATE",
        "BULK", "CHECKPOINT", "DBCC", "KILL", "RECONFIGURE", "SHUTDOWN", "READTEXT", "WRITETEXT", "UPDATETEXT",
        "BACKUP", "RESTORE", "REVERT", "SETUSER", "ENABLE", "DISABLE", "SEND", "RECEIVE"
    };

    /// <summary>Resolves Parameter Info at <paramref name="caretOffset"/>: the innermost unclosed call to a known
    /// function, or the argument list of an <c>EXEC</c> procedure call, with the argument the caret is in
    /// (QE-004 §7 Parameter info). Returns null outside a call, for calls written inside comments and strings,
    /// inside unsupported bodies, and for extended stored procedures. With <paramref name="proceduresOnly"/> (a typed
    /// space) only the white space right after an <c>EXEC</c> procedure name, before any argument, is resolved, so a
    /// space elsewhere never loads script metadata or reopens a dismissed tooltip.</summary>
    public static SqlParameterInfo? GetParameterInfo(
        string scriptText,
        int caretOffset,
        IntelliSenseCatalogSnapshot? snapshot,
        string batchSeparator = BatchSplitter.DefaultSeparator,
        int? engineMajorVersion = null,
        bool proceduresOnly = false)
    {
        // Comments and string literals are skipped by the tokenizer, so a string argument keeps its call.
        if (string.IsNullOrEmpty(scriptText) || caretOffset <= 0 || caretOffset > scriptText.Length)
            return null;
        // A typed space looks only at the text just before the caret, so an ordinary space never scans the batch.
        if (proceduresOnly && !MayFollowExecProcedureName(offset => scriptText[offset], caretOffset))
            return null;

        var (batchStart, batchEnd) = FindCurrentBatch(scriptText, caretOffset, batchSeparator);
        if (batchEnd <= batchStart || caretOffset < batchStart)
            return null;
        var tokens = TokenizeForCompletion(scriptText[batchStart..caretOffset]);
        if (tokens.Count == 0 || IsInsideUnsupportedBody(tokens))
            return null;

        // Script objects are those declared before the called name, so the snapshot's memo serves every caret
        // position in the same call (and typing in its arguments) without parsing the script again.
        IntelliSenseDatabaseMetadata? effectiveDb = null;
        var effectiveDbLoaded = false;
        IntelliSenseDatabaseMetadata? EffectiveDb(int nameStart)
        {
            if (!effectiveDbLoaded)
            {
                effectiveDbLoaded = true;
                effectiveDb = snapshot?.GetEffectiveDatabaseBefore(
                    scriptText,
                    batchStart + nameStart,
                    batchSeparator: batchSeparator,
                    engineMajorVersion: engineMajorVersion);
            }
            return effectiveDb;
        }

        // Innermost unclosed parenthesis that calls a known function; grouping parentheses are transparent.
        var depth = 0;
        var commas = 0;
        for (var k = proceduresOnly ? -1 : tokens.Count - 1; k >= 0; k--)
        {
            var token = tokens[k];
            switch (token.Kind)
            {
                case LexTokenKind.CloseParen:
                    depth++;
                    continue;
                case LexTokenKind.Comma when depth == 0:
                    commas++;
                    continue;
                case LexTokenKind.Semicolon when depth == 0:
                    k = -1;
                    continue;
                case LexTokenKind.OpenParen when depth > 0:
                    depth--;
                    continue;
                case LexTokenKind.OpenParen:
                    if (ResolveFunctionCall(tokens, k, snapshot, EffectiveDb, engineMajorVersion) is { } call)
                        return Create(call.Signatures, commas, batchStart + call.NameStart, batchStart + token.End);
                    commas = 0;
                    continue;
            }
        }

        return ResolveExecCall(tokens, scriptText, batchStart, caretOffset, snapshot, EffectiveDb, proceduresOnly);
    }

    /// <summary>Refreshes an already-open Parameter Info tooltip using only the text from
    /// <see cref="SqlParameterInfo.CallStart"/> to <paramref name="caretOffset"/>, avoiding a full-script batch split
    /// and tokenization on every keystroke inside the call. Returns true when <paramref name="refreshed"/> is
    /// authoritative (updated argument index or nested call); returns false when the caret left
    /// <paramref name="current"/>, crossed a batch separator, or changed its header and the caller should fall back to
    /// an outer call or <see cref="GetParameterInfo"/>.</summary>
    public static bool TryRefreshParameterInfo(
        SqlParameterInfo current,
        string callText,
        int caretOffset,
        IntelliSenseCatalogSnapshot? snapshot,
        out SqlParameterInfo? refreshed,
        Func<string>? fullScriptProvider = null,
        string batchSeparator = BatchSplitter.DefaultSeparator,
        int? engineMajorVersion = null)
    {
        refreshed = null;
        if (current is null || current.Signatures.Count == 0 || string.IsNullOrEmpty(callText) ||
            caretOffset != current.CallStart + callText.Length)
            return false;

        if (callText.IndexOfAny(['\r', '\n']) >= 0)
        {
            var (batchStart, _) = FindCurrentBatch(callText, callText.Length, batchSeparator);
            if (batchStart > 0)
                return false;
        }

        var tokens = TokenizeForCompletion(callText);
        if (tokens.Count == 0)
            return false;

        IntelliSenseDatabaseMetadata? effectiveDb = null;
        var effectiveDbLoaded = false;
        var effectiveDbUnavailable = false;
        IntelliSenseDatabaseMetadata? EffectiveDb(int nameStart)
        {
            if (!effectiveDbLoaded)
            {
                effectiveDbLoaded = true;
                if (snapshot == null)
                    return null;
                if (fullScriptProvider == null)
                {
                    effectiveDbUnavailable = true;
                    return null;
                }
                effectiveDb = snapshot.GetEffectiveDatabaseBefore(
                    fullScriptProvider(),
                    current.CallStart + nameStart,
                    batchSeparator: batchSeparator,
                    engineMajorVersion: engineMajorVersion);
            }
            return effectiveDb;
        }

        if (!current.Signatures[0].IsProcedure)
        {
            if (tokens[0].Kind is not (LexTokenKind.Word or LexTokenKind.QuotedIdentifier))
                return false;
            var nameEnd = 0;
            while (nameEnd + 2 < tokens.Count && tokens[nameEnd + 1].Kind == LexTokenKind.Dot &&
                   tokens[nameEnd + 2].Kind is LexTokenKind.Word or LexTokenKind.QuotedIdentifier)
                nameEnd += 2;
            var open = nameEnd + 1;
            if (open >= tokens.Count || tokens[open].Kind != LexTokenKind.OpenParen)
                return false;

            var verifyDepth = 1;
            for (var k = open + 1; k < tokens.Count; k++)
            {
                if (tokens[k].Kind == LexTokenKind.OpenParen)
                    verifyDepth++;
                else if (tokens[k].Kind == LexTokenKind.CloseParen)
                {
                    verifyDepth--;
                    if (verifyDepth == 0)
                        return false;
                }
                else if (tokens[k].Kind == LexTokenKind.Semicolon && verifyDepth == 1)
                    return false;
            }

            var depth = 0;
            var commas = 0;
            for (var k = tokens.Count - 1; k >= open; k--)
            {
                var token = tokens[k];
                switch (token.Kind)
                {
                    case LexTokenKind.CloseParen:
                        depth++;
                        continue;
                    case LexTokenKind.Comma when depth == 0:
                        commas++;
                        continue;
                    case LexTokenKind.Semicolon when depth == 0:
                        return false;
                    case LexTokenKind.OpenParen when depth > 0:
                        depth--;
                        continue;
                    case LexTokenKind.OpenParen when k == open:
                        refreshed = Create(current.Signatures, commas, current.CallStart, current.CallStart + token.End);
                        return true;
                    case LexTokenKind.OpenParen:
                        if (ResolveFunctionCall(tokens, k, snapshot, EffectiveDb, engineMajorVersion) is { } nested)
                        {
                            refreshed = Create(nested.Signatures, commas, current.CallStart + nested.NameStart, current.CallStart + token.End);
                            return true;
                        }
                        if (effectiveDbUnavailable)
                            return false;
                        commas = 0;
                        continue;
                }
            }
            return false;
        }

        if (!IsSourceIdentifier(tokens[0]))
            return false;
        var procedure = ReadNameChain(tokens, 0, out var argsStart);
        if (procedure is not { Name: not null } || tokens[argsStart - 1].End >= callText.Length ||
            !char.IsWhiteSpace(callText[tokens[argsStart - 1].End]))
            return false;

        var funcDepth = 0;
        var funcCommas = 0;
        for (var k = tokens.Count - 1; k >= argsStart; k--)
        {
            var token = tokens[k];
            switch (token.Kind)
            {
                case LexTokenKind.CloseParen:
                    funcDepth++;
                    continue;
                case LexTokenKind.Comma when funcDepth == 0:
                    funcCommas++;
                    continue;
                case LexTokenKind.Semicolon when funcDepth == 0:
                    return false;
                case LexTokenKind.OpenParen when funcDepth > 0:
                    funcDepth--;
                    continue;
                case LexTokenKind.OpenParen:
                    if (ResolveFunctionCall(tokens, k, snapshot, EffectiveDb, engineMajorVersion) is { } nested)
                    {
                        refreshed = Create(nested.Signatures, funcCommas, current.CallStart + nested.NameStart, current.CallStart + token.End);
                        return true;
                    }
                    if (effectiveDbUnavailable)
                        return false;
                    funcCommas = 0;
                    continue;
            }
        }

        var execDepth = 0;
        for (var k = argsStart; k < tokens.Count; k++)
        {
            var token = tokens[k];
            if (token.Kind == LexTokenKind.Semicolon)
                return false;
            if (token.Kind == LexTokenKind.OpenParen)
            {
                execDepth++;
                continue;
            }
            if (token.Kind == LexTokenKind.CloseParen)
            {
                if (execDepth == 0)
                    return false;
                execDepth--;
                continue;
            }
            if (execDepth > 0 || token.Kind != LexTokenKind.Word)
                continue;
            if (ProcedureIntroducers.Contains(token.UnquotedText) ||
                StatementStarters.Contains(token.UnquotedText) ||
                (ExecArgumentTerminators.Contains(token.UnquotedText) && StartsExecTerminatingStatement(tokens, k)))
                return false;
        }
        if (execDepth != 0)
            return false;

        var argument = ResolveExecArgumentIndex(tokens, argsStart, current.Signatures[0]);
        refreshed = new SqlParameterInfo(current.Signatures, argument, 0, current.CallStart, current.CallStart + tokens[argsStart - 1].End + 1);
        return true;
    }

    /// <summary>How far back a line comment between <c>EXEC</c> and a name on the next line is looked for.</summary>
    private const int MaxCommentLookBack = 512;

    /// <summary>Longest bracketed or double-quoted identifier part, with every closing delimiter doubled.</summary>
    private const int MaxDelimitedIdentifierLength = 2 * 128 + 2;

    /// <summary>Cheap check that a space typed at <paramref name="caretOffset"/> may follow an <c>EXEC</c> procedure
    /// name: reading back from the caret over white space, a dotted name (<c>db..p</c>, <c>[s].[p]</c>) and an
    /// optional <c>@rc =</c> reaches <c>EXEC</c> or <c>EXECUTE</c>. Only characters near the caret are read, so a
    /// space after <c>SELECT</c> in a large batch costs a few character reads. False only when no <c>EXEC</c> call
    /// can end there; a comment between <c>EXEC</c> and the name returns true and is left to the full resolver.</summary>
    public static bool MayFollowExecProcedureName(Func<int, char> charAt, int caretOffset)
    {
        ArgumentNullException.ThrowIfNull(charAt);
        var i = caretOffset - 1;
        if (i < 0 || !char.IsWhiteSpace(charAt(i)))
            return false;
        return MayEndProcedureName(charAt, SkipWhiteSpaceBackward(charAt, i), 0);
    }

    /// <summary>True when the identifier part ending at <paramref name="end"/> may end a procedure name after
    /// <c>EXEC</c>, given <paramref name="parts"/> parts already read after it. A delimited part with an embedded
    /// opening bracket (<c>[p[q]</c>) has several possible starts, and each is tried.</summary>
    private static bool MayEndProcedureName(Func<int, char> charAt, int end, int parts)
    {
        if (end < 0)
            return false;
        var last = charAt(end);
        if (last is ']' or '"')
        {
            var open = last == ']' ? '[' : '"';
            for (var k = end - 1; k >= 0 && end - k < MaxDelimitedIdentifierLength; k--)
            {
                var c = charAt(k);
                if (c == last && k > 0 && charAt(k - 1) == last)
                {
                    // An escaped closing delimiter ("" or ]]) inside the part.
                    k--;
                    continue;
                }
                if (c == open && MayPrecedeProcedureNamePart(charAt, k, parts + 1))
                    return true;
                if (c == last)
                    return false;
            }
            return false;
        }
        var start = ReadRegularIdentifierPartBackward(charAt, end);
        return start >= 0 && MayPrecedeProcedureNamePart(charAt, start, parts + 1);
    }

    /// <summary>True when the text before the name part starting at <paramref name="partStart"/> continues a
    /// procedure name after <c>EXEC</c>: a dot (omitted parts as in <c>Sample..p</c> are allowed), an optional
    /// <c>@rc =</c>, then <c>EXEC</c>, <c>EXECUTE</c> or a comment.</summary>
    private static bool MayPrecedeProcedureNamePart(Func<int, char> charAt, int partStart, int parts)
    {
        var i = SkipWhiteSpaceBackward(charAt, partStart - 1);
        if (i >= 0 && charAt(i) == '.')
        {
            var dot = i;
            while (i >= 0 && (charAt(i) == '.' || char.IsWhiteSpace(charAt(i))))
                i--;
            // A comment before the dot (dbo /* c */ .p) is left to the full resolver, like one after EXEC.
            return parts < 4 && (MayEndProcedureName(charAt, i, parts) || MayFollowComment(charAt, i, dot));
        }

        var nameStart = partStart;
        var beforeName = i;
        if (i >= 0 && charAt(i) == '=')
        {
            // EXEC @rc = name
            i = SkipWhiteSpaceBackward(charAt, i - 1);
            var variableStart = ReadRegularIdentifierPartBackward(charAt, i);
            if (variableStart < 0 || charAt(variableStart) != '@')
                return false;
            i = SkipWhiteSpaceBackward(charAt, variableStart - 1);
        }

        // The word before the name, read at most one character past EXECUTE.
        var wordStart = i;
        while (wordStart >= 0 && i - wordStart <= "EXECUTE".Length && IsIdentifierPartChar(charAt(wordStart)))
            wordStart--;
        var length = i - wordStart;
        if ((length == 4 && MatchesWord(charAt, wordStart + 1, "EXEC")) ||
            (length == 7 && MatchesWord(charAt, wordStart + 1, "EXECUTE")))
            return true;
        return MayFollowComment(charAt, beforeName, nameStart);
    }

    private static int SkipWhiteSpaceBackward(Func<int, char> charAt, int i)
    {
        while (i >= 0 && char.IsWhiteSpace(charAt(i)))
            i--;
        return i;
    }

    /// <summary>Start of the undelimited identifier part ending at <paramref name="end"/>, or -1 when none ends there.</summary>
    private static int ReadRegularIdentifierPartBackward(Func<int, char> charAt, int end)
    {
        if (end < 0)
            return -1;
        var start = end;
        while (start >= 0 && end - start < 128 && IsIdentifierPartChar(charAt(start)))
            start--;
        return start == end ? -1 : start + 1;
    }

    private static bool MatchesWord(Func<int, char> charAt, int start, string word)
    {
        for (var k = 0; k < word.Length; k++)
        {
            if (char.ToUpperInvariant(charAt(start + k)) != word[k])
                return false;
        }
        return true;
    }

    /// <summary>True when a comment may end at <paramref name="end"/>, before the name or dot starting at
    /// <paramref name="nameStart"/>: the text there ends a block comment, or <paramref name="nameStart"/> is on a
    /// later line than a line with <c>--</c>.</summary>
    private static bool MayFollowComment(Func<int, char> charAt, int end, int nameStart)
    {
        if (end < 1)
            return false;
        if (charAt(end) == '/' && charAt(end - 1) == '*')
            return true;
        var lineBreak = false;
        for (var k = end + 1; k < nameStart && !lineBreak; k++)
            lineBreak = charAt(k) is '\n' or '\r';
        if (!lineBreak)
            return false;
        for (var k = end; k > 0 && end - k < MaxCommentLookBack && charAt(k) is not ('\n' or '\r'); k--)
        {
            if (charAt(k) == '-' && charAt(k - 1) == '-')
                return true;
        }
        return false;
    }

    private static SqlParameterInfo? Create(IReadOnlyList<SqlParameterSignature> signatures, int argument, int callStart, int argumentListStart)
    {
        if (signatures.Count == 0)
            return null;
        var selected = 0;
        while (selected < signatures.Count - 1 && !signatures[selected].Accepts(argument))
            selected++;
        return new SqlParameterInfo(signatures, argument, selected, callStart, argumentListStart);
    }

    private static (IReadOnlyList<SqlParameterSignature> Signatures, int NameStart)? ResolveFunctionCall(
        List<LexToken> tokens,
        int open,
        IntelliSenseCatalogSnapshot? snapshot,
        Func<int, IntelliSenseDatabaseMetadata?> effectiveDb,
        int? engineMajorVersion)
    {
        var nameIndex = open - 1;
        if (nameIndex < 0 || tokens[nameIndex].Kind is not (LexTokenKind.Word or LexTokenKind.QuotedIdentifier))
            return null;

        // The dot-qualified name ending just before the parenthesis.
        var parts = new List<string> { tokens[nameIndex].UnquotedText };
        var chainStart = nameIndex;
        while (chainStart >= 2 && tokens[chainStart - 1].Kind == LexTokenKind.Dot &&
               tokens[chainStart - 2].Kind is LexTokenKind.Word or LexTokenKind.QuotedIdentifier)
        {
            chainStart -= 2;
            parts.Insert(0, tokens[chainStart].UnquotedText);
        }
        var introducer = chainStart > 0 && tokens[chainStart - 1].Kind == LexTokenKind.Word
            ? tokens[chainStart - 1].UnquotedText
            : null;
        if (introducer != null && DefinitionIntroducers.Contains(introducer) &&
            !(string.Equals(introducer, "ON", StringComparison.OrdinalIgnoreCase) && IsPredicateOn(tokens, chainStart - 1)))
            return null;
        // WITH c AS (…), d ( names the columns of a later common table expression.
        if (chainStart > 0 && tokens[chainStart - 1].Kind == LexTokenKind.Comma && FollowsCommonTableExpression(tokens, chainStart - 1))
            return null;
        // After FROM/JOIN/APPLY (or a comma in a FROM source list) only a table-valued function is a call;
        // anything else is a table hint list.
        var tableValuedOnly = (introducer != null && TableValuedCallIntroducers.Contains(introducer)) ||
            (chainStart > 0 && tokens[chainStart - 1].Kind == LexTokenKind.Comma && IsTableSourceComma(tokens, chainStart - 1));

        if (parts.Count == 1 && tokens[nameIndex].Kind == LexTokenKind.Word &&
            SqlBuiltInSignatures.Find(parts[0], engineMajorVersion) is { Count: > 0 } builtIn)
        {
            if (tableValuedOnly)
                builtIn = [.. builtIn.Where(signature => string.Equals(signature.Returns, "TABLE", StringComparison.OrdinalIgnoreCase))];
            if (builtIn.Count > 0)
                return (builtIn, tokens[nameIndex].Start);
        }

        var name = parts[^1];
        var schema = parts.Count >= 2 ? parts[^2] : null;
        var database = parts.Count >= 3 ? parts[^3] : null;
        var effective = effectiveDb(tokens[chainStart].Start);
        var db = database == null ? effective : ResolveDatabaseMetadata(database, snapshot, effective);
        if (db == null)
            return null;
        var function = db.FindObjects(name, schema)
            .FirstOrDefault(obj => tableValuedOnly ? IsTableValuedFunctionObject(obj.Kind) : IsFunctionObject(obj.Kind));
        if (function == null)
            return null;
        return ([CatalogSignature(db, function, database, isProcedure: false)], tokens[chainStart].Start);
    }

    /// <summary>True when the comma at <paramref name="comma"/> separates table sources in a <c>FROM</c> clause
    /// (<c>FROM dbo.T, LEN (NOLOCK)</c>, <c>FROM dbo.T, STRING_SPLIT(</c>), where only a table-valued function is a
    /// call and a table name followed by <c>(</c> is a table hint list.</summary>
    private static bool IsTableSourceComma(List<LexToken> tokens, int comma)
    {
        var depth = 0;
        var caseDepth = 0;
        for (var k = comma - 1; k >= 0; k--)
        {
            var token = tokens[k];
            if (token.Kind == LexTokenKind.CloseParen)
                depth++;
            else if (token.Kind == LexTokenKind.OpenParen)
            {
                if (depth == 0)
                    return false;
                depth--;
            }
            else if (token.Kind == LexTokenKind.Semicolon && depth == 0)
                return false;
            else if (depth == 0 && token.Kind == LexTokenKind.Word)
            {
                if (IsWord(token, "END"))
                {
                    if (k + 1 < tokens.Count && (IsWord(tokens[k + 1], "TRY") || IsWord(tokens[k + 1], "CATCH")))
                        return false;
                    caseDepth++;
                    continue;
                }
                if (IsWord(token, "CASE"))
                {
                    if (caseDepth == 0)
                        return false;
                    caseDepth--;
                    continue;
                }
                if (caseDepth > 0)
                {
                    if (IsWord(token, "BEGIN"))
                        return false;
                    continue;
                }
                if (TableValuedCallIntroducers.Contains(token.UnquotedText))
                    return true;
                if (IsWord(token, "WITH") && k + 1 < tokens.Count && tokens[k + 1].Kind == LexTokenKind.OpenParen)
                    continue;
                if (IsWord(token, "FOR") && k + 1 < tokens.Count && IsWord(tokens[k + 1], "SYSTEM_TIME"))
                    continue;
                if (SourceListTerminators.Contains(token.UnquotedText) ||
                    StatementStarters.Contains(token.UnquotedText) ||
                    SetOperators.Contains(token.UnquotedText) ||
                    IsWord(token, "VALUES") ||
                    IsWord(token, "INTO"))
                    return false;
            }
        }
        return false;
    }

    /// <summary>True when the comma at <paramref name="comma"/> follows a common table expression definition,
    /// <c>name [(columns)] AS (query)</c>, in a list that starts with <c>WITH</c>.</summary>
    private static bool FollowsCommonTableExpression(List<LexToken> tokens, int comma)
    {
        while (true)
        {
            var open = comma > 0 && tokens[comma - 1].Kind == LexTokenKind.CloseParen
                ? FindMatchingOpenParen(tokens, comma - 1)
                : -1;
            if (open < 1 || !IsWord(tokens[open - 1], "AS"))
                return false;
            var name = open - 2;
            if (name >= 0 && tokens[name].Kind == LexTokenKind.CloseParen)
                name = FindMatchingOpenParen(tokens, name) - 1;
            if (name < 1 || tokens[name].Kind is not (LexTokenKind.Word or LexTokenKind.QuotedIdentifier))
                return false;
            if (IsWord(tokens[name - 1], "WITH"))
                return true;
            if (tokens[name - 1].Kind != LexTokenKind.Comma)
                return false;
            comma = name - 1;
        }
    }

    /// <summary>True when the <c>ON</c> at <paramref name="on"/> starts a join or MERGE search condition: the nearest
    /// clause word before it at the same nesting level is <c>JOIN</c> or <c>USING</c> rather than a DDL word.</summary>
    private static bool IsPredicateOn(List<LexToken> tokens, int on)
    {
        var depth = 0;
        for (var k = on - 1; k >= 0; k--)
        {
            var token = tokens[k];
            if (token.Kind == LexTokenKind.CloseParen)
                depth++;
            else if (token.Kind == LexTokenKind.OpenParen)
            {
                if (depth == 0)
                    return false;
                depth--;
            }
            else if (token.Kind == LexTokenKind.Semicolon && depth == 0)
                return false;
            else if (depth == 0 && token.Kind == LexTokenKind.Word)
            {
                if (PredicateOnIntroducers.Contains(token.UnquotedText))
                    return true;
                if (DefinitionOnIntroducers.Contains(token.UnquotedText))
                    return false;
            }
        }
        return false;
    }

    private static SqlParameterInfo? ResolveExecCall(
        List<LexToken> tokens,
        string scriptText,
        int batchStart,
        int caretOffset,
        IntelliSenseCatalogSnapshot? snapshot,
        Func<int, IntelliSenseDatabaseMetadata?> effectiveDbProvider,
        bool atProcedureNameOnly)
    {
        var exec = -1;
        var depth = 0;
        for (var k = tokens.Count - 1; k >= 0 && exec < 0; k--)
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
            if (ProcedureIntroducers.Contains(token.UnquotedText))
                exec = k;
            else if (StatementStarters.Contains(token.UnquotedText) ||
                (ExecArgumentTerminators.Contains(token.UnquotedText) && StartsExecTerminatingStatement(tokens, k)))
                return null;
        }
        if (exec < 0)
            return null;

        var i = exec + 1;
        if (i + 1 < tokens.Count && tokens[i].Kind == LexTokenKind.Variable && IsOperator(tokens[i + 1], "="))
            i += 2;
        if (i >= tokens.Count || !IsSourceIdentifier(tokens[i]))
            return null;
        var procedure = ReadNameChain(tokens, i, out var argsStart);
        // The argument list starts after the name and at least one character of white space.
        if (procedure is not { Name: { } name } || batchStart + tokens[argsStart - 1].End >= caretOffset ||
            !char.IsWhiteSpace(scriptText[batchStart + tokens[argsStart - 1].End]))
            return null;
        // A typed space opens the tooltip only right after the procedure name: only white space may separate them,
        // so a space after an argument or inside a comment never reopens a dismissed tooltip.
        if (atProcedureNameOnly && (argsStart < tokens.Count ||
            !string.IsNullOrWhiteSpace(scriptText[(batchStart + tokens[argsStart - 1].End)..caretOffset])))
            return null;

        // Script metadata is resolved only once the caret is known to be in an EXEC argument list.
        var effectiveDb = effectiveDbProvider(tokens[i].Start);
        var db = procedure.Value.Database == null
            ? effectiveDb
            : ResolveDatabaseMetadata(procedure.Value.Database, snapshot, effectiveDb);
        // Extended stored procedures are not supported: the call shows nothing rather than another schema's procedure.
        var target = db?.FindProcedure(name, procedure.Value.Schema);
        if (db == null || target is null or { Kind: IntelliSenseObjectKind.ExtendedStoredProcedure })
            return null;
        var signature = CatalogSignature(db, target, procedure.Value.Database, isProcedure: true);

        var argument = ResolveExecArgumentIndex(tokens, argsStart, signature);
        return new SqlParameterInfo([signature], argument, 0, batchStart + tokens[i].Start, batchStart + tokens[argsStart - 1].End + 1);
    }

    /// <summary>Positional argument index, or the index of the parameter named at the start of the current argument
    /// (<c>@p = …</c>).</summary>
    private static int ResolveExecArgumentIndex(List<LexToken> tokens, int argsStart, SqlParameterSignature signature)
    {
        var argument = 0;
        var segmentStart = argsStart;
        var depth = 0;
        for (var k = argsStart; k < tokens.Count; k++)
        {
            if (tokens[k].Kind == LexTokenKind.OpenParen)
                depth++;
            else if (tokens[k].Kind == LexTokenKind.CloseParen)
                depth = Math.Max(0, depth - 1);
            else if (tokens[k].Kind == LexTokenKind.Comma && depth == 0)
            {
                argument++;
                segmentStart = k + 1;
            }
        }
        if (segmentStart + 1 < tokens.Count && tokens[segmentStart].Kind == LexTokenKind.Variable &&
            IsOperator(tokens[segmentStart + 1], "="))
        {
            var named = signature.Parameters
                .Select((text, index) => (text, index))
                .FirstOrDefault(p => p.text.StartsWith(tokens[segmentStart].RawText + " ", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(p.text, tokens[segmentStart].RawText, StringComparison.OrdinalIgnoreCase));
            argument = named.text == null ? -1 : named.index;
        }
        return argument;
    }

    /// <summary>True when the terminator word at <paramref name="k"/> starts a statement rather than naming an object
    /// or an argument: it is not part of a dotted name, not the procedure name right after <c>EXEC</c> (or
    /// <c>EXEC @rc =</c>), and the unreserved words that open a statement are followed by their statement syntax
    /// (<c>ENABLE</c>/<c>DISABLE TRIGGER</c>, <c>SEND ON</c>), so <c>EXEC dbo.Send</c> or <c>EXEC Enable</c> stay calls.</summary>
    private static bool StartsExecTerminatingStatement(List<LexToken> tokens, int k)
    {
        if (k > 0 && tokens[k - 1].Kind == LexTokenKind.Dot)
            return false;
        if (k + 1 < tokens.Count && tokens[k + 1].Kind == LexTokenKind.Dot)
            return false;
        if (k > 0 && tokens[k - 1].Kind == LexTokenKind.Word && ProcedureIntroducers.Contains(tokens[k - 1].UnquotedText))
            return false;
        if (k > 2 && IsOperator(tokens[k - 1], "=") && tokens[k - 2].Kind == LexTokenKind.Variable &&
            tokens[k - 3].Kind == LexTokenKind.Word && ProcedureIntroducers.Contains(tokens[k - 3].UnquotedText))
            return false;
        var next = k + 1 < tokens.Count && tokens[k + 1].Kind == LexTokenKind.Word ? tokens[k + 1].UnquotedText : null;
        return tokens[k].UnquotedText.ToUpperInvariant() switch
        {
            "ENABLE" or "DISABLE" => string.Equals(next, "TRIGGER", StringComparison.OrdinalIgnoreCase),
            "SEND" => string.Equals(next, "ON", StringComparison.OrdinalIgnoreCase),
            _ => true
        };
    }

    private static bool IsFunctionObject(IntelliSenseObjectKind kind) => kind is
        IntelliSenseObjectKind.ScalarFunction or
        IntelliSenseObjectKind.ClrScalarFunction or
        IntelliSenseObjectKind.InlineTableValuedFunction or
        IntelliSenseObjectKind.TableValuedFunction or
        IntelliSenseObjectKind.ClrTableValuedFunction;

    private static bool IsTableValuedFunctionObject(IntelliSenseObjectKind kind) => kind is
        IntelliSenseObjectKind.InlineTableValuedFunction or
        IntelliSenseObjectKind.TableValuedFunction or
        IntelliSenseObjectKind.ClrTableValuedFunction;

    private static SqlParameterSignature CatalogSignature(
        IntelliSenseDatabaseMetadata db,
        IntelliSenseObject obj,
        string? database,
        bool isProcedure)
    {
        var qualified = string.IsNullOrEmpty(obj.SchemaName) ? obj.Name : $"{obj.SchemaName}.{obj.Name}";
        if (database != null)
            qualified = $"{database}.{qualified}";

        string? returns = null;
        var parameters = new List<string>();
        foreach (var parameter in db.GetParameters(obj.ObjectId).OrderBy(p => p.ParameterId))
        {
            if (parameter.ParameterId == 0)
            {
                returns = parameter.FormatType();
                continue;
            }
            var text = $"{parameter.Name} {parameter.FormatType()}";
            parameters.Add(parameter.IsOutput ? text + " OUTPUT" : text);
        }
        if (!isProcedure && returns == null && obj.Kind is IntelliSenseObjectKind.InlineTableValuedFunction or
                IntelliSenseObjectKind.TableValuedFunction or IntelliSenseObjectKind.ClrTableValuedFunction)
            returns = "TABLE";
        return new SqlParameterSignature(qualified, parameters, isProcedure ? null : returns, isProcedure);
    }
}
