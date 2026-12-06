using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using MyAccountingApp.Core.Persistence;
using MyAccountingApp.Core.Vault;
using MyAccountingApp.Domain.Constants;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;
using MyAccountingApp.Domain.ValueObjects;
using MyAccountingApp.TestUtilities.Fakes;

namespace MyAccountingApp.Core.Tests.Golden;

/// <summary>
/// What each repository does with duplicated rows and damaged files (docs/MIGRATION.md,
/// "Implicit healing"). A file that cannot be read is never taken for an empty one. Changing any of
/// these behaviours must be a conscious decision.
/// </summary>
public class ImplicitHealingGoldenTests : GoldenTestBase
{
    private static readonly string[] RepositoryNames =
    {
        "transactions", "portfolio", "options", "loans", "loan-movements",
        "conversions", "pending_conversions", "api_quota", "market_quotes", "accounts", "balances",
    };

    public static TheoryData<string> Repositories => new(RepositoryNames);

    public static TheoryData<string, string, bool> UnrecoverableFiles
    {
        get
        {
            TheoryData<string, string, bool> data = new();
            foreach (string repository in RepositoryNames)
            {
                bool repairs = repository is "transactions" or "portfolio" or "market_quotes";
                string sample = repairs ? "truncated-after-nested-object.json" : "truncated.json";
                data.Add(repository, sample, false);
                data.Add(repository, sample, true);
            }

            return data;
        }
    }

    public static TheoryData<string, string> DamagedContents
    {
        get
        {
            TheoryData<string, string> data = new();
            foreach (string repository in RepositoryNames)
            {
                data.Add(repository, string.Empty);
                data.Add(repository, "null");
                data.Add(repository, new string('\0', 64));
                data.Add(repository, repository == "api_quota" ? "[]" : "{}");
                if (repository != "api_quota")
                {
                    data.Add(repository, "[null]");
                }
            }

            return data;
        }
    }

    [Fact]
    public void Transactions_DuplicateIds_KeepTheLastOccurrenceAndRewriteTheFile()
    {
        string path = this.CopySample("transactions", "duplicate-ids.json", "transactions.json");

        List<Transaction> rows = new JsonTransactionRepository(path).GetAll().ToList();

        Assert.Equal(new[] { "Fila unica", "Versio nova" }, rows.Select(r => r.Description));
        Assert.Equal(new Money(30m, "USD"), rows[1].Money);
        Assert.Equal(2, CountStoredRows(path));
        Assert.DoesNotContain("Versio antiga", File.ReadAllText(path));
    }

    [Fact]
    public void Portfolio_DuplicateIds_AreAllKept()
    {
        string path = this.CopySample("portfolio", "duplicate-ids.json", "portfolio.json");

        List<AssetTransaction> lots = new JsonPortfolioRepository(path).GetAllTransactions().ToList();

        Assert.Equal(new[] { 1m, 2m }, lots.Select(l => l.Quantity));
    }

    [Fact]
    public void MarketQuotes_DuplicateSymbolAndDay_KeepTheNewestAndRewriteTheFile()
    {
        string path = this.CopySample("market_quotes", "duplicate-symbol-day.json", "market_quotes.json");

        IReadOnlyList<MarketQuote> quotes = new JsonMarketQuoteRepository(path).GetAll();

        Assert.Equal(new[] { "nou", "unic" }, quotes.Select(q => q.Provider));
        Assert.Equal(new Money(11m, "USD"), quotes[0].Price);
        Assert.Equal(2, CountStoredRows(path));
    }

    [Fact]
    public void Options_DuplicateIds_AreAllKept()
    {
        string path = this.CopySample("options", "duplicate-ids.json", "options.json");

        Assert.Equal(new[] { 1m, 2m }, new JsonOptionTransactionRepository(path).GetAll().Select(o => o.Quantity));
    }

    [Fact]
    public void Loans_DuplicateIds_AreAllKeptAndLookupReturnsTheFirst()
    {
        string path = this.CopySample("loans", "duplicate-ids.json", "loans.json");
        JsonLoanRepository repository = new(path);

        Assert.Equal(2, repository.GetAll().Count());
        Loan? found = repository.GetById(Guid.Parse("52000000-0000-0000-0000-000000000001"));
        Assert.Equal("Primera", found?.Counterparty);
    }

    [Fact]
    public void LoanMovements_DuplicateIds_AreAllKept()
    {
        string path = this.CopySample("loan-movements", "duplicate-ids.json", "loan-movements.json");

        Assert.Equal(new[] { 10m, 20m }, new JsonLoanMovementRepository(path).GetAll().Select(m => m.Transaction.Money.Amount));
    }

    [Fact]
    public void Conversions_DuplicateDates_AreAllKeptAndLookupReturnsTheFirst()
    {
        string path = this.CopySample("conversions", "duplicate-dates.json", "conversions.json");
        CompositeConversionRepository repository = new(path);

        Assert.Equal(2, repository.GetAll().Count());
        Conversion? found = repository.GetByDate(new DateTime(2024, 1, 1));
        Assert.Equal(1.10m, found?.Quotes[Currencies.USD]);
    }

    [Fact]
    public void PendingWork_LegacyFormat_IsRewrittenJustByLoadingIt()
    {
        string path = this.CopySample("pending_conversions", "legacy-conversion-requests.json", "pending_conversions.json");

        _ = new JsonPendingWorkRepository(path).GetAll();

        using JsonDocument stored = JsonDocument.Parse(File.ReadAllText(path));
        Assert.False(stored.RootElement[0].TryGetProperty("Date", out _));
        Assert.Equal("CurrencyRate", stored.RootElement[0].GetProperty("Operation").GetString());
    }

    [Fact]
    public void PendingWork_DuplicateIds_AreAllKept()
    {
        string path = this.CopySample("pending_conversions", "duplicate-ids.json", "pending_conversions.json");

        Assert.Equal(
            new[] { PendingStatus.Pending, PendingStatus.Failed },
            new JsonPendingWorkRepository(path).GetAll().Select(r => r.Status));
    }

    [Theory]
    [InlineData("transactions", false)]
    [InlineData("transactions", true)]
    [InlineData("portfolio", false)]
    [InlineData("portfolio", true)]
    [InlineData("market_quotes", false)]
    [InlineData("market_quotes", true)]
    public void Truncated_WithCompleteRows_KeepsACopyOfTheOriginalWarnsAndRecovers(string repository, bool encrypted)
    {
        IVaultService? vault = encrypted ? this.CreateVault() : null;
        string path = this.CopySample(repository, "truncated-before-nested-object.json", repository + ".json", vault);
        string storedPath = EncryptedJsonFileStorage.GetStoredPath(path, vault);
        byte[] original = File.ReadAllBytes(storedPath);
        RecordingLogger logger = new();

        Assert.Equal(new[] { RecoveredValue(repository) }, LoadValues(repository, path, vault, logger));

        string copy = Assert.Single(CorruptCopies(storedPath));
        Assert.Matches("^" + Regex.Escape(Path.GetFileName(storedPath)) + @"\.corrupte-\d{14}$", Path.GetFileName(copy));
        Assert.Equal(original, File.ReadAllBytes(copy));
        (LogLevel level, string message) = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Warning, level);
        Assert.Contains(Path.GetFileName(storedPath), message);
        Assert.Contains("1 rows recovered", message);
        using (JsonDocument stored = JsonDocument.Parse(EncryptedJsonFileStorage.ReadText(path, vault)))
        {
            Assert.Equal(1, stored.RootElement.GetArrayLength());
        }

        // The rewritten file is healthy: loading it again neither copies nor warns.
        Assert.Equal(new[] { RecoveredValue(repository) }, LoadValues(repository, path, vault, logger));
        Assert.Single(CorruptCopies(storedPath));
        Assert.Single(logger.Entries);
    }

    [Fact]
    public void Truncated_RepairedTwice_KeepsBothCopies()
    {
        string path = this.CopySample("transactions", "truncated-before-nested-object.json", "transactions.json");
        JsonTransactionRepository repository = new(path);
        _ = repository.GetAll();
        File.WriteAllText(path, File.ReadAllText(SamplePath("transactions", "truncated-before-nested-object.json")));

        _ = repository.GetAll();

        Assert.Equal(2, CorruptCopies(path).Length);
    }

    [Theory]
    [MemberData(nameof(UnrecoverableFiles))]
    public void Unrecoverable_EveryOperationThrowsNamingTheFileAndNothingIsWritten(string repository, string sample, bool encrypted)
    {
        IVaultService? vault = encrypted ? this.CreateVault() : null;
        string path = this.CopySample(repository, sample, repository + ".json", vault);

        AssertBlocked(repository, path, vault);
    }

    [Theory]
    [MemberData(nameof(DamagedContents))]
    public void DamagedContent_IsNeverTakenForAnEmptyFile(string repository, string content)
    {
        string path = this.CopySample(repository, "current.json", repository + ".json");
        File.WriteAllText(path, content);

        AssertBlocked(repository, path, null);
    }

    [Theory]
    [MemberData(nameof(Repositories))]
    public void DamagedCiphertext_IsReportedAsAnUnreadableFile(string repository)
    {
        IVaultService vault = this.CreateVault();
        string path = this.CopySample(repository, "current.json", repository + ".json", vault);
        byte[] encrypted = File.ReadAllBytes(path + ".enc");
        File.WriteAllBytes(path + ".enc", encrypted[.. (encrypted.Length / 2)]);

        AssertBlocked(repository, path, vault);
    }

    [Theory]
    [MemberData(nameof(Repositories))]
    public void MissingFile_LoadsAsEmpty(string repository)
    {
        string path = this.CopySample(repository, "current.json", repository + ".json");
        File.Delete(path);

        _ = Operations(repository, path, null)[0].Invoke();

        Assert.False(File.Exists(path));
    }

    [Theory]
    [InlineData("transactions")]
    [InlineData("portfolio")]
    [InlineData("conversions")]
    public void Composite_UnreadableAtStartup_StaysBlockedUntilTheFileCanBeRead(string repository)
    {
        string path = this.CopySample(repository, "current.json", repository + ".json");
        string healthy = File.ReadAllText(path);
        File.WriteAllText(path, "not json");
        Func<int> count = CompositeCounter(repository, path);

        Assert.Throws<DataFileUnreadableException>(() => count());
        Assert.Throws<DataFileUnreadableException>(() => count());

        File.WriteAllText(path, healthy);

        Assert.True(count() > 0);
    }

    [Fact]
    public void VaultUnlock_WithOneUnreadableFile_LoadsTheOthersAndKeepsThatOneBlocked()
    {
        IVaultService vault = this.CreateVault();
        string conversionsPath = this.CopySample("conversions", "truncated.json", "conversions.json", vault);
        string transactionsPath = this.CopySample("transactions", "current.json", "transactions.json", vault);
        string portfolioPath = this.CopySample("portfolio", "current.json", "portfolio.json", vault);
        byte[] original = File.ReadAllBytes(conversionsPath + ".enc");
        vault.Lock();
        CompositeConversionRepository conversions = new(conversionsPath, vault);
        CompositeTransactionRepository transactions = new(transactionsPath, vault);
        CompositePortfolioRepository portfolio = new(portfolioPath, vault);
        RecordingLogger logger = new();
        VaultSessionService session = new(conversions, transactions, portfolio, logger);
        Assert.True(vault.Unlock(VaultPassword));

        session.OnUnlocked();

        Assert.NotEmpty(transactions.GetAll());
        Assert.NotEmpty(portfolio.GetAllTransactions());
        Assert.Throws<DataFileUnreadableException>(() => conversions.GetAll());
        Assert.Equal(original, File.ReadAllBytes(conversionsPath + ".enc"));
        Assert.Contains("conversions.json.enc", Assert.Single(logger.Entries).Message);
    }

    [Fact]
    public void Composite_InitializeWithItsOwnRows_KeepsThem()
    {
        string path = this.CopySample("transactions", "current.json", "transactions.json");
        CompositeTransactionRepository repository = new(path);
        int rows = repository.GetAll().Count();

        repository.Initialize(repository.GetAll());

        Assert.Equal(rows, repository.GetAll().Count());
        Assert.Equal(rows, CountStoredRows(path));
    }

    private static void AssertBlocked(string repository, string path, IVaultService? vault)
    {
        string storedPath = EncryptedJsonFileStorage.GetStoredPath(path, vault);
        byte[] original = File.ReadAllBytes(storedPath);

        foreach (Func<object?> operation in Operations(repository, path, vault))
        {
            DataFileUnreadableException failure = Assert.Throws<DataFileUnreadableException>(() => operation());
            Assert.Equal(Path.GetFileName(storedPath), failure.FileName);
            Assert.Contains(failure.FileName, failure.Message);
            Assert.Equal(original, File.ReadAllBytes(storedPath));
        }

        Assert.Equal(new[] { storedPath }, Directory.GetFiles(DirectoryOf(storedPath)));
    }

    /// <summary>
    /// Every operation of a repository, the first one being its plain load.
    /// </summary>
    private static Func<object?>[] Operations(string repository, string path, IVaultService? vault)
    {
        Transaction transaction = new(new DateTime(2024, 2, 1), "Posterior", new Money(5m, "USD"), TransactionCategory.INVESTMENT);
        AssetTransaction lot = new(transaction, "NEW", 1m, AssetTransactionType.Buy);
        OptionTransaction option = new(transaction, "NEW", string.Empty, 1m, AssetTransactionType.Buy);
        Loan loan = new(Guid.NewGuid(), "Posterior", LoanDirection.Lent, new Money(5m, "EUR"), new DateTime(2024, 2, 1));
        LoanMovement movement = new(Guid.NewGuid(), loan.Id, transaction, LoanMovementType.Disbursement);
        DateTime day = new(2024, 1, 1);

        switch (repository)
        {
            case "transactions":
                JsonTransactionRepository transactions = new(path, vault);
                CompositeTransactionRepository cachedTransactions = new(path, vault);
                return new Func<object?>[]
                {
                    () => transactions.GetAll(),
                    () => Run(() => transactions.AddOrUpdate(transaction)),
                    () => transactions.Delete(transaction),
                    () => transactions.DeleteByYear(2024),
                    () => Run(() => transactions.Initialize(new[] { transaction })),
                    () => cachedTransactions.GetAll(),
                    () => Run(() => cachedTransactions.AddOrUpdate(transaction)),
                    () => cachedTransactions.Delete(transaction),
                    () => cachedTransactions.DeleteByYear(2024),
                    () => Run(() => cachedTransactions.Initialize(new[] { transaction })),
                };
            case "portfolio":
                JsonPortfolioRepository lots = new(path, vault);
                CompositePortfolioRepository cachedLots = new(path, vault);
                return new Func<object?>[]
                {
                    () => lots.GetAllTransactions(),
                    () => Run(() => lots.AddOrUpdate(lot)),
                    () => lots.Delete(transaction.Id),
                    () => lots.DeleteByYear(2024),
                    () => Run(() => lots.Initialize(new[] { lot })),
                    () => cachedLots.GetAllTransactions(),
                    () => cachedLots.GetAssetTransactions("NEW"),
                    () => Run(() => cachedLots.AddOrUpdate(lot)),
                    () => cachedLots.Delete(transaction.Id),
                    () => cachedLots.DeleteByYear(2024),
                    () => Run(() => cachedLots.Initialize(new[] { lot })),
                };
            case "options":
                JsonOptionTransactionRepository options = new(path, vault);
                return new Func<object?>[]
                {
                    () => options.GetAll(),
                    () => Run(() => options.Add(option)),
                    () => Run(() => options.Update(option)),
                    () => options.Delete(transaction.Id),
                    () => options.DeleteByYear(2024),
                    () => Run(() => options.Initialize(new[] { option })),
                };
            case "loans":
                JsonLoanRepository loans = new(path, vault);
                return new Func<object?>[]
                {
                    () => loans.GetAll(),
                    () => loans.GetById(loan.Id),
                    () => Run(() => loans.Add(loan)),
                    () => Run(() => loans.Update(loan)),
                    () => loans.Delete(loan.Id),
                    () => Run(() => loans.Initialize(new[] { loan })),
                };
            case "loan-movements":
                JsonLoanMovementRepository movements = new(path, vault);
                return new Func<object?>[]
                {
                    () => movements.GetAll(),
                    () => movements.GetByLoan(loan.Id),
                    () => Run(() => movements.Add(movement)),
                    () => Run(() => movements.Update(movement)),
                    () => movements.Delete(movement.Id),
                    () => movements.DeleteByYear(2024),
                    () => Run(() => movements.Initialize(new[] { movement })),
                };
            case "conversions":
                JsonConversionRepository conversions = new(path, vault);
                CompositeConversionRepository cachedConversions = new(path, vault);
                Conversion conversion = new(day, Currencies.EUR, new Dictionary<Currencies, decimal> { { Currencies.USD, 1.2m } });
                return new Func<object?>[]
                {
                    () => conversions.GetAll(),
                    () => conversions.GetByDate(day),
                    () => conversions.GetLatestOnOrBefore(day),
                    () => Run(() => conversions.AddOrUpdate(conversion)),
                    () => Run(() => conversions.Initialize(new[] { conversion })),
                    () => cachedConversions.GetAll(),
                    () => cachedConversions.GetByDate(day),
                    () => cachedConversions.GetLatestOnOrBefore(day),
                    () => Run(() => cachedConversions.AddOrUpdate(conversion)),
                    () => Run(() => cachedConversions.Initialize(new[] { conversion })),
                };
            case "pending_conversions":
                JsonPendingWorkRepository queue = new(path, vault);
                PendingWorkRequest request = new(PendingWorkOperations.CurrencyRate, "{}", day);
                return new Func<object?>[]
                {
                    () => queue.GetAll(),
                    () => Run(() => queue.AddOrUpdate(request)),
                    () => Run(() => queue.Initialize(new[] { request })),
                };
            case "accounts":
                JsonAccountRepository accounts = new(path, vault);
                Account account = new(Guid.NewGuid(), "Posterior", null, AccountKind.Cash, "EUR");
                return new Func<object?>[]
                {
                    () => accounts.Get(),
                    () => Run(() => accounts.Modify(book => Store(book, account))),
                    () => Run(() => accounts.Initialize(new AccountBook())),
                };
            case "balances":
                JsonBalanceRepository balances = new(path, vault);
                BalanceCheckpoint checkpoint = new(Guid.NewGuid(), Guid.NewGuid(), day, 1m, "EUR", BalanceOrigin.Manual);
                return new Func<object?>[]
                {
                    () => balances.GetAll(),
                    () => Run(() => balances.Modify(all => Store(all, checkpoint))),
                    () => Run(() => balances.Initialize(Array.Empty<BalanceCheckpoint>())),
                };
            case "api_quota":
                JsonApiQuotaRepository quotas = new(path, vaultService: vault);
                ApiUsageQuota quota = new("fake", new DateOnly(2024, 1, 1), new DateOnly(2024, 1, 31), 0, 100, 10, day);
                return new Func<object?>[]
                {
                    () => quotas.Get(),
                    () => Run(() => quotas.Save(quota)),
                };
            case "market_quotes":
                JsonMarketQuoteRepository quotes = new(path, vault);
                MarketQuote price = new("NEW", new DateOnly(2024, 2, 1), new Money(1m, "USD"), "fake", DateTimeOffset.UnixEpoch);
                return new Func<object?>[]
                {
                    () => quotes.GetAll(),
                    () => quotes.GetLatest("NEW"),
                    () => Run(() => quotes.Upsert(price)),
                };
            default:
                throw new ArgumentOutOfRangeException(nameof(repository), repository, "Unknown repository.");
        }
    }

    private static bool Store(List<BalanceCheckpoint> all, BalanceCheckpoint checkpoint)
    {
        all.Add(checkpoint);
        return true;
    }

    private static bool Store(AccountBook book, Account account)
    {
        book.Accounts.Add(account);
        return true;
    }

    private static object? Run(Action action)
    {
        action();
        return null;
    }

    private static string[] LoadValues(string repository, string path, IVaultService? vault, ILogger logger) => repository switch
    {
        "transactions" => new JsonTransactionRepository(path, vault, logger).GetAll().Select(r => r.Description).ToArray(),
        "portfolio" => new JsonPortfolioRepository(path, vault, logger).GetAllTransactions().Select(l => l.Transaction.Description).ToArray(),
        _ => new JsonMarketQuoteRepository(path, vault, logger).GetAll().Select(q => q.Price.ToString() ?? string.Empty).ToArray(),
    };

    private static string RecoveredValue(string repository) => repository switch
    {
        "transactions" => "Fila sencera",
        "portfolio" => "Lot sencer",
        _ => new Money(9m, "USD").ToString() ?? string.Empty,
    };

    private static Func<int> CompositeCounter(string repository, string path)
    {
        switch (repository)
        {
            case "transactions":
                CompositeTransactionRepository transactions = new(path);
                return () => transactions.GetAll().Count();
            case "portfolio":
                CompositePortfolioRepository lots = new(path);
                return () => lots.GetAllTransactions().Count();
            default:
                CompositeConversionRepository conversions = new(path);
                return () => conversions.GetAll().Count();
        }
    }

    private static string[] CorruptCopies(string storedPath) =>
        Directory.GetFiles(DirectoryOf(storedPath), Path.GetFileName(storedPath) + ".corrupte-*");

    private static string DirectoryOf(string path) => Path.GetDirectoryName(path) ?? string.Empty;

    private static int CountStoredRows(string path)
    {
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.GetArrayLength();
    }
}
