using System.Linq;
using Microsoft.Extensions.Logging;
using MyAccountingApp.Application.Interfaces;
using MyAccountingApp.Contracts;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;
using MyAccountingApp.Domain.Interfaces;

namespace MyAccountingApp.Application.Services;

public class ImportService : IImportService
{
    private readonly IBrokerImportService _broker;
    private readonly ITransactionRepository _transactionRepo;
    private readonly IPortfolioRepository _portfolioRepo;
    private readonly IOptionTransactionRepository _optionRepo;
    private readonly ITransactionValidator _validator;
    private readonly ILogger<ImportService> _logger;
    private readonly IBalanceService? _balances;

    public ImportService(
        IBrokerImportService broker,
        ITransactionRepository transactionRepo,
        IPortfolioRepository portfolioRepo,
        IOptionTransactionRepository optionRepo,
        ITransactionValidator validator,
        ILogger<ImportService> logger,
        IBalanceService? balances = null)
    {
        this._broker = broker ?? throw new ArgumentNullException(nameof(broker));
        this._transactionRepo = transactionRepo ?? throw new ArgumentNullException(nameof(transactionRepo));
        this._portfolioRepo = portfolioRepo ?? throw new ArgumentNullException(nameof(portfolioRepo));
        this._optionRepo = optionRepo ?? throw new ArgumentNullException(nameof(optionRepo));
        this._validator = validator ?? throw new ArgumentNullException(nameof(validator));
        this._logger = logger ?? throw new ArgumentNullException(nameof(logger));
        this._balances = balances;
    }

    /// <summary>
    /// Parses, validates and deduplicates the CSV files of the given folders.
    /// With <paramref name="dryRun"/> the persistence phase is skipped entirely, so the
    /// returned result describes what an import would do without touching the stores.
    /// </summary>
    public async Task<ImportResult> ImportFromFoldersAsync(IEnumerable<string> folderPaths, bool dryRun = false)
    {
        ImportResult result = new ImportResult();

        // Batch in memory, then persist once. Per-row AddOrUpdate rewrites the full JSON file
        // each time and times out HttpClient (~100s) on ~2k-row imports.
        List<Domain.Entities.Transaction> pendingTransactions = new List<Domain.Entities.Transaction>();
        List<Domain.Entities.AssetTransaction> pendingAssets = new List<Domain.Entities.AssetTransaction>();
        List<Domain.Entities.OptionTransaction> pendingOptions = new List<Domain.Entities.OptionTransaction>();

        // Rows already persisted are skipped so re-importing the same file never duplicates lots.
        // The fingerprint is content-based because GUIDs are regenerated on every parse and
        // therefore cannot identify a lot across imports.
        HashSet<AssetTransactionFingerprint> persistedAssetFingerprints = new(
            this._portfolioRepo.GetAllTransactions().Select(t => t.GetFingerprint()));
        HashSet<Domain.Entities.AssetTransaction> skippedAssets = new();

        // The files whose balance column is read once the transactions are persisted.
        List<(string Path, string Source)> balanceFiles = new();

        foreach (string folderPath in folderPaths)
        {
            if (!Directory.Exists(folderPath))
            {
                result.Errors.Add($"Folder not found: {folderPath}");
                this._logger.LogWarning("Folder not found: {FolderPath}", folderPath);
                continue;
            }

            string[] csvFiles = Directory.GetFiles(folderPath, "*.csv", SearchOption.AllDirectories);

            foreach (string csvFile in csvFiles)
            {
                try
                {
                    this._logger.LogInformation("Processing: {CsvFile}", csvFile);
                    string source = Path.GetFileName(csvFile);

                    if (folderPath.Contains("CORPORATE", StringComparison.OrdinalIgnoreCase))
                    {
                        List<Domain.Entities.AssetTransaction> parsedCorporate =
                            (await this._broker.ParseCorporateActionsAsync(csvFile)).ToList();
                        List<Domain.Entities.AssetTransaction> freshCorporate =
                            NonDuplicateRows(parsedCorporate, persistedAssetFingerprints, skippedAssets).ToList();
                        foreach (Domain.Entities.AssetTransaction tx in freshCorporate)
                        {
                            tx.SetSource(source);
                            ValidationResult vr = this._validator.Validate(tx);
                            result.ValidationErrors.AddRange(vr.Errors);
                            result.ValidationWarnings.AddRange(vr.Warnings);
                            if (vr.IsValid)
                            {
                                pendingAssets.Add(tx);
                            }
                        }

                        result.AssetTransactions.AddRange(freshCorporate);
                    }
                    else
                    {
                        (IEnumerable<Domain.Entities.Transaction> transactions, IEnumerable<Domain.Entities.AssetTransaction> assetTransactions, IEnumerable<Domain.Entities.OptionTransaction> optionTransactions) =
                            await this._broker.ParseAllAsync(csvFile);

                        foreach (Domain.Entities.Transaction tx in transactions)
                        {
                            tx.SetSource(source);
                            ValidationResult vr = this._validator.Validate(tx);
                            result.ValidationErrors.AddRange(vr.Errors);
                            result.ValidationWarnings.AddRange(vr.Warnings);
                            if (vr.IsValid)
                            {
                                pendingTransactions.Add(tx);
                            }
                        }

                        List<Domain.Entities.AssetTransaction> freshAssets =
                            NonDuplicateRows(assetTransactions, persistedAssetFingerprints, skippedAssets).ToList();
                        foreach (Domain.Entities.AssetTransaction tx in freshAssets)
                        {
                            tx.SetSource(source);
                            ValidationResult vr = this._validator.Validate(tx);
                            result.ValidationErrors.AddRange(vr.Errors);
                            result.ValidationWarnings.AddRange(vr.Warnings);
                            if (vr.IsValid)
                            {
                                pendingAssets.Add(tx);
                            }
                        }

                        foreach (Domain.Entities.OptionTransaction tx in optionTransactions)
                        {
                            tx.Transaction.SetSource(source);
                            pendingOptions.Add(tx);
                        }

                        balanceFiles.Add((csvFile, source));
                        result.Transactions.AddRange(transactions);
                        result.AssetTransactions.AddRange(freshAssets);
                        result.OptionTransactions.AddRange(optionTransactions);
                    }

                    result.FilesProcessed++;
                }
                catch (Exception ex)
                {
                    result.Errors.Add($"Error processing {csvFile}: {ex.Message}");
                    this._logger.LogError(ex, "Failed to process {CsvFile}", csvFile);
                }
            }
        }

        // Every target is read before the first write, so an unreadable file stops the import as a whole.
        // The portfolio was already read above, and transactions are read right before being written.
        if (!dryRun && pendingOptions.Count > 0)
        {
            _ = this._optionRepo.GetAll();
        }

        if (!dryRun && this._balances is not null && balanceFiles.Count > 0)
        {
            this._balances.EnsureReadable();
        }

        // Dry run stops here: the pending batches above describe what an import would do,
        // and the duplicate/skip counters are already computed, so nothing else is needed.
        // Each file is merged in one operation, over what it holds at that moment: rows written by
        // other requests while the files were being parsed are kept.
        if (!dryRun && pendingTransactions.Count > 0)
        {
            this._transactionRepo.Modify(merged =>
            {
                HashSet<(string ExternalKey, FxLeg? Leg, string Currency, decimal Amount, DateTime Date)> seenFxLegs = new(
                    merged.Where(IsFxLeg).Select(ToFxLegKey));

                foreach (Domain.Entities.Transaction tx in pendingTransactions)
                {
                    if (IsFxLeg(tx) && !seenFxLegs.Add(ToFxLegKey(tx)))
                    {
                        continue;
                    }

                    merged.Add(tx);
                }

                return true;
            });
        }

        if (!dryRun && pendingAssets.Count > 0)
        {
            this._portfolioRepo.Modify(mergedAssets =>
            {
                // The same lot may have been stored since the fingerprints were read.
                HashSet<AssetTransactionFingerprint> storedFingerprints = new(mergedAssets.Select(t => t.GetFingerprint()));
                Dictionary<Guid, int> assetIndexById = new Dictionary<Guid, int>(mergedAssets.Count);
                for (int i = 0; i < mergedAssets.Count; i++)
                {
                    assetIndexById[mergedAssets[i].Transaction.Id] = i;
                }

                foreach (Domain.Entities.AssetTransaction tx in pendingAssets)
                {
                    if (storedFingerprints.Contains(tx.GetFingerprint()))
                    {
                        skippedAssets.Add(tx);
                        result.AssetTransactions.Remove(tx);
                        continue;
                    }

                    Guid id = tx.Transaction.Id;
                    if (assetIndexById.TryGetValue(id, out int index))
                    {
                        mergedAssets[index] = tx;
                    }
                    else
                    {
                        assetIndexById[id] = mergedAssets.Count;
                        mergedAssets.Add(tx);
                    }
                }

                return true;
            });
        }

        if (!dryRun && pendingOptions.Count > 0)
        {
            this._optionRepo.Modify(storedOptions =>
            {
                storedOptions.AddRange(pendingOptions);
                return true;
            });
        }

        result.SkippedAssetTransactions = skippedAssets.Count;

        // The balances of the files come after the transactions: a file whose balances cannot be read
        // still has its transactions imported, and says so. Files without a balance column report nothing.
        if (this._balances is not null)
        {
            foreach ((string path, string source) in balanceFiles)
            {
                try
                {
                    BalanceImportDto? balance = await this._balances.ImportFileAsync(path, source, dryRun);
                    if (balance is not null)
                    {
                        result.Balances.Add(balance);
                    }
                }
                catch (Exception ex)
                {
                    result.Errors.Add($"Error reading the balances of {path}: {ex.Message}");
                    this._logger.LogError(ex, "Failed to read the balances of {CsvFile}", path);
                }
            }
        }

        return result;
    }

    private static IEnumerable<Domain.Entities.AssetTransaction> NonDuplicateRows(
        IEnumerable<Domain.Entities.AssetTransaction> parsed,
        HashSet<AssetTransactionFingerprint> persistedFingerprints,
        HashSet<Domain.Entities.AssetTransaction> skipped)
    {
        foreach (Domain.Entities.AssetTransaction tx in parsed)
        {
            if (persistedFingerprints.Contains(tx.GetFingerprint()))
            {
                skipped.Add(tx);
            }
            else
            {
                yield return tx;
            }
        }
    }

    private static bool IsFxLeg(Domain.Entities.Transaction tx) =>
        tx.Category == TransactionCategory.FX_CONVERSION && tx.FxPairId is not null && tx.FxLeg is not null;

    private static (string ExternalKey, FxLeg? Leg, string Currency, decimal Amount, DateTime Date) ToFxLegKey(Domain.Entities.Transaction tx) =>
        (
            tx.FxExternalKey ?? string.Empty,
            tx.FxLeg,
            tx.Money.Currency,
            tx.Money.Amount,
            tx.Date.Date);

    private static int DeduplicateByFingerprint(
        List<Domain.Entities.Transaction> candidates,
        out List<Domain.Entities.Transaction> deduped)
    {
        HashSet<TransactionFingerprint> seen = new HashSet<TransactionFingerprint>();
        deduped = new List<Domain.Entities.Transaction>(candidates.Count);
        int skipped = 0;

        foreach (Domain.Entities.Transaction tx in candidates)
        {
            if (seen.Add(tx.GetFingerprint()))
            {
                deduped.Add(tx);
            }
            else
            {
                skipped++;
            }
        }

        return skipped;
    }
}
