namespace MyAccountingApp.Core.Persistence;

using System.Text.Json;
using System.Text.Json.Serialization;
using MyAccountingApp.Core.Vault;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Interfaces;

/// <summary>
/// File-backed storage of the balance checkpoints (<c>balances.json</c>). It is the single point of
/// exclusion of the file: every operation, reads included, is synchronized.
/// </summary>
public class JsonBalanceRepository : IBalanceRepository
{
    private static readonly JsonSerializerOptions Options = CreateOptions();

    private readonly string filePath;
    private readonly IVaultService? _vaultService;
    private readonly object _sync = new();

    public JsonBalanceRepository(string filePath, IVaultService? vaultService = null)
    {
        this.filePath = filePath;
        this._vaultService = vaultService;
    }

    /// <inheritdoc/>
    public IReadOnlyList<BalanceCheckpoint> GetAll()
    {
        lock (this._sync)
        {
            return this.Read();
        }
    }

    /// <inheritdoc/>
    public void Modify(Func<List<BalanceCheckpoint>, bool> change)
    {
        lock (this._sync)
        {
            List<BalanceCheckpoint> checkpoints = this.Read();
            if (change(checkpoints))
            {
                this.WriteAll(checkpoints);
            }
        }
    }

    /// <inheritdoc/>
    public void Initialize(IEnumerable<BalanceCheckpoint> checkpoints)
    {
        lock (this._sync)
        {
            // Replacing everything still requires reading first: an unreadable file is never overwritten.
            _ = this.Read();
            this.WriteAll(checkpoints.ToList());
        }
    }

    private static JsonSerializerOptions CreateOptions()
    {
        JsonSerializerOptions options = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };
        options.Converters.Add(new JsonStringEnumConverter());
        return options;
    }

    private List<BalanceCheckpoint> Read() =>
        DataFile.LoadRows<BalanceCheckpoint>(this.filePath, this._vaultService, Options);

    private void WriteAll(List<BalanceCheckpoint> checkpoints)
    {
        string? dir = Path.GetDirectoryName(this.filePath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
        {
            Directory.CreateDirectory(dir);
        }

        string json = JsonSerializer.Serialize(checkpoints, Options);
        EncryptedJsonFileStorage.WriteText(this.filePath, json, this._vaultService);
    }
}
