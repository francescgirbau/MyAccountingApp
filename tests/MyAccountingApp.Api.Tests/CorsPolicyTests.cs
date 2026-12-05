using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Hosting;

namespace MyAccountingApp.Api.Tests;

/// <summary>
/// The Web is always served from the same origin as the API calls it makes, so the API
/// grants cross-origin access to nobody, not even in Development (where it works on the
/// real, unlocked data).
/// </summary>
public class CorsPolicyTests
{
    private const string AllowOriginHeader = "Access-Control-Allow-Origin";

    [Theory]
    [InlineData("https://evil.example")]
    [InlineData("http://localhost:3000")]
    [InlineData("http://localhost:5181")]
    [InlineData("null")]
    public async Task Get_FromAnotherOrigin_ShouldNotAllowTheOrigin(string origin)
    {
        // Arrange
        using ApiWebApplicationFactory factory = new ApiWebApplicationFactory();
        HttpClient client = CreateDevelopmentClient(factory);
        using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, "/api/transactions");
        request.Headers.Add("Origin", origin);

        // Act
        HttpResponseMessage response = await client.SendAsync(request);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(response.Headers.Contains(AllowOriginHeader));
    }

    [Theory]
    [InlineData("/api/transactions", "POST")]
    [InlineData("/api/transactions/00000000-0000-0000-0000-000000000001", "PUT")]
    [InlineData("/api/transactions/00000000-0000-0000-0000-000000000001", "DELETE")]
    [InlineData("/api/auth/unlock", "POST")]
    [InlineData("/api/backup", "POST")]
    public async Task Preflight_FromAnotherOrigin_ShouldBeRejected(string path, string method)
    {
        // Arrange
        using ApiWebApplicationFactory factory = new ApiWebApplicationFactory();
        HttpClient client = CreateDevelopmentClient(factory);
        using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Options, path);
        request.Headers.Add("Origin", "https://evil.example");
        request.Headers.Add("Access-Control-Request-Method", method);
        request.Headers.Add("Access-Control-Request-Headers", "content-type");

        // Act
        HttpResponseMessage response = await client.SendAsync(request);

        // Assert
        Assert.False(response.IsSuccessStatusCode);
        Assert.False(response.Headers.Contains(AllowOriginHeader));
        Assert.False(response.Headers.Contains("Access-Control-Allow-Methods"));
    }

    private static HttpClient CreateDevelopmentClient(ApiWebApplicationFactory factory)
    {
        return factory
            .WithWebHostBuilder(builder => builder.UseEnvironment(Environments.Development))
            .CreateClient();
    }
}
