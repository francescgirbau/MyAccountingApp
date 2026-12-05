using MyAccountingApp.Application.Interfaces;
using MyAccountingApp.Application.Options;
using Serilog;

namespace MyAccountingApp.Api.Services;

/// <summary>
/// Fills the FX cache at startup (backfill or gap sync) and again after every vault
/// unlock. Nothing is attempted while the vault is locked.
/// </summary>
public sealed class CurrencyStartupSync : BackgroundService
{
    private readonly ICurrencyRateService _currencyRateService;
    private readonly CurrencyApiOptions _options;
    private readonly VaultUnlockSignal _unlockSignal;

    public CurrencyStartupSync(ICurrencyRateService currencyRateService, CurrencyApiOptions options, VaultUnlockSignal unlockSignal)
    {
        this._currencyRateService = currencyRateService;
        this._options = options;
        this._unlockSignal = unlockSignal;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            Task nextUnlock = this._unlockSignal.NextUnlock;

            if (this._unlockSignal.IsStorageAccessible)
            {
                await this.SyncAsync(stoppingToken);
            }
            else
            {
                Log.Information("Currency API sync deferred until the vault is unlocked");
            }

            try
            {
                await nextUnlock.WaitAsync(stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task SyncAsync(CancellationToken stoppingToken)
    {
        try
        {
            if (!await this._currencyRateService.BackfillIfEmptyAsync(this._options.BackfillDaysOnFirstRun, stoppingToken))
            {
                await this._currencyRateService.SyncGapAsync(this._options.MaxTimeseriesDays, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The host is shutting down.
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Currency API sync failed");
        }
    }
}
