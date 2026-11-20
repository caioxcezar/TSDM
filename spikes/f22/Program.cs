using System.Runtime.InteropServices;
using Microsoft.SqlServer.TransactSql.ScriptDom;
using Microsoft.SqlServer.Management.SqlParser.Parser;
using SqlParser = Microsoft.SqlServer.Management.SqlParser.Parser.Parser;

Console.WriteLine($"{RuntimeInformation.OSDescription} {RuntimeInformation.ProcessArchitecture}, {RuntimeInformation.FrameworkDescription}");

var parser = new TSql170Parser(initialQuotedIdentifiers: true);
var cases = new (string Name, string Sql, int DomSeparators, int SqlParserSeparators, bool DomValid, bool SqlParserValid, string Separator)[]
{
    ("Schema dot", "SELECT * FROM dbo.", 0, 0, false, false, "GO"),
    ("Alias dot", "SELECT * FROM dbo.Customers c WHERE c.", 0, 0, false, false, "GO"),
    ("Open function", "SELECT DATEADD(day,", 0, 0, false, false, "GO"),
    ("Unterminated literal", "SELECT 'unfinished\nGO", 0, 0, false, false, "GO"),
    ("Unterminated comment", "SELECT 1 /* unfinished\nGO", 0, 0, false, true, "GO"),
    ("Incomplete then valid batch", "SELECT * FROM dbo.\nGO\nSELECT 2;", 1, 1, false, false, "GO"),
    ("Local definitions", "CREATE TABLE dbo.T (Id int);\nSELECT t.Id FROM dbo.T t;", 0, 0, true, true, "GO"),
    ("Repeat and empty batches", "GO\r\nPRINT 'x'\r\n  go 3 -- repeat\r\nGO\r\nSELECT 2;", 3, 3, false, false, "GO"),
    ("Literal, nested comment and identifier",
        "SELECT 'first''\nGO\nlast', [GO], \"GO\";\n/* /* nested */\nGO\n*/\nGO -- real\nSELECT 2;", 1, 1, true, true, "GO"),
    ("Invalid middle batch", "SELECT 1;\nGO\nSELECT FROM;\nGO\nSELECT 2;", 2, 2, false, false, "GO"),
    ("Custom separator", "SELECT 1;\nRUN 2 -- repeat\nSELECT 2;", 0, 1, false, false, "RUN"),
    ("Same-line separator", "SELECT 1; GO\nSELECT 2;", 0, 1, false, true, "GO"),
    ("Standalone repeat", "PRINT 'x'\nGO 3\nSELECT 2;", 1, 1, false, false, "GO"),
    ("Zero repeat", "SELECT 1;\nGO 0\nSELECT 2;", 1, 1, false, false, "GO"),
};

foreach (var example in cases)
{
    Console.WriteLine($"\n{example.Name}");
    var dom = (TSqlScript)parser.Parse(new StringReader(example.Sql), out var errors);
    var tokens = dom.ScriptTokenStream ?? parser.GetTokenStream(new StringReader(example.Sql), out _);
    var go = tokens.Where(token => token.TokenType == TSqlTokenType.Go).ToArray();
    var babel = SqlParser.Parse(example.Sql, new ParseOptions(example.Separator, true));
    var separators = babel.Script.Tokens
        .Where(token => token.Text.Equals(example.Separator, StringComparison.OrdinalIgnoreCase))
        .ToArray();

    Check(go.Length == example.DomSeparators, $"{example.Name}: ScriptDom GO count");
    Check(separators.Length == example.SqlParserSeparators, $"{example.Name}: SqlParser separator count");
    Check((errors.Count == 0) == example.DomValid, $"{example.Name}: ScriptDom syntax");
    Check(babel.Errors.Any() != example.SqlParserValid, $"{example.Name}: SqlParser syntax");
    Check(separators.All(token => example.Sql.AsSpan(token.StartLocation.Offset, token.Text.Length).SequenceEqual(token.Text)),
        $"{example.Name}: SqlParser source offsets");
    Check(go.All(token => example.Sql.AsSpan(token.Offset, token.Text.Length).SequenceEqual(token.Text)),
        $"{example.Name}: ScriptDom source offsets");

    if (example.Name == "Invalid middle batch")
    {
        Check(dom.Batches.Select(batch => batch.StartLine).SequenceEqual([1, 5]),
            "ScriptDom recovers the first and third statements");
        Check(errors.Single().Line == 3, "ScriptDom locates the middle-batch error");
        Check(babel.Script.Batches.Count == 3, "SqlParser retains the invalid middle batch");
        Check(babel.Errors.First().Start.LineNumber == 3, "SqlParser locates the middle-batch error");
    }

    Console.WriteLine($"  ScriptDom: batches [{string.Join(", ", dom.Batches.Select(batch => $"{batch.StartLine}@{batch.StartOffset}:{batch.Statements.Count}"))}], errors [{string.Join(", ", errors.Select(error => $"{error.Line}:{error.Column}@{error.Offset}"))}]");
    Console.WriteLine($"    GO [{string.Join(", ", go.Select(token => $"{token.Line}:{token.Column}@{token.Offset}"))}], final tokens [{string.Join(", ", tokens.TakeLast(6).Select(token => token.TokenType))}]");
    Console.WriteLine($"  SqlParser: batches [{string.Join(", ", babel.Script.Batches.Select(batch => $"{batch.StartLocation.LineNumber}@{batch.StartLocation.Offset}:{batch.Statements.Count}"))}], errors [{string.Join(", ", babel.Errors.Select(error => $"{error.Start.LineNumber}:{error.Start.ColumnNumber}@{error.Start.Offset}"))}]");
    Console.WriteLine($"    separators [{string.Join(", ", separators.Select(token => $"{token.Type}@{token.StartLocation.Offset}"))}], final tokens [{string.Join(", ", babel.Script.Tokens.TakeLast(6).Select(token => token.Type))}]");
}

var before = SqlParser.IncrementalParse("SELECT * FROM dbo.", null);
var after = SqlParser.IncrementalParse("SELECT * FROM dbo.Customers", before);
Check(before.Errors.Any() && !after.Errors.Any(), "SqlParser incremental repair");
Console.WriteLine("\nSqlParser incremental repair: incomplete schema reference becomes valid");

const string formatInput = "-- keep\nselect a,/* inside */b from dbo.T\ngo -- repeat\nselect 2";
var formatAst = parser.Parse(new StringReader(formatInput), out var formatErrors);
Check(formatErrors.Count == 0, "formatter fixture parses");
var generator = new Sql170ScriptGenerator(new SqlScriptGeneratorOptions
{
    KeywordCasing = KeywordCasing.Uppercase,
    MultilineSelectElementsList = true,
    NewLineBeforeFromClause = true,
});
generator.GenerateScript(formatAst, out var generated);
generated = generated.ReplaceLineEndings("\n");
Console.WriteLine($"\nScriptDom generated:\n{generated}");
var babelFormat = SqlParser.Parse(formatInput);
Console.WriteLine($"\nSqlParser Script.Sql:\n{babelFormat.Script.Sql}");
Check(generated.Contains("SELECT a,\n", StringComparison.Ordinal), "ScriptDom casing and multiline SELECT");
Check(generated.Split('\n').Contains("GO"), "ScriptDom generates GO on its own line");
Check(!generated.Contains("keep", StringComparison.Ordinal) && !generated.Contains("inside", StringComparison.Ordinal)
    && !generated.Contains("repeat", StringComparison.Ordinal), "ScriptDom generator drops comments");
Check(babelFormat.Script.Sql == formatInput, "SqlParser Script.Sql returns source verbatim");

const string document = "-- outside\nselect 1\n-- outside";
const string selection = "select 1";
var selectionAst = parser.Parse(new StringReader(selection), out var selectionErrors);
Check(selectionErrors.Count == 0, "standalone selection parses");
generator.GenerateScript(selectionAst, out var formattedSelection);
var selectionStart = document.IndexOf(selection, StringComparison.Ordinal);
var updated = document[..selectionStart] + formattedSelection.TrimEnd() + document[(selectionStart + selection.Length)..];
Check(updated == "-- outside\nSELECT 1;\n-- outside", "formatting selection preserves surrounding source");

parser.Parse(new StringReader("SELECT FROM;"), out var malformedErrors);
Check(malformedErrors.Count > 0, "syntax diagnostics provide a formatter rejection gate");

static void Check(bool condition, string description)
{
    if (!condition)
    {
        throw new InvalidOperationException(description);
    }
}
