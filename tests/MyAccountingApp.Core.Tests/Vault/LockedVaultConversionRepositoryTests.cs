using MyAccountingApp.Core.Persistence;
using MyAccountingApp.Core.Vault;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;
using Xunit;

namespace MyAccountingApp.Core.Tests.Vault;

public class LockedVaultConversionRepositoryTests : IDisposable
{
    private const string Password = "testpass123";

    private readonly string _tempDir;
    private readonly string _filePath;
    private readonly VaultService _vault;

    public LockedVaultConversionRepositoryTests()
    {
        this._tempDir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        this._vault = new VaultService(this._tempDir);
        this._vault.Initialize(Password);
        this._filePath = Path.Combine(this._tempDir, "conversions.json");
    }

    public void Dispose()
    {
        if (Directory.Exists(this._tempDir))
        {
            Directory.Delete(this._tempDir, true);
        }
    }

    [Fact]
    public void AddOrUpdate_LeavesMemoryUntouched_WhenVaultIsLocked()
    {
        CompositeConversionRepository repo = new(this._filePath, this._vault);
        this._vault.Lock();
        repo.Clear();

        Assert.Throws<InvalidOperationException>(() => repo.AddOrUpdate(Synthetic(1)));

        Assert.Empty(repo.GetAll());
    }

    [Fact]
    public void Initialize_LeavesMemoryUntouched_WhenVaultIsLocked()
    {
        CompositeConversionRepository repo = new(this._filePath, this._vault);
        repo.AddOrUpdate(Synthetic(1));
        this._vault.Lock();

        Assert.Throws<InvalidOperationException>(() => repo.Initialize(new[] { Synthetic(2), Synthetic(3) }));

        Assert.Equal(Synthetic(1).Date, Assert.Single(repo.GetAll()).Date);
    }

    [Fact]
    public void RepositoryCreatedLocked_ShowsPersistedData_AfterUnlockAndReload()
    {
        new CompositeConversionRepository(this._filePath, this._vault).AddOrUpdate(Synthetic(1));
        this._vault.Lock();
        CompositeConversionRepository repo = new(this._filePath, this._vault);
        Assert.Empty(repo.GetAll());

        Assert.True(this._vault.Unlock(Password));
        repo.Reload();

        Assert.Single(repo.GetAll());
    }

    [Fact]
    public void GetAll_ReturnsASnapshot_UnaffectedByLaterWrites()
    {
        CompositeConversionRepository repo = new(this._filePath, this._vault);
        repo.AddOrUpdate(Synthetic(1));

        IEnumerable<Conversion> before = repo.GetAll();
        repo.AddOrUpdate(Synthetic(2));

        Assert.Single(before);
    }

    private static Conversion Synthetic(int day) =>
        new(new DateTime(2020, 1, day), Currencies.EUR, new Dictionary<Currencies, decimal> { { Currencies.USD, 1.1m } });
}
