namespace Tsdm.Core;

/// <summary>What a SQLCMD-mode script reported about one of its lines (P2-008 §7).</summary>
public enum SqlCmdIssueKind
{
    /// <summary>A <c>$(name)</c> reference to a variable that neither <c>:setvar</c> nor the
    /// environment defines. The batch that contains it is not sent and the run stops.</summary>
    UndefinedVariable,
    /// <summary>A command TSDM does not run; the line is skipped with a warning.</summary>
    UnsupportedCommand,
    /// <summary>A recognised command with arguments it cannot use. The run stops.</summary>
    SyntaxError
}

/// <summary>One scripting issue. <see cref="Line"/> is zero-based in the prepared text, like
/// <see cref="ScriptBatch.StartLine"/>; <see cref="Argument"/> is the variable or command name.</summary>
public sealed record SqlCmdIssue(int Line, SqlCmdIssueKind Kind, string Argument)
{
    /// <summary>True when the issue stops the run instead of only warning.</summary>
    public bool StopsRun => Kind != SqlCmdIssueKind.UnsupportedCommand;
}

/// <summary>SQLCMD-mode preprocessing (P2-008 §7): recognises command lines, applies
/// <c>:setvar</c>, replaces <c>$(name)</c> references and splits the result into batches.</summary>
public static class SqlCmdScript
{
    /// <summary>The one command this layer runs. Every other command, including those P-24 will run,
    /// warns "Command is not supported." and is skipped for now †.</summary>
    public const string SetVarCommand = "setvar";

    /// <summary>Returns the index of the command's leading <c>:</c> or <c>!!</c> when
    /// <paramref name="line"/> (starting outside any comment or literal) is a SQLCMD command line,
    /// otherwise -1. A command must be the first statement on the line; white space and complete
    /// block comments may precede it (P2-008 §7.2).</summary>
    public static int CommandStart(ReadOnlySpan<char> line)
    {
        var i = 0;
        while (true)
        {
            while (i < line.Length && char.IsWhiteSpace(line[i]))
                i++;
            if (i + 1 >= line.Length || line[i] != '/' || line[i + 1] != '*')
                break;
            var depth = 1;
            i += 2;
            while (i < line.Length && depth > 0)
            {
                if (i + 1 < line.Length && line[i] == '/' && line[i + 1] == '*')
                {
                    depth++;
                    i += 2;
                }
                else if (i + 1 < line.Length && line[i] == '*' && line[i + 1] == '/')
                {
                    depth--;
                    i += 2;
                }
                else
                {
                    i++;
                }
            }
            if (depth > 0)
                return -1;
        }
        if (i < line.Length && line[i] == ':')
            return i;
        if (i + 1 < line.Length && line[i] == '!' && line[i + 1] == '!')
            return i;
        return -1;
    }

    /// <summary>Preprocesses <paramref name="text"/> and splits it on <paramref name="separator"/>.
    /// Command lines become blank so line numbers are unchanged; each issue is attached to the batch
    /// that contains its line, or to the next batch when its line holds no SQL. Variables start empty
    /// for each run; <paramref name="environment"/> resolves names <c>:setvar</c> has not defined.</summary>
    public static IReadOnlyList<ScriptBatch> Split(string text, string separator,
        Func<string, string?>? environment = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        var (prepared, issues) = Prepare(text, environment ?? Environment.GetEnvironmentVariable);
        var batches = BatchSplitter.Split(prepared, separator).ToList();
        if (issues.Count == 0)
            return batches;

        var lineCount = CountLines(prepared);
        var attached = new List<SqlCmdIssue>[batches.Count + 1];
        foreach (var issue in issues)
        {
            var index = batches.FindIndex(batch => issue.Line < batch.StartLine + CountLines(batch.Text));
            index = index < 0 ? batches.Count : index;
            (attached[index] ??= []).Add(issue);
        }
        for (var i = 0; i < batches.Count; i++)
        {
            if (attached[i] is { } list)
                batches[i] = batches[i] with { ScriptIssues = list };
        }
        if (attached[^1] is { } trailing)
            batches.Add(new ScriptBatch(string.Empty, prepared.Length, 0, lineCount, 1) { ScriptIssues = trailing });
        return batches;
    }

    /// <summary>Applies commands and substitutions line by line. Returns the text to split and the
    /// issues found, in line order.</summary>
    internal static (string Text, IReadOnlyList<SqlCmdIssue> Issues) Prepare(string text,
        Func<string, string?> environment)
    {
        // Variable names are case-sensitive (P2-008 §7.2).
        var variables = new Dictionary<string, string>(StringComparer.Ordinal);
        List<SqlCmdIssue> issues = [];
        var output = new System.Text.StringBuilder(text.Length);
        var state = SqlLexState.Initial;
        var position = 0;
        var line = 0;
        while (position <= text.Length)
        {
            var end = text.AsSpan(position).IndexOfAny('\r', '\n');
            end = end < 0 ? text.Length : position + end;
            var next = end < text.Length && text[end] == '\r' && end + 1 < text.Length && text[end + 1] == '\n'
                ? end + 2
                : end + 1;
            var content = text.AsSpan(position, end - position);
            var lineBreak = text.AsSpan(end, Math.Min(next, text.Length) - end);

            if (state == SqlLexState.Initial && CommandStart(content) is var start and >= 0)
            {
                RunCommand(content[start..].ToString(), line);
            }
            else
            {
                var substituted = Substitute(content.ToString(), line);
                output.Append(substituted);
                state = SqlTokenizer.ScanLineState(substituted, state);
            }
            output.Append(lineBreak);
            if (end >= text.Length)
                break;
            position = next;
            line++;
        }
        return (output.ToString(), issues);

        void RunCommand(string command, int number)
        {
            if (command.StartsWith("!!", StringComparison.Ordinal))
            {
                issues.Add(new SqlCmdIssue(number, SqlCmdIssueKind.UnsupportedCommand, "!!"));
                return;
            }
            var body = command[1..];
            var nameLength = 0;
            while (nameLength < body.Length && char.IsLetter(body[nameLength]))
                nameLength++;
            var name = body[..nameLength];
            if (!name.Equals(SetVarCommand, StringComparison.OrdinalIgnoreCase))
            {
                issues.Add(new SqlCmdIssue(number, SqlCmdIssueKind.UnsupportedCommand, ":" + name));
                return;
            }
            var arguments = body[nameLength..];
            if ((arguments.Length > 0 && !char.IsWhiteSpace(arguments[0])) || !TrySetVar(Substitute(arguments, number)))
                issues.Add(new SqlCmdIssue(number, SqlCmdIssueKind.SyntaxError, ":" + SetVarCommand));
        }

        bool TrySetVar(string arguments)
        {
            arguments = arguments.Trim();
            var split = 0;
            while (split < arguments.Length && !char.IsWhiteSpace(arguments[split]))
                split++;
            var variable = arguments[..split];
            if (variable.Length == 0 || variable.AsSpan().IndexOfAny("\"'()$") >= 0)
                return false;
            var value = arguments[split..].Trim();
            if (value.Length == 0)
            {
                // `:setvar name` with no value removes the variable.
                variables.Remove(variable);
                return true;
            }
            if (value[0] == '"')
            {
                if (value.Length < 2 || value[^1] != '"')
                    return false;
                value = value[1..^1].Replace("\"\"", "\"", StringComparison.Ordinal);
            }
            else if (value.Any(char.IsWhiteSpace))
            {
                return false;
            }
            variables[variable] = value;
            return true;
        }

        // References are replaced everywhere on a non-command line, including literals and
        // comments, as the command-line tool does †.
        string Substitute(string value, int number)
        {
            var index = value.IndexOf("$(", StringComparison.Ordinal);
            if (index < 0)
                return value;
            var builder = new System.Text.StringBuilder(value.Length);
            var copied = 0;
            while (index >= 0)
            {
                var close = value.IndexOf(')', index + 2);
                if (close < 0)
                    break;
                var variable = value[(index + 2)..close];
                if (variable.Length == 0 || variable.Any(char.IsWhiteSpace))
                {
                    index = value.IndexOf("$(", index + 2, StringComparison.Ordinal);
                    continue;
                }
                builder.Append(value, copied, index - copied);
                if (variables.TryGetValue(variable, out var defined) || (defined = environment(variable)) != null)
                    builder.Append(defined);
                else
                {
                    if (!issues.Any(issue => issue.Line == number && issue.Argument == variable))
                        issues.Add(new SqlCmdIssue(number, SqlCmdIssueKind.UndefinedVariable, variable));
                    builder.Append(value, index, close + 1 - index);
                }
                copied = close + 1;
                index = value.IndexOf("$(", copied, StringComparison.Ordinal);
            }
            builder.Append(value, copied, value.Length - copied);
            return builder.ToString();
        }
    }

    private static int CountLines(string text)
    {
        var count = 1;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '\n' || (text[i] == '\r' && (i + 1 >= text.Length || text[i + 1] != '\n')))
                count++;
        }
        return count;
    }
}
