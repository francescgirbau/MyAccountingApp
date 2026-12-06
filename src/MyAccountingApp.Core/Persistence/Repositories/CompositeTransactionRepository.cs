using Microsoft.Extensions.Logging;
using MyAccountingApp.Core.Vault;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Interfaces;

namespace MyAccountingApp.Core.Persistence;

/// <summary>
/// Repository that combines in-memory and JSON-backed transaction storage.
/// It is the single point of exclusion of the file: every operation is synchronized and reads
/// return snapshots. Writes reach the file first, so a failed write leaves memory untouched.
/// </summary>
public class CompositeTransactionRepository : ITransactionRepository
{
    private readonly InMemoryTransactionRepository _memoryRepo;
    private readonly JsonTransactionRepository _jsonRepo;
    private readonly FileBackedMemory _memory;
    private readonly object _sync = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="CompositeTransactionRepository"/> class.
    /// </summary>
    /// <param name="jsonPath">The path to the JSON file for persistent storage.</param>
    /// <param name="vaultService">Optional vault service for encryption.</param>
    /// <param name="logger">Optional logger, warned when a truncated file is repaired.</param>
    public CompositeTransactionRepository(string jsonPath, IVaultService? vaultService = null, ILogger? logger = null)
    {
        this._jsonRepo = new JsonTransactionRepository(jsonPath, vaultService, logger);
        this._memoryRepo = new InMemoryTransactionRepository();
        this._memory = new FileBackedMemory(() => this._memoryRepo.Initialize(this._jsonRepo.GetAll()));
        this._memory.LoadAtStartup();
    }

    /// <summary>
    /// Reloads all transactions from the JSON repository into memory.
    /// </summary>
    /// <remarks>Requires the vault to be unlocked when encryption is enabled.</remarks>
    public void Reload()
    {
        lock (this._sync)
        {
            this._memory.Load();
        }
    }

    /// <summary>
    /// Clears all transactions from memory.
    /// </summary>
    public void Clear()
    {
        lock (this._sync)
        {
            this._memory.Forget();
            this._memoryRepo.Initialize(Enumerable.Empty<Transaction>());
        }
    }

    /// <summary>
    /// Adds a transaction to both in-memory and JSON repositories.
    /// </summary>
    /// <param name="transaction">The transaction to add.</param>
    public void AddOrUpdate(Transaction transaction)
    {
        lock (this._sync)
        {
            this._memory.EnsureLoaded();
            this._jsonRepo.AddOrUpdate(transaction);
            this._memoryRepo.AddOrUpdate(transaction);
        }
    }

    /// <summary>
    /// Deletes a transaction from both in-memory and JSON repositories.
    /// </summary>
    /// <param name="transaction">The ID of the transaction to delete.</param>
    /// <returns>True if the transaction was found and removed; otherwise, false.</returns>
    public bool Delete(Transaction transaction)
    {
        lock (this._sync)
        {
            this._memory.EnsureLoaded();
            this._jsonRepo.Delete(transaction);
            return this._memoryRepo.Delete(transaction);
        }
    }

    /// <summary>
    /// Gets all transactions from the in-memory repository.
    /// </summary>
    /// <returns>A snapshot of all transactions.</returns>
    public IEnumerable<Transaction> GetAll()
    {
        lock (this._sync)
        {
            this._memory.EnsureLoaded();
            return this._memoryRepo.GetAll().ToList();
        }
    }

    /// <inheritdoc/>
    public int DeleteByYear(int year)
    {
        lock (this._sync)
        {
            this._memory.EnsureLoaded();
            int jsonRemoved = this._jsonRepo.DeleteByYear(year);
            int memoryRemoved = this._memoryRepo.DeleteByYear(year);
            return Math.Max(jsonRemoved, memoryRemoved);
        }
    }

    /// <summary>
    /// Initializes the repositories with the provided collection of transactions.
    /// </summary>
    /// <remarks>This method initializes both the in-memory and JSON-based repositories with the same set of
    /// transactions. Ensure that the provided collection contains all necessary transactions before calling this
    /// method.</remarks>
    /// <param name="transactions">A collection of <see cref="Transaction"/> objects to be used for initialization. Cannot be null.</param>
    public void Initialize(IEnumerable<Transaction> transactions)
    {
        lock (this._sync)
        {
            // The file goes first, so a refused write leaves memory untouched.
            this._memory.EnsureLoaded();
            List<Transaction> snapshot = transactions.ToList();
            this._jsonRepo.Initialize(snapshot);
            this._memoryRepo.Initialize(snapshot);
        }
    }

    /// <inheritdoc/>
    public void Modify(Func<List<Transaction>, bool> change)
    {
        lock (this._sync)
        {
            this._memory.EnsureLoaded();

            // The change works on rows read from the file, never on the ones held in memory: a refused
            // write leaves memory as it was, and nobody sees a row half changed.
            List<Transaction>? stored = null;
            this._jsonRepo.Modify(rows =>
            {
                if (!change(rows))
                {
                    return false;
                }

                stored = rows;
                return true;
            });

            if (stored is not null)
            {
                this._memoryRepo.Initialize(stored);
            }
        }
    }
}
