using MyAccountingApp.Core.Persistence;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;

namespace MyAccountingApp.Core.Tests.Golden;

/// <summary>
/// Compatibility of <c>conversions.json</c> (FX quote cache) with the current shape and the older ones.
/// </summary>
public class ConversionsGoldenTests : GoldenTestBase
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Current_RoundTripsMultiBaseQuotes(bool encrypted)
    {
        this.Check("current.json", encrypted, conversions =>
        {
            Assert.Equal(2, conversions.Count);
            AssertConversion(conversions[0], new DateTime(2025, 1, 10), Currencies.EUR, new DateTime(2025, 1, 11, 6, 15, 30, DateTimeKind.Utc), false, "frankfurter");
            AssertQuotes(conversions[0], (Currencies.USD, 1.030425m), (Currencies.GBP, 0.836100m), (Currencies.BTC, 0.0000108765m), (Currencies.ISK, 145.30m));
            AssertConversion(conversions[1], new DateTime(2025, 1, 11), Currencies.USD, new DateTime(2025, 1, 12, 7, 0, 0, DateTimeKind.Utc), true, "coingecko");
            AssertQuotes(conversions[1], (Currencies.EUR, 0.970473m), (Currencies.PLN, 4.1523m));
        });
    }

    // Shape between 6374d2a and 5bfa79b: only Date, Source and Quotes (from double, before 454aea8),
    // with the fiat list that predates 574ef1a.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Legacy_BeforeQuotaFields_LoadsWithDefaults(bool encrypted)
    {
        this.Check("legacy-pre-quota.json", encrypted, conversions =>
        {
            Conversion conversion = Assert.Single(conversions);
            AssertConversion(conversion, new DateTime(2023, 6, 15), Currencies.EUR, new DateTime(2023, 6, 15), false, "exchangerate.host");
            AssertQuotes(conversion, (Currencies.USD, 1.0840000000000001m), (Currencies.CAD, 1.4459m), (Currencies.TRY, 25.6m), (Currencies.BTC, 0.000042m));
        });
    }

    // Shape of a262929: each conversion also carried an Id, dropped in 6374d2a.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Legacy_WithId_IgnoresItAndKeepsQuotes(bool encrypted)
    {
        this.Check("legacy-with-id.json", encrypted, conversions =>
        {
            Conversion conversion = Assert.Single(conversions);
            AssertConversion(conversion, new DateTime(2023, 2, 1), Currencies.EUR, new DateTime(2023, 2, 1), false, "exchangerate.host");
            AssertQuotes(conversion, (Currencies.USD, 1.0894m), (Currencies.CHF, 0.9972m));
        });
    }

    private static void AssertConversion(Conversion conversion, DateTime date, Currencies source, DateTime retrievedAtUtc, bool isStale, string provider)
    {
        Assert.Equal(date, conversion.Date);
        Assert.Equal(source, conversion.Source);
        Assert.Equal(retrievedAtUtc, conversion.RetrievedAtUtc);
        Assert.Equal(isStale, conversion.IsStale);
        Assert.Equal(provider, conversion.SourceProvider);
    }

    private static void AssertQuotes(Conversion conversion, params (Currencies Currency, decimal Rate)[] expected)
    {
        Assert.Equal(expected.Length, conversion.Quotes.Count);
        foreach ((Currencies currency, decimal rate) in expected)
        {
            Assert.Equal(rate, conversion.Quotes[currency]);
        }
    }

    private void Check(string sample, bool encrypted, Action<List<Conversion>> verify) =>
        this.RoundTrip(
            "conversions",
            sample,
            "conversions.json",
            encrypted,
            (path, vault) => new CompositeConversionRepository(path, vault).GetAll().ToList(),
            (path, vault, conversions) => new CompositeConversionRepository(path, vault).Initialize(conversions),
            verify);
}
