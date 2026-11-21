namespace Tsdm.Core;

public readonly record struct SqlDelimiter(int Start, int Length, SqlToken? Qualifier = null)
{
    internal bool Contains(int offset) =>
        offset >= Start && offset < Start + Length ||
        Qualifier is { } qualifier && offset >= qualifier.Start && offset < qualifier.End;

    internal int CaretAffinity(int offset)
    {
        if (Contains(offset))
            return 2;
        return offset == Start + Length || offset == Qualifier?.End ? 1 : 0;
    }
}

public readonly record struct SqlDelimiterPair(SqlDelimiter Opening, SqlDelimiter Closing)
{
    internal int CaretAffinity(int offset) => Math.Max(Opening.CaretAffinity(offset), Closing.CaretAffinity(offset));

    public SqlDelimiter PartnerAt(int offset) =>
        Opening.CaretAffinity(offset) > Closing.CaretAffinity(offset) ? Closing : Opening;
}

/// <summary>Finds the T-SQL syntax pair at a caret offset (QE-002 §7).</summary>
public static class SqlDelimiterMatcher
{
    private enum Kind { Other, Batch, Left, Right, Begin, End, Try, Catch, Case, Conversation, NonBlock }

    /// <summary>Finds the pair whose delimiter contains the character just typed.</summary>
    public static SqlDelimiterPair? FindAtTypedCharacter(string text, int offset, string separator)
    {
        return Find(text, offset, separator) is { } pair &&
            (pair.Opening.Contains(offset) || pair.Closing.Contains(offset)) ? pair : null;
    }

    /// <summary>Checks whether typing could have completed a delimiter before scanning the script.</summary>
    public static bool MayHaveCompletedDelimiter(ReadOnlySpan<char> line, int column)
    {
        if (column == 0)
            return false;
        if (line[column - 1] is '(' or ')')
            return true;
        if (!char.IsAsciiLetter(line[column - 1]))
            return false;

        var start = column;
        var end = column;
        while (start > 0 && column - start < 6 && char.IsAsciiLetter(line[start - 1]))
            start--;
        while (end < line.Length && end - start < 6 && char.IsAsciiLetter(line[end]))
            end++;
        return Classify(line[start..end], SqlTokenKind.Keyword) is Kind.Begin or Kind.End or Kind.Try or Kind.Catch;
    }

    public static SqlDelimiterPair? Find(string text, int offset, string separator = BatchSplitter.DefaultSeparator)
    {
        Stack<SqlDelimiter> parentheses = new();
        Stack<(Kind Kind, SqlDelimiter Delimiter)> blocks = new();
        SqlDelimiterPair? match = null;
        SqlDelimiter? candidate = null;
        using var tokens = Scan(text, separator).GetEnumerator();
        var more = tokens.MoveNext();
        while (more)
        {
            var (kind, token) = tokens.Current;
            if (token.Start > offset && candidate == null)
                break;

            more = tokens.MoveNext();
            var next = more ? tokens.Current.Kind : Kind.Other;
            var delimiter = new SqlDelimiter(token.Start, token.Length);
            var blockKind = Kind.Begin;
            if (kind is Kind.Begin or Kind.End && next is Kind.Try or Kind.Catch)
            {
                blockKind = next;
                delimiter = delimiter with { Qualifier = tokens.Current.Token };
                more = tokens.MoveNext();
            }

            switch (kind)
            {
                case Kind.Batch:
                    parentheses.Clear();
                    blocks.Clear();
                    candidate = null;
                    break;
                case Kind.Left:
                    parentheses.Push(delimiter);
                    RememberOpening(delimiter);
                    break;
                case Kind.Right when parentheses.TryPop(out var left):
                    Match(left, delimiter);
                    break;
                case Kind.Case:
                    blocks.Push((kind, delimiter));
                    break;
                case Kind.Begin when next is not (Kind.NonBlock or Kind.Conversation):
                    blocks.Push((blockKind, delimiter));
                    RememberOpening(delimiter);
                    break;
                case Kind.End when next != Kind.Conversation && blocks.TryPeek(out var opening):
                    if (opening.Kind == blockKind || opening.Kind == Kind.Case && blockKind == Kind.Begin)
                    {
                        blocks.Pop();
                        if (opening.Kind != Kind.Case)
                            Match(opening.Delimiter, delimiter);
                    }
                    break;
            }
        }
        return match;

        void RememberOpening(SqlDelimiter opening)
        {
            if (opening.CaretAffinity(offset) > 0)
                candidate = opening;
        }

        void Match(SqlDelimiter opening, SqlDelimiter closing)
        {
            var pair = new SqlDelimiterPair(opening, closing);
            if (pair.CaretAffinity(offset) > (match?.CaretAffinity(offset) ?? 0))
                match = pair;
            if (candidate == opening)
                candidate = null;
        }
    }

    private static IEnumerable<(Kind Kind, SqlToken Token)> Scan(string text, string separator)
    {
        var state = SqlLexState.Initial;
        List<SqlToken> tokens = [];
        for (var start = 0; start < text.Length;)
        {
            var length = text.AsSpan(start).IndexOfAny('\r', '\n');
            if (length < 0)
                length = text.Length - start;

            if (state == SqlLexState.Initial && !string.IsNullOrWhiteSpace(separator) &&
                BatchSplitter.SeparatorCount(text.AsSpan(start, length), separator).HasValue)
            {
                yield return (Kind.Batch, new SqlToken(start, length, SqlTokenKind.Keyword));
            }
            else
            {
                state = SqlTokenizer.TokenizeLine(text.AsSpan(start, length), state, SqlVocabulary.Latest, tokens);
                foreach (var token in tokens)
                {
                    if (token.Kind != SqlTokenKind.Comment)
                        yield return (Classify(text.AsSpan(start + token.Start, token.Length), token.Kind),
                            token with { Start = start + token.Start });
                }
            }

            start += length;
            if (start < text.Length && text[start++] == '\r' && start < text.Length && text[start] == '\n')
                start++;
        }
    }

    private static Kind Classify(ReadOnlySpan<char> word, SqlTokenKind kind)
    {
        if (kind == SqlTokenKind.Operator)
            return word switch { "(" => Kind.Left, ")" => Kind.Right, _ => Kind.Other };
        if (kind is not (SqlTokenKind.Keyword or SqlTokenKind.PlainText))
            return Kind.Other;

        if (word.Equals("BEGIN", StringComparison.OrdinalIgnoreCase))
            return Kind.Begin;
        if (word.Equals("END", StringComparison.OrdinalIgnoreCase))
            return Kind.End;
        if (word.Equals("TRY", StringComparison.OrdinalIgnoreCase))
            return Kind.Try;
        if (word.Equals("CATCH", StringComparison.OrdinalIgnoreCase))
            return Kind.Catch;
        if (word.Equals("CASE", StringComparison.OrdinalIgnoreCase))
            return Kind.Case;
        // CONVERSATION can follow either BEGIN or END in a Service Broker statement.
        if (word.Equals("CONVERSATION", StringComparison.OrdinalIgnoreCase))
            return Kind.Conversation;
        // BEGIN TRANSACTION, BEGIN DISTRIBUTED TRANSACTION and BEGIN DIALOG.
        return word.Equals("TRAN", StringComparison.OrdinalIgnoreCase) ||
            word.Equals("TRANSACTION", StringComparison.OrdinalIgnoreCase) ||
            word.Equals("DISTRIBUTED", StringComparison.OrdinalIgnoreCase) ||
            word.Equals("DIALOG", StringComparison.OrdinalIgnoreCase) ? Kind.NonBlock : Kind.Other;
    }
}
