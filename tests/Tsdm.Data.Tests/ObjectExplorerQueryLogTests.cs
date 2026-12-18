using Microsoft.Data.SqlClient;
using Tsdm.Core;
using Tsdm.Data;
using Xunit;

namespace Tsdm.Data.Tests;

public sealed class ObjectExplorerQueryLogTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task O46_UnsuccessfulQueryLogsItsOutcomeAndPreservesTheException(bool canceled)
    {
        var output = new OutputLogStore();
        using var command = new SqlCommand("SELECT name FROM sys.databases;");
        Exception expected = canceled ? new OperationCanceledException() : new InvalidOperationException();
        var actual = await Record.ExceptionAsync(() => ObjectExplorerQueryLog.RunAsync(
            output, "server / Databases", command, () => Task.FromException<int>(expected),
            TestContext.Current.CancellationToken));

        Assert.Same(expected, actual);
        var entries = output.GetEntries(OutputChannelIds.ObjectExplorer);
        Assert.Equal(2, entries.Count);
        Assert.Contains("Begin server / Databases", entries[0].Text, StringComparison.Ordinal);
        Assert.Contains(canceled ? "Canceled server / Databases" : "Failed server / Databases",
            entries[1].Text, StringComparison.Ordinal);
        Assert.Equal(!canceled, entries[1].IsError);
    }
}
