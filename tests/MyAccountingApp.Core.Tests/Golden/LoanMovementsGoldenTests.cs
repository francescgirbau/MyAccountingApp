using MyAccountingApp.Core.Persistence;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;

namespace MyAccountingApp.Core.Tests.Golden;

/// <summary>
/// Compatibility of <c>loan-movements.json</c>. This repository stores enums as numbers.
/// </summary>
public class LoanMovementsGoldenTests : GoldenTestBase
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Current_RoundTripsDisbursementRepaymentAndInterest(bool encrypted)
    {
        this.Check("current.json", encrypted, movements =>
        {
            Assert.Equal(3, movements.Count);

            AssertMovement(movements[0], "60000000-0000-0000-0000-000000000001", "50000000-0000-0000-0000-000000000001", LoanMovementType.Disbursement);
            GoldenAssert.Row(movements[0].Transaction, "61000000-0000-0000-0000-000000000001", new DateTime(2025, 3, 1), "Desemborsament", 5000m, "EUR", TransactionCategory.LOAN_IN);

            AssertMovement(movements[1], "60000000-0000-0000-0000-000000000002", "50000000-0000-0000-0000-000000000001", LoanMovementType.Repayment);
            GoldenAssert.Row(movements[1].Transaction, "61000000-0000-0000-0000-000000000002", new DateTime(2025, 4, 1), "Retorn de capital", 416.67m, "EUR", TransactionCategory.LOAN_OUT, "banc-fictici-2025.csv", needsReview: true);

            AssertMovement(movements[2], "60000000-0000-0000-0000-000000000003", "50000000-0000-0000-0000-000000000001", LoanMovementType.Interest);
            GoldenAssert.Row(movements[2].Transaction, "61000000-0000-0000-0000-000000000003", new DateTime(2025, 4, 1), "Interes", 12.50m, "EUR", TransactionCategory.INTEREST);
        });
    }

    // Shape between 95c2578 and 80d87f0: no LOAN_IN / LOAN_OUT categories and no Interest movements (034cf52).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Legacy_BeforeLoanCategories_KeepsNumericEnums(bool encrypted)
    {
        this.Check("legacy-pre-loan-categories.json", encrypted, movements =>
        {
            Assert.Equal(2, movements.Count);
            AssertMovement(movements[0], "62000000-0000-0000-0000-000000000001", "50000000-0000-0000-0000-000000000002", LoanMovementType.Disbursement);
            GoldenAssert.Row(movements[0].Transaction, "63000000-0000-0000-0000-000000000001", new DateTime(2024, 9, 15), "Desemborsament antic", 1234.56m, "CHF", TransactionCategory.DEPOSIT);
            AssertMovement(movements[1], "62000000-0000-0000-0000-000000000002", "50000000-0000-0000-0000-000000000002", LoanMovementType.Repayment);
            GoldenAssert.Row(movements[1].Transaction, "63000000-0000-0000-0000-000000000002", new DateTime(2024, 10, 15), "Retorn antic", 200m, "CHF", TransactionCategory.EXPENSE);
        });
    }

    private static void AssertMovement(LoanMovement movement, string id, string loanId, LoanMovementType type)
    {
        Assert.Equal(Guid.Parse(id), movement.Id);
        Assert.Equal(Guid.Parse(loanId), movement.LoanId);
        Assert.Equal(type, movement.Type);
    }

    private void Check(string sample, bool encrypted, Action<List<LoanMovement>> verify) =>
        this.RoundTrip(
            "loan-movements",
            sample,
            "loan-movements.json",
            encrypted,
            (path, vault) => new JsonLoanMovementRepository(path, vault).GetAll().ToList(),
            (path, vault, movements) => new JsonLoanMovementRepository(path, vault).Initialize(movements),
            verify);
}
