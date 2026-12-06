using MyAccountingApp.Domain.Entities;

namespace MyAccountingApp.Domain.Interfaces;

public interface IOptionTransactionRepository
{
    IEnumerable<OptionTransaction> GetAll();

    void Add(OptionTransaction transaction);

    void Update(OptionTransaction transaction);

    bool Delete(Guid id);

    int DeleteByYear(int year);

    void Initialize(IEnumerable<OptionTransaction> transactions);

    /// <summary>
    /// Reads every option transaction, applies a change and stores the result as one atomic operation:
    /// no other operation on the repository happens in between.
    /// </summary>
    /// <param name="change">
    /// Edits the current rows in place and returns true to store them. It must not write to the
    /// repository itself. When it returns false, or the write fails, nothing is stored.
    /// </param>
    void Modify(Func<List<OptionTransaction>, bool> change);
}
