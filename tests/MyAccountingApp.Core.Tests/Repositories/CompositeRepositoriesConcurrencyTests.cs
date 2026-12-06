using MyAccountingApp.Core.Persistence;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.TestUtilities.Fakes;
using MyAccountingApp.TestUtilities.ObjectMothers;

namespace MyAccountingApp.Core.Tests.Repositories;

public sealed class CompositeRepositoriesConcurrencyTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("composite-repos-").FullName;

    private string FilePath => Path.Combine(this._directory, "data.json");

    public void Dispose()
    {
        Directory.Delete(this._directory, recursive: true);
    }

    [Fact]
    public async Task Transactions_AddOrUpdate_PersistsBothItems_WhenAWriteArrivesBetweenReadAndWrite()
    {
        // Arrange
        InterleavingVaultService vault = new();
        CompositeTransactionRepository repo = new(this.FilePath, vault);
        repo.AddOrUpdate(TransactionObjectMother.ValidIncome());
        vault.Interleaving.RunDuringNextRead(() => repo.AddOrUpdate(TransactionObjectMother.ValidIncome()));

        // Act
        repo.AddOrUpdate(TransactionObjectMother.ValidIncome());
        await vault.Interleaving.Competing;

        // Assert
        Assert.Equal(3, new CompositeTransactionRepository(this.FilePath, vault).GetAll().Count());
    }

    [Fact]
    public async Task Portfolio_AddOrUpdate_PersistsBothItems_WhenAWriteArrivesBetweenReadAndWrite()
    {
        // Arrange
        InterleavingVaultService vault = new();
        CompositePortfolioRepository repo = new(this.FilePath, vault);
        repo.AddOrUpdate(AssetTransactionObjectMother.CreateBuy());
        vault.Interleaving.RunDuringNextRead(() => repo.AddOrUpdate(AssetTransactionObjectMother.CreateBuy()));

        // Act
        repo.AddOrUpdate(AssetTransactionObjectMother.CreateBuy());
        await vault.Interleaving.Competing;

        // Assert
        Assert.Equal(3, new CompositePortfolioRepository(this.FilePath, vault).GetAllTransactions().Count());
    }

    [Fact]
    public void Transactions_GetAll_CanBeEnumeratedWhileAWriteArrives()
    {
        // Arrange
        CompositeTransactionRepository repo = new(this.FilePath);
        repo.AddOrUpdate(TransactionObjectMother.ValidIncome());

        // Act
        foreach (Transaction item in repo.GetAll())
        {
            repo.AddOrUpdate(TransactionObjectMother.ValidIncome());
        }

        // Assert
        Assert.Equal(2, repo.GetAll().Count());
    }

    [Fact]
    public void Portfolio_GetAllTransactions_CanBeEnumeratedWhileAWriteArrives()
    {
        // Arrange
        CompositePortfolioRepository repo = new(this.FilePath);
        repo.AddOrUpdate(AssetTransactionObjectMother.CreateBuy());

        // Act
        foreach (AssetTransaction item in repo.GetAllTransactions())
        {
            repo.AddOrUpdate(AssetTransactionObjectMother.CreateBuy());
        }

        // Assert
        Assert.Equal(2, repo.GetAllTransactions().Count());
    }

    [Fact]
    public void Portfolio_GetAssetTransactions_CanBeEnumeratedWhileAWriteArrives()
    {
        // Arrange
        CompositePortfolioRepository repo = new(this.FilePath);
        repo.AddOrUpdate(AssetTransactionObjectMother.CreateBuy());

        // Act
        foreach (AssetTransaction item in repo.GetAssetTransactions("AAPL"))
        {
            repo.AddOrUpdate(AssetTransactionObjectMother.CreateBuy());
        }

        // Assert
        Assert.Equal(2, repo.GetAssetTransactions("AAPL").Count());
    }
}
