using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MyAccountingApp.Core.Persistence;
using MyAccountingApp.Core.Vault;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;
using MyAccountingApp.Domain.Interfaces;
using MyAccountingApp.Domain.ValueObjects;

namespace MyAccountingApp.Api.Tests;

/// <summary>
/// A data file that cannot be read becomes a 503 naming it, and no request modifies it or leaves a
/// change that spans several files half done.
/// </summary>
public class UnreadableDataFileEndpointsTests : IDisposable
{
    private const string Damaged = "this is not json";
    private const string VaultPassword = "unreadable-file-test-password";

    private readonly string _directory = Directory.CreateTempSubdirectory("unreadable-").FullName;

    public void Dispose()
    {
        Directory.Delete(this._directory, recursive: true);
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task UnreadableTransactions_Answer503NamingTheFile_AndStayUntouched()
    {
        string path = this.Damage("transactions.json");
        using ApiWebApplicationFactory factory = new();
        using WebApplicationFactory<Program> app = Replace<ITransactionRepository>(factory, new CompositeTransactionRepository(path));
        HttpClient client = app.CreateClient();

        await AssertUnreadable(await client.GetAsync("/api/transactions"), "transactions.json");
        await AssertUnreadable(
            await client.PostAsJsonAsync("/api/transactions", new { date = new DateTime(2024, 1, 1), description = "Nova", amount = 5m, currency = "EUR", category = "EXPENSE" }),
            "transactions.json");

        Assert.Equal(Damaged, File.ReadAllText(path));
        Assert.Single(Directory.GetFiles(this._directory));
    }

    [Fact]
    public async Task UnreadableLoans_Answer503_AndNoLoanOperationModifiesEitherFile()
    {
        string loansPath = this.Damage("loans.json");
        string movementsPath = Path.Combine(this._directory, "loan-movements.json");
        JsonLoanMovementRepository movements = new(movementsPath);
        Transaction transaction = new(new DateTime(2024, 1, 1), "Moviment", new Money(10m, "EUR"), TransactionCategory.LOAN_IN);
        Guid loanId = Guid.NewGuid();
        movements.Add(new LoanMovement(Guid.NewGuid(), loanId, transaction, LoanMovementType.Disbursement));
        string storedMovements = File.ReadAllText(movementsPath);
        using ApiWebApplicationFactory factory = new();
        using WebApplicationFactory<Program> app = Replace<ILoanMovementRepository>(
            Replace<ILoanRepository>(factory, new JsonLoanRepository(loansPath)), movements);
        HttpClient client = app.CreateClient();

        await AssertUnreadable(await client.GetAsync("/api/loans"), "loans.json");
        await AssertUnreadable(await client.PostAsJsonAsync("/api/loans", CreateLoanBody()), "loans.json");
        await AssertUnreadable(await client.DeleteAsync($"/api/loans/{loanId}"), "loans.json");

        Assert.Equal(Damaged, File.ReadAllText(loansPath));
        Assert.Equal(storedMovements, File.ReadAllText(movementsPath));
    }

    [Fact]
    public async Task UnreadableLoanMovements_StopTheCreationOfALoan()
    {
        string movementsPath = this.Damage("loan-movements.json");
        string loansPath = Path.Combine(this._directory, "loans.json");
        using ApiWebApplicationFactory factory = new();
        using WebApplicationFactory<Program> app = Replace<ILoanMovementRepository>(
            Replace<ILoanRepository>(factory, new JsonLoanRepository(loansPath)), new JsonLoanMovementRepository(movementsPath));

        await AssertUnreadable(await app.CreateClient().PostAsJsonAsync("/api/loans", CreateLoanBody()), "loan-movements.json");

        Assert.False(File.Exists(loansPath));
        Assert.Equal(Damaged, File.ReadAllText(movementsPath));
    }

    [Fact]
    public async Task UnreadableOptions_StopRestoreAndDeletionByYear_BeforeAnyOtherFileChanges()
    {
        string path = this.Damage("options.json");
        InMemoryTransactionRepository transactions = new();
        transactions.AddOrUpdate(new Transaction(new DateTime(2024, 1, 1), "Existent", new Money(10m, "EUR"), TransactionCategory.EXPENSE));
        using ApiWebApplicationFactory factory = new();
        using WebApplicationFactory<Program> app = Replace<IOptionTransactionRepository>(
            Replace<ITransactionRepository>(factory, transactions), new JsonOptionTransactionRepository(path));
        HttpClient client = app.CreateClient();

        await AssertUnreadable(
            await client.PostAsJsonAsync("/api/backup", new { transactions = Array.Empty<object>() }),
            "options.json");
        await AssertUnreadable(await client.DeleteAsync("/api/transactions/year/2024"), "options.json");
        await AssertUnreadable(await client.PostAsync("/api/data/reset", null), "options.json");

        Assert.Equal("Existent", Assert.Single(transactions.GetAll()).Description);
        Assert.Equal(Damaged, File.ReadAllText(path));
    }

    [Fact]
    public async Task UnreadableBalances_Answer503_AndStopAnImportBeforeAnyTransactionIsWritten()
    {
        string path = this.Damage("balances.json");
        InMemoryTransactionRepository transactions = new();
        using ApiWebApplicationFactory factory = new();
        using WebApplicationFactory<Program> app = Replace<IBalanceRepository>(
            Replace<ITransactionRepository>(factory, transactions), new JsonBalanceRepository(path));
        HttpClient client = app.CreateClient();
        Guid accountId = (await (await client.PostAsJsonAsync("/api/accounts", new { name = "ABN", kind = "Cash", currency = "EUR" })).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        await client.PostAsJsonAsync("/api/accounts/rules", new { pattern = "ABN_*.csv", accountId });
        string csv = "accountNumber,mutationcode,transactiondate,valuedate,startsaldo,endsaldo,amount,description\nNL00,EUR,20250102,20250102,1000.00,950.00,-50.00,Shop\n";
        using MultipartFormDataContent import = new();
        import.Add(new StringContent(csv), "file", "ABN_2025.csv");
        using MultipartFormDataContent balancesOnly = new();
        balancesOnly.Add(new StringContent(csv), "file", "ABN_2025.csv");

        await AssertUnreadable(await client.GetAsync($"/api/accounts/{accountId}/balances"), "balances.json");
        await AssertUnreadable(await client.PostAsJsonAsync($"/api/accounts/{accountId}/balances", new { date = "2025-01-31", amount = 1m, currency = "EUR" }), "balances.json");
        await AssertUnreadable(await client.PostAsync("/api/import/upload", import), "balances.json");
        await AssertUnreadable(await client.PostAsync("/api/import/balances/upload", balancesOnly), "balances.json");

        Assert.Empty(transactions.GetAll());
        Assert.Equal(Damaged, File.ReadAllText(path));
    }

    [Fact]
    public async Task Unlock_WithAnUnreadableEncryptedFile_Succeeds_AndOnlyItsDataAnswers503()
    {
        VaultService vault = new(this._directory);
        vault.Initialize(VaultPassword);
        string transactionsPath = Path.Combine(this._directory, "transactions.json");
        EncryptedJsonFileStorage.WriteText(transactionsPath, Damaged, vault);
        byte[] original = File.ReadAllBytes(transactionsPath + ".enc");
        string portfolioPath = Path.Combine(this._directory, "portfolio.json");
        EncryptedJsonFileStorage.WriteText(portfolioPath, "[]", vault);
        vault.Lock();
        CompositeConversionRepository conversions = new(Path.Combine(this._directory, "conversions.json"), vault);
        CompositeTransactionRepository transactions = new(transactionsPath, vault);
        CompositePortfolioRepository portfolio = new(portfolioPath, vault);
        using ApiWebApplicationFactory factory = new();
        using WebApplicationFactory<Program> app = Replace<IVaultService>(
            Replace<IVaultSessionListener>(
                Replace<ITransactionRepository>(Replace<IPortfolioRepository>(factory, portfolio), transactions),
                new VaultSessionService(conversions, transactions, portfolio)),
            vault);
        HttpClient client = app.CreateClient();

        HttpResponseMessage unlock = await client.PostAsJsonAsync("/api/auth/unlock", new { password = VaultPassword });

        Assert.Equal(HttpStatusCode.OK, unlock.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/asset-transactions")).StatusCode);
        await AssertUnreadable(await client.GetAsync("/api/transactions"), "transactions.json.enc");
        Assert.Equal(original, File.ReadAllBytes(transactionsPath + ".enc"));
    }

    private static object CreateLoanBody() => new
    {
        startDate = new DateTime(2025, 3, 1),
        counterparty = "Berta",
        amount = 1000m,
        currency = "EUR",
        direction = "Borrowed",
        notes = "Personal loan",
    };

    private static WebApplicationFactory<Program> Replace<TService>(WebApplicationFactory<Program> factory, TService instance)
        where TService : class
    {
        return factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TService>();
            services.AddSingleton(instance);
        }));
    }

    private static async Task AssertUnreadable(HttpResponseMessage response, string fileName)
    {
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        using JsonDocument body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(fileName, body.RootElement.GetProperty("file").GetString());
        string error = body.RootElement.GetProperty("error").GetString() ?? string.Empty;
        Assert.Contains($"'{fileName}' is unreadable", error);
        Assert.Contains("has not been touched", error);
    }

    private string Damage(string fileName)
    {
        string path = Path.Combine(this._directory, fileName);
        File.WriteAllText(path, Damaged);
        return path;
    }
}
