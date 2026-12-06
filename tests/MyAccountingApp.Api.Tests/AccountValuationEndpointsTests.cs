using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using MyAccountingApp.Application.Options;
using MyAccountingApp.Domain.Enums;

namespace MyAccountingApp.Api.Tests;

public class AccountValuationEndpointsTests
{
    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response)
    {
        using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    private static async Task<Guid> CreateAccountAsync(HttpClient client, string name, string kind, decimal ownership = 100m, Guid? loanId = null)
    {
        HttpResponseMessage created = await client.PostAsJsonAsync("/api/accounts", new { name, kind, currency = "EUR", ownershipPercent = ownership, loanId });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        return (await ReadAsync(created)).GetProperty("id").GetGuid();
    }

    private static async Task<Guid> CreateLoanAsync(HttpClient client, string direction = "Borrowed")
    {
        HttpResponseMessage created = await client.PostAsJsonAsync("/api/loans", new { startDate = new DateTime(2020, 1, 1), counterparty = "Pare", amount = 30000m, currency = "EUR", direction });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        return (await ReadAsync(created)).GetProperty("loanId").GetGuid();
    }

    [Fact]
    public async Task Value_OfAProperty_FollowsTheEntriesAndTheOwnership_EndToEnd()
    {
        using ApiWebApplicationFactory factory = new();
        HttpClient client = factory.CreateClient();
        Guid flat = await CreateAccountAsync(client, "Pis", "Property", 50m);
        await client.PostAsJsonAsync($"/api/accounts/{flat}/balances", new { date = "2025-01-01", amount = 400000m, currency = "EUR", note = "WOZ 2025" });
        await client.PostAsJsonAsync($"/api/accounts/{flat}/balances", new { date = "2026-01-01", amount = 425000m, currency = "EUR", note = "WOZ 2026" });

        JsonElement mid2025 = await ReadAsync(await client.GetAsync($"/api/accounts/{flat}/value?asOf=2025-07-01"));
        JsonElement before = await ReadAsync(await client.GetAsync($"/api/accounts/{flat}/value?asOf=2024-12-31"));
        JsonElement values = await ReadAsync(await client.GetAsync($"/api/accounts/{flat}/values"));

        Assert.Equal(400000m, mid2025.GetProperty("value").GetDecimal());
        Assert.Equal(200000m, mid2025.GetProperty("ownShare").GetDecimal());
        Assert.Equal("checkpoint", mid2025.GetProperty("source").GetString());
        Assert.Equal(1, mid2025.GetProperty("sign").GetInt32());
        Assert.Equal("none", before.GetProperty("source").GetString());
        Assert.Equal(JsonValueKind.Null, before.GetProperty("value").ValueKind);
        Assert.Equal(425000m, values.GetProperty("valuation").GetProperty("value").GetDecimal());
        Assert.Equal(new[] { "WOZ 2026", "WOZ 2025" }, values.GetProperty("entries").EnumerateArray().Select(e => e.GetProperty("note").GetString()));
    }

    [Fact]
    public async Task Value_OfALiabilityLinkedToALoan_IsTheOutstandingCapitalOnTheDate()
    {
        using ApiWebApplicationFactory factory = new();
        HttpClient client = factory.CreateClient();
        Guid loanId = await CreateLoanAsync(client);
        await client.PostAsJsonAsync($"/api/loans/{loanId}/repayments", new { date = new DateTime(2021, 6, 30), amount = 5000m });
        Guid father = await CreateAccountAsync(client, "Préstec del pare", "Liability", loanId: loanId);

        JsonElement in2021 = await ReadAsync(await client.GetAsync($"/api/accounts/{father}/value?asOf=2021-06-29"));
        JsonElement after = await ReadAsync(await client.GetAsync($"/api/accounts/{father}/value?asOf=2021-06-30"));
        JsonElement values = await ReadAsync(await client.GetAsync($"/api/accounts/{father}/values"));

        Assert.Equal(30000m, in2021.GetProperty("value").GetDecimal());
        Assert.Equal(25000m, after.GetProperty("value").GetDecimal());
        Assert.Equal("loan", after.GetProperty("source").GetString());
        Assert.Equal(-1, after.GetProperty("sign").GetInt32());
        Assert.Equal(loanId, values.GetProperty("loanId").GetGuid());
        Assert.Equal("Pare", values.GetProperty("loanName").GetString());
        Assert.Empty(values.GetProperty("entries").EnumerateArray());
    }

    [Fact]
    public async Task Balances_RefuseAManualValue_ForALiabilityLinkedToALoan()
    {
        using ApiWebApplicationFactory factory = new();
        HttpClient client = factory.CreateClient();
        Guid father = await CreateAccountAsync(client, "Préstec del pare", "Liability", loanId: await CreateLoanAsync(client));

        HttpResponseMessage response = await client.PostAsJsonAsync($"/api/accounts/{father}/balances", new { date = "2026-01-01", amount = 1m, currency = "EUR" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Accounts_RoundTripTheLoan_AndRefuseALoanThatCannotBeLinked()
    {
        using ApiWebApplicationFactory factory = new();
        HttpClient client = factory.CreateClient();
        Guid loanId = await CreateLoanAsync(client);
        Guid lent = await CreateLoanAsync(client, "Lent");
        Guid father = await CreateAccountAsync(client, "Préstec del pare", "Liability", loanId: loanId);

        JsonElement listed = (await ReadAsync(await client.GetAsync("/api/accounts"))).EnumerateArray().Single();
        HttpResponseMessage unknownLoan = await client.PostAsJsonAsync("/api/accounts", new { name = "X", kind = "Liability", currency = "EUR", loanId = Guid.NewGuid() });
        HttpResponseMessage lentLoan = await client.PostAsJsonAsync("/api/accounts", new { name = "Y", kind = "Liability", currency = "EUR", loanId = lent });
        HttpResponseMessage onAProperty = await client.PutAsJsonAsync($"/api/accounts/{father}", new { name = "Pis", kind = "Property", currency = "EUR", loanId });

        Assert.Equal(loanId, listed.GetProperty("loanId").GetGuid());
        Assert.Equal(HttpStatusCode.BadRequest, unknownLoan.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, lentLoan.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, onAProperty.StatusCode);
    }

    [Fact]
    public async Task Value_IsNotFound_ForAnUnknownAccount_AndValuesAreRefused_ForACashAccount()
    {
        using ApiWebApplicationFactory factory = new();
        HttpClient client = factory.CreateClient();
        Guid cash = await CreateAccountAsync(client, "ABN AMRO", "Cash");

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/accounts/{Guid.NewGuid()}/value")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/accounts/{Guid.NewGuid()}/values")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"/api/accounts/{cash}/values")).StatusCode);
        Assert.Equal("none", (await ReadAsync(await client.GetAsync($"/api/accounts/{cash}/value"))).GetProperty("source").GetString());
    }

    [Fact]
    public async Task Value_InEur_OfAnEurAccount_IsTheSameValue()
    {
        using ApiWebApplicationFactory factory = new();
        HttpClient client = factory.CreateClient();
        Guid flat = await CreateAccountAsync(client, "Pis", "Property", 50m);
        await client.PostAsJsonAsync($"/api/accounts/{flat}/balances", new { date = "2026-01-01", amount = 425000m, currency = "EUR" });

        JsonElement value = await ReadAsync(await client.GetAsync($"/api/accounts/{flat}/value?asOf=2026-06-01"));

        Assert.Equal(425000m, value.GetProperty("valueEur").GetDecimal());
        Assert.Equal(212500m, value.GetProperty("ownShareEur").GetDecimal());
        Assert.Equal(JsonValueKind.Null, value.GetProperty("eurReason").ValueKind);
    }

    [Fact]
    public async Task Crypto_KeepsQuantitiesWithADate_AndSaysWhyThereIsNoEurValueWithoutARate()
    {
        using ApiWebApplicationFactory factory = new();
        HttpClient client = factory.CreateClient();
        HttpResponseMessage created = await client.PostAsJsonAsync("/api/accounts", new { name = "Ledger", kind = "Crypto", currency = "BTC", ownershipPercent = 100m });
        Guid ledger = (await ReadAsync(created)).GetProperty("id").GetGuid();
        HttpResponseMessage first = await client.PostAsJsonAsync($"/api/accounts/{ledger}/balances", new { date = "2025-01-01", amount = 0.5m, currency = "BTC", note = "Ledger" });
        HttpResponseMessage second = await client.PostAsJsonAsync($"/api/accounts/{ledger}/balances", new { date = "2026-01-01", amount = 0.75m, currency = "BTC" });
        HttpResponseMessage wrongCoin = await client.PostAsJsonAsync($"/api/accounts/{ledger}/balances", new { date = "2026-02-01", amount = 1m, currency = "EUR" });

        JsonElement mid2025 = await ReadAsync(await client.GetAsync($"/api/accounts/{ledger}/value?asOf=2025-07-01"));
        JsonElement values = await ReadAsync(await client.GetAsync($"/api/accounts/{ledger}/values"));

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, wrongCoin.StatusCode);
        Assert.Equal(("BTC", 0.5m, "checkpoint"), (mid2025.GetProperty("currency").GetString(), mid2025.GetProperty("value").GetDecimal(), mid2025.GetProperty("source").GetString()));

        // The fake rate service of the host has no BTC quote: no value in EUR and the reason, never a 0.
        Assert.Equal(JsonValueKind.Null, mid2025.GetProperty("valueEur").ValueKind);
        Assert.Equal("NoFxRate", mid2025.GetProperty("eurReason").GetString());
        Assert.Equal(0.75m, values.GetProperty("valuation").GetProperty("value").GetDecimal());
        Assert.Equal(new[] { 0.75m, 0.5m }, values.GetProperty("entries").EnumerateArray().Select(e => e.GetProperty("amount").GetDecimal()));
    }

    [Fact]
    public void CurrencyApiConfiguration_OfAnOldAppsettings_StillResolvesBtc_AndTheNewListAddsAda()
    {
        IConfiguration old = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["CurrencyApi:CoinGeckoCoinId"] = "bitcoin" })
            .Build();
        IConfiguration current = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["CurrencyApi:CoinGeckoCoinId"] = "bitcoin",
                ["CurrencyApi:CoinGeckoCoins:BTC"] = "bitcoin",
                ["CurrencyApi:CoinGeckoCoins:ADA"] = "cardano",
            })
            .Build();

        CurrencyApiOptions oldOptions = old.GetSection("CurrencyApi").Get<CurrencyApiOptions>() ?? new CurrencyApiOptions();
        CurrencyApiOptions currentOptions = current.GetSection("CurrencyApi").Get<CurrencyApiOptions>() ?? new CurrencyApiOptions();
        IReadOnlyDictionary<Currencies, string> oldCoins = oldOptions.ResolveCoinGeckoCoins();
        IReadOnlyDictionary<Currencies, string> currentCoins = currentOptions.ResolveCoinGeckoCoins();

        Assert.Equal(new[] { Currencies.BTC }, oldCoins.Keys);
        Assert.Equal(("bitcoin", "cardano"), (currentCoins[Currencies.BTC], currentCoins[Currencies.ADA]));
    }
}
