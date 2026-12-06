using Microsoft.Extensions.Logging.Abstractions;
using MyAccountingApp.Application.Interfaces;
using MyAccountingApp.Application.Services;
using MyAccountingApp.Core.Persistence;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;
using MyAccountingApp.Domain.Interfaces;
using MyAccountingApp.Domain.ValueObjects;
using MyAccountingApp.TestUtilities.Fakes;
using MyAccountingApp.TestUtilities.ObjectMothers;

namespace MyAccountingApp.Application.Tests.Services;

/// <summary>
/// An import merges the parsed rows into each file: rows written by others while it runs stay.
/// </summary>
public sealed class ImportServiceConcurrencyTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("import-concurrency-").FullName;
    private readonly string _importDirectory;
    private readonly InterleavingVaultService _vault = new();
    private readonly StubBroker _broker = new();

    public ImportServiceConcurrencyTests()
    {
        this._importDirectory = Directory.CreateDirectory(Path.Combine(this._directory, "import")).FullName;
        File.WriteAllText(Path.Combine(this._importDirectory, "statement.csv"), "dummy");
    }

    private string FilePath => Path.Combine(this._directory, "data.json");

    public void Dispose()
    {
        Directory.Delete(this._directory, recursive: true);
    }

    [Fact]
    public async Task Import_KeepsATransactionAddedWhileItRuns()
    {
        // Arrange
        CompositeTransactionRepository repo = new(this.FilePath, this._vault);
        repo.AddOrUpdate(TransactionObjectMother.ValidIncome());
        this._broker.Transactions.Add(new Transaction(new DateTime(2026, 3, 1), "Imported", new Money(10m, "EUR"), TransactionCategory.INCOME));
        this._vault.Interleaving.RunDuringNextRead(() => repo.AddOrUpdate(TransactionObjectMother.ValidIncome()));

        // Act
        await this.Import(transactions: repo);
        await this._vault.Interleaving.Competing;

        // Assert
        Assert.Equal(3, new CompositeTransactionRepository(this.FilePath, this._vault).GetAll().Count());
    }

    [Fact]
    public async Task Import_KeepsALotAddedWhileItRuns()
    {
        // Arrange
        CompositePortfolioRepository repo = new(this.FilePath, this._vault);
        repo.AddOrUpdate(AssetTransactionObjectMother.CreateBuy("SEED"));
        this._broker.Assets.Add(AssetTransactionObjectMother.CreateBuy("IMPORTED"));
        this._vault.Interleaving.RunDuringNextRead(() => repo.AddOrUpdate(AssetTransactionObjectMother.CreateBuy("MANUAL")));

        // Act
        await this.Import(portfolio: repo);
        await this._vault.Interleaving.Competing;

        // Assert
        Assert.Equal(
            new[] { "IMPORTED", "MANUAL", "SEED" },
            new CompositePortfolioRepository(this.FilePath, this._vault).GetAllTransactions().Select(t => t.Symbol).Order());
    }

    [Fact]
    public async Task Import_KeepsAnOptionAddedWhileItRuns()
    {
        // Arrange
        JsonOptionTransactionRepository repo = new(this.FilePath, this._vault);
        repo.Add(CreateOption("SEED"));
        this._broker.Options.Add(CreateOption("IMPORTED"));
        this._vault.Interleaving.RunDuringNextRead(() => repo.Add(CreateOption("MANUAL")));

        // Act
        await this.Import(options: repo);
        await this._vault.Interleaving.Competing;

        // Assert
        Assert.Equal(new[] { "IMPORTED", "MANUAL", "SEED" }, repo.GetAll().Select(t => t.Symbol).Order());
    }

    [Fact]
    public async Task Import_SkipsALotStoredWhileTheFileWasBeingParsed()
    {
        // Arrange
        CompositePortfolioRepository repo = new(this.FilePath);
        AssetTransaction parsed = AssetTransactionObjectMother.CreateBuy("IMPORTED");
        this._broker.Assets.Add(parsed);
        this._broker.WhileParsing = () => repo.AddOrUpdate(CopyWithNewId(parsed));

        // Act
        ImportResult result = await this.Import(portfolio: repo);

        // Assert
        Assert.Single(repo.GetAllTransactions());
        Assert.Empty(result.AssetTransactions);
        Assert.Equal(1, result.SkippedAssetTransactions);
    }

    [Fact]
    public async Task Import_SkipsACashRowStoredWhileTheFileWasBeingParsed()
    {
        // Arrange
        CompositeTransactionRepository repo = new(this.FilePath);
        this._broker.Transactions.Add(new Transaction(new DateTime(2026, 3, 1), "Imported", new Money(10m, "EUR"), TransactionCategory.INCOME));
        this._broker.WhileParsing = () => repo.AddOrUpdate(new Transaction(new DateTime(2026, 3, 1), "Imported", new Money(10m, "EUR"), TransactionCategory.INCOME, "statement.csv"));

        // Act
        ImportResult result = await this.Import(transactions: repo);

        // Assert
        Assert.Single(repo.GetAll());
        Assert.Empty(result.Transactions);
        ImportFileCount file = Assert.Single(result.Files);
        Assert.Equal(0, file.New);
        Assert.Equal(1, file.Existing);
    }

    private static AssetTransaction CopyWithNewId(AssetTransaction source)
    {
        Transaction transaction = new(source.Transaction.Date, source.Transaction.Description, source.Transaction.Money, source.Transaction.Category);
        return new AssetTransaction(transaction, source.Symbol, source.Quantity, source.Type);
    }

    private static OptionTransaction CreateOption(string symbol)
    {
        return new OptionTransaction(TransactionObjectMother.ValidExpense(), symbol, "US0000000000", 1m, AssetTransactionType.Buy);
    }

    private Task<ImportResult> Import(
        ITransactionRepository? transactions = null,
        IPortfolioRepository? portfolio = null,
        IOptionTransactionRepository? options = null)
    {
        ImportService service = new(
            this._broker,
            transactions ?? new InMemoryTransactionRepository(),
            portfolio ?? new InMemoryPortfolioRepository(),
            options ?? new FakeOptionRepository(),
            new TransactionValidator(),
            NullLogger<ImportService>.Instance);

        return service.ImportFromFoldersAsync(new[] { this._importDirectory });
    }

    private sealed class StubBroker : IBrokerImportService
    {
        public List<Transaction> Transactions { get; } = new();

        public List<AssetTransaction> Assets { get; } = new();

        public List<OptionTransaction> Options { get; } = new();

        public Action? WhileParsing { get; set; }

        public Task<(IEnumerable<Transaction>, IEnumerable<AssetTransaction>, IEnumerable<OptionTransaction>)> ParseAllAsync(
            string filePath, CancellationToken cancellationToken = default)
        {
            this.WhileParsing?.Invoke();
            return Task.FromResult<(IEnumerable<Transaction>, IEnumerable<AssetTransaction>, IEnumerable<OptionTransaction>)>(
                (this.Transactions, this.Assets, this.Options));
        }

        public Task<IEnumerable<AssetTransaction>> ParseCorporateActionsAsync(
            string filePath, CancellationToken cancellationToken = default)
        {
            return Task.FromResult<IEnumerable<AssetTransaction>>(this.Assets);
        }
    }
}
