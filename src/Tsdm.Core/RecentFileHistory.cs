namespace Tsdm.Core;

public static class RecentFileHistory
{
    // Retain enough history for the largest display limit in Environment ▸ General.
    public const int Capacity = 24;

    public static IReadOnlyList<string> Read(SettingsStore settings) =>
        ValidPaths(settings.Get(SettingsStore.RecentFilePaths))
            .DistinctBy(CanonicalFilePath.Resolve, CanonicalFilePath.Comparer).Take(Capacity).ToArray();

    public static void Record(SettingsStore settings, string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return;

        var openPath = Path.GetFullPath(path);
        settings.Update(SettingsStore.RecentFilePaths, paths =>
            ValidPaths(paths).Prepend(openPath)
                .DistinctBy(CanonicalFilePath.Resolve, CanonicalFilePath.Comparer).Take(Capacity).ToArray());
    }

    public static void Remove(SettingsStore settings, string path) =>
        settings.Update(SettingsStore.RecentFilePaths, paths =>
            ValidPaths(paths).Where(entry => !CanonicalFilePath.Comparer.Equals(entry, path))
                .Take(Capacity).ToArray());

    private static IEnumerable<string> ValidPaths(string[]? paths) =>
        (paths ?? []).Where(path => path != null && Path.IsPathFullyQualified(path) && !path.Contains('\0', StringComparison.Ordinal))
            .Distinct(CanonicalFilePath.Comparer);
}
