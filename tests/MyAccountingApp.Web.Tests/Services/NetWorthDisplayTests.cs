using System.Globalization;
using MyAccountingApp.Contracts;
using MyAccountingApp.Web.Services;

namespace MyAccountingApp.Web.Tests.Services;

public sealed class NetWorthDisplayTests : IDisposable
{
    private readonly CultureInfo _previous = CultureInfo.CurrentCulture;

    public NetWorthDisplayTests() => CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

    public void Dispose() => CultureInfo.CurrentCulture = this._previous;

    private static NetWorthLineDto Line(string kind = "Cash", string currency = "EUR", decimal? value = 1250.5m, decimal? ownShareEur = 1250.5m, string? reason = null) =>
        new(Guid.NewGuid(), "Compte", kind, currency, 100m, value, ownShareEur, new DateTime(2026, 1, 1), 10, false, reason);

    private static NetWorthDto Result(int notCounted, int stale) =>
        new(new DateTime(2026, 12, 6), 0m, 0m, 0m, new List<NetWorthClassDto>(), null, notCounted, stale, 45);

    [Fact]
    public void ClassTitle_NamesTheDebtsAndKeepsTheRest()
    {
        Assert.Equal("Debts", NetWorthDisplay.ClassTitle("Liability"));
        Assert.Equal("Cash", NetWorthDisplay.ClassTitle("Cash"));
        Assert.Equal("Other", NetWorthDisplay.ClassTitle("Other"));
    }

    [Fact]
    public void Eur_ShowsDebtsAsNegative_ButNotAZero()
    {
        Assert.Equal("1,234.50 €", NetWorthDisplay.Eur(1234.5m));
        Assert.Equal("−150,000.00 €", NetWorthDisplay.Eur(150000m, -1));
        Assert.Equal("0.00 €", NetWorthDisplay.Eur(0m, -1));
        Assert.Equal("-3,000.00 €", NetWorthDisplay.NetWorth(-3000m));
    }

    [Fact]
    public void Percent_IsOneDecimal_OrADash()
    {
        Assert.Equal("25.0%", string.Concat(NetWorthDisplay.Percent(0.25m).Where(c => !char.IsWhiteSpace(c))));
        Assert.Equal("—", NetWorthDisplay.Percent(null));
    }

    [Fact]
    public void Value_KeepsEightDecimalsForCoins_AndTwoForMoney()
    {
        Assert.Equal("0.12345678 BTC", NetWorthDisplay.Value(Line("Crypto", "BTC", 0.12345678m)));
        Assert.Equal("1,250.50 EUR", NetWorthDisplay.Value(Line()));
        Assert.Equal("—", NetWorthDisplay.Value(Line(value: null)));
    }

    [Fact]
    public void OwnShare_GivesTheEurAmount_OrTheReasonItDoesNotAdd()
    {
        Assert.Equal("1,250.50 €", NetWorthDisplay.OwnShare(Line(), 1));
        Assert.Equal("−1,250.50 €", NetWorthDisplay.OwnShare(Line(), -1));
        Assert.Equal("No value yet", NetWorthDisplay.OwnShare(Line(value: null, ownShareEur: null, reason: "NoValue"), 1));
        Assert.Equal("No exchange rate", NetWorthDisplay.OwnShare(Line(ownShareEur: null, reason: "NoFxRate"), 1));
        Assert.Equal("Only available today", NetWorthDisplay.Reason("OnlyAvailableToday"));
        Assert.Equal("—", NetWorthDisplay.Reason(null));
    }

    [Fact]
    public void StaleTooltip_SaysHowManyDays()
    {
        Assert.Equal("Data from 46 days ago", NetWorthDisplay.StaleTooltip(46));
        Assert.Equal("Data from 1 day ago", NetWorthDisplay.StaleTooltip(1));
    }

    [Fact]
    public void InvestmentNotes_AreEmptyWithoutPositionsAtCost_AndCountThem()
    {
        IReadOnlyList<string> only = NetWorthDisplay.InvestmentNotes(null);
        IReadOnlyList<string> one = NetWorthDisplay.InvestmentNotes(new NetWorthInvestmentsDto(800m, 300m, 1, 0));
        IReadOnlyList<string> many = NetWorthDisplay.InvestmentNotes(new NetWorthInvestmentsDto(800m, 1300m, 2, 1));

        Assert.Empty(only);
        Assert.Equal("1 position valued at cost (300.00 €), as they have no price.", one[0]);
        Assert.Single(one);
        Assert.Equal("2 positions valued at cost (1,300.00 €), as they have no price.", many[0]);
        Assert.Equal("1 position has no price and no exchange rate to convert the cost: not counted.", many[1]);
        Assert.Equal(2, many.Count);
    }

    [Fact]
    public void Warning_IsNull_WhenAllAddsUpAndIsFresh_AndNamesWhatIsWrongOtherwise()
    {
        Assert.Null(NetWorthDisplay.Warning(Result(0, 0)));
        Assert.Equal("1 account does not add up (no value or no exchange rate).", NetWorthDisplay.Warning(Result(1, 0)));
        Assert.Equal("2 accounts have data older than 45 days.", NetWorthDisplay.Warning(Result(0, 2)));
        Assert.Equal("2 accounts do not add up (no value or no exchange rate); 1 account has data older than 45 days.", NetWorthDisplay.Warning(Result(2, 1)));
    }

    [Fact]
    public void Detail_AlsoShowsTheCashOfACashAccount_AndWarnsAboutACurrencyWithoutRate()
    {
        AccountCashDto counted = new("EUR", 100m, new DateTime(2026, 1, 1), 100m, 100m, null);
        AccountCashDto lost = new("GBP", 80m, new DateTime(2026, 1, 1), null, null, "NoFxRate");
        NetWorthLineDto allCounted = new(Guid.NewGuid(), "Revolut", "Cash", "EUR", 100m, 100m, 100m, null, null, false, null, null, 0, new[] { counted });
        NetWorthLineDto partial = new(Guid.NewGuid(), "Revolut", "Cash", "EUR", 100m, 100m, 100m, null, null, false, null, null, 0, new[] { counted, lost });

        Assert.True(NetWorthDisplay.HasDetail(partial));
        Assert.Null(NetWorthDisplay.PartialCashWarning(allCounted));
        Assert.Null(NetWorthDisplay.PartialCashWarning(Line()));
        Assert.Equal("1 currency has no exchange rate: that cash is not counted.", NetWorthDisplay.PartialCashWarning(partial));
    }

    [Fact]
    public void Detail_IsOnlyForLinesWithPositions_AndKeysTheLineWithoutAnAccount()
    {
        NetWorthLineDto account = new(Guid.NewGuid(), "Broker", "Brokerage", "EUR", 100m, 10m, 10m, null, null, false, null, new List<AccountPositionDto>());
        NetWorthLineDto left = new(null, "Investments without an account", "Investments", "EUR", 100m, 10m, 10m, null, null, false, null, new List<AccountPositionDto>());

        Assert.True(NetWorthDisplay.HasDetail(account));
        Assert.False(NetWorthDisplay.HasDetail(Line()));
        Assert.Equal(account.AccountId.ToString(), NetWorthDisplay.LineKey(account));
        Assert.Equal("unassigned", NetWorthDisplay.LineKey(left));
    }

    [Fact]
    public void Position_ShowsTheQuantityWithFractionsAndTheValueOrWhyThereIsNone()
    {
        Assert.Equal("2.5", NetWorthDisplay.PositionQuantity(2.5m));
        Assert.Equal("1,234", NetWorthDisplay.PositionQuantity(1234m));
        Assert.Equal("0.1235", NetWorthDisplay.PositionQuantity(0.12345m));
        Assert.Equal("250.00 €", NetWorthDisplay.PositionValue(new AccountPositionDto("A", 1m, "EUR", 250m, false)));
        Assert.Equal("No price, no exchange rate", NetWorthDisplay.PositionValue(new AccountPositionDto("A", 1m, "CHF", null, true)));
    }

    [Fact]
    public void OptionsNote_SaysHowManyAreOpen_OrNothing()
    {
        Assert.Null(NetWorthDisplay.OptionsNote(0));
        Assert.Equal("1 open option contract is not counted: options have no market price.", NetWorthDisplay.OptionsNote(1));
        Assert.Equal("3 open option contracts are not counted: options have no market price.", NetWorthDisplay.OptionsNote(3));
    }

    [Fact]
    public void UnassignedWarning_AppearsOnlyWhenTheLineWithoutAnAccountIsThere()
    {
        NetWorthLineDto left = new(null, "Investments without an account", "Investments", "EUR", 100m, 10m, 10m, null, null, false, null, new List<AccountPositionDto>());
        NetWorthDto with = new(new DateTime(2026, 12, 6), 0m, 0m, 0m, new List<NetWorthClassDto> { new("Investments", 1, 10m, null, new List<NetWorthLineDto> { left }) }, null, 0, 0, 45);

        Assert.Null(NetWorthDisplay.UnassignedWarning(Result(0, 0)));
        Assert.Contains("not in any open Funds or Brokerage account", NetWorthDisplay.UnassignedWarning(with));
    }
}
