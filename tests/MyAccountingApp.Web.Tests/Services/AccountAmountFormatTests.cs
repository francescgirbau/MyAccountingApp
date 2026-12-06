using System.Globalization;
using MyAccountingApp.Contracts;
using MyAccountingApp.Web.Components;

namespace MyAccountingApp.Web.Tests.Services;

public sealed class AccountAmountFormatTests
{
    private static AccountDto Account(string kind) =>
        new(Guid.NewGuid(), "Compte", null, kind, kind == "Crypto" ? "BTC" : "EUR", 100m, null, null, null, null);

    private static AccountValuationDto Valuation(decimal? valueEur, string? reason) =>
        new(Guid.NewGuid(), new DateTime(2026, 1, 1), "BTC", 0.5m, new DateTime(2026, 1, 1), 0.5m, 1, "checkpoint", valueEur, valueEur, reason);

    [Fact]
    public void Amount_OfACryptoAccount_KeepsUpToEightDecimals_AndMoneyKeepsTwo()
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        try
        {
            Assert.Equal("0.12345678", AccountAmountFormat.Amount(0.12345678m, Account("Crypto")));
            Assert.Equal("1000", AccountAmountFormat.Amount(1000m, Account("Crypto")));
            Assert.Equal("1,250.75", AccountAmountFormat.Amount(1250.75m, Account("Cash")));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Eur_ShowsTheAmount_TheMissingRate_OrADash()
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        try
        {
            Assert.Equal("25,000.00 EUR", AccountAmountFormat.Eur(25000m, Valuation(25000m, null)));
            Assert.Equal("No exchange rate", AccountAmountFormat.Eur(null, Valuation(null, "NoFxRate")));
            Assert.Equal("—", AccountAmountFormat.Eur(null, Valuation(null, null)));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void CashEur_AndCashTotalEur_ShowTheAmountOrWhyThereIsNone_AndCountTheCurrenciesWithoutRate()
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        try
        {
            AccountCashDto eur = new("EUR", 1000m, new DateTime(2026, 1, 1), 1000m, 1000m, null);
            AccountCashDto usd = new("USD", 250m, new DateTime(2026, 1, 1), 200m, 200m, null);
            AccountCashDto gbp = new("GBP", 80m, new DateTime(2026, 1, 1), null, null, "NoFxRate");
            AccountCashDto odd = new("CHF", 1m, new DateTime(2026, 1, 1), null, null, null);

            Assert.Equal("1,000.00 EUR", AccountAmountFormat.CashEur(eur));
            Assert.Equal("No exchange rate", AccountAmountFormat.CashEur(gbp));
            Assert.Equal("—", AccountAmountFormat.CashEur(odd));
            Assert.Equal("1,200.00 EUR", AccountAmountFormat.CashTotalEur(new[] { eur, usd }));
            Assert.Equal("1,200.00 EUR (1 without exchange rate, not counted)", AccountAmountFormat.CashTotalEur(new[] { eur, usd, gbp }));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}
