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
    public async Task Backup_ShouldRefuseToExport_WhenThereIsNoVault_AndNeverSendClearText()
    {
        // Arrange
        using ApiWebApplicationFactory factory = new ApiWebApplicationFactory();
        HttpClient client = factory.CreateClient();
        factory.Services.GetRequiredService<ITransactionRepository>()
            .AddOrUpdate(new Transaction(new DateTime(2024, 2, 12), "Descripció secreta", new Money(10m, "EUR"), TransactionCategory.EXPENSE));

        // Act
        HttpResponseMessage response = await client.GetAsync("/api/backup");

        // Assert
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        string body = await response.Content.ReadAsStringAsync();
        Assert.Contains("vault unlocked", body);
        Assert.DoesNotContain("secreta", body);
        Assert.Null(response.Content.Headers.ContentDisposition);
    }

    [Fact]
    public async Task Backup_ShouldExportTheBinFile_WithADatedName()
    {
        // Arrange
        using ApiWebApplicationFactory factory = new ApiWebApplicationFactory();
        HttpClient client = factory.CreateClient();
        await client.PostAsJsonAsync("/api/auth/setup", new { password = "testpassword123" });

        // Act
        HttpResponseMessage response = await client.GetAsync("/api/backup");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        string? fileName = response.Content.Headers.ContentDisposition?.FileName;
        Assert.Matches(@"^myaccounting-backup-\d{8}-\d{4}\.bin$", fileName);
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
        Assert.Equal(1, document.RootElement.GetProperty("version").GetInt32());
        Assert.Equal(JsonValueKind.Null, document.RootElement.GetProperty("loans").ValueKind);
        Assert.Equal(JsonValueKind.Null, document.RootElement.GetProperty("previousCopy").ValueKind);
    }

    [Fact]
    public async Task Backup_ShouldKeepLotSource_WhenExportedBackupIsRestored()
    {
        // Arrange
        using ApiWebApplicationFactory factory = new ApiWebApplicationFactory();
        HttpClient client = factory.CreateClient();
        await client.PostAsJsonAsync("/api/auth/setup", new { password = "testpassword123" });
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
