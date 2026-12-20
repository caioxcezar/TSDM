using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class QuickFindPatternTests
{
    private static readonly QuickFindOptions Regex = new(Mode: QuickFindMode.RegularExpressions);
    private static readonly QuickFindOptions Wildcards = new(Mode: QuickFindMode.Wildcards);

    [Fact]
    public void P2006_4_RegexCaptureGroupWithDollarOneInReplacement_Works()
    {
        const string text = "SELECT OrderId, CustomerId FROM dbo.Orders";

        var edits = QuickFindEngine.PlanReplaceAll(text, @"(\w+)Id\b", "[$1Key]", Regex);

        Assert.Equal(2, edits.Count);
        Assert.Equal("SELECT [OrderKey], [CustomerKey] FROM dbo.Orders", QuickFindEngine.Apply(text, edits));
    }

    [Fact]
    public void P2006_4_ReplaceNextExpandsTheReferencesOfTheSelectedMatchOnly()
    {
        const string text = "a=1; b=22";

        Assert.Equal("1:a", QuickFindEngine.ReplacementAt(text, @"(\w)=(\d+)", "$2:$1", Regex, 0, 3));
        Assert.Equal("22:b", QuickFindEngine.ReplacementAt(text, @"(\w)=(\d+)", "$2:$1", Regex, 5, 4));
        // Part of a match, or a range the expression does not match there, is not a match to replace.
        Assert.Null(QuickFindEngine.ReplacementAt(text, @"(\w)=(\d+)", "$2:$1", Regex, 5, 3));
        Assert.Null(QuickFindEngine.ReplacementAt(text, @"(\w)=(\d+)", "$2:$1", Regex, 1, 3));
        Assert.True(QuickFindEngine.IsMatchAt(text, @"\d+", Regex, 7, 2));
    }

    [Fact]
    public void P2006_4_RegexReplacementSupportsNamedGroupsWholeMatchAndEscapedDollar()
    {
        const string text = "price 10";

        Assert.Equal("price $10.00", QuickFindEngine.Apply(text,
            QuickFindEngine.PlanReplaceAll(text, @"(?<amount>\d+)", "$$${amount}.00", Regex)));
        Assert.Equal("<price> <10>", QuickFindEngine.Apply(text,
            QuickFindEngine.PlanReplaceAll(text, @"\w+", "<$&>", Regex)));
    }

    [Fact]
    public void P2006_PlainAndWildcardReplacementsKeepDollarSignsLiteral()
    {
        Assert.Equal("$1 $1", QuickFindEngine.Apply("ab ab", QuickFindEngine.PlanReplaceAll("ab ab", "ab", "$1", new QuickFindOptions())));
        Assert.Equal("$1 $1", QuickFindEngine.Apply("ab ab", QuickFindEngine.PlanReplaceAll("ab ab", "a?", "$1", Wildcards)));
    }

    [Fact]
    public void P2006_RegexHonorsMatchCaseWholeWordAndLineAnchors()
    {
        const string text = "Select id\nselect idx\n  SELECT 1";

        Assert.Equal(3, QuickFindEngine.FindAll(text, "^\\s*select", Regex).Count);
        Assert.Single(QuickFindEngine.FindAll(text, "^select", Regex with { MatchCase = true }));
        Assert.Equal([7], QuickFindEngine.FindAll(text, "i.", Regex with { WholeWord = true }).Select(m => m.Start));
        Assert.Equal(2, QuickFindEngine.FindAll(text, "i.", Regex).Count);
        // Whole word still finds a later match when the first candidate is inside a longer word.
        Assert.Equal([4], QuickFindEngine.FindAll("idx id", "id", Regex with { WholeWord = true }).Select(m => m.Start));
    }

    [Fact]
    public void P2006_RegexScopeIsSearchedAsItsOwnTextAndEmptyMatchesAreSkipped()
    {
        const string text = "foo bar\nfoo bar";
        var scope = new SearchTextRange(4, 7); // "bar\nfoo"

        Assert.Equal([4], QuickFindEngine.FindAll(text, "^bar", Regex, scope).Select(m => m.Start));
        Assert.Equal([8], QuickFindEngine.FindAll(text, "foo$", Regex, scope).Select(m => m.Start));
        Assert.Empty(QuickFindEngine.FindAll(text, "x*", Regex));
        var next = QuickFindEngine.FindNext(text, "b.r", Regex, from: 5);
        Assert.Equal((true, 12, 3, false), (next.Found, next.Start, next.Length, next.Wrapped));
    }

    [Fact]
    public void P2006_InvalidRegex_ReportsAnErrorAndMatchesNothing()
    {
        Assert.NotNull(QuickFindEngine.PatternError("(unclosed", Regex));
        Assert.Empty(QuickFindEngine.FindAll("(unclosed", "(unclosed", Regex));
        Assert.Empty(QuickFindEngine.PlanReplaceAll("(unclosed", "(unclosed", "x", Regex));
        Assert.Null(QuickFindEngine.PatternError("(unclosed", new QuickFindOptions()));
        Assert.Null(QuickFindEngine.PatternError("(closed)", Regex));
        Assert.Null(QuickFindEngine.PatternError("[unclosed", Wildcards));
        Assert.NotNull(QuickFindEngine.PatternError("[z-a]", Wildcards));
        // A user's ")(" is not hidden by the engine's own wrapping group.
        Assert.NotNull(QuickFindEngine.PatternError("a)(b", Regex));
    }

    [Fact]
    public void P2006_RunawayRegex_TimesOutInsteadOfFreezing()
    {
        var text = new string('a', 40) + "!";

        var started = DateTime.UtcNow;
        var matches = QuickFindEngine.FindAll(text, "^(a+)+$", Regex);

        Assert.Empty(matches);
        Assert.True(DateTime.UtcNow - started < QuickFindDefaults.RegexMatchTimeout * 5);
    }

    [Theory]
    [InlineData("Ord*Id", "SELECT OrderId, OrdId FROM x", new[] { 7, 16 })]
    [InlineData("c?t", "cat cut ct c\nt", new[] { 0, 4 })]
    [InlineData("v##", "v1 v12 v123 vab", new[] { 3, 7 })]
    [InlineData("[bc]at", "bat cat hat", new[] { 0, 4 })]
    [InlineData("[!bc]at", "bat cat hat", new[] { 8 })]
    [InlineData("a.b", "a.b axb", new[] { 0 })]
    [InlineData("[x", "[x [y", new[] { 0 })]
    public void P2006_Wildcards_MatchStarQuestionDigitAndSets(string pattern, string text, int[] starts)
    {
        Assert.Equal(starts, QuickFindEngine.FindAll(text, pattern, Wildcards).Select(m => m.Start));
    }

    [Fact]
    public void P2006_WildcardStar_StaysOnOneLineAndTakesTheShortestRun()
    {
        const string text = "SELECT a FROM t; SELECT b FROM u\nSELECT\nFROM";

        var matches = QuickFindEngine.FindAll(text, "SELECT*FROM", Wildcards);

        Assert.Equal(["SELECT a FROM", "SELECT b FROM"], matches.Select(m => text.Substring(m.Start, m.Length)));
        Assert.Equal(2, QuickFindEngine.FindAll("Cat cat", "c?t", Wildcards).Count);
        Assert.Single(QuickFindEngine.FindAll("Cat cat", "c?t", Wildcards with { MatchCase = true }));
        Assert.Empty(QuickFindEngine.FindAll("a\nb", "a[!x]b", Wildcards));
    }

    [Theory]
    [InlineData("dbo.[Order]*", QuickFindMode.RegularExpressions)]
    [InlineData("50% off? #1 [x]*", QuickFindMode.Wildcards)]
    [InlineData("a.b(c)", QuickFindMode.Plain)]
    public void P2006_EscapeForMode_FindsTheEditorTextLiterally(string literal, QuickFindMode mode)
    {
        var text = "x " + literal + " y " + literal.ToUpperInvariant();
        var query = QuickFindEngine.EscapeForMode(literal, mode);

        var matches = QuickFindEngine.FindAll(text, query, new QuickFindOptions(MatchCase: true, Mode: mode));

        Assert.Equal([2], matches.Select(m => m.Start));
        Assert.Equal(literal.Length, matches[0].Length);
    }

    [Fact]
    public void P2006_ShellStatus_ShowsAndClearsTheInvalidPatternMessage()
    {
        using var status = new ShellStatus();

        status.ShowFindInvalidPattern("reason");
        Assert.Equal(new ShellStatusMessage(ShellStatusKind.FindInvalidPattern, "reason"), status.Message);

        status.EndFind();
        Assert.Equal(ShellStatusMessage.Ready, status.Message);
    }
}
