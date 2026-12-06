using System.Text.Json;
using MyAccountingApp.Core.Persistence;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;
using MyAccountingApp.Domain.ValueObjects;
using MyAccountingApp.TestUtilities.Fakes;
using MyAccountingApp.TestUtilities.ObjectMothers;

namespace MyAccountingApp.Core.Tests.Repositories;

public sealed class JsonRepositoriesConcurrencyTests : IDisposable
{
    private const int Writes = 40;

    private readonly string _directory = Directory.CreateTempSubdirectory("json-repos-").FullName;

    private string FilePath => Path.Combine(this._directory, "data.json");

    public void Dispose()
    {
        Directory.Delete(this._directory, recursive: true);
    }

    [Fact]
    public async Task Options_Add_KeepsBothItems_WhenAWriteArrivesBetweenReadAndWrite()
    {
        // Arrange
        InterleavingVaultService vault = new();
        JsonOptionTransactionRepository repo = new(this.FilePath, vault);
        repo.Add(CreateOption("SEED"));
        vault.Interleaving.RunDuringNextRead(() => repo.Add(CreateOption("SECOND")));

        // Act
        repo.Add(CreateOption("FIRST"));
        await vault.Interleaving.Competing;

        // Assert
        Assert.Equal(3, repo.GetAll().Count());
    }

    [Fact]
    public async Task Loans_Add_KeepsBothItems_WhenAWriteArrivesBetweenReadAndWrite()
    {
        // Arrange
        InterleavingVaultService vault = new();
        JsonLoanRepository repo = new(this.FilePath, vault);
        repo.Add(CreateLoan("Seed"));
        vault.Interleaving.RunDuringNextRead(() => repo.Add(CreateLoan("Second")));

        // Act
        repo.Add(CreateLoan("First"));
        await vault.Interleaving.Competing;

        // Assert
        Assert.Equal(3, repo.GetAll().Count());
    }

    [Fact]
    public async Task LoanMovements_Add_KeepsBothItems_WhenAWriteArrivesBetweenReadAndWrite()
    {
        // Arrange
        InterleavingVaultService vault = new();
        JsonLoanMovementRepository repo = new(this.FilePath, vault);
        repo.Add(CreateMovement());
        vault.Interleaving.RunDuringNextRead(() => repo.Add(CreateMovement()));

        // Act
        repo.Add(CreateMovement());
        await vault.Interleaving.Competing;

        // Assert
        Assert.Equal(3, repo.GetAll().Count());
    }

    [Fact]
    public async Task Loans_CanBeReadWhileTheyAreWritten()
    {
        // Arrange
        JsonLoanRepository repo = new(this.FilePath);
        repo.Add(CreateLoan("Seed"));

        // Act
        await ReadWhileWriting(() => repo.GetAll().ToList(), item => repo.Add(CreateLoan($"Loan {item}")));

        // Assert
        Assert.Equal(1 + Writes, repo.GetAll().Count());
    }

    [Fact]
    public async Task MarketQuotes_CanBeReadWhileTheyAreWritten()
    {
        // Arrange
        JsonMarketQuoteRepository repo = new(this.FilePath);
        repo.Upsert(CreateQuote("SEED"));

        // Act
        await ReadWhileWriting(() => repo.GetLatest("SEED"), item => repo.Upsert(CreateQuote($"SYM{item}")));

        // Assert
        Assert.Equal(1 + Writes, repo.GetAll().Count);
    }

    [Fact]
    public async Task MarketQuotes_KeepsNewQuote_WhenItArrivesWhileAReadRemovesDuplicates()
    {
        // Arrange
        InterleavingVaultService vault = new();
        File.WriteAllText(this.FilePath + ".enc", JsonSerializer.Serialize(new[] { CreateQuote("SEED"), CreateQuote("SEED") }));
        JsonMarketQuoteRepository repo = new(this.FilePath, vault);
        vault.Interleaving.RunDuringNextRead(() => repo.Upsert(CreateQuote("NEW")));

        // Act
        repo.GetAll();
        await vault.Interleaving.Competing;

        // Assert
        Assert.Equal(new[] { "NEW", "SEED" }, repo.GetAll().Select(q => q.Symbol).Order());
    }

    private static async Task ReadWhileWriting(Action read, Action<int> write)
    {
        Task writer = Task.Run(() =>
        {
            for (int item = 0; item < Writes; item++)
            {
                write(item);
            }
        });
        IEnumerable<Task> readers = Enumerable.Range(0, 2).Select(_ => Task.Run(() =>
        {
            while (!writer.IsCompleted)
            {
                read();
                Thread.Yield();
            }
        }));

        await Task.WhenAll(readers.Append(writer));
    }

    private static OptionTransaction CreateOption(string symbol)
    {
        return new OptionTransaction(TransactionObjectMother.ValidExpense(), symbol, "US0000000000", 1m, AssetTransactionType.Buy);
    }

    private static Loan CreateLoan(string counterparty)
    {
        return new Loan(Guid.NewGuid(), counterparty, LoanDirection.Lent, new Money(1000m, "EUR"), new DateTime(2026, 1, 15));
    }

    private static LoanMovement CreateMovement()
    {
        return new LoanMovement(Guid.NewGuid(), Guid.NewGuid(), TransactionObjectMother.ValidIncome(), LoanMovementType.Interest);
    }

    private static MarketQuote CreateQuote(string symbol)
    {
        return new MarketQuote(
            symbol,
            new DateOnly(2026, 9, 27),
            new Money(150.25m, "USD"),
            "Yahoo",
            new DateTimeOffset(2026, 9, 27, 10, 0, 0, TimeSpan.Zero));
    }
}
