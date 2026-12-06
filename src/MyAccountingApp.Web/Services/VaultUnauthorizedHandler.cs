using System.Net;
using Microsoft.AspNetCore.Components;

namespace MyAccountingApp.Web.Services;

/// <summary>
/// The one place that handles a locked vault: any 401 from the API sends the user to the unlock screen,
/// remembering the page they were on, and the call that got it never answers. Whoever was waiting for the
/// response is left on the page being replaced, so no page shows an error for it.
/// </summary>
public class VaultUnauthorizedHandler : DelegatingHandler
{
    private readonly NavigationManager _navigation;
    private int _redirecting;

    public VaultUnauthorizedHandler(NavigationManager navigation)
    {
        this._navigation = navigation;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        HttpResponseMessage response = await base.SendAsync(request, cancellationToken);
        if (response.StatusCode != HttpStatusCode.Unauthorized)
        {
            return response;
        }

        // Several calls of the same page usually fail together: only the first one navigates.
        if (Interlocked.Exchange(ref this._redirecting, 1) == 0)
        {
            this._navigation.NavigateTo(UnlockRedirect.BuildUnlockUrl(this._navigation.ToBaseRelativePath(this._navigation.Uri)));
        }

        response.Dispose();

        // Not tied to the cancellation token on purpose: when the request times out nobody must see an error
        // on the unlock screen for a page that is already gone.
        await Task.Delay(Timeout.Infinite);
        throw new InvalidOperationException("Unreachable: the wait above never ends.");
    }
}
