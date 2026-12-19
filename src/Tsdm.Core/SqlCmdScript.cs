using System.Text;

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
    SyntaxError,
    /// <summary>A <c>:r</c> file that cannot be read. <see cref="SqlCmdIssue.Argument"/> holds the
    /// path and the reason. The run stops.</summary>
    IncludeFailed,
    /// <summary><c>:r</c> files nested deeper than <see cref="SqlCmdScript.MaxIncludeDepth"/>. The run stops.</summary>
    IncludeTooDeep
}

/// <summary>One scripting issue. <see cref="Line"/> is zero-based in the split text, like
/// <see cref="ScriptBatch.StartLine"/>; <see cref="Argument"/> is the variable or command name.
/// Issues inside a <c>:r</c> file report the line of the top-level <c>:r</c>.</summary>
public sealed record SqlCmdIssue(int Line, SqlCmdIssueKind Kind, string Argument)
{
    /// <summary>True when the issue stops the run instead of only warning.</summary>
    public bool StopsRun => Kind != SqlCmdIssueKind.UnsupportedCommand;
}

/// <summary>A SQLCMD command that acts when the run reaches it (P2-008 §7.3). It runs before the
/// batch it is attached to; <see cref="Line"/> is zero-based in the split text.</summary>
public abstract record SqlCmdAction(int Line);

/// <summary><c>:on error exit|ignore</c>.</summary>
public sealed record SqlCmdOnError(int Line, bool Exit) : SqlCmdAction(Line);

/// <summary><c>!! command</c>: runs on the client; <see cref="WorkingDirectory"/> is the script's folder.</summary>
public sealed record SqlCmdShell(int Line, string Command, string? WorkingDirectory) : SqlCmdAction(Line);

/// <summary>Where <c>:out</c> or <c>:error</c> sends text.</summary>
public enum SqlCmdTarget
{
    /// <summary>The results pane (the default for results).</summary>
    Stdout,
    /// <summary>The Messages tab (the default for errors).</summary>
    Stderr,
    File
}

/// <summary><c>:out</c> (<see cref="Errors"/> false) or <c>:error</c> (true).</summary>
public sealed record SqlCmdRedirect(int Line, bool Errors, SqlCmdTarget Target, string? Path) : SqlCmdAction(Line);

/// <summary><c>:connect server [-l timeout] [-U user [-P password]]</c>. Without a user, integrated
/// authentication is used.</summary>
public sealed record SqlCmdConnect(int Line, string Server, int? LoginTimeoutSeconds, string? User, string? Password)
    : SqlCmdAction(Line)
{
    /// <summary>The profile to connect with: <paramref name="basis"/> (the editor's connection
    /// settings) with this server; <c>-U</c> signs in with SQL Server authentication, otherwise
    /// integrated authentication is used, in the server's default database.</summary>
    public ConnectionProfile ToProfile(ConnectionProfile? basis)
    {
        var profile = basis ?? new ConnectionProfile(Server, string.Empty);
        return profile with
        {
            Server = Server,
            Login = User ?? string.Empty,
            Authentication = User is null ? ConnectionAuthentication.Kerberos : ConnectionAuthentication.SqlLogin,
            Database = string.Empty,
            ConnectionTimeoutSeconds = LoginTimeoutSeconds ?? profile.ConnectionTimeoutSeconds
        };
    }

    /// <summary>Keeps the password out of logs and test output.</summary>
    public override string ToString() =>
        $"SqlCmdConnect {{ Line = {Line}, Server = {Server}, LoginTimeoutSeconds = {LoginTimeoutSeconds}, User = {User} }}";
}

/// <summary><c>:exit</c> / <c>:quit</c> stop without sending the pending batch; <c>:exit()</c> and
/// <c>:exit(statement)</c> send it (with the statement) and then stop.</summary>
public sealed record SqlCmdExit(int Line, bool SendsBatch) : SqlCmdAction(Line);

/// <summary>Reads <c>:r</c> files. <see cref="BaseDirectory"/> resolves relative paths of the
/// top-level script; <see cref="HomeDirectory"/> expands a leading <c>~</c> (P2-008 §10).</summary>
public sealed record SqlCmdOptions(string? BaseDirectory, string HomeDirectory, Func<string, string> ReadFile)
{
    public static SqlCmdOptions Default { get; } = new(null,
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), File.ReadAllText);
}

/// <summary>State one SQLCMD run shares across its batches, even when <c>:connect</c> splits it
/// over several sessions (P2-008 §7.3). Dispose it when the run ends to close redirect files.</summary>
public sealed class SqlCmdRunState : IDisposable
{
    /// <summary>The <c>:out</c> file while <see cref="OutputTarget"/> is a file.</summary>
    public TextWriter? OutputWriter { get; private set; }

    /// <summary>The <c>:error</c> file while <see cref="ErrorTarget"/> is a file.</summary>
    public TextWriter? ErrorWriter { get; private set; }

    private string? _outputPath;
    private string? _errorPath;

    /// <summary>Applies <c>:out</c> or <c>:error</c>. A file is created or truncated each time it
    /// is named †, unless the other stream already writes to it; a writer no stream uses is closed.</summary>
    public void Redirect(SqlCmdRedirect redirect, Func<string, TextWriter> open)
    {
        ArgumentNullException.ThrowIfNull(redirect);
        ArgumentNullException.ThrowIfNull(open);
        TextWriter? writer = null;
        if (redirect.Target == SqlCmdTarget.File)
        {
            var (otherPath, otherWriter) = redirect.Errors ? (_outputPath, OutputWriter) : (_errorPath, ErrorWriter);
            writer = otherWriter is not null && string.Equals(otherPath, redirect.Path, StringComparison.Ordinal)
                ? otherWriter
                : open(redirect.Path!);
        }
        TextWriter? previous;
        if (redirect.Errors)
        {
            previous = ErrorWriter;
            (ErrorWriter, _errorPath, ErrorTarget) = (writer, redirect.Path, redirect.Target);
        }
        else
        {
            previous = OutputWriter;
            (OutputWriter, _outputPath, OutputTarget) = (writer, redirect.Path, redirect.Target);
        }
        if (previous is not null && !ReferenceEquals(previous, OutputWriter) && !ReferenceEquals(previous, ErrorWriter))
            previous.Dispose();
    }

    public void Flush()
    {
        OutputWriter?.Flush();
        ErrorWriter?.Flush();
    }

    public void Dispose()
    {
        OutputWriter?.Dispose();
        if (!ReferenceEquals(ErrorWriter, OutputWriter))
            ErrorWriter?.Dispose();
        (OutputWriter, ErrorWriter, _outputPath, _errorPath) = (null, null, null, null);
    }

    public bool ExitOnError { get; set; }

    /// <summary>Set by <c>:exit</c>, <c>:quit</c> or a failure under <c>:on error exit</c>.</summary>
    public bool Stopped { get; set; }

    public SqlCmdTarget OutputTarget { get; set; } = SqlCmdTarget.Stdout;

    public SqlCmdTarget ErrorTarget { get; set; } = SqlCmdTarget.Stderr;

    /// <summary>False when the user declined <c>!!</c> commands for this run.</summary>
    public bool AllowShell { get; set; } = true;

    /// <summary>The shell notice is shown on the first <c>!!</c> of a run (P2-008 §10).</summary>
    public bool ShellNoticeShown { get; set; }
}

/// <summary>SQLCMD-mode preprocessing (P2-008 §7): recognises command lines, applies
/// <c>:setvar</c> and <c>:r</c>, replaces <c>$(name)</c> references, records the commands that act
/// at run time and splits the result into batches.</summary>
public static class SqlCmdScript
{
    public const string SetVarCommand = "setvar";

    /// <summary>Deepest <c>:r</c> nesting (P2-008 §7.3) †.</summary>
    public const int MaxIncludeDepth = 32;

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
    /// Command lines become blank so line numbers are unchanged; text from <c>:r</c> files maps to the
    /// line of the top-level <c>:r</c>. Each issue and action is attached to the batch that contains
    /// its line, or to the next batch when its line holds no SQL. Variables start empty for each run;
    /// <paramref name="environment"/> resolves names <c>:setvar</c> has not defined. Every batch of
    /// the result shares one <see cref="SqlCmdRunState"/>.</summary>
    public static IReadOnlyList<ScriptBatch> Split(string text, string separator,
        Func<string, string?>? environment = null, SqlCmdOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        var prepared = Prepare(text, environment ?? Environment.GetEnvironmentVariable, options ?? SqlCmdOptions.Default);
        var state = new SqlCmdRunState();
        var batches = BatchSplitter.Split(prepared.Text, separator)
            .Select(batch => batch with { SqlCmdRun = state })
            .ToList();
        var map = prepared.LineMap;
        int Source(int line) => map.Count == 0 ? line : map[Math.Clamp(line, 0, map.Count - 1)];

        if (prepared.Issues.Count > 0 || prepared.Actions.Count > 0)
        {
            var issues = new List<SqlCmdIssue>[batches.Count + 1];
            var actions = new List<SqlCmdAction>[batches.Count + 1];
            foreach (var issue in prepared.Issues)
                (issues[BatchOf(issue.Line)] ??= []).Add(issue with { Line = Source(issue.Line) });
            foreach (var action in prepared.Actions)
                (actions[BatchOf(action.Line)] ??= []).Add(action with { Line = Source(action.Line) });
            for (var i = 0; i < batches.Count; i++)
            {
                if (issues[i] is { } issueList)
                    batches[i] = batches[i] with { ScriptIssues = issueList };
                if (actions[i] is { } actionList)
                    batches[i] = batches[i] with { SqlCmdActions = actionList };
            }
            if (issues[^1] is not null || actions[^1] is not null)
            {
                batches.Add(new ScriptBatch(string.Empty, prepared.Text.Length, 0, CountLines(prepared.Text) - 1, 1)
                {
                    ScriptIssues = issues[^1] ?? [],
                    SqlCmdActions = actions[^1] ?? [],
                    SqlCmdRun = state
                });
            }
        }

        // Text from :r files maps to the line of the top-level :r, so batches carry their lines.
        if (map.Where((source, index) => source != index).Any())
        {
            for (var i = 0; i < batches.Count; i++)
            {
                var batch = batches[i];
                var sources = Enumerable.Range(batch.StartLine, CountLines(batch.Text)).Select(Source).ToList();
                batches[i] = batch with { StartLine = Source(batch.StartLine), SourceLines = sources };
            }
        }
        return batches;

        int BatchOf(int line)
        {
            var index = batches.FindIndex(batch => line < batch.StartLine + CountLines(batch.Text));
            return index < 0 ? batches.Count : index;
        }
    }

    internal sealed record Prepared(string Text, IReadOnlyList<SqlCmdIssue> Issues, IReadOnlyList<SqlCmdAction> Actions,
        IReadOnlyList<int> LineMap);

    /// <summary>Applies commands, inclusions and substitutions line by line. Returns the text to split,
    /// the issues and actions found (in line order, on lines of that text) and, for each line of
    /// that text, the line of <paramref name="text"/> it comes from.</summary>
    internal static Prepared Prepare(string text, Func<string, string?> environment, SqlCmdOptions options)
    {
        var preprocessor = new Preprocessor(environment, options);
        preprocessor.Process(text, options.BaseDirectory, sourceLine: null, depth: 0);
        return new Prepared(preprocessor.Output.ToString(), preprocessor.Issues, preprocessor.Actions, preprocessor.LineMap);
    }

    private sealed class Preprocessor(Func<string, string?> environment, SqlCmdOptions options)
    {
        // Variable names are case-sensitive (P2-008 §7.2).
        private readonly Dictionary<string, string> _variables = new(StringComparer.Ordinal);
        private SqlLexState _state = SqlLexState.Initial;
        private bool _stopped;

        public StringBuilder Output { get; } = new();
        public List<SqlCmdIssue> Issues { get; } = [];
        public List<SqlCmdAction> Actions { get; } = [];
        public List<int> LineMap { get; } = [];

        /// <summary>Processes one script. <paramref name="sourceLine"/> is null for the top-level
        /// script (its own lines map to themselves) and the <c>:r</c> line for included files.</summary>
        public void Process(string text, string? directory, int? sourceLine, int depth)
        {
            var position = 0;
            var line = 0;
            while (position <= text.Length && !_stopped)
            {
                var end = text.AsSpan(position).IndexOfAny('\r', '\n');
                end = end < 0 ? text.Length : position + end;
                var next = end < text.Length && text[end] == '\r' && end + 1 < text.Length && text[end + 1] == '\n'
                    ? end + 2
                    : end + 1;
                var content = text.AsSpan(position, end - position);
                var lineBreak = text.AsSpan(end, Math.Min(next, text.Length) - end).ToString();
                var mapped = sourceLine ?? line;
                var last = end >= text.Length;
                // An included file's line break ends its last line; the including script goes on.
                if (last && sourceLine is not null && content.IsEmpty && position > 0)
                    break;

                if (_state == SqlLexState.Initial && CommandStart(content) is var start and >= 0)
                {
                    var emitted = RunCommand(content[start..].ToString(), LineMap.Count, mapped, directory, depth);
                    if (emitted is null)
                    {
                        // The included file wrote its own lines; end its last line here.
                        if (Output.Length > 0 && Output[^1] is not ('\n' or '\r'))
                            Output.Append(lineBreak);
                    }
                    else
                    {
                        Emit(emitted, _stopped ? string.Empty : lineBreak, mapped);
                        _state = SqlTokenizer.ScanLineState(emitted, _state);
                    }
                }
                else
                {
                    var substituted = Substitute(content.ToString(), LineMap.Count);
                    Emit(substituted, lineBreak, mapped);
                    _state = SqlTokenizer.ScanLineState(substituted, _state);
                }
                if (last)
                    break;
                position = next;
                line++;
            }
        }

        /// <summary>Appends one line of output and the source line it maps to.</summary>
        private void Emit(string content, string lineBreak, int sourceLine)
        {
            LineMap.Add(sourceLine);
            Output.Append(content).Append(lineBreak);
        }

        /// <summary>Runs one command line. Returns the text that stays on the line (blank, or the
        /// statement of <c>:exit(statement)</c>), or null when an included file was emitted.</summary>
        private string? RunCommand(string command, int outputLine, int sourceLine, string? directory, int depth)
        {
            if (command.StartsWith("!!", StringComparison.Ordinal))
            {
                var shell = Substitute(command[2..], outputLine).Trim();
                if (shell.Length > 0)
                    Actions.Add(new SqlCmdShell(outputLine, shell, directory));
                return string.Empty;
            }
            var body = command[1..];
            var nameLength = 0;
            while (nameLength < body.Length && char.IsLetter(body[nameLength]))
                nameLength++;
            var name = body[..nameLength].ToLowerInvariant();
            var arguments = body[nameLength..];
            var separated = arguments.Length == 0 || char.IsWhiteSpace(arguments[0]);
            switch (name)
            {
                case SetVarCommand:
                    if (!separated || !TrySetVar(Substitute(arguments, outputLine)))
                        Issues.Add(new SqlCmdIssue(outputLine, SqlCmdIssueKind.SyntaxError, ":" + SetVarCommand));
                    return string.Empty;
                case "r":
                    if (separated && Unquote(Substitute(arguments, outputLine).Trim()) is { Length: > 0 } file)
                        return Include(file, outputLine, sourceLine, directory, depth);
                    Issues.Add(new SqlCmdIssue(outputLine, SqlCmdIssueKind.SyntaxError, ":r"));
                    return string.Empty;
                case "on":
                    var words = arguments.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                    if (separated && words.Length == 2 && words[0].Equals("error", StringComparison.OrdinalIgnoreCase) &&
                        (words[1].Equals("exit", StringComparison.OrdinalIgnoreCase) ||
                         words[1].Equals("ignore", StringComparison.OrdinalIgnoreCase)))
                        Actions.Add(new SqlCmdOnError(outputLine, words[1].Equals("exit", StringComparison.OrdinalIgnoreCase)));
                    else
                        Issues.Add(new SqlCmdIssue(outputLine, SqlCmdIssueKind.SyntaxError, ":on error"));
                    return string.Empty;
                case "out":
                case "error":
                    var target = separated ? Unquote(Substitute(arguments, outputLine).Trim()) : string.Empty;
                    if (target.Length == 0)
                    {
                        Issues.Add(new SqlCmdIssue(outputLine, SqlCmdIssueKind.SyntaxError, ":" + name));
                        return string.Empty;
                    }
                    var kind = target.ToLowerInvariant() switch
                    {
                        "stdout" => SqlCmdTarget.Stdout,
                        "stderr" => SqlCmdTarget.Stderr,
                        _ => SqlCmdTarget.File
                    };
                    Actions.Add(new SqlCmdRedirect(outputLine, name == "error", kind,
                        kind == SqlCmdTarget.File ? ResolvePath(target, directory) : null));
                    return string.Empty;
                case "exit":
                case "quit":
                    return Exit(name, arguments, outputLine);
                case "connect":
                    if (separated && ParseConnect(Substitute(arguments, outputLine), outputLine) is { } connect)
                        Actions.Add(connect);
                    else
                        Issues.Add(new SqlCmdIssue(outputLine, SqlCmdIssueKind.SyntaxError, ":connect"));
                    return string.Empty;
                default:
                    Issues.Add(new SqlCmdIssue(outputLine, SqlCmdIssueKind.UnsupportedCommand, ":" + body[..nameLength]));
                    return string.Empty;
            }
        }

        private string? Include(string file, int outputLine, int sourceLine, string? directory, int depth)
        {
            if (depth >= MaxIncludeDepth)
            {
                Issues.Add(new SqlCmdIssue(outputLine, SqlCmdIssueKind.IncludeTooDeep, file));
                _stopped = true;
                return string.Empty;
            }
            var path = ResolvePath(file, directory);
            string included;
            try
            {
                included = options.ReadFile(path);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                Issues.Add(new SqlCmdIssue(outputLine, SqlCmdIssueKind.IncludeFailed, path + ": " + error.Message));
                _stopped = true;
                return string.Empty;
            }
            if (included.Length == 0)
                return string.Empty;
            Process(included, Path.GetDirectoryName(path), sourceLine, depth + 1);
            return null;
        }

        private string Exit(string name, string arguments, int outputLine)
        {
            var rest = arguments.Trim();
            if (rest.Length == 0)
            {
                Actions.Add(new SqlCmdExit(outputLine, SendsBatch: false));
                _stopped = true;
                return string.Empty;
            }
            if (name == "exit" && rest[0] == '(' && rest[^1] == ')')
            {
                Actions.Add(new SqlCmdExit(outputLine, SendsBatch: true));
                _stopped = true;
                return Substitute(rest[1..^1], outputLine);
            }
            Issues.Add(new SqlCmdIssue(outputLine, SqlCmdIssueKind.SyntaxError, ":" + name));
            return string.Empty;
        }

        private static SqlCmdConnect? ParseConnect(string arguments, int line)
        {
            var tokens = Tokenize(arguments);
            if (tokens is null || tokens.Count == 0 || tokens[0].StartsWith('-'))
                return null;
            int? timeout = null;
            string? user = null;
            string? password = null;
            for (var i = 1; i < tokens.Count; i++)
            {
                var option = tokens[i];
                // -P without a value fails rather than prompting (P2-008 §7.4).
                if (i + 1 >= tokens.Count)
                    return null;
                var value = tokens[++i];
                switch (option)
                {
                    case "-l" when int.TryParse(value, System.Globalization.NumberStyles.None,
                        System.Globalization.CultureInfo.InvariantCulture, out var seconds):
                        timeout = seconds;
                        break;
                    case "-U":
                        user = value;
                        break;
                    case "-P":
                        password = value;
                        break;
                    default:
                        return null;
                }
            }
            return password is not null && user is null ? null : new SqlCmdConnect(line, tokens[0], timeout, user, password);
        }

        /// <summary>Splits on white space; double quotes group a value and <c>""</c> is one quote.</summary>
        private static List<string>? Tokenize(string text)
        {
            var tokens = new List<string>();
            var i = 0;
            while (i < text.Length)
            {
                while (i < text.Length && char.IsWhiteSpace(text[i]))
                    i++;
                if (i >= text.Length)
                    break;
                var token = new StringBuilder();
                if (text[i] == '"')
                {
                    i++;
                    var closed = false;
                    while (i < text.Length)
                    {
                        if (text[i] == '"')
                        {
                            if (i + 1 < text.Length && text[i + 1] == '"')
                            {
                                token.Append('"');
                                i += 2;
                                continue;
                            }
                            i++;
                            closed = true;
                            break;
                        }
                        token.Append(text[i++]);
                    }
                    if (!closed)
                        return null;
                }
                else
                {
                    while (i < text.Length && !char.IsWhiteSpace(text[i]))
                        token.Append(text[i++]);
                }
                tokens.Add(token.ToString());
            }
            return tokens;
        }

        private static string Unquote(string value) =>
            value.Length >= 2 && value[0] == '"' && value[^1] == '"'
                ? value[1..^1].Replace("\"\"", "\"", StringComparison.Ordinal)
                : value;

        /// <summary><c>~</c> expands to the home folder; in relative paths backslashes are
        /// separators; relative paths resolve against the including file's folder (P2-008 §7.3, §10).</summary>
        private string ResolvePath(string path, string? directory)
        {
            if (path == "~" || path.StartsWith("~/", StringComparison.Ordinal) || path.StartsWith(@"~\", StringComparison.Ordinal))
                path = Path.Join(options.HomeDirectory, path.Length > 2 ? path[2..] : string.Empty);
            if (Path.IsPathRooted(path))
                return path;
            if (Path.DirectorySeparatorChar == '/')
                path = path.Replace('\\', '/');
            return Path.GetFullPath(Path.Join(directory ?? options.HomeDirectory, path));
        }

        private bool TrySetVar(string arguments)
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
                _variables.Remove(variable);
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
            _variables[variable] = value;
            return true;
        }

        // References are replaced everywhere on a non-command line, including literals and
        // comments, as the command-line tool does †.
        private string Substitute(string value, int number)
        {
            var index = value.IndexOf("$(", StringComparison.Ordinal);
            if (index < 0)
                return value;
            var builder = new StringBuilder(value.Length);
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
                if (_variables.TryGetValue(variable, out var defined) || (defined = environment(variable)) != null)
                    builder.Append(defined);
                else
                {
                    if (!Issues.Any(issue => issue.Line == number && issue.Argument == variable))
                        Issues.Add(new SqlCmdIssue(number, SqlCmdIssueKind.UndefinedVariable, variable));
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
