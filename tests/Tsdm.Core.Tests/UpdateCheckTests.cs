using System.Net;
using System.Text;
using Xunit;

namespace Tsdm.Core.Tests;

public sealed class UpdateCheckTests : IDisposable
{
    private const string Release = """{"tag_name":"v1.2.0","html_url":"https://github.com/caioxcezar/TSDM/releases/tag/v1.2.0","prerelease":false,"draft":false}""";

    private readonly DirectoryInfo _home = Directory.CreateTempSubdirectory("tsdm-s38-");
    private readonly List<string> _log = [];

    public void Dispose() => _home.Delete(recursive: true);

    [Theory]
    [InlineData("v1.2.3", "1.2.3")]
    [InlineData("1.2.3", "1.2.3")]
    [InlineData("V2.0", "2.0.0")]
    [InlineData("v3", "3.0.0")]
    [InlineData("1.2.3+abc123", "1.2.3")]
    [InlineData("1.0.1-dev.0.4+abc", "1.0.1-dev.0.4")]
    [InlineData(" v1.2.3-rc.1 ", "1.2.3-rc.1")]
    public void S38_VersionParsingHandlesPrefixMissingPatchAndSuffixes(string text, string expected)
    {
        Assert.True(ReleaseVersion.TryParse(text, out var version));
        Assert.Equal(expected, version.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("latest")]
    [InlineData("v1.2.3.4")]
    [InlineData("1..2")]
    [InlineData("1.2.x")]
    [InlineData("1.2.3-")]
    [InlineData("1.2.3-rc..1")]
    [InlineData("-1.2.3")]
    public void S38_VersionParsingRejectsTagsThatAreNotVersions(string? text) =>
        Assert.False(ReleaseVersion.TryParse(text, out _));

    [Theory]
    [InlineData("1.2.0", "1.1.9")]
    [InlineData("1.10.0", "1.9.0")]
    [InlineData("2.0", "1.99.99")]
    [InlineData("1.0.0", "1.0.0-rc.1")]
    [InlineData("1.0.1", "1.0.1-dev.0.3")]
    [InlineData("1.0.1-dev.0.3", "1.0.0")]
    [InlineData("1.0.0-rc.2", "1.0.0-rc.1")]
    [InlineData("1.0.0-rc.10", "1.0.0-rc.9")]
    [InlineData("1.0.0-rc", "1.0.0-10")]
    [InlineData("1.0.0-alpha.1", "1.0.0-alpha")]
    [InlineData("v1.2.3", "0.0.0-dev.0")]
    public void S38_VersionComparisonFollowsSemVerPrecedence(string newer, string older)
    {
        Assert.True(ReleaseVersion.TryParse(newer, out var high));
        Assert.True(ReleaseVersion.TryParse(older, out var low));
        Assert.True(high > low);
        Assert.True(low < high);
        Assert.NotEqual(high, low);
    }

    [Theory]
    [InlineData("v1.2", "1.2.0")]
    [InlineData("1.2.0+build.5", "1.2.0")]
    public void S38_VersionsDifferingOnlyInPrefixOrBuildMetadataAreEqual(string left, string right)
    {
        Assert.True(ReleaseVersion.TryParse(left, out var a));
        Assert.True(ReleaseVersion.TryParse(right, out var b));
        Assert.Equal(a, b);
        Assert.True(a == b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
    }

    [Fact]
    public void S38_OnlyAppImageAndWindowsPortableBuildsCheckForUpdates()
    {
        var image = Path.Combine(_home.FullName, "TSDM.AppImage");
        File.WriteAllText(image, "");
        string? AppImageSet(string name) => name == "APPIMAGE" ? image : null;
        static string? Empty(string _) => null;

        Assert.Equal(TsdmPackageKind.AppImage, TsdmPackage.Detect("AppImage", true, false, AppImageSet, File.Exists));
        Assert.Equal(TsdmPackageKind.WindowsPortable, TsdmPackage.Detect("WindowsPortable", false, true, Empty, File.Exists));

        // dotnet run / source builds carry no marker, even when started from inside an AppImage.
        Assert.Equal(TsdmPackageKind.Unmanaged, TsdmPackage.Detect(null, true, false, AppImageSet, File.Exists));
        Assert.Equal(TsdmPackageKind.Unmanaged, TsdmPackage.Detect(null, false, true, Empty, File.Exists));
        // An AppImage build run outside its AppImage (APPIMAGE unset, relative or missing).
        Assert.Equal(TsdmPackageKind.Unmanaged, TsdmPackage.Detect("AppImage", true, false, Empty, File.Exists));
        Assert.Equal(TsdmPackageKind.Unmanaged, TsdmPackage.Detect("AppImage", true, false, _ => "TSDM.AppImage", File.Exists));
        Assert.Equal(TsdmPackageKind.Unmanaged,
            TsdmPackage.Detect("AppImage", true, false, _ => Path.Combine(_home.FullName, "gone.AppImage"), File.Exists));
        // A marker for the other platform.
        Assert.Equal(TsdmPackageKind.Unmanaged, TsdmPackage.Detect("WindowsPortable", true, false, AppImageSet, File.Exists));
        Assert.Equal(TsdmPackageKind.Unmanaged, TsdmPackage.Detect("AppImage", false, true, AppImageSet, File.Exists));

        Assert.False(TsdmPackage.ChecksForUpdates(TsdmPackageKind.Unmanaged));
        Assert.True(TsdmPackage.ChecksForUpdates(TsdmPackageKind.AppImage));
        Assert.True(TsdmPackage.ChecksForUpdates(TsdmPackageKind.WindowsPortable));
    }

    [Fact]
    public async Task S38_NewerStableReleaseProducesNoticeWithReleasePage()
    {
        var handler = new FakeHandler(HttpStatusCode.OK, Release);
        var notice = await CreateCheck(handler, "1.1.0").RunAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(notice);
        Assert.Equal("1.2.0", notice.Version.ToString());
        Assert.Equal(new Uri("https://github.com/caioxcezar/TSDM/releases/tag/v1.2.0"), notice.Page);
        var request = Assert.Single(handler.Requests);
        Assert.Equal(GitHubReleaseSource.LatestReleaseUri, request.RequestUri);
        Assert.Equal(HttpMethod.Get, request.Method);
    }

    [Fact]
    public async Task S38_RequestSendsOnlyGenericUserAgentAndAcceptHeaders()
    {
        var handler = new FakeHandler(HttpStatusCode.OK, Release);
        await CreateCheck(handler, "1.1.0").RunAsync(TestContext.Current.CancellationToken);

        var request = Assert.Single(handler.Requests);
        Assert.Equal("TSDM/1.1.0", request.Headers.UserAgent.ToString());
        Assert.Equal(["Accept", "User-Agent"], request.Headers.Select(header => header.Key).Order(StringComparer.Ordinal));
        Assert.Null(request.Headers.Authorization);
    }

    [Theory]
    [InlineData(TsdmPackageKind.AppImage)]
    [InlineData(TsdmPackageKind.WindowsPortable)]
    public async Task S38_DevBuildOfTheNextPatchSeesThatRelease(TsdmPackageKind package)
    {
        var notice = await CreateCheck(new FakeHandler(HttpStatusCode.OK, Release), "1.2.0-dev.0.3", package: package)
            .RunAsync(TestContext.Current.CancellationToken);
        Assert.Equal("1.2.0", notice?.Version.ToString());
    }

    [Theory]
    [InlineData(TsdmPackageKind.AppImage, "0.0.0-dev.0")]
    [InlineData(TsdmPackageKind.AppImage, "0.0.0-dev.0.2")]
    [InlineData(TsdmPackageKind.WindowsPortable, "0.0.0-dev.0.2+abcdef")]
    public async Task S38_PackageWithoutReleaseVersionMakesNoRequest(TsdmPackageKind package, string running)
    {
        var handler = new FakeHandler(HttpStatusCode.OK, Release);
        var check = CreateCheck(handler, running, package: package);

        Assert.Null(await check.RunAsync(TestContext.Current.CancellationToken));
        Assert.Empty(handler.Requests);
        Assert.Contains(running, Assert.Single(_log), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("1.2.0")]
    [InlineData("1.3.0")]
    [InlineData("2.0.0-dev.0.1")]
    public async Task S38_SameOrOlderReleaseShowsNoNotice(string running) =>
        Assert.Null(await CreateCheck(new FakeHandler(HttpStatusCode.OK, Release), running).RunAsync(TestContext.Current.CancellationToken));

    [Theory]
    [InlineData("""{"tag_name":"v1.3.0-rc.1","html_url":"https://github.com/caioxcezar/TSDM/releases/tag/v1.3.0-rc.1","prerelease":false}""")]
    [InlineData("""{"tag_name":"v1.3.0","html_url":"https://github.com/caioxcezar/TSDM/releases/tag/v1.3.0","prerelease":true}""")]
    [InlineData("""{"tag_name":"v1.3.0","html_url":"https://github.com/caioxcezar/TSDM/releases/tag/v1.3.0","draft":true}""")]
    public async Task S38_NewerPrereleaseShowsNoNotice(string payload) =>
        Assert.Null(await CreateCheck(new FakeHandler(HttpStatusCode.OK, payload), "1.2.0").RunAsync(TestContext.Current.CancellationToken));

    [Fact]
    public async Task S38_SettingOffMakesNoRequest()
    {
        var handler = new FakeHandler(HttpStatusCode.OK, Release);
        var check = CreateCheck(handler, "1.1.0", settings => settings.Set(SettingsStore.CheckForUpdatesOnStartup, false));

        Assert.Null(await check.RunAsync(TestContext.Current.CancellationToken));
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task S38_UnmanagedBuildMakesNoRequest()
    {
        var handler = new FakeHandler(HttpStatusCode.OK, Release);
        var check = CreateCheck(handler, "1.1.0", package: TsdmPackageKind.Unmanaged);

        Assert.False(check.IsAvailable);
        Assert.Null(await check.RunAsync(TestContext.Current.CancellationToken));
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task S38_SkippedVersionStaysQuietAcrossRestartsUntilALaterRelease()
    {
        var first = CreateSettings();
        var notice = await CreateCheck(new FakeHandler(HttpStatusCode.OK, Release), "1.1.0", store: first).RunAsync(TestContext.Current.CancellationToken);
        StartupUpdateCheck.Skip(first, notice!.Version);

        var restarted = CreateSettings();
        Assert.Equal("1.2.0", restarted.Get(SettingsStore.SkippedUpdateVersion));
        Assert.Null(await CreateCheck(new FakeHandler(HttpStatusCode.OK, Release), "1.1.0", store: restarted).RunAsync(TestContext.Current.CancellationToken));

        var later = Release.Replace("1.2.0", "1.2.1", StringComparison.Ordinal);
        Assert.Equal("1.2.1", (await CreateCheck(new FakeHandler(HttpStatusCode.OK, later), "1.1.0", store: restarted).RunAsync(TestContext.Current.CancellationToken))?.Version.ToString());
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, Release)]
    [InlineData(HttpStatusCode.NotFound, Release)]
    [InlineData(HttpStatusCode.InternalServerError, "")]
    [InlineData(HttpStatusCode.ServiceUnavailable, "")]
    [InlineData(HttpStatusCode.OK, "not json")]
    [InlineData(HttpStatusCode.OK, "{}")]
    [InlineData(HttpStatusCode.OK, """{"tag_name":null}""")]
    [InlineData(HttpStatusCode.OK, """{"tag_name":42}""")]
    [InlineData(HttpStatusCode.OK, "[]")]
    [InlineData(HttpStatusCode.OK, """{"tag_name":"nightly","html_url":"https://github.com/x"}""")]
    public async Task S38_ErrorsAndBadPayloadsAreLoggedAndShowNothing(HttpStatusCode status, string payload)
    {
        var notice = await CreateCheck(new FakeHandler(status, payload), "1.1.0").RunAsync(TestContext.Current.CancellationToken);

        Assert.Null(notice);
        Assert.Single(_log);
    }

    [Fact]
    public async Task S38_OfflineIsLoggedAndShowsNothing()
    {
        var handler = new FakeHandler(_ => throw new HttpRequestException("Name or service not known"));
        Assert.Null(await CreateCheck(handler, "1.1.0").RunAsync(TestContext.Current.CancellationToken));
        Assert.Contains("Name or service not known", Assert.Single(_log), StringComparison.Ordinal);
    }

    [Fact]
    public async Task S38_TimeoutIsLoggedAndShowsNothing()
    {
        var handler = new FakeHandler(async (_, token) =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var started = TimeProvider.System.GetTimestamp();

        Assert.Null(await CreateCheck(handler, "1.1.0").RunAsync(TestContext.Current.CancellationToken));
        Assert.Single(_log);
        Assert.InRange(TimeProvider.System.GetElapsedTime(started), TimeSpan.Zero, GitHubReleaseSource.Timeout + TimeSpan.FromSeconds(3));
    }

    [Fact]
    public async Task S38_ReleasePageFallsBackToTheTagPageForUnexpectedUrls()
    {
        var payload = """{"tag_name":"v1.2.0","html_url":"http://example.com/evil"}""";
        var notice = await CreateCheck(new FakeHandler(HttpStatusCode.OK, payload), "1.1.0").RunAsync(TestContext.Current.CancellationToken);
        Assert.Equal(new Uri("https://github.com/caioxcezar/TSDM/releases/tag/v1.2.0"), notice?.Page);
    }

    [Fact]
    public void S38_CheckForUpdatesDefaultsOn() => Assert.True(CreateSettings().Get(SettingsStore.CheckForUpdatesOnStartup));

    [Fact]
    public void S38_OptionsShowsTheUpdateSettingOnlyForBuildsThatCheck()
    {
        static OptionsSettingDescriptor? Find(bool show) =>
            OptionsCatalog.FindCategory(OptionsCatalog.BuildDefault(showUpdateCheck: show), OptionsCatalog.EnvironmentGeneralId)!
                .Settings.SingleOrDefault(setting => setting.Key == SettingsStore.CheckForUpdatesOnStartup.Key);

        Assert.Null(Find(false));
        var setting = Find(true);
        Assert.NotNull(setting);
        Assert.Equal("OptionsSettingCheckForUpdates", setting.LabelKey);
        Assert.Equal(OptionsEditorKind.Boolean, setting.Kind);
        var store = CreateSettings();
        Assert.Equal(true, setting.ReadValue(store));
        Assert.Null(setting.WriteValue(store, false));
        Assert.False(store.Get(SettingsStore.CheckForUpdatesOnStartup));
    }

    private SettingsStore CreateSettings()
    {
        var store = new SettingsStore(AppPaths.Resolve(_home.FullName, _ => null), _ => { });
        store.Reload();
        return store;
    }

    private StartupUpdateCheck CreateCheck(FakeHandler handler, string running, Action<SettingsStore>? configure = null,
        TsdmPackageKind package = TsdmPackageKind.AppImage, SettingsStore? store = null)
    {
        var settings = store ?? CreateSettings();
        configure?.Invoke(settings);
        var http = new HttpClient(handler);
        return new StartupUpdateCheck(package, settings, running, new GitHubReleaseSource(http, running), _log.Add);
    }

    private sealed class FakeHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _respond;

        public FakeHandler(HttpStatusCode status, string body) =>
            _respond = (_, _) => Task.FromResult(new HttpResponseMessage(status)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            });

        public FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) =>
            _respond = (request, _) => Task.FromResult(respond(request));

        public FakeHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) => _respond = respond;

        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return _respond(request, cancellationToken);
        }
    }
}
