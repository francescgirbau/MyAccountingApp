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
    public void InvestmentNotes_AlwaysSayTheBrokerCashIsMissing_AndCountThePositionsAtCost()
    {
        IReadOnlyList<string> only = NetWorthDisplay.InvestmentNotes(null);
        IReadOnlyList<string> one = NetWorthDisplay.InvestmentNotes(new NetWorthInvestmentsDto(800m, 300m, 1, 0));
        IReadOnlyList<string> many = NetWorthDisplay.InvestmentNotes(new NetWorthInvestmentsDto(800m, 1300m, 2, 1));

        Assert.Equal(new[] { "The cash held inside the brokers is not included yet." }, only);
        Assert.Equal("1 position valued at cost (300.00 €), as they have no price.", one[0]);
        Assert.Equal(2, one.Count);
        Assert.Equal("2 positions valued at cost (1,300.00 €), as they have no price.", many[0]);
        Assert.Equal("1 position has no price and no exchange rate to convert the cost: not counted.", many[1]);
        Assert.Equal(3, many.Count);
    }

    [Fact]
    public void Warning_IsNull_WhenAllAddsUpAndIsFresh_AndNamesWhatIsWrongOtherwise()
    {
        Assert.Null(NetWorthDisplay.Warning(Result(0, 0)));
        Assert.Equal("1 account does not add up (no value or no exchange rate).", NetWorthDisplay.Warning(Result(1, 0)));
        Assert.Equal("2 accounts have data older than 45 days.", NetWorthDisplay.Warning(Result(0, 2)));
        Assert.Equal("2 accounts do not add up (no value or no exchange rate); 1 account has data older than 45 days.", NetWorthDisplay.Warning(Result(2, 1)));
    }
}
