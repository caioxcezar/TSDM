namespace Tsdm.Core;

/// <summary>Pure ordering, close-target, and file-path rules for document tabs (SH-006 §5, §6).</summary>
public static class DocumentTabPolicy
{
    /// <summary>Computes the insertion index for a document tab, keeping pinned tabs to the left of unpinned ones.</summary>
    public static int GetInsertionIndex(int existingCount, int pinnedCount, bool insertNewTabsToRight, bool isPinned = false)
    {
        var count = Math.Max(0, existingCount);
        var pinned = Math.Clamp(pinnedCount, 0, count);
        if (isPinned)
            return pinned;
        return insertNewTabsToRight ? count : pinned;
    }

    /// <summary>Computes the target index for the tab at <paramref name="index"/> after changing its pin state to
    /// <paramref name="targetPinned"/>. Pinned tabs move to the right end of the pinned block; unpinned tabs move to
    /// the left end of the unpinned block.</summary>
    public static int GetTargetIndexAfterPinChange(IReadOnlyList<bool> pinnedStates, int index, bool targetPinned)
    {
        ArgumentNullException.ThrowIfNull(pinnedStates);
        if ((uint)index >= (uint)pinnedStates.Count)
            throw new ArgumentOutOfRangeException(nameof(index));
        if (pinnedStates[index] == targetPinned)
            return index;

        var otherPinnedCount = 0;
        for (var i = 0; i < pinnedStates.Count; i++)
        {
            if (i != index && pinnedStates[i])
                otherPinnedCount++;
        }

        return otherPinnedCount;
    }

    /// <summary>Returns the index permutation needed to place all pinned tabs before all unpinned tabs while
    /// preserving relative order within each group, or <see langword="null"/> when already normalized.</summary>
    public static int[]? GetNormalizedOrder(IReadOnlyList<bool> pinnedStates)
    {
        ArgumentNullException.ThrowIfNull(pinnedStates);
        var seenUnpinned = false;
        var needsReorder = false;
        for (var i = 0; i < pinnedStates.Count; i++)
        {
            if (pinnedStates[i])
            {
                if (seenUnpinned)
                {
                    needsReorder = true;
                    break;
                }
            }
            else
            {
                seenUnpinned = true;
            }
        }

        if (!needsReorder)
            return null;

        var order = new int[pinnedStates.Count];
        var next = 0;
        for (var i = 0; i < pinnedStates.Count; i++)
        {
            if (pinnedStates[i])
                order[next++] = i;
        }
        for (var i = 0; i < pinnedStates.Count; i++)
        {
            if (!pinnedStates[i])
                order[next++] = i;
        }
        return order;
    }

    /// <summary>Returns indices of other unpinned tabs in the group for "Close Other Tabs".</summary>
    public static int[] GetCloseOtherIndices(IReadOnlyList<bool> pinnedStates, int targetIndex)
    {
        ArgumentNullException.ThrowIfNull(pinnedStates);
        if ((uint)targetIndex >= (uint)pinnedStates.Count)
            return [];

        var result = new List<int>(pinnedStates.Count);
        for (var i = 0; i < pinnedStates.Count; i++)
        {
            if (i != targetIndex && !pinnedStates[i])
                result.Add(i);
        }
        return [.. result];
    }

    /// <summary>Returns indices of unpinned tabs to the right of <paramref name="targetIndex"/> for
    /// "Close Tabs to the Right".</summary>
    public static int[] GetCloseToRightIndices(IReadOnlyList<bool> pinnedStates, int targetIndex)
    {
        ArgumentNullException.ThrowIfNull(pinnedStates);
        if (targetIndex < 0 || targetIndex + 1 >= pinnedStates.Count)
            return [];

        var result = new List<int>(pinnedStates.Count - targetIndex - 1);
        for (var i = targetIndex + 1; i < pinnedStates.Count; i++)
        {
            if (!pinnedStates[i])
                result.Add(i);
        }
        return [.. result];
    }

    /// <summary>Returns indices of all unpinned tabs in the group for "Close All But Pinned" (SH-006 §5).</summary>
    public static int[] GetCloseAllButPinnedIndices(IReadOnlyList<bool> pinnedStates)
    {
        ArgumentNullException.ThrowIfNull(pinnedStates);
        var result = new List<int>(pinnedStates.Count);
        for (var i = 0; i < pinnedStates.Count; i++)
        {
            if (!pinnedStates[i])
                result.Add(i);
        }
        return [.. result];
    }

    /// <summary>True when at least one tab in the group is pinned.</summary>
    public static bool HasAnyPinned(IReadOnlyList<bool> pinnedStates)
    {
        ArgumentNullException.ThrowIfNull(pinnedStates);
        for (var i = 0; i < pinnedStates.Count; i++)
        {
            if (pinnedStates[i])
                return true;
        }
        return false;
    }

    /// <summary>True when a document has a persisted file path, enabling path-based actions (SH-006 §6).</summary>
    public static bool HasFilePath(string? filePath) => !string.IsNullOrWhiteSpace(filePath);

    /// <summary>Resolves the containing directory for a document file path.</summary>
    public static bool TryGetContainingFolder(string? filePath, out string folderPath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            folderPath = string.Empty;
            return false;
        }

        try
        {
            var fullPath = Path.GetFullPath(filePath.Trim());
            var directory = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(directory))
            {
                folderPath = directory;
                return true;
            }
            if (Path.IsPathRooted(fullPath))
            {
                folderPath = fullPath;
                return true;
            }
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
        }

        folderPath = string.Empty;
        return false;
    }
}

/// <summary>Process invocation specification for desktop file-manager launch attempts.
/// <paramref name="RawArguments"/>, when set, is passed verbatim instead of <paramref name="Arguments"/>
/// for programs that parse their own command line (Windows Explorer). <paramref name="IgnoreExitCode"/>
/// treats a started process as success whatever its exit code.</summary>
public sealed record ProcessLaunchSpec(string FileName, IReadOnlyList<string> Arguments, bool WaitForExit,
    string? RawArguments = null, bool IgnoreExitCode = false);

/// <summary>Plans and executes desktop file-manager launches via freedesktop FileManager1 with
/// <c>xdg-open</c> fallback (SH-003 §10, SH-006 §6).</summary>
public static class ContainingFolderLauncher
{
    private const string FileManagerDestination = "org.freedesktop.FileManager1";
    private const string FileManagerObjectPath = "/org/freedesktop/FileManager1";
    private const string ShowItemsMethod = "org.freedesktop.FileManager1.ShowItems";
    private const string ShowFoldersMethod = "org.freedesktop.FileManager1.ShowFolders";

    /// <summary>Formats an absolute filesystem path as a <c>file://</c> URI safe for both GVariant
    /// (<c>gdbus</c>) and <c>dbus-send</c> array arguments.</summary>
    public static string FormatFileUri(string fullPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fullPath);
        var normalized = Path.GetFullPath(fullPath.Trim());
        var uri = new Uri(normalized).AbsoluteUri;
        return uri
            .Replace(",", "%2C", StringComparison.Ordinal)
            .Replace("'", "%27", StringComparison.Ordinal);
    }

    /// <summary>Builds the ordered list of Linux commands to reveal <paramref name="filePath"/> (when it exists)
    /// or open its containing folder via <c>org.freedesktop.FileManager1</c>, falling back to
    /// <c>xdg-open &lt;folder&gt;</c>.</summary>
    public static IReadOnlyList<ProcessLaunchSpec> BuildLinuxCommands(string filePath, bool fileExists)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        var fullPath = Path.GetFullPath(filePath.Trim());
        var folderPath = Path.GetDirectoryName(fullPath) ?? fullPath;
        var method = fileExists ? ShowItemsMethod : ShowFoldersMethod;
        var targetUri = FormatFileUri(fileExists ? fullPath : folderPath);

        return
        [
            new ProcessLaunchSpec(
                "gdbus",
                [
                    "call",
                    "--session",
                    "--dest", FileManagerDestination,
                    "--object-path", FileManagerObjectPath,
                    "--method", method,
                    $"['{targetUri}']",
                    string.Empty
                ],
                WaitForExit: true),
            new ProcessLaunchSpec(
                "dbus-send",
                [
                    "--session",
                    "--type=method_call",
                    "--print-reply",
                    "--reply-timeout=3000",
                    $"--dest={FileManagerDestination}",
                    FileManagerObjectPath,
                    method,
                    $"array:string:{targetUri}",
                    "string:"
                ],
                WaitForExit: true),
            new ProcessLaunchSpec("xdg-open", [folderPath], WaitForExit: false)
        ];
    }

    /// <summary>Builds the commands for the current platform: Explorer on Windows, FileManager1 elsewhere.</summary>
    public static IReadOnlyList<ProcessLaunchSpec> BuildCommands(bool windows, string filePath, bool fileExists) =>
        windows ? BuildWindowsCommands(filePath, fileExists) : BuildLinuxCommands(filePath, fileExists);

    /// <summary>Builds the Windows command that opens Explorer with <paramref name="filePath"/> selected
    /// (when it exists) or opens its folder (S-37). <paramref name="filePath"/> must be a full Windows
    /// path. Explorer parses its own command line, so the path is quoted after <c>/select,</c>;
    /// Windows paths cannot contain quotes. Explorer often exits with 1 after opening the window,
    /// so the exit code is ignored.</summary>
    public static IReadOnlyList<ProcessLaunchSpec> BuildWindowsCommands(string filePath, bool fileExists)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        var fullPath = filePath.Trim();
        var separator = fullPath.TrimEnd('\\', '/').LastIndexOfAny(['\\', '/']);
        var folderPath = separator > 0 ? fullPath[..separator] : fullPath;
        if (folderPath.Length == 2 && folderPath[1] == ':')
            folderPath += '\\';
        // A drive root ("C:\") is left unquoted: a backslash before a closing quote escapes it.
        var arguments = fileExists ? $"/select,\"{fullPath}\""
            : folderPath.EndsWith('\\') ? folderPath : $"\"{folderPath}\"";

        return
        [
            new ProcessLaunchSpec("explorer.exe", [], WaitForExit: false, RawArguments: arguments, IgnoreExitCode: true)
        ];
    }

    /// <summary>Runs the planned launch commands in order, stopping after the first one that succeeds.</summary>
    public static async Task<bool> LaunchAsync(
        IReadOnlyList<ProcessLaunchSpec> commands,
        Func<ProcessLaunchSpec, CancellationToken, Task<bool>> runCommand,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(commands);
        ArgumentNullException.ThrowIfNull(runCommand);

        foreach (var command in commands)
        {
            if (cancellationToken.IsCancellationRequested)
                return false;
            if (await runCommand(command, cancellationToken).ConfigureAwait(false))
                return true;
        }
        return false;
    }
}
