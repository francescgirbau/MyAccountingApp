using Microsoft.Extensions.Logging;
using MyAccountingApp.Core.Vault;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Interfaces;

namespace MyAccountingApp.Core.Persistence;

/// <summary>
/// Repository that combines in-memory and JSON-backed transaction storage.
/// </summary>
public class CompositeTransactionRepository : ITransactionRepository
{
    private readonly InMemoryTransactionRepository _memoryRepo;
    private readonly JsonTransactionRepository _jsonRepo;
    private readonly FileBackedMemory _memory;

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
        this._memory.Load();
    }

    /// <summary>
    /// Clears all transactions from memory.
    /// </summary>
    public void Clear()
    {
        this._memory.Forget();
        this._memoryRepo.Initialize(Enumerable.Empty<Transaction>());
    }

    /// <summary>
    /// Adds a transaction to both in-memory and JSON repositories.
    /// </summary>
    /// <param name="transaction">The transaction to add.</param>
    public void AddOrUpdate(Transaction transaction)
    {
        this._memory.EnsureLoaded();
        this._jsonRepo.AddOrUpdate(transaction);
        this._memoryRepo.AddOrUpdate(transaction);
    }

    /// <summary>
    /// Deletes a transaction from both in-memory and JSON repositories.
    /// </summary>
    /// <param name="transaction">The ID of the transaction to delete.</param>
    /// <returns>True if the transaction was found and removed; otherwise, false.</returns>
    public bool Delete(Transaction transaction)
    {
        this._memory.EnsureLoaded();
        this._jsonRepo.Delete(transaction);
        return this._memoryRepo.Delete(transaction);
    }

    /// <summary>
    /// Gets all transactions from the in-memory repository.
    /// </summary>
    /// <returns>An enumerable of all transactions.</returns>
    public IEnumerable<Transaction> GetAll()
    {
        this._memory.EnsureLoaded();
        return this._memoryRepo.GetAll();
    }

    /// <summary>
    /// Initializes the repositories with the provided collection of transactions.
    /// </summary>
    /// <remarks>This method initializes both the in-memory and JSON-based repositories with the same set of
    /// transactions. Ensure that the provided collection contains all necessary transactions before calling this
    /// method.</remarks>
    /// <param name="transactions">A collection of <see cref="Transaction"/> objects to be used for initialization. Cannot be null.</param>
    public int DeleteByYear(int year)
    {
        this._memory.EnsureLoaded();
        int jsonRemoved = this._jsonRepo.DeleteByYear(year);
        int memoryRemoved = this._memoryRepo.DeleteByYear(year);
        return Math.Max(jsonRemoved, memoryRemoved);
    }

    public void Initialize(IEnumerable<Transaction> transactions)
    {
        // The file goes first, so a refused write leaves memory untouched.
        this._memory.EnsureLoaded();
        List<Transaction> snapshot = transactions.ToList();
        this._jsonRepo.Initialize(snapshot);
        this._memoryRepo.Initialize(snapshot);
    }
}
