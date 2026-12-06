using Microsoft.AspNetCore.Builder;
using MyAccountingApp.Application.Interfaces;
using MyAccountingApp.Contracts;

namespace MyAccountingApp.Api.Endpoints;

public static class AccountValuationEndpoints
{
    public static void MapAccountValuationEndpoints(this WebApplication app)
    {
        const string prefix = ApiEndpoints.ApiPrefix + "/accounts";

        // What the account is worth on a day (today by default), whatever its kind, in its currency and in EUR.
        app.MapGet($"{prefix}/{{id:guid}}/value", async (Guid id, DateTime? asOf, IAccountValuationService valuations, CancellationToken cancellationToken) =>
        {
            AccountValuationDto? valuation = await valuations.GetAsync(id, asOf ?? DateTime.Today, cancellationToken);
            return valuation is not null ? Results.Ok(valuation) : Results.NotFound(new { id, message = "Account not found" });
        });

        // The values typed in for a property, a liability or a crypto account, or the loan it follows, with the value today.
        // They are created, edited and deleted with the balance endpoints.
        app.MapGet($"{prefix}/{{id:guid}}/values", async (Guid id, IAccountValuationService valuations, CancellationToken cancellationToken) =>
        {
            try
            {
                AccountValuesDto? values = await valuations.GetValuesAsync(id, DateTime.Today, cancellationToken);
                return values is not null ? Results.Ok(values) : Results.NotFound(new { id, message = "Account not found" });
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { message = ex.Message });
            }
        });
    }
}
