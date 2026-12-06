namespace MyAccountingApp.Core.Persistence;

using System.Text.Json;
using System.Text.Json.Serialization;
using MyAccountingApp.Core.Vault;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Interfaces;

/// <summary>
/// File-backed storage of the accounts and their source rules (<c>accounts.json</c>). It is the single
/// point of exclusion of the file: every operation, reads included, is synchronized.
/// </summary>
public class JsonAccountRepository : IAccountRepository
{
    private static readonly JsonSerializerOptions Options = CreateOptions();

    private readonly string filePath;
    private readonly IVaultService? _vaultService;
    private readonly object _sync = new();

    public JsonAccountRepository(string filePath, IVaultService? vaultService = null)
    {
        this.filePath = filePath;
        this._vaultService = vaultService;
    }

    /// <inheritdoc/>
    public AccountBook Get()
    {
        lock (this._sync)
        {
            return this.Read();
        }
    }

    /// <inheritdoc/>
    public void Modify(Func<AccountBook, bool> change)
    {
        lock (this._sync)
        {
            AccountBook book = this.Read();
            if (change(book))
            {
                this.WriteAll(book);
            }
        }
    }

    /// <inheritdoc/>
    public void Initialize(AccountBook book)
    {
        lock (this._sync)
        {
            // Replacing everything still requires reading first: an unreadable file is never overwritten.
            _ = this.Read();
            this.WriteAll(book);
        }
    }

    private static JsonSerializerOptions CreateOptions()
    {
        JsonSerializerOptions options = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };
        options.Converters.Add(new JsonStringEnumConverter());
        return options;
    }

    private static AccountBook? ParseBook(string json)
    {
        // Both lists must be there: an object without them is not an accounts file, and must not pass for an empty one.
        using (JsonDocument document = JsonDocument.Parse(json))
        {
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !HasList(root, nameof(AccountBook.Accounts)) || !HasList(root, nameof(AccountBook.Rules)))
            {
                throw new JsonException("The file does not hold accounts and rules.");
            }
        }

        AccountBook? book = JsonSerializer.Deserialize<AccountBook>(json, Options);
        if (book is null || book.Accounts.Any(a => a is null) || book.Rules.Any(r => r is null))
        {
            throw new JsonException("The file does not hold accounts and rules.");
        }

        return book;
    }

    private static bool HasList(JsonElement root, string name) =>
        root.EnumerateObject().Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase) && p.Value.ValueKind == JsonValueKind.Array);

    private AccountBook Read()
    {
        // A file that does not exist holds no accounts. One that exists and cannot be interpreted is never taken for that.
        return DataFile.Load(this.filePath, this._vaultService, ParseBook) ?? new AccountBook();
    }

    private void WriteAll(AccountBook book)
    {
        string? dir = Path.GetDirectoryName(this.filePath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
        {
            Directory.CreateDirectory(dir);
        }

        string json = JsonSerializer.Serialize(book, Options);
        EncryptedJsonFileStorage.WriteText(this.filePath, json, this._vaultService);
    }
}
