using Microsoft.Extensions.Logging.Abstractions;
using MyAccountingApp.Application.Interfaces;
using MyAccountingApp.Application.Services;
using MyAccountingApp.Contracts;
using MyAccountingApp.Core.Imports.Common;
using MyAccountingApp.Core.Persistence;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;
using MyAccountingApp.Domain.Interfaces;
using MyAccountingApp.Domain.ValueObjects;
using MyAccountingApp.TestUtilities.Fakes;

namespace MyAccountingApp.Application.Tests.Services;

/// <summary>
/// The normal import also stores the balance checkpoints of the files that carry a balance column,
/// and its preview says how many it would store. Cash transactions are still appended on every import:
/// that is how it works today, and these tests only look at the checkpoints.
/// </summary>
public sealed class ImportServiceBalancesTests : IDisposable
{
    private const string AbnHeader = "accountNumber,mutationcode,transactiondate,valuedate,startsaldo,endsaldo,amount,description";

    private readonly string _directory = Directory.CreateTempSubdirectory("import-balances-").FullName;
    private readonly FakeAccountRepository _accounts = new();
    private readonly FakeBalanceRepository _balances = new();
    private readonly InMemoryTransactionRepository _transactions = new();
    private readonly Account _abn = new(Guid.Parse("70000000-0000-0000-0000-000000000001"), "ABN AMRO corrent", "ABN AMRO", AccountKind.Cash, "EUR");

    public ImportServiceBalancesTests()
    {
        this._accounts.Initialize(new AccountBook
        {
            Accounts = new List<Account> { this._abn },
            Rules = new List<SourceRule> { new(Guid.NewGuid(), "ABN_*.csv", this._abn.Id) },
        });
    }

    public void Dispose()
    {
        Directory.Delete(this._directory, recursive: true);
    }

    private ImportService CreateService(IBrokerImportService? broker = null)
    {
        BalanceService balances = new(this._balances, this._accounts, this._transactions, new BalanceCsvReader());
        return new ImportService(
            broker ?? new EmptyBroker(),
            this._transactions,
            new InMemoryPortfolioRepository(),
            new FakeOptionRepository(),
            new TransactionValidator(),
            NullLogger<ImportService>.Instance,
            balances);
    }

    private void WriteAbn(string name)
    {
        string[] lines =
        {
            AbnHeader,
            "NL00FICT0123456789,EUR,20250102,20250102,1000.00,950.00,-50.00,Shop",
            "NL00FICT0123456789,EUR,20250102,20250102,950.00,1450.00,500.00,Salary",
            "NL00FICT0123456789,EUR,20250103,20250103,1450.00,1400.50,-49.50,Bakery",
        };
        File.WriteAllLines(Path.Combine(this._directory, name), lines);
    }

    [Fact]
    public async Task Import_StoresTheCheckpointsOfTheFile_AndReportsThem()
    {
        this.WriteAbn("ABN_2025.csv");

        ImportResult result = await this.CreateService().ImportFromFoldersAsync(new[] { this._directory });

        BalanceImportDto balance = Assert.Single(result.Balances);
        Assert.Equal(("ABN_2025.csv", "Ready", "ABN AMRO corrent", 2, 2, 0), (balance.File, balance.Status, balance.AccountName, balance.Readings, balance.New, balance.Existing));
        Assert.Equal(new[] { 1450.00m, 1400.50m }, this._balances.GetAll().OrderBy(c => c.Date).Select(c => c.Amount));
        Assert.Empty(result.Errors);
    }

    [Fact]
    public async Task Preview_SaysHowManyCheckpointsWouldBeStored_AndStoresNone()
    {
        this.WriteAbn("ABN_2025.csv");

        ImportResult result = await this.CreateService().ImportFromFoldersAsync(new[] { this._directory }, dryRun: true);

        BalanceImportDto balance = Assert.Single(result.Balances);
        Assert.Equal(("Ready", 2, 2), (balance.Status, balance.Readings, balance.New));
        Assert.Empty(this._balances.GetAll());
    }

    [Fact]
    public async Task ImportingTheSameFileAgain_StoresNoCheckpointTwice()
    {
        this.WriteAbn("ABN_2025.csv");
        ImportService service = this.CreateService();
        await service.ImportFromFoldersAsync(new[] { this._directory });

        ImportResult second = await service.ImportFromFoldersAsync(new[] { this._directory });

        BalanceImportDto balance = Assert.Single(second.Balances);
        Assert.Equal((0, 2), (balance.New, balance.Existing));
        Assert.Equal(2, this._balances.GetAll().Count);
    }

    [Fact]
    public async Task Import_SaysSoAndStoresNothing_WhenNoRuleCoversTheFile()
    {
        this.WriteAbn("ABN_2025.csv");
        this._accounts.Initialize(new AccountBook { Accounts = new List<Account> { this._abn } });

        ImportResult result = await this.CreateService().ImportFromFoldersAsync(new[] { this._directory });

        BalanceImportDto balance = Assert.Single(result.Balances);
        Assert.Equal(("NoAccount", null, 0), (balance.Status, balance.AccountName, balance.New));
        Assert.Empty(this._balances.GetAll());
    }

    [Fact]
    public async Task Import_ReportsNoBalances_ForFilesWithoutABalanceColumn()
    {
        File.WriteAllText(Path.Combine(this._directory, "movements.csv"), "Fecha,Hora,Producto\n1,2,3");
        Transaction tx = new(Guid.NewGuid(), new DateTime(2025, 1, 2), "Test", new Money(10m, "EUR"), TransactionCategory.INCOME);

        ImportResult result = await this.CreateService(new EmptyBroker(tx)).ImportFromFoldersAsync(new[] { this._directory });

        Assert.Empty(result.Balances);
        Assert.Single(result.Transactions);
    }

    [Fact]
    public async Task Import_WritesNothing_WhenTheBalancesFileIsUnreadable()
    {
        this.WriteAbn("ABN_2025.csv");
        Transaction tx = new(Guid.NewGuid(), new DateTime(2025, 1, 2), "Test", new Money(10m, "EUR"), TransactionCategory.INCOME);
        BalanceService failing = new(new ThrowingBalanceRepository(), this._accounts, this._transactions, new BalanceCsvReader());
        ImportService service = new(new EmptyBroker(tx), this._transactions, new InMemoryPortfolioRepository(), new FakeOptionRepository(), new TransactionValidator(), NullLogger<ImportService>.Instance, failing);

        await Assert.ThrowsAsync<DataFileUnreadableException>(() => service.ImportFromFoldersAsync(new[] { this._directory }));

        // The unreadable balances file stops the import before anything is written, like every other target.
        Assert.Empty(this._transactions.GetAll());
    }

    private sealed class ThrowingBalanceRepository : IBalanceRepository
    {
        public IReadOnlyList<BalanceCheckpoint> GetAll() => throw new DataFileUnreadableException("balances.json.enc", new InvalidOperationException("damaged"));

        public void Modify(Func<List<BalanceCheckpoint>, bool> change) => this.GetAll();

        public void Initialize(IEnumerable<BalanceCheckpoint> checkpoints) => this.GetAll();
    }

    private sealed class EmptyBroker : IBrokerImportService
    {
        private readonly Transaction[] _transactions;

        public EmptyBroker(params Transaction[] transactions)
        {
            this._transactions = transactions;
        }

        public Task<(IEnumerable<Transaction> Transactions, IEnumerable<AssetTransaction> AssetTransactions, IEnumerable<OptionTransaction> OptionTransactions)> ParseAllAsync(string filePath, CancellationToken cancellationToken = default) =>
            Task.FromResult<(IEnumerable<Transaction>, IEnumerable<AssetTransaction>, IEnumerable<OptionTransaction>)>((this._transactions, Array.Empty<AssetTransaction>(), Array.Empty<OptionTransaction>()));

        public Task<IEnumerable<AssetTransaction>> ParseCorporateActionsAsync(string filePath, CancellationToken cancellationToken = default) =>
            Task.FromResult<IEnumerable<AssetTransaction>>(Array.Empty<AssetTransaction>());
    }
}
