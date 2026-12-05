using Microsoft.Extensions.Logging;
using MyAccountingApp.Core.Vault;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Interfaces;

namespace MyAccountingApp.Core.Persistence
{
    /// <summary>
    /// Repository that combines in-memory and JSON-backed portfolio storage.
    /// It is the single point of exclusion of the file: every operation is synchronized and reads
    /// return snapshots. Writes reach the file first, so a failed write leaves memory untouched.
    /// </summary>
    public class CompositePortfolioRepository : IPortfolioRepository
    {
        private readonly InMemoryPortfolioRepository _memoryRepo;
        private readonly JsonPortfolioRepository _jsonRepo;
        private readonly FileBackedMemory _memory;
        private readonly object _sync = new();

        public CompositePortfolioRepository(string jsonPath, IVaultService? vaultService = null, ILogger? logger = null)
        {
            this._jsonRepo = new JsonPortfolioRepository(jsonPath, vaultService, logger);
            this._memoryRepo = new InMemoryPortfolioRepository();
            this._memory = new FileBackedMemory(() => this._memoryRepo.Initialize(this._jsonRepo.GetAllTransactions()));
            this._memory.LoadAtStartup();
        }

        /// <summary>
        /// Reloads all asset transactions from the JSON repository into memory.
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
        /// Clears all asset transactions from memory.
        /// </summary>
        public void Clear()
        {
            lock (this._sync)
            {
                this._memory.Forget();
                this._memoryRepo.Initialize(Enumerable.Empty<AssetTransaction>());
            }
        }

        public void AddOrUpdate(AssetTransaction assetTransaction)
        {
            lock (this._sync)
            {
                this._memory.EnsureLoaded();
                this._jsonRepo.AddOrUpdate(assetTransaction);
                this._memoryRepo.AddOrUpdate(assetTransaction);
            }
        }

        public bool Delete(Guid transactionId)
        {
            lock (this._sync)
            {
                this._memory.EnsureLoaded();
                this._jsonRepo.Delete(transactionId);
                return this._memoryRepo.Delete(transactionId);
            }
        }

        public IEnumerable<AssetTransaction> GetAssetTransactions(string symbol)
        {
            lock (this._sync)
            {
                this._memory.EnsureLoaded();
                return this._memoryRepo.GetAssetTransactions(symbol).ToList();
            }
        }

        public IEnumerable<AssetTransaction> GetAllTransactions()
        {
            lock (this._sync)
            {
                this._memory.EnsureLoaded();
                return this._memoryRepo.GetAllTransactions().ToList();
            }
        }

        public void Initialize(IEnumerable<AssetTransaction> transactions)
        {
            lock (this._sync)
            {
                // The file goes first, so a refused write leaves memory untouched.
                this._memory.EnsureLoaded();
                List<AssetTransaction> snapshot = transactions.ToList();
                this._jsonRepo.Initialize(snapshot);
                this._memoryRepo.Initialize(snapshot);
            }
        }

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

        /// <inheritdoc/>
        public void Modify(Func<List<AssetTransaction>, bool> change)
        {
            lock (this._sync)
            {
                this._memory.EnsureLoaded();

                // The change works on rows read from the file, never on the ones held in memory: a refused
                // write leaves memory as it was, and nobody sees a row half changed.
                List<AssetTransaction>? stored = null;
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
}
