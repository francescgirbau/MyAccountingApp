using MyAccountingApp.Application.Services;
using MyAccountingApp.Core.Persistence;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.TestUtilities.Fakes;

namespace MyAccountingApp.Application.Tests.Services;

public sealed class ApiQuotaManagerConcurrencyTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("api-quota-").FullName;
    private readonly InterleavingVaultService _vault = new();
    private readonly ApiQuotaManager _manager;

    public ApiQuotaManagerConcurrencyTests()
    {
        JsonApiQuotaRepository repository = new(Path.Combine(this._directory, "api_quota.json"), vaultService: this._vault);
        this._manager = new ApiQuotaManager(repository);
    }

    public void Dispose()
    {
        Directory.Delete(this._directory, recursive: true);
    }

    [Fact]
    public async Task TryConsumeAsync_CountsBothRequests_WhenCalledConcurrently()
    {
        // Arrange
        await this._manager.EnsurePeriodAsync();
        this._vault.Interleaving.RunDuringNextRead(() => this._manager.TryConsumeAsync(1));

        // Act
        await this._manager.TryConsumeAsync(1);
        await this._vault.Interleaving.Competing;

        // Assert
        ApiUsageQuota quota = await this._manager.GetQuotaAsync();
        Assert.Equal(2, quota.RequestsUsed);
    }

    [Fact]
    public async Task EnsurePeriodAsync_DoesNotRevertUsage_WhenARequestIsConsumedConcurrently()
    {
        // Arrange
        await this._manager.EnsurePeriodAsync();
        this._vault.Interleaving.RunDuringNextRead(() => this._manager.TryConsumeAsync(1));

        // Act
        await this._manager.EnsurePeriodAsync();
        await this._vault.Interleaving.Competing;

        // Assert
        ApiUsageQuota quota = await this._manager.GetQuotaAsync();
        Assert.Equal(1, quota.RequestsUsed);
    }
}
