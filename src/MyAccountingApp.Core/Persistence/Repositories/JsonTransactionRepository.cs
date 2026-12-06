using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using MyAccountingApp.Core.Vault;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Interfaces;

namespace MyAccountingApp.Core.Persistence;

/// <summary>
/// File-backed transaction storage. It is not synchronized: <see cref="CompositeTransactionRepository"/>
/// is the single point of exclusion of the file.
/// </summary>
public class JsonTransactionRepository : ITransactionRepository
{
    private readonly string _filePath;
    private readonly IVaultService? _vaultService;
    private readonly ILogger? _logger;

    public JsonTransactionRepository(string filePath, IVaultService? vaultService = null, ILogger? logger = null)
    {
        this._filePath = filePath;
        this._vaultService = vaultService;
        this._logger = logger;
    }

    public void AddOrUpdate(Transaction transaction)
    {
        List<Transaction> transactions = this.GetAll().ToList();
        transactions.RemoveAll(tx => tx.Id == transaction.Id);
        transactions.Add(transaction);
        this.WriteAll(transactions);
    }

    public bool Delete(Transaction transaction)
    {
        List<Transaction> transactions = this.GetAll().ToList();

        if (!transactions.Any(tx => tx.Id == transaction.Id))
        {
            return false;
        }

        transactions.RemoveAll(tx => tx.Id == transaction.Id);
        this.WriteAll(transactions);

        return true;
    }

    public IEnumerable<Transaction> GetAll()
    {
        JsonSerializerOptions options = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            Converters = { new JsonStringEnumConverter() },
        };

        List<Transaction> transactions = DataFile.LoadRowsRepairingTruncation<Transaction>(
            this._filePath, this._vaultService, options, this.WriteAll, this._logger);

        var seen = new HashSet<Guid>();
        var deduplicated = new List<Transaction>(transactions.Count);
        for (int i = transactions.Count - 1; i >= 0; i--)
        {
            if (seen.Add(transactions[i].Id))
            {
                deduplicated.Add(transactions[i]);
            }
        }

        deduplicated.Reverse();
        if (deduplicated.Count != transactions.Count)
        {
            this.WriteAll(deduplicated);
        }

        return deduplicated;
    }

    public int DeleteByYear(int year)
    {
        List<Transaction> transactions = this.GetAll().ToList();
        int removed = transactions.RemoveAll(tx => tx.Date.Year == year);
        if (removed > 0)
        {
            this.WriteAll(transactions);
        }

        return removed;
    }

    public void Initialize(IEnumerable<Transaction> transactions)
    {
        // Replacing everything still requires reading first: an unreadable file is never overwritten.
        _ = this.GetAll();
        this.WriteAll(transactions);
    }

    /// <inheritdoc/>
    public void Modify(Func<List<Transaction>, bool> change)
    {
        List<Transaction> transactions = this.GetAll().ToList();
        if (change(transactions))
        {
            this.WriteAll(transactions);
        }
    }

    private void WriteAll(IEnumerable<Transaction> transactions)
    {
        JsonSerializerOptions options = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };
        string json = JsonSerializer.Serialize(transactions, options);
        EncryptedJsonFileStorage.WriteText(this._filePath, json, this._vaultService);
    }
}
