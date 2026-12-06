using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace MyAccountingApp.Api.Tests;

public class NetWorthEndpointsTests
{
    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response)
    {
        using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    private static async Task<Guid> CreateAccountAsync(HttpClient client, string name, string kind, decimal ownership = 100m)
    {
        HttpResponseMessage created = await client.PostAsJsonAsync("/api/accounts", new { name, kind, currency = "EUR", ownershipPercent = ownership });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        return (await ReadAsync(created)).GetProperty("id").GetGuid();
    }

    private static async Task AddValueAsync(HttpClient client, Guid account, string date, decimal amount)
    {
        HttpResponseMessage response = await client.PostAsJsonAsync($"/api/accounts/{account}/balances", new { date, amount, currency = "EUR" });
        Assert.True(response.IsSuccessStatusCode);
    }

    [Fact]
    public async Task NetWorth_OnAPastDay_ReadsTheAccountsThen_EndToEnd()
    {
        using ApiWebApplicationFactory factory = new();
        HttpClient client = factory.CreateClient();
        Guid flat = await CreateAccountAsync(client, "Pis", "Property", 50m);
        await AddValueAsync(client, flat, "2025-01-01", 400000m);
        await AddValueAsync(client, flat, "2026-01-01", 425000m);
        Guid mortgage = await CreateAccountAsync(client, "Hipoteca", "Liability", 50m);
        await AddValueAsync(client, mortgage, "2025-01-01", 300000m);
        Guid abn = await CreateAccountAsync(client, "ABN", "Cash");
        await AddValueAsync(client, abn, "2025-03-01", 1000m);
        await CreateAccountAsync(client, "Broker", "Brokerage");

        HttpResponseMessage response = await client.GetAsync("/api/net-worth?asOf=2025-07-01");
        JsonElement result = await ReadAsync(response);

        // 200000 + 1000 - 150000 = 51000
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(51000m, result.GetProperty("netWorthEur").GetDecimal());
        Assert.Equal(201000m, result.GetProperty("assetsEur").GetDecimal());
        Assert.Equal(150000m, result.GetProperty("liabilitiesEur").GetDecimal());
        Assert.Equal(new[] { "Cash", "Investments", "Crypto", "Property", "Liability" }, result.GetProperty("classes").EnumerateArray().Select(c => c.GetProperty("key").GetString()));
        JsonElement property = result.GetProperty("classes").EnumerateArray().Single(c => c.GetProperty("key").GetString() == "Property");
        JsonElement flatLine = property.GetProperty("lines")[0];
        Assert.Equal("Pis", flatLine.GetProperty("name").GetString());
        Assert.Equal(400000m, flatLine.GetProperty("value").GetDecimal());
        Assert.Equal(200000m, flatLine.GetProperty("ownShareEur").GetDecimal());
        Assert.Equal(200000m / 201000m, property.GetProperty("percentOfAssets").GetDecimal());
        Assert.Equal(JsonValueKind.Null, result.GetProperty("investments").ValueKind);
        JsonElement investments = result.GetProperty("classes").EnumerateArray().Single(c => c.GetProperty("key").GetString() == "Investments").GetProperty("lines")[0];
        Assert.Equal("Broker", investments.GetProperty("name").GetString());
        Assert.Equal("OnlyAvailableToday", investments.GetProperty("reason").GetString());
        Assert.Equal(45, result.GetProperty("staleAfterDays").GetInt32());
    }

    [Fact]
    public async Task NetWorth_DefaultsToToday_AndValuesTheInvestments()
    {
        using ApiWebApplicationFactory factory = new();
        HttpClient client = factory.CreateClient();
        Guid abn = await CreateAccountAsync(client, "ABN", "Cash");
        await AddValueAsync(client, abn, DateTime.Today.AddDays(-2).ToString("yyyy-MM-dd"), 250m);

        JsonElement result = await ReadAsync(await client.GetAsync("/api/net-worth"));

        Assert.Equal(DateTime.Today, result.GetProperty("asOf").GetDateTime());
        Assert.Equal(250m, result.GetProperty("netWorthEur").GetDecimal());
        Assert.Equal(0, result.GetProperty("notCountedAccountCount").GetInt32());
        Assert.Equal(0, result.GetProperty("staleAccountCount").GetInt32());
        JsonElement investments = result.GetProperty("investments");
        Assert.Equal(0, investments.GetProperty("positionsAtCost").GetInt32());
        Assert.Equal(0, investments.GetProperty("positionsWithoutValue").GetInt32());
    }

    [Fact]
    public async Task NetWorth_ListsABrokerageAccountWithoutPositionsAtZero_AndItsValueIsFromThePositions()
    {
        using ApiWebApplicationFactory factory = new();
        HttpClient client = factory.CreateClient();
        Guid broker = await CreateAccountAsync(client, "Broker", "Brokerage");

        JsonElement result = await ReadAsync(await client.GetAsync("/api/net-worth"));
        JsonElement line = result.GetProperty("classes").EnumerateArray().Single(c => c.GetProperty("key").GetString() == "Investments").GetProperty("lines").EnumerateArray().Single();
        JsonElement value = await ReadAsync(await client.GetAsync($"/api/accounts/{broker}/value"));

        Assert.Equal("Broker", line.GetProperty("name").GetString());
        Assert.Equal(0m, line.GetProperty("ownShareEur").GetDecimal());
        Assert.Empty(line.GetProperty("positions").EnumerateArray());
        Assert.Equal(0, line.GetProperty("openOptionCount").GetInt32());
        Assert.Equal("positions", value.GetProperty("source").GetString());
        Assert.Equal("EUR", value.GetProperty("currency").GetString());
        Assert.Equal(0m, value.GetProperty("valueEur").GetDecimal());
        Assert.Empty(value.GetProperty("positions").EnumerateArray());
    }
}
