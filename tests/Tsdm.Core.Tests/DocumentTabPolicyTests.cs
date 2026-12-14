using Tsdm.Core;
using Xunit;

namespace Tsdm.Core.Tests;

public class DocumentTabPolicyTests
{
    [Theory]
    [InlineData(0, 0, false, false, 0)]
    [InlineData(0, 0, true, false, 0)]
    [InlineData(3, 0, false, false, 0)]
    [InlineData(3, 0, true, false, 3)]
    [InlineData(4, 2, false, false, 2)]
    [InlineData(4, 2, true, false, 4)]
    [InlineData(4, 2, false, true, 2)]
    [InlineData(4, 2, true, true, 2)]
    [InlineData(2, 5, false, false, 2)]
    public void SH006_GetInsertionIndex_PlacesNewUnpinnedTabsAfterPinnedTabs(
        int existingCount, int pinnedCount, bool insertRight, bool isPinned, int expected)
    {
        Assert.Equal(expected, DocumentTabPolicy.GetInsertionIndex(existingCount, pinnedCount, insertRight, isPinned));
    }

    [Fact]
    public void SH006_GetTargetIndexAfterPinChange_MovesPinnedLeftAndUnpinnedAfterRemainingPinned()
    {
        // [U0, U1, U2] -> pin U2 moves it to index 0
        Assert.Equal(0, DocumentTabPolicy.GetTargetIndexAfterPinChange([false, false, false], 2, targetPinned: true));
        // [P0, U0, U1] -> pin U1 moves it to index 1 (after P0)
        Assert.Equal(1, DocumentTabPolicy.GetTargetIndexAfterPinChange([true, false, false], 2, targetPinned: true));
        // [P0, P1, U0] -> unpin P0 moves it to index 1 (after remaining P1)
        Assert.Equal(1, DocumentTabPolicy.GetTargetIndexAfterPinChange([true, true, false], 0, targetPinned: false));
        // [P0, P1, U0] -> unpin P1 stays at index 1
        Assert.Equal(1, DocumentTabPolicy.GetTargetIndexAfterPinChange([true, true, false], 1, targetPinned: false));
        // Already in desired state -> unchanged
        Assert.Equal(0, DocumentTabPolicy.GetTargetIndexAfterPinChange([true, false], 0, targetPinned: true));
        Assert.Equal(1, DocumentTabPolicy.GetTargetIndexAfterPinChange([true, false], 1, targetPinned: false));
    }

    [Fact]
    public void SH006_GetNormalizedOrder_GroupsPinnedLeftAndPreservesRelativeOrder()
    {
        Assert.Null(DocumentTabPolicy.GetNormalizedOrder([]));
        Assert.Null(DocumentTabPolicy.GetNormalizedOrder([true, true, false, false]));
        Assert.Null(DocumentTabPolicy.GetNormalizedOrder([false, false]));

        var normalized = DocumentTabPolicy.GetNormalizedOrder([false, true, false, true]);
        Assert.NotNull(normalized);
        Assert.Equal([1, 3, 0, 2], normalized);
    }

    [Fact]
    public void SH006_CloseOtherTabsAndCloseTabsToRight_SkipPinnedTabs()
    {
        // [P0, P1, U0, U1]
        bool[] states = [true, true, false, false];
        Assert.Equal([2, 3], DocumentTabPolicy.GetCloseOtherIndices(states, 0));
        Assert.Equal([3], DocumentTabPolicy.GetCloseOtherIndices(states, 2));
        Assert.Equal([2, 3], DocumentTabPolicy.GetCloseToRightIndices(states, 0));
        Assert.Equal([2, 3], DocumentTabPolicy.GetCloseToRightIndices(states, 1));
        Assert.Equal([3], DocumentTabPolicy.GetCloseToRightIndices(states, 2));
        Assert.Empty(DocumentTabPolicy.GetCloseToRightIndices(states, 3));

        // Single tab
        Assert.Empty(DocumentTabPolicy.GetCloseOtherIndices([false], 0));
        Assert.Empty(DocumentTabPolicy.GetCloseToRightIndices([false], 0));

        // [P0, U0]: Close Other Tabs on U0 has no other unpinned tab
        Assert.Empty(DocumentTabPolicy.GetCloseOtherIndices([true, false], 1));
        Assert.Equal([1], DocumentTabPolicy.GetCloseOtherIndices([true, false], 0));
    }

    [Fact]
    public void SH006_CloseAllButPinned_SelectsOnlyUnpinnedTabs()
    {
        Assert.Equal([2, 3], DocumentTabPolicy.GetCloseAllButPinnedIndices([true, true, false, false]));
        Assert.Empty(DocumentTabPolicy.GetCloseAllButPinnedIndices([true, true]));
        Assert.True(DocumentTabPolicy.HasAnyPinned([false, true, false]));
        Assert.False(DocumentTabPolicy.HasAnyPinned([false, false]));
    }

    [Fact]
    public void SH006_FilePathAndContainingFolderHelpers_HandleSavedAndUnsavedPaths()
    {
        Assert.False(DocumentTabPolicy.HasFilePath(null));
        Assert.False(DocumentTabPolicy.HasFilePath("   "));
        Assert.True(DocumentTabPolicy.HasFilePath("/tmp/query.sql"));

        Assert.False(DocumentTabPolicy.TryGetContainingFolder(null, out _));
        Assert.False(DocumentTabPolicy.TryGetContainingFolder("", out _));
        Assert.True(DocumentTabPolicy.TryGetContainingFolder("/tmp/queries/test.sql", out var folder));
        Assert.Equal("/tmp/queries", folder);
    }

    [Fact]
    public void SH003_ContainingFolderLauncher_BuildsShowItemsForExistingFileAndShowFoldersWhenMissing()
    {
        const string path = "/tmp/my queries/a, b's #1.sql";
        var existingCommands = ContainingFolderLauncher.BuildLinuxCommands(path, fileExists: true);
        Assert.Equal(3, existingCommands.Count);
        Assert.Equal("gdbus", existingCommands[0].FileName);
        Assert.Contains("org.freedesktop.FileManager1.ShowItems", existingCommands[0].Arguments);
        var expectedUri = "file:///tmp/my%20queries/a%2C%20b%27s%20%231.sql";
        Assert.Contains($"['{expectedUri}']", existingCommands[0].Arguments);
        Assert.True(existingCommands[0].WaitForExit);

        Assert.Equal("dbus-send", existingCommands[1].FileName);
        Assert.Contains("org.freedesktop.FileManager1.ShowItems", existingCommands[1].Arguments);
        Assert.Contains($"array:string:{expectedUri}", existingCommands[1].Arguments);
        Assert.True(existingCommands[1].WaitForExit);

        Assert.Equal("xdg-open", existingCommands[2].FileName);
        Assert.Equal(["/tmp/my queries"], existingCommands[2].Arguments);
        Assert.False(existingCommands[2].WaitForExit);

        var missingFileCommands = ContainingFolderLauncher.BuildLinuxCommands(path, fileExists: false);
        Assert.Contains("org.freedesktop.FileManager1.ShowFolders", missingFileCommands[0].Arguments);
        Assert.Contains("['file:///tmp/my%20queries']", missingFileCommands[0].Arguments);
        Assert.Equal("xdg-open", missingFileCommands[2].FileName);
        Assert.Equal(["/tmp/my queries"], missingFileCommands[2].Arguments);
    }

    [Fact]
    public void S37_WindowsLauncher_SelectsTheExistingFileInExplorer()
    {
        var commands = ContainingFolderLauncher.BuildWindowsCommands(@"C:\Users\Ana Lúcia\my queries\a, b's #1.sql",
            fileExists: true);

        var explorer = Assert.Single(commands);
        Assert.Equal("explorer.exe", explorer.FileName);
        Assert.Equal(@"/select,""C:\Users\Ana Lúcia\my queries\a, b's #1.sql""", explorer.RawArguments);
        Assert.True(explorer.IgnoreExitCode);
        Assert.False(explorer.WaitForExit);
    }

    [Theory]
    [InlineData(@"C:\Users\Ana Lúcia\my queries\gone.sql", @"""C:\Users\Ana Lúcia\my queries""")]
    [InlineData(@"\\server\share\scripts\gone.sql", @"""\\server\share\scripts""")]
    [InlineData(@"C:\gone.sql", @"C:\")]
    public void S37_WindowsLauncher_OpensTheFolderWhenTheFileIsMissing(string path, string expectedArguments)
    {
        var explorer = Assert.Single(ContainingFolderLauncher.BuildWindowsCommands(path, fileExists: false));

        Assert.Equal("explorer.exe", explorer.FileName);
        Assert.Equal(expectedArguments, explorer.RawArguments);
        Assert.True(explorer.IgnoreExitCode);
    }

    [Fact]
    public void S37_PlatformChoosesExplorerOnWindowsAndFileManager1Elsewhere()
    {
        Assert.Equal("explorer.exe",
            Assert.Single(ContainingFolderLauncher.BuildCommands(windows: true, @"C:\q\a.sql", fileExists: true)).FileName);

        var linux = ContainingFolderLauncher.BuildCommands(windows: false, "/tmp/q/a.sql", fileExists: true);
        Assert.Equal(["gdbus", "dbus-send", "xdg-open"], linux.Select(command => command.FileName));
        Assert.All(linux, command => Assert.Null(command.RawArguments));
        Assert.All(linux, command => Assert.False(command.IgnoreExitCode));
    }

    [Fact]
    public async Task SH003_ContainingFolderLauncher_FallsBackUntilFirstCommandSucceeds()
    {
        var commands = ContainingFolderLauncher.BuildLinuxCommands("/tmp/folder/test.sql", fileExists: true);
        var attempted = new List<string>();

        var launched = await ContainingFolderLauncher.LaunchAsync(commands, (spec, _) =>
        {
            attempted.Add(spec.FileName);
            return Task.FromResult(spec.FileName == "xdg-open");
        }, TestContext.Current.CancellationToken);

        Assert.True(launched);
        Assert.Equal(["gdbus", "dbus-send", "xdg-open"], attempted);

        attempted.Clear();
        var primarySucceeded = await ContainingFolderLauncher.LaunchAsync(commands, (spec, _) =>
        {
            attempted.Add(spec.FileName);
            return Task.FromResult(spec.FileName == "gdbus");
        }, TestContext.Current.CancellationToken);
        Assert.True(primarySucceeded);
        Assert.Equal(["gdbus"], attempted);

        var allFailed = await ContainingFolderLauncher.LaunchAsync(commands, (_, _) => Task.FromResult(false),
            TestContext.Current.CancellationToken);
        Assert.False(allFailed);
    }
}
