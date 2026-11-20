using System.Net;
using Microsoft.Identity.Client;
using Tsdm.Data;
using Xunit;

namespace Tsdm.Data.Tests;

public class EntraLoopbackBrowserTests
{
    [Fact]
    public async Task C13_FailedBrowserLaunchReturnsTheDeviceCodeFallbackError()
    {
        using var browser = new EntraLoopbackBrowser((_, _) => Task.FromResult(false));
        var authorization = new Uri("https://login.microsoftonline.com/example/oauth2/v2.0/authorize?state=expected");
        var error = await Assert.ThrowsAsync<MsalClientException>(() =>
            browser.AcquireAuthorizationCodeAsync(authorization, browser.RedirectUri, TestContext.Current.CancellationToken));
        Assert.Equal(MsalError.WebviewUnavailable, error.ErrorCode);
    }

    [Fact]
    public async Task DLG001_18_LoopbackRejectsWrongPathAndStateBeforePassingCallbackToMsal()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var opened = new TaskCompletionSource<Uri>();
        using var browser = new EntraLoopbackBrowser((uri, _) =>
        {
            opened.SetResult(uri);
            return Task.FromResult(true);
        });
        var authorization = new Uri("https://login.microsoftonline.com/example/oauth2/v2.0/authorize?state=expected");
        var signIn = browser.AcquireAuthorizationCodeAsync(authorization, browser.RedirectUri, timeout.Token);
        Assert.Equal(authorization, await opened.Task.WaitAsync(timeout.Token));

        using var client = new HttpClient();
        using var wrongPath = await client.GetAsync(new Uri(browser.RedirectUri, "/other?state=expected&code=invalid"),
            timeout.Token);
        Assert.Equal(HttpStatusCode.BadRequest, wrongPath.StatusCode);
        using var wrongState = await client.GetAsync(new Uri(browser.RedirectUri, "?state=wrong&code=invalid"),
            timeout.Token);
        Assert.Equal(HttpStatusCode.BadRequest, wrongState.StatusCode);
        Assert.False(signIn.IsCompleted);

        var callback = new Uri(browser.RedirectUri, "?state=expected&code=authorization-code");
        using var valid = await client.GetAsync(callback, timeout.Token);
        Assert.Equal(HttpStatusCode.OK, valid.StatusCode);
        Assert.True(valid.Headers.CacheControl?.NoStore);
        Assert.Equal(callback, await signIn);
    }
}
