using MyAccountingApp.Application.Interfaces;
using MyAccountingApp.Application.Options;
using Serilog;

namespace MyAccountingApp.Api.Services;

/// <summary>
/// Periodically processes the generic pending work queue in the background: runs one
/// dispatch pass at startup and then every configured interval, with exponential
/// backoff and a maximum number of attempts handled by the dispatcher.
/// While the vault is locked no pass is run; one runs as soon as it is unlocked.
/// </summary>
public sealed class PendingWorkBackgroundService : BackgroundService
{
    private readonly IPendingWorkDispatcher _dispatcher;
    private readonly PendingWorkOptions _options;
    private readonly VaultUnlockSignal _unlockSignal;

    /// <summary>
    /// Initializes a new instance of the <see cref="PendingWorkBackgroundService"/> class.
    /// </summary>
    /// <param name="dispatcher">The pending work dispatcher.</param>
    /// <param name="options">Retry and batching options.</param>
    /// <param name="unlockSignal">Tells whether the data is accessible and when it becomes so.</param>
    public PendingWorkBackgroundService(IPendingWorkDispatcher dispatcher, PendingWorkOptions options, VaultUnlockSignal unlockSignal)
    {
        this._dispatcher = dispatcher;
        this._options = options;
        this._unlockSignal = unlockSignal;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            Task nextUnlock = this._unlockSignal.NextUnlock;

            if (this._unlockSignal.IsStorageAccessible)
            {
                await this.RunPassAsync(stoppingToken);
            }

            using CancellationTokenSource delayCancellation = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
            Task interval = Task.Delay(TimeSpan.FromMinutes(this._options.IntervalMinutes), delayCancellation.Token);
            await Task.WhenAny(interval, nextUnlock);
            await delayCancellation.CancelAsync();
        }
    }

    private async Task RunPassAsync(CancellationToken stoppingToken)
    {
        try
        {
            PendingWorkRunResult result = await this._dispatcher.RunAllAsync(stoppingToken);

            if (result.ProcessedItems > 0 || result.FailedItems > 0)
            {
                Log.Information(
                    "Pending work background run completed: {Processed} processed, {Failed} failed, {RequestsSpent} requests, {DaysSynced} days synced",
                    result.ProcessedItems,
                    result.FailedItems,
                    result.RequestsSpent,
                    result.DaysSynced);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The host is shutting down.
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Pending work background run failed");
        }
    }
}
