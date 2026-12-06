using MyAccountingApp.Application.Interfaces;
using MyAccountingApp.Application.Services;
using MyAccountingApp.Contracts;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;
using MyAccountingApp.Domain.Interfaces;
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
    private readonly FakeOptionRepository _options = new();
    private readonly InMemoryLots _lots = new();
    private readonly Dictionary<string, Money> _prices = new();

    // Everything is real (valuation, converter over cached rates, portfolio overview over the fake lots and prices).
    private NetWorthQuery Query => new(this._accounts, this.Valuations);

    private AccountValuationService Valuations => new(this._accounts, this._balances, new LoanQuery(this._loans, this._movements), this.ToEur, this.Overview, this._options);

    private PortfolioOverviewQuery Overview => new(this._lots, new FakeMarketPriceService(this._prices), this._conversions);

    private ToEurConverter ToEur => new(new CurrencyRateService(this._conversions, new FakeCurrencyConverter(), Currencies.EUR, new FakeApiQuotaManager { CanConsumeResult = false }, new FakePendingWorkQueue()));

    private static NetWorthClassDto Class(NetWorthDto result, string key) => result.Classes.Single(c => c.Key == key);

    private static NetWorthLineDto Line(NetWorthDto result, string name) => result.Classes.SelectMany(c => c.Lines).Single(l => l.Name == name);

    private static AssetTransaction Lot(string? source, string symbol, decimal quantity, decimal amount, string currency = "EUR", AssetTransactionType type = AssetTransactionType.Buy, int daysAgo = 30) =>
        new(new Transaction(Guid.NewGuid(), Today.AddDays(-daysAgo), $"{type} {symbol}", new Money(amount, currency), TransactionCategory.INCOME), symbol, quantity, type, source);

    private static OptionTransaction OptionLeg(string source, string symbol, decimal quantity, AssetTransactionType type) =>
        new(new Transaction(Guid.NewGuid(), Today.AddDays(-10), symbol, new Money(100m, "EUR"), TransactionCategory.INCOME, source), symbol, "ISIN", quantity, type);

    private static (string Symbol, decimal Quantity, decimal? ValueEur, bool AtCost) Only(NetWorthLineDto line)
    {
        AccountPositionDto position = Assert.Single(line.Positions!);
        return (position.Symbol, position.Quantity, position.ValueEur, position.AtCost);
    }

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

    /// <summary>Adds a Funds or Brokerage account that owns the sources the pattern matches.</summary>
    private Account Investment(string name, string pattern, AccountKind kind = AccountKind.Brokerage, decimal ownership = 100m, DateTime? closedOn = null)
    {
        Account account = this.Add(name, kind, ownership: ownership, closedOn: closedOn);
        this.Rule(pattern, account);
        return account;
    }

    private void Rule(string pattern, Account account) =>
        this._accounts.Modify(book =>
        {
            book.Rules.Add(new SourceRule(Guid.NewGuid(), pattern, account.Id));
            return true;
        });

    private void Price(string symbol, decimal price, string currency = "EUR") => this._prices[symbol] = new Money(price, currency);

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

        // 10 AAA bought for 3000 and worth 500 each: 5000.
        this.Investment("Broker", "broker*.csv");
        this._lots.Add(Lot("broker.csv", "AAA", 10m, 3000m));
        this.Price("AAA", 500m);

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
        this.Investment("Broker", "broker*.csv");
        this._lots.Add(Lot("broker.csv", "AAA", 1m, 100m));
        this.Price("AAA", 800m);
        this._lots.Add(Lot("broker.csv", "BBB", 1m, 300m));
        this._lots.Add(Lot("broker.csv", "CCC", 1m, 1100m, "USD"));
        this._lots.Add(Lot("broker.csv", "DDD", 1m, 50m, "CHF"));

        NetWorthDto result = await this.Query.GetAsync(Today);

        NetWorthLineDto line = Assert.Single(Class(result, "Investments").Lines);
        Assert.Equal((2100m, 2100m, null), (line.Value, line.OwnShareEur, line.Reason));
        Assert.Equal("Broker", line.Name);
        Assert.Equal(
            new (string, decimal?, bool)[] { ("AAA", 800m, false), ("BBB", 300m, true), ("CCC", 1000m, true), ("DDD", null, true) },
            line.Positions!.Select(p => (p.Symbol, p.ValueEur, p.AtCost)));
        Assert.Equal(new NetWorthInvestmentsDto(800m, 1300m, 2, 1), result.Investments);
        Assert.Equal(2100m, result.NetWorthEur);
    }

    [Fact]
    public async Task NetWorth_OnAPastDay_ReadsTheAccountsThen_AndHasNoValueForTheInvestmentAccounts()
    {
        Account abn = this.Add("ABN", AccountKind.Cash);
        this.Entry(abn, new DateTime(2024, 1, 1), 1000m);
        this.Entry(abn, new DateTime(2025, 1, 1), 2000m);
        this.Investment("Broker", "broker*.csv");
        this._lots.Add(Lot("broker.csv", "AAA", 1m, 9000m));
        this._lots.Add(Lot("other.csv", "BBB", 1m, 10m));
        this.Price("AAA", 9999m);

        NetWorthDto result = await this.Query.GetAsync(new DateTime(2024, 6, 30, 15, 0, 0));

        Assert.Equal(new DateTime(2024, 6, 30), result.AsOf);
        NetWorthLineDto cash = Line(result, "ABN");
        Assert.Equal((1000m, new DateTime(2024, 1, 1), 181), (cash.OwnShareEur, cash.AsOf, cash.AgeDays));
        Assert.True(cash.IsStale);

        // The portfolio knows no past: the account says so, and the positions without an account are not read either.
        NetWorthLineDto investments = Assert.Single(Class(result, "Investments").Lines);
        Assert.Equal(("Broker", null, "OnlyAvailableToday"), (investments.Name, investments.OwnShareEur, investments.Reason));
        Assert.Null(result.Investments);
        Assert.Equal(1000m, result.NetWorthEur);

        // It is not an account that does not add up: it is a day that cannot be read.
        Assert.Equal(0, result.NotCountedAccountCount);
    }

    [Fact]
    public async Task NetWorth_ListsOneLinePerFundsAndBrokerageAccount_EachWithItsOwnPositions()
    {
        Account fund = this.Investment("Fons", "fund*.csv", AccountKind.Funds);
        Account broker = this.Investment("Broker", "broker*.csv");
        this._lots.Add(Lot("fund.csv", "FUND_A", 2.5m, 200m));
        this._lots.Add(Lot("broker.csv", "AAA", 10m, 100m));
        this.Price("FUND_A", 100m);
        this.Price("AAA", 20m);

        NetWorthDto result = await this.Query.GetAsync(Today);

        Assert.All(result.Classes.Where(c => c.Key != "Investments"), c => Assert.Empty(c.Lines));
        NetWorthClassDto investments = Class(result, "Investments");
        Assert.Equal(new[] { "Broker", "Fons" }, investments.Lines.Select(l => l.Name));

        // 2.5 FUND_A at 100 = 250; 10 AAA at 20 = 200.
        NetWorthLineDto brokerLine = Line(result, "Broker");
        NetWorthLineDto fundLine = Line(result, "Fons");
        Assert.Equal((200m, broker.Id, "Brokerage", "EUR"), (brokerLine.OwnShareEur, brokerLine.AccountId, brokerLine.Kind, brokerLine.Currency));
        Assert.Equal((250m, fund.Id, "Funds"), (fundLine.OwnShareEur, fundLine.AccountId, fundLine.Kind));
        Assert.Equal(450m, investments.TotalEur);
        Assert.Equal(450m, result.NetWorthEur);
        Assert.Equal(("FUND_A", 2.5m, 250m, false), Only(fundLine));
        Assert.Equal(("AAA", 10m, 200m, false), Only(brokerLine));
        Assert.Equal(0, result.NotCountedAccountCount);
        Assert.NotNull(brokerLine.AsOf);
    }

    [Fact]
    public async Task NetWorth_TwoAccountsWithTheSameSymbol_EachValuesOnlyItsOwnLots()
    {
        // AAA at 20 EUR. Broker 1 bought 10 for 100. Broker 2 bought 5 for 80 and sold 2 for 30, so it still holds 3.
        this.Investment("Broker 1", "one*.csv");
        this.Investment("Broker 2", "two*.csv");
        this._lots.Add(Lot("one.csv", "AAA", 10m, 100m, daysAgo: 60));
        this._lots.Add(Lot("two.csv", "AAA", 5m, 80m, daysAgo: 50));
        this._lots.Add(Lot("two.csv", "AAA", 2m, 30m, type: AssetTransactionType.Sell, daysAgo: 5));
        this.Price("AAA", 20m);

        NetWorthDto result = await this.Query.GetAsync(Today);

        // 10 x 20 = 200 and 3 x 20 = 60: the sale of the second account does not eat the lot of the first.
        Assert.Equal(("AAA", 10m, 200m, false), Only(Line(result, "Broker 1")));
        Assert.Equal(("AAA", 3m, 60m, false), Only(Line(result, "Broker 2")));
        Assert.Equal(260m, Class(result, "Investments").TotalEur);
    }

    [Fact]
    public async Task NetWorth_ThePositionsWithoutAnAccount_AreTheirOwnLine_AndStillCount()
    {
        // One lot has a file no rule covers, one has no file, one belongs to a cash account, and one to a closed broker.
        Account cash = this.Add("ABN", AccountKind.Cash);
        this.Rule("abn*.csv", cash);
        this.Entry(cash, Today, 10m);
        this.Investment("Broker", "broker*.csv");
        this.Investment("Antic", "antic*.csv", closedOn: Today.AddDays(-1));
        this._lots.Add(Lot("broker.csv", "AAA", 10m, 100m));
        this._lots.Add(Lot("unknown.csv", "BBB", 1m, 50m));
        this._lots.Add(Lot(null, "CCC", 2m, 40m));
        this._lots.Add(Lot("abn_2025.csv", "DDD", 4m, 30m));
        this._lots.Add(Lot("antic.csv", "EEE", 3m, 60m));
        this.Price("AAA", 20m);
        this.Price("BBB", 70m);
        this.Price("EEE", 1000m);

        NetWorthDto result = await this.Query.GetAsync(Today);

        NetWorthClassDto investments = Class(result, "Investments");
        Assert.Equal(new[] { "Broker", "Investments without an account" }, investments.Lines.Select(l => l.Name));
        NetWorthLineDto left = Line(result, "Investments without an account");
        Assert.Null(left.AccountId);
        Assert.Equal("Investments", left.Kind);

        // BBB 1 x 70 = 70; CCC at cost 40; DDD at cost 30; the closed broker's EEE 3 x 1000 = 3000. AAA is the account's: 200.
        Assert.Equal(3140m, left.OwnShareEur);
        Assert.Equal(new[] { "BBB", "CCC", "DDD", "EEE" }, left.Positions!.Select(p => p.Symbol));
        Assert.Equal(new[] { 70m, 40m, 30m, 3000m }, left.Positions!.Select(p => p.ValueEur!.Value));
        Assert.Equal(200m, Line(result, "Broker").OwnShareEur);
        Assert.Equal(3340m, investments.TotalEur);
        Assert.Equal(3350m, result.NetWorthEur);

        // It is not an account: it does not count as one that does not add up.
        Assert.Equal(0, result.NotCountedAccountCount);
        Assert.Equal(0, result.StaleAccountCount);
    }

    [Fact]
    public async Task NetWorth_WithEveryLotInAnAccount_HasNoLineWithoutAnAccount()
    {
        this.Investment("Broker", "broker*.csv");
        this._lots.Add(Lot("broker.csv", "AAA", 1m, 10m));

        NetWorthDto result = await this.Query.GetAsync(Today);

        Assert.Equal("Broker", Assert.Single(Class(result, "Investments").Lines).Name);
    }

    [Fact]
    public async Task NetWorth_AnInvestmentAccountWithoutPositions_IsWorthZeroAndCounts()
    {
        this.Investment("Buit", "buit*.csv", AccountKind.Funds);

        NetWorthDto result = await this.Query.GetAsync(Today);

        NetWorthLineDto line = Line(result, "Buit");
        Assert.Equal((0m, 0m, null), (line.Value, line.OwnShareEur, line.Reason));
        Assert.Empty(line.Positions!);
        Assert.Null(line.AsOf);
        Assert.False(line.IsStale);
        Assert.Equal(0, result.NotCountedAccountCount);
        Assert.Equal(0m, result.NetWorthEur);
    }

    [Fact]
    public async Task NetWorth_TheInvestmentsTotal_IsTheValueTheProvisionalLineGave()
    {
        // The provisional line of PAT-5 was the market value of the overview plus the cost of the positions it could not value.
        // 1100 USD at 1.10 USD per EUR is 1000 EUR.
        this.Rates(Today, (Currencies.USD, 1.10m));
        this.Investment("Fons", "fund*.csv", AccountKind.Funds);
        this.Investment("Broker", "broker*.csv");
        this._lots.Add(Lot("fund.csv", "FUND_A", 2.5m, 200m));
        this._lots.Add(Lot("broker.csv", "AAA", 10m, 100m));
        this._lots.Add(Lot("broker.csv", "USD1", 2m, 1100m, "USD"));
        this._lots.Add(Lot("broker.csv", "NOPRICE", 1m, 300m));
        this._lots.Add(Lot("elsewhere.csv", "AAA", 4m, 40m));
        this._lots.Add(Lot("elsewhere.csv", "ZZZ", 1m, 75m));
        this.Price("FUND_A", 100m);
        this.Price("AAA", 20m);
        this.Price("USD1", 550m, "USD");

        PortfolioOverviewDto overview = await this.Overview.GetOverviewAsync(DateOnly.FromDateTime(Today));
        decimal provisional = overview.MarketValueEur + 300m + 75m;
        NetWorthDto result = await this.Query.GetAsync(Today);

        // By hand: FUND_A 250 + AAA (10 + 4) x 20 = 280 + USD1 2 x 550 USD = 1000 EUR + at cost 300 and 75 = 1905.
        Assert.Equal(1905m, provisional);
        Assert.Equal(3, Class(result, "Investments").Lines.Count);
        Assert.InRange(Math.Abs(Class(result, "Investments").TotalEur - provisional), 0m, 0.01m);
        Assert.Equal(1905m, Class(result, "Investments").TotalEur);
        Assert.Equal(new NetWorthInvestmentsDto(1530m, 375m, 2, 0), result.Investments);
    }

    [Fact]
    public async Task NetWorth_TheOpenOptions_AreSaidButNotCounted()
    {
        this.Investment("Broker", "broker*.csv");
        this._lots.Add(Lot("broker.csv", "AAA", 1m, 10m));
        this.Price("AAA", 20m);

        // OPEN is sold and still open; CLOSED is bought and sold back; ELSEWHERE is open but belongs to no account.
        this._options.Add(OptionLeg("broker.csv", "OPEN", 2m, AssetTransactionType.Sell));
        this._options.Add(OptionLeg("broker.csv", "CLOSED", 1m, AssetTransactionType.Buy));
        this._options.Add(OptionLeg("broker.csv", "CLOSED", 1m, AssetTransactionType.Sell));
        this._options.Add(OptionLeg("elsewhere.csv", "ELSEWHERE", 1m, AssetTransactionType.Buy));

        NetWorthDto result = await this.Query.GetAsync(Today);

        Assert.Equal((20m, 1), (Line(result, "Broker").OwnShareEur, Line(result, "Broker").OpenOptionCount));

        // The option of no account is not lost either: its line says it, with no value.
        NetWorthLineDto left = Line(result, "Investments without an account");
        Assert.Equal((0m, 1), (left.OwnShareEur, left.OpenOptionCount));
        Assert.Empty(left.Positions!);
        Assert.Equal(20m, result.NetWorthEur);
    }

    [Fact]
    public async Task NetWorth_AnInvestmentAccountHeldAtHalf_CountsHalfOfItsPositions()
    {
        this.Investment("Compartit", "shared*.csv", ownership: 50m);
        this._lots.Add(Lot("shared.csv", "AAA", 10m, 100m));
        this.Price("AAA", 20m);

        NetWorthDto result = await this.Query.GetAsync(Today);

        NetWorthLineDto line = Line(result, "Compartit");
        Assert.Equal((200m, 100m, 50m), (line.Value, line.OwnShareEur, line.OwnershipPercent));
        Assert.Equal(100m, result.NetWorthEur);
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

    [Fact]
    public async Task NetWorth_ACashAccountInSeveralCurrencies_CountsAllOfThem()
    {
        // Revolut: EUR 1000 and USD 1100 / 1.10 = 1000 EUR.
        this.Rates(Today, (Currencies.USD, 1.10m));
        Account revolut = this.Add("Revolut", AccountKind.Cash);
        this.Entry(revolut, Today, 1000m);
        this._balances.Modify(all =>
        {
            all.Add(new BalanceCheckpoint(Guid.NewGuid(), revolut.Id, Today, 1100m, "USD", BalanceOrigin.Csv, "Revolut.csv", null));
            return true;
        });

        NetWorthDto result = await this.Query.GetAsync(Today);

        NetWorthLineDto line = Line(result, "Revolut");
        Assert.Equal((1000m, 2000m, null), (line.Value, line.OwnShareEur, line.Reason));
        Assert.Equal(new[] { "EUR", "USD" }, line.CashBalances!.Select(c => c.Currency));
        Assert.Equal(2000m, Class(result, "Cash").TotalEur);
        Assert.Equal(0, result.NotCountedAccountCount);
    }

    [Fact]
    public async Task NetWorth_ACashAccountWithOnlyAnotherCurrencyThanItsOwn_IsNotWithoutValue()
    {
        this.Rates(Today, (Currencies.USD, 1.10m));
        Account usd = this.Add("Compte en dòlars", AccountKind.Cash);
        this._balances.Modify(all =>
        {
            all.Add(new BalanceCheckpoint(Guid.NewGuid(), usd.Id, Today, 110m, "USD", BalanceOrigin.Csv, "x.csv", null));
            return true;
        });

        NetWorthDto result = await this.Query.GetAsync(Today);

        NetWorthLineDto line = Line(result, "Compte en dòlars");
        Assert.Equal((null, 100m, null), (line.Value, line.OwnShareEur, line.Reason));
    }

    [Fact]
    public async Task NetWorth_ACashAccountWithACurrencyWithoutRate_StillCountsTheRest_AndTheDetailSaysWhy()
    {
        Account revolut = this.Add("Revolut", AccountKind.Cash);
        this.Entry(revolut, Today, 1000m);
        this._balances.Modify(all =>
        {
            all.Add(new BalanceCheckpoint(Guid.NewGuid(), revolut.Id, Today, 80m, "GBP", BalanceOrigin.Csv, "Revolut.csv", null));
            return true;
        });

        NetWorthDto result = await this.Query.GetAsync(Today);

        NetWorthLineDto line = Line(result, "Revolut");
        Assert.Equal((1000m, null), (line.OwnShareEur, line.Reason));
        Assert.Equal("NoFxRate", line.CashBalances!.Single(c => c.Currency == "GBP").Reason);
        Assert.Equal(1000m, result.NetWorthEur);
    }

    [Fact]
    public async Task NetWorth_ABrokerageAccount_IsItsCashPlusItsPositions_InTheInvestments()
    {
        // Cash: EUR 200 and USD 550 / 1.10 = 500. AAA: 10 x 20 = 200. Total 900.
        this.Rates(Today, (Currencies.USD, 1.10m));
        Account broker = this.Investment("Broker", "broker*.csv");
        this._lots.Add(Lot("broker.csv", "AAA", 10m, 100m));
        this.Price("AAA", 20m);
        this.Entry(broker, Today.AddDays(-2), 200m);
        this._balances.Modify(all =>
        {
            all.Add(new BalanceCheckpoint(Guid.NewGuid(), broker.Id, Today.AddDays(-2), 550m, "USD", BalanceOrigin.Csv, "U8997440_2025_2025.csv", null));
            return true;
        });

        NetWorthDto result = await this.Query.GetAsync(Today);

        NetWorthLineDto line = Line(result, "Broker");
        Assert.Equal((900m, null), (line.OwnShareEur, line.Reason));
        Assert.Equal(2, line.CashBalances!.Count);
        Assert.Single(line.Positions!);
        Assert.Equal(900m, Class(result, "Investments").TotalEur);
    }

    private sealed class InMemoryLots : IPortfolioRepository
    {
        private readonly List<AssetTransaction> _lots = new();

        public void Add(AssetTransaction lot) => this._lots.Add(lot);

        public void AddOrUpdate(AssetTransaction assetTransaction) => this._lots.Add(assetTransaction);

        public IEnumerable<AssetTransaction> GetAssetTransactions(string symbol) => this._lots.Where(l => l.Symbol == symbol);

        public IEnumerable<AssetTransaction> GetAllTransactions() => this._lots;

        public bool Delete(Guid transactionId) => this._lots.RemoveAll(l => l.Transaction.Id == transactionId) > 0;

        public void Initialize(IEnumerable<AssetTransaction> transactions)
        {
            this._lots.Clear();
            this._lots.AddRange(transactions);
        }

        public int DeleteByYear(int year) => this._lots.RemoveAll(l => l.Transaction.Date.Year == year);

        public void Modify(Func<List<AssetTransaction>, bool> change) => throw new NotImplementedException();
    }
}
