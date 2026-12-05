using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using MyAccountingApp.Core.Vault;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Interfaces;

namespace MyAccountingApp.Core.Persistence
{
    /// <summary>
    /// File-backed portfolio storage. It is not synchronized: <see cref="CompositePortfolioRepository"/>
    /// is the single point of exclusion of the file.
    /// </summary>
    public class JsonPortfolioRepository : IPortfolioRepository
    {
        private readonly string _filePath;
        private readonly IVaultService? _vaultService;
        private readonly ILogger? _logger;

        public JsonPortfolioRepository(string filePath, IVaultService? vaultService = null, ILogger? logger = null)
        {
            this._filePath = filePath;
            this._vaultService = vaultService;
            this._logger = logger;
        }

        public void AddOrUpdate(AssetTransaction assetTransaction)
        {
            List<AssetTransaction> transactions = this.GetAllTransactions().ToList();
            transactions.RemoveAll(t => t.Transaction.Id == assetTransaction.Transaction.Id);
            transactions.Add(assetTransaction);
            this.WriteAll(transactions);
        }

        public bool Delete(Guid transactionId)
        {
            List<AssetTransaction> transactions = this.GetAllTransactions().ToList();
            int removed = transactions.RemoveAll(t => t.Transaction.Id == transactionId);
            if (removed > 0)
            {
                this.WriteAll(transactions);
            }

            return removed > 0;
        }

        public IEnumerable<AssetTransaction> GetAssetTransactions(string symbol)
        {
            return this.GetAllTransactions()
                .Where(t => t.Symbol.Equals(symbol, StringComparison.OrdinalIgnoreCase));
        }

        public IEnumerable<AssetTransaction> GetAllTransactions()
        {
            JsonSerializerOptions options = new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                Converters = { new JsonStringEnumConverter() },
            };

            return DataFile.LoadRowsRepairingTruncation<AssetTransaction>(
                this._filePath, this._vaultService, options, this.WriteAll, this._logger);
        }

        public void Initialize(IEnumerable<AssetTransaction> transactions)
        {
            // Replacing everything still requires reading first: an unreadable file is never overwritten.
            _ = this.GetAllTransactions();
            this.WriteAll(transactions);
        }

        public int DeleteByYear(int year)
        {
            List<AssetTransaction> all = this.GetAllTransactions().ToList();
            int removed = all.RemoveAll(a => a.Transaction.Date.Year == year);
            if (removed > 0)
            {
                this.WriteAll(all);
            }

            return removed;
        }

        /// <inheritdoc/>
        public void Modify(Func<List<AssetTransaction>, bool> change)
        {
            List<AssetTransaction> transactions = this.GetAllTransactions().ToList();
            if (change(transactions))
            {
                this.WriteAll(transactions);
            }
        }

        private void WriteAll(IEnumerable<AssetTransaction> transactions)
        {
            JsonSerializerOptions options = new JsonSerializerOptions
            {
                WriteIndented = true,
                Converters = { new JsonStringEnumConverter() },
            };
            string json = JsonSerializer.Serialize(transactions, options);
            EncryptedJsonFileStorage.WriteText(this._filePath, json, this._vaultService);
        }
    }
}
