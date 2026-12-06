namespace MyAccountingApp.Contracts;

/// <summary>
/// The capital a loan had outstanding at the end of a day.
/// </summary>
/// <param name="LoanId">The loan.</param>
/// <param name="Direction"><c>Borrowed</c> or <c>Lent</c>.</param>
/// <param name="Outstanding">The principal minus the repayments up to that day; negative when overpaid. Not rounded.</param>
/// <param name="Currency">The currency of the loan.</param>
/// <param name="AsOf">The day of the last repayment up to that day, or the start of the loan when there is none.</param>
public sealed record LoanOutstandingDto(
    Guid LoanId,
    string Direction,
    decimal Outstanding,
    string Currency,
    DateTime AsOf);
