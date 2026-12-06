using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;

namespace MyAccountingApp.Domain.Tests.Entities;

public class AccountTests
{
    [Fact]
    public void Constructor_KeepsTheFields_AndDefaultsToFullOwnership()
    {
        Guid id = Guid.NewGuid();

        Account account = new(id, "  ABN AMRO corrent ", " ABN AMRO ", AccountKind.Cash, "eur");

        Assert.Equal(id, account.Id);
        Assert.Equal("ABN AMRO corrent", account.Name);
        Assert.Equal("ABN AMRO", account.Institution);
        Assert.Equal(AccountKind.Cash, account.Kind);
        Assert.Equal("EUR", account.Currency);
        Assert.Equal(100m, account.OwnershipPercent);
        Assert.Null(account.OpenedOn);
        Assert.Null(account.ClosedOn);
        Assert.Null(account.Notes);
    }

    [Fact]
    public void Constructor_KeepsOnlyTheDayOfTheDates_AndTurnsBlankTextIntoNull()
    {
        Account account = new(
            Guid.NewGuid(),
            "Pis",
            "  ",
            AccountKind.Property,
            "EUR",
            50m,
            new DateTime(2019, 5, 3, 14, 30, 0),
            new DateTime(2024, 1, 31, 9, 0, 0),
            string.Empty);

        Assert.Null(account.Institution);
        Assert.Equal(50m, account.OwnershipPercent);
        Assert.Equal(new DateTime(2019, 5, 3), account.OpenedOn);
        Assert.Equal(new DateTime(2024, 1, 31), account.ClosedOn);
        Assert.Null(account.Notes);
    }

    [Theory]
    [InlineData("", "EUR", 100)]
    [InlineData("   ", "EUR", 100)]
    [InlineData("Compte", "", 100)]
    [InlineData("Compte", "EU", 100)]
    [InlineData("Compte", "EURO", 100)]
    [InlineData("Compte", "EUR", 0)]
    [InlineData("Compte", "EUR", -5)]
    [InlineData("Compte", "EUR", 100.01)]
    public void Constructor_Throws_WhenAFieldIsNotValid(string name, string currency, double ownership)
    {
        Assert.Throws<ArgumentException>(() =>
            new Account(Guid.NewGuid(), name, null, AccountKind.Cash, currency, (decimal)ownership));
    }

    [Fact]
    public void Constructor_Throws_WhenClosedBeforeOpened()
    {
        Assert.Throws<ArgumentException>(() =>
            new Account(Guid.NewGuid(), "Caixa d'Enginyers", null, AccountKind.Cash, "EUR", 100m, new DateTime(2023, 6, 1), new DateTime(2023, 5, 31)));
    }

    [Fact]
    public void Constructor_Throws_WhenTheKindIsUnknown()
    {
        Assert.Throws<ArgumentException>(() => new Account(Guid.NewGuid(), "Compte", null, (AccountKind)99, "EUR"));
    }

    [Fact]
    public void Update_ReplacesEveryFieldExceptTheId()
    {
        Guid id = Guid.NewGuid();
        Account account = new(id, "Compte", null, AccountKind.Cash, "EUR");

        account.Update("Hipoteca", "ABN AMRO", AccountKind.Liability, "eur", 50m, new DateTime(2020, 1, 1), new DateTime(2040, 1, 1), "Nota");

        Assert.Equal(id, account.Id);
        Assert.Equal("Hipoteca", account.Name);
        Assert.Equal("ABN AMRO", account.Institution);
        Assert.Equal(AccountKind.Liability, account.Kind);
        Assert.Equal(50m, account.OwnershipPercent);
        Assert.Equal(new DateTime(2040, 1, 1), account.ClosedOn);
        Assert.Equal("Nota", account.Notes);
    }

    [Fact]
    public void Update_KeepsTheAccountUntouched_WhenAFieldIsNotValid()
    {
        Account account = new(Guid.NewGuid(), "Compte", "Banc", AccountKind.Cash, "EUR", 100m);

        Assert.Throws<ArgumentException>(() =>
            account.Update("Nou nom", "Altre banc", AccountKind.Funds, "USD", 150m, null, null, null));

        Assert.Equal("Compte", account.Name);
        Assert.Equal("Banc", account.Institution);
        Assert.Equal(AccountKind.Cash, account.Kind);
        Assert.Equal("EUR", account.Currency);
        Assert.Equal(100m, account.OwnershipPercent);
    }

    [Fact]
    public void Constructor_HasNoLoanByDefault_AndKeepsTheOneOfALiability()
    {
        Guid loanId = Guid.NewGuid();

        Account plain = new(Guid.NewGuid(), "Hipoteca", null, AccountKind.Liability, "EUR");
        Account linked = new(Guid.NewGuid(), "Préstec del pare", null, AccountKind.Liability, "EUR", loanId: loanId);

        Assert.Null(plain.LoanId);
        Assert.Equal(loanId, linked.LoanId);
    }

    [Theory]
    [InlineData(AccountKind.Cash)]
    [InlineData(AccountKind.Funds)]
    [InlineData(AccountKind.Brokerage)]
    [InlineData(AccountKind.Crypto)]
    [InlineData(AccountKind.Property)]
    public void Constructor_Throws_WhenAnythingButALiabilityFollowsALoan(AccountKind kind)
    {
        Assert.Throws<ArgumentException>(() => new Account(Guid.NewGuid(), "Compte", null, kind, "EUR", loanId: Guid.NewGuid()));
    }

    [Fact]
    public void Constructor_Throws_WhenTheLoanIsAnEmptyIdentifier()
    {
        Assert.Throws<ArgumentException>(() => new Account(Guid.NewGuid(), "Préstec", null, AccountKind.Liability, "EUR", loanId: Guid.Empty));
    }

    [Fact]
    public void Update_SetsAndClearsTheLoan_AndKeepsTheAccountWhenItIsRejected()
    {
        Guid loanId = Guid.NewGuid();
        Account account = new(Guid.NewGuid(), "Préstec", null, AccountKind.Liability, "EUR");

        account.Update("Préstec", null, AccountKind.Liability, "EUR", 100m, null, null, null, loanId);
        Assert.Equal(loanId, account.LoanId);

        Assert.Throws<ArgumentException>(() => account.Update("Pis", null, AccountKind.Property, "EUR", 100m, null, null, null, loanId));
        Assert.Equal(AccountKind.Liability, account.Kind);
        Assert.Equal("Préstec", account.Name);
        Assert.Equal(loanId, account.LoanId);

        account.Update("Préstec", null, AccountKind.Liability, "EUR", 100m, null, null, null);
        Assert.Null(account.LoanId);
    }
}
