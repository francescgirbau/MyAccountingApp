using MyAccountingApp.Core.Vault;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Interfaces;

namespace MyAccountingApp.Core.Persistence;

/// <summary>
/// Repository that combines in-memory and JSON-backed storage for currency conversions.
/// Writes reach the file first, so a failed write (e.g. a locked vault) leaves memory
/// untouched. Access is synchronized because background syncs run alongside requests.
/// </summary>
public class CompositeConversionRepository : IConversionRepository
{
    private readonly InMemoryConversionRepository _memoryRepo;
    private readonly JsonConversionRepository _jsonRepo;
    private readonly object _sync = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="CompositeConversionRepository"/> class.
    /// Loads existing conversions from the JSON file into memory.
    /// </summary>
    /// <param name="jsonPath">The path to the JSON file for persistent storage.</param>
    /// <param name="vaultService">Optional vault service for encryption.</param>
    public CompositeConversionRepository(string jsonPath, IVaultService? vaultService = null)
    {
        this._jsonRepo = new JsonConversionRepository(jsonPath, vaultService);
        this._memoryRepo = new InMemoryConversionRepository();

        try
        {
            List<Conversion> conversions = this._jsonRepo.GetAll().ToList();
            this._memoryRepo.Initialize(conversions);
        }
        catch (InvalidOperationException)
        {
            // Vault is locked at startup: memory stays empty until the vault is unlocked and Reload is called.
            this._memoryRepo.Initialize(Enumerable.Empty<Conversion>());
        }
    }

    /// <summary>
    /// Reloads all conversions from the JSON repository into memory.
    /// </summary>
    /// <remarks>Requires the vault to be unlocked when encryption is enabled.</remarks>
    public void Reload()
    {
        lock (this._sync)
        {
            List<Conversion> conversions = this._jsonRepo.GetAll().ToList();
            this._memoryRepo.Initialize(conversions);
        }
    }

    /// <summary>
    /// Clears all conversions from memory.
    /// </summary>
    public void Clear()
    {
        lock (this._sync)
        {
            this._memoryRepo.Initialize(Enumerable.Empty<Conversion>());
        }
    }

    /// <summary>
    /// Adds a conversion to both JSON and in-memory repositories.
    /// </summary>
    /// <param name="conversion">The conversion to add.</param>
    public void AddOrUpdate(Conversion conversion)
    {
        lock (this._sync)
        {
            this._jsonRepo.AddOrUpdate(conversion);
            this._memoryRepo.AddOrUpdate(conversion);
        }
    }

    /// <summary>
    /// Gets all conversions from the in-memory repository.
    /// </summary>
    /// <returns>A snapshot of all conversions.</returns>
    public IEnumerable<Conversion> GetAll()
    {
        lock (this._sync)
        {
            return this._memoryRepo.GetAll().ToList();
        }
    }

    /// <summary>
    /// Gets the conversion for the specified date from the in-memory repository.
    /// </summary>
    /// <param name="date">The date of the conversion.</param>
    /// <returns>The conversion if found; otherwise, null.</returns>
    public Conversion? GetByDate(DateTime date)
    {
        lock (this._sync)
        {
            return this._memoryRepo.GetByDate(date);
        }
    }

    /// <summary>
    /// Gets the most recent conversion on or before the specified date from the in-memory repository.
    /// </summary>
    /// <param name="date">The upper bound for the conversion date.</param>
    /// <returns>The latest conversion on or before the date; otherwise, null.</returns>
    public Conversion? GetLatestOnOrBefore(DateTime date)
    {
        lock (this._sync)
        {
            return this._memoryRepo.GetLatestOnOrBefore(date);
        }
    }

    /// <summary>
    /// Initializes the repositories with the provided collection of conversions.
    /// <param name="conversions">The list of conversions.</param>
    /// </summary>
    public void Initialize(IEnumerable<Conversion> conversions)
    {
        lock (this._sync)
        {
            List<Conversion> snapshot = conversions.ToList();
            this._jsonRepo.Initialize(snapshot);
            this._memoryRepo.Initialize(snapshot);
        }
    }
}
