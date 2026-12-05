using System.Text.Json;
using MyAccountingApp.Core.Persistence;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;
using MyAccountingApp.Domain.ValueObjects;

namespace MyAccountingApp.Core.Tests.Golden;

/// <summary>
/// What each repository does today with duplicated rows and truncated files (docs/MIGRATION.md,
/// "Implicit healing"). These tests describe the current behaviour, including the cases that lose data
/// (see docs/BACKLOG.md): changing any of them must be a conscious decision.
/// </summary>
public class ImplicitHealingGoldenTests : GoldenTestBase
{
    [Fact]
    public void Transactions_DuplicateIds_KeepTheLastOccurrenceAndRewriteTheFile()
    {
        string path = this.CopySample("transactions", "duplicate-ids.json", "transactions.json");

        List<Transaction> rows = new JsonTransactionRepository(path).GetAll().ToList();

        Assert.Equal(new[] { "Fila unica", "Versio nova" }, rows.Select(r => r.Description));
        Assert.Equal(new Money(30m, "USD"), rows[1].Money);
        Assert.Equal(2, CountStoredRows(path));
        Assert.DoesNotContain("Versio antiga", File.ReadAllText(path));
    }

    [Fact]
    public void Transactions_CutBeforeANestedObject_RecoverCompleteRowsAndRewriteTheFile()
    {
        string path = this.CopySample("transactions", "truncated-before-nested-object.json", "transactions.json");

        Transaction row = Assert.Single(new JsonTransactionRepository(path).GetAll());

        Assert.Equal("Fila sencera", row.Description);
        Assert.Equal(1, CountStoredRows(path));
    }

    [Fact]
    public void Transactions_CutAfterANestedObject_LoadEmptyAndTheNextWriteDropsEveryRow()
    {
        string path = this.CopySample("transactions", "truncated-after-nested-object.json", "transactions.json");
        string original = File.ReadAllText(path);
        JsonTransactionRepository repository = new(path);

        Assert.Empty(repository.GetAll());
        Assert.Equal(original, File.ReadAllText(path));

        repository.AddOrUpdate(new Transaction(new DateTime(2024, 2, 1), "Fila posterior", new Money(5m, "EUR"), TransactionCategory.EXPENSE));

        Assert.Equal(1, CountStoredRows(path));
        Assert.DoesNotContain("Fila sencera", File.ReadAllText(path));
    }

    [Fact]
    public void Portfolio_DuplicateIds_AreAllKept()
    {
        string path = this.CopySample("portfolio", "duplicate-ids.json", "portfolio.json");

        List<AssetTransaction> lots = new JsonPortfolioRepository(path).GetAllTransactions().ToList();

        Assert.Equal(new[] { 1m, 2m }, lots.Select(l => l.Quantity));
    }

    [Fact]
    public void Portfolio_CutBeforeANestedObject_RecoversCompleteLotsAndRewritesTheFile()
    {
        string path = this.CopySample("portfolio", "truncated-before-nested-object.json", "portfolio.json");

        AssetTransaction lot = Assert.Single(new JsonPortfolioRepository(path).GetAllTransactions());

        Assert.Equal("Lot sencer", lot.Transaction.Description);
        Assert.Equal(1, CountStoredRows(path));
    }

    [Fact]
    public void Portfolio_CutAfterANestedObject_LoadsEmptyAndLeavesTheFile()
    {
        string path = this.CopySample("portfolio", "truncated-after-nested-object.json", "portfolio.json");
        string original = File.ReadAllText(path);

        Assert.Empty(new JsonPortfolioRepository(path).GetAllTransactions());
        Assert.Equal(original, File.ReadAllText(path));
    }

    [Fact]
    public void MarketQuotes_DuplicateSymbolAndDay_KeepTheNewestAndRewriteTheFile()
    {
        string path = this.CopySample("market_quotes", "duplicate-symbol-day.json", "market_quotes.json");

        IReadOnlyList<MarketQuote> quotes = new JsonMarketQuoteRepository(path).GetAll();

        Assert.Equal(new[] { "nou", "unic" }, quotes.Select(q => q.Provider));
        Assert.Equal(new Money(11m, "USD"), quotes[0].Price);
        Assert.Equal(2, CountStoredRows(path));
    }

    [Fact]
    public void MarketQuotes_CutBeforeANestedObject_RecoverCompleteQuotesAndRewriteTheFile()
    {
        string path = this.CopySample("market_quotes", "truncated-before-nested-object.json", "market_quotes.json");

        MarketQuote quote = Assert.Single(new JsonMarketQuoteRepository(path).GetAll());

        Assert.Equal(new Money(9m, "USD"), quote.Price);
        Assert.Equal(1, CountStoredRows(path));
    }

    [Fact]
    public void MarketQuotes_CutAfterANestedObject_LoadEmptyAndLeaveTheFile()
    {
        string path = this.CopySample("market_quotes", "truncated-after-nested-object.json", "market_quotes.json");
        string original = File.ReadAllText(path);

        Assert.Empty(new JsonMarketQuoteRepository(path).GetAll());
        Assert.Equal(original, File.ReadAllText(path));
    }

    [Fact]
    public void Options_DuplicateIds_AreAllKept()
    {
        string path = this.CopySample("options", "duplicate-ids.json", "options.json");

        Assert.Equal(new[] { 1m, 2m }, new JsonOptionTransactionRepository(path).GetAll().Select(o => o.Quantity));
    }

    [Fact]
    public void Options_Truncated_LoadEmptyAndTheNextWriteDropsEveryRow()
    {
        string path = this.CopySample("options", "truncated.json", "options.json");
        string original = File.ReadAllText(path);
        JsonOptionTransactionRepository repository = new(path);

        Assert.Empty(repository.GetAll());
        Assert.Equal(original, File.ReadAllText(path));

        Transaction transaction = new(new DateTime(2024, 2, 1), "Opcio posterior", new Money(5m, "USD"), TransactionCategory.INVESTMENT);
        repository.Add(new OptionTransaction(transaction, "NEW", string.Empty, 1m, AssetTransactionType.Buy));

        Assert.Equal("NEW", Assert.Single(repository.GetAll()).Symbol);
    }

    [Fact]
    public void Loans_DuplicateIds_AreAllKeptAndLookupReturnsTheFirst()
    {
        string path = this.CopySample("loans", "duplicate-ids.json", "loans.json");
        JsonLoanRepository repository = new(path);

        Assert.Equal(2, repository.GetAll().Count());
        Loan? found = repository.GetById(Guid.Parse("52000000-0000-0000-0000-000000000001"));
        Assert.Equal("Primera", found?.Counterparty);
    }

    [Fact]
    public void Loans_Truncated_LoadEmptyAndTheNextWriteDropsEveryRow()
    {
        string path = this.CopySample("loans", "truncated.json", "loans.json");
        string original = File.ReadAllText(path);
        JsonLoanRepository repository = new(path);

        Assert.Empty(repository.GetAll());
        Assert.Equal(original, File.ReadAllText(path));

        repository.Add(new Loan(Guid.NewGuid(), "Posterior", LoanDirection.Lent, new Money(5m, "EUR"), new DateTime(2024, 2, 1)));

        Assert.Equal("Posterior", Assert.Single(repository.GetAll()).Counterparty);
    }

    [Fact]
    public void LoanMovements_DuplicateIds_AreAllKept()
    {
        string path = this.CopySample("loan-movements", "duplicate-ids.json", "loan-movements.json");

        Assert.Equal(new[] { 10m, 20m }, new JsonLoanMovementRepository(path).GetAll().Select(m => m.Transaction.Money.Amount));
    }

    [Fact]
    public void LoanMovements_Truncated_LoadEmptyAndTheNextWriteDropsEveryRow()
    {
        string path = this.CopySample("loan-movements", "truncated.json", "loan-movements.json");
        string original = File.ReadAllText(path);
        JsonLoanMovementRepository repository = new(path);

        Assert.Empty(repository.GetAll());
        Assert.Equal(original, File.ReadAllText(path));

        Transaction transaction = new(new DateTime(2024, 2, 1), "Moviment posterior", new Money(5m, "EUR"), TransactionCategory.LOAN_IN);
        repository.Add(new LoanMovement(Guid.NewGuid(), Guid.NewGuid(), transaction, LoanMovementType.Disbursement));

        Assert.Equal("Moviment posterior", Assert.Single(repository.GetAll()).Transaction.Description);
    }

    [Fact]
    public void Conversions_DuplicateDates_AreAllKeptAndLookupReturnsTheFirst()
    {
        string path = this.CopySample("conversions", "duplicate-dates.json", "conversions.json");
        CompositeConversionRepository repository = new(path);

        Assert.Equal(2, repository.GetAll().Count());
        Conversion? found = repository.GetByDate(new DateTime(2024, 1, 1));
        Assert.Equal(1.10m, found?.Quotes[Currencies.USD]);
    }

    [Fact]
    public void Conversions_Truncated_ThrowAndLeaveTheFile()
    {
        string path = this.CopySample("conversions", "truncated.json", "conversions.json");
        string original = File.ReadAllText(path);

        Assert.ThrowsAny<JsonException>(() => new JsonConversionRepository(path).GetAll());
        Assert.ThrowsAny<JsonException>(() => new CompositeConversionRepository(path));
        Assert.Equal(original, File.ReadAllText(path));
    }

    [Fact]
    public void PendingWork_LegacyFormat_IsRewrittenJustByLoadingIt()
    {
        string path = this.CopySample("pending_conversions", "legacy-conversion-requests.json", "pending_conversions.json");

        _ = new JsonPendingWorkRepository(path).GetAll();

        using JsonDocument stored = JsonDocument.Parse(File.ReadAllText(path));
        Assert.False(stored.RootElement[0].TryGetProperty("Date", out _));
        Assert.Equal("CurrencyRate", stored.RootElement[0].GetProperty("Operation").GetString());
    }

    [Fact]
    public void PendingWork_DuplicateIds_AreAllKept()
    {
        string path = this.CopySample("pending_conversions", "duplicate-ids.json", "pending_conversions.json");

        Assert.Equal(
            new[] { PendingStatus.Pending, PendingStatus.Failed },
            new JsonPendingWorkRepository(path).GetAll().Select(r => r.Status));
    }

    [Fact]
    public void PendingWork_Truncated_ThrowsAndLeavesTheFile()
    {
        string path = this.CopySample("pending_conversions", "truncated.json", "pending_conversions.json");
        string original = File.ReadAllText(path);

        Assert.ThrowsAny<JsonException>(() => new JsonPendingWorkRepository(path).GetAll());
        Assert.Equal(original, File.ReadAllText(path));
    }

    [Fact]
    public void ApiQuota_Truncated_ThrowsAndLeavesTheFile()
    {
        string path = this.CopySample("api_quota", "truncated.json", "api_quota.json");
        string original = File.ReadAllText(path);

        Assert.ThrowsAny<JsonException>(() => new JsonApiQuotaRepository(path).Get());
        Assert.Equal(original, File.ReadAllText(path));
    }

    private static int CountStoredRows(string path)
    {
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.GetArrayLength();
    }
}
