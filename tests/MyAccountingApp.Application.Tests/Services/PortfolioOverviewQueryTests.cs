using MyAccountingApp.Application.Services;
using MyAccountingApp.Contracts;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;
using MyAccountingApp.Domain.Interfaces;
using MyAccountingApp.Domain.ValueObjects;
using MyAccountingApp.TestUtilities.Fakes;

namespace MyAccountingApp.Application.Tests.Services;

public class PortfolioOverviewQueryTests
{
    private static readonly DateOnly AsOf = new(2025, 6, 1);

    [Fact]
    public async Task GetOverviewAsync_ComputesWeightsAndKpis_WhenTwoPricedPositions()
    {
        // Arrange: A invested 70 (current value 10), B invested 30 (current value 10) -> 70/30 at purchase, 50/50 now.
        FakePfRepo pfRepo = new(new[] { Buy("A", 10, 70), Buy("B", 10, 30) });
        FakeMarketPriceService prices = new(new Dictionary<string, Money>
        {
            { "A", new Money(1m, "EUR") },
            { "B", new Money(1m, "EUR") },
        });
        PortfolioOverviewQuery query = new(pfRepo, prices, new FakeConversionRepository());

        // Act
        PortfolioOverviewDto result = await query.GetOverviewAsync(AsOf);

        // Assert
        Assert.Equal(100m, result.InvestedCostEur);
        Assert.Equal(20m, result.MarketValueEur);
        Assert.Equal(-80m, result.UnrealizedPnLEur);
        Assert.Equal(-0.8m, result.UnrealizedPnLPct);

        PortfolioPositionRowDto a = result.Positions.Single(p => p.Symbol == "A");
        PortfolioPositionRowDto b = result.Positions.Single(p => p.Symbol == "B");
        Assert.Equal(0.70m, a.PurchaseWeight);
        Assert.Equal(0.50m, a.CurrentWeight);
        Assert.Equal(-0.20m, a.WeightDelta);
        Assert.Equal(0.30m, b.PurchaseWeight);
        Assert.Equal(0.50m, b.CurrentWeight);
        Assert.Equal(0.20m, b.WeightDelta);

        AllocationSliceDto purchaseA = result.PurchaseAllocation.Single(s => s.Key == "A");
        AllocationSliceDto purchaseB = result.PurchaseAllocation.Single(s => s.Key == "B");
        Assert.Equal(70m, purchaseA.ValueEur);
        Assert.Equal(0.70m, purchaseA.Weight);
        Assert.Equal(30m, purchaseB.ValueEur);
        Assert.Equal(0.30m, purchaseB.Weight);

        AllocationSliceDto currentA = result.CurrentAllocation.Single(s => s.Key == "A");
        Assert.Equal(10m, currentA.ValueEur);
        Assert.Equal(0.50m, currentA.Weight);
    }

    [Fact]
    public async Task GetOverviewAsync_ExcludesUnpricedPositions_FromTotalsAndWeights()
    {
        // Arrange: C has no cached quote, so it must not enter the totals nor the weight denominators.
        FakePfRepo pfRepo = new(new[] { Buy("A", 10, 70), Buy("C", 5, 50) });
        FakeMarketPriceService prices = new(new Dictionary<string, Money> { { "A", new Money(1m, "EUR") } });
        PortfolioOverviewQuery query = new(pfRepo, prices, new FakeConversionRepository());

        // Act
        PortfolioOverviewDto result = await query.GetOverviewAsync(AsOf);

        // Assert
        Assert.Equal(1, result.UnpricedPositionCount);
        Assert.Equal(70m, result.InvestedCostEur);
        Assert.Equal(10m, result.MarketValueEur);

        PortfolioPositionRowDto c = result.Positions.Single(p => p.Symbol == "C");
        Assert.False(c.IsPriced);
        Assert.Null(c.MarketValue);
        Assert.Null(c.CurrentWeight);
        Assert.Null(c.PurchaseWeight);

        Assert.Single(result.PurchaseAllocation);
        Assert.Single(result.CurrentAllocation);
    }

    [Fact]
    public async Task GetOverviewAsync_ExcludesClosedPositions()
    {
        // Arrange: CLOSED was fully sold, so its net quantity is zero and it must not appear.
        FakePfRepo pfRepo = new(new[] { Buy("A", 10, 70), Buy("CLOSED", 5, 10), Sell("CLOSED", 5, 10) });
        FakeMarketPriceService prices = new(new Dictionary<string, Money> { { "A", new Money(1m, "EUR") } });
        PortfolioOverviewQuery query = new(pfRepo, prices, new FakeConversionRepository());

        // Act
        PortfolioOverviewDto result = await query.GetOverviewAsync(AsOf);

        // Assert
        Assert.DoesNotContain(result.Positions, p => p.Symbol == "CLOSED");
        Assert.Single(result.Positions);
    }

    [Fact]
    public async Task GetOverviewAsync_DoesNotThrow_WhenPositionCostIsZero()
    {
        // Arrange: free stock (cost 0) must not throw nor produce a P/L percentage.
        FakePfRepo pfRepo = new(new[] { Buy("FREE", 5, 0) });
        FakeMarketPriceService prices = new(new Dictionary<string, Money> { { "FREE", new Money(2m, "EUR") } });
        PortfolioOverviewQuery query = new(pfRepo, prices, new FakeConversionRepository());

        // Act
        PortfolioOverviewDto result = await query.GetOverviewAsync(AsOf);

        // Assert
        Assert.Null(result.UnrealizedPnLPct);
        PortfolioPositionRowDto row = Assert.Single(result.Positions);
        Assert.True(row.IsPriced);
        Assert.Equal(10m, row.MarketValue);
        Assert.Null(row.UnrealizedPnLPct);
        Assert.Null(row.PurchaseWeight);
        Assert.Equal(1m, row.CurrentWeight);
        Assert.Empty(result.PurchaseAllocation);
    }

    [Fact]
    public async Task GetOverviewAsync_CapsNamedSlices_AndGroupsTheRestUnderOther()
    {
        // Arrange: 9 equal positions -> 8 named slices plus "Other" holding the residual.
        List<AssetTransaction> txs = Enumerable.Range(1, 9).Select(i => Buy($"T{i}", 1, 10)).ToList();
        Dictionary<string, Money> prices = Enumerable.Range(1, 9).ToDictionary(i => $"T{i}", _ => new Money(2m, "EUR"));
        FakePfRepo pfRepo = new(txs);
        PortfolioOverviewQuery query = new(pfRepo, new FakeMarketPriceService(prices), new FakeConversionRepository());

        // Act
        PortfolioOverviewDto result = await query.GetOverviewAsync(AsOf);

        // Assert
        Assert.Equal(9, result.PurchaseAllocation.Count);
        AllocationSliceDto other = result.PurchaseAllocation.Last();
        Assert.Equal("Other", other.Key);
        Assert.True(other.Weight > 0.10m && other.Weight < 0.12m);
        Assert.Equal(9, result.CurrentAllocation.Count);
        Assert.Equal("Other", result.CurrentAllocation.Last().Key);
    }

    [Fact]
    public async Task GetOverviewAsync_WeightsOfPricedPositions_SumToOne()
    {
        // Arrange
        List<AssetTransaction> txs = Enumerable.Range(1, 9).Select(i => Buy($"T{i}", 1, i * 5)).ToList();
        Dictionary<string, Money> prices = Enumerable.Range(1, 9).ToDictionary(i => $"T{i}", _ => new Money(2m, "EUR"));
        FakePfRepo pfRepo = new(txs);
        PortfolioOverviewQuery query = new(pfRepo, new FakeMarketPriceService(prices), new FakeConversionRepository());

        // Act
        PortfolioOverviewDto result = await query.GetOverviewAsync(AsOf);

        // Assert
        Assert.True(Math.Abs(1m - result.PurchaseAllocation.Sum(s => s.Weight)) < 0.01m);
        Assert.True(Math.Abs(1m - result.CurrentAllocation.Sum(s => s.Weight)) < 0.01m);
    }

    [Fact]
    public async Task GetOverviewAsync_UsesSameKeys_InBothCharts()
    {
        // Arrange
        FakePfRepo pfRepo = new(new[] { Buy("A", 10, 70), Buy("B", 10, 30), Buy("C", 10, 10) });
        FakeMarketPriceService prices = new(new Dictionary<string, Money>
        {
            { "A", new Money(1m, "EUR") },
            { "B", new Money(2m, "EUR") },
            { "C", new Money(3m, "EUR") },
        });
        PortfolioOverviewQuery query = new(pfRepo, prices, new FakeConversionRepository());

        // Act
        PortfolioOverviewDto result = await query.GetOverviewAsync(AsOf);

        // Assert
        HashSet<string> purchaseKeys = result.PurchaseAllocation.Select(s => s.Key).ToHashSet();
        HashSet<string> currentKeys = result.CurrentAllocation.Select(s => s.Key).ToHashSet();
        Assert.Equal(purchaseKeys, currentKeys);
        Assert.Equal(new[] { "A", "B", "C" }, purchaseKeys.OrderBy(k => k));
    }

    [Fact]
    public async Task GetOverviewAsync_ConvertsForeignCurrency_ToEur()
    {
        // Arrange: USD position converted with the default rate of 1.1 EUR per USD at 2025-01-01.
        FakePfRepo pfRepo = new(new[] { Buy("USD.X", 10, 110, "USD") });
        FakeMarketPriceService prices = new(new Dictionary<string, Money> { { "USD.X", new Money(1m, "USD") } });
        PortfolioOverviewQuery query = new(pfRepo, prices, new FakeConversionRepository());

        // Act
        PortfolioOverviewDto result = await query.GetOverviewAsync(AsOf);

        // Assert
        PortfolioPositionRowDto row = Assert.Single(result.Positions);
        Assert.Equal(100m, row.CostEur);
        Assert.Equal(9.09m, row.MarketValueEur);
        Assert.Equal(100m, result.InvestedCostEur);
        Assert.Equal(9.09m, result.MarketValueEur);
        Assert.Equal(-90.91m, result.UnrealizedPnLEur);
    }

    [Fact]
    public async Task GetOverviewAsync_ExcludesOptionOnlySymbols()
    {
        // Option positions live on their own independent page; they must not enter the portfolio.
        FakePfRepo pfRepo = new(new[] { Buy("A", 10, 70) });
        FakeOptionRepo optionRepo = new();
        optionRepo.Add(Option("VET", "EUR", 2, 30m, AssetTransactionType.Buy));
        FakeMarketPriceService prices = new(new Dictionary<string, Money> { { "A", new Money(1m, "EUR") } });
        PortfolioOverviewQuery query = new(pfRepo, prices, new FakeConversionRepository());

        PortfolioOverviewDto result = await query.GetOverviewAsync(AsOf);

        PortfolioPositionRowDto row = Assert.Single(result.Positions);
        Assert.Equal("A", row.Symbol);
        Assert.Equal("Stock", row.AssetClass);
        Assert.DoesNotContain(result.Positions, p => p.Symbol == "VET");
    }

    [Fact]
    public async Task GetOverviewAsync_OptionOnlyPosition_IsNotCountedAsUnpriced()
    {
        FakePfRepo pfRepo = new();
        FakeOptionRepo optionRepo = new();
        optionRepo.Add(Option("VET", "EUR", 2, 30m, AssetTransactionType.Buy));
        FakeMarketPriceService prices = new();
        PortfolioOverviewQuery query = new(pfRepo, prices, new FakeConversionRepository());

        PortfolioOverviewDto result = await query.GetOverviewAsync(AsOf);

        Assert.Empty(result.Positions);
        Assert.Equal(0, result.UnpricedPositionCount);
    }

    [Fact]
    public async Task GetOverviewAsync_WithALotFilter_ComputesTheFifoOnlyOverTheAcceptedLots()
    {
        // A: two accounts hold it. Account one bought 10 for 100; account two bought 5 for 80 and sold 2 for 30 (3 left, 80 x 3/5 = 48).
        // B belongs to no account of the filter. Prices: A 20.
        AssetTransaction Lot(string symbol, decimal quantity, decimal amount, string source, AssetTransactionType type, int daysAgo) =>
            new(new Transaction(Guid.NewGuid(), DateTime.UtcNow.AddDays(-daysAgo), $"{type} {symbol}", new Money(amount, "EUR"), TransactionCategory.INCOME), symbol, quantity, type, source);

        FakePfRepo pfRepo = new(new[]
        {
            Lot("A", 10, 100, "one.csv", AssetTransactionType.Buy, 60),
            Lot("A", 5, 80, "two.csv", AssetTransactionType.Buy, 50),
            Lot("A", 2, 30, "two.csv", AssetTransactionType.Sell, 5),
            Lot("B", 1, 7, "two.csv", AssetTransactionType.Buy, 5),
        });
        FakeMarketPriceService prices = new(new Dictionary<string, Money> { { "A", new Money(20m, "EUR") }, { "B", new Money(9m, "EUR") } });
        PortfolioOverviewQuery query = new(pfRepo, prices, new FakeConversionRepository());

        PortfolioOverviewDto whole = await query.GetOverviewAsync(AsOf);
        PortfolioOverviewDto one = await query.GetOverviewAsync(AsOf, lot => lot.Source == "one.csv", CancellationToken.None);
        PortfolioOverviewDto two = await query.GetOverviewAsync(AsOf, lot => lot.Source == "two.csv", CancellationToken.None);
        PortfolioOverviewDto none = await query.GetOverviewAsync(AsOf, _ => false, CancellationToken.None);

        PortfolioPositionRowDto rowOne = Assert.Single(one.Positions);
        Assert.Equal((10m, 100m, 200m), (rowOne.Quantity, rowOne.Cost, rowOne.MarketValueEur));
        PortfolioPositionRowDto aTwo = two.Positions.Single(p => p.Symbol == "A");
        Assert.Equal((3m, 48m, 60m), (aTwo.Quantity, aTwo.Cost, aTwo.MarketValueEur));
        Assert.Equal(69m, two.MarketValueEur);

        // The whole portfolio is the one it always was: 13 A at 20 + 1 B at 9.
        Assert.Equal(269m, whole.MarketValueEur);
        Assert.Empty(none.Positions);
        Assert.Equal(0m, none.MarketValueEur);
    }

    [Fact]
    public async Task GetOverviewAsync_DoesNotMergeOptionsIntoStockQuantity()
    {
        // A stock and an option sharing the same underlying are separate instruments: the
        // position row keeps the stock quantity and cost, option contracts are never added.
        FakePfRepo pfRepo = new(new[] { Buy("VET", 10, 500) });
        FakeOptionRepo optionRepo = new();
        optionRepo.Add(Option("VET", "EUR", 3, 100m, AssetTransactionType.Sell));
        FakeMarketPriceService prices = new(new Dictionary<string, Money> { { "VET", new Money(60m, "EUR") } });
        PortfolioOverviewQuery query = new(pfRepo, prices, new FakeConversionRepository());

        PortfolioOverviewDto result = await query.GetOverviewAsync(AsOf);

        PortfolioPositionRowDto row = Assert.Single(result.Positions);
        Assert.Equal("Stock", row.AssetClass);
        Assert.Equal(10m, row.Quantity);
        Assert.Equal(500m, row.Cost);
        Assert.Equal(600m, row.MarketValue);
        Assert.Equal(100m, row.UnrealizedPnL);
    }

    private static OptionTransaction Option(string symbol, string currency, decimal quantity, decimal premium, AssetTransactionType type)
    {
        TransactionCategory category = type == AssetTransactionType.Buy
            ? TransactionCategory.INVESTMENT
            : TransactionCategory.DIVESTMENT;
        Transaction tx = new(Guid.NewGuid(), DateTime.UtcNow.AddDays(-30), $"Opt {symbol}", new Money(premium * quantity, currency), category);
        return new OptionTransaction(tx, symbol, "ISIN", quantity, type);
    }

    private static AssetTransaction Buy(string symbol, decimal quantity, decimal amount, string currency = "EUR") =>
        new(new Transaction(Guid.NewGuid(), DateTime.UtcNow.AddDays(-30), $"Buy {symbol}", new Money(amount, currency), TransactionCategory.INCOME), symbol, quantity, AssetTransactionType.Buy);

    private static AssetTransaction Sell(string symbol, decimal quantity, decimal amount) =>
        new(new Transaction(Guid.NewGuid(), DateTime.UtcNow.AddDays(-1), $"Sell {symbol}", new Money(amount, "EUR"), TransactionCategory.INCOME), symbol, quantity, AssetTransactionType.Sell);

    private sealed class FakePfRepo : IPortfolioRepository
    {
        private readonly List<AssetTransaction> _transactions;

        public FakePfRepo(IEnumerable<AssetTransaction> txs) => this._transactions = txs.ToList();

        public FakePfRepo()
            : this(Array.Empty<AssetTransaction>())
        {
        }

        public void AddOrUpdate(AssetTransaction tx) => this._transactions.Add(tx);

        public IEnumerable<AssetTransaction> GetAssetTransactions(string symbol) =>
            this._transactions.Where(t => t.Symbol == symbol);

        public IEnumerable<AssetTransaction> GetAllTransactions() => this._transactions;

        public void Initialize(IEnumerable<AssetTransaction> transactions)
        {
            this._transactions.Clear();
            this._transactions.AddRange(transactions);
        }

        public bool Delete(Guid transactionId) => true;

        public int DeleteByYear(int year) => this._transactions.RemoveAll(t => t.Transaction.Date.Year == year);

        public void Modify(Func<List<AssetTransaction>, bool> change) => throw new NotImplementedException();
    }

    private sealed class FakeOptionRepo : IOptionTransactionRepository
    {
        private readonly List<OptionTransaction> _options = new();

        public IEnumerable<OptionTransaction> GetAll() => this._options;

        public void Add(OptionTransaction transaction) => this._options.Add(transaction);

        public void Update(OptionTransaction transaction)
        {
        }

        public bool Delete(Guid id) => true;

        public int DeleteByYear(int year) => this._options.RemoveAll(o => o.Transaction.Date.Year == year);

        public void Initialize(IEnumerable<OptionTransaction> transactions)
        {
            this._options.Clear();
            this._options.AddRange(transactions);
        }

        public void Modify(Func<List<OptionTransaction>, bool> change) => throw new NotImplementedException();
    }
}
