using MyAccountingApp.Contracts;
using MyAccountingApp.Domain.Entities;

namespace MyAccountingApp.Application.Interfaces;

public interface IPortfolioOverviewQuery
{
    Task<PortfolioOverviewDto> GetOverviewAsync(DateOnly asOf, CancellationToken cancellationToken = default);

    /// <summary>
    /// The overview of only the lots a filter accepts: the same positions, prices and conversions as the whole portfolio,
    /// as when the lots belong to one account.
    /// </summary>
    /// <param name="asOf">The date for which rates are requested.</param>
    /// <param name="lotFilter">Tells whether a lot enters the overview.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The overview of those lots.</returns>
    Task<PortfolioOverviewDto> GetOverviewAsync(DateOnly asOf, Func<AssetTransaction, bool> lotFilter, CancellationToken cancellationToken);
}
