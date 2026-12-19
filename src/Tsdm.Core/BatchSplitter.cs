using System.Globalization;

namespace Tsdm.Core;

/// <summary>One batch of a script (QE-003 §7). <see cref="Start"/> and <see cref="Length"/>
/// index the split text; <see cref="Text"/> is that span verbatim.</summary>
/// <param name="StartLine">Zero-based line of the split text on which the batch starts.</param>
/// <param name="RepeatCount">The <c>n</c> of a closing <c>GO n</c>, otherwise 1.</param>
public sealed record ScriptBatch(string Text, int Start, int Length, int StartLine, int RepeatCount)
{
    /// <summary>SQLCMD-mode issues reported before this batch runs (P2-008 §7). An issue that stops
    /// the run also keeps this batch from being sent.</summary>
    public IReadOnlyList<SqlCmdIssue> ScriptIssues { get; init; } = [];

    /// <summary>SQLCMD commands that act when the run reaches this batch (P2-008 §7.3).</summary>
    public IReadOnlyList<SqlCmdAction> SqlCmdActions { get; init; } = [];

    /// <summary>State shared by the batches of one SQLCMD-mode run; null outside SQLCMD mode.</summary>
    public SqlCmdRunState? SqlCmdRun { get; init; }

    /// <summary>For each line of <see cref="Text"/>, the zero-based line of the split text it comes
    /// from, when <c>:r</c> inserted lines; null when the batch's lines are the split text's own.</summary>
    public IReadOnlyList<int>? SourceLines { get; init; }

    /// <summary>Translates a server line number (1-based, relative to the batch) to an editor
    /// line. <paramref name="firstLine"/> is the editor line on which the split text begins,
    /// which is the selection's first line when a selection was run. Lines from a <c>:r</c> file
    /// map to the line of its <c>:r</c>.</summary>
    public int EditorLine(int serverLine, int firstLine = 1) =>
        serverLine <= 0 ? serverLine
        : SourceLines is { Count: > 0 } sources ? sources[Math.Min(serverLine - 1, sources.Count - 1)] + firstLine
        : serverLine + StartLine + firstLine - 1;
}

/// <summary>Splits T-SQL scripts on batch separator lines (QE-003 §7 Batch splitting). The
/// scanner is lexical and independent of SQL grammar (ADR-0003).</summary>
public static class BatchSplitter
{
    /// <summary>The QE-008 default batch separator.</summary>
    public const string DefaultSeparator = "GO";

    private enum State { Code, String, QuotedName, BracketName, BlockComment }

    public static IReadOnlyList<ScriptBatch> Split(string text, string separator = DefaultSeparator) =>
        Split(text, separator, out _);

    internal static IReadOnlyList<ScriptBatch> Split(string text, string separator,
        out (int Offset, int Line, int Column)? unterminatedComment)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentException.ThrowIfNullOrWhiteSpace(separator);
        List<ScriptBatch> batches = [];
        var state = State.Code;
        (int Offset, int Line, int Column) commentStart = default;
        int depth = 0;
        int batchStart = 0;
        int batchLine = 0;
        int line = 0;
        int position = 0;
        while (position < text.Length)
        {
            int end = LineEnd(text, position);
            int next = end < text.Length && text[end] == '\r' && end + 1 < text.Length && text[end + 1] == '\n'
                ? end + 2
                : Math.Min(end + 1, text.Length);
            if (state == State.Code && SeparatorCount(text.AsSpan(position, end - position), separator) is { } count)
            {
                Add(batchStart, position, batchLine, count);
                batchStart = next;
                batchLine = line + 1;
            }
            else
            {
                Scan(text, position, end, line, ref state, ref depth, ref commentStart);
            }
            position = next;
            line++;
        }
        Add(batchStart, text.Length, batchLine, 1);
        unterminatedComment = state == State.BlockComment ? commentStart : null;
        return batches;

        void Add(int start, int stop, int startLine, int count)
        {
            var span = text.AsSpan(start, stop - start);
            if (!span.IsWhiteSpace())
                batches.Add(new ScriptBatch(span.ToString(), start, stop - start, startLine, count));
        }
    }

    private static int LineEnd(string text, int start)
    {
        int index = text.AsSpan(start).IndexOfAny('\r', '\n');
        return index < 0 ? text.Length : start + index;
    }

    /// <summary>Returns the repeat count when the line is a separator line, otherwise null.</summary>
    internal static int? SeparatorCount(ReadOnlySpan<char> line, string separator)
    {
        line = line.TrimStart();
        if (!line.StartsWith(separator, StringComparison.OrdinalIgnoreCase))
            return null;
        var rest = line[separator.Length..];
        int comment = rest.IndexOf("--", StringComparison.Ordinal);
        if (comment >= 0)
            rest = rest[..comment];
        if (rest.Length > 0 && !char.IsWhiteSpace(rest[0]))
            return null;
        rest = rest.Trim();
        if (rest.IsEmpty)
            return 1;
        return int.TryParse(rest, NumberStyles.None, CultureInfo.InvariantCulture, out var count) && count > 0
            ? count
            : null;
    }

    /// <summary>Advances the lexical state over one line that is not a separator line.</summary>
    private static void Scan(string text, int start, int end, int line, ref State state, ref int depth,
        ref (int Offset, int Line, int Column) commentStart)
    {
        for (int i = start; i < end; i++)
        {
            char c = text[i];
            char following = i + 1 < end ? text[i + 1] : '\0';
            switch (state)
            {
                case State.Code:
                    if (c == '-' && following == '-')
                        return;
                    if (c == '/' && following == '*')
                    {
                        state = State.BlockComment;
                        depth = 1;
                        commentStart = (i, line + 1, i - start + 1);
                        i++;
                    }
                    else if (c == '\'')
                        state = State.String;
                    else if (c == '"')
                        state = State.QuotedName;
                    else if (c == '[')
                        state = State.BracketName;
                    break;
                case State.String:
                    i = Close(text, i, end, '\'', ref state);
                    break;
                case State.QuotedName:
                    i = Close(text, i, end, '"', ref state);
                    break;
                case State.BracketName:
                    i = Close(text, i, end, ']', ref state);
                    break;
                case State.BlockComment:
                    if (c == '/' && following == '*')
                    {
                        depth++;
                        i++;
                    }
                    else if (c == '*' && following == '/')
                    {
                        i++;
                        if (--depth == 0)
                            state = State.Code;
                    }
                    break;
            }
        }
    }

    /// <summary>Handles a delimiter inside a quoted region, where a doubled delimiter is an escape.</summary>
    private static int Close(string text, int i, int end, char delimiter, ref State state)
    {
        if (text[i] != delimiter)
            return i;
        if (i + 1 < end && text[i + 1] == delimiter)
            return i + 1;
        state = State.Code;
        return i;
    }
}
