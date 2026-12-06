using System.Net;
using Microsoft.AspNetCore.Components;
using MyAccountingApp.Web.Services;

namespace MyAccountingApp.Web.Tests.Services;

public class VaultUnauthorizedHandlerTests
{
    [Fact]
    public async Task Unauthorized_SendsTheUserToUnlockRememberingThePage_AndNeverAnswersTheCaller()
    {
        RecordingNavigation navigation = new("http://localhost/", "http://localhost/accounts");
        using HttpMessageInvoker invoker = Invoker(navigation, HttpStatusCode.Unauthorized);

        Task<HttpResponseMessage> call = invoker.SendAsync(new HttpRequestMessage(HttpMethod.Get, "http://localhost/api/accounts"), CancellationToken.None);
        Task finished = await Task.WhenAny(call, Task.Delay(200));

        Assert.NotSame(call, finished);
        Assert.Equal(new[] { "/unlock?returnUrl=%2Faccounts" }, navigation.Visited);
    }

    [Fact]
    public async Task SeveralUnauthorizedCalls_NavigateOnlyOnce()
    {
        RecordingNavigation navigation = new("http://localhost/", "http://localhost/accounts");
        using HttpMessageInvoker invoker = Invoker(navigation, HttpStatusCode.Unauthorized);

        _ = invoker.SendAsync(new HttpRequestMessage(HttpMethod.Get, "http://localhost/api/accounts"), CancellationToken.None);
        _ = invoker.SendAsync(new HttpRequestMessage(HttpMethod.Get, "http://localhost/api/accounts/rules"), CancellationToken.None);
        await Task.Delay(100);

        Assert.Single(navigation.Visited);
    }

    [Fact]
    public async Task Unauthorized_FromTheHomePage_GoesToPlainUnlock()
    {
        RecordingNavigation navigation = new("http://localhost/", "http://localhost/");
        using HttpMessageInvoker invoker = Invoker(navigation, HttpStatusCode.Unauthorized);

        _ = invoker.SendAsync(new HttpRequestMessage(HttpMethod.Get, "http://localhost/api/net-worth"), CancellationToken.None);
        await Task.Delay(100);

        Assert.Equal(new[] { "/unlock" }, navigation.Visited);
    }

    [Theory]
    [InlineData(HttpStatusCode.OK)]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task OtherStatuses_PassThroughUntouched(HttpStatusCode status)
    {
        RecordingNavigation navigation = new("http://localhost/", "http://localhost/accounts");
        using HttpMessageInvoker invoker = Invoker(navigation, status);

        HttpResponseMessage response = await invoker.SendAsync(new HttpRequestMessage(HttpMethod.Get, "http://localhost/api/accounts"), CancellationToken.None);

        Assert.Equal(status, response.StatusCode);
        Assert.Empty(navigation.Visited);
    }

    private static HttpMessageInvoker Invoker(NavigationManager navigation, HttpStatusCode status)
    {
        VaultUnauthorizedHandler handler = new(navigation) { InnerHandler = new StubHandler(status) };
        return new HttpMessageInvoker(handler);
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly HttpStatusCode _status;

        public StubHandler(HttpStatusCode status)
        {
            this._status = status;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(this._status));
    }

    private sealed class RecordingNavigation : NavigationManager
    {
        public RecordingNavigation(string baseUri, string uri)
        {
            this.Initialize(baseUri, uri);
        }

        public List<string> Visited { get; } = new();

        protected override void NavigateToCore(string uri, NavigationOptions options)
        {
            this.Visited.Add(uri);
        }
    }
}
