using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class ClientStatisticsHistoryTests
{
    [Fact]
    public void QE006_ClientStatisticsKeepsOnlyTheTenMostRecentTrialsAndRestartsNumberingAfterReset()
    {
        var history = new ClientStatisticsHistory();
        for (int run = 1; run <= 12; run++)
            history.Record(new ClientStatistics { SelectRows = run });

        var expected = Enumerable.Range(3, 10).Reverse();
        Assert.Equal(expected, history.Trials.Select(trial => trial.Number));
        Assert.Equal(expected.Select(number => (long)number), history.Trials.Select(trial => trial.Statistics.SelectRows));
        history.Reset();
        Assert.Empty(history.Trials);
        history.Record(new ClientStatistics { SelectRows = 5 });
        Assert.Equal(1, Assert.Single(history.Trials).Number);
    }
}
