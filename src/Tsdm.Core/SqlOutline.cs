using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace Tsdm.Core;

/// <summary>The hidden range of an outline, starting at the end of its first visible line.</summary>
public readonly record struct SqlOutlineRange(int Start, int End);

/// <summary>Finds the collapsible SQL regions described by QE-002 §7.</summary>
public static class SqlOutline
{
    public static IReadOnlyList<SqlOutlineRange> Find(string sql, string separator)
    {
        var ranges = new HashSet<SqlOutlineRange>();
        var parser = new TSql170Parser(initialQuotedIdentifiers: true);
        foreach (var batch in BatchSplitter.Split(sql, separator))
        {
            // The separator belongs to the following outline even though execution excludes it.
            var start = batch.Start;
            if (start > 0)
            {
                var separatorEnd = start - (start >= 2 && sql.AsSpan(start - 2, 2).SequenceEqual("\r\n") ? 2 : 1);
                start = sql.AsSpan(0, separatorEnd).LastIndexOfAny('\r', '\n') + 1;
            }

            // Keep blank lines in the fold, leaving the final line break outside it
            // so the next separator stays on its own visual line.
            var end = batch.Start + batch.Length;
            if (batch.Text.EndsWith('\r') || batch.Text.EndsWith('\n'))
                end -= batch.Text.AsSpan().EndsWith("\r\n", StringComparison.Ordinal) ? 2 : 1;
            Add(start, end);
            using var reader = new StringReader(batch.Text);
            var fragment = parser.Parse(reader, out _);
            fragment?.Accept(new StatementVisitor((first, last) => Add(batch.Start + first, batch.Start + last)));
        }

        return [.. ranges.OrderBy(range => range.Start).ThenBy(range => range.End)];

        void Add(int first, int end)
        {
            if (first < 0 || end <= first || end > sql.Length)
                return;
            var lineEnd = sql.AsSpan(first, end - first).IndexOfAny('\r', '\n');
            if (lineEnd >= 0)
                ranges.Add(new SqlOutlineRange(first + lineEnd, end));
        }
    }

    private sealed class StatementVisitor(Action<int, int> add) : TSqlFragmentVisitor
    {
        public override void Visit(TSqlFragment node)
        {
            if (node is TSqlStatement statement and not TryCatchStatement)
                add(statement.StartOffset, statement.StartOffset + statement.FragmentLength);
        }

        public override void Visit(TryCatchStatement node)
        {
            // ScriptDom models TRY and CATCH as a single statement with two lists.
            var tokens = node.ScriptTokenStream;
            if (tokens == null || node.FirstTokenIndex < 0 || node.LastTokenIndex >= tokens.Count)
                return;
            var depth = 0;
            for (var i = node.FirstTokenIndex; i < node.LastTokenIndex; i++)
            {
                var token = tokens[i];
                if (token.TokenType is not (TSqlTokenType.Begin or TSqlTokenType.End))
                    continue;
                var next = NextCodeToken(i);
                if (next > node.LastTokenIndex || !string.Equals(tokens[next].Text, "TRY", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (token.TokenType == TSqlTokenType.Begin)
                {
                    depth++;
                    continue;
                }
                if (--depth != 0)
                    continue;

                add(node.StartOffset, tokens[next].Offset + tokens[next].Text.Length);
                var catchStart = NextCodeToken(next);
                if (catchStart <= node.LastTokenIndex && tokens[catchStart].TokenType == TSqlTokenType.Begin)
                    add(tokens[catchStart].Offset, node.StartOffset + node.FragmentLength);
                return;
            }

            int NextCodeToken(int index)
            {
                do
                {
                    index++;
                } while (index <= node.LastTokenIndex &&
                         tokens[index].TokenType is TSqlTokenType.WhiteSpace or TSqlTokenType.SingleLineComment or TSqlTokenType.MultilineComment);
                return index;
            }
        }
    }
}
