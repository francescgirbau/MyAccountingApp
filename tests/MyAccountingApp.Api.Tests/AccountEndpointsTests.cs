using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MyAccountingApp.Core.Persistence;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;
using MyAccountingApp.Domain.Interfaces;
using MyAccountingApp.Domain.ValueObjects;

namespace MyAccountingApp.Api.Tests;

public class AccountEndpointsTests
{
    private static object AccountBody(string name = "ABN AMRO corrent", string kind = "Cash", decimal ownershipPercent = 100m, DateTime? closedOn = null) => new
    {
        name,
        institution = "ABN AMRO",
        kind,
        currency = "EUR",
        ownershipPercent,
        closedOn,
    };

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response)
    {
        using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    private static async Task<Guid> CreateAccountAsync(HttpClient client, string name = "ABN AMRO corrent")
    {
        HttpResponseMessage created = await client.PostAsJsonAsync("/api/accounts", AccountBody(name));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        return (await ReadAsync(created)).GetProperty("id").GetGuid();
    }

    [Fact]
    public async Task Accounts_CreateListUpdateAndDelete_EndToEnd()
    {
        using ApiWebApplicationFactory factory = new();
        HttpClient client = factory.CreateClient();

        HttpResponseMessage created = await client.PostAsJsonAsync("/api/accounts", AccountBody(ownershipPercent: 50m));

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        JsonElement account = await ReadAsync(created);
        Guid id = account.GetProperty("id").GetGuid();
        Assert.Equal($"/api/accounts/{id}", created.Headers.Location?.ToString());
        Assert.Equal("ABN AMRO corrent", account.GetProperty("name").GetString());
        Assert.Equal("Cash", account.GetProperty("kind").GetString());
        Assert.Equal(50m, account.GetProperty("ownershipPercent").GetDecimal());

        JsonElement list = await ReadAsync(await client.GetAsync("/api/accounts"));
        Assert.Equal(id, Assert.Single(list.EnumerateArray()).GetProperty("id").GetGuid());

        HttpResponseMessage updated = await client.PutAsJsonAsync($"/api/accounts/{id}", AccountBody("ABN AMRO", closedOn: new DateTime(2026, 12, 6)));
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        JsonElement closed = await ReadAsync(updated);
        Assert.Equal("ABN AMRO", closed.GetProperty("name").GetString());
        Assert.Equal(new DateTime(2026, 12, 6), closed.GetProperty("closedOn").GetDateTime());

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/accounts/{id}")).StatusCode);
        Assert.Empty((await ReadAsync(await client.GetAsync("/api/accounts"))).EnumerateArray());
    }

    [Fact]
    public async Task Accounts_AnswerBadRequest_ForInvalidFields_AndNotFound_ForUnknownIds()
    {
        using ApiWebApplicationFactory factory = new();
        HttpClient client = factory.CreateClient();
        Guid id = await CreateAccountAsync(client);

        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/accounts", AccountBody(name: " "))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/accounts", AccountBody(kind: "Savings"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/accounts", AccountBody(ownershipPercent: 0m))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync($"/api/accounts/{id}", AccountBody(ownershipPercent: 101m))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsJsonAsync($"/api/accounts/{Guid.NewGuid()}", AccountBody())).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync($"/api/accounts/{Guid.NewGuid()}")).StatusCode);
        Assert.Single((await ReadAsync(await client.GetAsync("/api/accounts"))).EnumerateArray());
    }

    [Fact]
    public async Task Rules_CreateListUpdateAndDelete_EndToEnd()
    {
        using ApiWebApplicationFactory factory = new();
        HttpClient client = factory.CreateClient();
        Guid accountId = await CreateAccountAsync(client);

        HttpResponseMessage created = await client.PostAsJsonAsync("/api/accounts/rules", new { pattern = "ABN_*.csv", accountId });

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Guid ruleId = (await ReadAsync(created)).GetProperty("id").GetGuid();
        JsonElement rules = await ReadAsync(await client.GetAsync("/api/accounts/rules"));
        JsonElement rule = Assert.Single(rules.EnumerateArray());
        Assert.Equal("ABN_*.csv", rule.GetProperty("pattern").GetString());
        Assert.Equal(accountId, rule.GetProperty("accountId").GetGuid());

        HttpResponseMessage updated = await client.PutAsJsonAsync($"/api/accounts/rules/{ruleId}", new { pattern = "ABN*.csv", accountId });
        Assert.Equal("ABN*.csv", (await ReadAsync(updated)).GetProperty("pattern").GetString());

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/accounts/rules/{ruleId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync($"/api/accounts/rules/{ruleId}")).StatusCode);
        Assert.Empty((await ReadAsync(await client.GetAsync("/api/accounts/rules"))).EnumerateArray());
    }

    [Fact]
    public async Task Rules_Reorder_PutsTheRulesInTheGivenOrder_AndRefusesAListThatIsNotEveryRuleOnce()
    {
        using ApiWebApplicationFactory factory = new();
        HttpClient client = factory.CreateClient();
        Guid accountId = await CreateAccountAsync(client);
        Guid first = (await ReadAsync(await client.PostAsJsonAsync("/api/accounts/rules", new { pattern = "A*", accountId }))).GetProperty("id").GetGuid();
        Guid second = (await ReadAsync(await client.PostAsJsonAsync("/api/accounts/rules", new { pattern = "B*", accountId }))).GetProperty("id").GetGuid();

        HttpResponseMessage reordered = await client.PutAsJsonAsync("/api/accounts/rules/order", new { ruleIds = new[] { second, first } });

        Assert.Equal(HttpStatusCode.OK, reordered.StatusCode);
        Assert.Equal(new[] { second, first }, (await ReadAsync(reordered)).EnumerateArray().Select(r => r.GetProperty("id").GetGuid()));
        Assert.Equal(new[] { second, first }, (await ReadAsync(await client.GetAsync("/api/accounts/rules"))).EnumerateArray().Select(r => r.GetProperty("id").GetGuid()));
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync("/api/accounts/rules/order", new { ruleIds = new[] { first } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync("/api/accounts/rules/order", new { ruleIds = new[] { first, Guid.NewGuid() } })).StatusCode);
        Assert.Equal(new[] { second, first }, (await ReadAsync(await client.GetAsync("/api/accounts/rules"))).EnumerateArray().Select(r => r.GetProperty("id").GetGuid()));
    }

    [Fact]
    public async Task Rules_AnswerBadRequest_ForAnEmptyPatternOrAnUnknownAccount_AndNotFound_ForUnknownRules()
    {
        using ApiWebApplicationFactory factory = new();
        HttpClient client = factory.CreateClient();
        Guid accountId = await CreateAccountAsync(client);

        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/accounts/rules", new { pattern = string.Empty, accountId })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/accounts/rules", new { pattern = "A*", accountId = Guid.NewGuid() })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsJsonAsync($"/api/accounts/rules/{Guid.NewGuid()}", new { pattern = "A*", accountId })).StatusCode);
        Assert.Empty((await ReadAsync(await client.GetAsync("/api/accounts/rules"))).EnumerateArray());
    }

    [Fact]
    public async Task DeleteAccount_Answers409Explaining_WhenARuleStillPointsToIt()
    {
        using ApiWebApplicationFactory factory = new();
        HttpClient client = factory.CreateClient();
        Guid accountId = await CreateAccountAsync(client);
        await client.PostAsJsonAsync("/api/accounts/rules", new { pattern = "ABN_*.csv", accountId });

        HttpResponseMessage response = await client.DeleteAsync($"/api/accounts/{accountId}");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        string message = (await ReadAsync(response)).GetProperty("message").GetString() ?? string.Empty;
        Assert.Contains("1 rule(s)", message);
        Assert.Single((await ReadAsync(await client.GetAsync("/api/accounts"))).EnumerateArray());
    }

    [Fact]
    public async Task UnassignedSources_ListsTheSourcesNoRuleCovers_WithCountAndDates()
    {
        using ApiWebApplicationFactory factory = new();
        ITransactionRepository transactions = factory.Services.GetRequiredService<ITransactionRepository>();
        transactions.AddOrUpdate(Tx("ABN_2024.csv", new DateTime(2024, 1, 10)));
        transactions.AddOrUpdate(Tx("Account (1).csv", new DateTime(2024, 5, 1)));
        transactions.AddOrUpdate(Tx("Account (1).csv", new DateTime(2024, 2, 1)));
        HttpClient client = factory.CreateClient();
        Guid accountId = await CreateAccountAsync(client);
        await client.PostAsJsonAsync("/api/accounts/rules", new { pattern = "ABN_*.csv", accountId });

        HttpResponseMessage response = await client.GetAsync("/api/accounts/unassigned-sources");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JsonElement source = Assert.Single((await ReadAsync(response)).EnumerateArray());
        Assert.Equal("Account (1).csv", source.GetProperty("source").GetString());
        Assert.Equal(2, source.GetProperty("rowCount").GetInt32());
        Assert.Equal(new DateTime(2024, 2, 1), source.GetProperty("firstDate").GetDateTime());
        Assert.Equal(new DateTime(2024, 5, 1), source.GetProperty("lastDate").GetDateTime());
    }

    [Fact]
    public async Task Transactions_CarryTheNameOfTheirAccount_AndNothingElseChanges()
    {
        using ApiWebApplicationFactory factory = new();
        ITransactionRepository transactions = factory.Services.GetRequiredService<ITransactionRepository>();
        transactions.AddOrUpdate(Tx("ABN_2024.csv", new DateTime(2024, 1, 10)));
        transactions.AddOrUpdate(Tx("Account (1).csv", new DateTime(2024, 2, 1)));
        transactions.AddOrUpdate(Tx(null, new DateTime(2024, 3, 1)));
        HttpClient client = factory.CreateClient();
        Guid accountId = await CreateAccountAsync(client);
        await client.PostAsJsonAsync("/api/accounts/rules", new { pattern = "abn_*.csv", accountId });

        JsonElement list = await ReadAsync(await client.GetAsync("/api/transactions"));

        Dictionary<string, string?> accountBySource = list.EnumerateArray().ToDictionary(
            t => TextOf(t, "source") ?? "(none)",
            t => TextOf(t, "accountName"));
        Assert.Equal("ABN AMRO corrent", accountBySource["ABN_2024.csv"]);
        Assert.Null(accountBySource["Account (1).csv"]);
        Assert.Null(accountBySource["(none)"]);
    }

    [Fact]
    public async Task UnreadableAccountsFile_Answers503NamingIt_AndStaysUntouched()
    {
        string directory = Directory.CreateTempSubdirectory("accounts-unreadable-").FullName;
        try
        {
            string path = Path.Combine(directory, "accounts.json");
            File.WriteAllText(path, "this is not json");
            using ApiWebApplicationFactory factory = new();
            using WebApplicationFactory<Program> app = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IAccountRepository>();
                services.AddSingleton<IAccountRepository>(new JsonAccountRepository(path));
            }));
            HttpClient client = app.CreateClient();

            HttpResponseMessage[] responses =
            {
                await client.GetAsync("/api/accounts"),
                await client.GetAsync("/api/accounts/unassigned-sources"),
                await client.GetAsync("/api/transactions"),
                await client.PostAsJsonAsync("/api/accounts", AccountBody()),
            };
            foreach (HttpResponseMessage response in responses)
            {
                Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
                Assert.Equal("accounts.json", (await ReadAsync(response)).GetProperty("file").GetString());
            }

            Assert.Equal("this is not json", File.ReadAllText(path));
            Assert.Single(Directory.GetFiles(directory));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static string? TextOf(JsonElement element, string property) =>
        element.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static Transaction Tx(string? source, DateTime date) =>
        new(date, "Moviment", new Money(10m, "EUR"), TransactionCategory.INCOME, source);
}
