using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Microsoft.Identity.Client;
using Microsoft.Identity.Client.Extensibility;
using Microsoft.Identity.Client.Extensions.Msal;

namespace Tsdm.Data;

public sealed record EntraDeviceCode(string VerificationUrl, string Code);

public enum EntraSignInFailure { Configuration, Authentication, AccountMismatch, Cache }

public sealed class EntraSignInException(EntraSignInFailure failure, Exception? inner = null)
    : Exception(failure.ToString(), inner)
{
    public EntraSignInFailure Failure { get; } = failure;
}

public sealed class EntraSignIn
{
    // F-14's project-owned public registration. Application and tenant IDs are public.
    private const string ProjectClientId = "bb98099e-8323-4eba-aff6-af28db73b936";
    private const string ProjectTenantId = "3e541687-1326-4279-a7dd-6a4e21f77e8c";
    private static readonly string[] Scopes = ["https://database.windows.net/.default"];
    private static readonly AsyncLocal<bool> InteractionSuppressed = new();
    private readonly SemaphoreSlim _gate = new(1);
    private IPublicClientApplication? _client;
    private MsalCacheHelper? _cache;
    private Guid _clientId;
    private Guid _tenantId;

    /// <summary>True inside a <see cref="SuppressInteraction"/> scope on the current async flow.</summary>
    public static bool IsInteractionSuppressed => InteractionSuppressed.Value;

    /// <summary>Limits sign-in on the current async flow to cached tokens until disposed. A sign-in
    /// that needs a browser or device code throws <see cref="EntraSignInException"/> instead
    /// (QE-003 §7 silent reconnect).</summary>
    public static IDisposable SuppressInteraction()
    {
        var previous = InteractionSuppressed.Value;
        InteractionSuppressed.Value = true;
        return new InteractionScope(previous);
    }

    private sealed class InteractionScope(bool previous) : IDisposable
    {
        public void Dispose() => InteractionSuppressed.Value = previous;
    }

    internal async Task<string> AcquireAsync(string loginHint, Func<EntraDeviceCode, Task> showDeviceCode,
        CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // Without a login hint no cached account can be chosen silently.
            if (loginHint.Length == 0 && IsInteractionSuppressed)
                throw new EntraSignInException(EntraSignInFailure.Authentication);
            var client = await GetClientAsync().ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (loginHint.Length > 0)
            {
                var accounts = (await client.GetAccountsAsync().ConfigureAwait(false))
                    .Where(account => MatchesLogin(loginHint, account.Username)).Take(2).ToArray();
                if (accounts.Length == 1)
                {
                    try
                    {
                        return (await client.AcquireTokenSilent(Scopes, accounts[0])
                            .ExecuteAsync(cancellationToken).ConfigureAwait(false)).AccessToken;
                    }
                    catch (MsalUiRequiredException)
                    {
                    }
                }
            }

            if (IsInteractionSuppressed)
                throw new EntraSignInException(EntraSignInFailure.Authentication);
            var result = await SignInInteractivelyAsync(client, loginHint, showDeviceCode, cancellationToken)
                .ConfigureAwait(false);

            if (loginHint.Length > 0 && !MatchesLogin(loginHint, result.Account.Username))
                throw new EntraSignInException(EntraSignInFailure.AccountMismatch);
            return result.AccessToken;
        }
        catch (MsalException error)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new EntraSignInException(EntraSignInFailure.Authentication, error);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<AuthenticationResult> SignInInteractivelyAsync(IPublicClientApplication client,
        string loginHint, Func<EntraDeviceCode, Task> showDeviceCode, CancellationToken cancellationToken)
    {
        try
        {
            using var browser = new EntraLoopbackBrowser(OpenSystemBrowserAsync);
            var browserClient = CreateClient(browser.RedirectUri);
            try
            {
                var request = browserClient.AcquireTokenInteractive(Scopes).WithCustomWebUi(browser);
                request = loginHint.Length == 0
                    ? request.WithPrompt(Prompt.SelectAccount)
                    : request.WithLoginHint(loginHint);
                return await request.ExecuteAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (MsalClientException error) when (error.ErrorCode == MsalError.WebviewUnavailable)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }
            finally
            {
                _cache?.UnregisterCache(browserClient.UserTokenCache);
            }
        }
        catch (Exception error) when (error is HttpListenerException or SocketException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new EntraSignInException(EntraSignInFailure.Authentication, error);
        }

        return await client.AcquireTokenWithDeviceCode(Scopes, code =>
                showDeviceCode(new(code.VerificationUrl, code.UserCode)))
            .ExecuteAsync(cancellationToken).ConfigureAwait(false);
    }

    private static Task<bool> OpenSystemBrowserAsync(Uri uri, CancellationToken cancellationToken) =>
        OpenSystemBrowserAsync(uri, OperatingSystem.IsWindows(), Process.Start, cancellationToken);

    /// <summary>Opens <paramref name="uri"/> in the default browser: through the shell on Windows,
    /// <c>xdg-open</c> elsewhere. Returns false when the launch fails.</summary>
    internal static async Task<bool> OpenSystemBrowserAsync(Uri uri, bool windows,
        Func<ProcessStartInfo, Process?> startProcess, CancellationToken cancellationToken)
    {
        var start = windows
            ? new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true }
            : new ProcessStartInfo("xdg-open") { UseShellExecute = false };
        if (!windows)
            start.ArgumentList.Add(uri.AbsoluteUri);
        try
        {
            using var browser = startProcess(start);
            // The shell reports failures by throwing. It returns no process when a running browser
            // takes the URL, and a process it does return may only hand the URL over and exit.
            if (windows)
                return true;
            if (browser == null)
                return false;

            // Some desktop launchers stay alive with the browser. Detect immediate failures
            // without waiting for a successfully opened browser to close.
            using var launchWindow = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            launchWindow.CancelAfter(TimeSpan.FromSeconds(2));
            try
            {
                await browser.WaitForExitAsync(launchWindow.Token).ConfigureAwait(false);
                return browser.ExitCode == 0;
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return true;
            }
        }
        catch (Win32Exception)
        {
            return false;
        }
    }

    public async Task ClearAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_client != null)
                foreach (var account in await _client.GetAccountsAsync().ConfigureAwait(false))
                    await _client.RemoveAsync(account).ConfigureAwait(false);
            var cache = await OpenCacheAsync().ConfigureAwait(false);
            // This keyring entry is dedicated to TSDM. The command clears all of its accounts,
            // including registrations that are no longer configured.
#pragma warning disable CS0618
            cache?.Clear();
#pragma warning restore CS0618
            if (_client != null)
                _cache?.UnregisterCache(_client.UserTokenCache);
            _client = null;
            _cache = null;
        }
        catch (Exception error) when (error is MsalCachePersistenceException or MsalException or IOException or UnauthorizedAccessException)
        {
            throw new EntraSignInException(EntraSignInFailure.Cache, error);
        }
        finally
        {
            _gate.Release();
        }
    }

    private static bool MatchesLogin(string hint, string account) =>
        string.Equals(hint, account, StringComparison.OrdinalIgnoreCase);

    private async Task<IPublicClientApplication> GetClientAsync()
    {
        if (_client != null)
            return _client;

        var configuredClient = Environment.GetEnvironmentVariable("TSDM_ENTRA_CLIENT_ID");
        var configuredTenant = Environment.GetEnvironmentVariable("TSDM_ENTRA_TENANT");
        if (configuredClient == null && configuredTenant == null)
            (configuredClient, configuredTenant) = (ProjectClientId, ProjectTenantId);
        if (!Guid.TryParse(configuredClient, out _clientId) || !Guid.TryParse(configuredTenant, out _tenantId))
            throw new EntraSignInException(EntraSignInFailure.Configuration);

        try
        {
            var cache = await OpenCacheAsync().ConfigureAwait(false);
            cache?.VerifyPersistence();
            _cache = cache;
        }
        catch (Exception error) when (error is MsalCachePersistenceException or IOException or UnauthorizedAccessException)
        {
            // The clients share process-local MSAL cache entries when secure persistence is unavailable.
        }

        return _client = CreateClient(new Uri("http://127.0.0.1/callback"));
    }

    private IPublicClientApplication CreateClient(Uri redirect)
    {
        var builder = PublicClientApplicationBuilder.Create(_clientId.ToString())
            .WithAuthority(AzureCloudInstance.AzurePublic, _tenantId.ToString())
            .WithRedirectUri(redirect.AbsoluteUri);
        if (_cache == null)
            builder.WithCacheOptions(CacheOptions.EnableSharedCacheOptions);
        var client = builder.Build();
        _cache?.RegisterCache(client.UserTokenCache);
        return client;
    }

    private static async Task<MsalCacheHelper?> OpenCacheAsync()
    {
        // Linux keeps the cache in the keyring; on Windows the helper encrypts the file with DPAPI.
        if (!OperatingSystem.IsLinux() && !OperatingSystem.IsWindows())
            return null;

        var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TSDM");
        var storage = new StorageCreationPropertiesBuilder("entra-token-cache", directory)
            .WithLinuxKeyring("com.tsdm.EntraTokenCache", "default", "TSDM Entra token cache",
                new("application", "TSDM"), new("purpose", "Azure SQL"))
            .Build();
        return await MsalCacheHelper.CreateAsync(storage).ConfigureAwait(false);
    }
}
