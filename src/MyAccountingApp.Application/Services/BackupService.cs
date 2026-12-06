using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using MyAccountingApp.Application.Interfaces;
using MyAccountingApp.Contracts;
using MyAccountingApp.Core.Persistence;
using MyAccountingApp.Core.Vault;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Interfaces;

namespace MyAccountingApp.Application.Services;

/// <summary>
/// The full backup: every fact the user entered, in one vault-encrypted file, and its safe restoration.
/// Derived or regenerable data (conversions, pending queue, quota, market quotes) is not part of it.
/// </summary>
public sealed class BackupService : IBackupService
{
    private const int CurrentVersion = 2;

    private static readonly string[] LegacySections = { "transactions" };

    private static readonly string[] CurrentSections =
    {
        "transactions", "assetTransactions", "optionTransactions", "loans", "loanMovements", "accounts", "rules", "balanceCheckpoints",
    };

    private static readonly JsonSerializerOptions Options = CreateOptions();

    private readonly IVaultService _vault;
    private readonly ITransactionRepository _transactions;
    private readonly IPortfolioRepository _portfolio;
    private readonly IOptionTransactionRepository _options;
    private readonly ILoanRepository _loans;
    private readonly ILoanMovementRepository _loanMovements;
    private readonly IAccountRepository _accounts;
    private readonly IBalanceRepository _balances;
    private readonly DataFilesSnapshot _snapshot;

    public BackupService(
        IVaultService vault,
        ITransactionRepository transactions,
        IPortfolioRepository portfolio,
        IOptionTransactionRepository options,
        ILoanRepository loans,
        ILoanMovementRepository loanMovements,
        IAccountRepository accounts,
        IBalanceRepository balances,
        DataFilesSnapshot snapshot)
    {
        this._vault = vault;
        this._transactions = transactions;
        this._portfolio = portfolio;
        this._options = options;
        this._loans = loans;
        this._loanMovements = loanMovements;
        this._accounts = accounts;
        this._balances = balances;
        this._snapshot = snapshot;
    }

    public byte[] Export()
    {
        if (!this._vault.IsInitialized || !this._vault.IsUnlocked)
        {
            throw new BackupUnavailableException("A backup is only made with the vault unlocked, because it is always encrypted. Unlock the vault and try again.");
        }

        AccountBook book = this._accounts.Get();
        BackupDocument document = new()
        {
            Version = CurrentVersion,
            Transactions = this._transactions.GetAll().ToList(),
            AssetTransactions = this._portfolio.GetAllTransactions().ToList(),
            OptionTransactions = this._options.GetAll().ToList(),
            Loans = this._loans.GetAll().ToList(),
            LoanMovements = this._loanMovements.GetAll().ToList(),
            Accounts = book.Accounts,
            Rules = book.Rules,
            BalanceCheckpoints = this._balances.GetAll().ToList(),
        };

        return this._vault.Encrypt(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(document, Options)));
    }

    public BackupRestoreResultDto Restore(byte[] body)
    {
        // 1. The whole file is understood before anything is touched.
        BackupDocument document = Parse(this.ReadJson(body));
        bool full = document.Version == CurrentVersion;

        // 2. Every file that will be replaced is read first: an unreadable one stops the restore, nothing is written.
        _ = this._transactions.GetAll();
        _ = this._portfolio.GetAllTransactions();
        _ = this._options.GetAll();
        if (full)
        {
            _ = this._loans.GetAll();
            _ = this._loanMovements.GetAll();
            _ = this._accounts.Get();
            _ = this._balances.GetAll();
        }

        // 3. The current files are copied. If that fails, the restore stops here.
        string? previousCopy = this._snapshot.CreatePreRestoreCopy();

        // 4. Each file is replaced atomically by its repository.
        this._transactions.Initialize(document.Transactions!);
        this._portfolio.Initialize(document.AssetTransactions ?? new List<AssetTransaction>());
        this._options.Initialize(document.OptionTransactions ?? new List<OptionTransaction>());
        if (full)
        {
            this._loans.Initialize(document.Loans!);
            this._loanMovements.Initialize(document.LoanMovements!);
            this._accounts.Initialize(new AccountBook { Accounts = document.Accounts!, Rules = document.Rules! });
            this._balances.Initialize(document.BalanceCheckpoints!);
        }

        return BuildResult(document, full, previousCopy);
    }

    private static JsonSerializerOptions CreateOptions()
    {
        JsonSerializerOptions options = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };
        options.Converters.Add(new JsonStringEnumConverter());
        return options;
    }

    private static bool IsJson(byte[] bytes)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(bytes);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static BackupDocument Parse(string json)
    {
        BackupDocument? document;
        try
        {
            ValidateSections(json);
            document = JsonSerializer.Deserialize<BackupDocument>(json, Options);
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException or InvalidOperationException or NotSupportedException)
        {
            throw new BackupFormatException($"Invalid backup file: {ex.Message}");
        }

        if (document is null || SectionRows(document).Any(rows => rows is not null && rows.Cast<object?>().Any(row => row is null)))
        {
            throw new BackupFormatException("Invalid backup file: a section holds an empty row.");
        }

        return document;
    }

    private static void ValidateSections(string json)
    {
        using JsonDocument parsed = JsonDocument.Parse(json);
        JsonElement root = parsed.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new BackupFormatException("Invalid backup file format: a JSON object is required.");
        }

        int version = 1;
        foreach (JsonProperty property in root.EnumerateObject())
        {
            if (string.Equals(property.Name, "version", StringComparison.OrdinalIgnoreCase))
            {
                if (property.Value.ValueKind != JsonValueKind.Number || !property.Value.TryGetInt32(out version) || version < 1)
                {
                    throw new BackupFormatException("Invalid backup file: 'version' must be a whole number.");
                }
            }
        }

        if (version > CurrentVersion)
        {
            throw new BackupFormatException($"This backup has version {version}, newer than the {CurrentVersion} this app understands. Update the app to restore it.");
        }

        foreach (string section in version == CurrentVersion ? CurrentSections : LegacySections)
        {
            bool isList = root.EnumerateObject().Any(p => string.Equals(p.Name, section, StringComparison.OrdinalIgnoreCase) && p.Value.ValueKind == JsonValueKind.Array);
            if (!isList)
            {
                throw new BackupFormatException(version == CurrentVersion
                    ? $"Invalid backup file format: '{section}' array is required in a version 2 backup"
                    : $"Invalid backup file format: '{section}' array is required");
            }
        }
    }

    private static IEnumerable<System.Collections.IEnumerable?> SectionRows(BackupDocument document) => new System.Collections.IEnumerable?[]
    {
        document.Transactions,
        document.AssetTransactions,
        document.OptionTransactions,
        document.Loans,
        document.LoanMovements,
        document.Accounts,
        document.Rules,
        document.BalanceCheckpoints,
    };

    private static BackupRestoreResultDto BuildResult(BackupDocument document, bool full, string? previousCopy)
    {
        StringBuilder message = new();
        message.Append($"Restored {document.Transactions!.Count} transactions, {document.AssetTransactions?.Count ?? 0} asset transactions, and {document.OptionTransactions?.Count ?? 0} option transactions");
        if (full)
        {
            message.Append($", {document.Loans!.Count} loans, {document.LoanMovements!.Count} loan movements, {document.Accounts!.Count} accounts, {document.Rules!.Count} rules and {document.BalanceCheckpoints!.Count} balance checkpoints");
        }
        else
        {
            message.Append(". Accounts, rules, loans and balances were not in this older backup and were left as they were");
        }

        message.Append('.');
        message.Append(previousCopy is null
            ? " There were no previous files to copy."
            : $" The previous files were copied to {previousCopy} in the data folder.");

        return new BackupRestoreResultDto(
            message.ToString(),
            full ? CurrentVersion : 1,
            document.Transactions.Count,
            document.AssetTransactions?.Count ?? 0,
            document.OptionTransactions?.Count ?? 0,
            full ? document.Loans!.Count : null,
            full ? document.LoanMovements!.Count : null,
            full ? document.Accounts!.Count : null,
            full ? document.Rules!.Count : null,
            full ? document.BalanceCheckpoints!.Count : null,
            previousCopy);
    }

    private string ReadJson(byte[] body)
    {
        if (IsJson(body))
        {
            return Encoding.UTF8.GetString(body);
        }

        if (this._vault.IsUnlocked)
        {
            try
            {
                return Encoding.UTF8.GetString(this._vault.Decrypt(body));
            }
            catch (Exception)
            {
                throw new BackupFormatException("Backup is neither valid JSON nor a vault-encrypted backup.");
            }
        }

        throw new BackupFormatException("Backup is neither valid JSON nor a vault-encrypted backup.");
    }
}
