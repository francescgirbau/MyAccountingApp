using Microsoft.Extensions.Logging;
using MyAccountingApp.Application.Interfaces;
using MyAccountingApp.Application.Services;
using MyAccountingApp.Contracts;
using MyAccountingApp.Core.Persistence;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;
using MyAccountingApp.Domain.Interfaces;
using MyAccountingApp.Domain.ValueObjects;

namespace MyAccountingApp.Application.Tests.Services;

public class ImportServiceTests
{
    [Fact]
    public async Task ImportFromFoldersAsync_WithFolderNotFound_ReturnsError()
    {
        FakeBroker broker = new();
        FakeTxRepo txRepo = new();
        FakePfRepo pfRepo = new();
        TransactionValidator validator = new();
        FakeLogger<ImportService> logger = new();
        ImportService service = new(broker, txRepo, pfRepo, new FakeOptionRepo(), validator, logger);

        ImportResult result = await service.ImportFromFoldersAsync(new[] { "/nonexistent/path" });

        Assert.Empty(result.Transactions);
        Assert.Empty(result.AssetTransactions);
        Assert.Single(result.Errors);
        Assert.Contains("not found", result.Errors[0]);
        Assert.Equal(0, result.FilesProcessed);
    }

    [Fact]
    public async Task ImportFromFoldersAsync_ProcessesTransactionFiles()
    {
        string dir = CreateTempDir();
        string file = Path.Combine(dir, "transactions.csv");
        File.WriteAllText(file, "dummy");

        Transaction tx = new(
            Guid.NewGuid(),
            new DateTime(2024, 1, 15),
            "Test",
            new Money(100, "EUR"),
            TransactionCategory.INCOME);

        FakeBroker broker = new();
        broker.Transactions = new[] { tx };
        broker.AssetTransactions = Array.Empty<AssetTransaction>();
        FakeTxRepo txRepo = new();
        FakePfRepo pfRepo = new();
        TransactionValidator validator = new();
        FakeLogger<ImportService> logger = new();
        ImportService service = new(broker, txRepo, pfRepo, new FakeOptionRepo(), validator, logger);

        ImportResult result = await service.ImportFromFoldersAsync(new[] { dir });

        Assert.Single(result.Transactions);
        Assert.Empty(result.AssetTransactions);
        Assert.Equal(1, result.FilesProcessed);
        Assert.Single(txRepo.GetAll());
    }

    [Fact]
    public async Task ImportFromFoldersAsync_ProcessesCorporateActions()
    {
        string dir = CreateTempDir("CORPORATE");
        string file = Path.Combine(dir, "corp.csv");
        File.WriteAllText(file, "dummy");

        Transaction tx = new(
            Guid.NewGuid(),
            new DateTime(2024, 1, 15),
            "Corp",
            new Money(500, "USD"),
            TransactionCategory.EXPENSE);

        AssetTransaction assetTx = new(tx, "AAPL", 10, AssetTransactionType.Buy);

        FakeBroker broker = new();
        broker.Transactions = Array.Empty<Transaction>();
        broker.AssetTransactions = new[] { assetTx };
        FakeTxRepo txRepo = new();
        FakePfRepo pfRepo = new();
        TransactionValidator validator = new();
        FakeLogger<ImportService> logger = new();
        ImportService service = new(broker, txRepo, pfRepo, new FakeOptionRepo(), validator, logger);

        ImportResult result = await service.ImportFromFoldersAsync(new[] { dir });

        Assert.Empty(result.Transactions);
        Assert.Single(result.AssetTransactions);
        Assert.Equal(1, result.FilesProcessed);
        Assert.Single(pfRepo.GetAllTransactions());
    }

    [Fact]
    public async Task ImportFromFoldersAsync_StampsSourceWithFileName()
    {
        string dir = CreateTempDir();
        string file = Path.Combine(dir, "accounts.csv");
        File.WriteAllText(file, "dummy");

        Transaction tx = new(
            Guid.NewGuid(),
            new DateTime(2024, 1, 15),
            "Test",
            new Money(100, "EUR"),
            TransactionCategory.INCOME);

        AssetTransaction assetTx = new(
            new Transaction(Guid.NewGuid(), new DateTime(2024, 1, 15), "Buy", new Money(200, "EUR"), TransactionCategory.EXPENSE),
            "AAPL",
            2,
            AssetTransactionType.Buy);

        FakeBroker broker = new();
        broker.Transactions = new[] { tx };
        broker.AssetTransactions = new[] { assetTx };
        FakeTxRepo txRepo = new();
        FakePfRepo pfRepo = new();
        TransactionValidator validator = new();
        FakeLogger<ImportService> logger = new();
        ImportService service = new(broker, txRepo, pfRepo, new FakeOptionRepo(), validator, logger);

        ImportResult result = await service.ImportFromFoldersAsync(new[] { dir });

        Assert.Equal("accounts.csv", tx.Source);
        Assert.Equal("accounts.csv", assetTx.Source);
        Assert.Equal("accounts.csv", result.Transactions[0].Source);
        Assert.Equal("accounts.csv", result.AssetTransactions[0].Source);
    }

    [Fact]
    public async Task ImportFromFoldersAsync_StampsCorporateActionsWithFileName()
    {
        string dir = CreateTempDir("CORPORATE");
        string file = Path.Combine(dir, "corporate.csv");
        File.WriteAllText(file, "dummy");

        AssetTransaction assetTx = new(
            new Transaction(Guid.NewGuid(), new DateTime(2024, 1, 15), "Corp", new Money(500, "USD"), TransactionCategory.EXPENSE),
            "AAPL",
            10,
            AssetTransactionType.Buy);

        FakeBroker broker = new();
        broker.Transactions = Array.Empty<Transaction>();
        broker.AssetTransactions = new[] { assetTx };
        FakeTxRepo txRepo = new();
        FakePfRepo pfRepo = new();
        TransactionValidator validator = new();
        FakeLogger<ImportService> logger = new();
        ImportService service = new(broker, txRepo, pfRepo, new FakeOptionRepo(), validator, logger);

        ImportResult result = await service.ImportFromFoldersAsync(new[] { dir });

        Assert.Equal("corporate.csv", assetTx.Source);
        Assert.Single(result.AssetTransactions);
    }

    [Fact]
    public async Task ImportFromFoldersAsync_StampsOptionSourceWithFileName()
    {
        string dir = CreateTempDir();
        string file = Path.Combine(dir, "U8997440_2024_2024.csv");
        File.WriteAllText(file, "dummy");

        OptionTransaction optionTx = new(
            new Transaction(Guid.NewGuid(), new DateTime(2024, 5, 22), "EC 16MAY25 10 P", new Money(300, "EUR"), TransactionCategory.DIVESTMENT),
            "EC",
            "IE0000000000",
            1m,
            AssetTransactionType.Sell);

        FakeBroker broker = new();
        broker.Transactions = Array.Empty<Transaction>();
        broker.AssetTransactions = Array.Empty<AssetTransaction>();
        broker.OptionTransactions = new[] { optionTx };
        FakeTxRepo txRepo = new();
        FakePfRepo pfRepo = new();
        TransactionValidator validator = new();
        FakeLogger<ImportService> logger = new();
        ImportService service = new(broker, txRepo, pfRepo, new FakeOptionRepo(), validator, logger);

        ImportResult result = await service.ImportFromFoldersAsync(new[] { dir });

        Assert.Equal("U8997440_2024_2024.csv", optionTx.Transaction.Source);
        Assert.Single(result.OptionTransactions);
    }

    [Fact]
    public async Task ImportFromFoldersAsync_SkipsInvalidTransactions()
    {
        string dir = CreateTempDir();
        string file = Path.Combine(dir, "bad.csv");
        File.WriteAllText(file, "dummy");

        Transaction invalidTx = new(
            Guid.NewGuid(),
            DateTime.UtcNow.AddDays(10),
            string.Empty,
            new Money(100, "EUR"),
            TransactionCategory.INCOME);

        FakeBroker broker = new();
        broker.Transactions = new[] { invalidTx };
        broker.AssetTransactions = Array.Empty<AssetTransaction>();
        FakeTxRepo txRepo = new();
        FakePfRepo pfRepo = new();
        TransactionValidator validator = new();
        FakeLogger<ImportService> logger = new();
        ImportService service = new(broker, txRepo, pfRepo, new FakeOptionRepo(), validator, logger);

        ImportResult result = await service.ImportFromFoldersAsync(new[] { dir });

        Assert.Single(result.Transactions);
        Assert.NotEmpty(result.ValidationErrors);
        Assert.Empty(txRepo.GetAll());
    }

    [Fact]
    public async Task ImportFromFoldersAsync_HandlesBrokerException()
    {
        string dir = CreateTempDir();
        string file = Path.Combine(dir, "broken.csv");
        File.WriteAllText(file, "dummy");

        FakeBroker broker = new();
        broker.ThrowOnParse = true;
        FakeTxRepo txRepo = new();
        FakePfRepo pfRepo = new();
        TransactionValidator validator = new();
        FakeLogger<ImportService> logger = new();
        ImportService service = new(broker, txRepo, pfRepo, new FakeOptionRepo(), validator, logger);

        ImportResult result = await service.ImportFromFoldersAsync(new[] { dir });

        Assert.Equal(0, result.FilesProcessed);
        Assert.Single(result.Errors);
        Assert.Contains("Error processing", result.Errors[0]);
    }

    [Fact]
    public async Task ImportFromFoldersAsync_DoesNotMatchTransferPairs()
    {
        string dir = CreateTempDir();
        string file = Path.Combine(dir, "tx.csv");
        File.WriteAllText(file, "dummy");

        Transaction expense = new(
            Guid.NewGuid(),
            new DateTime(2024, 3, 1),
            "Transferencia a FRANCESC GIRBAU IBKR",
            new Money(1000, "EUR"),
            TransactionCategory.EXPENSE);

        Transaction income = new(
            Guid.NewGuid(),
            new DateTime(2024, 3, 1),
            "Transferencia de FRANCESC a IBKR",
            new Money(1000, "EUR"),
            TransactionCategory.INCOME);

        FakeBroker broker = new();
        broker.Transactions = new[] { expense, income };
        broker.AssetTransactions = Array.Empty<AssetTransaction>();
        FakeTxRepo txRepo = new();
        FakePfRepo pfRepo = new();
        TransactionValidator validator = new();
        FakeLogger<ImportService> logger = new();
        ImportService service = new(broker, txRepo, pfRepo, new FakeOptionRepo(), validator, logger);

        ImportResult result = await service.ImportFromFoldersAsync(new[] { dir });

        var allTxs = txRepo.GetAll().ToList();
        Assert.Equal(2, allTxs.Count);
        Assert.Equal(TransactionCategory.EXPENSE, allTxs[0].Category);
        Assert.Equal(TransactionCategory.INCOME, allTxs[1].Category);
    }

    [Fact]
    public async Task ImportFromFoldersAsync_DoesNotMatchNonMatchingTransfers()
    {
        string dir = CreateTempDir();
        string file = Path.Combine(dir, "tx.csv");
        File.WriteAllText(file, "dummy");

        Transaction expense = new(
            Guid.NewGuid(),
            new DateTime(2024, 3, 1),
            "Transferencia a FRANCESC",
            new Money(1000, "EUR"),
            TransactionCategory.EXPENSE);

        Transaction income = new(
            Guid.NewGuid(),
            new DateTime(2024, 3, 2),
            "Bonus",
            new Money(500, "EUR"),
            TransactionCategory.INCOME);

        FakeBroker broker = new();
        broker.Transactions = new[] { expense, income };
        broker.AssetTransactions = Array.Empty<AssetTransaction>();
        FakeTxRepo txRepo = new();
        FakePfRepo pfRepo = new();
        TransactionValidator validator = new();
        FakeLogger<ImportService> logger = new();
        ImportService service = new(broker, txRepo, pfRepo, new FakeOptionRepo(), validator, logger);

        ImportResult result = await service.ImportFromFoldersAsync(new[] { dir });

        var allTxs = txRepo.GetAll().ToList();
        Assert.Equal(2, allTxs.Count);
        Assert.Contains(allTxs, tx => tx.Category == TransactionCategory.EXPENSE);
        Assert.Contains(allTxs, tx => tx.Category == TransactionCategory.INCOME);
    }

    [Fact]
    public async Task ImportFromFoldersAsync_ReimportingFxPair_DoesNotDuplicateLegs()
    {
        string dir = CreateTempDir();
        string file = Path.Combine(dir, "fx.csv");
        File.WriteAllText(file, "dummy");

        Guid pairId = Guid.NewGuid();
        Transaction outLeg = new(new DateTime(2022, 2, 24), "FX EUR->USD", new Money(490.24m, "EUR"), TransactionCategory.FX_CONVERSION);
        outLeg.SetFxPair(pairId, FxLeg.Out, 1.1121m, "64900984-84e2-4611-923d-958f45aa2d55");
        Transaction inLeg = new(new DateTime(2022, 2, 24), "FX EUR->USD", new Money(545.20m, "USD"), TransactionCategory.FX_CONVERSION);
        inLeg.SetFxPair(pairId, FxLeg.In, 1.1121m, "64900984-84e2-4611-923d-958f45aa2d55");

        FakeBroker broker = new();
        broker.Transactions = new[] { outLeg, inLeg };
        FakeTxRepo txRepo = new();
        TransactionValidator validator = new();
        FakeLogger<ImportService> logger = new();
        ImportService service = new(broker, txRepo, new FakePfRepo(), new FakeOptionRepo(), validator, logger);

        await service.ImportFromFoldersAsync(new[] { dir });
        await service.ImportFromFoldersAsync(new[] { dir });

        List<Transaction> all = txRepo.GetAll().ToList();
        Assert.Equal(2, all.Count);
        Assert.Single(all, t => t.FxLeg == FxLeg.Out);
        Assert.Single(all, t => t.FxLeg == FxLeg.In);
    }

    [Fact]
    public async Task ImportFromFoldersAsync_ReimportingOrdinaryTransaction_StillAppends()
    {
        string dir = CreateTempDir();
        string file = Path.Combine(dir, "tx.csv");
        File.WriteAllText(file, "dummy");

        Transaction income = new(
            Guid.NewGuid(),
            new DateTime(2024, 1, 15),
            "Test",
            new Money(100, "EUR"),
            TransactionCategory.INCOME);

        FakeBroker broker = new();
        broker.Transactions = new[] { income };
        FakeTxRepo txRepo = new();
        TransactionValidator validator = new();
        FakeLogger<ImportService> logger = new();
        ImportService service = new(broker, txRepo, new FakePfRepo(), new FakeOptionRepo(), validator, logger);

        await service.ImportFromFoldersAsync(new[] { dir });
        await service.ImportFromFoldersAsync(new[] { dir });

        Assert.Equal(2, txRepo.GetAll().Count());
    }

    [Fact]
    public async Task ImportFromFoldersAsync_ReimportingAssetLots_DoesNotDuplicate()
    {
        string dir = CreateTempDir();
        string file = Path.Combine(dir, "assets.csv");
        File.WriteAllText(file, "dummy");

        AssetTransaction lot = new(
            new Transaction(Guid.NewGuid(), new DateTime(2023, 2, 13), "CEQ", new Money(90, "CAD"), TransactionCategory.EXPENSE),
            "CEQ",
            1000,
            AssetTransactionType.Buy);

        FakeBroker broker = new();
        broker.AssetTransactions = new[] { lot };
        FakeTxRepo txRepo = new();
        FakePfRepo pfRepo = new();
        TransactionValidator validator = new();
        FakeLogger<ImportService> logger = new();
        ImportService service = new(broker, txRepo, pfRepo, new FakeOptionRepo(), validator, logger);

        ImportResult first = await service.ImportFromFoldersAsync(new[] { dir });
        ImportResult second = await service.ImportFromFoldersAsync(new[] { dir });

        Assert.Equal(0, first.SkippedAssetTransactions);
        Assert.Single(first.AssetTransactions);
        Assert.Single(pfRepo.GetAllTransactions());

        Assert.Equal(1, second.SkippedAssetTransactions);
        Assert.Empty(second.AssetTransactions);
        Assert.Single(pfRepo.GetAllTransactions());
    }

    [Fact]
    public async Task ImportFromFoldersAsync_DifferentLotContent_IsNotSkipped()
    {
        string dir = CreateTempDir();
        string file = Path.Combine(dir, "assets.csv");
        File.WriteAllText(file, "dummy");

        AssetTransaction firstLot = new(
            new Transaction(Guid.NewGuid(), new DateTime(2023, 2, 13), "CEQ", new Money(90, "CAD"), TransactionCategory.EXPENSE),
            "CEQ",
            1000,
            AssetTransactionType.Buy);
        AssetTransaction secondLot = new(
            new Transaction(Guid.NewGuid(), new DateTime(2023, 8, 10), "CEQ", new Money(80, "CAD"), TransactionCategory.EXPENSE),
            "CEQ",
            800,
            AssetTransactionType.Buy);

        FakeBroker broker = new();
        broker.AssetTransactions = new[] { firstLot };
        FakeTxRepo txRepo = new();
        FakePfRepo pfRepo = new();
        TransactionValidator validator = new();
        FakeLogger<ImportService> logger = new();
        ImportService service = new(broker, txRepo, pfRepo, new FakeOptionRepo(), validator, logger);

        ImportResult first = await service.ImportFromFoldersAsync(new[] { dir });

        broker.AssetTransactions = new[] { secondLot };
        ImportResult second = await service.ImportFromFoldersAsync(new[] { dir });

        Assert.Equal(0, first.SkippedAssetTransactions);
        Assert.Equal(0, second.SkippedAssetTransactions);
        Assert.Equal(2, pfRepo.GetAllTransactions().Count());
        Assert.Equal(1000, pfRepo.GetAllTransactions().First(t => t.Transaction.Date == new DateTime(2023, 2, 13)).Quantity);
        Assert.Equal(800, pfRepo.GetAllTransactions().First(t => t.Transaction.Date == new DateTime(2023, 8, 10)).Quantity);
    }

    [Fact]
    public async Task ImportFromFoldersAsync_ReimportingCorporateActions_DoesNotDuplicate()
    {
        string dir = CreateTempDir("CORPORATE");
        string file = Path.Combine(dir, "corp.csv");
        File.WriteAllText(file, "dummy");

        AssetTransaction action = new(
            new Transaction(Guid.NewGuid(), new DateTime(2023, 6, 7), "Consolidation", new Money(90, "CAD"), TransactionCategory.EXPENSE),
            "CEQ",
            200,
            AssetTransactionType.Buy);

        FakeBroker broker = new();
        broker.AssetTransactions = new[] { action };
        FakeTxRepo txRepo = new();
        FakePfRepo pfRepo = new();
        TransactionValidator validator = new();
        FakeLogger<ImportService> logger = new();
        ImportService service = new(broker, txRepo, pfRepo, new FakeOptionRepo(), validator, logger);

        ImportResult first = await service.ImportFromFoldersAsync(new[] { dir });
        ImportResult second = await service.ImportFromFoldersAsync(new[] { dir });

        Assert.Equal(0, first.SkippedAssetTransactions);
        Assert.Equal(1, second.SkippedAssetTransactions);
        Assert.Single(pfRepo.GetAllTransactions());
    }

    [Fact]
    public async Task ImportFromFoldersAsync_DryRun_ParsesButDoesNotPersist()
    {
        string dir = CreateTempDir();
        string file = Path.Combine(dir, "transactions.csv");
        File.WriteAllText(file, "dummy");

        Transaction tx = new(
            Guid.NewGuid(),
            new DateTime(2024, 1, 15),
            "Test",
            new Money(100, "EUR"),
            TransactionCategory.INCOME);
        AssetTransaction lot = new(
            new Transaction(Guid.NewGuid(), new DateTime(2023, 2, 13), "CEQ", new Money(90, "CAD"), TransactionCategory.EXPENSE),
            "CEQ",
            1000,
            AssetTransactionType.Buy);

        FakeBroker broker = new();
        broker.Transactions = new[] { tx };
        broker.AssetTransactions = new[] { lot };
        FakeTxRepo txRepo = new();
        FakePfRepo pfRepo = new();
        FakeOptionRepo optionRepo = new();
        TransactionValidator validator = new();
        FakeLogger<ImportService> logger = new();
        ImportService service = new(broker, txRepo, pfRepo, optionRepo, validator, logger);

        ImportResult result = await service.ImportFromFoldersAsync(new[] { dir }, dryRun: true);

        Assert.Single(result.Transactions);
        Assert.Single(result.AssetTransactions);
        Assert.Equal(1, result.FilesProcessed);
        Assert.Empty(txRepo.GetAll());
        Assert.Empty(pfRepo.GetAllTransactions());
        Assert.Empty(optionRepo.GetAll());
    }

    [Fact]
    public async Task ImportFromFoldersAsync_DryRun_ReportsSkippedDuplicates()
    {
        string dir = CreateTempDir();
        string file = Path.Combine(dir, "assets.csv");
        File.WriteAllText(file, "dummy");

        AssetTransaction lot = new(
            new Transaction(Guid.NewGuid(), new DateTime(2023, 2, 13), "CEQ", new Money(90, "CAD"), TransactionCategory.EXPENSE),
            "CEQ",
            1000,
            AssetTransactionType.Buy);

        FakeBroker broker = new();
        broker.AssetTransactions = new[] { lot };
        FakeTxRepo txRepo = new();
        FakePfRepo pfRepo = new();
        TransactionValidator validator = new();
        FakeLogger<ImportService> logger = new();
        ImportService service = new(broker, txRepo, pfRepo, new FakeOptionRepo(), validator, logger);

        ImportResult real = await service.ImportFromFoldersAsync(new[] { dir });
        ImportResult preview = await service.ImportFromFoldersAsync(new[] { dir }, dryRun: true);

        Assert.Equal(0, real.SkippedAssetTransactions);
        Assert.Equal(1, preview.SkippedAssetTransactions);
        Assert.Empty(preview.AssetTransactions);
        Assert.Single(pfRepo.GetAllTransactions());
    }

    private static string CreateTempDir(string suffix = "")
    {
        string dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString(), suffix);
        Directory.CreateDirectory(dir);
        return dir;
    }

    [Fact]
    public async Task ImportFromFoldersAsync_WithUnreadableOptions_WritesNothing()
    {
        string dir = CreateTempDir();
        File.WriteAllText(Path.Combine(dir, "trades.csv"), "dummy");
        Transaction cash = new(Guid.NewGuid(), new DateTime(2024, 1, 15), "Cash", new Money(100, "EUR"), TransactionCategory.INCOME);
        Transaction premium = new(Guid.NewGuid(), new DateTime(2024, 1, 15), "Premium", new Money(5, "USD"), TransactionCategory.INVESTMENT);
        Transaction purchase = new(Guid.NewGuid(), new DateTime(2024, 1, 15), "Lot", new Money(500, "USD"), TransactionCategory.INVESTMENT);
        FakeBroker broker = new()
        {
            Transactions = new[] { cash },
            AssetTransactions = new[] { new AssetTransaction(purchase, "AAPL", 10, AssetTransactionType.Buy) },
            OptionTransactions = new[] { new OptionTransaction(premium, "AAPL", string.Empty, 1m, AssetTransactionType.Buy) },
        };
        FakeTxRepo txRepo = new();
        FakePfRepo pfRepo = new();
        ImportService service = new(broker, txRepo, pfRepo, new FakeOptionRepo { Unreadable = true }, new TransactionValidator(), new FakeLogger<ImportService>());

        await Assert.ThrowsAsync<DataFileUnreadableException>(() => service.ImportFromFoldersAsync(new[] { dir }));

        Assert.Empty(txRepo.GetAll());
        Assert.Empty(pfRepo.GetAllTransactions());
    }

    private sealed class FakeBroker : IBrokerImportService
    {
        public IEnumerable<Transaction> Transactions { get; set; } = Array.Empty<Transaction>();
        public IEnumerable<AssetTransaction> AssetTransactions { get; set; } = Array.Empty<AssetTransaction>();
        public IEnumerable<OptionTransaction> OptionTransactions { get; set; } = Array.Empty<OptionTransaction>();
        public bool ThrowOnParse { get; set; }

        public Task<(IEnumerable<Transaction>, IEnumerable<AssetTransaction>, IEnumerable<OptionTransaction>)> ParseAllAsync(
            string filePath, CancellationToken cancellationToken = default)
        {
            if (this.ThrowOnParse)
            {
                throw new InvalidOperationException("Broker error");
            }

            return Task.FromResult((this.Transactions, this.AssetTransactions, this.OptionTransactions));
        }

        public Task<IEnumerable<AssetTransaction>> ParseCorporateActionsAsync(
            string filePath, CancellationToken cancellationToken = default)
        {
            if (this.ThrowOnParse)
            {
                throw new InvalidOperationException("Broker error");
            }

            return Task.FromResult(this.AssetTransactions);
        }
    }

    private sealed class FakeLogger<T> : ILogger<T>
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
        }
    }

    private sealed class FakeTxRepo : ITransactionRepository
    {
        private readonly List<Transaction> _transactions = new();

        public void AddOrUpdate(Transaction tx)
        {
            this._transactions.RemoveAll(t => t.Id == tx.Id);
            this._transactions.Add(tx);
        }

        public void Initialize(IEnumerable<Transaction> transactions)
        {
            this._transactions.Clear();
            this._transactions.AddRange(transactions);
        }

        public IEnumerable<Transaction> GetAll() => this._transactions;
        public bool Delete(Transaction transaction) => this._transactions.Remove(transaction);
        public int DeleteByYear(int year) => this._transactions.RemoveAll(t => t.Date.Year == year);

        public void Modify(Func<List<Transaction>, bool> change)
        {
            List<Transaction> rows = this.GetAll().ToList();
            if (change(rows))
            {
                this.Initialize(rows);
            }
        }
    }

    private sealed class FakePfRepo : IPortfolioRepository
    {
        private readonly List<AssetTransaction> _transactions = new();

        public void AddOrUpdate(AssetTransaction tx) => this._transactions.Add(tx);
        public IEnumerable<AssetTransaction> GetAssetTransactions(string symbol) =>
            this._transactions.Where(t => t.Symbol == symbol);
        public IEnumerable<AssetTransaction> GetAllTransactions() => this._transactions;
        public void Initialize(IEnumerable<AssetTransaction> transactions)
        {
            this._transactions.Clear();
            this._transactions.AddRange(transactions);
        }

        public bool Delete(Guid transactionId) => true;
        public int DeleteByYear(int year) => this._transactions.RemoveAll(t => t.Transaction.Date.Year == year);

        public void Modify(Func<List<AssetTransaction>, bool> change)
        {
            List<AssetTransaction> rows = this.GetAllTransactions().ToList();
            if (change(rows))
            {
                this.Initialize(rows);
            }
        }
    }

    private sealed class FakeOptionRepo : IOptionTransactionRepository
    {
        private readonly List<OptionTransaction> _transactions = new();

        public bool Unreadable { get; set; }

        public void Add(OptionTransaction tx) => this._transactions.Add(tx);
        public IEnumerable<OptionTransaction> GetAll() =>
            this.Unreadable ? throw new DataFileUnreadableException("options.json") : this._transactions;
        public void Initialize(IEnumerable<OptionTransaction> transactions)
        {
            this._transactions.Clear();
            this._transactions.AddRange(transactions);
        }

        public void Update(OptionTransaction tx)
        {
            int index = this._transactions.FindIndex(t => t.Transaction.Id == tx.Transaction.Id);
            if (index >= 0)
            {
                this._transactions[index] = tx;
            }
        }

        public bool Delete(Guid id) => true;
        public int DeleteByYear(int year) => this._transactions.RemoveAll(t => t.Transaction.Date.Year == year);

        public void Modify(Func<List<OptionTransaction>, bool> change)
        {
            List<OptionTransaction> rows = this.GetAll().ToList();
            if (change(rows))
            {
                this.Initialize(rows);
            }
        }
    }
}
