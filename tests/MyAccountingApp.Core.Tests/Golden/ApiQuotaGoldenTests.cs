using MyAccountingApp.Core.Persistence;
using MyAccountingApp.Domain.Entities;

namespace MyAccountingApp.Core.Tests.Golden;

/// <summary>
/// Compatibility of <c>api_quota.json</c>. The shape has not changed since 5bfa79b, so there is no legacy sample.
/// </summary>
public class ApiQuotaGoldenTests : GoldenTestBase
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Current_RoundTripsQuota(bool encrypted)
    {
        // Available = 100 limit - 10 margin - 25 used = 65.
        this.Check("current.json", encrypted, quota =>
            AssertQuota(quota, "exchangerate.host", new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 31), 25, 100, 10, new DateTime(2026, 7, 15, 12, 34, 56, DateTimeKind.Utc), 65));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExhaustedQuotaOfAnotherProvider_KeepsStoredLimits(bool encrypted)
    {
        // The stored values win over the repository defaults (exchangerate.host, 100, 10).
        this.Check("exhausted-other-provider.json", encrypted, quota =>
            AssertQuota(quota, "proveidor-fictici", new DateOnly(2024, 2, 1), new DateOnly(2024, 2, 29), 250, 250, 5, new DateTime(2024, 2, 20, 0, 0, 1, DateTimeKind.Utc), 0));
    }

    private static void AssertQuota(ApiUsageQuota quota, string provider, DateOnly start, DateOnly end, int used, int limit, int margin, DateTime updatedAtUtc, int available)
    {
        Assert.Equal(provider, quota.Provider);
        Assert.Equal(start, quota.PeriodStart);
        Assert.Equal(end, quota.PeriodEnd);
        Assert.Equal(used, quota.RequestsUsed);
        Assert.Equal(limit, quota.RequestsLimit);
        Assert.Equal(margin, quota.SafetyMargin);
        Assert.Equal(updatedAtUtc, quota.UpdatedAtUtc);
        Assert.Equal(available, quota.Available);
    }

    private void Check(string sample, bool encrypted, Action<ApiUsageQuota> verify) =>
        this.RoundTrip(
            "api_quota",
            sample,
            "api_quota.json",
            encrypted,
            (path, vault) => new JsonApiQuotaRepository(path, vaultService: vault).Get(),
            (path, vault, quota) => new JsonApiQuotaRepository(path, vaultService: vault).Save(quota),
            verify);
}
