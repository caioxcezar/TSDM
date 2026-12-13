using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace Tsdm.Core;

/// <summary>A parser error with its navigation position and the text range to underline.</summary>
public sealed record SqlSyntaxDiagnostic(string Message, int Offset, int Line, int Column, int Start, int Length);

public static class SqlSyntaxDiagnostics
{
    private const int MissingEndCommentMark = 46032;

    public static IReadOnlyList<SqlSyntaxDiagnostic> Analyze(string text, int? engineMajorVersion,
        string batchSeparator, bool quotedIdentifiers, CancellationToken cancellationToken = default)
    {
        var parser = IntelliSenseScriptScanner.CreateParser(engineMajorVersion, quotedIdentifiers);
        var diagnostics = new List<SqlSyntaxDiagnostic>();
        foreach (var batch in BatchSplitter.Split(text, batchSeparator, out var unterminatedComment))
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var reader = new StringReader(batch.Text);
            var tokens = parser.GetTokenStream(reader, out var errors);
            var code = tokens.Where(IsCode).ToArray();
            if (StartsFunctionDefinition(code))
                continue;

            if (errors.Count == 0)
                parser.Parse(tokens, out errors);

            var index = 0;
            foreach (var error in errors.OrderBy(error => error.Offset))
            {
                // ScriptDom reports the missing closing delimiter at EOF. Mark the opener.
                if (error.Number == MissingEndCommentMark && unterminatedComment is { } comment
                    && comment.Offset >= batch.Start)
                {
                    diagnostics.Add(new SqlSyntaxDiagnostic(error.Message, comment.Offset,
                        comment.Line, comment.Column, comment.Offset, "/*".Length));
                    continue;
                }

                var offset = Math.Clamp(error.Offset, 0, batch.Length);
                while (index < code.Length && code[index].Offset < offset)
                    index++;

                // Missing syntax at the end of a batch has no token of its own.
                // Mark the preceding token, but navigate to the actual insertion point.
                var token = index < code.Length && code[index].Offset == offset ? code[index]
                    : offset == batch.Length && index > 0 ? code[index - 1] : null;
                var start = token?.Offset ?? offset;
                var length = token?.Text.Length ?? Math.Min(1, batch.Length - start);
                diagnostics.Add(new SqlSyntaxDiagnostic(error.Message, batch.Start + offset,
                    batch.EditorLine(error.Line), error.Column, batch.Start + start, length));
            }
        }
        return diagnostics;
    }

    private static bool IsCode(TSqlParserToken token) => token.TokenType is not
        (TSqlTokenType.WhiteSpace or TSqlTokenType.SingleLineComment or TSqlTokenType.MultilineComment
        or TSqlTokenType.EndOfFile);

    private static bool StartsFunctionDefinition(TSqlParserToken[] tokens)
    {
        if (tokens.Length < 2)
            return false;

        return (tokens[0].TokenType is TSqlTokenType.Create or TSqlTokenType.Alter
                && tokens[1].TokenType == TSqlTokenType.Function)
            || (tokens.Length >= 4 && tokens[0].TokenType == TSqlTokenType.Create
                && tokens[1].TokenType == TSqlTokenType.Or && tokens[2].TokenType == TSqlTokenType.Alter
                && tokens[3].TokenType == TSqlTokenType.Function);
    }
}
