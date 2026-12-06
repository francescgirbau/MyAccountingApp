using MyAccountingApp.Contracts;

namespace MyAccountingApp.Application.Interfaces;

/// <summary>
/// What any account is worth on a day. The one place that knows where each kind of account takes its value from.
/// </summary>
public interface IAccountValuationService
{
    /// <summary>Reads the value of an account at the end of a day.</summary>
    /// <param name="accountId">The account.</param>
    /// <param name="asOf">The day.</param>
    /// <returns>The valuation, or null when the account does not exist.</returns>
    AccountValuationDto? Get(Guid accountId, DateTime asOf);

    /// <summary>Reads the value of a property or a liability today, with the values typed in behind it.</summary>
    /// <param name="accountId">The account.</param>
    /// <param name="asOf">The day.</param>
    /// <returns>The values, or null when the account does not exist.</returns>
    /// <exception cref="ArgumentException">The account is not a property or a liability.</exception>
    AccountValuesDto? GetValues(Guid accountId, DateTime asOf);
}
