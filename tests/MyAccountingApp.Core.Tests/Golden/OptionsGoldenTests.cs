using MyAccountingApp.Core.Persistence;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;

namespace MyAccountingApp.Core.Tests.Golden;

/// <summary>
/// Compatibility of <c>options.json</c>. This repository stores enums as numbers.
/// </summary>
public class OptionsGoldenTests : GoldenTestBase
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Current_RoundTripsOptions(bool encrypted)
    {
        this.Check("current.json", encrypted, options =>
        {
            Assert.Equal(3, options.Count);

            AssertOption(options[0], "FAKE 21JUN24 50 C", "XX0000000001", 2m, AssetTransactionType.Sell);
            GoldenAssert.Row(options[0].Transaction, "40000000-0000-0000-0000-000000000001", new DateTime(2024, 5, 2), "FAKE 21JUN24 50 C sell to open", 152.35m, "USD", TransactionCategory.DIVESTMENT, "broker-fictici-2024.csv");

            AssertOption(options[1], "FAKE 21JUN24 50 C", string.Empty, 2m, AssetTransactionType.Buy);
            GoldenAssert.Row(options[1].Transaction, "40000000-0000-0000-0000-000000000002", new DateTime(2024, 6, 21), "FAKE 21JUN24 50 C expiry", 0m, "USD", TransactionCategory.INVESTMENT, needsReview: true);

            AssertOption(options[2], "TEST 19JUL24 12.5 P", "XX0000000002", 1.5m, AssetTransactionType.CorporateAction);
            GoldenAssert.Row(options[2].Transaction, "40000000-0000-0000-0000-000000000003", new DateTime(2024, 7, 8), "TEST 19JUL24 12.5 P corporate action", 31.10m, "EUR", TransactionCategory.INVESTMENT);
        });
    }

    // Shape between b613335 (embedded Transaction) and 99868e9: no Source, numeric categories 0 and 1.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Legacy_WithoutSource_KeepsNumericEnums(bool encrypted)
    {
        this.Check("legacy-pre-source.json", encrypted, options =>
        {
            Assert.Equal(2, options.Count);
            AssertOption(options[0], "OLD 17NOV23 100 C", "XX0000000003", 3m, AssetTransactionType.Buy);
            GoldenAssert.Row(options[0].Transaction, "41000000-0000-0000-0000-000000000001", new DateTime(2023, 10, 15), "Opcio comprada", 1500m, "USD", TransactionCategory.EXPENSE);
            AssertOption(options[1], "OLD 17NOV23 100 C", "XX0000000003", 1m, AssetTransactionType.Sell);
            GoldenAssert.Row(options[1].Transaction, "41000000-0000-0000-0000-000000000002", new DateTime(2023, 11, 1), "Opcio venuda", 420.5m, "CAD", TransactionCategory.INCOME);
        });
    }

    // Shape of ca37181, before b613335: flat object with Premium instead of an embedded Transaction.
    [Theory(Skip = "BUG: options.json en la forma plana de ca37181 es carrega buit (vegeu BACKLOG)")]
    [InlineData(false)]
    [InlineData(true)]
    public void Legacy_FlatShape_Loads(bool encrypted)
    {
        this.Check("legacy-flat.json", encrypted, options =>
        {
            OptionTransaction option = Assert.Single(options);
            AssertOption(option, "FLAT 18AUG23 10 C", "XX0000000004", 4m, AssetTransactionType.Buy);
            Assert.Equal(Guid.Parse("42000000-0000-0000-0000-000000000001"), option.Transaction.Id);
            Assert.Equal(new DateTime(2023, 7, 28), option.Transaction.Date);
            Assert.Equal(88.8m, option.Transaction.Money.Amount);
            Assert.Equal("USD", option.Transaction.Money.Currency);
        });
    }

    private static void AssertOption(OptionTransaction option, string symbol, string isin, decimal quantity, AssetTransactionType type)
    {
        Assert.Equal(symbol, option.Symbol);
        Assert.Equal(isin, option.Isin);
        Assert.Equal(quantity, option.Quantity);
        Assert.Equal(type, option.Type);
    }

    private void Check(string sample, bool encrypted, Action<List<OptionTransaction>> verify) =>
        this.RoundTrip(
            "options",
            sample,
            "options.json",
            encrypted,
            (path, vault) => new JsonOptionTransactionRepository(path, vault).GetAll().ToList(),
            (path, vault, options) => new JsonOptionTransactionRepository(path, vault).Initialize(options),
            verify);
}
