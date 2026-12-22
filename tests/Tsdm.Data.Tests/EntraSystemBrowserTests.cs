using System.ComponentModel;
using System.Diagnostics;
using Tsdm.Data;
using Xunit;

namespace Tsdm.Data.Tests;

public class EntraSystemBrowserTests
{
    private static readonly Uri Authorization =
        new("https://login.microsoftonline.com/example/oauth2/v2.0/authorize?state=expected&scope=a%20b");

    [Fact]
    public async Task DLG001_WindowsOpensTheUrlThroughTheShell_AndAcceptsARunningBrowser()
    {
        ProcessStartInfo? started = null;
        Assert.True(await OpenAsync(windows: true, start =>
        {
            started = start;
            return null;
        }));
        Assert.NotNull(started);
        Assert.True(started.UseShellExecute);
        Assert.Equal(Authorization.AbsoluteUri, started.FileName);
        Assert.Empty(started.ArgumentList);
        Assert.Empty(started.Arguments);
    }

    [Fact]
    public async Task DLG001_WindowsIgnoresTheExitCodeOfTheLaunchedProcess() =>
        Assert.True(await OpenAsync(windows: true, _ => StartExiting(3)));

    [Theory]
    [InlineData(0, true)]
    [InlineData(3, false)]
    public async Task DLG001_LinuxRunsXdgOpen_AndDetectsAnEarlyFailure(int exitCode, bool opened)
    {
        ProcessStartInfo? started = null;
        Assert.Equal(opened, await OpenAsync(windows: false, start =>
        {
            started = start;
            return StartExiting(exitCode);
        }));
        Assert.NotNull(started);
        Assert.False(started.UseShellExecute);
        Assert.Equal("xdg-open", started.FileName);
        Assert.Equal([Authorization.AbsoluteUri], started.ArgumentList);
    }

    [Fact]
    public async Task DLG001_LinuxTreatsAMissingProcessAsAFailedLaunch() =>
        Assert.False(await OpenAsync(windows: false, _ => null));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DLG001_LaunchErrorFallsBackToTheDeviceCode(bool windows) =>
        Assert.False(await OpenAsync(windows, _ => throw new Win32Exception()));

    private static Task<bool> OpenAsync(bool windows, Func<ProcessStartInfo, Process?> startProcess) =>
        EntraSignIn.OpenSystemBrowserAsync(Authorization, windows, startProcess, TestContext.Current.CancellationToken);

    // Stands in for the launcher, so no test opens a browser.
    private static Process? StartExiting(int exitCode)
    {
        var start = OperatingSystem.IsWindows()
            ? new ProcessStartInfo("cmd.exe", $"/d /c exit {exitCode}")
            : new ProcessStartInfo("/bin/sh", $"-c \"exit {exitCode}\"");
        start.UseShellExecute = false;
        start.CreateNoWindow = true;
        return Process.Start(start);
    }
}
