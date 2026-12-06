using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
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
/// The backup endpoints on real, encrypted data files: the copy of the files made before a restore.
/// </summary>
public class BackupRestoreFilesTests
{
    private const string Password = "testpassword123";

    [Fact]
    public async Task Restore_ShouldCopyTheCurrentFilesFirst_AndSayWhere()
    {
        using FileBackedFactory factory = new();
        HttpClient client = factory.CreateClient();
        await client.PostAsJsonAsync("/api/auth/setup", new { password = Password });
        await client.PostAsJsonAsync("/api/transactions", new { date = new DateTime(2024, 5, 1), description = "Abans de restaurar", amount = 12.5m, currency = "EUR", category = "EXPENSE" });
        ILoanRepository loans = factory.Services.GetRequiredService<ILoanRepository>();
        loans.Add(new Loan(Guid.NewGuid(), "Germà", LoanDirection.Lent, new Money(1500m, "EUR"), new DateTime(2023, 9, 1)));
        byte[] backup = await client.GetByteArrayAsync("/api/backup");
        string transactionsFile = Path.Combine(factory.DataDirectory, "transactions.json.enc");
        string loansFile = Path.Combine(factory.DataDirectory, "loans.json.enc");
        byte[] transactionsBefore = File.ReadAllBytes(transactionsFile);
        byte[] loansBefore = File.ReadAllBytes(loansFile);
        await client.PostAsJsonAsync("/api/transactions", new { date = new DateTime(2024, 5, 2), description = "Després de la còpia", amount = 7m, currency = "EUR", category = "EXPENSE" });
        byte[] transactionsAtRestore = File.ReadAllBytes(transactionsFile);
        Assert.NotEqual(transactionsBefore, transactionsAtRestore);

        HttpResponseMessage response = await client.PostAsync("/api/backup", new ByteArrayContent(backup));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using JsonDocument result = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        string previous = result.RootElement.GetProperty("previousCopy").GetString() ?? string.Empty;
        Assert.Matches(@"^backups/pre-restore-\d{8}-\d{6}$", previous);
        Assert.Contains(previous, result.RootElement.GetProperty("message").GetString());
        Assert.Equal(2, result.RootElement.GetProperty("version").GetInt32());
        Assert.Equal(1, result.RootElement.GetProperty("loans").GetInt32());
        string folder = Path.Combine(factory.DataDirectory, previous);
        Assert.Equal(transactionsAtRestore, File.ReadAllBytes(Path.Combine(folder, "transactions.json.enc")));
        Assert.Equal(loansBefore, File.ReadAllBytes(Path.Combine(folder, "loans.json.enc")));
        Assert.Equal("Abans de restaurar", Assert.Single(factory.Services.GetRequiredService<ITransactionRepository>().GetAll()).Description);
    }

    [Fact]
    public async Task Restore_ShouldWriteNothing_WhenTheFileIsNotABackup()
    {
        using FileBackedFactory factory = new();
        HttpClient client = factory.CreateClient();
        await client.PostAsJsonAsync("/api/auth/setup", new { password = Password });
        await client.PostAsJsonAsync("/api/transactions", new { date = new DateTime(2024, 5, 1), description = "Es queda", amount = 12.5m, currency = "EUR", category = "EXPENSE" });
        string file = Path.Combine(factory.DataDirectory, "transactions.json.enc");
        byte[] before = File.ReadAllBytes(file);
        using HttpContent damaged = new ByteArrayContent(factory.Services.GetRequiredService<IVaultService>().Encrypt("""{"version":2,"transactions":[]}"""u8.ToArray()));

        HttpResponseMessage response = await client.PostAsync("/api/backup", damaged);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("'assetTransactions' array is required in a version 2 backup", await response.Content.ReadAsStringAsync());
        Assert.Equal(before, File.ReadAllBytes(file));
        Assert.False(Directory.Exists(Path.Combine(factory.DataDirectory, "backups")));
    }

    [Fact]
    public async Task Backup_ShouldAnswer401_WhileTheVaultIsLocked_AndNeverExport()
    {
        using FileBackedFactory factory = new();
        HttpClient client = factory.CreateClient();
        await client.PostAsJsonAsync("/api/auth/setup", new { password = Password });
        await client.PostAsJsonAsync("/api/auth/lock", new { });

        HttpResponseMessage response = await client.GetAsync("/api/backup");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Null(response.Content.Headers.ContentDisposition);
    }

    private sealed class FileBackedFactory : ApiWebApplicationFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IVaultService>();
                services.AddSingleton<IVaultService>(new VaultService(this.DataDirectory));
                services.RemoveAll<ITransactionRepository>();
                services.AddSingleton<ITransactionRepository>(sp => new JsonTransactionRepository(Path.Combine(this.DataDirectory, "transactions.json"), sp.GetRequiredService<IVaultService>()));
                services.RemoveAll<IPortfolioRepository>();
                services.AddSingleton<IPortfolioRepository>(sp => new JsonPortfolioRepository(Path.Combine(this.DataDirectory, "portfolio.json"), sp.GetRequiredService<IVaultService>()));
                services.RemoveAll<IOptionTransactionRepository>();
                services.AddSingleton<IOptionTransactionRepository>(sp => new JsonOptionTransactionRepository(Path.Combine(this.DataDirectory, "options.json"), sp.GetRequiredService<IVaultService>()));
                services.RemoveAll<ILoanRepository>();
                services.AddSingleton<ILoanRepository>(sp => new JsonLoanRepository(Path.Combine(this.DataDirectory, "loans.json"), sp.GetRequiredService<IVaultService>()));
                services.RemoveAll<ILoanMovementRepository>();
                services.AddSingleton<ILoanMovementRepository>(sp => new JsonLoanMovementRepository(Path.Combine(this.DataDirectory, "loan-movements.json"), sp.GetRequiredService<IVaultService>()));
                services.RemoveAll<IAccountRepository>();
                services.AddSingleton<IAccountRepository>(sp => new JsonAccountRepository(Path.Combine(this.DataDirectory, "accounts.json"), sp.GetRequiredService<IVaultService>()));
                services.RemoveAll<IBalanceRepository>();
                services.AddSingleton<IBalanceRepository>(sp => new JsonBalanceRepository(Path.Combine(this.DataDirectory, "balances.json"), sp.GetRequiredService<IVaultService>()));
            });
        }
    }
}
