using MyAccountingApp.Contracts;

namespace MyAccountingApp.Application.Interfaces;

/// <summary>
/// The net worth on a day, built from the valuation of every account that is not closed and from the investments.
/// </summary>
public interface INetWorthQuery
{
    /// <summary>Reads the net worth at the end of a day.</summary>
    /// <param name="asOf">The day.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The net worth by class and by account.</returns>
    Task<NetWorthDto> GetAsync(DateTime asOf, CancellationToken cancellationToken = default);
}
