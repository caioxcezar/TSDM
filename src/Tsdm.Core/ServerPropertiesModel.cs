using System.Globalization;

namespace Tsdm.Core;

/// <summary>Read-only instance identity facts shown on the Server Properties General page (DLG-003 §4, §9).</summary>
public sealed record ServerGeneralProperties(
    string Name,
    string Product,
    string OperatingSystem,
    string Platform,
    string Version,
    string Language,
    long? MemoryMb,
    int? Processors,
    string RootDirectory,
    string ServerCollation,
    bool IsClustered,
    bool IsHadrEnabled);

/// <summary>Dedicated database session for the Server Properties task dialog (DLG-003 §7, §9).</summary>
public interface IServerPropertiesSession : IAsyncDisposable, IObjectPermissionsSession
{
    Task<ServerGeneralProperties> LoadGeneralAsync(CancellationToken cancellationToken = default);

    /// <summary>Reads <c>sys.configurations</c> and the default locations for the editable pages.</summary>
    Task<ServerConfigurationSnapshot> LoadConfigurationAsync(CancellationToken cancellationToken = default);

    /// <summary>Runs the batch built by <see cref="ServerConfigurationModel.BuildScript"/>.</summary>
    Task ApplyAsync(string batch, CancellationToken cancellationToken = default);

    /// <summary>Lists a server directory for the server-side folder picker (DLG-005 §7).</summary>
    Task<IReadOnlyList<ServerFileSystemEntry>?> ListDirectoryAsync(string path, CancellationToken cancellationToken = default);
}

/// <summary>Formatting and property-grid construction for the Server Properties dialog (DLG-003 §4, §7).</summary>
public static class ServerPropertiesModel
{
    /// <summary>Page title resource keys in the exact DLG-003 §4 order.</summary>
    public static readonly IReadOnlyList<string> PageResourceKeys =
    [
        "ServerPropertiesPageGeneral",
        "ServerPropertiesPageMemory",
        "ServerPropertiesPageProcessors",
        "ServerPropertiesPageSecurity",
        "ServerPropertiesPageConnections",
        "ServerPropertiesPageDatabaseSettings",
        "ServerPropertiesPageAdvanced",
        "ServerPropertiesPagePermissions"
    ];

    public static string FormatProduct(string? edition)
    {
        var trimmed = edition?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
            return string.Empty;

        return trimmed.StartsWith("Microsoft SQL Server", StringComparison.OrdinalIgnoreCase)
            ? trimmed
            : $"Microsoft SQL Server {trimmed}";
    }

    public static string FormatOperatingSystem(string? hostDistribution, string? hostRelease)
    {
        var distribution = hostDistribution?.Trim() ?? string.Empty;
        var release = hostRelease?.Trim() ?? string.Empty;
        if (distribution.Length == 0)
            return release;
        if (release.Length == 0 || distribution.Contains(release, StringComparison.OrdinalIgnoreCase))
            return distribution;
        return $"{distribution} {release}";
    }

    public static string FormatPlatform(string? hostPlatform, string? edition)
    {
        var platform = hostPlatform?.Trim() ?? string.Empty;
        if (platform.Length == 0)
            return string.Empty;
        if (platform.Contains('(', StringComparison.Ordinal))
            return platform;

        if (!string.IsNullOrWhiteSpace(edition))
        {
            if (edition.Contains("64-bit", StringComparison.OrdinalIgnoreCase))
                return $"{platform} (x64)";
            if (edition.Contains("32-bit", StringComparison.OrdinalIgnoreCase))
                return $"{platform} (x86)";
        }

        return platform;
    }

    public static string FormatLanguage(string? name, string? alias)
    {
        var trimmedName = name?.Trim() ?? string.Empty;
        if (string.Equals(trimmedName, "us_english", StringComparison.OrdinalIgnoreCase))
            return "English (United States)";

        var trimmedAlias = alias?.Trim() ?? string.Empty;
        return trimmedAlias.Length > 0 ? trimmedAlias : trimmedName;
    }

    public static long? KilobytesToMegabytes(long? physicalMemoryKb) =>
        physicalMemoryKb is { } kb and >= 0 ? kb / 1024L : null;

    public static string FormatMemory(long? memoryMb, string unavailable = "") =>
        memoryMb is { } mb and >= 0
            ? $"{mb.ToString(CultureInfo.InvariantCulture)} MB"
            : unavailable;

    public static string FormatProcessors(int? processors, string unavailable = "") =>
        processors is { } count and > 0
            ? count.ToString(CultureInfo.InvariantCulture)
            : unavailable;

    public static string FormatBoolean(bool value) => value ? "True" : "False";

    public static string DeriveRootDirectory(string? sqlPath, string? defaultDataPath, string? errorLogFileName)
    {
        if (!string.IsNullOrWhiteSpace(sqlPath))
            return TrimTrailingSeparator(sqlPath);

        if (!string.IsNullOrWhiteSpace(defaultDataPath))
        {
            var normalized = TrimTrailingSeparator(defaultDataPath);
            var parent = StripLastSegmentIfMatches(normalized, "data");
            return parent ?? normalized;
        }

        if (!string.IsNullOrWhiteSpace(errorLogFileName))
        {
            var logDir = GetParentDirectory(TrimTrailingSeparator(errorLogFileName));
            if (!string.IsNullOrWhiteSpace(logDir))
                return StripLastSegmentIfMatches(logDir, "log") ?? logDir;
        }

        return string.Empty;
    }

    /// <summary>Builds the 12 read-only General page property-grid entries (DLG-003 §4, AC #2).</summary>
    public static IReadOnlyList<PropertyGridEntry> BuildGeneralEntries(
        ServerGeneralProperties properties,
        Func<string, string> localize)
    {
        ArgumentNullException.ThrowIfNull(properties);
        ArgumentNullException.ThrowIfNull(localize);

        var category = new PropertyCategory("General", localize("ServerPropertiesCategoryGeneral"));
        var unavailable = localize("TaskDetailUnavailable");

        return
        [
            Entry("Name", "ServerPropertiesGeneralName", "ServerPropertiesGeneralNameDescription", properties.Name),
            Entry("Product", "ServerPropertiesGeneralProduct", "ServerPropertiesGeneralProductDescription", properties.Product),
            Entry("OperatingSystem", "ServerPropertiesGeneralOperatingSystem", "ServerPropertiesGeneralOperatingSystemDescription",
                string.IsNullOrWhiteSpace(properties.OperatingSystem) ? unavailable : properties.OperatingSystem),
            Entry("Platform", "ServerPropertiesGeneralPlatform", "ServerPropertiesGeneralPlatformDescription",
                string.IsNullOrWhiteSpace(properties.Platform) ? unavailable : properties.Platform),
            Entry("Version", "ServerPropertiesGeneralVersion", "ServerPropertiesGeneralVersionDescription", properties.Version),
            Entry("Language", "ServerPropertiesGeneralLanguage", "ServerPropertiesGeneralLanguageDescription", properties.Language),
            Entry("Memory", "ServerPropertiesGeneralMemory", "ServerPropertiesGeneralMemoryDescription",
                FormatMemory(properties.MemoryMb, unavailable)),
            Entry("Processors", "ServerPropertiesGeneralProcessors", "ServerPropertiesGeneralProcessorsDescription",
                FormatProcessors(properties.Processors, unavailable)),
            Entry("RootDirectory", "ServerPropertiesGeneralRootDirectory", "ServerPropertiesGeneralRootDirectoryDescription",
                string.IsNullOrWhiteSpace(properties.RootDirectory) ? unavailable : properties.RootDirectory),
            Entry("ServerCollation", "ServerPropertiesGeneralServerCollation", "ServerPropertiesGeneralServerCollationDescription",
                properties.ServerCollation),
            Entry("IsClustered", "ServerPropertiesGeneralIsClustered", "ServerPropertiesGeneralIsClusteredDescription",
                FormatBoolean(properties.IsClustered)),
            Entry("IsHadrEnabled", "ServerPropertiesGeneralIsHadrEnabled", "ServerPropertiesGeneralIsHadrEnabledDescription",
                FormatBoolean(properties.IsHadrEnabled))
        ];

        PropertyGridEntry Entry(string id, string labelKey, string descriptionKey, string value) =>
            new(id, localize(labelKey), category, localize(descriptionKey), value, PropertyEditorKind.ReadOnly);
    }

    private static string TrimTrailingSeparator(string path)
    {
        var trimmed = path.Trim();
        if (trimmed.Length <= 1)
            return trimmed;
        if (trimmed.Length == 3 && trimmed[1] == ':' && (trimmed[2] == '\\' || trimmed[2] == '/'))
            return trimmed;
        return trimmed.TrimEnd('/', '\\');
    }

    private static string? StripLastSegmentIfMatches(string normalizedPath, string expectedSegment)
    {
        var lastSep = normalizedPath.LastIndexOfAny(['/', '\\']);
        if (lastSep <= 0 || lastSep >= normalizedPath.Length - 1)
            return null;

        var segment = normalizedPath[(lastSep + 1)..];
        if (!string.Equals(segment, expectedSegment, StringComparison.OrdinalIgnoreCase))
            return null;

        return normalizedPath[..lastSep];
    }

    private static string? GetParentDirectory(string normalizedPath)
    {
        var lastSep = normalizedPath.LastIndexOfAny(['/', '\\']);
        if (lastSep <= 0)
            return null;
        return normalizedPath[..lastSep];
    }
}
