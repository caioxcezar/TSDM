using System.Net.Http.Headers;
using System.Text.Json;

namespace Tsdm.Core;

/// <summary>How this TSDM build was installed, as far as updates are concerned (S-38 rule 0).
/// Only builds with no package manager behind them check for new releases.</summary>
public enum TsdmPackageKind
{
    /// <summary>A source build, <c>dotnet run</c>, a distribution or Flatpak package, or anything
    /// else: TSDM makes no update request and shows no update setting.</summary>
    Unmanaged,
    AppImage,
    WindowsPortable
}

/// <summary>The one place that decides whether a TSDM build checks for updates itself (S-38 rule 0).
/// A build opts in at publish time with the <c>TsdmPackage</c> assembly metadata
/// (<c>-p:TsdmAppImage=true</c> or <c>-p:TsdmWindowsPortable=true</c>); the running environment
/// must then match it.</summary>
public static class TsdmPackage
{
    public const string MetadataKey = "TsdmPackage";

    /// <param name="buildMarker">The <c>TsdmPackage</c> assembly metadata, or null.</param>
    /// <param name="isLinux">Whether TSDM runs on Linux.</param>
    /// <param name="isWindows">Whether TSDM runs on Windows.</param>
    /// <param name="environment">Reads an environment variable.</param>
    /// <param name="fileExists">Tests whether a file exists.</param>
    public static TsdmPackageKind Detect(string? buildMarker, bool isLinux, bool isWindows,
        Func<string, string?> environment, Func<string, bool> fileExists)
    {
        if (string.Equals(buildMarker, nameof(TsdmPackageKind.AppImage), StringComparison.Ordinal) && isLinux &&
            environment("APPIMAGE") is { Length: > 0 } image && Path.IsPathFullyQualified(image) && fileExists(image))
            return TsdmPackageKind.AppImage;
        if (string.Equals(buildMarker, nameof(TsdmPackageKind.WindowsPortable), StringComparison.Ordinal) && isWindows)
            return TsdmPackageKind.WindowsPortable;
        return TsdmPackageKind.Unmanaged;
    }

    /// <summary>Whether builds of this kind check for updates and show the Options setting.</summary>
    public static bool ChecksForUpdates(TsdmPackageKind kind) => kind != TsdmPackageKind.Unmanaged;
}

/// <summary>The latest stable TSDM release as the release source reports it.</summary>
public sealed record LatestRelease(string Tag, Uri Page, bool IsPreRelease);

/// <summary>Where TSDM learns about its latest release (S-38).</summary>
public interface IReleaseSource
{
    /// <summary>Returns the latest stable release. Throws on network, HTTP or payload errors.</summary>
    Task<LatestRelease> GetLatestAsync(CancellationToken cancellationToken);
}

/// <summary>Reads <c>/releases/latest</c> from the GitHub REST API, which skips drafts and
/// prereleases (S-38 rule 1). It sends only a generic <c>User-Agent</c> (rule 4).</summary>
public sealed class GitHubReleaseSource : IReleaseSource
{
    public const string Repository = "caioxcezar/TSDM";
    public static readonly Uri LatestReleaseUri = new($"https://api.github.com/repos/{Repository}/releases/latest");

    /// <summary>S-38 rule 3: the request gives up after this long.</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    private readonly HttpClient _http;
    private readonly string _userAgent;

    public GitHubReleaseSource(HttpClient http, string runningVersion)
    {
        _http = http;
        _userAgent = $"TSDM/{runningVersion}";
    }

    public async Task<LatestRelease> GetLatestAsync(CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Timeout);
        using var request = new HttpRequestMessage(HttpMethod.Get, LatestReleaseUri);
        request.Headers.UserAgent.ParseAdd(_userAgent);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token)
            .ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        await using var body = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
        using var json = await JsonDocument.ParseAsync(body, cancellationToken: timeout.Token).ConfigureAwait(false);
        var root = json.RootElement;
        var tag = root.GetProperty("tag_name").GetString()
            ?? throw new JsonException("The release has no tag_name.");
        var preRelease = root.TryGetProperty("prerelease", out var flag) && flag.ValueKind == JsonValueKind.True ||
            root.TryGetProperty("draft", out var draft) && draft.ValueKind == JsonValueKind.True;
        return new LatestRelease(tag, ReleasePage(root, tag), preRelease);
    }

    /// <summary>Uses the release's <c>html_url</c> when it is a GitHub https page, otherwise the tag's page.</summary>
    private static Uri ReleasePage(JsonElement root, string tag)
    {
        if (root.TryGetProperty("html_url", out var html) && html.ValueKind == JsonValueKind.String &&
            Uri.TryCreate(html.GetString(), UriKind.Absolute, out var page) &&
            page.Scheme == Uri.UriSchemeHttps && page.Host == "github.com")
            return page;
        return new Uri($"https://github.com/{Repository}/releases/tag/{Uri.EscapeDataString(tag)}");
    }
}

/// <summary>A newer release to tell the user about (S-38 rule 2).</summary>
public sealed record UpdateNotice(ReleaseVersion Version, Uri Page);

/// <summary>The once-per-launch startup check for a newer TSDM release (S-38). It never throws:
/// every failure goes to the diagnostic log only and yields no notice (rule 3).</summary>
public sealed class StartupUpdateCheck
{
    /// <summary>S-38 rule 1: the check starts about this long after the main window appears.</summary>
    public static readonly TimeSpan StartupDelay = TimeSpan.FromSeconds(5);

    private readonly SettingsStore _settings;
    private readonly IReleaseSource _source;
    private readonly string _runningVersion;
    private readonly Action<string> _log;

    public StartupUpdateCheck(TsdmPackageKind package, SettingsStore settings, string runningVersion,
        IReleaseSource source, Action<string> log)
    {
        Package = package;
        _settings = settings;
        _runningVersion = runningVersion;
        _source = source;
        _log = log;
    }

    public TsdmPackageKind Package { get; }

    /// <summary>Whether this build shows the setting and may check (S-38 rule 0).</summary>
    public bool IsAvailable => TsdmPackage.ChecksForUpdates(Package);

    /// <summary>Reads the settings on the calling (UI) thread, since <see cref="SettingsStore"/> is not
    /// thread-safe, then requests the latest release on the thread pool (S-38: startup stays responsive).</summary>
    public async Task<UpdateNotice?> RunAsync(CancellationToken cancellationToken = default)
    {
        if (!IsAvailable || !_settings.Get(SettingsStore.CheckForUpdatesOnStartup))
            return null;
        if (!ReleaseVersion.TryParse(_runningVersion, out var running))
        {
            _log(Localizer.CoreText("UpdateCheckUnreadableVersion", _runningVersion));
            return null;
        }
        if (running.IsUnversionedBuild)
        {
            _log(Localizer.CoreText("UpdateCheckUnversionedBuild", _runningVersion));
            return null;
        }

        var skippedSetting = _settings.Get(SettingsStore.SkippedUpdateVersion);
        LatestRelease latest;
        try
        {
            latest = await Task.Run(() => _source.GetLatestAsync(cancellationToken), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            // S-38 rule 3: offline, timeouts, rate limits, HTTP errors and bad payloads are never shown.
            _log(Localizer.CoreText("UpdateCheckFailed", error.Message));
            return null;
        }

        if (!ReleaseVersion.TryParse(latest.Tag, out var version))
        {
            _log(Localizer.CoreText("UpdateCheckUnreadableVersion", latest.Tag));
            return null;
        }
        if (latest.IsPreRelease || version.IsPreRelease || version <= running)
            return null;
        if (ReleaseVersion.TryParse(skippedSetting, out var skipped) && skipped == version)
            return null;
        return new UpdateNotice(version, latest.Page);
    }

    /// <summary>Skip this version: no notice for it again, across restarts; a later version shows one.</summary>
    public static void Skip(SettingsStore settings, ReleaseVersion version) =>
        settings.Set(SettingsStore.SkippedUpdateVersion, version.ToString());
}
