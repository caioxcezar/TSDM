using System.Globalization;

namespace Tsdm.Core;

/// <summary>Token categories matching QE-002 §5 default syntax colors.</summary>
public enum SqlTokenKind
{
    PlainText,
    Keyword,
    String,
    Comment,
    Function,
    SystemObject,
    StoredProcedure,
    Operator,
    Number,
    QuotedIdentifier,
    Variable,
    TemplateParameter,
    SqlCmdCommand
}

/// <summary>Multiline lexical state carried from the end of one line to the start of the next.</summary>
public enum SqlLexMode
{
    Code,
    String,
    QuotedIdentifier,
    BracketIdentifier,
    BlockComment
}

/// <summary>End-of-line lexer state; re-lexing stops at the first line whose state is unchanged
/// (QE-002 §7 Tokenizer 1).</summary>
public readonly record struct SqlLexState(SqlLexMode Mode, int CommentDepth)
{
    public static SqlLexState Initial => new(SqlLexMode.Code, 0);
}

/// <summary>One token within a single physical line, using zero-based character offsets.</summary>
public readonly record struct SqlToken(int Start, int Length, SqlTokenKind Kind)
{
    public int End => Start + Length;
}

/// <summary>Hand-written, line-incremental T-SQL lexer (QE-002 §5, §7).</summary>
public static class SqlTokenizer
{
    /// <summary>Computes only the end-of-line lexical state without allocating tokens, for fast
    /// incremental state propagation across large scripts.</summary>
    public static SqlLexState ScanLineState(ReadOnlySpan<char> line, SqlLexState startState) =>
        ScanLineState(line, startState, sqlCmdMode: false);

    /// <summary>As <see cref="ScanLineState(ReadOnlySpan{char}, SqlLexState)"/>; in SQLCMD mode a
    /// command line leaves the state unchanged (P2-008 §7.2).</summary>
    public static SqlLexState ScanLineState(ReadOnlySpan<char> line, SqlLexState startState, bool sqlCmdMode)
    {
        if (sqlCmdMode && startState == SqlLexState.Initial && SqlCmdScript.CommandStart(line) >= 0)
            return SqlLexState.Initial;
        var mode = startState.Mode;
        var depth = startState.CommentDepth;
        var i = 0;
        while (i < line.Length)
        {
            switch (mode)
            {
                case SqlLexMode.BlockComment:
                    i = AdvanceBlockComment(line, i, ref mode, ref depth);
                    break;
                case SqlLexMode.String:
                    i = AdvanceDelimited(line, i, '\'', ref mode);
                    break;
                case SqlLexMode.QuotedIdentifier:
                    i = AdvanceDelimited(line, i, '"', ref mode);
                    break;
                case SqlLexMode.BracketIdentifier:
                    i = AdvanceDelimited(line, i, ']', ref mode);
                    break;
                default:
                    var c = line[i];
                    var next = i + 1 < line.Length ? line[i + 1] : '\0';
                    if (c == '-' && next == '-')
                        return SqlLexState.Initial;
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
        return new SqlLexState(mode, depth);
    }

    /// <summary>Tokenizes one line and returns the ending <see cref="SqlLexState"/>.</summary>
    public static IReadOnlyList<SqlToken> TokenizeLine(ReadOnlySpan<char> line, SqlLexState startState,
        SqlVocabulary vocabulary, out SqlLexState endState, string batchSeparator = BatchSplitter.DefaultSeparator)
    {
        List<SqlToken> tokens = [];
        endState = TokenizeLine(line, startState, vocabulary, tokens, batchSeparator);
        return tokens;
    }

    /// <summary>Tokenizes one line into <paramref name="tokens"/> (cleared first) and returns the
    /// ending <see cref="SqlLexState"/>.</summary>
    public static SqlLexState TokenizeLine(ReadOnlySpan<char> line, SqlLexState startState,
        SqlVocabulary vocabulary, List<SqlToken> tokens, string batchSeparator = BatchSplitter.DefaultSeparator,
        bool recognizeTemplateParameters = true, bool sqlCmdMode = false)
    {
        ArgumentNullException.ThrowIfNull(vocabulary);
        ArgumentNullException.ThrowIfNull(tokens);
        tokens.Clear();

        // P2-008 §4: in SQLCMD mode a command line, from its ':' or '!!' to the end, is one token
        // shaded as a SQLCMD command; any comments before it keep their own color.
        if (sqlCmdMode && startState == SqlLexState.Initial && SqlCmdScript.CommandStart(line) is var command and >= 0)
        {
            if (command > 0 && !line[..command].IsWhiteSpace())
                TokenizeLine(line[..command], SqlLexState.Initial, vocabulary, tokens, batchSeparator,
                    recognizeTemplateParameters);
            tokens.Add(new SqlToken(command, line.Length - command, SqlTokenKind.SqlCmdCommand));
            return SqlLexState.Initial;
        }

        if (startState == SqlLexState.Initial &&
            !string.IsNullOrWhiteSpace(batchSeparator) &&
            TryTokenizeSeparatorLine(line, batchSeparator, tokens))
            return SqlLexState.Initial;

        var mode = startState.Mode;
        var depth = startState.CommentDepth;
        var i = 0;

        while (i < line.Length)
        {
            if (mode == SqlLexMode.BlockComment)
            {
                var start = i;
                i = AdvanceBlockComment(line, i, ref mode, ref depth);
                tokens.Add(new SqlToken(start, i - start, SqlTokenKind.Comment));
                continue;
            }

            if (mode == SqlLexMode.String)
            {
                var start = i;
                i = AdvanceDelimited(line, i, '\'', ref mode);
                tokens.Add(new SqlToken(start, i - start, SqlTokenKind.String));
                continue;
            }

            if (mode == SqlLexMode.QuotedIdentifier)
            {
                var start = i;
                i = AdvanceDelimited(line, i, '"', ref mode);
                tokens.Add(new SqlToken(start, i - start, SqlTokenKind.QuotedIdentifier));
                continue;
            }

            if (mode == SqlLexMode.BracketIdentifier)
            {
                var start = i;
                i = AdvanceDelimited(line, i, ']', ref mode);
                tokens.Add(new SqlToken(start, i - start, SqlTokenKind.QuotedIdentifier));
                continue;
            }

            var c = line[i];
            if (char.IsWhiteSpace(c))
            {
                i++;
                continue;
            }

            var next = i + 1 < line.Length ? line[i + 1] : '\0';

            if (c == '-' && next == '-')
            {
                tokens.Add(new SqlToken(i, line.Length - i, SqlTokenKind.Comment));
                return SqlLexState.Initial;
            }

            if (c == '/' && next == '*')
            {
                var start = i;
                mode = SqlLexMode.BlockComment;
                depth = 1;
                i = AdvanceBlockComment(line, i + 2, ref mode, ref depth);
                tokens.Add(new SqlToken(start, i - start, SqlTokenKind.Comment));
                continue;
            }

            if (c == '\'' || ((c == 'N' || c == 'n') && next == '\''))
            {
                var start = i;
                i += c == '\'' ? 1 : 2;
                mode = SqlLexMode.String;
                i = AdvanceDelimited(line, i, '\'', ref mode);
                tokens.Add(new SqlToken(start, i - start, SqlTokenKind.String));
                continue;
            }

            if (c == '"')
            {
                var start = i;
                mode = SqlLexMode.QuotedIdentifier;
                i = AdvanceDelimited(line, i + 1, '"', ref mode);
                tokens.Add(new SqlToken(start, i - start, SqlTokenKind.QuotedIdentifier));
                continue;
            }

            if (c == '[')
            {
                var start = i;
                mode = SqlLexMode.BracketIdentifier;
                i = AdvanceDelimited(line, i + 1, ']', ref mode);
                tokens.Add(new SqlToken(start, i - start, SqlTokenKind.QuotedIdentifier));
                continue;
            }

            if (recognizeTemplateParameters && c == '<' && TryScanTemplateParameter(line, i, out var templateEnd))
            {
                tokens.Add(new SqlToken(i, templateEnd - i, SqlTokenKind.TemplateParameter));
                i = templateEnd;
                continue;
            }

            if (c == '@')
            {
                var start = i++;
                if (i < line.Length && line[i] == '@')
                    i++;
                while (i < line.Length && IsWordPart(line[i]))
                    i++;
                var word = line[start..i];
                var kind = word.Length > 2 && word[1] == '@' && vocabulary.IsSystemFunction(word)
                    ? SqlTokenKind.Function
                    : SqlTokenKind.Variable;
                tokens.Add(new SqlToken(start, i - start, kind));
                continue;
            }

            if (c == '#')
            {
                var start = i++;
                if (i < line.Length && line[i] == '#')
                    i++;
                while (i < line.Length && IsWordPart(line[i]))
                    i++;
                tokens.Add(new SqlToken(start, i - start, SqlTokenKind.PlainText));
                continue;
            }

            if (char.IsAsciiDigit(c) || (c == '.' && char.IsAsciiDigit(next) && AllowsLeadingDotNumber(tokens)))
            {
                var start = i;
                i = ScanNumber(line, i);
                tokens.Add(new SqlToken(start, i - start, SqlTokenKind.Number));
                continue;
            }

            if (IsWordStart(c))
            {
                var start = i++;
                while (i < line.Length && IsWordPart(line[i]))
                    i++;
                var word = line[start..i];

                if (vocabulary.IsSystemSchema(word))
                {
                    if (TryScanSchemaQualifiedSystemObject(line, i, vocabulary, out var qualifiedEnd))
                    {
                        tokens.Add(new SqlToken(start, qualifiedEnd - start, SqlTokenKind.SystemObject));
                        i = qualifiedEnd;
                    }
                    else
                    {
                        tokens.Add(new SqlToken(start, i - start, SqlTokenKind.SystemObject));
                    }
                    continue;
                }

                var kind = ClassifyWord(word, line, i, vocabulary);
                tokens.Add(new SqlToken(start, i - start, kind));
                continue;
            }

            if (IsTwoCharOperator(c, next))
            {
                tokens.Add(new SqlToken(i, 2, SqlTokenKind.Operator));
                i += 2;
                continue;
            }

            if (IsSingleCharOperator(c))
            {
                tokens.Add(new SqlToken(i, 1, SqlTokenKind.Operator));
                i++;
                continue;
            }

            tokens.Add(new SqlToken(i, 1, SqlTokenKind.PlainText));
            i++;
        }

        return new SqlLexState(mode, depth);
    }

    private static SqlTokenKind ClassifyWord(ReadOnlySpan<char> word, ReadOnlySpan<char> line, int afterWord,
        SqlVocabulary vocabulary)
    {
        if (vocabulary.IsStoredProcedure(word))
            return SqlTokenKind.StoredProcedure;
        if (vocabulary.IsDualFunctionOperator(word))
            return NextNonWhitespaceIs(line, afterWord, '(') ? SqlTokenKind.Function : SqlTokenKind.Operator;
        if (vocabulary.IsSystemFunction(word))
            return SqlTokenKind.Function;
        if (vocabulary.IsOperator(word))
            return SqlTokenKind.Operator;
        if (vocabulary.IsKeyword(word))
            return SqlTokenKind.Keyword;
        if (vocabulary.IsSystemObject(word))
            return SqlTokenKind.SystemObject;
        return SqlTokenKind.PlainText;
    }

    private static bool TryTokenizeSeparatorLine(ReadOnlySpan<char> line, string separator, List<SqlToken> tokens)
    {
        var start = SkipSpaces(line, 0);
        if (start >= line.Length)
            return false;
        var slice = line[start..];
        if (!slice.StartsWith(separator, StringComparison.OrdinalIgnoreCase))
            return false;

        var afterWord = start + separator.Length;
        var rest = line[afterWord..];
        var commentIndex = rest.IndexOf("--", StringComparison.Ordinal);
        var beforeComment = commentIndex >= 0 ? rest[..commentIndex] : rest;
        if (beforeComment.Length > 0 && !char.IsWhiteSpace(beforeComment[0]))
            return false;

        var countStart = SkipSpaces(beforeComment, 0);
        var trimmedCount = beforeComment[countStart..].TrimEnd();
        if (!trimmedCount.IsEmpty &&
            (!int.TryParse(trimmedCount, NumberStyles.None, CultureInfo.InvariantCulture, out var repeat) || repeat <= 0))
            return false;

        tokens.Add(new SqlToken(start, separator.Length, SqlTokenKind.Keyword));
        if (!trimmedCount.IsEmpty)
            tokens.Add(new SqlToken(afterWord + countStart, trimmedCount.Length, SqlTokenKind.Number));
        if (commentIndex >= 0)
            tokens.Add(new SqlToken(afterWord + commentIndex, rest.Length - commentIndex, SqlTokenKind.Comment));
        return true;
    }

    private static bool TryScanSchemaQualifiedSystemObject(ReadOnlySpan<char> line, int index,
        SqlVocabulary vocabulary, out int qualifiedEnd)
    {
        qualifiedEnd = index;
        var dot = SkipSpaces(line, index);
        if (dot >= line.Length || line[dot] != '.')
            return false;
        var memberStart = SkipSpaces(line, dot + 1);
        if (memberStart >= line.Length || !IsWordStart(line[memberStart]))
            return false;
        var memberEnd = memberStart + 1;
        while (memberEnd < line.Length && IsWordPart(line[memberEnd]))
            memberEnd++;
        var member = line[memberStart..memberEnd];
        // Leave sys.sp_executesql / sys.xp_* split so the stored procedure keeps its maroon category.
        if (vocabulary.IsStoredProcedure(member))
            return false;
        qualifiedEnd = memberEnd;
        return true;
    }

    private static bool TryScanTemplateParameter(ReadOnlySpan<char> line, int start, out int end)
    {
        end = start;
        var i = start + 1;
        var commas = 0;
        var parens = 0;
        var inQuotes = false;
        var nameStart = -1;
        var nameEnd = -1;

        while (i < line.Length)
        {
            var c = line[i];
            var next = i + 1 < line.Length ? line[i + 1] : '\0';
            if (inQuotes)
            {
                if (c == '\'' && next == '\'')
                    i += 2;
                else if (c == '\'')
                {
                    inQuotes = false;
                    i++;
                }
                else
                    i++;
                continue;
            }

            if (c == '<' || c == ';' || (c == '-' && next == '-') || (c == '/' && next == '*'))
                return false;

            if (c == '\'')
            {
                if (commas == 0)
                    return false;
                inQuotes = true;
                i++;
                continue;
            }

            if (c == '(')
            {
                if (commas == 0)
                    return false;
                parens++;
                i++;
                continue;
            }

            if (c == ')')
            {
                if (parens == 0)
                    return false;
                parens--;
                i++;
                continue;
            }

            if (c == ',' && parens == 0)
            {
                if (commas == 0 && nameStart < 0)
                    return false;
                commas++;
                i++;
                continue;
            }

            if (c == '>' && parens == 0)
            {
                if (commas != 2 || nameStart < 0 || nameEnd < nameStart)
                    return false;
                var first = line[nameStart];
                if (!IsWordStart(first) && first != '@')
                    return false;
                end = i + 1;
                return true;
            }

            if (commas == 0 && !char.IsWhiteSpace(c))
            {
                if (!IsWordPart(c) && c != '-')
                    return false;
                if (nameStart < 0)
                    nameStart = i;
                nameEnd = i;
            }
            i++;
        }

        return false;
    }

    private static int AdvanceBlockComment(ReadOnlySpan<char> line, int index, ref SqlLexMode mode, ref int depth)
    {
        var i = index;
        while (i < line.Length)
        {
            var c = line[i];
            var next = i + 1 < line.Length ? line[i + 1] : '\0';
            if (c == '/' && next == '*')
            {
                depth++;
                i += 2;
            }
            else if (c == '*' && next == '/')
            {
                i += 2;
                if (--depth == 0)
                {
                    mode = SqlLexMode.Code;
                    return i;
                }
            }
            else
            {
                i++;
            }
        }
        return i;
    }

    private static int AdvanceDelimited(ReadOnlySpan<char> line, int index, char delimiter, ref SqlLexMode mode)
    {
        var i = index;
        while (i < line.Length)
        {
            if (line[i] != delimiter)
            {
                i++;
                continue;
            }
            if (i + 1 < line.Length && line[i + 1] == delimiter)
            {
                i += 2;
                continue;
            }
            mode = SqlLexMode.Code;
            return i + 1;
        }
        return i;
    }

    private static int ScanNumber(ReadOnlySpan<char> line, int start)
    {
        var i = start;
        if (line[i] == '0' && i + 1 < line.Length && (line[i + 1] == 'x' || line[i + 1] == 'X'))
        {
            i += 2;
            while (i < line.Length && char.IsAsciiHexDigit(line[i]))
                i++;
            return i;
        }

        while (i < line.Length && char.IsAsciiDigit(line[i]))
            i++;
        if (i < line.Length && line[i] == '.')
        {
            i++;
            while (i < line.Length && char.IsAsciiDigit(line[i]))
                i++;
        }
        if (i < line.Length && (line[i] == 'e' || line[i] == 'E'))
        {
            var exp = i + 1;
            if (exp < line.Length && (line[exp] == '+' || line[exp] == '-'))
                exp++;
            if (exp < line.Length && char.IsAsciiDigit(line[exp]))
            {
                i = exp + 1;
                while (i < line.Length && char.IsAsciiDigit(line[i]))
                    i++;
            }
        }
        return i;
    }

    private static bool AllowsLeadingDotNumber(List<SqlToken> tokens) =>
        tokens.Count == 0 || tokens[^1].Kind is SqlTokenKind.Operator or SqlTokenKind.Keyword or SqlTokenKind.Comment;

    private static int SkipSpaces(ReadOnlySpan<char> line, int index)
    {
        while (index < line.Length && (line[index] == ' ' || line[index] == '\t'))
            index++;
        return index;
    }

    private static bool NextNonWhitespaceIs(ReadOnlySpan<char> line, int index, char expected)
    {
        var i = SkipSpaces(line, index);
        return i < line.Length && line[i] == expected;
    }

    private static bool IsWordStart(char c) => char.IsLetter(c) || c == '_';

    private static bool IsWordPart(char c) =>
        char.IsLetterOrDigit(c) || c is '_' or '$' or '@' or '#';

    private static bool IsTwoCharOperator(char c, char next) => (c, next) switch
    {
        ('<', '>') or ('!', '=') or ('<', '=') or ('>', '=') or ('!', '<') or ('!', '>') or
        ('+', '=') or ('-', '=') or ('*', '=') or ('/', '=') or ('%', '=') or
        ('&', '=') or ('^', '=') or ('|', '=') or (':', ':') or ('|', '|') => true,
        _ => false
    };

    private static bool IsSingleCharOperator(char c) =>
        c is '+' or '-' or '*' or '/' or '%' or '=' or '<' or '>' or '!' or '~' or '^' or '|' or '&' or '(' or ')' or ',' or '.';
}
