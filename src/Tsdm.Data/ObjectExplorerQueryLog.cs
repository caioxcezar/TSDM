using System.Diagnostics;
using Microsoft.Data.SqlClient;
using Tsdm.Core;

namespace Tsdm.Data;

/// <summary>Traces an Object Explorer tree query through the existing Output Window channel.</summary>
internal static class ObjectExplorerQueryLog
{
    public static async Task<T> RunAsync<T>(
        OutputLogStore? outputLog,
        string? nodePath,
        SqlCommand command,
        Func<Task<T>> execute,
        CancellationToken cancellationToken)
    {
        const string channel = OutputChannelIds.ObjectExplorer;
        if (outputLog == null || nodePath == null || !outputLog.IsChannelEnabled(channel) ||
            !outputLog.WriteLine(channel, Localizer.CoreText("ObjectExplorerQueryLogBegin",
                DateTimeOffset.UtcNow, nodePath, command.CommandText)))
        {
            return await execute().ConfigureAwait(false);
        }

        var started = Stopwatch.GetTimestamp();
        var outcome = "ObjectExplorerQueryLogCompleted";
        var level = OutputLogLevelOption.Information;
        try
        {
            return await execute().ConfigureAwait(false);
        }
        catch (Exception error) when (error is OperationCanceledException ||
            (error is SqlException && cancellationToken.IsCancellationRequested))
        {
            outcome = "ObjectExplorerQueryLogCanceled";
            throw;
        }
        catch
        {
            outcome = "ObjectExplorerQueryLogFailed";
            level = OutputLogLevelOption.Error;
            throw;
        }
        finally
        {
            outputLog.WriteLine(channel, Localizer.CoreText(outcome,
                DateTimeOffset.UtcNow, nodePath, Stopwatch.GetElapsedTime(started).TotalMilliseconds), level);
        }
    }
}
