using System.Text;
using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace Tsdm.Core;

/// <summary>The first syntax error that stopped a format (P2-018 §7.2). Line and column are
/// one-based and relative to the formatted text.</summary>
public sealed record SqlFormatError(int Line, int Column, string Message);

/// <summary>Outcome of <see cref="SqlFormatter"/>. A failed format carries the original text.</summary>
public sealed class SqlFormatResult
{
    private readonly int[] _oldStarts;
    private readonly int[] _oldEnds;
    private readonly int[] _newStarts;
    private readonly int[] _newEnds;

    internal SqlFormatResult(string original, string text, SqlFormatError? error,
        int[]? oldStarts = null, int[]? oldEnds = null, int[]? newStarts = null, int[]? newEnds = null)
    {
        Original = original;
        Text = text;
        Error = error;
        _oldStarts = oldStarts ?? [];
        _oldEnds = oldEnds ?? [];
        _newStarts = newStarts ?? [];
        _newEnds = newEnds ?? [];
    }

    public string Original { get; }

    /// <summary>The formatted text, or the original text when the format failed.</summary>
    public string Text { get; }

    public SqlFormatError? Error { get; }

    public bool Succeeded => Error == null;

    public bool Changed => Succeeded && !string.Equals(Original, Text, StringComparison.Ordinal);

    /// <summary>Maps an offset in the original text to the same token in the formatted text, so
    /// the caret stays on the code it was on.</summary>
    public int MapOffset(int originalOffset)
    {
        if (!Changed || _oldStarts.Length == 0)
            return Math.Clamp(originalOffset, 0, Text.Length);

        var index = Array.BinarySearch(_oldStarts, originalOffset);
        if (index < 0)
            index = ~index - 1;
        if (index < 0)
            return Math.Clamp(originalOffset, 0, _newStarts[0]);
        if (originalOffset <= _oldEnds[index])
            return Math.Min(_newStarts[index] + (originalOffset - _oldStarts[index]), _newEnds[index]);
        if (index == _oldStarts.Length - 1)
            return Math.Clamp(_newEnds[index] + (originalOffset - _oldEnds[index]), 0, Text.Length);
        return _newEnds[index];
    }
}

/// <summary>Reformats T-SQL (P2-018, P-63). The text is parsed with ScriptDom (ADR-0003); any
/// syntax error leaves it unchanged. Otherwise only the whitespace between tokens is rebuilt,
/// using the syntax tree for statement, clause and list breaks, so comments and batch separators
/// are kept. Keywords take the configured casing; every other token keeps its spelling.</summary>
public static class SqlFormatter
{
    public static SqlFormatResult Format(string text, SqlFormatterOptions? options = null) =>
        FormatRange(text ?? string.Empty, 0, text?.Length ?? 0, options);

    /// <summary>Formats <paramref name="length"/> characters of <paramref name="document"/> from
    /// <paramref name="start"/> on their own (P2-018 §7.1). New lines continue the indentation of the
    /// line the range starts on.</summary>
    public static SqlFormatResult FormatRange(string document, int start, int length, SqlFormatterOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(start + length, document.Length);
        options ??= SqlFormatterOptions.Default;

        var text = document.Substring(start, length);
        var parser = CreateParser(options.SqlVersion);
        TSqlFragment fragment;
        IList<ParseError> errors;
        using (var reader = new StringReader(text))
            fragment = parser.Parse(reader, out errors);
        if (errors.Count > 0)
        {
            var first = errors[0];
            return new SqlFormatResult(text, text, new SqlFormatError(first.Line, first.Column, first.Message));
        }

        var (baseIndent, firstColumn) = ResolveIndent(document, start, text, options);
        var newline = document.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var formatter = new Formatter(text, fragment, options, baseIndent, firstColumn, newline);
        var result = formatter.Run();
        if (result.Changed && !IsEquivalent(parser, text, result.Text))
            return new SqlFormatResult(text, text, new SqlFormatError(1, 1, "The formatted script did not match the original tokens."));
        return result;
    }

    /// <summary>The parser for General ▸ SQL version; its names match ScriptDom's <see cref="SqlVersion"/>.</summary>
    private static TSqlParser CreateParser(SqlFormatterVersion version) =>
        TSqlParser.CreateParser(Enum.Parse<SqlVersion>(version.ToString()), initialQuotedIdentifiers: true);

    private static (string BaseIndent, int FirstColumn) ResolveIndent(
        string document, int start, string text, SqlFormatterOptions options)
    {
        var firstCode = 0;
        while (firstCode < text.Length && char.IsWhiteSpace(text[firstCode]))
            firstCode++;
        if (firstCode == text.Length)
            return (string.Empty, 0);

        var absolute = start + firstCode;
        var lineStart = absolute;
        while (lineStart > 0 && document[lineStart - 1] is not ('\n' or '\r'))
            lineStart--;
        var indentEnd = lineStart;
        while (indentEnd < absolute && document[indentEnd] is ' ' or '\t')
            indentEnd++;
        var baseIndent = document[lineStart..indentEnd];
        var firstColumn = Width(document.AsSpan(indentEnd, absolute - indentEnd), options);
        return (baseIndent, firstColumn);
    }

    internal static int Width(ReadOnlySpan<char> text, SqlFormatterOptions options)
    {
        var width = 0;
        foreach (var ch in text)
            width += ch == '\t' ? Math.Max(1, options.IndentationSize) : 1;
        return width;
    }

    /// <summary>The safety net: the output must parse and hold the same code and comment tokens,
    /// with keywords compared without case.</summary>
    private static bool IsEquivalent(TSqlParser parser, string original, string formatted)
    {
        IList<ParseError> errors;
        using (var reader = new StringReader(formatted))
            parser.Parse(reader, out errors);
        if (errors.Count > 0)
            return false;

        var before = Significant(parser, original);
        var after = Significant(parser, formatted);
        if (before.Count != after.Count)
            return false;
        for (var i = 0; i < before.Count; i++)
        {
            if (before[i].TokenType != after[i].TokenType)
                return false;
            var comparison = IsKeyword(before[i]) || IsTryCatchWord(before[i])
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal;
            if (!string.Equals(before[i].Text, after[i].Text, comparison))
                return false;
        }

        return true;
    }

    private static List<TSqlParserToken> Significant(TSqlParser parser, string text)
    {
        using var reader = new StringReader(text);
        return [.. parser.GetTokenStream(reader, out _).Where(IsSignificant)];
    }

    private static bool IsTryCatchWord(TSqlParserToken token) =>
        token.TokenType == TSqlTokenType.Identifier
        && (string.Equals(token.Text, "TRY", StringComparison.OrdinalIgnoreCase)
            || string.Equals(token.Text, "CATCH", StringComparison.OrdinalIgnoreCase));

    internal static bool IsSignificant(TSqlParserToken token) =>
        token.TokenType is not (TSqlTokenType.WhiteSpace or TSqlTokenType.EndOfFile);

    internal static bool IsComment(TSqlParserToken token) =>
        token.TokenType is TSqlTokenType.SingleLineComment or TSqlTokenType.MultilineComment;

    /// <summary>A reserved or grammar keyword: ScriptDom gives it its own token type, and its text is
    /// letters only. Identifiers, including built-in function names, keep their spelling.</summary>
    internal static bool IsKeyword(TSqlParserToken token)
    {
        if (token.TokenType is TSqlTokenType.Identifier or TSqlTokenType.QuotedIdentifier or TSqlTokenType.Go
            || string.IsNullOrEmpty(token.Text))
        {
            return false;
        }

        foreach (var ch in token.Text)
        {
            if (!char.IsAsciiLetter(ch) && ch != '_')
                return false;
        }

        return true;
    }

    private enum BreakKind
    {
        None,
        /// <summary>At the current block or subquery indentation: statements and clauses.</summary>
        Level,
        /// <summary>Aligned with the first item of a list, or hanging when alignment is off.</summary>
        Align,
        /// <summary>One indent unit past the current level: ON and similar continuations.</summary>
        Hanging,
        /// <summary>The closing parenthesis of a subquery, at the indentation of its opening line.</summary>
        CloseParen
    }

    private readonly record struct Break(BreakKind Kind, int List = -1);

    private sealed class Frame(int @base, int parentLineIndent = 0, int closeParen = -1)
    {
        public int Base { get; } = @base;

        public int ParentLineIndent { get; } = parentLineIndent;

        public int CloseParen { get; } = closeParen;

        public int ParenDepth { get; set; }
    }

    private readonly record struct FrameSpec(bool Subquery, int CloseParen);

    private sealed class Formatter
    {
        private readonly string _text;
        private readonly TSqlFragment _root;
        private readonly SqlFormatterOptions _options;
        private readonly string _baseIndent;
        private readonly int _firstColumn;
        private readonly string _newline;
        private readonly IList<TSqlParserToken> _tokens;
        private readonly int[] _starts;
        private readonly Break[] _breaks;
        private readonly bool[] _join;
        private readonly int[] _alignContext;
        private readonly HashSet<int> _subqueryParens = [];
        private readonly HashSet<int> _contextualKeywords = [];
        private readonly Dictionary<int, List<FrameSpec>> _pushBefore = [];
        private readonly Dictionary<int, int> _popAfter = [];
        private readonly Dictionary<int, List<int>> _anchors = [];
        private readonly Dictionary<int, int> _anchorColumns = [];
        private readonly Dictionary<int, int> _closeColumns = [];
        /// <summary>Spacing settings: whether a token on the same line has a space before it.</summary>
        private readonly Dictionary<int, bool> _spaceBefore = [];
        /// <summary>Leading comma placement: list item token → the comma moved in front of it.</summary>
        private readonly Dictionary<int, int> _leadingCommas = [];
        private readonly HashSet<int> _deferredCommas = [];
        private int _lists;

        public Formatter(string text, TSqlFragment root, SqlFormatterOptions options, string baseIndent, int firstColumn, string newline)
        {
            _text = text;
            _root = root;
            _options = options;
            _baseIndent = baseIndent;
            _firstColumn = firstColumn;
            _newline = newline;
            _tokens = root.ScriptTokenStream ?? [];
            _starts = new int[_tokens.Count];
            var offset = 0;
            for (var i = 0; i < _tokens.Count; i++)
            {
                _starts[i] = offset;
                offset += _tokens[i].Text?.Length ?? 0;
            }

            _breaks = new Break[_tokens.Count];
            _join = new bool[_tokens.Count];
            _alignContext = Enumerable.Repeat(-1, _tokens.Count).ToArray();
        }

        private int Indent => Math.Max(1, _options.IndentationSize);

        public SqlFormatResult Run()
        {
            var significant = Enumerable.Range(0, _tokens.Count).Where(i => IsSignificant(_tokens[i])).ToArray();
            if (significant.Length == 0)
                return new SqlFormatResult(_text, _text, null);

            _root.Accept(new Planner(this));
            MarkBatchSeparators();
            if (_options.CommaPlacement == SqlCommaPlacement.Leading)
                MarkLeadingCommas();
            return Emit(significant);
        }

        // ---- Planning helpers used by the syntax-tree visitor ----

        private bool Valid(int index) => index >= 0 && index < _tokens.Count;

        private bool Valid(TSqlFragment? fragment) =>
            fragment != null && Valid(fragment.FirstTokenIndex) && Valid(fragment.LastTokenIndex);

        /// <summary>The next code token (not whitespace or comment) after <paramref name="index"/>.</summary>
        private int NextCode(int index)
        {
            for (var i = index + 1; i < _tokens.Count; i++)
            {
                if (IsSignificant(_tokens[i]) && !IsComment(_tokens[i]))
                    return i;
            }

            return -1;
        }

        private int PreviousCode(int index)
        {
            for (var i = index - 1; i >= 0; i--)
            {
                if (IsSignificant(_tokens[i]) && !IsComment(_tokens[i]))
                    return i;
            }

            return -1;
        }

        private bool Is(int index, TSqlTokenType type) => Valid(index) && _tokens[index].TokenType == type;

        private void BreakBefore(int index, BreakKind kind, int list = -1)
        {
            if (Valid(index))
                _breaks[index] = new Break(kind, list);
        }

        private void JoinBefore(int index)
        {
            if (Valid(index))
                _join[index] = true;
        }

        private int NewList(int anchor, int first, int last)
        {
            var list = _lists++;
            if (!_anchors.TryGetValue(anchor, out var lists))
                _anchors[anchor] = lists = [];
            lists.Add(list);
            for (var i = Math.Max(0, first); i <= last && i < _tokens.Count; i++)
                _alignContext[i] = list;
            return list;
        }

        /// <summary>Puts the first item beside its clause keyword and, when multiline, each later
        /// item on its own aligned line.</summary>
        private void List<T>(IList<T>? items, bool multiline) where T : TSqlFragment
        {
            if (items == null || items.Count == 0 || !items.All(Valid))
                return;
            JoinBefore(items[0].FirstTokenIndex);
            if (!multiline)
                return;
            var list = NewList(items[0].FirstTokenIndex, items[0].FirstTokenIndex, items[^1].LastTokenIndex);
            for (var i = 1; i < items.Count; i++)
                BreakBefore(items[i].FirstTokenIndex, BreakKind.Align, list);
        }

        private void Clause(TSqlFragment? clause, bool newLine)
        {
            if (newLine && Valid(clause))
                BreakBefore(clause!.FirstTokenIndex, BreakKind.Level);
        }

        /// <summary>Breaks before each top-level AND / OR of a search condition (Multiline where and
        /// having predicates lists).</summary>
        private void Predicates(BooleanExpression? condition, bool multiline)
        {
            if (!Valid(condition))
                return;
            JoinBefore(condition!.FirstTokenIndex);
            if (!multiline)
                return;
            var list = NewList(condition.FirstTokenIndex, condition.FirstTokenIndex, condition.LastTokenIndex);
            Walk(condition);

            void Walk(BooleanExpression expression)
            {
                if (expression is not BooleanBinaryExpression binary || !Valid(binary.FirstExpression))
                    return;
                Walk(binary.FirstExpression);
                var op = NextCode(binary.FirstExpression.LastTokenIndex);
                if (Is(op, TSqlTokenType.And) || Is(op, TSqlTokenType.Or))
                    BreakBefore(op, BreakKind.Align, list);
                Walk(binary.SecondExpression);
            }
        }

        private void From(FromClause? from)
        {
            if (!Valid(from))
                return;
            Clause(from, _options.NewLineBeforeFromClause);
            if (from!.TableReferences is { Count: > 0 } references && Valid(references[0]))
                JoinBefore(references[0].FirstTokenIndex);
        }

        private void Where(WhereClause? where)
        {
            if (!Valid(where))
                return;
            Clause(where, _options.NewLineBeforeWhereClause);
            Predicates(where!.SearchCondition, _options.MultilineWherePredicatesList);
        }

        private void Block(int first, int last)
        {
            if (!Valid(first) || !Valid(last) || last < first)
                return;
            if (!_pushBefore.TryGetValue(first, out var specs))
                _pushBefore[first] = specs = [];
            specs.Add(new FrameSpec(false, -1));
            _popAfter[last] = _popAfter.GetValueOrDefault(last) + 1;
        }

        /// <summary>Indents a statement that is the body of IF, ELSE or WHILE unless it is a
        /// BEGIN … END block, which stays at the level of its keyword.</summary>
        private void Body(TSqlStatement? statement)
        {
            if (Valid(statement) && statement is not BeginEndBlockStatement)
                Block(statement!.FirstTokenIndex, statement.LastTokenIndex);
        }

        private void Subquery(QueryExpression? query)
        {
            if (!Valid(query))
                return;
            var open = PreviousCode(query!.FirstTokenIndex);
            var close = NextCode(query.LastTokenIndex);
            if (!Is(open, TSqlTokenType.LeftParenthesis) || !Is(close, TSqlTokenType.RightParenthesis))
                return;

            _subqueryParens.Add(open);
            _subqueryParens.Add(close);
            for (var i = open; i <= close; i++)
                _alignContext[i] = -1;
            if (!_pushBefore.TryGetValue(query.FirstTokenIndex, out var specs))
                _pushBefore[query.FirstTokenIndex] = specs = [];
            specs.Add(new FrameSpec(true, close));
            _popAfter[query.LastTokenIndex] = _popAfter.GetValueOrDefault(query.LastTokenIndex) + 1;
            BreakBefore(query.FirstTokenIndex, BreakKind.Level);
            BreakBefore(close, BreakKind.CloseParen);
        }

        /// <summary>AS keyword on own line: the AS before a module body, and the body after it.</summary>
        private void ModuleAs(int searchFrom, int searchTo, bool afterReturns)
        {
            if (!_options.AsKeywordOnOwnLine || !Valid(searchFrom) || !Valid(searchTo))
                return;
            var depth = 0;
            var seenReturns = !afterReturns;
            for (var i = searchFrom; i <= searchTo; i++)
            {
                switch (_tokens[i].TokenType)
                {
                    case TSqlTokenType.LeftParenthesis:
                        depth++;
                        break;
                    case TSqlTokenType.RightParenthesis:
                        depth--;
                        break;
                    case TSqlTokenType.Identifier when depth == 0
                        && string.Equals(_tokens[i].Text, "RETURNS", StringComparison.OrdinalIgnoreCase):
                        seenReturns = true;
                        break;
                    case TSqlTokenType.As when depth == 0 && seenReturns
                        && !Is(PreviousCode(i), TSqlTokenType.Execute)
                        && !Is(PreviousCode(i), TSqlTokenType.Exec):
                        BreakBefore(i, BreakKind.Level);
                        BreakBefore(NextCode(i), BreakKind.Level);
                        return;
                }
            }
        }

        private void MarkBatchSeparators()
        {
            for (var i = 0; i < _tokens.Count; i++)
            {
                if (_tokens[i].TokenType != TSqlTokenType.Go)
                    continue;
                BreakBefore(i, BreakKind.Level);
                var next = i + 1;
                while (next < _tokens.Count && !IsSignificant(_tokens[next]))
                    next++;
                if (next < _tokens.Count && !_join[next])
                    BreakBefore(next, BreakKind.Level);
            }
        }

        /// <summary>Comma placement ▸ Leading: the comma before each later item of a multiline list
        /// moves to the start of the item's line. A comma with a comment right after it stays
        /// trailing, so tokens and comments keep their order.</summary>
        private void MarkLeadingCommas()
        {
            for (var i = 0; i < _tokens.Count; i++)
            {
                if (_breaks[i] is not { Kind: BreakKind.Align, List: >= 0 } || _join[i])
                    continue;
                var comma = PreviousCode(i);
                if (!Is(comma, TSqlTokenType.Comma))
                    continue;
                var next = comma + 1;
                while (next < i && !IsSignificant(_tokens[next]))
                    next++;
                if (next != i)
                    continue;
                _leadingCommas[i] = comma;
                _deferredCommas.Add(comma);
            }
        }

        private sealed class Planner(Formatter f) : TSqlFragmentVisitor
        {
            private SqlFormatterOptions O => f._options;

            public override void Visit(TSqlStatement node)
            {
                if (f.Valid(node) && !f._join[node.FirstTokenIndex])
                    f.BreakBefore(node.FirstTokenIndex, BreakKind.Level);
            }

            public override void Visit(BeginEndBlockStatement node)
            {
                if (!f.Valid(node))
                    return;
                var end = node.LastTokenIndex;
                while (end > node.FirstTokenIndex && !f.Is(end, TSqlTokenType.End))
                    end--;
                if (end <= node.FirstTokenIndex)
                    return;
                f.Block(node.FirstTokenIndex + 1, end - 1);
                f.BreakBefore(end, BreakKind.Level);
            }

            public override void Visit(TryCatchStatement node)
            {
                if (!f.Valid(node))
                    return;
                var markers = new List<int>();
                for (var i = node.FirstTokenIndex; i <= node.LastTokenIndex; i++)
                {
                    if ((f.Is(i, TSqlTokenType.Begin) || f.Is(i, TSqlTokenType.End)) && !Inside(i, node.TryStatements) && !Inside(i, node.CatchStatements))
                        markers.Add(i);
                }

                if (markers.Count != 4)
                    return;
                foreach (var marker in markers.Skip(1))
                    f.BreakBefore(marker, BreakKind.Level);
                foreach (var marker in markers)
                    f._contextualKeywords.Add(f.NextCode(marker));
                f.Block(f.NextCode(markers[0]) + 1, markers[1] - 1);
                f.Block(f.NextCode(markers[2]) + 1, markers[3] - 1);

                bool Inside(int index, StatementList? list) =>
                    list?.Statements is { Count: > 0 } statements
                    && index >= statements[0].FirstTokenIndex && index <= statements[^1].LastTokenIndex;
            }

            public override void Visit(IfStatement node)
            {
                f.Body(node.ThenStatement);
                if (!f.Valid(node.ElseStatement))
                    return;
                var elseToken = f.PreviousCode(node.ElseStatement.FirstTokenIndex);
                if (f.Is(elseToken, TSqlTokenType.Else))
                    f.BreakBefore(elseToken, BreakKind.Level);
                if (node.ElseStatement is IfStatement)
                {
                    // ELSE IF stays on one line at the level of the first IF.
                    f.JoinBefore(node.ElseStatement.FirstTokenIndex);
                    f._breaks[node.ElseStatement.FirstTokenIndex] = default;
                }
                else
                {
                    f.Body(node.ElseStatement);
                }
            }

            public override void Visit(WhileStatement node) => f.Body(node.Statement);

            public override void Visit(SelectStatement node)
            {
                if (f.Valid(node.Into))
                    f.BreakBefore(f.PreviousCode(node.Into.FirstTokenIndex), BreakKind.Level);
                if (node.WithCtesAndXmlNamespaces != null && f.Valid(node.QueryExpression))
                    f.BreakBefore(node.QueryExpression.FirstTokenIndex, BreakKind.Level);
            }

            public override void Visit(QuerySpecification node)
            {
                f.List(node.SelectElements, O.MultilineSelectElementsList);
                f.From(node.FromClause);
                f.Where(node.WhereClause);
                if (f.Valid(node.GroupByClause))
                {
                    f.Clause(node.GroupByClause, O.NewLineBeforeGroupByClause);
                    f.List(node.GroupByClause.GroupingSpecifications, O.MultilineGroupByElementsList);
                }

                if (f.Valid(node.HavingClause))
                {
                    f.Clause(node.HavingClause, O.NewLineBeforeHavingClause);
                    f.Predicates(node.HavingClause.SearchCondition, O.MultilineHavingPredicatesList);
                }
            }

            public override void Visit(QueryExpression node)
            {
                if (f.Valid(node.OrderByClause))
                {
                    f.Clause(node.OrderByClause, O.NewLineBeforeOrderByClause);
                    f.List(node.OrderByClause.OrderByElements, O.MultilineOrderByElementsList);
                }

                f.Clause(node.OffsetClause, O.NewLineBeforeOffsetClause);
            }

            public override void Visit(BinaryQueryExpression node)
            {
                if (!f.Valid(node.FirstQueryExpression) || !f.Valid(node.SecondQueryExpression))
                    return;
                var op = f.NextCode(node.FirstQueryExpression.LastTokenIndex);
                if (f.Is(op, TSqlTokenType.Union) || f.Is(op, TSqlTokenType.Except) || f.Is(op, TSqlTokenType.Intersect))
                    f.BreakBefore(op, BreakKind.Level);
                f.BreakBefore(node.SecondQueryExpression.FirstTokenIndex, BreakKind.Level);
            }

            public override void Visit(QualifiedJoin node)
            {
                Join(node.FirstTableReference);
                if (O.NewLineBeforeOnClause && f.Valid(node.SearchCondition))
                {
                    var on = f.PreviousCode(node.SearchCondition.FirstTokenIndex);
                    if (f.Is(on, TSqlTokenType.On))
                        f.BreakBefore(on, BreakKind.Hanging);
                }
            }

            public override void Visit(UnqualifiedJoin node) => Join(node.FirstTableReference);

            private void Join(TableReference? first)
            {
                if (!O.NewLineBeforeJoinClause || !f.Valid(first))
                    return;
                var keyword = f.NextCode(first!.LastTokenIndex);
                if (f.Valid(keyword) && f._tokens[keyword].TokenType is TSqlTokenType.Inner or TSqlTokenType.Left
                        or TSqlTokenType.Right or TSqlTokenType.Full or TSqlTokenType.Join or TSqlTokenType.Cross
                        or TSqlTokenType.Outer)
                {
                    f.BreakBefore(keyword, BreakKind.Level);
                }
            }

            public override void Visit(UpdateStatement node)
            {
                base.Visit(node);
                if (node.WithCtesAndXmlNamespaces != null && f.Valid(node.UpdateSpecification))
                    f.BreakBefore(node.UpdateSpecification.FirstTokenIndex, BreakKind.Level);
            }

            public override void Visit(UpdateSpecification node)
            {
                if (node.SetClauses is { Count: > 0 } clauses && f.Valid(clauses[0]))
                {
                    var set = f.PreviousCode(clauses[0].FirstTokenIndex);
                    if (f.Is(set, TSqlTokenType.Set))
                        f.BreakBefore(set, BreakKind.Level);
                    f.List(clauses, O.MultilineSetClauseItems);
                }

                f.From(node.FromClause);
                f.Where(node.WhereClause);
            }

            public override void Visit(DeleteStatement node)
            {
                base.Visit(node);
                if (node.WithCtesAndXmlNamespaces != null && f.Valid(node.DeleteSpecification))
                    f.BreakBefore(node.DeleteSpecification.FirstTokenIndex, BreakKind.Level);
            }

            public override void Visit(DeleteSpecification node)
            {
                f.From(node.FromClause);
                f.Where(node.WhereClause);
            }

            public override void Visit(InsertStatement node)
            {
                base.Visit(node);
                if (node.WithCtesAndXmlNamespaces != null && f.Valid(node.InsertSpecification))
                    f.BreakBefore(node.InsertSpecification.FirstTokenIndex, BreakKind.Level);
            }

            public override void Visit(MergeStatement node)
            {
                base.Visit(node);
                if (node.WithCtesAndXmlNamespaces != null && f.Valid(node.MergeSpecification))
                    f.BreakBefore(node.MergeSpecification.FirstTokenIndex, BreakKind.Level);
            }

            public override void Visit(InsertSpecification node)
            {
                switch (node.InsertSource)
                {
                    case SelectInsertSource select when f.Valid(select.Select):
                        f.BreakBefore(select.Select.FirstTokenIndex, BreakKind.Level);
                        break;
                    case ValuesInsertSource values when f.Valid(values):
                        f.BreakBefore(values.FirstTokenIndex, BreakKind.Level);
                        f.List(values.RowValues, multiline: true);
                        break;
                }
            }

            /// <summary>Spacing: <c>VARCHAR (255)</c> and <c>DECIMAL (10, 2)</c>.</summary>
            public override void Visit(ParameterizedDataTypeReference node)
            {
                if (node.Parameters is not { Count: > 0 } parameters || !f.Valid(node.Name) || !parameters.All(f.Valid))
                    return;
                var open = f.NextCode(node.Name.LastTokenIndex);
                if (!f.Is(open, TSqlTokenType.LeftParenthesis) || open > parameters[0].FirstTokenIndex)
                    return;
                f._spaceBefore[open] = O.SpaceBetweenDataTypeAndParameters;
                for (var i = 1; i < parameters.Count; i++)
                {
                    if (f.Is(f.PreviousCode(parameters[i].FirstTokenIndex), TSqlTokenType.Comma))
                        f._spaceBefore[parameters[i].FirstTokenIndex] = O.SpaceBetweenParametersInDataType;
                }
            }

            public override void Visit(ScalarSubquery node) => f.Subquery(node.QueryExpression);

            public override void Visit(QueryDerivedTable node) => f.Subquery(node.QueryExpression);

            public override void Visit(CommonTableExpression node) => f.Subquery(node.QueryExpression);

            public override void Visit(ProcedureStatementBody node)
            {
                if (!f.Valid(node))
                    return;
                var from = node.FirstTokenIndex;
                if (f.Valid(node.ProcedureReference))
                    from = Math.Max(from, node.ProcedureReference.LastTokenIndex + 1);
                if (node.Parameters is { Count: > 0 } parameters && f.Valid(parameters[^1]))
                    from = Math.Max(from, parameters[^1].LastTokenIndex + 1);
                f.ModuleAs(from, BodyStart(node.StatementList, node.LastTokenIndex), afterReturns: false);
            }

            public override void Visit(FunctionStatementBody node)
            {
                if (!f.Valid(node))
                    return;
                var from = f.Valid(node.Name) ? node.Name.LastTokenIndex + 1 : node.FirstTokenIndex;
                f.ModuleAs(from, node.LastTokenIndex, afterReturns: true);
            }

            public override void Visit(ViewStatementBody node)
            {
                if (!f.Valid(node))
                    return;
                var from = f.Valid(node.SchemaObjectName) ? node.SchemaObjectName.LastTokenIndex + 1 : node.FirstTokenIndex;
                var to = f.Valid(node.SelectStatement) ? node.SelectStatement.FirstTokenIndex : node.LastTokenIndex;
                f.ModuleAs(from, to, afterReturns: false);
            }

            public override void Visit(TriggerStatementBody node)
            {
                if (!f.Valid(node))
                    return;
                var from = f.Valid(node.TriggerObject) ? node.TriggerObject.LastTokenIndex + 1 : node.FirstTokenIndex;
                f.ModuleAs(from, BodyStart(node.StatementList, node.LastTokenIndex), afterReturns: false);
            }

            private int BodyStart(StatementList? list, int fallback) =>
                list?.Statements is { Count: > 0 } statements && f.Valid(statements[0])
                    ? statements[0].FirstTokenIndex
                    : fallback;
        }

        // ---- Emission ----

        private SqlFormatResult Emit(int[] significant)
        {
            var newline = _newline;
            var output = new StringBuilder(_text.Length + 64);
            var stack = new Stack<Frame>();
            stack.Push(new Frame(0));
            var oldStarts = new int[significant.Length];
            var oldEnds = new int[significant.Length];
            var newStarts = new int[significant.Length];
            var newEnds = new int[significant.Length];

            var firstStart = _starts[significant[0]];
            output.Append(_text, 0, firstStart);
            var column = _firstColumn;
            var lineIndent = _firstColumn;
            var carryNewline = false;
            var position = 0;
            var previous = -1;
            var deferredComma = -1;

            for (var raw = 0; raw < _tokens.Count; raw++)
            {
                if (_pushBefore.TryGetValue(raw, out var specs))
                {
                    foreach (var spec in specs)
                    {
                        stack.Push(spec.Subquery
                            ? new Frame(lineIndent + Indent, lineIndent, spec.CloseParen)
                            : new Frame(stack.Peek().Base + Indent));
                    }
                }

                if (position < significant.Length && significant[position] == raw && _deferredCommas.Contains(raw))
                {
                    // Written in front of the next item; the gap before it still counts from the
                    // token before the comma.
                    oldStarts[position] = _starts[raw];
                    oldEnds[position] = _starts[raw] + _tokens[raw].Text.Length;
                    deferredComma = position;
                    position++;
                }
                else if (position < significant.Length && significant[position] == raw)
                {
                    var token = _tokens[raw];
                    var leading = deferredComma >= 0 && _leadingCommas.ContainsKey(raw);
                    if (previous >= 0)
                    {
                        var gap = _text.AsSpan(_starts[previous] + _tokens[previous].Text.Length,
                            _starts[raw] - _starts[previous] - _tokens[previous].Text.Length);
                        var lineBreaks = leading
                            ? LeadingCommaLineBreaks(previous, _leadingCommas[raw], raw)
                            : CountLineBreaks(gap);
                        var startsLine = DecideBreak(raw, previous, lineBreaks, ref carryNewline);
                        if (startsLine && leading)
                        {
                            // Leading commas use spaces for indentation (Indentation mode description).
                            var indent = ColumnFor(raw, stack.Peek(), lineBreaks > 0);
                            var commaColumn = indent - 1 - _options.LeadingCommaSpaceCount;
                            if (commaColumn < stack.Peek().Base)
                                commaColumn = indent;
                            output.Append(newline);
                            if (lineBreaks >= 2)
                                output.Append(newline);
                            output.Append(_baseIndent).Append(' ', commaColumn);
                            newStarts[deferredComma] = output.Length;
                            output.Append(',');
                            newEnds[deferredComma] = output.Length;
                            output.Append(' ', _options.LeadingCommaSpaceCount);
                            column = commaColumn + 1 + _options.LeadingCommaSpaceCount;
                            lineIndent = commaColumn;
                        }
                        else if (startsLine)
                        {
                            var indent = ColumnFor(raw, stack.Peek(), lineBreaks > 0);
                            output.Append(newline);
                            if (lineBreaks >= 2)
                                output.Append(newline);
                            output.Append(_baseIndent).Append(IndentText(indent));
                            column = indent;
                            lineIndent = indent;
                        }
                        else if (leading)
                        {
                            newStarts[deferredComma] = output.Length;
                            output.Append(',');
                            newEnds[deferredComma] = output.Length;
                            output.Append(' ');
                            column += 2;
                        }
                        else if (NeedsSpace(raw, previous, gap.Length > 0))
                        {
                            output.Append(' ');
                            column++;
                        }
                    }

                    if (_anchors.TryGetValue(raw, out var lists))
                    {
                        foreach (var list in lists)
                            _anchorColumns[list] = column;
                    }

                    if (leading)
                        deferredComma = -1;

                    var text = Cased(raw);
                    oldStarts[position] = _starts[raw];
                    oldEnds[position] = _starts[raw] + token.Text.Length;
                    newStarts[position] = output.Length;
                    output.Append(text);
                    newEnds[position] = output.Length;
                    var lastBreak = text.LastIndexOf('\n');
                    column = lastBreak >= 0 ? Width(text.AsSpan(lastBreak + 1), _options) : column + Width(text, _options);

                    if (!_subqueryParens.Contains(raw))
                    {
                        if (token.TokenType == TSqlTokenType.LeftParenthesis)
                            stack.Peek().ParenDepth++;
                        else if (token.TokenType == TSqlTokenType.RightParenthesis)
                            stack.Peek().ParenDepth = Math.Max(0, stack.Peek().ParenDepth - 1);
                    }

                    previous = raw;
                    position++;
                }

                if (_popAfter.TryGetValue(raw, out var pops))
                {
                    for (var i = 0; i < pops && stack.Count > 1; i++)
                    {
                        var frame = stack.Pop();
                        if (frame.CloseParen >= 0)
                            _closeColumns[frame.CloseParen] = frame.ParentLineIndent;
                    }
                }
            }

            var lastEnd = _starts[previous] + _tokens[previous].Text.Length;
            output.Append(_text, lastEnd, _text.Length - lastEnd);
            return new SqlFormatResult(_text, output.ToString(), null, oldStarts, oldEnds, newStarts, newEnds);
        }

        private static int CountLineBreaks(ReadOnlySpan<char> gap) =>
            gap.Count('\n') + (gap.Contains('\n') ? 0 : gap.Count('\r'));

        private int LeadingCommaLineBreaks(int previous, int comma, int raw)
        {
            var before = _text.AsSpan(_starts[previous] + _tokens[previous].Text.Length,
                _starts[comma] - _starts[previous] - _tokens[previous].Text.Length);
            var after = _text.AsSpan(_starts[comma] + _tokens[comma].Text.Length,
                _starts[raw] - _starts[comma] - _tokens[comma].Text.Length);
            return Math.Max(CountLineBreaks(before), CountLineBreaks(after));
        }

        private bool DecideBreak(int raw, int previous, int lineBreaks, ref bool carryNewline)
        {
            var carried = carryNewline;
            carryNewline = false;
            var token = _tokens[raw];
            if (_tokens[previous].TokenType == TSqlTokenType.SingleLineComment)
                return true;
            if (_join[raw])
                return false;
            if (_breaks[raw].Kind != BreakKind.None)
                return true;
            if (token.TokenType is TSqlTokenType.Comma or TSqlTokenType.Semicolon or TSqlTokenType.Dot
                || _tokens[previous].TokenType == TSqlTokenType.Dot)
            {
                // A line that started with a comma keeps its break after the comma instead.
                carryNewline = lineBreaks > 0 && token.TokenType == TSqlTokenType.Comma;
                return false;
            }

            return lineBreaks > 0 || (carried && _tokens[previous].TokenType == TSqlTokenType.Comma);
        }

        private bool NeedsSpace(int raw, int previous, bool hadWhitespace)
        {
            var type = _tokens[raw].TokenType;
            var before = _tokens[previous].TokenType;
            if (_spaceBefore.TryGetValue(raw, out var space))
                return space;
            if (type is TSqlTokenType.Comma or TSqlTokenType.Semicolon or TSqlTokenType.RightParenthesis or TSqlTokenType.Dot)
                return false;
            if (before is TSqlTokenType.LeftParenthesis or TSqlTokenType.Dot)
                return false;
            if (before == TSqlTokenType.Comma)
                return true;
            return hadWhitespace;
        }

        private int ColumnFor(int raw, Frame frame, bool hadLineBreak)
        {
            if (IsComment(_tokens[raw]))
            {
                // A comment on its own line takes the indentation of the code it introduces.
                var next = NextCode(raw);
                if (!Valid(next))
                    return frame.Base;
                if (_breaks[next].Kind != BreakKind.None || NextStartsLine(raw, next))
                    return Planned(next, frame);
            }

            return _breaks[raw].Kind == BreakKind.None || (hadLineBreak && _join[raw])
                ? Continuation(raw, frame)
                : Planned(raw, frame);
        }

        private bool NextStartsLine(int comment, int next)
        {
            var end = _starts[comment] + _tokens[comment].Text.Length;
            return _text.AsSpan(end, _starts[next] - end).Contains('\n')
                || _tokens[comment].TokenType == TSqlTokenType.SingleLineComment;
        }

        private int Planned(int raw, Frame frame) => _breaks[raw] switch
        {
            { Kind: BreakKind.Level } => frame.Base,
            { Kind: BreakKind.Hanging } => frame.Base + Indent,
            { Kind: BreakKind.Align } b when _options.AlignClauseBodies && _anchorColumns.TryGetValue(b.List, out var col) => col,
            { Kind: BreakKind.Align } => frame.Base + Indent,
            { Kind: BreakKind.CloseParen } => _closeColumns.GetValueOrDefault(raw, frame.Base),
            _ => Continuation(raw, frame)
        };

        /// <summary>A line break kept from the original text: one indent past the enclosing list
        /// or level, plus one per open parenthesis; a closing parenthesis returns to its opener.</summary>
        private int Continuation(int raw, Frame frame)
        {
            var list = _alignContext[raw];
            var start = list >= 0 && _options.AlignClauseBodies && _anchorColumns.TryGetValue(list, out var col)
                ? col
                : frame.Base;
            var depth = _tokens[raw].TokenType == TSqlTokenType.RightParenthesis
                ? Math.Max(0, frame.ParenDepth - 1)
                : Math.Max(1, frame.ParenDepth);
            return start + (Indent * depth);
        }

        private string IndentText(int width)
        {
            if (width <= 0)
                return string.Empty;
            if (_options.IndentationMode == SqlIndentationMode.Spaces)
                return new string(' ', width);
            return new string('\t', width / Indent) + new string(' ', width % Indent);
        }

        /// <summary>Applies keyword casing; TRY and CATCH are identifiers to ScriptDom but keywords
        /// after BEGIN and END.</summary>
        private string Cased(int raw)
        {
            var token = _tokens[raw];
            if (!IsKeyword(token) && !_contextualKeywords.Contains(raw))
                return token.Text;
            return _options.KeywordCasing switch
            {
                SqlKeywordCasing.Uppercase => token.Text.ToUpperInvariant(),
                SqlKeywordCasing.Lowercase => token.Text.ToLowerInvariant(),
                SqlKeywordCasing.PascalCase => PascalCase(token.Text),
                _ => token.Text
            };
        }

        /// <summary>PascalCase keywords: <c>Select</c>, <c>Current_User</c>.</summary>
        private static string PascalCase(string text)
        {
            var chars = text.ToLowerInvariant().ToCharArray();
            for (var i = 0; i < chars.Length; i++)
            {
                if (i == 0 || chars[i - 1] == '_')
                    chars[i] = char.ToUpperInvariant(chars[i]);
            }

            return new string(chars);
        }
    }
}
