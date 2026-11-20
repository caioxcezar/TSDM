using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Web;
using Microsoft.Identity.Client;
using Microsoft.Identity.Client.Extensibility;
using Tsdm.Core;

namespace Tsdm.Data;

/// <summary>Preserves the F-14 IPv4 redirect when opening MSAL's authorization request.</summary>
internal sealed class EntraLoopbackBrowser : ICustomWebUi, IDisposable
{
    private readonly HttpListener _listener = new();
    private readonly Func<Uri, CancellationToken, Task<bool>> _openBrowser;

    public EntraLoopbackBrowser(Func<Uri, CancellationToken, Task<bool>> openBrowser)
    {
        _openBrowser = openBrowser;
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        RedirectUri = new UriBuilder("http", "127.0.0.1", port, "/callback").Uri;
        try
        {
            _listener.Prefixes.Add(RedirectUri.GetLeftPart(UriPartial.Authority) + "/");
            _listener.Start();
        }
        catch
        {
            _listener.Close();
            throw;
        }
    }

    public Uri RedirectUri { get; }

    public async Task<Uri> AcquireAuthorizationCodeAsync(Uri authorizationUri, Uri redirectUri,
        CancellationToken cancellationToken)
    {
        var expectedState = HttpUtility.ParseQueryString(authorizationUri.Query)["state"];
        cancellationToken.ThrowIfCancellationRequested();
        if (!await _openBrowser(authorizationUri, cancellationToken).ConfigureAwait(false))
            throw new MsalClientException(MsalError.WebviewUnavailable);

        while (true)
        {
            var context = await _listener.GetContextAsync().WaitAsync(cancellationToken).ConfigureAwait(false);
            var request = context.Request;
            var url = request.Url;
            using var response = context.Response;
            var state = request.QueryString.GetValues("state");
            if (url == null || request.HttpMethod != "GET" || url.GetLeftPart(UriPartial.Path) != redirectUri.AbsoluteUri ||
                expectedState == null || state?.Length != 1 || state[0] != expectedState ||
                (request.QueryString["code"] == null && request.QueryString["error"] == null))
            {
                response.StatusCode = (int)HttpStatusCode.BadRequest;
                continue;
            }

            response.Headers["Cache-Control"] = "no-store";
            response.Headers["Referrer-Policy"] = "no-referrer";
            response.ContentType = "text/plain; charset=utf-8";
            var message = Encoding.UTF8.GetBytes(Localizer.CoreText("EntraReturnToTsdm"));
            response.ContentLength64 = message.Length;
            try
            {
                await response.OutputStream.WriteAsync(message, cancellationToken).ConfigureAwait(false);
            }
            catch (HttpListenerException)
            {
                // The authorization response is usable even if the browser closes before reading the message.
            }
            return url;
        }
    }

    public void Dispose() => _listener.Close();
}
