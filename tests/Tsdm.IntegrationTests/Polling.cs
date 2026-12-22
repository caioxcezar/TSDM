using System.Diagnostics;

namespace Tsdm.IntegrationTests;

/// <summary>Repeats a read whose result the server publishes some time after the statement that caused it returns.</summary>
internal static class Polling
{
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(100);

    /// <summary>Returns the first result that is ready, or the last one read once <see cref="Timeout"/> has passed, so
    /// the caller's assertions still decide the outcome and report what the server returned.</summary>
    public static async Task<T> ReadUntilAsync<T>(Func<Task<T>> read, Func<T, bool> ready, CancellationToken ct)
    {
        var timer = Stopwatch.StartNew();
        while (true)
        {
            var result = await read();
            if (ready(result) || timer.Elapsed >= Timeout)
                return result;
            await Task.Delay(Interval, ct);
        }
    }
}
