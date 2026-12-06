using MyAccountingApp.Contracts;

namespace MyAccountingApp.Application.Interfaces;

/// <summary>
/// What any account is worth on a day. The one place that knows where each kind of account takes its value from.
/// </summary>
public interface IAccountValuationService
{
    /// <summary>Reads the value of an account at the end of a day, in its currency and in EUR.</summary>
    /// <param name="accountId">The account.</param>
    /// <param name="asOf">The day.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The valuation, or null when the account does not exist.</returns>
    Task<AccountValuationDto?> GetAsync(Guid accountId, DateTime asOf, CancellationToken cancellationToken = default);

    /// <summary>Reads the value of a property, a liability or a crypto account today, with the values typed in behind it.</summary>
    /// <param name="accountId">The account.</param>
    /// <param name="asOf">The day.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The values, or null when the account does not exist.</returns>
    /// <exception cref="ArgumentException">The account is not a property, a liability or a crypto account.</exception>
    Task<AccountValuesDto?> GetValuesAsync(Guid accountId, DateTime asOf, CancellationToken cancellationToken = default);

    /// <summary>
    /// Values the open positions that belong to none of the given accounts, so that no lot is left out of the investments.
    /// </summary>
    /// <param name="asOf">The day. Only today has a value: the portfolio knows no past.</param>
    /// <param name="countedAccountIds">The Funds and Brokerage accounts that are counted on their own; the lots of any other account, or of none, are the ones left.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The positions and their value, or null when the day is not today.</returns>
    Task<UnassignedInvestmentsDto?> GetUnassignedInvestmentsAsync(DateTime asOf, IReadOnlyCollection<Guid> countedAccountIds, CancellationToken cancellationToken = default);
}
