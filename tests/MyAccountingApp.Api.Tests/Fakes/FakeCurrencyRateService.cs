using MyAccountingApp.Application.DTOs;
using MyAccountingApp.Application.Interfaces;
using MyAccountingApp.Contracts;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;

namespace MyAccountingApp.Api.Tests.Fakes;

public sealed class FakeCurrencyRateService : ICurrencyRateService
{
    /// <summary>Gets released once per backfill call, so tests can wait for a background sync.</summary>
    public SemaphoreSlim BackfillCalls { get; } = new(0);

    /// <summary>Gets or sets what a backfill does; succeeds immediately by default.</summary>
    public Func<Task<bool>> OnBackfill { get; set; } = () => Task.FromResult(true);

    public Task<Dictionary<Currencies, decimal>> GetQuotes(DateTime date)
    {
        return Task.FromResult(new Dictionary<Currencies, decimal> { { Currencies.USD, 1.1m } });
    }

    public Task<Conversion> GetConversionAsync(DateTime date)
    {
        Conversion conversion = new(date, Currencies.EUR);
        conversion.AddOrUpdateQuote(Currencies.USD, 1.1m);
        return Task.FromResult(conversion);
    }

    public Task<Conversion> GetConversionAsync(DateTime date, Currencies source)
    {
        Conversion conversion = new(date, source);
        Currencies quote = source == Currencies.USD ? Currencies.CAD : Currencies.USD;
        conversion.AddOrUpdateQuote(quote, 1.1m);
        return Task.FromResult(conversion);
    }

    public Task<IReadOnlyList<FxQuoteDto>> GetFxQuotesAsync(DateTime date, CancellationToken cancellationToken = default)
    {
        return Task.FromResult<IReadOnlyList<FxQuoteDto>>(new List<FxQuoteDto>
        {
            new(DateOnly.FromDateTime(date.Date), DateOnly.FromDateTime(date.Date), "EUR", "USD", 1.1m, false, "frankfurter"),
        });
    }

    public Task<IReadOnlyList<FxQuoteDto>> GetFxQuotesAsync(DateTime date, Currencies source, CancellationToken cancellationToken = default)
    {
        Currencies quote = source == Currencies.USD ? Currencies.CAD : Currencies.USD;
        return Task.FromResult<IReadOnlyList<FxQuoteDto>>(new List<FxQuoteDto>
        {
            new(DateOnly.FromDateTime(date.Date), DateOnly.FromDateTime(date.Date), source.ToString(), quote.ToString(), 1.1m, false, "frankfurter"),
        });
    }

    public Task<bool> SyncRangeAsync(DateOnly start, DateOnly end, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(true);
    }

    public Task<int> SyncDatesAsync(IEnumerable<DateOnly> dates, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(dates.Distinct().Count());
    }

    public Task<PendingProcessingResult> ProcessPendingAsync(CancellationToken cancellationToken = default)
    {
        return Task.FromResult(new PendingProcessingResult(2, 1, 0));
    }

    public Task<bool> BackfillIfEmptyAsync(int days, CancellationToken cancellationToken = default)
    {
        this.BackfillCalls.Release();
        return this.OnBackfill();
    }

    public Task<int> SyncGapAsync(int maxDays, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(3);
    }

    public Task<ConversionStatus> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        return Task.FromResult(new ConversionStatus("frankfurter", 10, new DateTime(2026, 8, 1), 2));
    }

    public Task<ApiUsageQuota> GetQuotaAsync(CancellationToken cancellationToken = default)
    {
        return Task.FromResult(new ApiUsageQuota("frankfurter", new DateOnly(2026, 8, 1), new DateOnly(2026, 8, 31), 0, 100, 10, DateTime.UtcNow));
    }
}
