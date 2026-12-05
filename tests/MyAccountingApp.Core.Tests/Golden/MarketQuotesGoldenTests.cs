using MyAccountingApp.Core.Persistence;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.ValueObjects;

namespace MyAccountingApp.Core.Tests.Golden;

/// <summary>
/// Compatibility of <c>market_quotes.json</c>. The shape has not changed since 9ee1f98, so there is no legacy sample.
/// </summary>
public class MarketQuotesGoldenTests : GoldenTestBase
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Current_RoundTripsQuotes(bool encrypted)
    {
        this.RoundTrip<List<MarketQuote>>(
            "market_quotes",
            "current.json",
            "market_quotes.json",
            encrypted,
            (path, vault) => new JsonMarketQuoteRepository(path, vault).GetAll().ToList(),
            (path, vault, quotes) => quotes.ForEach(new JsonMarketQuoteRepository(path, vault).Upsert),
            quotes =>
            {
                Assert.Equal(4, quotes.Count);
                AssertQuote(quotes[0], "FAKE", new DateOnly(2026, 9, 26), new Money(150.25m, "USD"), "Yahoo", new DateTimeOffset(2026, 9, 26, 20, 0, 0, TimeSpan.Zero));
                AssertQuote(quotes[1], "FAKE", new DateOnly(2026, 9, 27), new Money(151.1234m, "USD"), "Yahoo", new DateTimeOffset(2026, 9, 27, 22, 15, 30, TimeSpan.FromHours(2)));
                AssertQuote(quotes[2], "FONSFICT.XX", new DateOnly(2026, 9, 27), new Money(121.500001m, "EUR"), null, new DateTimeOffset(2026, 9, 27, 8, 0, 0, TimeSpan.Zero));
                AssertQuote(quotes[3], "BTC-EUR", new DateOnly(2026, 9, 27), new Money(98765.43m, "EUR"), null, new DateTimeOffset(2026, 9, 27, 9, 0, 0, TimeSpan.Zero));
            });
    }

    private static void AssertQuote(MarketQuote quote, string symbol, DateOnly date, Money price, string? provider, DateTimeOffset retrievedAtUtc)
    {
        Assert.Equal(symbol, quote.Symbol);
        Assert.Equal(date, quote.Date);
        Assert.Equal(price, quote.Price);
        Assert.Equal(provider, quote.Provider);
        Assert.Equal(retrievedAtUtc, quote.RetrievedAtUtc);
        Assert.Equal(retrievedAtUtc.Offset, quote.RetrievedAtUtc.Offset);
    }
}
