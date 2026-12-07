using System.ComponentModel;
using System.Diagnostics;
using Tsdm.Core;

namespace Tsdm.App;

/// <summary>Executes desktop file-manager launches via freedesktop FileManager1 with
/// <c>xdg-open</c> fallback, or Explorer on Windows (SH-003 §10, SH-006 §6).</summary>
internal static class ContainingFolderHost
{
    public static Task<bool> OpenAsync(string filePath, CancellationToken cancellationToken = default)
    {
        var fullPath = Path.GetFullPath(filePath.Trim());
        var fileExists = File.Exists(fullPath);
        var commands = ContainingFolderLauncher.BuildCommands(OperatingSystem.IsWindows(), fullPath, fileExists);
        return ContainingFolderLauncher.LaunchAsync(commands, RunCommandAsync, cancellationToken);
    }

    private static async Task<bool> RunCommandAsync(ProcessLaunchSpec spec, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo(spec.FileName)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        if (spec.RawArguments != null)
            start.Arguments = spec.RawArguments;
        else
        {
            foreach (var argument in spec.Arguments)
                start.ArgumentList.Add(argument);
        }

        try
        {
            using var process = Process.Start(start);
            if (process == null)
                return false;

            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(TimeSpan.FromSeconds(spec.WaitForExit ? 3 : 2));
            try
            {
                await process.WaitForExitAsync(deadline.Token).ConfigureAwait(false);
                return spec.IgnoreExitCode || process.ExitCode == 0;
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                if (!spec.WaitForExit)
                    return true;
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (Exception ex) when (ex is InvalidOperationException or Win32Exception)
                {
                }
                return false;
            }
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            return false;
        }
    }
}
