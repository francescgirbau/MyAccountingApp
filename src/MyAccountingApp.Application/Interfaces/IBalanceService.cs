using MyAccountingApp.Contracts;

namespace MyAccountingApp.Application.Interfaces;

/// <summary>
/// The real balance of cash and brokerage accounts (checkpoints, typed in or read from a bank file), the balance the
/// transactions add up to, and the warnings when they differ. A checkpoint is a fact; the calculated
/// balance is derived and never stored.
/// </summary>
public interface IBalanceService
{
    /// <summary>Reads the balances of an account on a day, with every checkpoint it has.</summary>
    /// <param name="accountId">The account.</param>
    /// <param name="asOf">The day.</param>
    /// <returns>The balances, or null when the account does not exist.</returns>
    AccountBalanceDto? GetAccountBalance(Guid accountId, DateTime asOf);

    /// <summary>Creates a manual checkpoint.</summary>
    /// <param name="accountId">The account; it must be a cash or brokerage account (or a property, liability or crypto account, for a value).</param>
    /// <param name="request">The day, the balance, the currency and the note.</param>
    /// <returns>The new checkpoint, or null when the account does not exist.</returns>
    /// <exception cref="ArgumentException">A field is not valid, the account cannot keep balances, or the day and currency already have a manual checkpoint.</exception>
    BalanceCheckpointDto? CreateCheckpoint(Guid accountId, SaveBalanceCheckpointRequest request);

    /// <summary>Replaces the fields of a manual checkpoint.</summary>
    /// <param name="id">The checkpoint.</param>
    /// <param name="request">The new fields.</param>
    /// <returns>The checkpoint, or null when it does not exist.</returns>
    /// <exception cref="ArgumentException">A field is not valid, the checkpoint was read from a file, or the day and currency already have a manual checkpoint.</exception>
    BalanceCheckpointDto? UpdateCheckpoint(Guid id, SaveBalanceCheckpointRequest request);

    /// <summary>Deletes a checkpoint.</summary>
    /// <param name="id">The checkpoint.</param>
    /// <returns>True when deleted, false when it does not exist.</returns>
    bool DeleteCheckpoint(Guid id);

    /// <summary>Lists a <c>BALANCE_MISMATCH</c> warning for each checkpoint the transactions do not add up to.</summary>
    /// <returns>The warnings, the oldest day first.</returns>
    IReadOnlyList<ValidationError> GetMismatchWarnings();

    /// <summary>
    /// Reads the balance column of a bank file and stores the checkpoints it carries that are not stored yet:
    /// one per account, currency and day, with origin <c>Csv</c>. It never touches a transaction. The account is
    /// the one the source rules assign to the file name.
    /// </summary>
    /// <param name="filePath">The file.</param>
    /// <param name="source">The name the rules look at, as the transactions of the file carry it.</param>
    /// <param name="dryRun">When true nothing is stored: the result tells what would be.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>What the file contributes, or null when its format carries no balance.</returns>
    Task<BalanceImportDto?> ImportFileAsync(string filePath, string source, bool dryRun, CancellationToken cancellationToken = default);

    /// <summary>Reads the checkpoints file, so that an unreadable one stops an operation before it writes anything else.</summary>
    void EnsureReadable();
}
