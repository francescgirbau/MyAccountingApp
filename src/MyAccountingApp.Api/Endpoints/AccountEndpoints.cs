using Microsoft.AspNetCore.Builder;
using MyAccountingApp.Application.Interfaces;
using MyAccountingApp.Contracts;
using MyAccountingApp.Domain.Exceptions;

namespace MyAccountingApp.Api.Endpoints;

public static class AccountEndpoints
{
    public static void MapAccountEndpoints(this WebApplication app)
    {
        const string prefix = ApiEndpoints.ApiPrefix + "/accounts";

        app.MapGet(prefix, (IAccountService accounts) => Results.Ok(accounts.GetAccounts()));

        app.MapPost(prefix, (SaveAccountRequest request, IAccountService accounts) =>
        {
            try
            {
                AccountDto account = accounts.CreateAccount(request);
                return Results.Created($"{prefix}/{account.Id}", account);
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { message = ex.Message });
            }
        });

        app.MapPut($"{prefix}/{{id:guid}}", (Guid id, SaveAccountRequest request, IAccountService accounts) =>
        {
            try
            {
                AccountDto? account = accounts.UpdateAccount(id, request);
                return account is not null ? Results.Ok(account) : Results.NotFound(new { id, message = "Account not found" });
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { message = ex.Message });
            }
        });

        app.MapDelete($"{prefix}/{{id:guid}}", (Guid id, IAccountService accounts) =>
        {
            try
            {
                return accounts.DeleteAccount(id) ? Results.NoContent() : Results.NotFound(new { id, message = "Account not found" });
            }
            catch (AccountInUseException ex)
            {
                return Results.Conflict(new { message = ex.Message });
            }
        });

        app.MapGet($"{prefix}/rules", (IAccountService accounts) => Results.Ok(accounts.GetRules()));

        app.MapPost($"{prefix}/rules", (SaveSourceRuleRequest request, IAccountService accounts) =>
        {
            try
            {
                SourceRuleDto rule = accounts.CreateRule(request);
                return Results.Created($"{prefix}/rules/{rule.Id}", rule);
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { message = ex.Message });
            }
        });

        app.MapPut($"{prefix}/rules/{{id:guid}}", (Guid id, SaveSourceRuleRequest request, IAccountService accounts) =>
        {
            try
            {
                SourceRuleDto? rule = accounts.UpdateRule(id, request);
                return rule is not null ? Results.Ok(rule) : Results.NotFound(new { id, message = "Rule not found" });
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { message = ex.Message });
            }
        });

        app.MapPut($"{prefix}/rules/order", (ReorderRulesRequest request, IAccountService accounts) =>
        {
            try
            {
                return Results.Ok(accounts.ReorderRules(request?.RuleIds ?? Array.Empty<Guid>()));
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { message = ex.Message });
            }
        });

        app.MapDelete($"{prefix}/rules/{{id:guid}}", (Guid id, IAccountService accounts) =>
            accounts.DeleteRule(id) ? Results.NoContent() : Results.NotFound(new { id, message = "Rule not found" }));

        app.MapGet($"{prefix}/unassigned-sources", (IAccountService accounts) => Results.Ok(accounts.GetUnassignedSources()));
    }
}
