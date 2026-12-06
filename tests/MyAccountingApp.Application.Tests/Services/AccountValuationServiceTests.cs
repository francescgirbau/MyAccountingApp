using MyAccountingApp.Application.Services;
using MyAccountingApp.Contracts;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;
using MyAccountingApp.Domain.Interfaces;
using MyAccountingApp.Domain.ValueObjects;
using MyAccountingApp.TestUtilities.Fakes;

namespace MyAccountingApp.Application.Tests.Services;

public sealed class AccountValuationServiceTests
{
    private readonly FakeAccountRepository _accounts = new();
    private readonly FakeBalanceRepository _balances = new();
    private readonly FakeLoanRepository _loans = new();
    private readonly FakeLoanMovementRepository _movements = new();
    private readonly FakeConversionRepository _conversions = new();
    private readonly FakeOptionRepository _options = new();
    private readonly List<AssetTransaction> _lots = new();
    private readonly Dictionary<string, Money> _prices = new();

    // The real converter over cached rates and no quota to fetch more: the rule of the app is "the exact day or up to 5 days before".
    // The positions come from the real portfolio overview over fake lots and prices.
    private AccountValuationService Service => new(
        this._accounts,
        this._balances,
        new LoanQuery(this._loans, this._movements),
        new ToEurConverter(new CurrencyRateService(this._conversions, new FakeCurrencyConverter(), Currencies.EUR, new FakeApiQuotaManager { CanConsumeResult = false }, new FakePendingWorkQueue())),
        new PortfolioOverviewQuery(new LotsRepository(this._lots), new FakeMarketPriceService(this._prices), this._conversions),
        this._options);

    private static LoanMovement Movement(Guid loanId, decimal amount, DateTime date, LoanMovementType type) =>
        new(Guid.NewGuid(), loanId, new Transaction(date, "Moviment", new Money(amount, "EUR"), TransactionCategory.LOAN_OUT), type);

    private void Rates(DateTime day, params (Currencies Currency, decimal PerEur)[] quotes) =>
        this._conversions.AddOrUpdate(new Conversion(day, Currencies.EUR, quotes.ToDictionary(q => q.Currency, q => q.PerEur)));

    private Account Add(AccountKind kind, string currency = "EUR", decimal ownership = 100m, Guid? loanId = null)
    {
        Account account = new(Guid.NewGuid(), kind.ToString(), null, kind, currency, ownership, loanId: loanId);
        this._accounts.Modify(book =>
        {
            book.Accounts.Add(account);
            return true;
        });
        return account;
    }

    private void Entry(Account account, DateTime date, decimal amount, string? currency = null, string? note = null, BalanceOrigin origin = BalanceOrigin.Manual) =>
        this._balances.Modify(all =>
        {
            all.Add(new BalanceCheckpoint(Guid.NewGuid(), account.Id, date, amount, currency ?? account.Currency, origin, null, note));
            return true;
        });

    private async Task<AccountValuationDto> ValueAsync(Account account, DateTime day) =>
        await this.Service.GetAsync(account.Id, day) ?? throw new InvalidOperationException("The account does not exist.");

    private Account AddInvestment(AccountKind kind, string pattern, decimal ownership = 100m, string currency = "EUR")
    {
        Account account = this.Add(kind, currency, ownership);
        this._accounts.Modify(book =>
        {
            book.Rules.Add(new SourceRule(Guid.NewGuid(), pattern, account.Id));
            return true;
        });
        return account;
    }

    private void Lot(string source, string symbol, decimal quantity, decimal amount, string currency = "EUR") =>
        this._lots.Add(new AssetTransaction(
            new Transaction(Guid.NewGuid(), DateTime.Today.AddDays(-30), $"Buy {symbol}", new Money(amount, currency), TransactionCategory.INCOME),
            symbol,
            quantity,
            AssetTransactionType.Buy,
            source));

    private Guid FatherLoan()
    {
        Guid loanId = Guid.NewGuid();

        // 30000 borrowed on 2020-01-01; repaid 5000 on 2021-06-30 and 2500 on 2022-06-30; interest does not count.
        this._loans.Add(new Loan(loanId, "Pare", LoanDirection.Borrowed, new Money(30000m, "EUR"), new DateTime(2020, 1, 1)));
        this._movements.Add(Movement(loanId, 5000m, new DateTime(2021, 6, 30), LoanMovementType.Repayment));
        this._movements.Add(Movement(loanId, 900m, new DateTime(2021, 6, 30), LoanMovementType.Interest));
        this._movements.Add(Movement(loanId, 2500m, new DateTime(2022, 6, 30), LoanMovementType.Repayment));
        return loanId;
    }

    [Fact]
    public async Task Get_IsNull_WhenTheAccountDoesNotExist()
    {
        Assert.Null(await this.Service.GetAsync(Guid.NewGuid(), new DateTime(2026, 1, 1)));
    }

    [Fact]
    public async Task Property_IsTheLastValueUpToTheDay_AndConstantBetweenEntries()
    {
        Account flat = this.Add(AccountKind.Property);
        this.Entry(flat, new DateTime(2024, 1, 1), 380000m, note: "WOZ 2024");
        this.Entry(flat, new DateTime(2025, 1, 1), 400000m, note: "WOZ 2025");
        this.Entry(flat, new DateTime(2026, 1, 1), 425000m, note: "WOZ 2026");

        AccountValuationDto on2025Mid = await this.ValueAsync(flat, new DateTime(2025, 7, 15));
        AccountValuationDto onTheDay = await this.ValueAsync(flat, new DateTime(2026, 1, 1));
        AccountValuationDto dayBefore = await this.ValueAsync(flat, new DateTime(2025, 12, 31));
        AccountValuationDto afterAll = await this.ValueAsync(flat, new DateTime(2030, 1, 1));

        Assert.Equal((400000m, new DateTime(2025, 1, 1), "checkpoint"), (on2025Mid.Value!.Value, on2025Mid.AsOf!.Value, on2025Mid.Source));
        Assert.Equal((425000m, new DateTime(2026, 1, 1)), (onTheDay.Value!.Value, onTheDay.AsOf!.Value));
        Assert.Equal((400000m, new DateTime(2025, 1, 1)), (dayBefore.Value!.Value, dayBefore.AsOf!.Value));
        Assert.Equal((425000m, new DateTime(2026, 1, 1)), (afterAll.Value!.Value, afterAll.AsOf!.Value));
    }

    [Fact]
    public async Task Property_HasNoValue_BeforeTheFirstEntry_OrWithoutEntries()
    {
        Account flat = this.Add(AccountKind.Property);
        Account empty = this.Add(AccountKind.Property);
        this.Entry(flat, new DateTime(2024, 1, 1), 380000m);

        AccountValuationDto before = await this.ValueAsync(flat, new DateTime(2023, 12, 31));
        AccountValuationDto without = await this.ValueAsync(empty, new DateTime(2026, 1, 1));

        Assert.Equal(("none", null, null, null, 1), (before.Source, before.Value, before.AsOf, before.OwnShare, before.Sign));
        Assert.Equal(("none", null, null, null, 1), (without.Source, without.Value, without.AsOf, without.OwnShare, without.Sign));
        Assert.Equal("EUR", before.Currency);
    }

    [Fact]
    public async Task OwnShare_AppliesTheOwnershipPercent_AndTheValueStaysWhole()
    {
        Account flat = this.Add(AccountKind.Property, ownership: 50m);
        Account odd = this.Add(AccountKind.Property, ownership: 33.5m);
        this.Entry(flat, new DateTime(2026, 1, 1), 425000m);
        this.Entry(odd, new DateTime(2026, 1, 1), 1000m);

        AccountValuationDto half = await this.ValueAsync(flat, new DateTime(2026, 6, 1));
        AccountValuationDto third = await this.ValueAsync(odd, new DateTime(2026, 6, 1));

        Assert.Equal((425000m, 212500m), (half.Value, half.OwnShare));
        Assert.Equal((1000m, 335m), (third.Value, third.OwnShare));
    }

    [Fact]
    public async Task Liability_IsPositiveWithSignMinusOne_AndSharedAtFiftyPercent()
    {
        Account mortgage = this.Add(AccountKind.Liability, ownership: 50m);
        this.Entry(mortgage, new DateTime(2025, 1, 1), 300000m, note: "jaaroverzicht 2025");
        this.Entry(mortgage, new DateTime(2026, 1, 1), 292000.50m, note: "jaaroverzicht 2026");

        AccountValuationDto in2025 = await this.ValueAsync(mortgage, new DateTime(2025, 12, 31));
        AccountValuationDto in2026 = await this.ValueAsync(mortgage, new DateTime(2026, 12, 6));

        Assert.Equal((300000m, 150000m, -1, "checkpoint"), (in2025.Value, in2025.OwnShare, in2025.Sign, in2025.Source));
        Assert.Equal((292000.50m, 146000.25m, -1, new DateTime(2026, 1, 1)), (in2026.Value, in2026.OwnShare, in2026.Sign, in2026.AsOf));
    }

    [Fact]
    public async Task Liability_FollowingALoan_IsTheOutstandingCapitalOnEachDate()
    {
        Account father = this.Add(AccountKind.Liability, loanId: this.FatherLoan());

        AccountValuationDto beforeStart = await this.ValueAsync(father, new DateTime(2019, 12, 31));
        AccountValuationDto atStart = await this.ValueAsync(father, new DateTime(2020, 1, 1));
        AccountValuationDto dayBeforeFirst = await this.ValueAsync(father, new DateTime(2021, 6, 29));
        AccountValuationDto onFirst = await this.ValueAsync(father, new DateTime(2021, 6, 30));
        AccountValuationDto between = await this.ValueAsync(father, new DateTime(2022, 1, 1));
        AccountValuationDto afterAll = await this.ValueAsync(father, new DateTime(2026, 12, 6));

        Assert.Equal(("none", null), (beforeStart.Source, beforeStart.Value));
        Assert.Equal((30000m, new DateTime(2020, 1, 1), "loan", -1), (atStart.Value, atStart.AsOf, atStart.Source, atStart.Sign));
        Assert.Equal(30000m, dayBeforeFirst.Value);

        // 30000 - 5000 = 25000; the 900 of interest does not reduce it.
        Assert.Equal((25000m, new DateTime(2021, 6, 30)), (onFirst.Value, onFirst.AsOf));
        Assert.Equal(25000m, between.Value);

        // 30000 - 5000 - 2500 = 22500
        Assert.Equal((22500m, 22500m, new DateTime(2022, 6, 30)), (afterAll.Value, afterAll.OwnShare, afterAll.AsOf));
    }

    [Fact]
    public async Task Liability_FollowingALoan_IgnoresTheValuesTypedInAndAppliesTheOwnership()
    {
        Account father = this.Add(AccountKind.Liability, ownership: 50m, loanId: this.FatherLoan());
        this.Entry(father, new DateTime(2021, 1, 1), 1m);

        AccountValuationDto valuation = await this.ValueAsync(father, new DateTime(2022, 7, 1));

        Assert.Equal((22500m, 11250m, "loan"), (valuation.Value, valuation.OwnShare, valuation.Source));
    }

    [Fact]
    public async Task Liability_FollowingALoanThatWasDeletedOrIsInAnotherCurrency_HasNoValue()
    {
        Account gone = this.Add(AccountKind.Liability, loanId: Guid.NewGuid());
        Guid usdLoan = Guid.NewGuid();
        this._loans.Add(new Loan(usdLoan, "Oncle", LoanDirection.Borrowed, new Money(100m, "USD"), new DateTime(2020, 1, 1)));
        Account mismatched = this.Add(AccountKind.Liability, loanId: usdLoan);

        Assert.Equal("none", (await this.ValueAsync(gone, new DateTime(2026, 1, 1))).Source);
        Assert.Equal("none", (await this.ValueAsync(mismatched, new DateTime(2026, 1, 1))).Source);
    }

    [Fact]
    public async Task Cash_IsTheLastRealBalanceInTheCurrencyOfTheAccount()
    {
        Account abn = this.Add(AccountKind.Cash);
        this.Entry(abn, new DateTime(2025, 1, 31), 1000m, origin: BalanceOrigin.Csv);
        this.Entry(abn, new DateTime(2025, 2, 28), 1250.75m, origin: BalanceOrigin.Csv);
        this.Entry(abn, new DateTime(2025, 2, 28), 80m, currency: "USD", origin: BalanceOrigin.Csv);
        this.Entry(abn, new DateTime(2025, 3, 31), 900m, origin: BalanceOrigin.Csv);

        AccountValuationDto valuation = await this.ValueAsync(abn, new DateTime(2025, 3, 15));

        Assert.Equal((1250.75m, new DateTime(2025, 2, 28), "checkpoint", 1, "EUR"), (valuation.Value, valuation.AsOf, valuation.Source, valuation.Sign, valuation.Currency));
        Assert.Equal(1250.75m, valuation.OwnShare);
    }

    [Fact]
    public async Task Cash_HasNoValue_WithoutABalanceInItsCurrencyUpToTheDay()
    {
        Account abn = this.Add(AccountKind.Cash);
        Account usdOnly = this.Add(AccountKind.Cash);
        this.Entry(abn, new DateTime(2025, 1, 31), 1000m, origin: BalanceOrigin.Csv);
        this.Entry(usdOnly, new DateTime(2025, 1, 31), 80m, currency: "USD", origin: BalanceOrigin.Csv);

        Assert.Equal("none", (await this.ValueAsync(abn, new DateTime(2025, 1, 30))).Source);

        // A balance in another currency is a value too (PAT-6B): the value in the currency of the account is empty, the cash is not.
        AccountValuationDto other = await this.ValueAsync(usdOnly, new DateTime(2025, 6, 1));
        Assert.Equal(("checkpoint", null), (other.Source, other.Value));
        Assert.Equal("USD", Assert.Single(other.CashBalances!).Currency);
    }

    [Fact]
    public async Task FundsAccount_TakesItsValueFromThePositions_NeverFromCheckpoints()
    {
        Account account = this.Add(AccountKind.Funds, ownership: 50m);
        this.Entry(account, new DateTime(2025, 1, 31), 1000m);

        AccountValuationDto valuation = await this.ValueAsync(account, DateTime.Today);

        Assert.Equal((AccountValuationService.PositionsSource, 0m, 0m, 1), (valuation.Source, valuation.Value, valuation.OwnShare, valuation.Sign));
        Assert.Null(valuation.CashBalances);
    }

    [Fact]
    public async Task Get_ReadsTheDayWithoutItsTime()
    {
        Account flat = this.Add(AccountKind.Property);
        this.Entry(flat, new DateTime(2026, 1, 1), 425000m);

        AccountValuationDto valuation = await this.ValueAsync(flat, new DateTime(2026, 1, 1, 18, 30, 0));

        Assert.Equal(425000m, valuation.Value);
        Assert.Equal(new DateTime(2026, 1, 1), valuation.Date);
    }

    [Fact]
    public async Task GetValues_ListsTheEntriesNewestFirst_WithTheValueToday()
    {
        Account flat = this.Add(AccountKind.Property, ownership: 50m);
        this.Entry(flat, new DateTime(2025, 1, 1), 400000m, note: "WOZ 2025");
        this.Entry(flat, new DateTime(2026, 1, 1), 425000m, note: "WOZ 2026");

        AccountValuesDto? values = await this.Service.GetValuesAsync(flat.Id, new DateTime(2026, 6, 1));

        Assert.NotNull(values);
        Assert.Equal(new[] { "WOZ 2026", "WOZ 2025" }, values!.Entries.Select(e => e.Note));
        Assert.Equal(new[] { 425000m, 400000m }, values.Entries.Select(e => e.Amount));
        Assert.Equal((425000m, 212500m), (values.Valuation.Value, values.Valuation.OwnShare));
        Assert.Null(values.LoanId);
        Assert.Null(values.LoanName);
    }

    [Fact]
    public async Task GetValues_ForALinkedLiability_NamesTheLoanAndListsNoEntries()
    {
        Guid loanId = this.FatherLoan();
        Account father = this.Add(AccountKind.Liability, loanId: loanId);
        this.Entry(father, new DateTime(2021, 1, 1), 1m);

        AccountValuesDto? values = await this.Service.GetValuesAsync(father.Id, new DateTime(2026, 12, 6));

        Assert.NotNull(values);
        Assert.Equal((loanId, "Pare"), (values!.LoanId, values.LoanName));
        Assert.Empty(values.Entries);
        Assert.Equal(22500m, values.Valuation.Value);
    }

    [Fact]
    public async Task GetValues_IsNullForAnUnknownAccount_AndThrowsForAKindThatKeepsNoValues()
    {
        Account abn = this.Add(AccountKind.Cash);

        Assert.Null(await this.Service.GetValuesAsync(Guid.NewGuid(), new DateTime(2026, 1, 1)));
        await Assert.ThrowsAsync<ArgumentException>(() => this.Service.GetValuesAsync(abn.Id, new DateTime(2026, 1, 1)));
    }

    [Fact]
    public async Task ValueEur_OfAnEurAccount_IsTheValueItself_ForCashPropertyAndLiability()
    {
        Account abn = this.Add(AccountKind.Cash);
        Account flat = this.Add(AccountKind.Property, ownership: 50m);
        Account mortgage = this.Add(AccountKind.Liability, ownership: 50m);
        Account father = this.Add(AccountKind.Liability, ownership: 50m, loanId: this.FatherLoan());
        this.Entry(abn, new DateTime(2025, 2, 28), 1250.75m, origin: BalanceOrigin.Csv);
        this.Entry(flat, new DateTime(2026, 1, 1), 425000m);
        this.Entry(mortgage, new DateTime(2026, 1, 1), 292000.50m);

        AccountValuationDto cash = await this.ValueAsync(abn, new DateTime(2025, 3, 15));
        AccountValuationDto property = await this.ValueAsync(flat, new DateTime(2026, 6, 1));
        AccountValuationDto liability = await this.ValueAsync(mortgage, new DateTime(2026, 6, 1));
        AccountValuationDto loan = await this.ValueAsync(father, new DateTime(2026, 12, 6));

        Assert.Equal((1250.75m, 1250.75m, null), (cash.ValueEur, cash.OwnShareEur, cash.EurReason));
        Assert.Equal((425000m, 212500m, null), (property.ValueEur, property.OwnShareEur, property.EurReason));
        Assert.Equal((292000.50m, 146000.25m, -1), (liability.ValueEur, liability.OwnShareEur, liability.Sign));
        Assert.Equal((22500m, 11250m, "loan"), (loan.ValueEur, loan.OwnShareEur, loan.Source));
    }

    [Fact]
    public async Task ValueEur_OfAForeignCashAccount_UsesTheRateOfTheDayAsked()
    {
        Account usd = this.Add(AccountKind.Cash, currency: "USD", ownership: 50m);
        this.Entry(usd, new DateTime(2025, 2, 28), 1100m, origin: BalanceOrigin.Csv);
        this.Rates(new DateTime(2025, 2, 28), (Currencies.USD, 1.1m));
        this.Rates(new DateTime(2025, 6, 1), (Currencies.USD, 2m));

        // The balance holds from 2025-02-28, but the rate that counts is the one of the day asked, 2025-06-01.
        AccountValuationDto valuation = await this.ValueAsync(usd, new DateTime(2025, 6, 1));
        AccountValuationDto onTheDay = await this.ValueAsync(usd, new DateTime(2025, 2, 28));

        // 1100 USD / 2 = 550 EUR; the half of it, 550 USD / 2 = 275 EUR.
        Assert.Equal((1100m, 550m, 550m, 275m, null), (valuation.Value, valuation.OwnShare, valuation.ValueEur, valuation.OwnShareEur, valuation.EurReason));

        // On the day of the balance the rate of that day: 1100 / 1.1 = 1000 EUR.
        Assert.Equal(1000m, onTheDay.ValueEur);
    }

    [Fact]
    public async Task ValueEur_OfALiabilityInAForeignCurrency_IsPositiveWithSignMinusOne()
    {
        Account mortgage = this.Add(AccountKind.Liability, currency: "USD", ownership: 50m);
        this.Entry(mortgage, new DateTime(2026, 1, 1), 330000m);
        this.Rates(new DateTime(2026, 6, 1), (Currencies.USD, 1.1m));

        AccountValuationDto valuation = await this.ValueAsync(mortgage, new DateTime(2026, 6, 1));

        // 330000 / 1.1 = 300000 EUR; half is 150000 EUR.
        Assert.Equal((300000m, 150000m, -1), (valuation.ValueEur, valuation.OwnShareEur, valuation.Sign));
    }

    [Fact]
    public async Task Crypto_IsTheLastQuantityUpToTheDay_ValuedAtThePriceOfTheDayAsked()
    {
        Account ledger = this.Add(AccountKind.Crypto, currency: "BTC");
        this.Entry(ledger, new DateTime(2025, 1, 1), 0.5m, note: "Ledger");
        this.Entry(ledger, new DateTime(2026, 1, 1), 0.75m, note: "Ledger + compra");

        // BTC per EUR: 50000 EUR per BTC on 2025-01-01, 40000 on 2025-07-01, 50000 on 2026-01-01 and 100000 on 2026-06-01.
        this.Rates(new DateTime(2025, 1, 1), (Currencies.BTC, 0.00002m));
        this.Rates(new DateTime(2025, 7, 1), (Currencies.BTC, 0.000025m));
        this.Rates(new DateTime(2026, 1, 1), (Currencies.BTC, 0.00002m));
        this.Rates(new DateTime(2026, 6, 1), (Currencies.BTC, 0.00001m));

        AccountValuationDto before = await this.ValueAsync(ledger, new DateTime(2024, 12, 31));
        AccountValuationDto first = await this.ValueAsync(ledger, new DateTime(2025, 7, 1));
        AccountValuationDto second = await this.ValueAsync(ledger, new DateTime(2026, 6, 1));

        Assert.Equal(("none", null, null, null), (before.Source, before.Value, before.ValueEur, before.EurReason));

        // 0.5 BTC typed in on 2025-01-01 and valued on 2025-07-01 at the price of 2025-07-01:
        // 0.5 / 0.000025 = 20000 EUR (not 25000, the price of the day of the quantity).
        Assert.Equal(("BTC", 0.5m, new DateTime(2025, 1, 1), "checkpoint", 20000m, null), (first.Currency, first.Value, first.AsOf, first.Source, first.ValueEur, first.EurReason));

        // 0.75 BTC typed in on 2026-01-01 and valued on 2026-06-01: 0.75 / 0.00001 = 75000 EUR (the day of the quantity gives 37500).
        Assert.Equal((0.75m, 0.75m, 75000m, 75000m), (second.Value, second.OwnShare, second.ValueEur, second.OwnShareEur));
    }

    [Fact]
    public async Task Crypto_InAdaAndBtc_EachAccountUsesItsOwnCoinRate()
    {
        Account wallet = this.Add(AccountKind.Crypto, currency: "ADA", ownership: 50m);
        Account ledger = this.Add(AccountKind.Crypto, currency: "BTC");
        this.Entry(wallet, new DateTime(2025, 3, 1), 1000m, note: "Yoroi");
        this.Entry(ledger, new DateTime(2025, 3, 1), 0.1m, note: "Ledger");

        // 1.25 ADA per EUR (0.80 EUR each) and 0.00002 BTC per EUR (50000 EUR each).
        this.Rates(new DateTime(2025, 3, 1), (Currencies.ADA, 1.25m), (Currencies.BTC, 0.00002m));

        AccountValuationDto ada = await this.ValueAsync(wallet, new DateTime(2025, 3, 1));
        AccountValuationDto btc = await this.ValueAsync(ledger, new DateTime(2025, 3, 1));

        // 1000 / 1.25 = 800 EUR; the half, 500 / 1.25 = 400 EUR. 0.1 / 0.00002 = 5000 EUR.
        Assert.Equal(("ADA", 1000m, 500m, 800m, 400m), (ada.Currency, ada.Value, ada.OwnShare, ada.ValueEur, ada.OwnShareEur));
        Assert.Equal(("BTC", 0.1m, 5000m), (btc.Currency, btc.Value, btc.ValueEur));
    }

    [Fact]
    public async Task ValueEur_UsesTheRateUpToFiveDaysBefore_AndHasNoneBeyond()
    {
        Account wallet = this.Add(AccountKind.Crypto, currency: "ADA");
        this.Entry(wallet, new DateTime(2025, 1, 1), 1000m);
        this.Rates(new DateTime(2025, 3, 1), (Currencies.ADA, 1.25m));

        // The day asked, 2025-03-06, is 5 days after the only rate: it is used. 2025-04-10 is 40 days after: it is not.
        // The rate of the quantity's own day does not matter.
        AccountValuationDto fiveDays = await this.ValueAsync(wallet, new DateTime(2025, 3, 6));
        AccountValuationDto tooOld = await this.ValueAsync(wallet, new DateTime(2025, 4, 10));

        Assert.Equal((800m, null), (fiveDays.ValueEur, fiveDays.EurReason));
        Assert.Equal((1000m, null, null, "NoFxRate"), (tooOld.Value, tooOld.ValueEur, tooOld.OwnShareEur, tooOld.EurReason));
    }

    [Fact]
    public async Task ValueEur_IsNullWithTheReasonNoFxRate_NeverAMadeUpZero()
    {
        Account usd = this.Add(AccountKind.Cash, currency: "USD");
        Account flat = this.Add(AccountKind.Property, currency: "JPY");
        Account wallet = this.Add(AccountKind.Crypto, currency: "ADA");
        this.Entry(usd, new DateTime(2025, 2, 28), 1100m, origin: BalanceOrigin.Csv);
        this.Entry(flat, new DateTime(2025, 2, 28), 5000000m);
        this.Entry(wallet, new DateTime(2025, 2, 28), 1000m);

        // A day that was cached before ADA was quoted has USD but no ADA; nothing at all for JPY.
        this.Rates(new DateTime(2025, 2, 28), (Currencies.USD, 1.1m));

        AccountValuationDto cash = await this.ValueAsync(usd, new DateTime(2025, 3, 1));
        AccountValuationDto property = await this.ValueAsync(flat, new DateTime(2025, 3, 1));
        AccountValuationDto crypto = await this.ValueAsync(wallet, new DateTime(2025, 3, 1));

        Assert.Equal((1000m, null), (cash.ValueEur, cash.EurReason));
        Assert.Equal((5000000m, 5000000m, null, null, "NoFxRate"), (property.Value, property.OwnShare, property.ValueEur, property.OwnShareEur, property.EurReason));
        Assert.Equal((1000m, null, null, "NoFxRate"), (crypto.Value, crypto.ValueEur, crypto.OwnShareEur, crypto.EurReason));
    }

    [Fact]
    public async Task GetValues_ForACryptoAccount_ListsTheQuantitiesNewestFirst_WithTheValueInEur()
    {
        Account ledger = this.Add(AccountKind.Crypto, currency: "BTC", ownership: 50m);
        this.Entry(ledger, new DateTime(2025, 1, 1), 0.5m, note: "Ledger");
        this.Entry(ledger, new DateTime(2026, 1, 1), 0.75m, note: "Ledger + compra");
        this.Rates(new DateTime(2026, 6, 1), (Currencies.BTC, 0.00001m));

        AccountValuesDto? values = await this.Service.GetValuesAsync(ledger.Id, new DateTime(2026, 6, 1));

        Assert.NotNull(values);
        Assert.Equal(new[] { 0.75m, 0.5m }, values!.Entries.Select(e => e.Amount));
        Assert.Equal(new[] { "BTC", "BTC" }, values.Entries.Select(e => e.Currency));
        Assert.Equal((0.75m, 0.375m, 75000m, 37500m), (values.Valuation.Value, values.Valuation.OwnShare, values.Valuation.ValueEur, values.Valuation.OwnShareEur));
    }

    [Fact]
    public async Task Get_OfABrokerageAccount_IsTheSumOfItsPositionsInEur_FromTheLotsOfItsSources()
    {
        // 1100 USD at 1.10 USD per EUR = 1000 EUR. AAA: 10 x 20 = 200. USD1: 2 x 550 USD = 1100 USD = 1000 EUR. The other file's lot is not its.
        this.Rates(DateTime.Today, (Currencies.USD, 1.10m));
        Account broker = this.AddInvestment(AccountKind.Brokerage, "broker*.csv", currency: "USD");
        this.Lot("broker.csv", "AAA", 10m, 100m);
        this.Lot("broker.csv", "USD1", 2m, 900m, "USD");
        this.Lot("other.csv", "ZZZ", 1m, 5000m);
        this._prices["AAA"] = new Money(20m, "EUR");
        this._prices["USD1"] = new Money(550m, "USD");
        this._prices["ZZZ"] = new Money(9999m, "EUR");

        AccountValuationDto result = await this.ValueAsync(broker, DateTime.Today);

        // Positions are in several currencies: the value is already in EUR, whatever the currency of the account.
        Assert.Equal((AccountValuationService.PositionsSource, "EUR", 1200m, 1200m, 1200m, 1), (result.Source, result.Currency, result.Value, result.ValueEur, result.OwnShareEur, result.Sign));
        Assert.Null(result.EurReason);
        Assert.NotNull(result.AsOf);
        Assert.Equal(new[] { "AAA", "USD1" }, result.Positions!.Select(p => p.Symbol));
        Assert.Equal(new[] { 200m, 1000m }, result.Positions!.Select(p => p.ValueEur!.Value));
    }

    [Fact]
    public async Task Get_OfAFundsAccountHeldAtHalf_GivesHalfAsItsOwnShare()
    {
        Account fund = this.AddInvestment(AccountKind.Funds, "fund*.csv", ownership: 50m);
        this.Lot("fund.csv", "FUND_A", 2.5m, 200m);
        this._prices["FUND_A"] = new Money(100m, "EUR");

        AccountValuationDto result = await this.ValueAsync(fund, DateTime.Today);

        Assert.Equal((250m, 125m, 125m), (result.Value, result.OwnShare, result.OwnShareEur));
    }

    [Fact]
    public async Task Get_OfAnInvestmentAccount_ValuesAPositionWithoutPriceAtCost_AndOneWithoutRateAsNothing()
    {
        // 1100 USD at 1.10 USD per EUR = 1000 EUR. CHF has no rate: that position has no value and does not add up.
        this.Rates(DateTime.Today, (Currencies.USD, 1.10m));
        Account broker = this.AddInvestment(AccountKind.Brokerage, "broker*.csv");
        this.Lot("broker.csv", "BBB", 1m, 300m);
        this.Lot("broker.csv", "CCC", 1m, 1100m, "USD");
        this.Lot("broker.csv", "DDD", 1m, 50m, "CHF");

        AccountValuationDto result = await this.ValueAsync(broker, DateTime.Today);

        Assert.Equal(1300m, result.Value);
        Assert.Null(result.AsOf);
        Assert.Equal(
            new (string, decimal?, bool)[] { ("BBB", 300m, true), ("CCC", 1000m, true), ("DDD", null, true) },
            result.Positions!.Select(p => (p.Symbol, p.ValueEur, p.AtCost)));
    }

    [Fact]
    public async Task Get_OfAnInvestmentAccountWithoutLots_IsZero_NotNoValue()
    {
        Account fund = this.AddInvestment(AccountKind.Funds, "fund*.csv");

        AccountValuationDto result = await this.ValueAsync(fund, DateTime.Today);

        Assert.Equal((AccountValuationService.PositionsSource, 0m, 0m, 0), (result.Source, result.Value, result.OwnShareEur, result.OpenOptionCount));
        Assert.Empty(result.Positions!);
        Assert.Null(result.AsOf);
    }

    [Fact]
    public async Task Get_OfAnInvestmentAccountOnAnotherDayThanToday_HasNoValue()
    {
        Account broker = this.AddInvestment(AccountKind.Brokerage, "broker*.csv");
        this.Lot("broker.csv", "AAA", 1m, 10m);
        this._prices["AAA"] = new Money(20m, "EUR");

        AccountValuationDto yesterday = await this.ValueAsync(broker, DateTime.Today.AddDays(-1));
        AccountValuationDto tomorrow = await this.ValueAsync(broker, DateTime.Today.AddDays(1));

        Assert.All(new[] { yesterday, tomorrow }, v => Assert.Equal((AccountValuationService.NoSource, (decimal?)null, null), (v.Source, v.Value, v.Positions)));
    }

    [Fact]
    public async Task GetUnassignedInvestments_AreTheLotsOfNoCountedAccount_AndNullOnAnotherDay()
    {
        Account broker = this.AddInvestment(AccountKind.Brokerage, "broker*.csv");
        this.Lot("broker.csv", "AAA", 10m, 100m);
        this.Lot("loose.csv", "BBB", 2m, 40m);
        this._prices["AAA"] = new Money(20m, "EUR");
        this._prices["BBB"] = new Money(30m, "EUR");

        UnassignedInvestmentsDto? counted = await this.Service.GetUnassignedInvestmentsAsync(DateTime.Today, new[] { broker.Id });
        UnassignedInvestmentsDto? notCounted = await this.Service.GetUnassignedInvestmentsAsync(DateTime.Today, Array.Empty<Guid>());
        UnassignedInvestmentsDto? past = await this.Service.GetUnassignedInvestmentsAsync(DateTime.Today.AddDays(-1), new[] { broker.Id });

        Assert.Equal(("BBB", 60m), (Assert.Single(counted!.Positions).Symbol, counted.ValueEur));

        // Without the broker counted on its own, its lots are left too: 200 + 60.
        Assert.Equal(260m, notCounted!.ValueEur);
        Assert.Null(past);
    }

    [Fact]
    public async Task Cash_ConvertsTheLastBalanceOfEveryCurrencyUpToTheDay_AtTheRateOfTheDay()
    {
        // USD: the last up to the day is 500 (not 250, older, nor 9999, after the day). 500 / 1.25 = 400. EUR 1000. Total 1400.
        this.Rates(new DateTime(2025, 3, 15), (Currencies.USD, 1.25m));
        Account revolut = this.Add(AccountKind.Cash);
        this.Entry(revolut, new DateTime(2025, 2, 28), 1000m, origin: BalanceOrigin.Csv);
        this.Entry(revolut, new DateTime(2025, 2, 1), 250m, currency: "USD", origin: BalanceOrigin.Csv);
        this.Entry(revolut, new DateTime(2025, 3, 1), 500m, currency: "USD", origin: BalanceOrigin.Csv);
        this.Entry(revolut, new DateTime(2025, 4, 1), 9999m, currency: "USD", origin: BalanceOrigin.Csv);

        AccountValuationDto valuation = await this.ValueAsync(revolut, new DateTime(2025, 3, 15));

        Assert.Equal((1000m, 1400m, 1400m, null), (valuation.Value, valuation.ValueEur, valuation.OwnShareEur, valuation.EurReason));
        Assert.Equal(new DateTime(2025, 3, 1), valuation.AsOf);
        Assert.Equal(
            new (string, decimal, decimal?, string?)[] { ("EUR", 1000m, 1000m, null), ("USD", 500m, 400m, null) },
            valuation.CashBalances!.Select(c => (c.Currency, c.Amount, c.ValueEur, c.Reason)));
    }

    [Fact]
    public async Task Cash_UsesTheRateUpToFiveDaysBefore()
    {
        // The rate is from the 12th, the day asked is the 15th: 125 / 1.25 = 100.
        this.Rates(new DateTime(2025, 3, 12), (Currencies.USD, 1.25m));
        Account revolut = this.Add(AccountKind.Cash);
        this.Entry(revolut, new DateTime(2025, 3, 1), 125m, currency: "USD", origin: BalanceOrigin.Csv);

        AccountValuationDto valuation = await this.ValueAsync(revolut, new DateTime(2025, 3, 15));

        Assert.Equal((100m, null), (valuation.ValueEur, valuation.EurReason));
        Assert.Null(valuation.Value);
    }

    [Fact]
    public async Task Cash_HeldAtHalf_CountsHalfOfEveryCurrency_AndKeepsTheWholeInEachLine()
    {
        // EUR 1000 and USD 250 at 1.25 = 200 are 1200 whole; half of each is 500 + 100 = 600.
        this.Rates(new DateTime(2025, 3, 15), (Currencies.USD, 1.25m));
        Account joint = this.Add(AccountKind.Cash, ownership: 50m);
        this.Entry(joint, new DateTime(2025, 3, 1), 1000m, origin: BalanceOrigin.Csv);
        this.Entry(joint, new DateTime(2025, 3, 1), 250m, currency: "USD", origin: BalanceOrigin.Csv);

        AccountValuationDto valuation = await this.ValueAsync(joint, new DateTime(2025, 3, 15));

        Assert.Equal((1000m, 500m, 1200m, 600m), (valuation.Value, valuation.OwnShare, valuation.ValueEur, valuation.OwnShareEur));
        Assert.Equal(new decimal?[] { 500m, 100m }, valuation.CashBalances!.Select(c => c.OwnShareEur));
    }

    [Fact]
    public async Task Cash_ACurrencyWithoutRate_DoesNotAddUpAndSaysSo_ButTheOthersStillCount()
    {
        Account revolut = this.Add(AccountKind.Cash);
        this.Entry(revolut, new DateTime(2025, 3, 1), 1000m, origin: BalanceOrigin.Csv);
        this.Entry(revolut, new DateTime(2025, 3, 1), 80m, currency: "GBP", origin: BalanceOrigin.Csv);

        AccountValuationDto valuation = await this.ValueAsync(revolut, new DateTime(2025, 3, 15));

        Assert.Equal((1000m, 1000m, null), (valuation.Value, valuation.ValueEur, valuation.EurReason));
        AccountCashDto gbp = valuation.CashBalances!.Single(c => c.Currency == "GBP");
        Assert.Equal((80m, null, null, "NoFxRate"), (gbp.Amount, gbp.ValueEur, gbp.OwnShareEur, gbp.Reason));
    }

    [Fact]
    public async Task Cash_WithNoRateForAnyCurrency_HasNoEurValue_AndTheReason()
    {
        Account swiss = this.Add(AccountKind.Cash);
        this.Entry(swiss, new DateTime(2025, 3, 1), 700m, currency: "CHF", origin: BalanceOrigin.Csv);

        AccountValuationDto valuation = await this.ValueAsync(swiss, new DateTime(2025, 3, 15));

        Assert.Equal(("checkpoint", null, null, "NoFxRate"), (valuation.Source, valuation.Value, valuation.ValueEur, valuation.EurReason));
    }

    [Fact]
    public async Task Cash_ABalanceOfZeroNeedsNoRate()
    {
        Account revolut = this.Add(AccountKind.Cash);
        this.Entry(revolut, new DateTime(2025, 3, 1), 10m, origin: BalanceOrigin.Csv);
        this.Entry(revolut, new DateTime(2025, 3, 1), 0m, currency: "CHF", origin: BalanceOrigin.Csv);

        AccountValuationDto valuation = await this.ValueAsync(revolut, new DateTime(2025, 3, 15));

        Assert.Equal(10m, valuation.ValueEur);
        AccountCashDto chf = valuation.CashBalances!.Single(c => c.Currency == "CHF");
        Assert.Equal((0m, null), (chf.ValueEur, chf.Reason));
    }

    [Fact]
    public async Task Get_OfABrokerageAccount_IsItsCashOfEveryCurrencyPlusItsPositions()
    {
        // Cash: EUR 300 and USD 550 / 1.10 = 500. Position AAA: 10 units at a cost of 100 EUR, with no price. Total 900; half is 450.
        this.Rates(DateTime.Today, (Currencies.USD, 1.10m));
        Account broker = this.AddInvestment(AccountKind.Brokerage, "broker*.csv", ownership: 50m);
        this.Lot("broker.csv", "AAA", 10m, 100m);
        this.Entry(broker, DateTime.Today.AddDays(-10), 300m, origin: BalanceOrigin.Csv);
        this.Entry(broker, DateTime.Today.AddDays(-5), 550m, currency: "USD", origin: BalanceOrigin.Csv);

        AccountValuationDto result = await this.ValueAsync(broker, DateTime.Today);

        Assert.Equal((AccountValuationService.PositionsSource, "EUR", 900m, 900m, 450m, 450m), (result.Source, result.Currency, result.Value, result.ValueEur, result.OwnShare, result.OwnShareEur));
        Assert.Equal(DateTime.Today.AddDays(-5), result.AsOf);
        Assert.Equal(new (string, decimal?)[] { ("EUR", 300m), ("USD", 500m) }, result.CashBalances!.Select(c => (c.Currency, c.ValueEur)));
        Assert.Equal(100m, Assert.Single(result.Positions!).ValueEur);
    }

    [Fact]
    public async Task Get_OfABrokerageAccount_CountsTheCashThatHasARate_AndSaysWhichCurrencyHasNone()
    {
        Account broker = this.AddInvestment(AccountKind.Brokerage, "broker*.csv");
        this.Entry(broker, DateTime.Today.AddDays(-3), 300m, origin: BalanceOrigin.Csv);
        this.Entry(broker, DateTime.Today.AddDays(-3), 40m, currency: "USD", origin: BalanceOrigin.Csv);

        AccountValuationDto result = await this.ValueAsync(broker, DateTime.Today);

        Assert.Equal((300m, null), (result.ValueEur, result.EurReason));
        Assert.Equal("NoFxRate", result.CashBalances!.Single(c => c.Currency == "USD").Reason);
    }

    [Fact]
    public async Task Get_OfABrokerageAccountWithoutCash_IsJustItsPositions()
    {
        Account broker = this.AddInvestment(AccountKind.Brokerage, "broker*.csv");
        this.Lot("broker.csv", "AAA", 10m, 100m);

        AccountValuationDto result = await this.ValueAsync(broker, DateTime.Today);

        Assert.Equal(100m, result.ValueEur);
        Assert.Empty(result.CashBalances!);
        Assert.Null(result.AsOf);
    }

    [Fact]
    public async Task Get_OfABrokerageAccountOnAnotherDayThanToday_HasNoValue_EvenWithCash()
    {
        Account broker = this.AddInvestment(AccountKind.Brokerage, "broker*.csv");
        this.Entry(broker, DateTime.Today.AddDays(-30), 300m, origin: BalanceOrigin.Csv);

        AccountValuationDto yesterday = await this.ValueAsync(broker, DateTime.Today.AddDays(-1));

        Assert.Equal((AccountValuationService.NoSource, (decimal?)null), (yesterday.Source, yesterday.Value));
    }

    private sealed class LotsRepository : IPortfolioRepository
    {
        private readonly List<AssetTransaction> _lots;

        public LotsRepository(List<AssetTransaction> lots) => this._lots = lots;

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
