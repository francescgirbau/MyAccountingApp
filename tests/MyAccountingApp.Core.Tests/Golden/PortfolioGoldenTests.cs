using System.Text.Json;
using MyAccountingApp.Core.Persistence;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;
using MyAccountingApp.Domain.ValueObjects;

namespace MyAccountingApp.Core.Tests.Golden;

/// <summary>
/// Compatibility of <c>portfolio.json</c> (asset lots) with the current shape and the older ones.
/// </summary>
public class PortfolioGoldenTests : GoldenTestBase
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Current_RoundTripsLotsSplitsAndCorporateActions(bool encrypted)
    {
        this.Check("current.json", encrypted, lots =>
        {
            Assert.Equal(6, lots.Count);

            AssertLot(lots[0], "FONSFICT", 12.345678m, AssetTransactionType.Buy);
            GoldenAssert.Row(lots[0].Transaction, "30000000-0000-0000-0000-000000000001", new DateTime(2024, 2, 12), "Subscripcio fons fictici", 1500m, "EUR", TransactionCategory.INVESTMENT, "fons-fictici.csv");

            AssertLot(lots[1], "FAKE", 5m, AssetTransactionType.Sell);
            GoldenAssert.Row(lots[1].Transaction, "30000000-0000-0000-0000-000000000002", new DateTime(2024, 3, 1), "FAKE sell", 987.65m, "USD", TransactionCategory.DIVESTMENT);

            // 1000 shares for 90 CAD after a 5:1 reverse split: 200 shares, same amount, 90 / 200 = 0.45.
            AssertLot(lots[2], "SPLT", 200m, AssetTransactionType.Buy);
            GoldenAssert.Row(lots[2].Transaction, "30000000-0000-0000-0000-000000000003", new DateTime(2023, 2, 13), "SPLT lot after 5:1 reverse split", 90m, "CAD", TransactionCategory.INVESTMENT);
            Assert.Equal(new Money(0.45m, "CAD"), lots[2].UnitaryCost());

            AssertLot(lots[3], "SPNOFF", 3m, AssetTransactionType.Buy);
            GoldenAssert.Row(lots[3].Transaction, "30000000-0000-0000-0000-000000000004", new DateTime(2024, 4, 15), "SPNOFF spin-off (corporate action)", 0m, "USD", TransactionCategory.INVESTMENT);

            AssertLot(lots[4], "MRGR", 7m, AssetTransactionType.CorporateAction);
            GoldenAssert.Row(lots[4].Transaction, "30000000-0000-0000-0000-000000000005", new DateTime(2024, 5, 20), "MRGR merger (corporate action)", 45.50m, "CHF", TransactionCategory.DIVESTMENT);

            AssertLot(lots[5], "BTC", 0.00012345m, AssetTransactionType.Buy);
            GoldenAssert.Row(lots[5].Transaction, "30000000-0000-0000-0000-000000000006", new DateTime(2024, 6, 10), "BTC buy", 6.17m, "EUR", TransactionCategory.INVESTMENT);
        });
    }

    // ImportService stamps the file name on the lot itself (AssetTransaction.Source).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Current_KeepsLotSource(bool encrypted)
    {
        this.RoundTrip<List<AssetTransaction>>(
            "portfolio",
            "lot-source.json",
            "portfolio.json",
            encrypted,
            (path, vault) => new CompositePortfolioRepository(path, vault).GetAllTransactions().ToList(),
            (path, vault, lots) => new CompositePortfolioRepository(path, vault).Initialize(lots),
            lots => Assert.Equal("broker-fictici-2024.csv", Assert.Single(lots).Source));
    }

    // Shape before 99868e9 (no Source), with buys and sells booked as EXPENSE and INCOME (before 6e0fdc2).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Legacy_WithoutSource_LoadsWithNullSource(bool encrypted)
    {
        this.Check("legacy-pre-source.json", encrypted, lots =>
        {
            Assert.Equal(2, lots.Count);
            AssertLot(lots[0], "FAKE", 10m, AssetTransactionType.Buy);
            GoldenAssert.Row(lots[0].Transaction, "32000000-0000-0000-0000-000000000001", new DateTime(2023, 6, 15), "Compra antiga", 1500m, "USD", TransactionCategory.EXPENSE);
            AssertLot(lots[1], "FAKE", 4m, AssetTransactionType.Sell);
            GoldenAssert.Row(lots[1].Transaction, "32000000-0000-0000-0000-000000000002", new DateTime(2023, 7, 15), "Venda antiga", 800m, "USD", TransactionCategory.INCOME);
        });
    }

    [Fact]
    public void Legacy_WithoutSource_SavingInventsNoProvenance()
    {
        string path = this.CopySample("portfolio", "legacy-pre-source.json", "portfolio.json");
        CompositePortfolioRepository repository = new(path);

        repository.Initialize(repository.GetAllTransactions().ToList());

        using JsonDocument saved = JsonDocument.Parse(File.ReadAllText(path));
        Assert.Equal(2, saved.RootElement.GetArrayLength());
        Assert.All(saved.RootElement.EnumerateArray(), lot =>
        {
            AssertNoSource(lot);
            AssertNoSource(lot.GetProperty("Transaction"));
        });
    }

    // Quantities and amounts serialized from double (before 454aea8) and signed (before 8545e57 and
    // 9da2fff). The lot quantity is made positive on load; the stored amount keeps its sign.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Legacy_SignedDoubleQuantities_Load(bool encrypted)
    {
        this.Check("legacy-signed-double-quantities.json", encrypted, lots =>
        {
            Assert.Equal(3, lots.Count);
            AssertLot(lots[0], "OLD", 5m, AssetTransactionType.Sell);
            GoldenAssert.Row(lots[0].Transaction, "33000000-0000-0000-0000-000000000001", new DateTime(2023, 8, 1), "Venda amb signes antics", -750.5000000000001m, "HKD", TransactionCategory.INCOME);
            AssertLot(lots[1], "BTC", 0.00001m, AssetTransactionType.Buy);
            GoldenAssert.Row(lots[1].Transaction, "33000000-0000-0000-0000-000000000002", new DateTime(2023, 8, 2), "Compra BTC en double", -0.25m, "EUR", TransactionCategory.EXPENSE);
            AssertLot(lots[2], "OLD", 100.00000000000001m, AssetTransactionType.CorporateAction);
            GoldenAssert.Row(lots[2].Transaction, "33000000-0000-0000-0000-000000000003", new DateTime(2023, 8, 3), "Accio corporativa antiga", -3m, "AUD", TransactionCategory.EXPENSE);
        });
    }

    // Shape between cbf9081 and 39100c9: AssetTransactionType had a Dividend member, with quantity zero.
    [Theory(Skip = "BUG: un lot antic amb Type Dividend fa que no es carregui cap lot del portfolio (vegeu BACKLOG)")]
    [InlineData(false)]
    [InlineData(true)]
    public void Legacy_DividendType_DoesNotLoseOtherLots(bool encrypted)
    {
        this.Check("legacy-dividend-type.json", encrypted, lots => Assert.Contains(lots, l => l.Symbol == "FAKE" && l.Quantity == 1m));
    }

    private static void AssertNoSource(JsonElement element)
    {
        if (element.TryGetProperty("Source", out JsonElement source))
        {
            Assert.Equal(JsonValueKind.Null, source.ValueKind);
        }
    }

    private static void AssertLot(AssetTransaction lot, string symbol, decimal quantity, AssetTransactionType type)
    {
        Assert.Equal(symbol, lot.Symbol);
        Assert.Equal(quantity, lot.Quantity);
        Assert.Equal(type, lot.Type);
        Assert.Null(lot.Source);
    }

    private void Check(string sample, bool encrypted, Action<List<AssetTransaction>> verify) =>
        this.RoundTrip(
            "portfolio",
            sample,
            "portfolio.json",
            encrypted,
            (path, vault) => new CompositePortfolioRepository(path, vault).GetAllTransactions().ToList(),
            (path, vault, lots) => new CompositePortfolioRepository(path, vault).Initialize(lots),
            verify);
}
