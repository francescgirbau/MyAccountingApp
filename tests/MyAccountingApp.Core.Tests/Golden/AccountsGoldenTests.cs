using MyAccountingApp.Core.Persistence;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;

namespace MyAccountingApp.Core.Tests.Golden;

/// <summary>
/// Compatibility of <c>accounts.json</c>, a new file: there is no legacy sample. Enums are stored as text.
/// </summary>
public class AccountsGoldenTests : GoldenTestBase
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Current_RoundTripsAccountsAndRulesInOrder(bool encrypted)
    {
        this.Check("current.json", encrypted, book =>
        {
            Assert.Equal(3, book.Accounts.Count);
            AssertAccount(book.Accounts[0], "70000000-0000-0000-0000-000000000001", "Banc Fictici corrent", "Banc Fictici", AccountKind.Cash, "EUR", 100m, new DateTime(2018, 4, 12), null, "Compte principal");
            AssertAccount(book.Accounts[1], "70000000-0000-0000-0000-000000000002", "Pis inventat", null, AccountKind.Property, "EUR", 50m, null, null, null);
            AssertAccount(book.Accounts[2], "70000000-0000-0000-0000-000000000003", "Caixa Antiga", "Caixa Antiga", AccountKind.Liability, "CHF", 33.5m, new DateTime(2015, 1, 1), new DateTime(2023, 6, 30), null);

            Assert.Equal(2, book.Rules.Count);
            AssertRule(book.Rules[0], "71000000-0000-0000-0000-000000000001", "FICTICI_*.csv", "70000000-0000-0000-0000-000000000001");
            AssertRule(book.Rules[1], "71000000-0000-0000-0000-000000000002", "Account (?).csv", "70000000-0000-0000-0000-000000000003");
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OptionalFieldsAbsent_LoadWithDefaults(bool encrypted)
    {
        this.Check("optional-fields-absent.json", encrypted, book =>
        {
            AssertAccount(Assert.Single(book.Accounts), "72000000-0000-0000-0000-000000000001", "Compte minim", null, AccountKind.Crypto, "BTC", 100m, null, null, null);
            Assert.Empty(book.Rules);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WithLoan_RoundTripsTheLinkOfALiability_AndNullWhenThereIsNone(bool encrypted)
    {
        this.Check("with-loan.json", encrypted, book =>
        {
            Assert.Equal(2, book.Accounts.Count);
            Assert.Null(book.Accounts[0].LoanId);
            Assert.Equal(Guid.Parse("74000000-0000-0000-0000-000000000001"), book.Accounts[1].LoanId);
            Assert.Equal(AccountKind.Liability, book.Accounts[1].Kind);
            Assert.Equal("Enllaçat al mòdul Loans", book.Accounts[1].Notes);
        });
    }

    [Fact]
    public void FilesWrittenBeforeTheLoanLink_LoadWithNoLoan_AndSaveItAsNull()
    {
        string path = this.CopySample("accounts", "current.json", "accounts.json");
        JsonAccountRepository repository = new(path);

        AccountBook book = repository.Get();
        Assert.All(book.Accounts, account => Assert.Null(account.LoanId));
        repository.Initialize(book);

        Assert.All(repository.Get().Accounts, account => Assert.Null(account.LoanId));
        Assert.Contains("\"LoanId\": null", File.ReadAllText(path));
    }

    [Fact]
    public void Saved_StoresTheLoanLinkAsAnIdentifier()
    {
        string path = this.CopySample("accounts", "with-loan.json", "accounts.json");
        JsonAccountRepository repository = new(path);

        repository.Initialize(repository.Get());

        Assert.Contains("\"LoanId\": \"74000000-0000-0000-0000-000000000001\"", File.ReadAllText(path));
    }

    [Fact]
    public void FilesWrittenBeforeRulesCouldBeReordered_KeepTheOrderTheyHave_AndStoreAnyNewOrder()
    {
        // The order of the rules is the order of the "Rules" array: there is no explicit position to migrate.
        string path = this.CopySample("accounts", "current.json", "accounts.json");
        JsonAccountRepository repository = new(path);
        Assert.Equal(
            new[] { Guid.Parse("71000000-0000-0000-0000-000000000001"), Guid.Parse("71000000-0000-0000-0000-000000000002") },
            repository.Get().Rules.Select(r => r.Id));

        repository.Modify(book =>
        {
            SourceRule moved = book.Rules[1];
            book.Rules.Remove(moved);
            book.Rules.Insert(0, moved);
            return true;
        });

        AccountBook reloaded = new JsonAccountRepository(path).Get();
        AssertRule(reloaded.Rules[0], "71000000-0000-0000-0000-000000000002", "Account (?).csv", "70000000-0000-0000-0000-000000000003");
        AssertRule(reloaded.Rules[1], "71000000-0000-0000-0000-000000000001", "FICTICI_*.csv", "70000000-0000-0000-0000-000000000001");
        Assert.Equal(3, reloaded.Accounts.Count);
    }

    [Fact]
    public void Saved_StoresTheKindAsText()
    {
        string path = this.CopySample("accounts", "current.json", "accounts.json");
        JsonAccountRepository repository = new(path);

        repository.Initialize(repository.Get());

        string stored = File.ReadAllText(path);
        Assert.Contains("\"Kind\": \"Property\"", stored);
        Assert.DoesNotContain("\"Kind\": 4", stored);
    }

    private static void AssertAccount(Account account, string id, string name, string? institution, AccountKind kind, string currency, decimal ownership, DateTime? openedOn, DateTime? closedOn, string? notes)
    {
        Assert.Equal(Guid.Parse(id), account.Id);
        Assert.Equal(name, account.Name);
        Assert.Equal(institution, account.Institution);
        Assert.Equal(kind, account.Kind);
        Assert.Equal(currency, account.Currency);
        Assert.Equal(ownership, account.OwnershipPercent);
        Assert.Equal(openedOn, account.OpenedOn);
        Assert.Equal(closedOn, account.ClosedOn);
        Assert.Equal(notes, account.Notes);
    }

    private static void AssertRule(SourceRule rule, string id, string pattern, string accountId)
    {
        Assert.Equal(Guid.Parse(id), rule.Id);
        Assert.Equal(pattern, rule.Pattern);
        Assert.Equal(Guid.Parse(accountId), rule.AccountId);
    }

    private void Check(string sample, bool encrypted, Action<AccountBook> verify) =>
        this.RoundTrip(
            "accounts",
            sample,
            "accounts.json",
            encrypted,
            (path, vault) => new JsonAccountRepository(path, vault).Get(),
            (path, vault, book) => new JsonAccountRepository(path, vault).Initialize(book),
            verify);
}
