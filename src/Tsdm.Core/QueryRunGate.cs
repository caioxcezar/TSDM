namespace Tsdm.Core;

/// <summary>Ties execution output to one query document (QE-001 §7). Output from a run is
/// accepted only while that run is current and the document is open, so callbacks queued
/// before a cancel, a newer run, or closing the tab are dropped. Use from the UI thread.</summary>
public sealed class QueryRunGate
{
    private long _current;
    private long _issued;

    public bool IsClosed { get; private set; }

    /// <summary>Starts a run and supersedes any earlier one.</summary>
    public long Begin()
    {
        ObjectDisposedException.ThrowIf(IsClosed, this);
        return _current = ++_issued;
    }

    /// <summary>Stops accepting output for the current run.</summary>
    public void Cancel() => _current = 0;

    /// <summary>Stops accepting output permanently.</summary>
    public void Close()
    {
        IsClosed = true;
        _current = 0;
    }

    public bool Accepts(long run) => run != 0 && run == _current;
}
