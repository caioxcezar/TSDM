using Tsdm.Core;

namespace Tsdm.Data;

/// <summary>Finds the <c>USE</c> statements in a batch, so a lost batch can tell whether it may
/// have changed the session's database without TSDM seeing the change (QE-003 §7).</summary>
internal static class SqlUseStatements
{
    /// <summary>Counts <c>USE</c> keywords outside comments, strings and quoted identifiers.
    /// <c>USE HINT</c> and <c>USE PLAN</c> query hints are not statements. A <c>USE</c> in a
    /// branch that does not run is still counted, which only makes the result more cautious.</summary>
    internal static int Count(string sql)
    {
        ArgumentNullException.ThrowIfNull(sql);
        if (sql.IndexOf("use", StringComparison.OrdinalIgnoreCase) < 0)
            return 0;
        var state = SqlLexState.Initial;
        List<SqlToken> tokens = [];
        var count = 0;
        var pendingUse = false;
        foreach (var line in sql.AsSpan().EnumerateLines())
        {
            state = SqlTokenizer.TokenizeLine(line, state, SqlVocabulary.Latest, tokens,
                batchSeparator: "", recognizeTemplateParameters: false);
            foreach (var token in tokens)
            {
                if (token.Kind == SqlTokenKind.Comment)
                    continue;
                var word = line.Slice(token.Start, token.Length);
                var isWord = token.Kind is SqlTokenKind.Keyword or SqlTokenKind.PlainText;
                if (pendingUse)
                {
                    pendingUse = false;
                    if (!(isWord && (word.Equals("HINT", StringComparison.OrdinalIgnoreCase) ||
                        word.Equals("PLAN", StringComparison.OrdinalIgnoreCase))))
                        count++;
                }
                if (isWord && word.Equals("USE", StringComparison.OrdinalIgnoreCase))
                    pendingUse = true;
            }
        }
        return pendingUse ? count + 1 : count;
    }
}
