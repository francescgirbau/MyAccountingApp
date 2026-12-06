using MyAccountingApp.Application.Options;
using MyAccountingApp.Domain.Enums;

namespace MyAccountingApp.Application.Tests.Options;

public sealed class CurrencyApiOptionsTests
{
    [Fact]
    public void ResolveCoinGeckoCoins_OfAnOldConfiguration_IsJustBtcWithItsCoinId()
    {
        // A configuration written before the list existed only has CoinGeckoCoinId.
        CurrencyApiOptions options = new() { CoinGeckoCoinId = "bitcoin" };

        IReadOnlyDictionary<Currencies, string> coins = options.ResolveCoinGeckoCoins();

        KeyValuePair<Currencies, string> only = Assert.Single(coins);
        Assert.Equal((Currencies.BTC, "bitcoin"), (only.Key, only.Value));
    }

    [Fact]
    public void ResolveCoinGeckoCoins_ReadsEveryCoinOfTheList_WithoutCaseSensitivity()
    {
        CurrencyApiOptions options = new();
        options.CoinGeckoCoins["btc"] = "bitcoin";
        options.CoinGeckoCoins["ADA"] = "cardano";

        IReadOnlyDictionary<Currencies, string> coins = options.ResolveCoinGeckoCoins();

        Assert.Equal(2, coins.Count);
        Assert.Equal("bitcoin", coins[Currencies.BTC]);
        Assert.Equal("cardano", coins[Currencies.ADA]);
    }

    [Fact]
    public void ResolveCoinGeckoCoins_TheListWinsOverTheOldCoinId_ForBtc_AndTheOldIdFillsTheRest()
    {
        CurrencyApiOptions onlyAda = new() { CoinGeckoCoinId = "wrapped-bitcoin" };
        onlyAda.CoinGeckoCoins["ADA"] = "cardano";
        CurrencyApiOptions both = new() { CoinGeckoCoinId = "wrapped-bitcoin" };
        both.CoinGeckoCoins["BTC"] = "bitcoin";

        IReadOnlyDictionary<Currencies, string> filled = onlyAda.ResolveCoinGeckoCoins();
        IReadOnlyDictionary<Currencies, string> listed = both.ResolveCoinGeckoCoins();

        Assert.Equal(("wrapped-bitcoin", "cardano"), (filled[Currencies.BTC], filled[Currencies.ADA]));
        Assert.Equal("bitcoin", Assert.Single(listed).Value);
    }

    [Fact]
    public void ResolveCoinGeckoCoins_LeavesOutTheExcludedCurrencies_AndEverythingWhenCryptoIsOff()
    {
        CurrencyApiOptions excluding = new();
        excluding.CoinGeckoCoins["BTC"] = "bitcoin";
        excluding.CoinGeckoCoins["ADA"] = "cardano";
        excluding.ExcludeCurrencies.Add("ada");
        CurrencyApiOptions off = new() { EnableCrypto = false };
        off.CoinGeckoCoins["ADA"] = "cardano";

        Assert.Equal(Currencies.BTC, Assert.Single(excluding.ResolveCoinGeckoCoins()).Key);
        Assert.Empty(off.ResolveCoinGeckoCoins());
    }

    [Theory]
    [InlineData("USD", "dollar")]
    [InlineData("XYZ", "xyz")]
    [InlineData("ADA", "")]
    public void ResolveCoinGeckoCoins_RefusesACodeThatIsNotACryptoTheAppKnows_OrAMissingId(string code, string id)
    {
        CurrencyApiOptions options = new();
        options.CoinGeckoCoins[code] = id;

        Assert.Throws<InvalidOperationException>(() => options.ResolveCoinGeckoCoins());
    }
}
