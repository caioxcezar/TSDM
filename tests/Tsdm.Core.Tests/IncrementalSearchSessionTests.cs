using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class IncrementalSearchSessionTests
{
    [Fact]
    public void QE002_IncrementalSearch_ForwardTypesHighlightsDownwardAndWraps()
    {
        const string text = "SELECT OrderId FROM dbo.Orders WHERE OrderDate > '2026-01-01';";
        var session = new IncrementalSearchSession();

        var started = session.Start(originOffset: 15); // at "FROM"
        Assert.True(started.IsActive);
        Assert.Equal(string.Empty, started.Query);
        Assert.True(started.Found);
        Assert.Equal(15, started.CaretOffset);

        // Typing 'o' matches 'O' in "FROM" (index 17) because default MatchCase is false.
        var step1 = session.AppendText("o", text);
        Assert.True(step1.Found);
        Assert.Equal("o", step1.Query);
        Assert.Equal(17, step1.MatchStart);
        Assert.Equal(1, step1.MatchLength);

        // Typing 'r' -> "or" moves downward to "Orders" (index 24).
        var step2 = session.AppendText("r", text);
        Assert.True(step2.Found);
        Assert.Equal("or", step2.Query);
        Assert.Equal(24, step2.MatchStart);
        Assert.Equal(2, step2.MatchLength);

        // Extending to "orderd" advances to "OrderDate" (index 37).
        var step3 = session.AppendText("derd", text);
        Assert.True(step3.Found);
        Assert.Equal("orderd", step3.Query);
        Assert.Equal(37, step3.MatchStart);
        Assert.Equal(6, step3.MatchLength);

        // Wrapping around: starting near the end finds "SELECT" at offset 0.
        session.Start(originOffset: 40);
        var wrapped = session.AppendText("sel", text);
        Assert.True(wrapped.Found);
        Assert.Equal(0, wrapped.MatchStart);
        Assert.Equal(3, wrapped.MatchLength);
    }

    [Fact]
    public void QE002_IncrementalSearch_FindNextCyclesForwardAndWrapsAround()
    {
        const string text = "alpha beta alpha gamma alpha";
        var session = new IncrementalSearchSession();
        session.Start(0);

        var first = session.AppendText("alpha", text);
        Assert.Equal(0, first.MatchStart);

        var second = session.FindNext(IncrementalSearchDirection.Forward, text);
        Assert.True(second.Found);
        Assert.Equal(11, second.MatchStart);

        var third = session.FindNext(IncrementalSearchDirection.Forward, text);
        Assert.True(third.Found);
        Assert.Equal(23, third.MatchStart);

        var wrapped = session.FindNext(IncrementalSearchDirection.Forward, text);
        Assert.True(wrapped.Found);
        Assert.Equal(0, wrapped.MatchStart);
    }

    [Fact]
    public void QE002_IncrementalSearch_ReverseSearchesUpwardAndWrapsToBottom()
    {
        const string text = "alpha beta alpha gamma alpha";
        var session = new IncrementalSearchSession();
        session.Start(originOffset: text.Length, IncrementalSearchDirection.Reverse);

        var first = session.AppendText("alpha", text);
        Assert.True(first.Found);
        Assert.Equal(IncrementalSearchDirection.Reverse, first.Direction);
        Assert.Equal(23, first.MatchStart);

        var second = session.FindNext(IncrementalSearchDirection.Reverse, text);
        Assert.True(second.Found);
        Assert.Equal(11, second.MatchStart);

        var third = session.FindNext(IncrementalSearchDirection.Reverse, text);
        Assert.True(third.Found);
        Assert.Equal(0, third.MatchStart);

        var wrapped = session.FindNext(IncrementalSearchDirection.Reverse, text);
        Assert.True(wrapped.Found);
        Assert.Equal(23, wrapped.MatchStart);

        // Reverse starting at offset 0 wraps directly to the bottom occurrence.
        session.Start(originOffset: 0, IncrementalSearchDirection.Reverse);
        var fromTop = session.AppendText("alpha", text);
        Assert.True(fromTop.Found);
        Assert.Equal(23, fromTop.MatchStart);
    }

    [Fact]
    public void QE002_IncrementalSearch_BackspaceShortensRestoresMatchAndReturnsToOrigin()
    {
        const string text = "SELECT OrderId FROM Orders";
        var session = new IncrementalSearchSession();
        session.Start(originOffset: 0);

        session.AppendText("O", text);
        var ord = session.AppendText("rd", text);
        Assert.True(ord.Found);
        Assert.Equal(7, ord.MatchStart);

        // Typing a non-matching character reports not found while keeping prior match coordinates.
        var miss = session.AppendText("z", text);
        Assert.False(miss.Found);
        Assert.Equal("Ordz", miss.Query);
        Assert.Equal(7, miss.MatchStart);

        // Backspace restores the previous found match.
        var back1 = session.Backspace(text);
        Assert.True(back1.Found);
        Assert.Equal("Ord", back1.Query);
        Assert.Equal(7, back1.MatchStart);

        // Advancing with Ctrl+I then pressing Backspace shortens the query by one character.
        var secondOrd = session.FindNext(IncrementalSearchDirection.Forward, text);
        Assert.Equal(20, secondOrd.MatchStart);
        var back2 = session.Backspace(text);
        Assert.Equal("Or", back2.Query);
        Assert.True(back2.Found);

        // Backspacing all the way clears query and returns to origin.
        session.Backspace(text);
        var empty = session.Backspace(text);
        Assert.Equal(string.Empty, empty.Query);
        Assert.True(empty.Found);
        Assert.Equal(0, empty.CaretOffset);
        Assert.Equal(0, empty.MatchLength);
    }

    [Fact]
    public void QE002_IncrementalSearch_SkipsHiddenTextRangesInBothDirections()
    {
        const string text = "BEGIN SELECT HiddenOne; END SELECT VisibleTwo; SELECT HiddenThree;";
        var hidden = new SearchTextRange[]
        {
            new(text.IndexOf("SELECT HiddenOne", StringComparison.Ordinal), "SELECT HiddenOne".Length),
            new(text.IndexOf("SELECT HiddenThree", StringComparison.Ordinal), "SELECT HiddenThree".Length)
        };
        var visibleOffset = text.IndexOf("SELECT VisibleTwo", StringComparison.Ordinal);

        var session = new IncrementalSearchSession();
        session.Start(originOffset: 0, IncrementalSearchDirection.Forward);
        var forwardMatch = session.AppendText("SELECT", text, hidden);
        Assert.True(forwardMatch.Found);
        Assert.Equal(visibleOffset, forwardMatch.MatchStart);

        // Reverse search from end also skips HiddenThree and lands on VisibleTwo.
        session.Start(originOffset: text.Length, IncrementalSearchDirection.Reverse);
        var reverseMatch = session.AppendText("SELECT", text, hidden);
        Assert.True(reverseMatch.Found);
        Assert.Equal(visibleOffset, reverseMatch.MatchStart);

        // Searching for text that only exists in hidden ranges reports not found.
        session.Start(originOffset: 0, IncrementalSearchDirection.Forward);
        var onlyHidden = session.AppendText("HiddenOne", text, hidden);
        Assert.False(onlyHidden.Found);
    }

    [Fact]
    public void QE002_IncrementalSearch_UsesLastSearchMatchCaseAndRecallsLastQuery()
    {
        const string text = "SELECT Orders FROM dbo.orders";
        var shared = new SearchSessionState { MatchCase = true };
        var session = new IncrementalSearchSession(shared);

        session.Start(0);
        var lower = session.AppendText("orders", text);
        Assert.True(lower.Found);
        Assert.Equal(text.IndexOf("orders", StringComparison.Ordinal), lower.MatchStart);

        var miss = session.Start(0);
        Assert.True(miss.Found);
        var noUpper = session.AppendText("ORDERS", text);
        Assert.False(noUpper.Found);

        // Turning MatchCase off makes the next incremental search case-insensitive.
        shared.MatchCase = false;
        session.Start(0);
        var insensitive = session.AppendText("ORDERS", text);
        Assert.True(insensitive.Found);
        Assert.Equal(text.IndexOf("Orders", StringComparison.Ordinal), insensitive.MatchStart);
        session.End();
        Assert.False(session.IsActive);

        // Starting fresh and pressing Ctrl+I immediately recalls LastSearchText ("ORDERS").
        session.Start(originOffset: 10);
        var recalled = session.FindNext(IncrementalSearchDirection.Forward, text);
        Assert.True(recalled.Found);
        Assert.Equal("ORDERS", recalled.Query);
        Assert.Equal(text.IndexOf("orders", StringComparison.Ordinal), recalled.MatchStart);

        // Backspace shortens recalled query cleanly even though intermediate characters were not typed.
        var shortened = session.Backspace(text);
        Assert.True(shortened.Found);
        Assert.Equal("ORDER", shortened.Query);
        session.End();

        // Next recall remembers the backspaced query ("ORDER"), not the earlier typo/longer string.
        session.Start(originOffset: 0);
        var recalledAfterBackspace = session.FindNext(IncrementalSearchDirection.Forward, text);
        Assert.True(recalledAfterBackspace.Found);
        Assert.Equal("ORDER", recalledAfterBackspace.Query);
    }
}
