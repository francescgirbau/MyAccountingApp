using MyAccountingApp.Application.Interfaces;
using MyAccountingApp.Application.Services;
using MyAccountingApp.Contracts;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;
using MyAccountingApp.Domain.ValueObjects;
using MyAccountingApp.TestUtilities.Fakes;

namespace MyAccountingApp.Application.Tests.Services;

public sealed class NetWorthQueryTests
{
    private static readonly DateTime Today = DateTime.Today;

    private readonly FakeAccountRepository _accounts = new();
    private readonly FakeBalanceRepository _balances = new();
    private readonly FakeLoanRepository _loans = new();
    private readonly FakeLoanMovementRepository _movements = new();
    private readonly FakeConversionRepository _conversions = new();
    private PortfolioOverviewDto _overview = Overview(0m);

    // The real valuation service and converter over cached rates: only the portfolio overview is a stand-in.
    private NetWorthQuery Query
    {
        get
        {
            ToEurConverter toEur = new(new CurrencyRateService(this._conversions, new FakeCurrencyConverter(), Currencies.EUR, new FakeApiQuotaManager { CanConsumeResult = false }, new FakePendingWorkQueue()));
            AccountValuationService valuations = new(this._accounts, this._balances, new LoanQuery(this._loans, this._movements), toEur);
            return new NetWorthQuery(this._accounts, valuations, new StubOverview(() => this._overview), toEur);
        }
    }

    private static PortfolioOverviewDto Overview(decimal marketValueEur, params PortfolioPositionRowDto[] positions) =>
        new(marketValueEur, 0m, 0m, null, null, false, positions.Count(p => !p.IsPriced), positions, Array.Empty<AllocationSliceDto>(), Array.Empty<AllocationSliceDto>());

    private static PortfolioPositionRowDto Priced(string symbol, decimal marketValueEur) =>
        new(symbol, 1m, 1m, "EUR", 1m, marketValueEur, marketValueEur, 0m, 0m, null, null, null, 1m, null, true, false);

    private static PortfolioPositionRowDto Unpriced(string symbol, decimal cost, string currency) =>
        new(symbol, 1m, cost, currency, null, null, null, null, null, null, null, null, null, null, false, false);

    private static NetWorthClassDto Class(NetWorthDto result, string key) => result.Classes.Single(c => c.Key == key);

    private static NetWorthLineDto Line(NetWorthDto result, string name) => result.Classes.SelectMany(c => c.Lines).Single(l => l.Name == name);

    private void Rates(DateTime day, params (Currencies Currency, decimal PerEur)[] quotes) =>
        this._conversions.AddOrUpdate(new Conversion(day, Currencies.EUR, quotes.ToDictionary(q => q.Currency, q => q.PerEur)));

    private Account Add(string name, AccountKind kind, string currency = "EUR", decimal ownership = 100m, DateTime? openedOn = null, DateTime? closedOn = null)
    {
        Account account = new(Guid.NewGuid(), name, null, kind, currency, ownership, openedOn, closedOn);
        this._accounts.Modify(book =>
        {
            book.Accounts.Add(account);
            return true;
        });
        return account;
    }

    private void Entry(Account account, DateTime date, decimal amount) =>
        this._balances.Modify(all =>
        {
            all.Add(new BalanceCheckpoint(Guid.NewGuid(), account.Id, date, amount, account.Currency, BalanceOrigin.Manual, null, null));
            return true;
        });

    [Fact]
    public async Task NetWorth_AddsTheOwnShareOfAssetsAndSubtractsTheDebts_ByClassWithPercentOfAssets()
    {
        // 1100 USD at 1.10 USD per EUR is 1000 EUR; 0.5 BTC at 0.00002 BTC per EUR (50000 EUR per BTC) is 25000 EUR.
        this.Rates(Today, (Currencies.USD, 1.10m), (Currencies.BTC, 0.00002m));
        Account abn = this.Add("ABN", AccountKind.Cash);
        this.Entry(abn, Today.AddDays(-10), 1000m);
        Account chase = this.Add("Chase", AccountKind.Cash, "USD");
        this.Entry(chase, Today.AddDays(-3), 1100m);
        Account ledger = this.Add("Ledger", AccountKind.Crypto, "BTC");
        this.Entry(ledger, Today.AddDays(-20), 0.5m);

        // The flat is held at 50%: 400000 counts as 200000. The mortgage too: 300000 counts as 150000.
        Account flat = this.Add("Pis", AccountKind.Property, ownership: 50m);
        this.Entry(flat, Today.AddDays(-30), 400000m);
        Account mortgage = this.Add("Hipoteca", AccountKind.Liability, ownership: 50m);
        this.Entry(mortgage, Today.AddDays(-30), 300000m);
        this._overview = Overview(5000m, Priced("AAA", 5000m));

        NetWorthDto result = await this.Query.GetAsync(Today);

        // Assets 2000 + 5000 + 25000 + 200000 = 232000; debts 150000; net worth 82000.
        Assert.Equal(232000m, result.AssetsEur);
        Assert.Equal(150000m, result.LiabilitiesEur);
        Assert.Equal(82000m, result.NetWorthEur);
        Assert.Equal(new[] { "Cash", "Investments", "Crypto", "Property", "Liability" }, result.Classes.Select(c => c.Key));
        Assert.Equal(new[] { 1, 1, 1, 1, -1 }, result.Classes.Select(c => c.Sign));
        Assert.Equal(new[] { 2000m, 5000m, 25000m, 200000m, 150000m }, result.Classes.Select(c => c.TotalEur));
        Assert.Equal(2000m / 232000m, Class(result, "Cash").PercentOfAssets);
        Assert.Equal(200000m / 232000m, Class(result, "Property").PercentOfAssets);
        Assert.Equal(150000m / 232000m, Class(result, "Liability").PercentOfAssets);

        NetWorthLineDto flatLine = Line(result, "Pis");
        Assert.Equal((400000m, 200000m, 50m, "EUR"), (flatLine.Value, flatLine.OwnShareEur, flatLine.OwnershipPercent, flatLine.Currency));
        Assert.Equal(Today.AddDays(-30), flatLine.AsOf);
        Assert.Equal(30, flatLine.AgeDays);
        Assert.Equal((1100m, 1000m), (Line(result, "Chase").Value, Line(result, "Chase").OwnShareEur));
        Assert.Equal((0.5m, 25000m, "BTC"), (Line(result, "Ledger").Value, Line(result, "Ledger").OwnShareEur, Line(result, "Ledger").Currency));
        Assert.Equal(0, result.NotCountedAccountCount);
        Assert.Equal(0, result.StaleAccountCount);
    }

    [Fact]
    public async Task NetWorth_ListsAnAccountWithoutValueOrWithoutRate_WithItsReason_AndDoesNotAddIt()
    {
        this.Rates(Today, (Currencies.USD, 1.10m));
        Account abn = this.Add("ABN", AccountKind.Cash);
        this.Entry(abn, Today, 1000m);
        this.Add("Sense dades", AccountKind.Cash);
        Account swiss = this.Add("Banc suís", AccountKind.Cash, "CHF");
        this.Entry(swiss, Today, 700m);

        NetWorthDto result = await this.Query.GetAsync(Today);

        NetWorthLineDto none = Line(result, "Sense dades");
        Assert.Equal((null, null, "NoValue"), (none.Value, none.OwnShareEur, none.Reason));
        Assert.Null(none.AsOf);
        Assert.False(none.IsStale);
        NetWorthLineDto noRate = Line(result, "Banc suís");
        Assert.Equal((700m, null, "NoFxRate"), (noRate.Value, noRate.OwnShareEur, noRate.Reason));
        Assert.Null(Line(result, "ABN").Reason);
        Assert.Equal(1000m, Class(result, "Cash").TotalEur);
        Assert.Equal(1000m, result.NetWorthEur);
        Assert.Equal(2, result.NotCountedAccountCount);
    }

    [Fact]
    public async Task NetWorth_FlagsDataOlderThan45Days_ButNotExactly45()
    {
        Account recent = this.Add("Fa 45", AccountKind.Cash);
        this.Entry(recent, Today.AddDays(-45), 100m);
        Account old = this.Add("Fa 46", AccountKind.Cash);
        this.Entry(old, Today.AddDays(-46), 200m);

        NetWorthDto result = await this.Query.GetAsync(Today);

        Assert.Equal((45, false), (Line(result, "Fa 45").AgeDays, Line(result, "Fa 45").IsStale));
        Assert.Equal((46, true), (Line(result, "Fa 46").AgeDays, Line(result, "Fa 46").IsStale));
        Assert.Equal(45, result.StaleAfterDays);
        Assert.Equal(1, result.StaleAccountCount);

        // An old figure still adds up: it is only flagged.
        Assert.Equal(300m, result.NetWorthEur);
    }

    [Fact]
    public async Task NetWorth_LeavesOutClosedAccountsAndThoseNotOpenedYet()
    {
        Account open = this.Add("Obert", AccountKind.Cash);
        this.Entry(open, Today.AddDays(-5), 100m);
        Account closedYesterday = this.Add("Tancat ahir", AccountKind.Cash, closedOn: Today.AddDays(-1));
        this.Entry(closedYesterday, Today.AddDays(-5), 10m);
        Account closedToday = this.Add("Tancat avui", AccountKind.Cash, closedOn: Today);
        this.Entry(closedToday, Today.AddDays(-5), 20m);
        Account closesTomorrow = this.Add("Es tanca demà", AccountKind.Cash, closedOn: Today.AddDays(1));
        this.Entry(closesTomorrow, Today.AddDays(-5), 40m);
        Account notYet = this.Add("Encara no obert", AccountKind.Cash, openedOn: Today.AddDays(1));
        this.Entry(notYet, Today.AddDays(-5), 80m);

        NetWorthDto result = await this.Query.GetAsync(Today);

        Assert.Equal(new[] { "Es tanca demà", "Obert" }, Class(result, "Cash").Lines.Select(l => l.Name));
        Assert.Equal(140m, result.NetWorthEur);
    }

    [Fact]
    public async Task NetWorth_ValuesThePositionsWithoutPriceAtCost_AndSaysHowMany()
    {
        // 1100 USD at 1.10 USD per EUR is 1000 EUR; 800 priced + 300 EUR + 1000 EUR at cost = 2100. No rate for CHF: one position without value.
        this.Rates(Today, (Currencies.USD, 1.10m));
        this._overview = Overview(
            800m,
            Priced("AAA", 800m),
            Unpriced("BBB", 300m, "EUR"),
            Unpriced("CCC", 1100m, "USD"),
            Unpriced("DDD", 50m, "CHF"));

        NetWorthDto result = await this.Query.GetAsync(Today);

        NetWorthLineDto line = Assert.Single(Class(result, "Investments").Lines);
        Assert.Equal((2100m, 2100m, null), (line.Value, line.OwnShareEur, line.Reason));
        Assert.Null(line.AccountId);
        Assert.Equal(new NetWorthInvestmentsDto(800m, 1300m, 2, 1), result.Investments);
        Assert.Equal(2100m, result.NetWorthEur);
    }

    [Fact]
    public async Task NetWorth_OnAPastDay_ReadsTheAccountsThen_AndHasNoValueForTheInvestments()
    {
        Account abn = this.Add("ABN", AccountKind.Cash);
        this.Entry(abn, new DateTime(2024, 1, 1), 1000m);
        this.Entry(abn, new DateTime(2025, 1, 1), 2000m);
        this._overview = Overview(9999m, Priced("AAA", 9999m));

        NetWorthDto result = await this.Query.GetAsync(new DateTime(2024, 6, 30, 15, 0, 0));

        Assert.Equal(new DateTime(2024, 6, 30), result.AsOf);
        NetWorthLineDto cash = Line(result, "ABN");
        Assert.Equal((1000m, new DateTime(2024, 1, 1), 181), (cash.OwnShareEur, cash.AsOf, cash.AgeDays));
        Assert.True(cash.IsStale);
        NetWorthLineDto investments = Assert.Single(Class(result, "Investments").Lines);
        Assert.Equal((null, "OnlyAvailableToday"), (investments.OwnShareEur, investments.Reason));
        Assert.Null(result.Investments);
        Assert.Equal(1000m, result.NetWorthEur);

        // The investments line is not an account: it does not count as one that does not add up.
        Assert.Equal(0, result.NotCountedAccountCount);
    }

    [Fact]
    public async Task NetWorth_LeavesFundsAndBrokerageAccountsToTheInvestmentsLine()
    {
        Account fund = this.Add("Fons", AccountKind.Funds);
        this.Entry(fund, Today, 123m);
        this.Add("Broker", AccountKind.Brokerage);
        this._overview = Overview(500m, Priced("AAA", 500m));

        NetWorthDto result = await this.Query.GetAsync(Today);

        Assert.All(result.Classes.Where(c => c.Key != "Investments"), c => Assert.Empty(c.Lines));
        Assert.Equal("Investments", Assert.Single(Class(result, "Investments").Lines).Name);
        Assert.Equal(500m, result.NetWorthEur);
        Assert.Equal(0, result.NotCountedAccountCount);
    }

    [Fact]
    public async Task NetWorth_WithNothing_IsZeroWithoutPercents()
    {
        NetWorthDto result = await this.Query.GetAsync(Today);

        Assert.Equal((0m, 0m, 0m), (result.NetWorthEur, result.AssetsEur, result.LiabilitiesEur));
        Assert.Equal(5, result.Classes.Count);
        Assert.All(result.Classes, c => Assert.Null(c.PercentOfAssets));
    }

    [Fact]
    public async Task NetWorth_AMortgageBiggerThanTheAssets_GivesANegativeNetWorth()
    {
        Account abn = this.Add("ABN", AccountKind.Cash);
        this.Entry(abn, Today, 1000m);
        Account mortgage = this.Add("Hipoteca", AccountKind.Liability);
        this.Entry(mortgage, Today, 4000m);

        NetWorthDto result = await this.Query.GetAsync(Today);

        Assert.Equal(-3000m, result.NetWorthEur);
        Assert.Equal(4m, Class(result, "Liability").PercentOfAssets);
    }

    private sealed class StubOverview : IPortfolioOverviewQuery
    {
        private readonly Func<PortfolioOverviewDto> _overview;

        public StubOverview(Func<PortfolioOverviewDto> overview) => this._overview = overview;

        public Task<PortfolioOverviewDto> GetOverviewAsync(DateOnly asOf, CancellationToken cancellationToken = default) => Task.FromResult(this._overview());
    }
}
