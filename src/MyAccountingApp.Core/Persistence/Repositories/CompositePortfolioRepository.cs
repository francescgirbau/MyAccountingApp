using Microsoft.Extensions.Logging;
using MyAccountingApp.Core.Vault;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Interfaces;

namespace MyAccountingApp.Core.Persistence
{
    public class CompositePortfolioRepository : IPortfolioRepository
    {
        private readonly InMemoryPortfolioRepository _memoryRepo;
        private readonly JsonPortfolioRepository _jsonRepo;
        private readonly FileBackedMemory _memory;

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
            this._memory.Load();
        }

        /// <summary>
        /// Clears all asset transactions from memory.
        /// </summary>
        public void Clear()
        {
            this._memory.Forget();
            this._memoryRepo.Initialize(Enumerable.Empty<AssetTransaction>());
        }

        public void AddOrUpdate(AssetTransaction assetTransaction)
        {
            this._memory.EnsureLoaded();
            this._jsonRepo.AddOrUpdate(assetTransaction);
            this._memoryRepo.AddOrUpdate(assetTransaction);
        }

        public bool Delete(Guid transactionId)
        {
            this._memory.EnsureLoaded();
            this._jsonRepo.Delete(transactionId);
            return this._memoryRepo.Delete(transactionId);
        }

        public IEnumerable<AssetTransaction> GetAssetTransactions(string symbol)
        {
            this._memory.EnsureLoaded();
            return this._memoryRepo.GetAssetTransactions(symbol);
        }

        public IEnumerable<AssetTransaction> GetAllTransactions()
        {
            this._memory.EnsureLoaded();
            return this._memoryRepo.GetAllTransactions();
        }

        public void Initialize(IEnumerable<AssetTransaction> transactions)
        {
            // The file goes first, so a refused write leaves memory untouched.
            this._memory.EnsureLoaded();
            List<AssetTransaction> snapshot = transactions.ToList();
            this._jsonRepo.Initialize(snapshot);
            this._memoryRepo.Initialize(snapshot);
        }

        public int DeleteByYear(int year)
        {
            this._memory.EnsureLoaded();
            int jsonRemoved = this._jsonRepo.DeleteByYear(year);
            int memoryRemoved = this._memoryRepo.DeleteByYear(year);
            return Math.Max(jsonRemoved, memoryRemoved);
        }
    }
}
