using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class QueryRunGateTests
{
    [Fact]
    public void QE001_NewerRunSupersedesEarlierOutput()
    {
        var gate = new QueryRunGate();
        var first = gate.Begin();
        Assert.True(gate.Accepts(first));
        var second = gate.Begin();
        Assert.False(gate.Accepts(first));
        Assert.True(gate.Accepts(second));
    }

    [Fact]
    public void QE001_CancelDropsOutputOfCurrentRun()
    {
        var gate = new QueryRunGate();
        var run = gate.Begin();
        gate.Cancel();
        Assert.False(gate.Accepts(run));
        Assert.True(gate.Accepts(gate.Begin()));
    }

    [Fact]
    public void QE001_ClosedDocumentAcceptsNoOutputAndStartsNoRun()
    {
        var gate = new QueryRunGate();
        var run = gate.Begin();
        gate.Close();
        Assert.True(gate.IsClosed);
        Assert.False(gate.Accepts(run));
        Assert.False(gate.Accepts(0));
        Assert.Throws<ObjectDisposedException>(() => gate.Begin());
    }
}
