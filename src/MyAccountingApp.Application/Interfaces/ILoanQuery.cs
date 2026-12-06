using MyAccountingApp.Contracts;

namespace MyAccountingApp.Application.Interfaces;

public interface ILoanQuery
{
    List<LoanSummaryDto> GetAll();

    LoanSummaryDto? GetById(Guid loanId);

    /// <summary>
    /// Reads the capital a loan had outstanding at the end of a day: the principal minus the repayments dated
    /// up to that day, with the same rule as <see cref="LoanSummaryDto.Outstanding"/> but without rounding.
    /// </summary>
    /// <param name="loanId">The loan.</param>
    /// <param name="asOf">The day.</param>
    /// <returns>The outstanding capital, or null when the loan does not exist or had not started on that day.</returns>
    LoanOutstandingDto? GetOutstanding(Guid loanId, DateTime asOf);
}