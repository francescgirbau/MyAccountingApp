using Microsoft.Extensions.Logging;

namespace MyAccountingApp.Core.Persistence;

/// <summary>
/// Reloads in-memory repository data when the vault is unlocked and clears it when locked,
/// so that plaintext data is only kept in memory while the vault session is open.
/// </summary>
public class VaultSessionService : IVaultSessionListener
{
    private readonly CompositeConversionRepository _conversionRepo;
    private readonly CompositeTransactionRepository _transactionRepo;
    private readonly CompositePortfolioRepository _portfolioRepo;
    private readonly ILogger? _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="VaultSessionService"/> class.
    /// </summary>
    /// <param name="conversionRepo">The composite conversion repository.</param>
    /// <param name="transactionRepo">The composite transaction repository.</param>
    /// <param name="portfolioRepo">The composite portfolio repository.</param>
    /// <param name="logger">Optional logger for files that cannot be read.</param>
    public VaultSessionService(
        CompositeConversionRepository conversionRepo,
        CompositeTransactionRepository transactionRepo,
        CompositePortfolioRepository portfolioRepo,
        ILogger? logger = null)
    {
        this._conversionRepo = conversionRepo;
        this._transactionRepo = transactionRepo;
        this._portfolioRepo = portfolioRepo;
        this._logger = logger;
    }

    /// <inheritdoc/>
    public void OnUnlocked()
    {
        this.ReloadIfReadable(this._conversionRepo.Reload);
        this.ReloadIfReadable(this._transactionRepo.Reload);
        this.ReloadIfReadable(this._portfolioRepo.Reload);
    }

    /// <inheritdoc/>
    public void OnLocked()
    {
        this._conversionRepo.Clear();
        this._transactionRepo.Clear();
        this._portfolioRepo.Clear();
    }

    // One unreadable file must not leave the others unloaded. Its repository stays blocked and every
    // request that needs it fails with the same exception, so the unlock itself succeeds.
    private void ReloadIfReadable(Action reload)
    {
        try
        {
            reload();
        }
        catch (DataFileUnreadableException ex)
        {
            this._logger?.LogError(ex, "Data file {FileName} is unreadable and has not been loaded", ex.FileName);
        }
    }
}
