using Microsoft.Extensions.Logging.Abstractions;
using MyAccountingApp.Application.Interfaces;
using MyAccountingApp.Application.Options;
using MyAccountingApp.Application.Services;
using MyAccountingApp.Domain.Constants;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;
using MyAccountingApp.Domain.Exceptions;
using MyAccountingApp.Domain.Interfaces;
using MyAccountingApp.TestUtilities.Fakes;

namespace MyAccountingApp.Application.Tests.Services;

public class PendingWorkExhaustedRequestTests
{
    private const int MaxAttempts = 5;

    [Fact]
    public async Task ExhaustedDate_IsRetriedFromScratch_WhenRequestedAgain()
    {
        // Arrange
        DateTime day = new(2026, 7, 1);
        DateTime now = new(2026, 7, 2, 12, 0, 0, DateTimeKind.Utc);
        SwitchableCurrencyConverter api = new() { Online = false };
        FakeConversionRepository conversions = new();
        FakePendingWorkRepository pending = new();
        PendingWorkQueue queue = new(pending);
        FakeApiQuotaManager quota = new();
        ManualTimeProvider time = new() { Now = new DateTimeOffset(now) };
        PendingWorkDispatcher dispatcher = new(
            queue,
            new[] { new CurrencyRatePendingWorkProcessor(conversions, api, quota, Currencies.EUR, "test") },
            new PendingWorkOptions { MaxAttempts = MaxAttempts, BaseRetryDelayMinutes = 5 },
            time,
            NullLogger<PendingWorkDispatcher>.Instance);
        CurrencyRateService service = new(conversions, api, Currencies.EUR, quota, queue, dispatcher: dispatcher);

        // Act: the provider is down while the date is queued and retried until attempts run out.
        await Assert.ThrowsAsync<ConversionNotAvailableException>(() => service.GetConversionAsync(day));

        for (int attempt = 0; attempt < MaxAttempts; attempt++)
        {
            await dispatcher.RunOperationAsync(PendingWorkOperations.CurrencyRate);
            time.Now = time.Now.AddDays(1);
        }

        // Without a new request the date stays dead: the provider recovering is not enough.
        api.Online = true;
        PendingWorkRunResult withoutRequest = await dispatcher.RunOperationAsync(PendingWorkOperations.CurrencyRate);
        PendingWorkRequest dead = Assert.Single(pending.GetAll());
        Assert.Equal(PendingStatus.Failed, dead.Status);
        Assert.Equal(MaxAttempts, dead.Attempts);
        Assert.Null(dead.NextRetryAtUtc);
        Assert.Equal(0, withoutRequest.ProcessedItems);

        // The date is requested again while the provider is still down: it is reactivated with no attempts spent.
        api.Online = false;
        await Assert.ThrowsAsync<ConversionNotAvailableException>(() => service.GetConversionAsync(day));
        PendingWorkRequest reactivated = Assert.Single(pending.GetAll());
        Assert.Equal(PendingStatus.Pending, reactivated.Status);
        Assert.Equal(0, reactivated.Attempts);
        Assert.Equal(1, (await service.GetStatusAsync()).PendingCount);

        // The provider recovers and the next pass fetches the date.
        api.Online = true;
        PendingWorkRunResult afterRecovery = await dispatcher.RunOperationAsync(PendingWorkOperations.CurrencyRate);

        // Assert
        PendingWorkRequest item = Assert.Single(pending.GetAll());
        Assert.Equal(PendingStatus.Processed, item.Status);
        Assert.Equal(1, afterRecovery.ProcessedItems);
        Assert.Equal(0, (await service.GetStatusAsync()).PendingCount);
        Assert.NotNull(conversions.GetByDate(day));
    }

    private sealed class SwitchableCurrencyConverter : ICurrencyConverter
    {
        private readonly FakeCurrencyConverter _inner = new();

        public bool Online { get; set; }

        public Task<Dictionary<string, decimal>> FetchAllRatesAsync(Currencies source, DateTime date)
        {
            this.EnsureOnline();
            return this._inner.FetchAllRatesAsync(source, date);
        }

        public Task<IReadOnlyDictionary<DateOnly, Dictionary<string, decimal>>> FetchRangeAsync(
            Currencies source,
            DateOnly start,
            DateOnly end,
            IReadOnlyCollection<Currencies>? targets = null,
            CancellationToken cancellationToken = default)
        {
            this.EnsureOnline();
            return this._inner.FetchRangeAsync(source, start, end, targets, cancellationToken);
        }

        private void EnsureOnline()
        {
            if (!this.Online)
            {
                throw new HttpRequestException("Provider unavailable.");
            }
        }
    }

    private sealed class ManualTimeProvider : TimeProvider
    {
        public DateTimeOffset Now { get; set; }

        public override DateTimeOffset GetUtcNow() => this.Now;
    }
}
