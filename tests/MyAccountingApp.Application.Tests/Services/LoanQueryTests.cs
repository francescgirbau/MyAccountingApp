using MyAccountingApp.Application.Services;
using MyAccountingApp.Contracts;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;
using MyAccountingApp.Domain.ValueObjects;
using MyAccountingApp.TestUtilities.Fakes;

namespace MyAccountingApp.Application.Tests.Services;

public class LoanQueryTests
{
    [Fact]
    public void GetAll_ComputesOutstanding_WithPartialRepayments()
    {
        FakeLoanRepository loanRepo = new();
        Guid loanId = Guid.NewGuid();
        loanRepo.Add(CreateLoan(loanId, principal: 1000));
        FakeLoanMovementRepository movementRepo = new();
        movementRepo.Add(CreateMovement(loanId, 200, new DateTime(2025, 4, 1), LoanMovementType.Repayment));
        movementRepo.Add(CreateMovement(loanId, 150, new DateTime(2025, 5, 1), LoanMovementType.Repayment));
        movementRepo.Add(CreateMovement(loanId, 1000, new DateTime(2025, 3, 1), LoanMovementType.Disbursement));
        LoanQuery query = new(loanRepo, movementRepo);

        LoanSummaryDto summary = Assert.Single(query.GetAll());

        Assert.Equal("Berta", summary.Counterparty);
        Assert.Equal("Borrowed", summary.Direction);
        Assert.Equal(1000m, summary.Principal);
        Assert.Equal(350m, summary.Repaid);
        Assert.Equal(650m, summary.Outstanding);
        Assert.False(summary.IsOverpaid);
        Assert.False(summary.IsClosed);
    }

    [Fact]
    public void GetAll_ListsFullyRepaidLoan_UntilClosed()
    {
        FakeLoanRepository loanRepo = new();
        Guid loanId = Guid.NewGuid();
        loanRepo.Add(CreateLoan(loanId, principal: 500));
        FakeLoanMovementRepository movementRepo = new();
        movementRepo.Add(CreateMovement(loanId, 500, new DateTime(2025, 3, 1), LoanMovementType.Disbursement));
        movementRepo.Add(CreateMovement(loanId, 500, new DateTime(2025, 6, 1), LoanMovementType.Repayment));
        LoanQuery query = new(loanRepo, movementRepo);

        LoanSummaryDto summary = Assert.Single(query.GetAll());

        Assert.Equal(0m, summary.Outstanding);
        Assert.False(summary.IsOverpaid);
    }

    [Fact]
    public void GetAll_FlagsOverpaidLoan_WithNegativeOutstanding()
    {
        FakeLoanRepository loanRepo = new();
        Guid loanId = Guid.NewGuid();
        loanRepo.Add(CreateLoan(loanId, principal: 300));
        FakeLoanMovementRepository movementRepo = new();
        movementRepo.Add(CreateMovement(loanId, 300, new DateTime(2025, 3, 1), LoanMovementType.Disbursement));
        movementRepo.Add(CreateMovement(loanId, 300, new DateTime(2025, 4, 1), LoanMovementType.Repayment));
        movementRepo.Add(CreateMovement(loanId, 50, new DateTime(2025, 5, 1), LoanMovementType.Repayment));
        LoanQuery query = new(loanRepo, movementRepo);

        LoanSummaryDto summary = Assert.Single(query.GetAll());

        Assert.Equal(350m, summary.Repaid);
        Assert.Equal(-50m, summary.Outstanding);
        Assert.True(summary.IsOverpaid);
    }

    [Fact]
    public void GetAll_ComputesInterestPaid_WithoutReducingOutstanding()
    {
        FakeLoanRepository loanRepo = new();
        Guid loanId = Guid.NewGuid();
        loanRepo.Add(CreateLoan(loanId, principal: 1000));
        FakeLoanMovementRepository movementRepo = new();
        movementRepo.Add(CreateMovement(loanId, 1000, new DateTime(2025, 3, 1), LoanMovementType.Disbursement));
        movementRepo.Add(CreateMovement(loanId, 200, new DateTime(2025, 4, 1), LoanMovementType.Repayment));
        movementRepo.Add(CreateMovement(loanId, 50, new DateTime(2025, 4, 1), LoanMovementType.Interest));
        LoanQuery query = new(loanRepo, movementRepo);

        LoanSummaryDto summary = Assert.Single(query.GetAll());

        Assert.Equal(200m, summary.Repaid);
        Assert.Equal(50m, summary.InterestPaid);
        Assert.Equal(800m, summary.Outstanding);
        Assert.False(summary.IsOverpaid);
    }

    [Fact]
    public void GetAll_ReturnsEmpty_WhenNoLoans()
    {
        LoanQuery query = new(new FakeLoanRepository(), new FakeLoanMovementRepository());

        Assert.Empty(query.GetAll());
    }

    [Fact]
    public void GetAll_SetsLastMovementDate_AndIsolationBetweenLoans()
    {
        FakeLoanRepository loanRepo = new();
        Guid first = Guid.NewGuid();
        Guid second = Guid.NewGuid();
        loanRepo.Add(CreateLoan(first, principal: 1000));
        loanRepo.Add(CreateLoan(second, principal: 500, direction: LoanDirection.Lent));
        FakeLoanMovementRepository movementRepo = new();
        movementRepo.Add(CreateMovement(first, 1000, new DateTime(2025, 3, 1), LoanMovementType.Disbursement));
        movementRepo.Add(CreateMovement(first, 100, new DateTime(2025, 7, 15), LoanMovementType.Repayment));
        movementRepo.Add(CreateMovement(second, 500, new DateTime(2024, 9, 1), LoanMovementType.Disbursement));
        LoanQuery query = new(loanRepo, movementRepo);

        List<LoanSummaryDto> results = query.GetAll();

        LoanSummaryDto borrowed = results.Single(r => r.LoanId == first);
        LoanSummaryDto lent = results.Single(r => r.LoanId == second);
        Assert.Equal(new DateTime(2025, 7, 15), borrowed.LastMovementDate);
        Assert.Equal(900m, borrowed.Outstanding);
        Assert.Equal("Lent", lent.Direction);
        Assert.Equal(500m, lent.Outstanding);
        Assert.Equal(new DateTime(2024, 9, 1), lent.LastMovementDate);
    }

    [Fact]
    public void GetAll_ListsMovements_OrderedByDate_WithAllFields()
    {
        FakeLoanRepository loanRepo = new();
        Guid loanId = Guid.NewGuid();
        loanRepo.Add(CreateLoan(loanId, principal: 1000));
        FakeLoanMovementRepository movementRepo = new();
        movementRepo.Add(CreateMovement(loanId, 1000, new DateTime(2025, 3, 10), LoanMovementType.Disbursement));
        movementRepo.Add(CreateMovement(loanId, 150, new DateTime(2025, 5, 1), LoanMovementType.Repayment));
        movementRepo.Add(CreateMovement(loanId, 50, new DateTime(2025, 4, 1), LoanMovementType.Repayment));
        LoanQuery query = new(loanRepo, movementRepo);

        LoanSummaryDto summary = Assert.Single(query.GetAll());

        Assert.Equal(3, summary.Movements.Count);

        // Ordered by date ascending: disbursement first, then the two repayments.
        Assert.Equal(new DateTime(2025, 3, 10), summary.Movements[0].Date);
        Assert.Equal("Disbursement", summary.Movements[0].Type);
        Assert.Equal(1000m, summary.Movements[0].Amount);
        Assert.Equal("EUR", summary.Movements[0].Currency);
        Assert.Equal(new DateTime(2025, 4, 1), summary.Movements[1].Date);
        Assert.Equal("Repayment", summary.Movements[1].Type);
        Assert.Equal(50m, summary.Movements[1].Amount);
        Assert.Equal(new DateTime(2025, 5, 1), summary.Movements[2].Date);
        Assert.Equal(150m, summary.Movements[2].Amount);
    }

    [Fact]
    public void GetAll_ReturnsEmptyMovements_WhenLoanHasNoMovements()
    {
        FakeLoanRepository loanRepo = new();
        Guid loanId = Guid.NewGuid();
        loanRepo.Add(CreateLoan(loanId, principal: 1000));
        LoanQuery query = new(loanRepo, new FakeLoanMovementRepository());

        LoanSummaryDto summary = Assert.Single(query.GetAll());

        Assert.Empty(summary.Movements);
    }

    [Fact]
    public void GetById_ReturnsSummary_WhenFound()
    {
        FakeLoanRepository loanRepo = new();
        Guid loanId = Guid.NewGuid();
        loanRepo.Add(CreateLoan(loanId, principal: 1000));
        LoanQuery query = new(loanRepo, new FakeLoanMovementRepository());

        LoanSummaryDto? summary = query.GetById(loanId);

        Assert.NotNull(summary);
        Assert.Equal(1000m, summary!.Principal);
    }

    [Fact]
    public void GetById_ReturnsNull_WhenNotFound()
    {
        LoanQuery query = new(new FakeLoanRepository(), new FakeLoanMovementRepository());

        Assert.Null(query.GetById(Guid.NewGuid()));
    }

    private static LoanQuery QueryWithRepayments(Guid loanId, decimal principal = 1000m, LoanDirection direction = LoanDirection.Borrowed)
    {
        FakeLoanRepository loanRepo = new();
        loanRepo.Add(CreateLoan(loanId, principal, direction));
        FakeLoanMovementRepository movementRepo = new();

        // The loan starts on 2025-03-01. Disbursements and interest never reduce what is outstanding.
        movementRepo.Add(CreateMovement(loanId, 1000, new DateTime(2025, 3, 1), LoanMovementType.Disbursement));
        movementRepo.Add(CreateMovement(loanId, 200, new DateTime(2025, 4, 1), LoanMovementType.Repayment));
        movementRepo.Add(CreateMovement(loanId, 50, new DateTime(2025, 4, 1), LoanMovementType.Interest));
        movementRepo.Add(CreateMovement(loanId, 150, new DateTime(2025, 5, 1), LoanMovementType.Repayment));
        return new LoanQuery(loanRepo, movementRepo);
    }

    [Theory]
    [InlineData("2025-03-01", 1000, "2025-03-01")]
    [InlineData("2025-03-31", 1000, "2025-03-01")]
    [InlineData("2025-04-01", 800, "2025-04-01")]
    [InlineData("2025-04-30", 800, "2025-04-01")]
    [InlineData("2025-05-01", 650, "2025-05-01")]
    [InlineData("2030-01-01", 650, "2025-05-01")]
    public void GetOutstanding_IsThePrincipalMinusTheRepaymentsUpToTheDay(string day, int expected, string asOf)
    {
        Guid loanId = Guid.NewGuid();

        LoanOutstandingDto? outstanding = QueryWithRepayments(loanId).GetOutstanding(loanId, DateTime.Parse(day, System.Globalization.CultureInfo.InvariantCulture));

        Assert.NotNull(outstanding);
        Assert.Equal(expected, outstanding!.Outstanding);
        Assert.Equal(DateTime.Parse(asOf, System.Globalization.CultureInfo.InvariantCulture), outstanding.AsOf);
        Assert.Equal("EUR", outstanding.Currency);
        Assert.Equal("Borrowed", outstanding.Direction);
        Assert.Equal(loanId, outstanding.LoanId);
    }

    [Fact]
    public void GetOutstanding_IgnoresTheTimeOfTheDay()
    {
        Guid loanId = Guid.NewGuid();

        LoanOutstandingDto? outstanding = QueryWithRepayments(loanId).GetOutstanding(loanId, new DateTime(2025, 4, 1, 0, 0, 0));
        LoanOutstandingDto? late = QueryWithRepayments(loanId).GetOutstanding(loanId, new DateTime(2025, 4, 1, 23, 59, 0));

        Assert.Equal(800m, outstanding?.Outstanding);
        Assert.Equal(outstanding, late);
    }

    [Fact]
    public void GetOutstanding_IsNull_BeforeTheLoanStarted_OrWhenItDoesNotExist()
    {
        Guid loanId = Guid.NewGuid();
        LoanQuery query = QueryWithRepayments(loanId);

        Assert.Null(query.GetOutstanding(loanId, new DateTime(2025, 2, 28)));
        Assert.Null(query.GetOutstanding(Guid.NewGuid(), new DateTime(2025, 6, 1)));
    }

    [Fact]
    public void GetOutstanding_AgreesWithTheSummaryToday_AndIsNotRounded()
    {
        FakeLoanRepository loanRepo = new();
        Guid loanId = Guid.NewGuid();
        loanRepo.Add(CreateLoan(loanId, principal: 1000.005m));
        FakeLoanMovementRepository movementRepo = new();
        movementRepo.Add(CreateMovement(loanId, 0.001m, new DateTime(2025, 4, 1), LoanMovementType.Repayment));
        LoanQuery query = new(loanRepo, movementRepo);

        LoanOutstandingDto? outstanding = query.GetOutstanding(loanId, new DateTime(2025, 12, 31));

        Assert.Equal(1000.004m, outstanding?.Outstanding);
        Assert.Equal(Math.Round(1000.004m, 2), query.GetById(loanId)?.Outstanding);
    }

    [Fact]
    public void GetOutstanding_GoesNegative_WhenOverpaid_AndTellsTheDirection()
    {
        Guid loanId = Guid.NewGuid();

        LoanOutstandingDto? outstanding = QueryWithRepayments(loanId, principal: 300m, LoanDirection.Lent).GetOutstanding(loanId, new DateTime(2025, 6, 1));

        Assert.Equal(-50m, outstanding?.Outstanding);
        Assert.Equal("Lent", outstanding?.Direction);
    }

    private static Loan CreateLoan(Guid id, decimal principal, LoanDirection direction = LoanDirection.Borrowed) =>
        new(id, "Berta", direction, new Money(principal, "EUR"), new DateTime(2025, 3, 1));

    private static LoanMovement CreateMovement(Guid loanId, decimal amount, DateTime date, LoanMovementType type)
    {
        Transaction transaction = new(date, "Loan movement", new Money(amount, "EUR"), TransactionCategory.LOAN_IN);
        return new LoanMovement(Guid.NewGuid(), loanId, transaction, type);
    }
}