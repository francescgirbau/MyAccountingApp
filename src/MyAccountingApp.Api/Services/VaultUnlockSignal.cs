using MyAccountingApp.Core.Vault;

namespace MyAccountingApp.Api.Services;

/// <summary>
/// Lets background services wait for the vault to be unlocked: they cannot read or
/// write any data while it is locked.
/// </summary>
public sealed class VaultUnlockSignal
{
    private readonly IVaultService _vault;
    private TaskCompletionSource _nextUnlock = NewSource();

    /// <summary>
    /// Initializes a new instance of the <see cref="VaultUnlockSignal"/> class.
    /// </summary>
    /// <param name="vault">The vault service.</param>
    public VaultUnlockSignal(IVaultService vault)
    {
        this._vault = vault;
    }

    /// <summary>
    /// Gets a value indicating whether the data files can be accessed: the vault is
    /// either not in use (disabled or not initialized) or unlocked.
    /// </summary>
    public bool IsStorageAccessible => !this._vault.IsInitialized || this._vault.IsUnlocked;

    /// <summary>
    /// Gets a task that completes on the next unlock. Read it before checking
    /// <see cref="IsStorageAccessible"/> so that an unlock in between is not lost.
    /// </summary>
    public Task NextUnlock => Volatile.Read(ref this._nextUnlock).Task;

    /// <summary>
    /// Wakes up everyone waiting for an unlock. Returns immediately: waiters resume on
    /// the thread pool, never on the caller's thread.
    /// </summary>
    public void NotifyUnlocked()
    {
        Interlocked.Exchange(ref this._nextUnlock, NewSource()).TrySetResult();
    }

    private static TaskCompletionSource NewSource() => new(TaskCreationOptions.RunContinuationsAsynchronously);
}
