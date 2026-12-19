using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class QuickFindEngineTests
{
    [Fact]
    public void P2006_MatchCase_ChangesTheMatchesFound()
    {
        const string text = "Select name FROM select_list; SELECT 1";

        var ignoreCase = QuickFindEngine.FindAll(text, "select", new QuickFindOptions());
        var matchCase = QuickFindEngine.FindAll(text, "select", new QuickFindOptions(MatchCase: true));

        Assert.Equal([0, 17, 30], ignoreCase.Select(m => m.Start));
        Assert.Equal([17], matchCase.Select(m => m.Start));
    }

    [Fact]
    public void P2006_WholeWord_SkipsMatchesInsideLongerWords()
    {
        const string text = "id, order_id, [id], @id, idx, 2id";

        var any = QuickFindEngine.FindAll(text, "id", new QuickFindOptions());
        var whole = QuickFindEngine.FindAll(text, "id", new QuickFindOptions(WholeWord: true));

        Assert.Equal(6, any.Count);
        Assert.Equal([0, text.IndexOf("[id]", StringComparison.Ordinal) + 1, text.IndexOf("@id", StringComparison.Ordinal) + 1],
            whole.Select(m => m.Start));
    }

    [Fact]
    public void P2006_FindNext_MovesForwardAndWrapsAroundTheDocument()
    {
        const string text = "a x a x a";

        var first = QuickFindEngine.FindNext(text, "a", new QuickFindOptions(), from: 1);
        Assert.Equal((true, 4, false), (first.Found, first.Start, first.Wrapped));

        var wrapped = QuickFindEngine.FindNext(text, "a", new QuickFindOptions(), from: 9);
        Assert.Equal((true, 0, true), (wrapped.Found, wrapped.Start, wrapped.Wrapped));

        var previous = QuickFindEngine.FindNext(text, "a", new QuickFindOptions(), from: 4, forward: false);
        Assert.Equal((true, 0, false), (previous.Found, previous.Start, previous.Wrapped));

        var previousWrapped = QuickFindEngine.FindNext(text, "a", new QuickFindOptions(), from: 0, forward: false);
        Assert.Equal((true, 8, true), (previousWrapped.Found, previousWrapped.Start, previousWrapped.Wrapped));

        Assert.False(QuickFindEngine.FindNext(text, "zz", new QuickFindOptions(), 0).Found);
        Assert.False(QuickFindEngine.FindNext(text, string.Empty, new QuickFindOptions(), 0).Found);
    }

    [Fact]
    public void P2006_SelectionScope_LimitsMatchesAndWrapsInsideTheScope()
    {
        const string text = "foo\nfoo\nfoo\nfoo";
        var scope = new SearchTextRange(4, 7); // second and third lines

        Assert.Equal([4, 8], QuickFindEngine.FindAll(text, "foo", new QuickFindOptions(), scope).Select(m => m.Start));
        var wrapped = QuickFindEngine.FindNext(text, "foo", new QuickFindOptions(), from: 9, scope: scope);
        Assert.Equal((4, true), (wrapped.Start, wrapped.Wrapped));
        // A match that crosses the scope end is outside it.
        Assert.Empty(QuickFindEngine.FindAll(text, "foo", new QuickFindOptions(), new SearchTextRange(4, 2)));
    }

    [Fact]
    public void P2006_ReplaceAll_PlansEditsAgainstTheOriginalTextAndHonorsScope()
    {
        const string text = "ab ab ab";

        var all = QuickFindEngine.PlanReplaceAll(text, "AB", "xyz", new QuickFindOptions());
        Assert.Equal(3, all.Count);
        Assert.Equal("xyz xyz xyz", QuickFindEngine.Apply(text, all));

        var scoped = QuickFindEngine.PlanReplaceAll(text, "ab", "", new QuickFindOptions(), new SearchTextRange(3, 5));
        Assert.Equal("ab  ", QuickFindEngine.Apply(text, scoped));

        Assert.Empty(QuickFindEngine.PlanReplaceAll(text, "AB", "x", new QuickFindOptions(MatchCase: true)));
    }

    [Fact]
    public void P2006_ReplaceAll_DoesNotRematchItsOwnReplacement()
    {
        var edits = QuickFindEngine.PlanReplaceAll("aaa", "a", "aa", new QuickFindOptions());
        Assert.Equal("aaaaaa", QuickFindEngine.Apply("aaa", edits));
    }

    [Fact]
    public void P2006_IsMatchAt_ChecksCaseWholeWordAndScope()
    {
        const string text = "Name names name";

        Assert.True(QuickFindEngine.IsMatchAt(text, "name", new QuickFindOptions(), 0, 4));
        Assert.False(QuickFindEngine.IsMatchAt(text, "name", new QuickFindOptions(MatchCase: true), 0, 4));
        Assert.False(QuickFindEngine.IsMatchAt(text, "name", new QuickFindOptions(WholeWord: true), 5, 4));
        Assert.False(QuickFindEngine.IsMatchAt(text, "name", new QuickFindOptions(), 11, 4, new SearchTextRange(0, 10)));
        Assert.False(QuickFindEngine.IsMatchAt(text, "name", new QuickFindOptions(), 0, 3));
    }

    [Fact]
    public void P2006_SuggestFindText_UsesSingleLineSelectionOrTheWordAtTheCaret()
    {
        const string text = "SELECT order_id\nFROM dbo.Orders";

        Assert.Equal("order_id", QuickFindEngine.SuggestFindText(text, 7, 8, 15));
        Assert.Equal("ord", QuickFindEngine.SuggestFindText(text, 7, 3, 10));
        Assert.Null(QuickFindEngine.SuggestFindText(text, 7, 15, 22));
        Assert.Equal("Orders", QuickFindEngine.SuggestFindText(text, 0, 0, text.Length));
        Assert.Equal("order_id", QuickFindEngine.SuggestFindText(text, 0, 0, 10));
        Assert.Null(QuickFindEngine.SuggestFindText("a  b", 0, 0, 2));
        Assert.True(QuickFindEngine.IsMultiLineSelection(text, 7, 15));
        Assert.False(QuickFindEngine.IsMultiLineSelection(text, 7, 3));
    }

    [Fact]
    public void P2006_History_KeepsTwentyMostRecentEntriesWithoutDuplicates()
    {
        var history = new List<string>();
        for (var i = 0; i < 25; i++)
            QuickFindEngine.Remember(history, $"term{i}");
        QuickFindEngine.Remember(history, "term10");
        QuickFindEngine.Remember(history, string.Empty);

        Assert.Equal(QuickFindDefaults.HistoryLength, history.Count);
        Assert.Equal("term10", history[0]);
        Assert.Equal("term24", history[1]);
        Assert.Single(history, entry => entry == "term10");
        Assert.DoesNotContain("term4", history);
    }

    [Fact]
    public void P2006_ShellStatus_ReportsReplaceCountAndClearsFindMessages()
    {
        using var status = new ShellStatus();

        status.ShowFindReplaced(3);
        Assert.Equal(new ShellStatusMessage(ShellStatusKind.FindReplaced, Count: 3), status.Message);

        status.ShowFindNotFound("zz");
        Assert.Equal(new ShellStatusMessage(ShellStatusKind.FindNotFound, "zz"), status.Message);

        status.EndFind();
        Assert.Equal(ShellStatusMessage.Ready, status.Message);
    }
}
