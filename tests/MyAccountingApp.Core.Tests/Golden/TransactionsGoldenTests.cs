using MyAccountingApp.Core.Persistence;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;

namespace MyAccountingApp.Core.Tests.Golden;

/// <summary>
/// Compatibility of <c>transactions.json</c> with the current shape and the older ones found in git history.
/// </summary>
public class TransactionsGoldenTests : GoldenTestBase
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Current_RoundTripsEveryCategoryAndOptionalField(bool encrypted)
    {
        this.Check("current.json", encrypted, rows =>
        {
            Assert.Equal(16, rows.Count);
            GoldenAssert.Row(rows[0], "10000000-0000-0000-0000-000000000001", new DateTime(2024, 1, 15), "Quota gimnàs fictici", 39.90m, "EUR", TransactionCategory.EXPENSE);
            GoldenAssert.Row(rows[1], "10000000-0000-0000-0000-000000000002", new DateTime(2024, 1, 31), "Nomina Empresa Inventada", 2150m, "EUR", TransactionCategory.INCOME, "banc-fictici-2024.csv");
            GoldenAssert.Row(rows[2], "10000000-0000-0000-0000-000000000003", new DateTime(2024, 3, 14), "FAKE Cash Dividend USD 0.24 per Share", 12m, "USD", TransactionCategory.DIVIDEND, "broker-fictici-2024.csv");
            GoldenAssert.Row(rows[3], "10000000-0000-0000-0000-000000000004", new DateTime(2024, 3, 14), "FAKE Cash Dividend - US Tax", 1.80m, "USD", TransactionCategory.WITHHOLDING_TAX, "broker-fictici-2024.csv");
            GoldenAssert.Row(rows[4], "10000000-0000-0000-0000-000000000005", new DateTime(2024, 4, 2), "Custody fee", 2.50m, "CHF", TransactionCategory.FEE, "broker-fictici-2024.csv");
            GoldenAssert.Row(rows[5], "10000000-0000-0000-0000-000000000006", new DateTime(2024, 4, 30), "Credit interest", 0.37m, "GBP", TransactionCategory.INTEREST, "broker-fictici-2024.csv");
            GoldenAssert.Row(rows[6], "10000000-0000-0000-0000-000000000007", new DateTime(2024, 5, 2), "Traspas entre comptes propis", 500m, "EUR", TransactionCategory.TRANSFER);
            GoldenAssert.Row(rows[7], "10000000-0000-0000-0000-000000000008", new DateTime(2024, 5, 3), "Ingres al broker", 1000m, "PLN", TransactionCategory.DEPOSIT);
            GoldenAssert.Row(rows[8], "10000000-0000-0000-0000-000000000009", new DateTime(2024, 6, 10), "BTC buy", 0.00012345m, "BTC", TransactionCategory.INVESTMENT, "exchange-fictici.csv");
            GoldenAssert.Row(rows[9], "10000000-0000-0000-0000-000000000010", new DateTime(2024, 6, 21), "FAKE 21JUN24 50 C assignment", 0m, "USD", TransactionCategory.INVESTMENT, "broker-fictici-2024.csv");
            GoldenAssert.Row(rows[10], "10000000-0000-0000-0000-000000000011", new DateTime(2024, 7, 1), "FAKE sell", 1234.5678m, "USD", TransactionCategory.DIVESTMENT, "broker-fictici-2024.csv");
            GoldenAssert.Row(rows[11], "10000000-0000-0000-0000-000000000012", new DateTime(2025, 1, 10), "FX EUR->USD", 490.24m, "EUR", TransactionCategory.FX_CONVERSION, "broker-fictici-2025.csv", "20000000-0000-0000-0000-000000000001", FxLeg.Out, 1.11211m, "FICT-FX-0001");
            GoldenAssert.Row(rows[12], "10000000-0000-0000-0000-000000000013", new DateTime(2025, 1, 10), "FX EUR->USD", 545.20m, "USD", TransactionCategory.FX_CONVERSION, "broker-fictici-2025.csv", "20000000-0000-0000-0000-000000000001", FxLeg.In);
            GoldenAssert.Row(rows[13], "10000000-0000-0000-0000-000000000014", new DateTime(2025, 2, 5), "OVERBOEKING desconegut", 120m, "EUR", TransactionCategory.INCOME, "banc-fictici-2025.csv", needsReview: true);
            GoldenAssert.Row(rows[14], "10000000-0000-0000-0000-000000000015", new DateTime(2025, 3, 1), "Prestec rebut", 5000m, "EUR", TransactionCategory.LOAN_IN);
            GoldenAssert.Row(rows[15], "10000000-0000-0000-0000-000000000016", new DateTime(2025, 4, 1), "Prestec deixat", 750.25m, "EUR", TransactionCategory.LOAN_OUT);
        });
    }

    // Shape between 676e32a and 9da2fff (signed amounts, FEE already present), with amounts still
    // serialized from double (before 454aea8): the stored sign and every digit must survive.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Legacy_SignedDoubleAmounts_KeepSignAndDigits(bool encrypted)
    {
        this.Check("legacy-signed-double-amounts.json", encrypted, rows =>
        {
            Assert.Equal(3, rows.Count);
            GoldenAssert.Row(rows[0], "11000000-0000-0000-0000-000000000001", new DateTime(2024, 2, 1), "Despesa antiga en negatiu", -1234.5600000000002m, "EUR", TransactionCategory.EXPENSE);
            GoldenAssert.Row(rows[1], "11000000-0000-0000-0000-000000000002", new DateTime(2024, 2, 2), "Comissio antiga", -0.00001m, "BTC", TransactionCategory.FEE);
            GoldenAssert.Row(rows[2], "11000000-0000-0000-0000-000000000003", new DateTime(2024, 2, 3), "Ingres antic", 100m, "USD", TransactionCategory.DEPOSIT);
        });
    }

    // Shape before 99868e9 (no Source) and before f635f92 (categories EXPENSE, INCOME, TRANSFER, DEPOSIT).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Legacy_WithoutSource_LoadsWithNullSource(bool encrypted)
    {
        this.Check("legacy-pre-source.json", encrypted, rows =>
        {
            Assert.Equal(4, rows.Count);
            GoldenAssert.Row(rows[0], "12000000-0000-0000-0000-000000000001", new DateTime(2023, 5, 10), "Supermercat fictici", 54.31m, "EUR", TransactionCategory.EXPENSE);
            GoldenAssert.Row(rows[1], "12000000-0000-0000-0000-000000000002", new DateTime(2023, 5, 11), "Devolucio", 10m, "GBP", TransactionCategory.INCOME);
            GoldenAssert.Row(rows[2], "12000000-0000-0000-0000-000000000003", new DateTime(2023, 5, 12), "Traspas", 300m, "SEK", TransactionCategory.TRANSFER);
            GoldenAssert.Row(rows[3], "12000000-0000-0000-0000-000000000004", new DateTime(2023, 5, 13), "Diposit", 250.75m, "JPY", TransactionCategory.DEPOSIT);
        });
    }

    // Shape between 99868e9 and c08350a (Source, extended categories, no FX fields), including asset
    // buys still booked as EXPENSE before 6e0fdc2.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Legacy_WithoutFxFields_KeepsCategories(bool encrypted)
    {
        this.Check("legacy-pre-fx.json", encrypted, rows =>
        {
            Assert.Equal(4, rows.Count);
            GoldenAssert.Row(rows[0], "13000000-0000-0000-0000-000000000001", new DateTime(2023, 9, 1), "Dividend antic", 8.40m, "CAD", TransactionCategory.DIVIDEND, "broker-fictici-2023.csv");
            GoldenAssert.Row(rows[1], "13000000-0000-0000-0000-000000000002", new DateTime(2023, 9, 1), "Retencio antiga", 1.26m, "CAD", TransactionCategory.WITHHOLDING_TAX, "broker-fictici-2023.csv");
            GoldenAssert.Row(rows[2], "13000000-0000-0000-0000-000000000003", new DateTime(2023, 9, 2), "Compra com a despesa", 90m, "CAD", TransactionCategory.EXPENSE);
            GoldenAssert.Row(rows[3], "13000000-0000-0000-0000-000000000004", new DateTime(2023, 9, 3), "Compra com a inversio", 1500m, "USD", TransactionCategory.INVESTMENT, "broker-fictici-2023.csv");
        });
    }

    // Shape between c08350a and 7931892 (FX legs, no NeedsReview).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Legacy_FxLegsWithoutNeedsReview_KeepPairing(bool encrypted)
    {
        this.Check("legacy-pre-needs-review.json", encrypted, rows =>
        {
            Assert.Equal(2, rows.Count);
            GoldenAssert.Row(rows[0], "14000000-0000-0000-0000-000000000001", new DateTime(2024, 11, 5), "FX USD->CHF", 1000m, "USD", TransactionCategory.FX_CONVERSION, "broker-fictici-2024.csv", "24000000-0000-0000-0000-000000000001", FxLeg.Out, 0.8765m, "FICT-FX-0042");
            GoldenAssert.Row(rows[1], "14000000-0000-0000-0000-000000000002", new DateTime(2024, 11, 5), "FX USD->CHF", 876.50m, "CHF", TransactionCategory.FX_CONVERSION, "broker-fictici-2024.csv", "24000000-0000-0000-0000-000000000001", FxLeg.In);
        });
    }

    // Shape of a262929: the constructor assigned `new Guid()`, so every row was stored with an empty Id.
    [Theory(Skip = "BUG: les files amb Id buit es col·lapsen en una de sola en carregar (vegeu BACKLOG)")]
    [InlineData(false)]
    [InlineData(true)]
    public void Legacy_EmptyIds_KeepEveryRow(bool encrypted)
    {
        this.Check("legacy-zero-ids.json", encrypted, rows =>
        {
            Assert.Equal(new[] { 11.11m, 22.22m }, rows.Select(r => r.Money.Amount));
        });
    }

    private void Check(string sample, bool encrypted, Action<List<Transaction>> verify) =>
        this.RoundTrip(
            "transactions",
            sample,
            "transactions.json",
            encrypted,
            (path, vault) => new CompositeTransactionRepository(path, vault).GetAll().ToList(),
            (path, vault, rows) => new CompositeTransactionRepository(path, vault).Initialize(rows),
            verify);
}
