using Microsoft.AspNetCore.Components.WebAssembly.Http;

namespace Trasy.Web.Services;

/// <summary>
/// Adds browser credentials (the HttpOnly auth cookie) to every API request (README 6.4).
/// </summary>
public class CookieHandler : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        request.SetBrowserRequestCredentials(BrowserRequestCredentials.Include);
        request.Headers.Add("X-Requested-With", "XMLHttpRequest");
        return base.SendAsync(request, cancellationToken);
    }
}
