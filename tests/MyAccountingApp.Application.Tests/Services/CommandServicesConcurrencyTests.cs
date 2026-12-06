using MyAccountingApp.Application.Services;
using MyAccountingApp.Contracts;
using MyAccountingApp.Core.Persistence;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;
using MyAccountingApp.TestUtilities.Fakes;
using MyAccountingApp.TestUtilities.ObjectMothers;

namespace MyAccountingApp.Application.Tests.Services;

/// <summary>
/// Batch operations read a whole file, change it and write it back: nothing written in between may
/// be lost, and a refused write must leave what is in memory as it was.
/// </summary>
public sealed class CommandServicesConcurrencyTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("command-services-").FullName;
    private readonly InterleavingVaultService _vault = new();

    private string FilePath => Path.Combine(this._directory, "data.json");

    public void Dispose()
    {
        Directory.Delete(this._directory, recursive: true);
    }

    [Fact]
    public async Task Transactions_PatchMany_KeepsATransactionAddedWhileItRuns()
    {
        // Arrange
        CompositeTransactionRepository repo = new(this.FilePath, this._vault);
        Transaction target = TransactionObjectMother.ValidExpense();
        repo.AddOrUpdate(target);
        this._vault.Interleaving.RunDuringNextRead(() => repo.AddOrUpdate(TransactionObjectMother.ValidIncome()));

        // Act
        new TransactionCommandService(repo).PatchMany(new[] { target.Id }, new TransactionPatch("TRANSFER"));
        await this._vault.Interleaving.Competing;

        // Assert
        CompositeTransactionRepository reloaded = new(this.FilePath, this._vault);
        Assert.Equal(2, reloaded.GetAll().Count());
        Assert.Equal(TransactionCategory.TRANSFER, reloaded.GetAll().Single(t => t.Id == target.Id).Category);
    }

    [Fact]
    public async Task Transactions_DeleteMany_KeepsATransactionAddedWhileItRuns()
    {
        // Arrange
        CompositeTransactionRepository repo = new(this.FilePath, this._vault);
        Transaction target = TransactionObjectMother.ValidExpense();
        repo.AddOrUpdate(target);
        Transaction added = TransactionObjectMother.ValidIncome();
        this._vault.Interleaving.RunDuringNextRead(() => repo.AddOrUpdate(added));

        // Act
        new TransactionCommandService(repo).DeleteMany(new[] { target.Id });
        await this._vault.Interleaving.Competing;

        // Assert
        Assert.Equal(added.Id, Assert.Single(new CompositeTransactionRepository(this.FilePath, this._vault).GetAll()).Id);
    }

    [Fact]
    public void Transactions_PatchMany_LeavesMemoryUntouched_WhenTheWriteFails()
    {
        // Arrange
        CompositeTransactionRepository repo = new(this.FilePath, this._vault);
        Transaction target = TransactionObjectMother.ValidExpense();
        repo.AddOrUpdate(target);
        this._vault.FailWrites = true;

        // Act
        Assert.Throws<IOException>(() => new TransactionCommandService(repo).PatchMany(new[] { target.Id }, new TransactionPatch("TRANSFER")));

        // Assert
        Assert.Equal(TransactionCategory.EXPENSE, Assert.Single(repo.GetAll()).Category);
    }

    [Fact]
    public async Task Portfolio_ApplySplit_KeepsALotAddedWhileItRuns()
    {
        // Arrange
        CompositePortfolioRepository repo = new(this.FilePath, this._vault);
        repo.AddOrUpdate(AssetTransactionObjectMother.CreateBuy(quantity: 10));
        this._vault.Interleaving.RunDuringNextRead(() => repo.AddOrUpdate(AssetTransactionObjectMother.CreateBuy("MSFT")));

        // Act
        new AssetTransactionCommandService(repo).ApplySplit("AAPL", 2m, null);
        await this._vault.Interleaving.Competing;

        // Assert
        CompositePortfolioRepository reloaded = new(this.FilePath, this._vault);
        Assert.Equal(2, reloaded.GetAllTransactions().Count());
        Assert.Equal(20m, Assert.Single(reloaded.GetAssetTransactions("AAPL")).Quantity);
    }

    [Fact]
    public async Task Portfolio_PatchMany_KeepsALotAddedWhileItRuns()
    {
        // Arrange
        CompositePortfolioRepository repo = new(this.FilePath, this._vault);
        AssetTransaction target = AssetTransactionObjectMother.CreateBuy();
        repo.AddOrUpdate(target);
        this._vault.Interleaving.RunDuringNextRead(() => repo.AddOrUpdate(AssetTransactionObjectMother.CreateBuy("MSFT")));

        // Act
        new AssetTransactionCommandService(repo).PatchMany(new[] { target.Transaction.Id }, new AssetTransactionPatch("APPL"));
        await this._vault.Interleaving.Competing;

        // Assert
        Assert.Equal(new[] { "APPL", "MSFT" }, new CompositePortfolioRepository(this.FilePath, this._vault).GetAllTransactions().Select(t => t.Symbol).Order());
    }

    [Fact]
    public async Task Portfolio_DeleteMany_KeepsALotAddedWhileItRuns()
    {
        // Arrange
        CompositePortfolioRepository repo = new(this.FilePath, this._vault);
        AssetTransaction target = AssetTransactionObjectMother.CreateBuy();
        repo.AddOrUpdate(target);
        this._vault.Interleaving.RunDuringNextRead(() => repo.AddOrUpdate(AssetTransactionObjectMother.CreateBuy("MSFT")));

        // Act
        new AssetTransactionCommandService(repo).DeleteMany(new[] { target.Transaction.Id });
        await this._vault.Interleaving.Competing;

        // Assert
        Assert.Equal("MSFT", Assert.Single(new CompositePortfolioRepository(this.FilePath, this._vault).GetAllTransactions()).Symbol);
    }

    [Fact]
    public void Portfolio_ApplySplit_LeavesMemoryUntouched_WhenTheWriteFails()
    {
        // Arrange
        CompositePortfolioRepository repo = new(this.FilePath, this._vault);
        repo.AddOrUpdate(AssetTransactionObjectMother.CreateBuy(quantity: 10));
        this._vault.FailWrites = true;

        // Act
        Assert.Throws<IOException>(() => new AssetTransactionCommandService(repo).ApplySplit("AAPL", 2m, null));

        // Assert
        Assert.Equal(10m, Assert.Single(repo.GetAllTransactions()).Quantity);
    }

    [Fact]
    public async Task Options_PatchMany_KeepsAnOptionAddedWhileItRuns()
    {
        // Arrange
        JsonOptionTransactionRepository repo = new(this.FilePath, this._vault);
        OptionTransaction target = CreateOption("SEED");
        repo.Add(target);
        this._vault.Interleaving.RunDuringNextRead(() => repo.Add(CreateOption("SECOND")));

        // Act
        new OptionTransactionCommandService(repo).PatchMany(new[] { target.Transaction.Id }, new OptionTransactionPatch("FIRST"));
        await this._vault.Interleaving.Competing;

        // Assert
        Assert.Equal(new[] { "FIRST", "SECOND" }, repo.GetAll().Select(t => t.Symbol).Order());
    }

    private static OptionTransaction CreateOption(string symbol)
    {
        return new OptionTransaction(TransactionObjectMother.ValidExpense(), symbol, "US0000000000", 1m, AssetTransactionType.Buy);
    }
}
