using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class TypingUndoGroupingTests
{
    [Fact]
    public void QE002_WordCharactersTypedInSequenceFormOneStep()
    {
        var grouping = new TypingUndoGrouping();
        Assert.False(grouping.Continues("S", 0, false));
        Assert.True(grouping.Continues("E", 1, false));
        Assert.True(grouping.Continues("@", 2, false));
        Assert.True(grouping.Continues("_1", 3, false));
    }

    [Fact]
    public void QE002_SpacesFormTheirOwnStepAndPunctuationIsAlwaysNew()
    {
        var grouping = new TypingUndoGrouping();
        grouping.Continues("SELECT", 0, false);
        Assert.False(grouping.Continues(" ", 6, false));
        Assert.True(grouping.Continues("\t", 7, false));
        Assert.False(grouping.Continues("x", 8, false));
        Assert.False(grouping.Continues(",", 9, false));
        Assert.False(grouping.Continues(",", 10, false));
        Assert.False(grouping.Continues("\n", 11, false));
    }

    [Fact]
    public void QE002_CaretMoveOrBreakStartsNewStep()
    {
        var grouping = new TypingUndoGrouping();
        grouping.Continues("ab", 0, false);
        Assert.False(grouping.Continues("c", 5, false));
        grouping.Break();
        Assert.False(grouping.Continues("d", 6, false));
    }

    [Fact]
    public void QE002_TypingOverSelectionIsItsOwnStep()
    {
        var grouping = new TypingUndoGrouping();
        grouping.Continues("a", 0, false);
        Assert.False(grouping.Continues("b", 1, true));
        Assert.False(grouping.Continues("c", 2, false));
        Assert.True(grouping.Continues("d", 3, false));
    }
}
