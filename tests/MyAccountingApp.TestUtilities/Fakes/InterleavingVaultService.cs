using MyAccountingApp.Core.Vault;

namespace MyAccountingApp.TestUtilities.Fakes;

/// <summary>
/// Unlocked vault that does not encrypt, used to interleave a competing operation right after a
/// repository has read its file and before it writes it back, or to make its writes fail.
/// </summary>
public sealed class InterleavingVaultService : IVaultService
{
    /// <summary>
    /// Gets the interleaving triggered by every decryption.
    /// </summary>
    public Interleaving Interleaving { get; } = new();

    /// <summary>
    /// Gets or sets a value indicating whether every write fails before touching the file.
    /// </summary>
    public bool FailWrites { get; set; }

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
    public byte[] Encrypt(byte[] plaintext) => this.FailWrites ? throw new IOException("The write failed.") : plaintext;

    /// <inheritdoc/>
    public byte[] Decrypt(byte[] ciphertext)
    {
        this.Interleaving.OnRead();
        return ciphertext;
    }
}
