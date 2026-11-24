namespace Tsdm.Core;

/// <summary>Resolves canonical file paths with symlinks expanded for duplicate-tab detection
/// (QE-001 §7 Opening files 4, §10 Linux adaptation).</summary>
public static class CanonicalFilePath
{
    private const int MaxSymlinkDepth = 40;

    /// <summary>Case-sensitive on Linux (QE-001 §10).</summary>
    public static StringComparer Comparer { get; } =
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    /// <summary>Returns the normalized full path with symbolic links along existing segments
    /// resolved. Paths that do not exist yet still resolve their existing parent directories.</summary>
    public static string Resolve(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return ResolveCore(Path.GetFullPath(path), 0);
    }

    public static bool Equals(string? left, string? right)
    {
        if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right))
            return false;
        return Comparer.Equals(Resolve(left), Resolve(right));
    }

    private static string ResolveCore(string fullPath, int depth)
    {
        if (depth >= MaxSymlinkDepth)
            return fullPath;

        var root = Path.GetPathRoot(fullPath);
        if (string.IsNullOrEmpty(root))
            return fullPath;

        var remainder = fullPath[root.Length..];
        var segments = remainder.Split(
            [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
            StringSplitOptions.RemoveEmptyEntries);

        var current = root;
        for (var i = 0; i < segments.Length; i++)
        {
            current = Path.Combine(current, segments[i]);
            try
            {
                FileSystemInfo? resolved = null;
                if (Directory.Exists(current))
                    resolved = Directory.ResolveLinkTarget(current, returnFinalTarget: true);
                else if (File.Exists(current))
                    resolved = File.ResolveLinkTarget(current, returnFinalTarget: true);

                if (resolved != null)
                {
                    var target = Path.GetFullPath(resolved.FullName);
                    if (!Comparer.Equals(target, current))
                    {
                        var tail = i + 1 < segments.Length
                            ? Path.Combine(segments[(i + 1)..])
                            : null;
                        var combined = tail == null ? target : Path.Combine(target, tail);
                        return ResolveCore(Path.GetFullPath(combined), depth + 1);
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Keep the normalized path if link metadata cannot be inspected.
            }
        }

        return current;
    }
}
