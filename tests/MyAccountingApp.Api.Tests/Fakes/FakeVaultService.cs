using MyAccountingApp.Core.Vault;

namespace MyAccountingApp.Api.Tests.Fakes;

/// <summary>
/// Initialized vault whose lock state is driven directly by the test.
/// </summary>
public sealed class FakeVaultService : IVaultService
{
    public bool IsEnabled => true;

    public bool IsInitialized => true;

    public bool IsUnlocked { get; private set; }

    public void Initialize(string password) => this.IsUnlocked = true;

    public bool Unlock(string password)
    {
        this.IsUnlocked = true;
        return true;
    }

    public void Lock() => this.IsUnlocked = false;

    public byte[] Encrypt(byte[] plaintext) => plaintext;

    public byte[] Decrypt(byte[] ciphertext) => ciphertext;
}
