using Microsoft.AspNetCore.Builder;
using MyAccountingApp.Application.Interfaces;
using MyAccountingApp.Contracts;

namespace MyAccountingApp.Api.Endpoints;

public static class AccountValuationEndpoints
{
    public static void MapAccountValuationEndpoints(this WebApplication app)
    {
        const string prefix = ApiEndpoints.ApiPrefix + "/accounts";

        // What the account is worth on a day (today by default), whatever its kind.
        app.MapGet($"{prefix}/{{id:guid}}/value", (Guid id, DateTime? asOf, IAccountValuationService valuations) =>
        {
            AccountValuationDto? valuation = valuations.Get(id, asOf ?? DateTime.Today);
            return valuation is not null ? Results.Ok(valuation) : Results.NotFound(new { id, message = "Account not found" });
        });

        // The values typed in for a property or a liability, or the loan it follows, with the value today.
        // They are created, edited and deleted with the balance endpoints.
        app.MapGet($"{prefix}/{{id:guid}}/values", (Guid id, IAccountValuationService valuations) =>
        {
            try
            {
                AccountValuesDto? values = valuations.GetValues(id, DateTime.Today);
                return values is not null ? Results.Ok(values) : Results.NotFound(new { id, message = "Account not found" });
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { message = ex.Message });
            }
        });
    }
}
