using Microsoft.Extensions.Primitives;
using Microsoft.Net.Http.Headers;

namespace MyAccountingApp.Api;

/// <summary>
/// Decides whether a request is a write sent by a page of another origin. The API carries no
/// per-request credentials: once the vault is unlocked, any page open in the browser can send
/// a "simple" POST (no preflight) that takes effect even though the page cannot read the
/// response. The browser declares where a request comes from in the Origin and Sec-Fetch-Site
/// headers, which page scripts cannot forge. A client that sends neither (curl, scripts) is
/// not a browser acting on behalf of a foreign page and is let through.
/// </summary>
public static class CrossOriginWritePolicy
{
    private const string FetchSiteHeader = "Sec-Fetch-Site";

    public static bool IsForbidden(HttpRequest request)
    {
        if (!request.Path.StartsWithSegments("/api") || IsReadOnly(request.Method))
        {
            return false;
        }

        if (request.Headers.TryGetValue(HeaderNames.Origin, out StringValues origin) &&
            !string.Equals(origin.ToString(), $"{request.Scheme}://{request.Host.Value}", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // "same-site" is rejected too: another port on localhost is the same site but another origin.
        return request.Headers.TryGetValue(FetchSiteHeader, out StringValues fetchSite) &&
            !string.Equals(fetchSite.ToString(), "same-origin", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(fetchSite.ToString(), "none", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsReadOnly(string method)
    {
        return HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method);
    }
}
