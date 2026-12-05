using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MyAccountingApp.Application.Services;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;
using MyAccountingApp.Domain.Interfaces;
using MyAccountingApp.Domain.ValueObjects;

namespace MyAccountingApp.Api.Tests;

/// <summary>
/// An edit changes only the fields the form sends; every other persisted field keeps its value.
/// </summary>
public class EditPreservesFieldsEndpointsTests
{
    private const string FileName = "degiro-2026.csv";
    private const string ExternalKey = "ORDER-42";
    private const decimal BrokerRate = 1.1m;

    private static readonly DateTime OriginalDate = new(2026, 8, 1, 10, 0, 0);
    private static readonly DateTime EditedDate = new(2026, 8, 3, 0, 0, 0);

    [Fact]
    public async Task PutTransaction_ShouldKeepEveryFieldTheFormDoesNotSend()
    {
        // Arrange
        using ApiWebApplicationFactory factory = new ApiWebApplicationFactory();
        HttpClient client = factory.CreateClient();
        Guid id = Guid.NewGuid();
        Guid pairId = Guid.NewGuid();
        ITransactionRepository repository = factory.Services.GetRequiredService<ITransactionRepository>();
        repository.Initialize(new[] { CreateFullTransaction(id, pairId) });

        // Act
        HttpResponseMessage response = await client.PutAsJsonAsync($"/api/transactions/{id}", new
        {
            date = EditedDate,
            description = "Edited",
            amount = 250.75m,
            currency = "CHF",
            category = "FX_CONVERSION",
        });

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Transaction stored = Assert.Single(repository.GetAll());
        AssertEdited(stored, id, 250.75m, "CHF", TransactionCategory.FX_CONVERSION);
        AssertUntouched(stored, pairId);

        using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(FileName, document.RootElement.GetProperty("source").GetString());
        Assert.Equal(pairId, document.RootElement.GetProperty("fxPairId").GetGuid());
        Assert.True(document.RootElement.GetProperty("needsReview").GetBoolean());
    }

    [Fact]
    public async Task PutTransaction_ShouldNotMarkAsReviewed_WhenCategoryChanges()
    {
        // Arrange
        using ApiWebApplicationFactory factory = new ApiWebApplicationFactory();
        HttpClient client = factory.CreateClient();
        Guid id = Guid.NewGuid();
        ITransactionRepository repository = factory.Services.GetRequiredService<ITransactionRepository>();
        repository.Initialize(new[]
        {
            new Transaction(id, OriginalDate, "Imported", new Money(100m, "EUR"), TransactionCategory.EXPENSE, FileName, needsReview: true),
        });

        // Act
        HttpResponseMessage response = await client.PutAsJsonAsync($"/api/transactions/{id}", new
        {
            date = EditedDate,
            description = "Edited",
            amount = 80m,
            currency = "EUR",
            category = "INCOME",
        });

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Transaction stored = Assert.Single(repository.GetAll());
        AssertEdited(stored, id, 80m, "EUR", TransactionCategory.INCOME);
        Assert.Equal(FileName, stored.Source);
        Assert.True(stored.NeedsReview);
    }

    [Fact]
    public async Task PutTransaction_ShouldKeepTheFxPairMatched_WhenTheDescriptionOfALegChanges()
    {
        // Arrange
        using ApiWebApplicationFactory factory = new ApiWebApplicationFactory();
        HttpClient client = factory.CreateClient();
        HttpResponseMessage created = await client.PostAsJsonAsync("/api/transactions/fx", new
        {
            date = OriginalDate,
            fromCurrency = "EUR",
            fromAmount = 100m,
            toCurrency = "USD",
            toAmount = 110m,
            rate = BrokerRate,
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        ITransactionRepository repository = factory.Services.GetRequiredService<ITransactionRepository>();
        Transaction outLeg = repository.GetAll().Single(t => t.FxLeg == FxLeg.Out);
        Guid outLegId = outLeg.Id;
        Guid pairId = outLeg.FxPairId!.Value;

        // Act
        HttpResponseMessage response = await client.PutAsJsonAsync($"/api/transactions/{outLegId}", new
        {
            date = OriginalDate,
            description = "Holiday money",
            amount = 100m,
            currency = "EUR",
            category = "FX_CONVERSION",
        });

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Transaction edited = repository.GetAll().Single(t => t.Id == outLegId);
        Assert.Equal("Holiday money", edited.Description);
        Assert.Equal(pairId, edited.FxPairId);
        Assert.Equal(FxLeg.Out, edited.FxLeg);
        Assert.Equal(BrokerRate, edited.FxBrokerRate);

        FxConversionPair pair = Assert.Single(FxConversionPairing.Group(repository.GetAll()));
        Assert.Equal(pairId, pair.PairId);
        Assert.Equal(outLegId, pair.Out.Id);
        Assert.Empty(FxConversionPairing.UnmatchedFxLegs(repository.GetAll()));
    }

    [Fact]
    public async Task PutTransaction_ShouldRejectAndLeaveTheRowUntouched_WhenAnFxLegGetsAnotherCategory()
    {
        // Arrange
        using ApiWebApplicationFactory factory = new ApiWebApplicationFactory();
        HttpClient client = factory.CreateClient();
        Guid id = Guid.NewGuid();
        Guid pairId = Guid.NewGuid();
        ITransactionRepository repository = factory.Services.GetRequiredService<ITransactionRepository>();
        repository.Initialize(new[] { CreateFullTransaction(id, pairId) });

        // Act
        HttpResponseMessage response = await client.PutAsJsonAsync($"/api/transactions/{id}", new
        {
            date = EditedDate,
            description = "Edited",
            amount = 80m,
            currency = "EUR",
            category = "EXPENSE",
        });

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Transaction stored = Assert.Single(repository.GetAll());
        Assert.Equal("Original", stored.Description);
        Assert.Equal(OriginalDate, stored.Date);
        Assert.Equal(new Money(100m, "EUR"), stored.Money);
        Assert.Equal(TransactionCategory.FX_CONVERSION, stored.Category);
        AssertUntouched(stored, pairId);
    }

    [Fact]
    public async Task PutAssetTransaction_ShouldKeepEveryFieldTheFormDoesNotSend()
    {
        // Arrange
        using ApiWebApplicationFactory factory = new ApiWebApplicationFactory();
        HttpClient client = factory.CreateClient();
        Guid id = Guid.NewGuid();
        Guid pairId = Guid.NewGuid();
        IPortfolioRepository repository = factory.Services.GetRequiredService<IPortfolioRepository>();
        repository.Initialize(new[]
        {
            new AssetTransaction(CreateFullTransaction(id, pairId), "AAPL", 2m, AssetTransactionType.Buy, "lots-2026.csv"),
        });

        // Act
        HttpResponseMessage response = await client.PutAsJsonAsync($"/api/asset-transactions/{id}", new
        {
            date = EditedDate,
            description = "Edited",
            amount = 300m,
            currency = "USD",
            category = "FX_CONVERSION",
            symbol = "MSFT",
            quantity = 5m,
            type = "Sell",
        });

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssetTransaction stored = Assert.Single(repository.GetAllTransactions());
        AssertEdited(stored.Transaction, id, 300m, "USD", TransactionCategory.FX_CONVERSION);
        AssertUntouched(stored.Transaction, pairId);
        Assert.Equal("MSFT", stored.Symbol);
        Assert.Equal(5m, stored.Quantity);
        Assert.Equal(AssetTransactionType.Sell, stored.Type);
        Assert.Equal("lots-2026.csv", stored.Source);

        using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("lots-2026.csv", document.RootElement.GetProperty("source").GetString());
    }

    [Fact]
    public async Task PutOptionTransaction_ShouldKeepEveryFieldTheFormDoesNotSend()
    {
        // Arrange
        using ApiWebApplicationFactory factory = new ApiWebApplicationFactory();
        HttpClient client = factory.CreateClient();
        Guid id = Guid.NewGuid();
        Guid pairId = Guid.NewGuid();
        IOptionTransactionRepository repository = factory.Services.GetRequiredService<IOptionTransactionRepository>();
        repository.Initialize(new[]
        {
            new OptionTransaction(CreateFullTransaction(id, pairId), "AAPL 18SEP26 200 C", "US0378331005", 2m, AssetTransactionType.Buy),
        });

        // Act
        HttpResponseMessage response = await client.PutAsJsonAsync($"/api/option-transactions/{id}", new
        {
            date = EditedDate,
            description = "Edited",
            amount = 45.5m,
            currency = "USD",
            category = "DIVESTMENT",
            symbol = "AAPL 18SEP26 210 C",
            isin = "US0000000001",
            quantity = 3m,
            type = "Sell",
        });

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        OptionTransaction stored = Assert.Single(repository.GetAll());
        AssertEdited(stored.Transaction, id, 45.5m, "USD", TransactionCategory.DIVESTMENT);
        AssertUntouched(stored.Transaction, pairId);
        Assert.Equal("AAPL 18SEP26 210 C", stored.Symbol);
        Assert.Equal("US0000000001", stored.Isin);
        Assert.Equal(3m, stored.Quantity);
        Assert.Equal(AssetTransactionType.Sell, stored.Type);
    }

    private static Transaction CreateFullTransaction(Guid id, Guid pairId) => new(
        id,
        OriginalDate,
        "Original",
        new Money(100m, "EUR"),
        TransactionCategory.FX_CONVERSION,
        FileName,
        pairId,
        FxLeg.Out,
        BrokerRate,
        ExternalKey,
        needsReview: true);

    private static void AssertEdited(Transaction stored, Guid id, decimal amount, string currency, TransactionCategory category)
    {
        Assert.Equal(id, stored.Id);
        Assert.Equal(EditedDate, stored.Date);
        Assert.Equal("Edited", stored.Description);
        Assert.Equal(new Money(amount, currency), stored.Money);
        Assert.Equal(category, stored.Category);
    }

    private static void AssertUntouched(Transaction stored, Guid pairId)
    {
        Assert.Equal(FileName, stored.Source);
        Assert.Equal(pairId, stored.FxPairId);
        Assert.Equal(FxLeg.Out, stored.FxLeg);
        Assert.Equal(BrokerRate, stored.FxBrokerRate);
        Assert.Equal(ExternalKey, stored.FxExternalKey);
        Assert.True(stored.NeedsReview);
    }
}
