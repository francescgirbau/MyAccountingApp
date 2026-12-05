using MyAccountingApp.Core.Vault;

namespace MyAccountingApp.TestUtilities.Fakes;

/// <summary>
/// Unlocked vault that does not encrypt, used to interleave a competing operation right after a
/// repository has read its file and before it writes it back.
/// </summary>
public sealed class InterleavingVaultService : IVaultService
{
    /// <summary>
    /// Gets the interleaving triggered by every decryption.
    /// </summary>
    public Interleaving Interleaving { get; } = new();

    /// <inheritdoc/>
    public bool IsEnabled => true;

    /// <inheritdoc/>
    public bool IsInitialized => true;

    /// <inheritdoc/>
    public bool IsUnlocked => true;

    /// <inheritdoc/>
    public void Initialize(string password)
    {
    }

    /// <inheritdoc/>
    public bool Unlock(string password) => true;

    /// <inheritdoc/>
    public void Lock()
    {
    }

    /// <inheritdoc/>
    public byte[] Encrypt(byte[] plaintext) => plaintext;

    /// <inheritdoc/>
    public byte[] Decrypt(byte[] ciphertext)
    {
        this.Interleaving.OnRead();
        return ciphertext;
    }
}
