using Microsoft.AspNetCore.Builder;
using MyAccountingApp.Application.Interfaces;
using MyAccountingApp.Contracts;

namespace MyAccountingApp.Api.Endpoints;

public static class NetWorthEndpoints
{
    public static void MapNetWorthEndpoints(this WebApplication app)
    {
        // The net worth on a day (today by default), by class of wealth and by account.
        app.MapGet($"{ApiEndpoints.ApiPrefix}/net-worth", async (DateTime? asOf, INetWorthQuery netWorth, CancellationToken cancellationToken) =>
        {
            NetWorthDto result = await netWorth.GetAsync(asOf ?? DateTime.Today, cancellationToken);
            return Results.Ok(result);
        });
    }
}
