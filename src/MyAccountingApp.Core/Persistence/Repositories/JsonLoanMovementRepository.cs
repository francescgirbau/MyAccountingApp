namespace MyAccountingApp.Core.Persistence;

using System.Text.Json;
using MyAccountingApp.Core.Vault;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Interfaces;

/// <summary>
/// File-backed loan movement storage. It is the single point of exclusion of the file: every operation,
/// reads included, is synchronized.
/// </summary>
public class JsonLoanMovementRepository : ILoanMovementRepository
{
    private readonly string filePath;
    private readonly IVaultService? _vaultService;
    private readonly object _sync = new();

    public JsonLoanMovementRepository(string filePath, IVaultService? vaultService = null)
    {
        this.filePath = filePath;
        this._vaultService = vaultService;
    }

    public IEnumerable<LoanMovement> GetAll()
    {
        lock (this._sync)
        {
            return DataFile.LoadRows<LoanMovement>(this.filePath, this._vaultService);
        }
    }

    public IEnumerable<LoanMovement> GetByLoan(Guid loanId) =>
        this.GetAll().Where(m => m.LoanId == loanId);

    public void Add(LoanMovement movement)
    {
        lock (this._sync)
        {
            List<LoanMovement> movements = this.GetAll().ToList();
            movements.Add(movement);
            this.WriteAll(movements);
        }
    }

    public void Update(LoanMovement movement)
    {
        lock (this._sync)
        {
            List<LoanMovement> movements = this.GetAll().ToList();
            int index = movements.FindIndex(m => m.Id == movement.Id);
            if (index >= 0)
            {
                movements[index] = movement;
                this.WriteAll(movements);
            }
        }
    }

    public bool Delete(Guid id)
    {
        lock (this._sync)
        {
            List<LoanMovement> movements = this.GetAll().ToList();
            int removed = movements.RemoveAll(m => m.Id == id);
            if (removed > 0)
            {
                this.WriteAll(movements);
            }

            return removed > 0;
        }
    }

    public int DeleteByYear(int year)
    {
        lock (this._sync)
        {
            List<LoanMovement> movements = this.GetAll().ToList();
            int removed = movements.RemoveAll(m => m.Transaction.Date.Year == year);
            if (removed > 0)
            {
                this.WriteAll(movements);
            }

            return removed;
        }
    }

    public void Initialize(IEnumerable<LoanMovement> movements)
    {
        lock (this._sync)
        {
            // Replacing everything still requires reading first: an unreadable file is never overwritten.
            _ = this.GetAll();
            this.WriteAll(movements.ToList());
        }
    }

    private void WriteAll(List<LoanMovement> movements)
    {
        string? dir = Path.GetDirectoryName(this.filePath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
        {
            Directory.CreateDirectory(dir);
        }

        string json = JsonSerializer.Serialize(movements, new JsonSerializerOptions { WriteIndented = true });
        EncryptedJsonFileStorage.WriteText(this.filePath, json, this._vaultService);
    }
}