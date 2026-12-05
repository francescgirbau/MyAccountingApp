using MyAccountingApp.Domain.Entities;

namespace MyAccountingApp.Domain.Interfaces;

/// <summary>
/// Defines methods for storing and managing financial transactions.
/// </summary>
public interface ITransactionRepository
{
    /// <summary>
    /// Initializes the repository with a collection of transactions.
    /// </summary>
    /// <param name="transactions">The transaction to add.</param>
    public void Initialize(IEnumerable<Transaction> transactions);

    /// <summary>
    /// Adds or update a transaction to the repository.
    /// </summary>
    /// <param name="transaction">The transaction to add.</param>
    public void AddOrUpdate(Transaction transaction);

    /// <summary>
    /// Gets all transactions stored in the repository.
    /// </summary>
    /// <returns>An enumerable of all transactions.</returns>
    public IEnumerable<Transaction> GetAll();

    /// <summary>
    /// Deletes a transaction from the repository.
    /// </summary>
    /// <param name="transaction">The transaction to delete.</param>
    /// <returns>True if the transaction was found and removed; otherwise, false.</returns>
    public bool Delete(Transaction transaction);

    /// <summary>
    /// Deletes all transactions for the specified year.
    /// </summary>
    /// <param name="year">The year to delete transactions for.</param>
    /// <returns>The number of transactions deleted.</returns>
    public int DeleteByYear(int year);

    /// <summary>
    /// Reads every transaction, applies a change and stores the result as one atomic operation:
    /// no other operation on the repository happens in between.
    /// </summary>
    /// <param name="change">
    /// Edits the current rows in place and returns true to store them. It must not write to the
    /// repository itself. When it returns false, or the write fails, nothing is stored.
    /// </param>
    public void Modify(Func<List<Transaction>, bool> change);
}
