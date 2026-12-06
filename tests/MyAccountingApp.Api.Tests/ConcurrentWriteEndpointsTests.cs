using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MyAccountingApp.Core.Persistence;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Interfaces;
using MyAccountingApp.TestUtilities.Fakes;
using MyAccountingApp.TestUtilities.ObjectMothers;

namespace MyAccountingApp.Api.Tests;

/// <summary>
/// Requests that read a row or a file before writing it cannot undo what another request does meanwhile.
/// </summary>
public sealed class ConcurrentWriteEndpointsTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("api-concurrency-").FullName;
    private readonly InterleavingVaultService _vault = new();

    private string FilePath => Path.Combine(this._directory, "data.json");

    public void Dispose()
    {
        Directory.Delete(this._directory, recursive: true);
    }

    [Fact]
    public async Task PutTransaction_DoesNotBringBackARowDeletedWhileItRuns()
    {
        // Arrange
        CompositeTransactionRepository repo = new(this.FilePath, this._vault);
        Transaction target = TransactionObjectMother.ValidExpense();
        repo.AddOrUpdate(target);
        using ApiWebApplicationFactory factory = new();
        HttpClient client = CreateClient<ITransactionRepository>(factory, repo);
        this._vault.Interleaving.RunDuringNextRead(() => repo.Delete(target));

        // Act
        HttpResponseMessage response = await client.PutAsJsonAsync($"/api/transactions/{target.Id}", new
        {
            date = new DateTime(2026, 3, 1),
            description = "Edited",
            amount = 12.5m,
            currency = "EUR",
            category = "EXPENSE",
        });
        await this._vault.Interleaving.Competing;

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(new CompositeTransactionRepository(this.FilePath, this._vault).GetAll());
    }

    [Fact]
    public async Task PutAssetTransaction_DoesNotBringBackALotDeletedWhileItRuns()
    {
        // Arrange
        CompositePortfolioRepository repo = new(this.FilePath, this._vault);
        AssetTransaction target = AssetTransactionObjectMother.CreateBuy();
        repo.AddOrUpdate(target);
        using ApiWebApplicationFactory factory = new();
        HttpClient client = CreateClient<IPortfolioRepository>(factory, repo);
        this._vault.Interleaving.RunDuringNextRead(() => repo.Delete(target.Transaction.Id));

        // Act
        HttpResponseMessage response = await client.PutAsJsonAsync($"/api/asset-transactions/{target.Transaction.Id}", new
        {
            date = new DateTime(2026, 3, 1),
            description = "Edited",
            amount = 12.5m,
            currency = "USD",
            category = "EXPENSE",
            symbol = "AAPL",
            quantity = 3m,
            type = "Buy",
        });
        await this._vault.Interleaving.Competing;

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(new CompositePortfolioRepository(this.FilePath, this._vault).GetAllTransactions());
    }

    [Fact]
    public async Task RawCsvImport_KeepsATransactionAddedWhileItRuns()
    {
        // Arrange
        CompositeTransactionRepository repo = new(this.FilePath, this._vault);
        repo.AddOrUpdate(TransactionObjectMother.ValidIncome());
        using ApiWebApplicationFactory factory = new();
        HttpClient client = CreateClient<ITransactionRepository>(factory, repo);
        using ByteArrayContent file = new("Date,Description,Amount,Type\n2026-03-01,Imported,10,INCOME"u8.ToArray());
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        using MultipartFormDataContent form = new() { { file, "file", "raw.csv" } };
        this._vault.Interleaving.RunDuringNextRead(() => repo.AddOrUpdate(TransactionObjectMother.ValidIncome()));

        // Act
        HttpResponseMessage response = await client.PostAsync("/api/import/raw-csv", form);
        await this._vault.Interleaving.Competing;

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(3, new CompositeTransactionRepository(this.FilePath, this._vault).GetAll().Count());
    }

    private static HttpClient CreateClient<TRepository>(ApiWebApplicationFactory factory, TRepository repository)
        where TRepository : class
    {
        WebApplicationFactory<Program> withRepository = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TRepository>();
            services.AddSingleton(repository);
        }));

        return withRepository.CreateClient();
    }
}
