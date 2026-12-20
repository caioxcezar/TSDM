using System.Diagnostics;

namespace Tsdm.Data;

/// <summary>Runs SQLCMD <c>!!</c> commands on the client (P2-008 §7.3, §10): <c>/bin/sh -c</c> on
/// Linux and macOS, the command processor on Windows.</summary>
public static class SqlCmdShellRunner
{
    /// <summary>The shell named in the first-use notice.</summary>
    public static string ShellPath => OperatingSystem.IsWindows()
        ? Environment.GetEnvironmentVariable("ComSpec") ?? "cmd.exe"
        : "/bin/sh";

    /// <summary>Runs <paramref name="command"/> and returns its standard output and error lines and
    /// its exit code. Canceling kills the process tree.</summary>
    public static async Task<SqlCmdShellResult> RunAsync(string command, string? workingDirectory,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(command);
        var start = new ProcessStartInfo(ShellPath)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        if (OperatingSystem.IsWindows())
        {
            start.ArgumentList.Add("/c");
            start.ArgumentList.Add(command);
        }
        else
        {
            start.ArgumentList.Add("-c");
            start.ArgumentList.Add(command);
        }
        if (!string.IsNullOrEmpty(workingDirectory) && Directory.Exists(workingDirectory))
            start.WorkingDirectory = workingDirectory;

        using var process = Process.Start(start) ?? throw new InvalidOperationException(command);
        // The editor cannot answer prompts (P2-008 §7.4).
        process.StandardInput.Close();
        var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var error = process.StandardError.ReadToEndAsync(cancellationToken);
        try
        {
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
                // Already exited.
            }
            throw;
        }
        return new SqlCmdShellResult(process.ExitCode, Lines(await output.ConfigureAwait(false)),
            Lines(await error.ConfigureAwait(false)));
    }

    private static IReadOnlyList<string> Lines(string text)
    {
        var lines = text.ReplaceLineEndings("\n").Split('\n').ToList();
        if (lines.Count > 0 && lines[^1].Length == 0)
            lines.RemoveAt(lines.Count - 1);
        return lines;
    }
}

public sealed record SqlCmdShellResult(int ExitCode, IReadOnlyList<string> Output, IReadOnlyList<string> Error);
