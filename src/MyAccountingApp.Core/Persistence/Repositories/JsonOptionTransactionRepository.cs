namespace MyAccountingApp.Core.Persistence;
using System.Text.Json;
using MyAccountingApp.Core.Vault;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Interfaces;

/// <summary>
/// File-backed option transaction storage. It is the single point of exclusion of the file: every
/// operation, reads included, is synchronized.
/// </summary>
public class JsonOptionTransactionRepository : IOptionTransactionRepository
{
    private readonly string filePath;
    private readonly IVaultService? _vaultService;
    private readonly object _sync = new();

    public JsonOptionTransactionRepository(string filePath, IVaultService? vaultService = null)
    {
        this.filePath = filePath;
        this._vaultService = vaultService;
    }

    public IEnumerable<OptionTransaction> GetAll()
    {
        lock (this._sync)
        {
            return DataFile.LoadRows<OptionTransaction>(this.filePath, this._vaultService);
        }
    }

    public void Add(OptionTransaction transaction)
    {
        lock (this._sync)
        {
            List<OptionTransaction> transactions = this.GetAll().ToList();
            transactions.Add(transaction);
            this.WriteAll(transactions);
        }
    }

    public void Update(OptionTransaction transaction)
    {
        lock (this._sync)
        {
            List<OptionTransaction> transactions = this.GetAll().ToList();
            int index = transactions.FindIndex(t => t.Transaction.Id == transaction.Transaction.Id);
            if (index >= 0)
            {
                transactions[index] = transaction;
                this.WriteAll(transactions);
            }
        }
    }

    public bool Delete(Guid id)
    {
        lock (this._sync)
        {
            List<OptionTransaction> transactions = this.GetAll().ToList();
            int removed = transactions.RemoveAll(t => t.Transaction.Id == id);
            if (removed > 0)
            {
                this.WriteAll(transactions);
            }

            return removed > 0;
        }
    }

    public int DeleteByYear(int year)
    {
        lock (this._sync)
        {
            List<OptionTransaction> transactions = this.GetAll().ToList();
            int removed = transactions.RemoveAll(t => t.Transaction.Date.Year == year);
            if (removed > 0)
            {
                this.WriteAll(transactions);
            }

            return removed;
        }
    }

    public void Initialize(IEnumerable<OptionTransaction> transactions)
    {
        lock (this._sync)
        {
            // Replacing everything still requires reading first: an unreadable file is never overwritten.
            _ = this.GetAll();
            this.WriteAll(transactions.ToList());
        }
    }

    /// <inheritdoc/>
    public void Modify(Func<List<OptionTransaction>, bool> change)
    {
        lock (this._sync)
        {
            List<OptionTransaction> transactions = this.GetAll().ToList();
            if (change(transactions))
            {
                this.WriteAll(transactions);
            }
        }
    }

    private void WriteAll(List<OptionTransaction> transactions)
    {
        string? dir = Path.GetDirectoryName(this.filePath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
        {
            Directory.CreateDirectory(dir);
        }

        string json = JsonSerializer.Serialize(transactions, new JsonSerializerOptions { WriteIndented = true });
        EncryptedJsonFileStorage.WriteText(this.filePath, json, this._vaultService);
    }
}
