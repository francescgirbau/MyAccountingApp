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

    private AccountValuationService Service => new(this._accounts, this._balances, new LoanQuery(this._loans, this._movements));

    private static LoanMovement Movement(Guid loanId, decimal amount, DateTime date, LoanMovementType type) =>
        new(Guid.NewGuid(), loanId, new Transaction(date, "Moviment", new Money(amount, "EUR"), TransactionCategory.LOAN_OUT), type);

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

    private AccountValuationDto Value(Account account, DateTime day) =>
        this.Service.Get(account.Id, day) ?? throw new InvalidOperationException("The account does not exist.");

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
    public void Get_IsNull_WhenTheAccountDoesNotExist()
    {
        Assert.Null(this.Service.Get(Guid.NewGuid(), new DateTime(2026, 1, 1)));
    }

    [Fact]
    public void Property_IsTheLastValueUpToTheDay_AndConstantBetweenEntries()
    {
        Account flat = this.Add(AccountKind.Property);
        this.Entry(flat, new DateTime(2024, 1, 1), 380000m, note: "WOZ 2024");
        this.Entry(flat, new DateTime(2025, 1, 1), 400000m, note: "WOZ 2025");
        this.Entry(flat, new DateTime(2026, 1, 1), 425000m, note: "WOZ 2026");

        AccountValuationDto on2025Mid = this.Value(flat, new DateTime(2025, 7, 15));
        AccountValuationDto onTheDay = this.Value(flat, new DateTime(2026, 1, 1));
        AccountValuationDto dayBefore = this.Value(flat, new DateTime(2025, 12, 31));
        AccountValuationDto afterAll = this.Value(flat, new DateTime(2030, 1, 1));

        Assert.Equal((400000m, new DateTime(2025, 1, 1), "checkpoint"), (on2025Mid.Value!.Value, on2025Mid.AsOf!.Value, on2025Mid.Source));
        Assert.Equal((425000m, new DateTime(2026, 1, 1)), (onTheDay.Value!.Value, onTheDay.AsOf!.Value));
        Assert.Equal((400000m, new DateTime(2025, 1, 1)), (dayBefore.Value!.Value, dayBefore.AsOf!.Value));
        Assert.Equal((425000m, new DateTime(2026, 1, 1)), (afterAll.Value!.Value, afterAll.AsOf!.Value));
    }

    [Fact]
    public void Property_HasNoValue_BeforeTheFirstEntry_OrWithoutEntries()
    {
        Account flat = this.Add(AccountKind.Property);
        Account empty = this.Add(AccountKind.Property);
        this.Entry(flat, new DateTime(2024, 1, 1), 380000m);

        AccountValuationDto before = this.Value(flat, new DateTime(2023, 12, 31));
        AccountValuationDto without = this.Value(empty, new DateTime(2026, 1, 1));

        Assert.Equal(("none", null, null, null, 1), (before.Source, before.Value, before.AsOf, before.OwnShare, before.Sign));
        Assert.Equal(("none", null, null, null, 1), (without.Source, without.Value, without.AsOf, without.OwnShare, without.Sign));
        Assert.Equal("EUR", before.Currency);
    }

    [Fact]
    public void OwnShare_AppliesTheOwnershipPercent_AndTheValueStaysWhole()
    {
        Account flat = this.Add(AccountKind.Property, ownership: 50m);
        Account odd = this.Add(AccountKind.Property, ownership: 33.5m);
        this.Entry(flat, new DateTime(2026, 1, 1), 425000m);
        this.Entry(odd, new DateTime(2026, 1, 1), 1000m);

        AccountValuationDto half = this.Value(flat, new DateTime(2026, 6, 1));
        AccountValuationDto third = this.Value(odd, new DateTime(2026, 6, 1));

        Assert.Equal((425000m, 212500m), (half.Value, half.OwnShare));
        Assert.Equal((1000m, 335m), (third.Value, third.OwnShare));
    }

    [Fact]
    public void Liability_IsPositiveWithSignMinusOne_AndSharedAtFiftyPercent()
    {
        Account mortgage = this.Add(AccountKind.Liability, ownership: 50m);
        this.Entry(mortgage, new DateTime(2025, 1, 1), 300000m, note: "jaaroverzicht 2025");
        this.Entry(mortgage, new DateTime(2026, 1, 1), 292000.50m, note: "jaaroverzicht 2026");

        AccountValuationDto in2025 = this.Value(mortgage, new DateTime(2025, 12, 31));
        AccountValuationDto in2026 = this.Value(mortgage, new DateTime(2026, 12, 6));

        Assert.Equal((300000m, 150000m, -1, "checkpoint"), (in2025.Value, in2025.OwnShare, in2025.Sign, in2025.Source));
        Assert.Equal((292000.50m, 146000.25m, -1, new DateTime(2026, 1, 1)), (in2026.Value, in2026.OwnShare, in2026.Sign, in2026.AsOf));
    }

    [Fact]
    public void Liability_FollowingALoan_IsTheOutstandingCapitalOnEachDate()
    {
        Account father = this.Add(AccountKind.Liability, loanId: this.FatherLoan());

        AccountValuationDto beforeStart = this.Value(father, new DateTime(2019, 12, 31));
        AccountValuationDto atStart = this.Value(father, new DateTime(2020, 1, 1));
        AccountValuationDto dayBeforeFirst = this.Value(father, new DateTime(2021, 6, 29));
        AccountValuationDto onFirst = this.Value(father, new DateTime(2021, 6, 30));
        AccountValuationDto between = this.Value(father, new DateTime(2022, 1, 1));
        AccountValuationDto afterAll = this.Value(father, new DateTime(2026, 12, 6));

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
    public void Liability_FollowingALoan_IgnoresTheValuesTypedInAndAppliesTheOwnership()
    {
        Account father = this.Add(AccountKind.Liability, ownership: 50m, loanId: this.FatherLoan());
        this.Entry(father, new DateTime(2021, 1, 1), 1m);

        AccountValuationDto valuation = this.Value(father, new DateTime(2022, 7, 1));

        Assert.Equal((22500m, 11250m, "loan"), (valuation.Value, valuation.OwnShare, valuation.Source));
    }

    [Fact]
    public void Liability_FollowingALoanThatWasDeletedOrIsInAnotherCurrency_HasNoValue()
    {
        Account gone = this.Add(AccountKind.Liability, loanId: Guid.NewGuid());
        Guid usdLoan = Guid.NewGuid();
        this._loans.Add(new Loan(usdLoan, "Oncle", LoanDirection.Borrowed, new Money(100m, "USD"), new DateTime(2020, 1, 1)));
        Account mismatched = this.Add(AccountKind.Liability, loanId: usdLoan);

        Assert.Equal("none", this.Value(gone, new DateTime(2026, 1, 1)).Source);
        Assert.Equal("none", this.Value(mismatched, new DateTime(2026, 1, 1)).Source);
    }

    [Fact]
    public void Cash_IsTheLastRealBalanceInTheCurrencyOfTheAccount()
    {
        Account abn = this.Add(AccountKind.Cash);
        this.Entry(abn, new DateTime(2025, 1, 31), 1000m, origin: BalanceOrigin.Csv);
        this.Entry(abn, new DateTime(2025, 2, 28), 1250.75m, origin: BalanceOrigin.Csv);
        this.Entry(abn, new DateTime(2025, 2, 28), 80m, currency: "USD", origin: BalanceOrigin.Csv);
        this.Entry(abn, new DateTime(2025, 3, 31), 900m, origin: BalanceOrigin.Csv);

        AccountValuationDto valuation = this.Value(abn, new DateTime(2025, 3, 15));

        Assert.Equal((1250.75m, new DateTime(2025, 2, 28), "checkpoint", 1, "EUR"), (valuation.Value, valuation.AsOf, valuation.Source, valuation.Sign, valuation.Currency));
        Assert.Equal(1250.75m, valuation.OwnShare);
    }

    [Fact]
    public void Cash_HasNoValue_WithoutABalanceInItsCurrencyUpToTheDay()
    {
        Account abn = this.Add(AccountKind.Cash);
        Account usdOnly = this.Add(AccountKind.Cash);
        this.Entry(abn, new DateTime(2025, 1, 31), 1000m, origin: BalanceOrigin.Csv);
        this.Entry(usdOnly, new DateTime(2025, 1, 31), 80m, currency: "USD", origin: BalanceOrigin.Csv);

        Assert.Equal("none", this.Value(abn, new DateTime(2025, 1, 30)).Source);
        Assert.Equal("none", this.Value(usdOnly, new DateTime(2025, 6, 1)).Source);
    }

    [Theory]
    [InlineData(AccountKind.Funds)]
    [InlineData(AccountKind.Brokerage)]
    [InlineData(AccountKind.Crypto)]
    public void KindsWithTheirOwnTicket_HaveNoValueYet_EvenWithCheckpoints(AccountKind kind)
    {
        Account account = this.Add(kind, ownership: 50m);
        this.Entry(account, new DateTime(2025, 1, 31), 1000m);

        AccountValuationDto valuation = this.Value(account, new DateTime(2026, 1, 1));

        Assert.Equal(("none", null, null, null, 1), (valuation.Source, valuation.Value, valuation.AsOf, valuation.OwnShare, valuation.Sign));
    }

    [Fact]
    public void Get_ReadsTheDayWithoutItsTime()
    {
        Account flat = this.Add(AccountKind.Property);
        this.Entry(flat, new DateTime(2026, 1, 1), 425000m);

        AccountValuationDto valuation = this.Value(flat, new DateTime(2026, 1, 1, 18, 30, 0));

        Assert.Equal(425000m, valuation.Value);
        Assert.Equal(new DateTime(2026, 1, 1), valuation.Date);
    }

    [Fact]
    public void GetValues_ListsTheEntriesNewestFirst_WithTheValueToday()
    {
        Account flat = this.Add(AccountKind.Property, ownership: 50m);
        this.Entry(flat, new DateTime(2025, 1, 1), 400000m, note: "WOZ 2025");
        this.Entry(flat, new DateTime(2026, 1, 1), 425000m, note: "WOZ 2026");

        AccountValuesDto? values = this.Service.GetValues(flat.Id, new DateTime(2026, 6, 1));

        Assert.NotNull(values);
        Assert.Equal(new[] { "WOZ 2026", "WOZ 2025" }, values!.Entries.Select(e => e.Note));
        Assert.Equal(new[] { 425000m, 400000m }, values.Entries.Select(e => e.Amount));
        Assert.Equal((425000m, 212500m), (values.Valuation.Value, values.Valuation.OwnShare));
        Assert.Null(values.LoanId);
        Assert.Null(values.LoanName);
    }

    [Fact]
    public void GetValues_ForALinkedLiability_NamesTheLoanAndListsNoEntries()
    {
        Guid loanId = this.FatherLoan();
        Account father = this.Add(AccountKind.Liability, loanId: loanId);
        this.Entry(father, new DateTime(2021, 1, 1), 1m);

        AccountValuesDto? values = this.Service.GetValues(father.Id, new DateTime(2026, 12, 6));

        Assert.NotNull(values);
        Assert.Equal((loanId, "Pare"), (values!.LoanId, values.LoanName));
        Assert.Empty(values.Entries);
        Assert.Equal(22500m, values.Valuation.Value);
    }

    [Fact]
    public void GetValues_IsNullForAnUnknownAccount_AndThrowsForAKindThatKeepsNoValues()
    {
        Account abn = this.Add(AccountKind.Cash);

        Assert.Null(this.Service.GetValues(Guid.NewGuid(), new DateTime(2026, 1, 1)));
        Assert.Throws<ArgumentException>(() => this.Service.GetValues(abn.Id, new DateTime(2026, 1, 1)));
    }
}
