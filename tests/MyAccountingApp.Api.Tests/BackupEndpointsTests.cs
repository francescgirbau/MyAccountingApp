using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;
using MyAccountingApp.Domain.Interfaces;
using MyAccountingApp.Domain.ValueObjects;

namespace MyAccountingApp.Api.Tests;

public class BackupEndpointsTests
{
    [Fact]
    public async Task Backup_ShouldExportJson()
    {
        // Arrange
        using ApiWebApplicationFactory factory = new ApiWebApplicationFactory();
        HttpClient client = factory.CreateClient();

        // Act
        HttpResponseMessage response = await client.GetAsync("/api/backup");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.True(document.RootElement.TryGetProperty("transactions", out _));
    }

    [Fact]
    public async Task Backup_ShouldRestore_WhenBodyValid()
    {
        // Arrange
        using ApiWebApplicationFactory factory = new ApiWebApplicationFactory();
        HttpClient client = factory.CreateClient();
        string body = """{"transactions":[],"assetTransactions":[],"optionTransactions":[]}""";

        // Act
        HttpResponseMessage response = await client.PostAsync("/api/backup", new StringContent(body, Encoding.UTF8, "application/json"));

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Contains("Restored", document.RootElement.GetProperty("message").GetString());
    }

    [Fact]
    public async Task Backup_ShouldKeepLotSource_WhenExportedBackupIsRestored()
    {
        // Arrange
        using ApiWebApplicationFactory factory = new ApiWebApplicationFactory();
        HttpClient client = factory.CreateClient();
        IPortfolioRepository portfolio = factory.Services.GetRequiredService<IPortfolioRepository>();
        Transaction transaction = new Transaction(new DateTime(2024, 2, 12), "Compra fictícia", new Money(100m, "EUR"), TransactionCategory.INVESTMENT);
        portfolio.AddOrUpdate(new AssetTransaction(transaction, "FAKE", 2m, AssetTransactionType.Buy, "broker-fictici-2024.csv"));
        byte[] exported = await client.GetByteArrayAsync("/api/backup");
        portfolio.Initialize(new List<AssetTransaction>());

        // Act
        HttpResponseMessage response = await client.PostAsync("/api/backup", new ByteArrayContent(exported));

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("broker-fictici-2024.csv", Assert.Single(portfolio.GetAllTransactions()).Source);
    }

    [Fact]
    public async Task Backup_ShouldReturnBadRequest_WhenTransactionsMissing()
    {
        // Arrange
        using ApiWebApplicationFactory factory = new ApiWebApplicationFactory();
        HttpClient client = factory.CreateClient();
        string body = """{"assetTransactions":[]}""";

        // Act
        HttpResponseMessage response = await client.PostAsync("/api/backup", new StringContent(body, Encoding.UTF8, "application/json"));

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Backup_ShouldReturnBadRequest_WhenJsonInvalid()
    {
        // Arrange
        using ApiWebApplicationFactory factory = new ApiWebApplicationFactory();
        HttpClient client = factory.CreateClient();

        // Act
        HttpResponseMessage response = await client.PostAsync("/api/backup", new StringContent("not json", Encoding.UTF8, "application/json"));

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
