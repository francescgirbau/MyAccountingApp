using MyAccountingApp.Core.Persistence;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;
using MyAccountingApp.Domain.ValueObjects;

namespace MyAccountingApp.Core.Tests.Golden;

/// <summary>
/// Compatibility of <c>loans.json</c>. The shape has not changed since 95c2578, so there is no legacy sample.
/// </summary>
public class LoansGoldenTests : GoldenTestBase
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Current_RoundTripsBothDirections(bool encrypted)
    {
        this.Check("current.json", encrypted, loans =>
        {
            Assert.Equal(2, loans.Count);
            AssertLoan(loans[0], "50000000-0000-0000-0000-000000000001", "Persona Inventada", LoanDirection.Borrowed, new Money(5000m, "EUR"), new DateTime(2025, 3, 1), "Sense interessos", false);
            AssertLoan(loans[1], "50000000-0000-0000-0000-000000000002", "Empresa Fictícia", LoanDirection.Lent, new Money(1234.56m, "CHF"), new DateTime(2024, 9, 15), null, true);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OptionalFieldsAbsent_LoadWithDefaults(bool encrypted)
    {
        this.Check("optional-fields-absent.json", encrypted, loans =>
            AssertLoan(Assert.Single(loans), "51000000-0000-0000-0000-000000000001", "Persona Inventada", LoanDirection.Lent, new Money(300m, "GBP"), new DateTime(2024, 2, 29), null, false));
    }

    private static void AssertLoan(Loan loan, string id, string counterparty, LoanDirection direction, Money principal, DateTime startDate, string? notes, bool isClosed)
    {
        Assert.Equal(Guid.Parse(id), loan.Id);
        Assert.Equal(counterparty, loan.Counterparty);
        Assert.Equal(direction, loan.Direction);
        Assert.Equal(principal, loan.Principal);
        Assert.Equal(startDate, loan.StartDate);
        Assert.Equal(notes, loan.Notes);
        Assert.Equal(isClosed, loan.IsClosed);
    }

    private void Check(string sample, bool encrypted, Action<List<Loan>> verify) =>
        this.RoundTrip(
            "loans",
            sample,
            "loans.json",
            encrypted,
            (path, vault) => new JsonLoanRepository(path, vault).GetAll().ToList(),
            (path, vault, loans) => new JsonLoanRepository(path, vault).Initialize(loans),
            verify);
}
