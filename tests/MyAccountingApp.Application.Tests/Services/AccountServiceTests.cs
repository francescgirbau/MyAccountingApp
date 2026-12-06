using MyAccountingApp.Application.Services;
using MyAccountingApp.Contracts;
using MyAccountingApp.Core.Persistence;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;
using MyAccountingApp.Domain.Exceptions;
using MyAccountingApp.Domain.ValueObjects;
using MyAccountingApp.TestUtilities.Fakes;

namespace MyAccountingApp.Application.Tests.Services;

public class AccountServiceTests
{
    private readonly FakeAccountRepository _accounts = new();
    private readonly InMemoryTransactionRepository _transactions = new();
    private readonly InMemoryPortfolioRepository _portfolio = new();
    private readonly FakeOptionRepository _options = new();
    private readonly FakeBalanceRepository _balances = new();
    private readonly FakeLoanRepository _loans = new();

    private AccountService Service => new(this._accounts, this._transactions, this._portfolio, this._options, this._balances, this._loans);

    private static SaveAccountRequest Request(string name = "ABN AMRO corrent", string kind = "Cash") =>
        new(name, kind, "EUR", "ABN AMRO");

    private static Transaction Tx(string? source, DateTime date) =>
        new(date, "Moviment", new Money(10m, "EUR"), TransactionCategory.INCOME, source);

    private Guid StoreLoan(LoanDirection direction = LoanDirection.Borrowed, string currency = "EUR")
    {
        Guid id = Guid.NewGuid();
        this._loans.Add(new Loan(id, "Pare", direction, new Money(30000m, currency), new DateTime(2020, 1, 1)));
        return id;
    }

    [Fact]
    public void CreateAccount_LinksALiabilityToABorrowedLoan_AndReturnsTheLink()
    {
        Guid loanId = this.StoreLoan();

        AccountDto created = this.Service.CreateAccount(new SaveAccountRequest("Préstec del pare", "Liability", "eur", null, 100m, null, null, null, loanId));

        Assert.Equal(loanId, created.LoanId);
        Assert.Equal(loanId, Assert.Single(this.Service.GetAccounts()).LoanId);
    }

    [Fact]
    public void CreateAccount_HasNoLoan_WhenTheRequestCarriesNone()
    {
        Assert.Null(this.Service.CreateAccount(Request("Hipoteca", "Liability")).LoanId);
    }

    [Fact]
    public void CreateAccount_Throws_WhenTheLoanDoesNotExist()
    {
        Assert.Throws<ArgumentException>(() => this.Service.CreateAccount(new SaveAccountRequest("Préstec", "Liability", "EUR", LoanId: Guid.NewGuid())));
        Assert.Empty(this.Service.GetAccounts());
    }

    [Fact]
    public void CreateAccount_Throws_WhenTheLoanIsLentByTheOwner()
    {
        Guid lent = this.StoreLoan(LoanDirection.Lent);

        Assert.Throws<ArgumentException>(() => this.Service.CreateAccount(new SaveAccountRequest("Préstec", "Liability", "EUR", LoanId: lent)));
    }

    [Fact]
    public void CreateAccount_Throws_WhenTheCurrencyIsNotTheOneOfTheLoan()
    {
        Guid loanId = this.StoreLoan(currency: "USD");

        Assert.Throws<ArgumentException>(() => this.Service.CreateAccount(new SaveAccountRequest("Préstec", "Liability", "EUR", LoanId: loanId)));
    }

    [Fact]
    public void CreateAccount_Throws_WhenOnlyALiabilityCanFollowALoan()
    {
        Guid loanId = this.StoreLoan();

        Assert.Throws<ArgumentException>(() => this.Service.CreateAccount(new SaveAccountRequest("Pis", "Property", "EUR", LoanId: loanId)));
    }

    [Fact]
    public void UpdateAccount_LinksAndUnlinksTheLoan()
    {
        Guid loanId = this.StoreLoan();
        AccountDto created = this.Service.CreateAccount(Request("Préstec", "Liability"));

        AccountDto? linked = this.Service.UpdateAccount(created.Id, new SaveAccountRequest("Préstec", "Liability", "EUR", LoanId: loanId));
        AccountDto? unlinked = this.Service.UpdateAccount(created.Id, Request("Préstec", "Liability"));

        Assert.Equal(loanId, linked?.LoanId);
        Assert.Null(unlinked?.LoanId);
    }

    [Fact]
    public void UpdateAccount_KeepsTheLinkUntouched_WhenTheRequestIsRejected()
    {
        Guid loanId = this.StoreLoan();
        AccountDto created = this.Service.CreateAccount(new SaveAccountRequest("Préstec", "Liability", "EUR", LoanId: loanId));

        Assert.Throws<ArgumentException>(() => this.Service.UpdateAccount(created.Id, new SaveAccountRequest("Préstec", "Property", "EUR", LoanId: loanId)));

        Assert.Equal(loanId, Assert.Single(this.Service.GetAccounts()).LoanId);
    }

    [Fact]
    public void CreateAccount_StoresItWithTheFieldsOfTheRequest()
    {
        AccountDto created = this.Service.CreateAccount(new SaveAccountRequest("Pis", "property", "eur", null, 50m, new DateTime(2019, 5, 3), null, "WOZ"));

        AccountDto stored = Assert.Single(this.Service.GetAccounts());
        Assert.Equal(created, stored);
        Assert.Equal("Pis", stored.Name);
        Assert.Equal("Property", stored.Kind);
        Assert.Equal("EUR", stored.Currency);
        Assert.Equal(50m, stored.OwnershipPercent);
        Assert.Equal(new DateTime(2019, 5, 3), stored.OpenedOn);
        Assert.Equal("WOZ", stored.Notes);
    }

    [Fact]
    public void CreateAccount_Throws_WhenTheKindIsUnknown_AndStoresNothing()
    {
        Assert.Throws<ArgumentException>(() => this.Service.CreateAccount(Request(kind: "Savings")));

        Assert.Empty(this.Service.GetAccounts());
    }

    [Fact]
    public void UpdateAccount_ReplacesTheFields_AndClosesIt()
    {
        AccountDto created = this.Service.CreateAccount(Request());

        AccountDto? updated = this.Service.UpdateAccount(created.Id, new SaveAccountRequest("ABN AMRO", "Cash", "EUR", "ABN AMRO", 100m, null, new DateTime(2026, 12, 6), "Tancat"));

        Assert.NotNull(updated);
        Assert.Equal(created.Id, updated.Id);
        Assert.Equal("ABN AMRO", updated.Name);
        Assert.Equal(new DateTime(2026, 12, 6), updated.ClosedOn);
        Assert.Equal(updated, Assert.Single(this.Service.GetAccounts()));
    }

    [Fact]
    public void UpdateAccount_ReturnsNull_WhenItDoesNotExist()
    {
        Assert.Null(this.Service.UpdateAccount(Guid.NewGuid(), Request()));
    }

    [Fact]
    public void CreateRule_Throws_WhenTheAccountDoesNotExist()
    {
        Assert.Throws<ArgumentException>(() => this.Service.CreateRule(new SaveSourceRuleRequest("ABN_*.csv", Guid.NewGuid())));

        Assert.Empty(this.Service.GetRules());
    }

    [Fact]
    public void Rules_KeepTheOrderTheyWereCreatedIn_AndCanBeEditedAndDeleted()
    {
        AccountDto account = this.Service.CreateAccount(Request());
        SourceRuleDto first = this.Service.CreateRule(new SaveSourceRuleRequest("ABN_*.csv", account.Id));
        SourceRuleDto second = this.Service.CreateRule(new SaveSourceRuleRequest("Account (1).csv", account.Id));

        SourceRuleDto? edited = this.Service.UpdateRule(first.Id, new SaveSourceRuleRequest("ABN*.csv", account.Id));

        Assert.Equal("ABN*.csv", edited?.Pattern);
        Assert.Equal(new[] { first.Id, second.Id }, this.Service.GetRules().Select(r => r.Id));
        Assert.True(this.Service.DeleteRule(first.Id));
        Assert.False(this.Service.DeleteRule(first.Id));
        Assert.Equal(second.Id, Assert.Single(this.Service.GetRules()).Id);
        Assert.Null(this.Service.UpdateRule(first.Id, new SaveSourceRuleRequest("X", account.Id)));
    }

    [Fact]
    public void ReorderRules_ChangesWhichRuleWins_AndKeepsEverythingElse()
    {
        AccountDto abn = this.Service.CreateAccount(Request("ABN AMRO corrent"));
        AccountDto revolut = this.Service.CreateAccount(Request("Revolut", "Cash"));
        SourceRuleDto wide = this.Service.CreateRule(new SaveSourceRuleRequest("ABN_*.csv", abn.Id));
        SourceRuleDto narrow = this.Service.CreateRule(new SaveSourceRuleRequest("ABN_2024.csv", revolut.Id));
        Assert.Equal("ABN AMRO corrent", this.Service.GetAssignment().Find("ABN_2024.csv")?.Name);

        IReadOnlyList<SourceRuleDto> reordered = this.Service.ReorderRules(new[] { narrow.Id, wide.Id });

        Assert.Equal(new[] { narrow, wide }, reordered);
        Assert.Equal(new[] { narrow, wide }, this.Service.GetRules());
        Assert.Equal("Revolut", this.Service.GetAssignment().Find("ABN_2024.csv")?.Name);
        Assert.Equal("ABN AMRO corrent", this.Service.GetAssignment().Find("ABN_2023.csv")?.Name);
    }

    [Fact]
    public void ReorderRules_Throws_AndKeepsTheOrder_WhenTheListIsNotEveryRuleOnce()
    {
        AccountDto account = this.Service.CreateAccount(Request());
        SourceRuleDto first = this.Service.CreateRule(new SaveSourceRuleRequest("A*", account.Id));
        SourceRuleDto second = this.Service.CreateRule(new SaveSourceRuleRequest("B*", account.Id));

        Assert.Throws<ArgumentException>(() => this.Service.ReorderRules(new[] { second.Id }));
        Assert.Throws<ArgumentException>(() => this.Service.ReorderRules(new[] { second.Id, second.Id }));
        Assert.Throws<ArgumentException>(() => this.Service.ReorderRules(new[] { second.Id, first.Id, Guid.NewGuid() }));
        Assert.Throws<ArgumentException>(() => this.Service.ReorderRules(new[] { second.Id, Guid.NewGuid() }));

        Assert.Equal(new[] { first.Id, second.Id }, this.Service.GetRules().Select(r => r.Id));
    }

    [Fact]
    public void UpdateRule_Throws_AndKeepsTheRule_WhenThePatternIsEmpty()
    {
        AccountDto account = this.Service.CreateAccount(Request());
        SourceRuleDto rule = this.Service.CreateRule(new SaveSourceRuleRequest("ABN_*.csv", account.Id));

        Assert.Throws<ArgumentException>(() => this.Service.UpdateRule(rule.Id, new SaveSourceRuleRequest("  ", account.Id)));

        Assert.Equal("ABN_*.csv", Assert.Single(this.Service.GetRules()).Pattern);
    }

    [Fact]
    public void GetAssignment_GivesTheAccountOfTheFirstRuleThatMatches()
    {
        AccountDto abn = this.Service.CreateAccount(Request("ABN AMRO corrent"));
        AccountDto revolut = this.Service.CreateAccount(Request("Revolut", "Cash"));
        this.Service.CreateRule(new SaveSourceRuleRequest("ABN_2024.csv", revolut.Id));
        this.Service.CreateRule(new SaveSourceRuleRequest("ABN_*.csv", abn.Id));

        AccountAssignment assignment = this.Service.GetAssignment();

        Assert.Equal("Revolut", assignment.Find("abn_2024.CSV")?.Name);
        Assert.Equal("ABN AMRO corrent", assignment.Find("ABN_2023.csv")?.Name);
        Assert.Null(assignment.Find("Account (1).csv"));
        Assert.Null(assignment.Find(null));
    }

    [Fact]
    public void GetUnassignedSources_CountsRowsOfTransactionsLotsAndOptions_WithFirstAndLastDate()
    {
        this._transactions.AddOrUpdate(Tx("Account (1).csv", new DateTime(2024, 3, 10)));
        this._transactions.AddOrUpdate(Tx("Account (1).csv", new DateTime(2024, 1, 5)));
        this._transactions.AddOrUpdate(Tx("Account (1).csv", new DateTime(2024, 2, 1)));
        this._portfolio.AddOrUpdate(new AssetTransaction(Tx(null, new DateTime(2024, 6, 1)), "AAPL", 2m, AssetTransactionType.Buy, "Account (1).csv"));
        this._options.Add(new OptionTransaction(Tx("Transactions (2).csv", new DateTime(2023, 12, 31)), "SPY", string.Empty, 1m, AssetTransactionType.Buy));

        IReadOnlyList<UnassignedSourceDto> sources = this.Service.GetUnassignedSources();

        Assert.Equal(2, sources.Count);
        Assert.Equal(new UnassignedSourceDto("Transactions (2).csv", 1, new DateTime(2023, 12, 31), new DateTime(2023, 12, 31)), sources[0]);
        Assert.Equal(new UnassignedSourceDto("Account (1).csv", 4, new DateTime(2024, 1, 5), new DateTime(2024, 6, 1)), sources[1]);
    }

    [Fact]
    public void GetUnassignedSources_LeavesOutWhatARuleCovers_AndRowsWithoutSource()
    {
        this._transactions.AddOrUpdate(Tx("ABN_2024.csv", new DateTime(2024, 1, 1)));
        this._transactions.AddOrUpdate(Tx("Account (1).csv", new DateTime(2024, 1, 2)));
        this._transactions.AddOrUpdate(Tx(null, new DateTime(2024, 1, 3)));
        this._transactions.AddOrUpdate(Tx("  ", new DateTime(2024, 1, 4)));
        AccountDto abn = this.Service.CreateAccount(Request());
        this.Service.CreateRule(new SaveSourceRuleRequest("ABN_*.csv", abn.Id));

        UnassignedSourceDto only = Assert.Single(this.Service.GetUnassignedSources());

        Assert.Equal("Account (1).csv", only.Source);
        Assert.Equal(1, only.RowCount);
    }

    [Fact]
    public void GetUnassignedSources_ComesBackWhenTheRuleIsDeleted()
    {
        this._transactions.AddOrUpdate(Tx("ABN_2024.csv", new DateTime(2024, 1, 1)));
        AccountDto abn = this.Service.CreateAccount(Request());
        SourceRuleDto rule = this.Service.CreateRule(new SaveSourceRuleRequest("ABN_*.csv", abn.Id));
        Assert.Empty(this.Service.GetUnassignedSources());

        this.Service.DeleteRule(rule.Id);

        Assert.Equal("ABN_2024.csv", Assert.Single(this.Service.GetUnassignedSources()).Source);
    }

    [Fact]
    public void DeleteAccount_Deletes_WhenNothingDependsOnIt()
    {
        AccountDto account = this.Service.CreateAccount(Request());

        Assert.True(this.Service.DeleteAccount(account.Id));

        Assert.Empty(this.Service.GetAccounts());
        Assert.False(this.Service.DeleteAccount(account.Id));
    }

    [Fact]
    public void DeleteAccount_Throws_WhenARulePointsToIt_ExplainingWhy()
    {
        AccountDto account = this.Service.CreateAccount(Request());
        this.Service.CreateRule(new SaveSourceRuleRequest("ABN_*.csv", account.Id));
        this._transactions.AddOrUpdate(Tx("ABN_2024.csv", new DateTime(2024, 1, 1)));
        this._transactions.AddOrUpdate(Tx("ABN_2025.csv", new DateTime(2025, 1, 1)));

        AccountInUseException failure = Assert.Throws<AccountInUseException>(() => this.Service.DeleteAccount(account.Id));

        Assert.Contains("1 rule(s)", failure.Message);
        Assert.Contains("2 row(s)", failure.Message);
        Assert.Single(this.Service.GetAccounts());
        Assert.Single(this.Service.GetRules());
        Assert.Equal(2, this._transactions.GetAll().Count());
    }

    [Fact]
    public void DeleteAccount_Throws_EvenWhenTheRuleCoversNoDataYet()
    {
        AccountDto account = this.Service.CreateAccount(Request());
        this.Service.CreateRule(new SaveSourceRuleRequest("ABN_*.csv", account.Id));

        AccountInUseException failure = Assert.Throws<AccountInUseException>(() => this.Service.DeleteAccount(account.Id));

        Assert.Contains("0 row(s)", failure.Message);
    }

    [Fact]
    public void DeleteAccount_Throws_WhenItHasBalanceCheckpoints_AndKeepsThem()
    {
        AccountDto account = this.Service.CreateAccount(Request());
        this._balances.Initialize(new[] { new BalanceCheckpoint(Guid.NewGuid(), account.Id, new DateTime(2025, 1, 31), 1000m, "EUR", BalanceOrigin.Manual) });

        AccountInUseException failure = Assert.Throws<AccountInUseException>(() => this.Service.DeleteAccount(account.Id));

        Assert.Contains("1 balance checkpoint(s)", failure.Message);
        Assert.Single(this.Service.GetAccounts());
        Assert.Single(this._balances.GetAll());
    }

    [Fact]
    public void DeleteAccount_Deletes_WhenOnlyTheCheckpointsOfOtherAccountsExist()
    {
        AccountDto account = this.Service.CreateAccount(Request());
        this._balances.Initialize(new[] { new BalanceCheckpoint(Guid.NewGuid(), Guid.NewGuid(), new DateTime(2025, 1, 31), 1000m, "EUR", BalanceOrigin.Manual) });

        Assert.True(this.Service.DeleteAccount(account.Id));
    }
}
