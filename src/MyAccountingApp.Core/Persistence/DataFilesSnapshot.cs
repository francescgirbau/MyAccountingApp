using System.Globalization;
using MyAccountingApp.Core.Vault;

namespace MyAccountingApp.Core.Persistence;

/// <summary>
/// Copies the stored files that hold the user's facts, byte for byte, before an operation replaces them.
/// The copy goes to <c>backups/pre-restore-&lt;yyyyMMdd-HHmmss&gt;</c> inside the data directory. Files
/// are only ever added there: nothing is overwritten or deleted, and a clash gets a numeric suffix.
/// </summary>
public sealed class DataFilesSnapshot
{
    /// <summary>
    /// The plain names of the files holding facts. Derived data (conversions, pending queue, quota,
    /// market quotes) is rebuildable and is not copied.
    /// </summary>
    public static readonly IReadOnlyList<string> FactFiles = new[]
    {
        "transactions.json",
        "portfolio.json",
        "options.json",
        "loans.json",
        "loan-movements.json",
        "accounts.json",
        "balances.json",
    };

    private const string BackupsFolder = "backups";

    private readonly string _dataDirectory;
    private readonly IVaultService? _vaultService;
    private readonly TimeProvider _timeProvider;

    public DataFilesSnapshot(string dataDirectory, IVaultService? vaultService, TimeProvider? timeProvider = null)
    {
        this._dataDirectory = dataDirectory;
        this._vaultService = vaultService;
        this._timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>
    /// Copies the stored files that exist. Any failure stops the caller before it writes anything.
    /// </summary>
    /// <returns>The folder of the copy, relative to the data directory with forward slashes; null when there was nothing to copy.</returns>
    public string? CreatePreRestoreCopy()
    {
        List<string> sources = FactFiles
            .Select(name => EncryptedJsonFileStorage.GetStoredPath(Path.Combine(this._dataDirectory, name), this._vaultService))
            .Where(File.Exists)
            .ToList();
        if (sources.Count == 0)
        {
            return null;
        }

        string stamp = this._timeProvider.GetLocalNow().ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        string baseName = $"pre-restore-{stamp}";
        string name = baseName;
        for (int attempt = 2; Directory.Exists(Path.Combine(this._dataDirectory, BackupsFolder, name)); attempt++)
        {
            name = $"{baseName}-{attempt}";
        }

        string folder = Path.Combine(this._dataDirectory, BackupsFolder, name);
        Directory.CreateDirectory(folder);
        foreach (string source in sources)
        {
            File.Copy(source, Path.Combine(folder, Path.GetFileName(source)));
        }

        return $"{BackupsFolder}/{name}";
    }
}
