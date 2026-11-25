using System.Text;
using Tsdm.Core;

namespace Tsdm.Data;

internal static class SqlParseBatch
{
    // SQL Server applies PARSEONLY at parse time, even inside a branch that cannot run.
    // Substitute a runtime SET option so the batch cannot re-enable execution.
    internal static string Prepare(string sql)
    {
        var state = SqlLexState.Initial;
        List<SqlToken> tokens = [];
        StringBuilder? prepared = null;
        var firstToken = -1;
        var selectTypo = false;
        var sawSecondToken = false;
        var inSetOptions = false;
        var expectsOption = false;
        var parseOnlyOptions = new List<int>();
        var offset = 0;

        foreach (var line in sql.AsSpan().EnumerateLines())
        {
            state = SqlTokenizer.TokenizeLine(line, state, SqlVocabulary.Latest, tokens,
                batchSeparator: "", recognizeTemplateParameters: false);
            foreach (var token in tokens)
            {
                if (token.Kind == SqlTokenKind.Comment)
                    continue;
                var word = line.Slice(token.Start, token.Length);
                var position = offset + token.Start;
                if (firstToken == -1)
                {
                    firstToken = position;
                    selectTypo = word.Equals("SELEC", StringComparison.OrdinalIgnoreCase);
                }
                else if (!sawSecondToken)
                {
                    selectTypo &= !word.SequenceEqual(".");
                    sawSecondToken = true;
                }

                if (inSetOptions && expectsOption && char.IsAsciiLetter(word[0]))
                {
                    if (word.Equals("PARSEONLY", StringComparison.OrdinalIgnoreCase))
                        parseOnlyOptions.Add(position);
                    expectsOption = false;
                    continue;
                }
                if (inSetOptions && !expectsOption && word.SequenceEqual(","))
                {
                    expectsOption = true;
                    continue;
                }
                if (inSetOptions && !expectsOption && parseOnlyOptions.Count != 0 &&
                    word.Equals("OFF", StringComparison.OrdinalIgnoreCase))
                {
                    prepared ??= new StringBuilder(sql);
                    foreach (var option in parseOnlyOptions)
                    {
                        // Keep the server's error positions within the original line.
                        prepared.Remove(option, "PARSEONLY".Length).Insert(option, "NOCOUNT  ");
                    }
                }
                inSetOptions = expectsOption = word.Equals("SET", StringComparison.OrdinalIgnoreCase);
                parseOnlyOptions.Clear();
            }
            offset += line.Length;
            if (offset < sql.Length && sql[offset] == '\r') offset++;
            if (offset < sql.Length && sql[offset] == '\n') offset++;
        }

        if (selectTypo)
        {
            // At the start of a batch SQL Server accepts SELEC as implicit EXEC.
            // A leading empty statement lets SQL Server diagnose the unqualified typo.
            prepared ??= new StringBuilder(sql);
            prepared.Insert(firstToken, ';');
        }
        return prepared?.ToString() ?? sql;
    }
}
