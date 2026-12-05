using MyAccountingApp.Core.Persistence;
using MyAccountingApp.Core.Vault;

namespace MyAccountingApp.Core.Tests.Golden;

/// <summary>
/// Shared plumbing for the golden dataset tests: samples are fictitious JSON files copied from the
/// <c>Golden</c> folder into a temporary directory, plain or encrypted with a throwaway test vault.
/// </summary>
public abstract class GoldenTestBase : IDisposable
{
    protected const string VaultPassword = "golden-test-vault-password";

    private readonly string _tempDirectory;

    protected GoldenTestBase()
    {
        this._tempDirectory = Path.Combine(Path.GetTempPath(), "golden-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(this._tempDirectory);
    }

    public void Dispose()
    {
        if (Directory.Exists(this._tempDirectory))
        {
            Directory.Delete(this._tempDirectory, recursive: true);
        }

        GC.SuppressFinalize(this);
    }

    protected static string SamplePath(string repository, string sample) =>
        Path.Combine(AppContext.BaseDirectory, "Golden", repository, sample);

    protected string CopySample(string repository, string sample, string fileName)
    {
        string path = Path.Combine(this.CreateDirectory("data"), fileName);
        File.Copy(SamplePath(repository, sample), path);
        return path;
    }

    /// <summary>
    /// Copies a sample into a fresh data directory, encrypted when a vault is given.
    /// </summary>
    protected string CopySample(string repository, string sample, string fileName, IVaultService? vault)
    {
        string path = Path.Combine(this.CreateDirectory(Guid.NewGuid().ToString("N")), fileName);
        EncryptedJsonFileStorage.WriteText(path, File.ReadAllText(SamplePath(repository, sample)), vault);
        return path;
    }

    protected IVaultService CreateVault()
    {
        VaultService vault = new(this._tempDirectory);
        vault.Initialize(VaultPassword);
        return vault;
    }

    /// <summary>
    /// Runs the compatibility cycle: sample JSON, load, domain, save into an empty directory, load again.
    /// The same concrete checks run on both loads. The <paramref name="load"/> and <paramref name="save"/>
    /// callbacks must create a new repository instance, so that the second load comes from disk.
    /// </summary>
    protected void RoundTrip<TData>(
        string repository,
        string sample,
        string fileName,
        bool encrypted,
        Func<string, IVaultService?, TData> load,
        Action<string, IVaultService?, TData> save,
        Action<TData> verify)
    {
        string sourcePath = Path.Combine(this.CreateDirectory("source"), fileName);
        string savedPath = Path.Combine(this.CreateDirectory("saved"), fileName);
        IVaultService? vault = encrypted ? this.CreateVault() : null;
        EncryptedJsonFileStorage.WriteText(sourcePath, File.ReadAllText(SamplePath(repository, sample)), vault);

        TData loaded = load(sourcePath, vault);
        verify(loaded);
        save(savedPath, vault, loaded);

        Assert.Equal(encrypted, File.Exists(savedPath + ".enc"));
        Assert.Equal(!encrypted, File.Exists(savedPath));

        // A new vault instance unlocked from the same metadata stands for an application restart.
        IVaultService? reopenedVault = encrypted ? this.ReopenVault() : null;
        verify(load(savedPath, reopenedVault));
    }

    private string CreateDirectory(string name)
    {
        string path = Path.Combine(this._tempDirectory, name);
        Directory.CreateDirectory(path);
        return path;
    }

    private IVaultService ReopenVault()
    {
        VaultService vault = new(this._tempDirectory);
        Assert.True(vault.Unlock(VaultPassword));
        return vault;
    }
}
