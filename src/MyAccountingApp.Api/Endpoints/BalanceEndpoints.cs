using Microsoft.AspNetCore.Builder;
using MyAccountingApp.Application.Interfaces;
using MyAccountingApp.Contracts;

namespace MyAccountingApp.Api.Endpoints;

public static class BalanceEndpoints
{
    public static void MapBalanceEndpoints(this WebApplication app)
    {
        const string prefix = ApiEndpoints.ApiPrefix;

        app.MapGet($"{prefix}/accounts/{{id:guid}}/balances", (Guid id, IBalanceService balances) =>
        {
            AccountBalanceDto? balance = balances.GetAccountBalance(id, DateTime.Today);
            return balance is not null ? Results.Ok(balance) : Results.NotFound(new { id, message = "Account not found" });
        });

        app.MapPost($"{prefix}/accounts/{{id:guid}}/balances", (Guid id, SaveBalanceCheckpointRequest request, IBalanceService balances) =>
        {
            try
            {
                BalanceCheckpointDto? created = balances.CreateCheckpoint(id, request);
                return created is not null
                    ? Results.Created($"{prefix}/balances/{created.Id}", created)
                    : Results.NotFound(new { id, message = "Account not found" });
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { message = ex.Message });
            }
        });

        app.MapPut($"{prefix}/balances/{{id:guid}}", (Guid id, SaveBalanceCheckpointRequest request, IBalanceService balances) =>
        {
            try
            {
                BalanceCheckpointDto? updated = balances.UpdateCheckpoint(id, request);
                return updated is not null ? Results.Ok(updated) : Results.NotFound(new { id, message = "Checkpoint not found" });
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { message = ex.Message });
            }
        });

        app.MapDelete($"{prefix}/balances/{{id:guid}}", (Guid id, IBalanceService balances) =>
            balances.DeleteCheckpoint(id) ? Results.NoContent() : Results.NotFound(new { id, message = "Checkpoint not found" }));

        // Balances only: reads the balances of an ABN AMRO, Revolut, Degiro or IBKR file and never touches a transaction.
        // The preview stores nothing; the upload stores the checkpoints that are not stored yet.
        app.MapPost($"{prefix}/import/balances/preview", async (HttpContext http, IBalanceService balances) =>
            await HandleUploadAsync(http, balances, dryRun: true));

        app.MapPost($"{prefix}/import/balances/upload", async (HttpContext http, IBalanceService balances) =>
            await HandleUploadAsync(http, balances, dryRun: false));
    }

    private static async Task<IResult> HandleUploadAsync(HttpContext http, IBalanceService balances, bool dryRun)
    {
        IFormFile? file = http.Request.Form.Files.FirstOrDefault();
        if (file is null || file.Length == 0)
        {
            return Results.BadRequest(new { error = "No file provided" });
        }

        string tempDir = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        Directory.CreateDirectory(tempDir);
        string source = Path.GetFileName(file.FileName);
        string filePath = Path.Combine(tempDir, source);
        try
        {
            await using (FileStream stream = new(filePath, FileMode.Create))
            {
                await file.CopyToAsync(stream);
            }

            BalanceImportDto? result = await balances.ImportFileAsync(filePath, source, dryRun);
            return result is not null
                ? Results.Ok(result)
                : Results.BadRequest(new { error = "This file has no balances. Only ABN AMRO, Revolut, Degiro (Account.csv) and IBKR (annual statement) files can be imported as balances." });
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }
}
