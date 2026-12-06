using MyAccountingApp.Domain.Entities;

namespace MyAccountingApp.Domain.Interfaces;

/// <summary>
/// Stores the balance checkpoints of every account.
/// </summary>
public interface IBalanceRepository
{
    /// <summary>
    /// Reads the checkpoints.
    /// </summary>
    /// <returns>A copy of the list: changing it does not change what is stored.</returns>
    IReadOnlyList<BalanceCheckpoint> GetAll();

    /// <summary>
    /// Reads everything, applies a change and stores the result as one atomic operation:
    /// no other operation on the repository happens in between.
    /// </summary>
    /// <param name="change">
    /// Edits the list in place and returns true to store it. It must not write to the repository itself.
    /// When it returns false, or throws, nothing is stored.
    /// </param>
    void Modify(Func<List<BalanceCheckpoint>, bool> change);

    /// <summary>
    /// Replaces everything stored.
    /// </summary>
    /// <param name="checkpoints">The new content.</param>
    void Initialize(IEnumerable<BalanceCheckpoint> checkpoints);
}
