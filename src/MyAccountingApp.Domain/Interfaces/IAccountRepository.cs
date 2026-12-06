using MyAccountingApp.Domain.Entities;

namespace MyAccountingApp.Domain.Interfaces;

/// <summary>
/// Stores the accounts and their source rules.
/// </summary>
public interface IAccountRepository
{
    /// <summary>
    /// Reads the accounts and the rules.
    /// </summary>
    /// <returns>A copy: changing it does not change what is stored.</returns>
    AccountBook Get();

    /// <summary>
    /// Reads everything, applies a change and stores the result as one atomic operation:
    /// no other operation on the repository happens in between.
    /// </summary>
    /// <param name="change">
    /// Edits the book in place and returns true to store it. It must not write to the repository itself.
    /// When it returns false, or throws, nothing is stored.
    /// </param>
    void Modify(Func<AccountBook, bool> change);

    /// <summary>
    /// Replaces everything stored.
    /// </summary>
    /// <param name="book">The new content.</param>
    void Initialize(AccountBook book);
}
