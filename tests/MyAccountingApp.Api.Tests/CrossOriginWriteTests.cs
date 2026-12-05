using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MyAccountingApp.Domain.Interfaces;
using MyAccountingApp.TestUtilities.ObjectMothers;

namespace MyAccountingApp.Api.Tests;

/// <summary>
/// A page of another origin open in the same browser must not be able to modify data, neither
/// with a "simple" request (no preflight, so CORS never gets a say) nor through DNS rebinding.
/// </summary>
public class CrossOriginWriteTests
{
    private const string ForeignOrigin = "https://evil.example";

    [Theory]
    [InlineData("POST", "/api/data/reset")]
    [InlineData("POST", "/API/Data/Reset")]
    [InlineData("POST", "/api/backup")]
    [InlineData("POST", "/api/import")]
    [InlineData("POST", "/api/import/upload")]
    [InlineData("POST", "/api/import/raw-csv")]
    [InlineData("POST", "/api/auth/setup")]
    [InlineData("POST", "/api/auth/unlock")]
    [InlineData("POST", "/api/auth/lock")]
    [InlineData("POST", "/api/portfolio/refresh-prices")]
    [InlineData("POST", "/api/data-quality/transfer-matches/recalculate")]
    [InlineData("POST", "/api/data-quality/sync-missing-fx")]
    [InlineData("POST", "/api/conversions/sync")]
    [InlineData("POST", "/api/conversions/process-pending")]
    [InlineData("PUT", "/api/transactions/00000000-0000-0000-0000-000000000001")]
    [InlineData("PATCH", "/api/transactions/batch")]
    [InlineData("DELETE", "/api/transactions/year/2026")]
    public async Task Write_FromAForeignPage_ShouldBeForbidden(string method, string path)
    {
        // Arrange
        using ApiWebApplicationFactory factory = new ApiWebApplicationFactory();
        HttpClient client = factory.CreateClient();
        using HttpRequestMessage request = CreateRequest(new HttpMethod(method), path, ForeignOrigin, "cross-site");

        // Act
        HttpResponseMessage response = await client.SendAsync(request);

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Reset_FromAForeignPage_ShouldKeepTheData()
    {
        // Arrange
        using ApiWebApplicationFactory factory = new ApiWebApplicationFactory();
        HttpClient client = factory.CreateClient();
        ITransactionRepository repository = SeedOneTransaction(factory);
        using HttpRequestMessage request = CreateRequest(HttpMethod.Post, "/api/data/reset", ForeignOrigin, null);

        // Act
        HttpResponseMessage response = await client.SendAsync(request);

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Single(repository.GetAll());
    }

    [Fact]
    public async Task BackupRestore_AsTextPlainFromAForeignPage_ShouldKeepTheData()
    {
        // Arrange
        using ApiWebApplicationFactory factory = new ApiWebApplicationFactory();
        HttpClient client = factory.CreateClient();
        ITransactionRepository repository = SeedOneTransaction(factory);
        using HttpRequestMessage request = CreateRequest(HttpMethod.Post, "/api/backup", ForeignOrigin, "cross-site");
        request.Content = new StringContent("""{"transactions":[]}""", Encoding.UTF8, "text/plain");

        // Act
        HttpResponseMessage response = await client.SendAsync(request);

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Single(repository.GetAll());
    }

    [Fact]
    public async Task RawCsvImport_FromAForeignPage_ShouldNotAddRows()
    {
        // Arrange
        using ApiWebApplicationFactory factory = new ApiWebApplicationFactory();
        HttpClient client = factory.CreateClient();
        using MultipartFormDataContent content = new();
        content.Add(new StringContent("Date,Description,Amount,Type\n2026-08-01,Injected,10.5,Expense\n", Encoding.UTF8, "text/csv"), "file", "evil.csv");
        using HttpRequestMessage request = CreateRequest(HttpMethod.Post, "/api/import/raw-csv", ForeignOrigin, "cross-site");
        request.Content = content;

        // Act
        HttpResponseMessage response = await client.SendAsync(request);

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(factory.Services.GetRequiredService<ITransactionRepository>().GetAll());
    }

    [Fact]
    public async Task Lock_FromAForeignPage_ShouldLeaveTheVaultUnlocked()
    {
        // Arrange
        using ApiWebApplicationFactory factory = new ApiWebApplicationFactory();
        HttpClient client = factory.CreateClient();
        HttpResponseMessage setup = await client.PostAsJsonAsync("/api/auth/setup", new { password = "testpassword123" });
        Assert.Equal(HttpStatusCode.OK, setup.StatusCode);
        using HttpRequestMessage request = CreateRequest(HttpMethod.Post, "/api/auth/lock", ForeignOrigin, "cross-site");

        // Act
        HttpResponseMessage response = await client.SendAsync(request);

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        using JsonDocument status = JsonDocument.Parse(await client.GetStringAsync("/api/auth/status"));
        Assert.True(status.RootElement.GetProperty("isUnlocked").GetBoolean());
    }

    [Theory]
    [InlineData(ForeignOrigin, null)]
    [InlineData("null", null)]
    [InlineData("http://localhost:3000", null)]
    [InlineData("https://localhost", null)]
    [InlineData("http://127.0.0.1", null)]
    [InlineData("http://localhost.evil.example", null)]
    [InlineData(null, "cross-site")]
    [InlineData(null, "same-site")]
    [InlineData(ForeignOrigin, "same-origin")]
    [InlineData("http://localhost", "cross-site")]
    public async Task Write_ShouldBeForbidden_WhenAnyHeaderDeclaresAnotherOrigin(string? origin, string? fetchSite)
    {
        // Arrange
        using ApiWebApplicationFactory factory = new ApiWebApplicationFactory();
        HttpClient client = factory.CreateClient();
        ITransactionRepository repository = SeedOneTransaction(factory);
        using HttpRequestMessage request = CreateRequest(HttpMethod.Post, "/api/data/reset", origin, fetchSite);

        // Act
        HttpResponseMessage response = await client.SendAsync(request);

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Single(repository.GetAll());
    }

    [Theory]
    [InlineData("http://localhost:5000", "http://localhost:5000", "same-origin")]
    [InlineData("http://127.0.0.1:8080", "http://127.0.0.1:8080", "same-origin")]
    [InlineData("http://localhost:8080", "http://localhost:8080", null)]
    [InlineData("http://localhost:5000", null, "same-origin")]
    [InlineData("http://localhost:5000", null, "none")]
    [InlineData("http://localhost:5000", null, null)]
    public async Task Write_FromTheOwnOriginOrANonBrowserClient_ShouldBeApplied(string apiUrl, string? origin, string? fetchSite)
    {
        // Arrange
        using ApiWebApplicationFactory factory = new ApiWebApplicationFactory();
        HttpClient client = factory.CreateClient();
        ITransactionRepository repository = SeedOneTransaction(factory);
        using HttpRequestMessage request = CreateRequest(HttpMethod.Post, $"{apiUrl}/api/data/reset", origin, fetchSite);

        // Act
        HttpResponseMessage response = await client.SendAsync(request);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(repository.GetAll());
    }

    [Fact]
    public async Task Read_FromACrossSiteNavigation_ShouldNotBeForbidden()
    {
        // Arrange
        using ApiWebApplicationFactory factory = new ApiWebApplicationFactory();
        HttpClient client = factory.CreateClient();
        using HttpRequestMessage request = CreateRequest(HttpMethod.Get, "/api/health", null, "cross-site");

        // Act
        HttpResponseMessage response = await client.SendAsync(request);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("http://evil.example")]
    [InlineData("http://evil.example:5000")]
    [InlineData("http://localhost.evil.example:5000")]
    public async Task Request_ForAForeignHost_ShouldBeRejected(string apiUrl)
    {
        // Arrange: with DNS rebinding the foreign page is "same origin" as far as the browser knows.
        using ApiWebApplicationFactory factory = new ApiWebApplicationFactory();
        HttpClient client = factory.CreateClient();
        ITransactionRepository repository = SeedOneTransaction(factory);
        using HttpRequestMessage write = CreateRequest(HttpMethod.Post, $"{apiUrl}/api/data/reset", apiUrl, "same-origin");

        // Act
        HttpResponseMessage readResponse = await client.GetAsync($"{apiUrl}/api/transactions");
        HttpResponseMessage writeResponse = await client.SendAsync(write);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, readResponse.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, writeResponse.StatusCode);
        Assert.Single(repository.GetAll());
    }

    [Theory]
    [InlineData("http://localhost:5000")]
    [InlineData("http://localhost:8080")]
    [InlineData("http://127.0.0.1:8080")]
    public async Task Request_ForALocalHost_ShouldBeServed(string apiUrl)
    {
        // Arrange
        using ApiWebApplicationFactory factory = new ApiWebApplicationFactory();
        HttpClient client = factory.CreateClient();

        // Act
        HttpResponseMessage response = await client.GetAsync($"{apiUrl}/api/transactions");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static HttpRequestMessage CreateRequest(HttpMethod method, string url, string? origin, string? fetchSite)
    {
        HttpRequestMessage request = new HttpRequestMessage(method, url);

        if (origin is not null)
        {
            request.Headers.Add("Origin", origin);
        }

        if (fetchSite is not null)
        {
            request.Headers.Add("Sec-Fetch-Site", fetchSite);
        }

        return request;
    }

    private static ITransactionRepository SeedOneTransaction(ApiWebApplicationFactory factory)
    {
        ITransactionRepository repository = factory.Services.GetRequiredService<ITransactionRepository>();
        repository.Initialize(new[] { TransactionObjectMother.ValidIncome() });
        return repository;
    }
}
