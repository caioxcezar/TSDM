using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class ResultTabsTests
{
    [Fact]
    public void QE006_GridSelectWithoutErrors_ShowsResultsAndMessagesWithResultsActive() =>
        Assert.Equal(new ResultTabLayout(ResultTab.Results | ResultTab.Messages, ResultTab.Results),
            ResultTabs.For(ResultDestination.Grid, ResultRunState.Succeeded, 1));

    [Fact]
    public void QE006_GridWithoutResultSet_ShowsOnlyMessagesActive()
    {
        Assert.Equal(new ResultTabLayout(ResultTab.Messages, ResultTab.Messages),
            ResultTabs.For(ResultDestination.Grid, ResultRunState.Succeeded, 0));
        Assert.Equal(new ResultTabLayout(ResultTab.Messages, ResultTab.Messages),
            ResultTabs.For(ResultDestination.Grid, ResultRunState.Failed, 0));
    }

    [Fact]
    public void QE006_GridWhileExecuting_SelectsMessagesAndAddsResultsWithFirstSet()
    {
        Assert.Equal(new ResultTabLayout(ResultTab.Messages, ResultTab.Messages),
            ResultTabs.For(ResultDestination.Grid, ResultRunState.Executing, 0));
        Assert.Equal(new ResultTabLayout(ResultTab.Results | ResultTab.Messages, ResultTab.Messages),
            ResultTabs.For(ResultDestination.Grid, ResultRunState.Executing, 1));
    }

    [Theory]
    [InlineData(ResultRunState.Failed)]
    [InlineData(ResultRunState.Canceled)]
    public void QE006_GridErrorsOrCancelWithResultSets_SelectMessages(ResultRunState state) =>
        Assert.Equal(new ResultTabLayout(ResultTab.Results | ResultTab.Messages, ResultTab.Messages),
            ResultTabs.For(ResultDestination.Grid, state, 2));

    [Theory]
    [InlineData(ResultRunState.Executing, 0)]
    [InlineData(ResultRunState.Succeeded, 1)]
    [InlineData(ResultRunState.Failed, 0)]
    public void QE006_TextMode_ShowsOnlyResults(ResultRunState state, int sets)
    {
        Assert.Equal(new ResultTabLayout(ResultTab.Results, ResultTab.Results),
            ResultTabs.For(ResultDestination.Text, state, sets));
        Assert.Equal(new ResultTabLayout(ResultTab.Results | ResultTab.Messages, ResultTab.Results),
            ResultTabs.For(ResultDestination.Text, state, sets, separateMessages: true));
    }

    [Fact]
    public void QE006_FileMode_ShowsOnlyMessages() =>
        Assert.Equal(new ResultTabLayout(ResultTab.Messages, ResultTab.Messages),
            ResultTabs.For(ResultDestination.File, ResultRunState.Succeeded, 3));
}
