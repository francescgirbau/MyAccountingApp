using System.Globalization;
using Microsoft.Extensions.Logging.Abstractions;
using MyAccountingApp.Application.Interfaces;
using MyAccountingApp.Application.Services;
using MyAccountingApp.Core.Persistence;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;
using MyAccountingApp.Domain.Interfaces;
using MyAccountingApp.Domain.ValueObjects;
using MyAccountingApp.TestUtilities.Fakes;

namespace MyAccountingApp.Application.Tests.Services;

/// <summary>
/// Importing cash rows is idempotent: per account (or per source when the file has no account), a file adds
/// for each fingerprint max(0, N - M) rows, N being the rows in the file and M those already stored.
/// </summary>
public sealed class ImportServiceCashIdempotencyTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("import-cash-").FullName;
    private readonly InMemoryTransactionRepository _transactions = new();
    private readonly FakeAccountRepository _accountRepository = new();
    private readonly Account _abn = new(Guid.NewGuid(), "ABN AMRO corrent", "ABN AMRO", AccountKind.Cash, "EUR");
    private readonly Account _revolut = new(Guid.NewGuid(), "Revolut", "Revolut", AccountKind.Cash, "EUR");

    public ImportServiceCashIdempotencyTests()
    {
        this._accountRepository.Initialize(new AccountBook
        {
            Accounts = new List<Account> { this._abn, this._revolut },
            Rules = new List<SourceRule>
            {
                new(Guid.NewGuid(), "ABN_*.csv", this._abn.Id),
                new(Guid.NewGuid(), "Revolut*.csv", this._revolut.Id),
            },
        });
    }

    public void Dispose()
    {
        Directory.Delete(this._directory, recursive: true);
    }

    [Fact]
    public async Task ReimportingTheSameFile_AddsNothing()
    {
        this.Write("ABN_2025.csv", "2025-01-02|Shop|-5.00|EUR", "2025-01-03|Salary|500.00|EUR");

        await this.Import();
        ImportResult second = await this.Import();

        Assert.Equal(2, this._transactions.GetAll().Count());
        Assert.Empty(second.Transactions);
        ImportFileCount file = Assert.Single(second.Files);
        Assert.Equal((0, 2), (file.New, file.Existing));
    }

    [Fact]
    public async Task AFileWithAnotherNameForTheSameAccount_AddsNothing()
    {
        this.Write("ABN_2025.csv", "2025-01-02|Shop|-5.00|EUR");
        await this.Import();
        File.Delete(Path.Combine(this._directory, "ABN_2025.csv"));
        this.Write("ABN_2025 (5).csv", "2025-01-02|Shop|-5.00|EUR");

        ImportResult second = await this.Import();

        Assert.Single(this._transactions.GetAll());
        Assert.Equal((0, 1), (second.Files.Single().New, second.Files.Single().Existing));
    }

    [Fact]
    public async Task OverlappingFiles_AddOnlyTheNewPart()
    {
        this.Write("ABN_jan_feb.csv", "2025-01-02|Shop|-5.00|EUR", "2025-02-02|Bakery|-3.00|EUR");
        await this.Import();
        File.Delete(Path.Combine(this._directory, "ABN_jan_feb.csv"));
        this.Write("ABN_feb_mar.csv", "2025-02-02|Bakery|-3.00|EUR", "2025-03-02|Rent|-700.00|EUR");

        ImportResult second = await this.Import();

        Assert.Equal(3, this._transactions.GetAll().Count());
        Assert.Equal("Rent", Assert.Single(second.Transactions).Description);
        Assert.Equal((1, 1), (second.Files.Single().New, second.Files.Single().Existing));
    }

    [Fact]
    public async Task OverlappingFilesInTheSameImport_AddTheOverlapOnce()
    {
        this.Write("ABN_a.csv", "2025-01-02|Shop|-5.00|EUR", "2025-02-02|Bakery|-3.00|EUR");
        this.Write("ABN_b.csv", "2025-02-02|Bakery|-3.00|EUR", "2025-03-02|Rent|-700.00|EUR");

        ImportResult result = await this.Import();

        Assert.Equal(3, this._transactions.GetAll().Count());
        Assert.Equal(3, result.Transactions.Count);

        // Which file owns the overlap depends on the order the files are read in, which is not fixed.
        Assert.Equal(new[] { (1, 1), (2, 0) }, result.Files.Select(f => (f.New, f.Existing)).Order());
    }

    [Fact]
    public async Task TwoIdenticalRowsInTheFile_BothEnterTheFirstTime_AndNoneTheSecond()
    {
        this.Write("ABN_2025.csv", "2025-01-02|Coffee|-2.50|EUR", "2025-01-02|Coffee|-2.50|EUR");

        ImportResult first = await this.Import();
        ImportResult second = await this.Import();

        Assert.Equal(2, this._transactions.GetAll().Count());
        Assert.Equal((2, 0), (first.Files.Single().New, first.Files.Single().Existing));
        Assert.Equal((0, 2), (second.Files.Single().New, second.Files.Single().Existing));
    }

    [Fact]
    public async Task AFileWithMoreCopiesThanStored_AddsTheDifference()
    {
        this.Write("ABN_2025.csv", "2025-01-02|Coffee|-2.50|EUR", "2025-01-02|Coffee|-2.50|EUR");
        await this.Import();
        File.Delete(Path.Combine(this._directory, "ABN_2025.csv"));
        this.Write("ABN_more.csv", "2025-01-02|Coffee|-2.50|EUR", "2025-01-02|Coffee|-2.50|EUR", "2025-01-02|Coffee|-2.50|EUR");

        ImportResult second = await this.Import();

        Assert.Equal(3, this._transactions.GetAll().Count());
        Assert.Equal((1, 2), (second.Files.Single().New, second.Files.Single().Existing));
    }

    [Fact]
    public async Task ARowEditedByHand_EntersAgain()
    {
        this.Write("ABN_2025.csv", "2025-01-02|Shop|-5.00|EUR", "2025-01-03|Salary|500.00|EUR");
        await this.Import();
        Transaction edited = this._transactions.GetAll().Single(t => t.Description == "Shop");
        this._transactions.Modify(rows =>
        {
            rows[rows.FindIndex(t => t.Id == edited.Id)] = edited.CopyEdited(edited.Date, "Shop (corrected)", edited.Money, edited.Category);
            return true;
        });

        ImportResult second = await this.Import();

        Assert.Equal(3, this._transactions.GetAll().Count());
        Assert.Equal("Shop", Assert.Single(second.Transactions).Description);
    }

    [Fact]
    public async Task TheCategoryAndTheCaseAndSpacesOfTheDescription_DoNotMatter()
    {
        this.Write("ABN_2025.csv", "2025-01-02|Shop  Amsterdam|-5.00|EUR");
        await this.Import();
        Transaction stored = this._transactions.GetAll().Single();
        this._transactions.Modify(rows =>
        {
            rows[0] = stored.CopyEdited(stored.Date, stored.Description, stored.Money, TransactionCategory.TRANSFER);
            return true;
        });
        File.Delete(Path.Combine(this._directory, "ABN_2025.csv"));
        this.Write("ABN_again.csv", "2025-01-02| shop amsterdam |-5.00|EUR");

        ImportResult second = await this.Import();

        Assert.Single(this._transactions.GetAll());
        Assert.Empty(second.Transactions);
    }

    [Fact]
    public async Task TheSignDoesNotMatter_ButTheCurrencyAndTheDayDo()
    {
        this.Write("ABN_2025.csv", "2025-01-02|Refund|5.00|EUR");
        await this.Import();
        File.Delete(Path.Combine(this._directory, "ABN_2025.csv"));
        this.Write("ABN_other.csv", "2025-01-02|Refund|-5.00|EUR", "2025-01-02|Refund|5.00|USD", "2025-01-03|Refund|5.00|EUR");

        ImportResult second = await this.Import();

        Assert.Equal(2, second.Transactions.Count);
        Assert.Equal((2, 1), (second.Files.Single().New, second.Files.Single().Existing));
    }

    [Fact]
    public async Task TheSameRowInAnotherAccount_IsNotAnExistingRow()
    {
        this.Write("ABN_2025.csv", "2025-01-02|Shop|-5.00|EUR");
        this.Write("Revolut_2025.csv", "2025-01-02|Shop|-5.00|EUR");

        ImportResult result = await this.Import();

        Assert.Equal(2, this._transactions.GetAll().Count());
        Assert.All(result.Files, f => Assert.Equal((1, 0), (f.New, f.Existing)));
    }

    [Fact]
    public async Task WithoutAccount_FilesAreComparedBySource()
    {
        this.Write("loose.csv", "2025-01-02|Shop|-5.00|EUR");
        await this.Import();
        this.Write("loose-copy.csv", "2025-01-02|Shop|-5.00|EUR");

        ImportResult second = await this.Import();

        // The same file again adds nothing; another source without account is a different scope.
        Assert.Equal(2, this._transactions.GetAll().Count());
        Assert.Equal((0, 1), (second.Files.Single(f => f.Source == "loose.csv").New, second.Files.Single(f => f.Source == "loose.csv").Existing));
        Assert.Equal((1, 0), (second.Files.Single(f => f.Source == "loose-copy.csv").New, second.Files.Single(f => f.Source == "loose-copy.csv").Existing));
    }

    [Fact]
    public async Task WithoutTheAccountService_FilesAreComparedBySource()
    {
        this.Write("ABN_2025.csv", "2025-01-02|Shop|-5.00|EUR");

        await this.Import(withAccounts: false);
        ImportResult second = await this.Import(withAccounts: false);

        Assert.Single(this._transactions.GetAll());
        Assert.Empty(second.Transactions);
    }

    [Fact]
    public async Task APreviewCountsWhatTheImportWouldDo_AndStoresNothing()
    {
        this.Write("ABN_2025.csv", "2025-01-02|Shop|-5.00|EUR", "2025-01-03|Salary|500.00|EUR");
        await this.Import();
        File.Delete(Path.Combine(this._directory, "ABN_2025.csv"));
        this.Write("ABN_new.csv", "2025-01-03|Salary|500.00|EUR", "2025-01-04|Bakery|-3.00|EUR");

        ImportResult preview = await this.Import(dryRun: true);

        Assert.Equal(2, this._transactions.GetAll().Count());
        Assert.Equal((1, 1), (preview.Files.Single().New, preview.Files.Single().Existing));
        Assert.Equal("Bakery", Assert.Single(preview.Transactions).Description);
    }

    [Fact]
    public async Task FxLegsKeepTheirOwnIdentity_AndNeverGoThroughTheFingerprint()
    {
        Guid pair = Guid.NewGuid();
        Transaction Leg(FxLeg leg, decimal amount, string currency) =>
            new(Guid.NewGuid(), new DateTime(2025, 1, 2), "Exchange", new Money(amount, currency), TransactionCategory.FX_CONVERSION, null, pair, leg, null, "FX-1");
        File.WriteAllText(Path.Combine(this._directory, "fx.csv"), "dummy");
        StaticBroker broker = new(() => new[] { Leg(FxLeg.Out, 100m, "EUR"), Leg(FxLeg.In, 110m, "USD") });

        await this.CreateService(broker, withAccounts: false).ImportFromFoldersAsync(new[] { this._directory });
        ImportResult second = await this.CreateService(broker, withAccounts: false).ImportFromFoldersAsync(new[] { this._directory });

        Assert.Equal(2, this._transactions.GetAll().Count());
        Assert.Empty(second.Transactions);
    }

    private static Transaction ParseRow(string line)
    {
        string[] parts = line.Split('|');
        decimal amount = decimal.Parse(parts[2], CultureInfo.InvariantCulture);
        return new Transaction(
            DateTime.Parse(parts[0], CultureInfo.InvariantCulture),
            parts[1],
            new Money(Math.Abs(amount), parts[3]),
            amount < 0 ? TransactionCategory.EXPENSE : TransactionCategory.INCOME);
    }

    private void Write(string name, params string[] lines) =>
        File.WriteAllLines(Path.Combine(this._directory, name), lines);

    private ImportService CreateService(IBrokerImportService broker, bool withAccounts)
    {
        AccountService? accounts = withAccounts
            ? new AccountService(
                this._accountRepository,
                this._transactions,
                new InMemoryPortfolioRepository(),
                new FakeOptionRepository(),
                new FakeBalanceRepository(),
                new FakeLoanRepository())
            : null;

        return new ImportService(
            broker,
            this._transactions,
            new InMemoryPortfolioRepository(),
            new FakeOptionRepository(),
            new TransactionValidator(),
            NullLogger<ImportService>.Instance,
            accounts: accounts);
    }

    private Task<ImportResult> Import(bool dryRun = false, bool withAccounts = true) =>
        this.CreateService(new FileBroker(), withAccounts).ImportFromFoldersAsync(new[] { this._directory }, dryRun);

    /// <summary>Reads one row per line, new instances on every parse (as the real parsers do).</summary>
    private sealed class FileBroker : IBrokerImportService
    {
        public Task<(IEnumerable<Transaction>, IEnumerable<AssetTransaction>, IEnumerable<OptionTransaction>)> ParseAllAsync(
            string filePath, CancellationToken cancellationToken = default)
        {
            List<Transaction> rows = File.ReadAllLines(filePath).Select(ParseRow).ToList();
            return Task.FromResult<(IEnumerable<Transaction>, IEnumerable<AssetTransaction>, IEnumerable<OptionTransaction>)>(
                (rows, Array.Empty<AssetTransaction>(), Array.Empty<OptionTransaction>()));
        }

        public Task<IEnumerable<AssetTransaction>> ParseCorporateActionsAsync(
            string filePath, CancellationToken cancellationToken = default) =>
            Task.FromResult<IEnumerable<AssetTransaction>>(Array.Empty<AssetTransaction>());
    }

    private sealed class StaticBroker : IBrokerImportService
    {
        private readonly Func<IEnumerable<Transaction>> _rows;

        public StaticBroker(Func<IEnumerable<Transaction>> rows)
        {
            this._rows = rows;
        }

        public Task<(IEnumerable<Transaction>, IEnumerable<AssetTransaction>, IEnumerable<OptionTransaction>)> ParseAllAsync(
            string filePath, CancellationToken cancellationToken = default) =>
            Task.FromResult<(IEnumerable<Transaction>, IEnumerable<AssetTransaction>, IEnumerable<OptionTransaction>)>(
                (this._rows(), Array.Empty<AssetTransaction>(), Array.Empty<OptionTransaction>()));

        public Task<IEnumerable<AssetTransaction>> ParseCorporateActionsAsync(
            string filePath, CancellationToken cancellationToken = default) =>
            Task.FromResult<IEnumerable<AssetTransaction>>(Array.Empty<AssetTransaction>());
    }
}
