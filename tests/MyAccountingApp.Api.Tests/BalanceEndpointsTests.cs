using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;
using MyAccountingApp.Domain.Interfaces;
using MyAccountingApp.Domain.ValueObjects;

namespace MyAccountingApp.Api.Tests;

public class BalanceEndpointsTests
{
    private const string AbnCsv =
        "accountNumber,mutationcode,transactiondate,valuedate,startsaldo,endsaldo,amount,description\n" +
        "NL00FICT0123456789,EUR,20250102,20250102,1000.00,950.00,-50.00,Shop\n" +
        "NL00FICT0123456789,EUR,20250103,20250103,950.00,1450.00,500.00,Salary\n";

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response)
    {
        using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    private static async Task<Guid> CreateAccountAsync(HttpClient client, string kind = "Cash", string? rulePattern = "ABN_*.csv")
    {
        HttpResponseMessage created = await client.PostAsJsonAsync("/api/accounts", new { name = "ABN AMRO corrent", kind, currency = "EUR" });
        Guid id = (await ReadAsync(created)).GetProperty("id").GetGuid();
        if (rulePattern is not null)
        {
            await client.PostAsJsonAsync("/api/accounts/rules", new { pattern = rulePattern, accountId = id });
        }

        return id;
    }

    private static async Task<List<JsonElement>> MismatchesAsync(HttpClient client)
    {
        JsonElement validation = await ReadAsync(await client.GetAsync("/api/validate"));
        return validation.GetProperty("warnings").EnumerateArray().Where(w => w.GetProperty("field").GetString() == "BALANCE_MISMATCH").ToList();
    }

    private static MultipartFormDataContent Upload(string csv, string fileName)
    {
        MultipartFormDataContent content = new();
        content.Add(new StringContent(csv, Encoding.UTF8, "text/csv"), "file", fileName);
        return content;
    }

    [Fact]
    public async Task Checkpoints_CreateReadUpdateAndDelete_EndToEnd()
    {
        using ApiWebApplicationFactory factory = new();
        HttpClient client = factory.CreateClient();
        Guid accountId = await CreateAccountAsync(client);

        HttpResponseMessage created = await client.PostAsJsonAsync($"/api/accounts/{accountId}/balances", new { date = "2025-01-31", amount = 1000.5m, currency = "EUR", note = "extracte" });

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        JsonElement checkpoint = await ReadAsync(created);
        Guid id = checkpoint.GetProperty("id").GetGuid();
        Assert.Equal($"/api/balances/{id}", created.Headers.Location?.ToString());
        Assert.Equal("Manual", checkpoint.GetProperty("origin").GetString());
        Assert.Equal(1000.5m, checkpoint.GetProperty("amount").GetDecimal());
        Assert.True(checkpoint.GetProperty("matches").GetBoolean());

        JsonElement balance = await ReadAsync(await client.GetAsync($"/api/accounts/{accountId}/balances"));
        Assert.Equal(accountId, balance.GetProperty("accountId").GetGuid());
        JsonElement currency = Assert.Single(balance.GetProperty("balances").EnumerateArray());
        Assert.Equal("EUR", currency.GetProperty("currency").GetString());
        Assert.Equal(1000.5m, currency.GetProperty("realAmount").GetDecimal());
        Assert.Equal(1000.5m, currency.GetProperty("calculatedAmount").GetDecimal());

        HttpResponseMessage updated = await client.PutAsJsonAsync($"/api/balances/{id}", new { date = "2025-02-01", amount = 7m, currency = "usd" });
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        JsonElement edited = await ReadAsync(updated);
        Assert.Equal("USD", edited.GetProperty("currency").GetString());
        Assert.Equal(7m, edited.GetProperty("amount").GetDecimal());

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/balances/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync($"/api/balances/{id}")).StatusCode);
        Assert.Empty((await ReadAsync(await client.GetAsync($"/api/accounts/{accountId}/balances"))).GetProperty("checkpoints").EnumerateArray());
    }

    [Fact]
    public async Task Checkpoints_AnswerNotFound_ForUnknownAccountsAndCheckpoints()
    {
        using ApiWebApplicationFactory factory = new();
        HttpClient client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/accounts/{Guid.NewGuid()}/balances")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync($"/api/accounts/{Guid.NewGuid()}/balances", new { date = "2025-01-31", amount = 1m, currency = "EUR" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsJsonAsync($"/api/balances/{Guid.NewGuid()}", new { date = "2025-01-31", amount = 1m, currency = "EUR" })).StatusCode);
    }

    [Fact]
    public async Task Checkpoints_AnswerBadRequest_ForAnInvalidCurrency_AFundsAccountAndADuplicateDay()
    {
        using ApiWebApplicationFactory factory = new();
        HttpClient client = factory.CreateClient();
        Guid cash = await CreateAccountAsync(client);
        Guid funds = await CreateAccountAsync(client, "Funds", null);
        string url = $"/api/accounts/{cash}/balances";

        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(url, new { date = "2025-01-31", amount = 1m, currency = "EU" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"/api/accounts/{funds}/balances", new { date = "2025-01-31", amount = 1m, currency = "EUR" })).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync(url, new { date = "2025-01-31", amount = 1m, currency = "EUR" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(url, new { date = "2025-01-31", amount = 2m, currency = "EUR" })).StatusCode);
    }

    [Fact]
    public async Task DeleteAccount_Answers409_WhileItHasCheckpoints()
    {
        using ApiWebApplicationFactory factory = new();
        HttpClient client = factory.CreateClient();
        Guid accountId = await CreateAccountAsync(client, rulePattern: null);
        await client.PostAsJsonAsync($"/api/accounts/{accountId}/balances", new { date = "2025-01-31", amount = 1m, currency = "EUR" });

        HttpResponseMessage response = await client.DeleteAsync($"/api/accounts/{accountId}");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("1 balance checkpoint(s)", (await ReadAsync(response)).GetProperty("message").GetString());
    }

    [Fact]
    public async Task BalancesOnlyImport_PreviewsThenStores_AndNeverAddsTransactions()
    {
        using ApiWebApplicationFactory factory = new();
        HttpClient client = factory.CreateClient();
        Guid accountId = await CreateAccountAsync(client);

        using MultipartFormDataContent previewContent = Upload(AbnCsv, "ABN_2025.csv");
        HttpResponseMessage preview = await client.PostAsync("/api/import/balances/preview", previewContent);
        JsonElement previewBody = await ReadAsync(preview);
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        Assert.Equal("Ready", previewBody.GetProperty("status").GetString());
        Assert.Equal("ABN AMRO corrent", previewBody.GetProperty("accountName").GetString());
        Assert.Equal(2, previewBody.GetProperty("new").GetInt32());
        Assert.Empty((await ReadAsync(await client.GetAsync($"/api/accounts/{accountId}/balances"))).GetProperty("checkpoints").EnumerateArray());

        using MultipartFormDataContent firstContent = Upload(AbnCsv, "ABN_2025.csv");
        JsonElement first = await ReadAsync(await client.PostAsync("/api/import/balances/upload", firstContent));
        Assert.Equal((2, 0), (first.GetProperty("new").GetInt32(), first.GetProperty("existing").GetInt32()));

        using MultipartFormDataContent secondContent = Upload(AbnCsv, "ABN_2025.csv");
        JsonElement second = await ReadAsync(await client.PostAsync("/api/import/balances/upload", secondContent));
        Assert.Equal((0, 2), (second.GetProperty("new").GetInt32(), second.GetProperty("existing").GetInt32()));

        JsonElement checkpoints = (await ReadAsync(await client.GetAsync($"/api/accounts/{accountId}/balances"))).GetProperty("checkpoints");
        Assert.Equal(new[] { 950.00m, 1450.00m }, checkpoints.EnumerateArray().Select(c => c.GetProperty("amount").GetDecimal()));
        Assert.All(checkpoints.EnumerateArray(), c => Assert.Equal("Csv", c.GetProperty("origin").GetString()));
        Assert.Empty(factory.Services.GetRequiredService<ITransactionRepository>().GetAll());
    }

    [Fact]
    public async Task BalancesOnlyImport_AnswersBadRequest_ForAFileWithoutABalanceColumnOrAnEmptyFile()
    {
        using ApiWebApplicationFactory factory = new();
        HttpClient client = factory.CreateClient();

        using MultipartFormDataContent other = Upload("Fecha,Hora,Producto\n1,2,3\n", "other.csv");
        HttpResponseMessage unsupported = await client.PostAsync("/api/import/balances/preview", other);
        Assert.Equal(HttpStatusCode.BadRequest, unsupported.StatusCode);
        Assert.Contains("ABN AMRO, Revolut, Degiro", (await ReadAsync(unsupported)).GetProperty("error").GetString());

        using MultipartFormDataContent empty = Upload(string.Empty, "ABN_2025.csv");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync("/api/import/balances/upload", empty)).StatusCode);
    }

    [Fact]
    public async Task BrokerageAccount_KeepsTheCashPerCurrency_FromADegiroFileAndByHand_WithoutReconciliation()
    {
        using ApiWebApplicationFactory factory = new();
        HttpClient client = factory.CreateClient();
        Guid broker = await CreateAccountAsync(client, "Brokerage", "Account*.csv");
        string[] rows =
        {
            "Fecha,Hora,Fecha valor,Producto,ISIN,Descripción,Tipo,Variación,,Saldo,,ID Orden",
            "03-02-2025,10:15,03-02-2025,,,Ingreso,,EUR,\"100,00\",EUR,\"1.234,56\",",
            "03-02-2025,09:00,03-02-2025,FICT CORP,US0000000001,Dividendo,,USD,\"5,00\",USD,\"210,50\",",
        };
        string degiro = string.Join("\n", rows) + "\n";

        using MultipartFormDataContent previewContent = Upload(degiro, "Account.csv");
        JsonElement previewBody = await ReadAsync(await client.PostAsync("/api/import/balances/preview", previewContent));
        Assert.Equal(("Ready", 2), (previewBody.GetProperty("status").GetString(), previewBody.GetProperty("new").GetInt32()));

        using MultipartFormDataContent uploadContent = Upload(degiro, "Account.csv");
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync("/api/import/balances/upload", uploadContent)).StatusCode);
        using MultipartFormDataContent againContent = Upload(degiro, "Account.csv");
        JsonElement second = await ReadAsync(await client.PostAsync("/api/import/balances/upload", againContent));
        Assert.Equal((0, 2), (second.GetProperty("new").GetInt32(), second.GetProperty("existing").GetInt32()));

        HttpResponseMessage manual = await client.PostAsJsonAsync($"/api/accounts/{broker}/balances", new { date = "2025-02-03", amount = 55m, currency = "CHF" });
        Assert.Equal(HttpStatusCode.Created, manual.StatusCode);

        JsonElement balances = await ReadAsync(await client.GetAsync($"/api/accounts/{broker}/balances"));
        Assert.Equal(new[] { "CHF", "EUR", "USD" }, balances.GetProperty("balances").EnumerateArray().Select(b => b.GetProperty("currency").GetString()));
        Assert.All(balances.GetProperty("balances").EnumerateArray(), b => Assert.Equal(JsonValueKind.Null, b.GetProperty("calculatedAmount").ValueKind));
        Assert.All(balances.GetProperty("checkpoints").EnumerateArray(), c => Assert.Equal(JsonValueKind.Null, c.GetProperty("matches").ValueKind));
        Assert.Empty(await MismatchesAsync(client));
    }

    [Fact]
    public async Task NormalImportPreview_ReportsTheCheckpointsItWouldStore()
    {
        using ApiWebApplicationFactory factory = new();
        HttpClient client = factory.CreateClient();
        await CreateAccountAsync(client);

        using MultipartFormDataContent content = Upload(AbnCsv, "ABN_2025.csv");
        JsonElement preview = await ReadAsync(await client.PostAsync("/api/import/upload/preview", content));

        JsonElement balance = Assert.Single(preview.GetProperty("balances").EnumerateArray());
        Assert.Equal(("Ready", 2), (balance.GetProperty("status").GetString(), balance.GetProperty("new").GetInt32()));
        Assert.Empty(factory.Services.GetRequiredService<ITransactionRepository>().GetAll());
    }

    [Fact]
    public async Task NormalImport_StoresTheTransactionsAndTheCheckpoints_AndDataQualityWarnsWhenTheyDoNotAddUp()
    {
        using ApiWebApplicationFactory factory = new();
        HttpClient client = factory.CreateClient();
        Guid accountId = await CreateAccountAsync(client);
        await client.PostAsJsonAsync($"/api/accounts/{accountId}/balances", new { date = "2025-01-01", amount = 1000m, currency = "EUR" });

        using MultipartFormDataContent content = Upload(AbnCsv, "ABN_2025.csv");
        JsonElement imported = await ReadAsync(await client.PostAsync("/api/import/upload", content));

        Assert.Equal(2, imported.GetProperty("transactions").GetArrayLength());
        Assert.Equal(2, Assert.Single(imported.GetProperty("balances").EnumerateArray()).GetProperty("new").GetInt32());

        // 1000 - 50 on 01-02 is 950, and + 500 on 01-03 is 1450: both checkpoints of the file match.
        Assert.Empty(await MismatchesAsync(client));

        await client.PostAsJsonAsync($"/api/accounts/{accountId}/balances", new { date = "2025-01-04", amount = 1m, currency = "EUR" });

        JsonElement mismatch = Assert.Single(await MismatchesAsync(client));
        Assert.Equal("BalanceCheckpoint", mismatch.GetProperty("entityType").GetString());
        Assert.Contains("real balance 1.00, calculated 1450.00, difference -1449.00", mismatch.GetProperty("message").GetString());
    }
}
