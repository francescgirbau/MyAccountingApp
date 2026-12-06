using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using MyAccountingApp.Application.Interfaces;
using MyAccountingApp.Contracts;

namespace MyAccountingApp.Api.Endpoints;

public static class BackupEndpoints
{
    public static void MapBackupEndpoints(this WebApplication app)
    {
        const string prefix = ApiEndpoints.ApiPrefix;

        app.MapGet($"{prefix}/backup", (IBackupService backup) =>
        {
            try
            {
                byte[] payload = backup.Export();
                return Results.File(payload, "application/octet-stream", $"myaccounting-backup-{DateTime.Now:yyyyMMdd-HHmm}.bin");
            }
            catch (BackupUnavailableException ex)
            {
                return Results.Json(new { error = ex.Message }, statusCode: StatusCodes.Status409Conflict);
            }
        });

        app.MapPost($"{prefix}/backup", async (HttpRequest request, IBackupService backup, ILogger<Program> logger) =>
        {
            using MemoryStream ms = new();
            await request.Body.CopyToAsync(ms);

            try
            {
                BackupRestoreResultDto result = backup.Restore(ms.ToArray());
                logger.LogInformation("Backup restored (version {Version}): {Message}", result.Version, result.Message);
                return Results.Ok(result);
            }
            catch (BackupFormatException ex)
            {
                logger.LogWarning("Backup restore rejected: {Reason}", ex.Message);
                return Results.BadRequest(new { error = ex.Message });
            }
        });

        // Yahoo Finance symbol lookup by company name
        app.MapGet($"{prefix}/symbol-lookup", async (string name) =>
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return Results.BadRequest(new { error = "Company name is required" });
            }

            using HttpClient client = new();
            string url = $"https://query1.finance.yahoo.com/v1/finance/search?q={Uri.EscapeDataString(name)}&quotesCount=10";

            try
            {
                string json = await client.GetStringAsync(url);
                using JsonDocument doc = JsonDocument.Parse(json);
                List<SymbolLookupResult> results = new();

                foreach (JsonElement quote in doc.RootElement.GetProperty("quotes").EnumerateArray())
                {
                    string? symbol = quote.TryGetProperty("symbol", out JsonElement s) ? s.GetString() : null;
                    string? longName = quote.TryGetProperty("longname", out JsonElement ln) ? ln.GetString() : null;
                    string? exchange = quote.TryGetProperty("exchange", out JsonElement ex) ? ex.GetString() : null;
                    string? quoteType = quote.TryGetProperty("quoteType", out JsonElement qt) ? qt.GetString() : null;

                    if (symbol is not null)
                    {
                        results.Add(new SymbolLookupResult(symbol, longName ?? symbol, exchange ?? string.Empty, quoteType ?? string.Empty));
                    }
                }

                return Results.Ok(results);
            }
            catch (Exception)
            {
                return Results.Ok(new List<SymbolLookupResult>());
            }
        });
    }
}
