using MyAccountingApp.Application.Services;
using MyAccountingApp.Contracts;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;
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

    // The real converter over cached rates and no quota to fetch more: the rule of the app is "the exact day or up to 5 days before".
    private AccountValuationService Service => new(
        this._accounts,
        this._balances,
        new LoanQuery(this._loans, this._movements),
        new ToEurConverter(new CurrencyRateService(this._conversions, new FakeCurrencyConverter(), Currencies.EUR, new FakeApiQuotaManager { CanConsumeResult = false }, new FakePendingWorkQueue())));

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
        Assert.Equal("none", (await this.ValueAsync(usdOnly, new DateTime(2025, 6, 1))).Source);
    }

    [Theory]
    [InlineData(AccountKind.Funds)]
    [InlineData(AccountKind.Brokerage)]
    public async Task KindsWithTheirOwnTicket_HaveNoValueYet_EvenWithCheckpoints(AccountKind kind)
    {
        Account account = this.Add(kind, ownership: 50m);
        this.Entry(account, new DateTime(2025, 1, 31), 1000m);

        AccountValuationDto valuation = await this.ValueAsync(account, new DateTime(2026, 1, 1));

        Assert.Equal(("none", null, null, null, 1), (valuation.Source, valuation.Value, valuation.AsOf, valuation.OwnShare, valuation.Sign));
        Assert.Equal((null, null, null), (valuation.ValueEur, valuation.OwnShareEur, valuation.EurReason));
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
}
