using System.Globalization;
using MyAccountingApp.Application.Interfaces;
using MyAccountingApp.Contracts;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;
using MyAccountingApp.Domain.Interfaces;
using MyAccountingApp.Domain.ValueObjects;

namespace MyAccountingApp.Application.Services;

public sealed class BalanceService : IBalanceService
{
    private readonly IBalanceRepository _balances;
    private readonly IAccountRepository _accounts;
    private readonly ITransactionRepository _transactions;
    private readonly IBalanceCsvReader _reader;

    public BalanceService(
        IBalanceRepository balances,
        IAccountRepository accounts,
        ITransactionRepository transactions,
        IBalanceCsvReader reader)
    {
        this._balances = balances;
        this._accounts = accounts;
        this._transactions = transactions;
        this._reader = reader;
    }

    public AccountBalanceDto? GetAccountBalance(Guid accountId, DateTime asOf)
    {
        AccountBook book = this._accounts.Get();
        Account? account = book.Accounts.FirstOrDefault(a => a.Id == accountId);
        if (account is null)
        {
            return null;
        }

        List<BalanceCheckpoint> checkpoints = this._balances.GetAll().Where(c => c.AccountId == accountId).ToList();
        List<CashMovement> movements = this.MovementsByAccount(book).GetValueOrDefault(accountId) ?? new List<CashMovement>();

        List<CurrencyBalanceDto> balances = checkpoints
            .Select(c => c.Currency)
            .Distinct()
            .OrderBy(currency => currency, StringComparer.Ordinal)
            .Select(currency =>
            {
                BalanceCheckpoint? real = BalanceCalculator.Real(checkpoints, currency, asOf);
                return new CurrencyBalanceDto(
                    currency,
                    real?.Amount,
                    real?.Date,
                    HasCalculatedBalance(account) ? BalanceCalculator.Calculated(checkpoints, movements, currency, asOf) : null);
            })
            .ToList();

        // A Brokerage account keeps its real balance only: its cash movements are not reconciled yet (see HasCalculatedBalance).
        List<BalanceCheckpointDto> dtos = HasCalculatedBalance(account)
            ? BalanceCalculator.Evaluate(checkpoints, movements).Select(ToDto).ToList()
            : checkpoints
                .OrderBy(c => c.Date)
                .ThenBy(c => c.Currency, StringComparer.Ordinal)
                .ThenBy(c => c.Origin)
                .Select(c => new BalanceCheckpointDto(c.Id, c.AccountId, c.Date, c.Amount, c.Currency, c.Origin.ToString(), c.SourceRef, c.Note, null, null, null))
                .ToList();

        return new AccountBalanceDto(accountId, asOf.Date, balances, dtos);
    }

    public BalanceCheckpointDto? CreateCheckpoint(Guid accountId, SaveBalanceCheckpointRequest request)
    {
        Account? account = this._accounts.Get().Accounts.FirstOrDefault(a => a.Id == accountId);
        if (account is null)
        {
            return null;
        }

        RequireKeepsEntries(account, request);

        BalanceCheckpoint checkpoint = new(Guid.NewGuid(), accountId, request.Date, request.Amount, request.Currency, BalanceOrigin.Manual, null, request.Note);
        this._balances.Modify(all =>
        {
            RequireNoManualOnTheSameDay(all, checkpoint);
            all.Add(checkpoint);
            return true;
        });
        return this.Find(accountId, checkpoint.Id);
    }

    public BalanceCheckpointDto? UpdateCheckpoint(Guid id, SaveBalanceCheckpointRequest request)
    {
        // The account is read before the checkpoints file is locked, as the other services do with their lists.
        Guid? accountId = this._balances.GetAll().FirstOrDefault(c => c.Id == id)?.AccountId;
        Account? account = accountId is null ? null : this._accounts.Get().Accounts.FirstOrDefault(a => a.Id == accountId);
        if (account is not null)
        {
            RequireKeepsEntries(account, request);
        }

        BalanceCheckpoint? updated = null;
        this._balances.Modify(all =>
        {
            updated = all.FirstOrDefault(c => c.Id == id);
            if (updated is null)
            {
                return false;
            }

            if (updated.Origin != BalanceOrigin.Manual)
            {
                throw new ArgumentException("A checkpoint read from a file cannot be edited: delete it and import the file again.", nameof(id));
            }

            // The edit is tried on a copy first, so a rejected one leaves the stored checkpoint as it was.
            BalanceCheckpoint candidate = new(updated.Id, updated.AccountId, request.Date, request.Amount, request.Currency, updated.Origin, updated.SourceRef, request.Note);
            RequireNoManualOnTheSameDay(all, candidate);
            updated.Update(request.Date, request.Amount, request.Currency, request.Note);
            return true;
        });
        return updated is null ? null : this.Find(updated.AccountId, id);
    }

    public bool DeleteCheckpoint(Guid id)
    {
        bool deleted = false;
        this._balances.Modify(all =>
        {
            deleted = all.RemoveAll(c => c.Id == id) > 0;
            return deleted;
        });
        return deleted;
    }

    public IReadOnlyList<ValidationError> GetMismatchWarnings()
    {
        AccountBook book = this._accounts.Get();
        IReadOnlyList<BalanceCheckpoint> all = this._balances.GetAll();
        Dictionary<Guid, List<CashMovement>> movements = this.MovementsByAccount(book);
        List<ValidationError> warnings = new();

        foreach (Account account in book.Accounts.Where(a => a.Kind == AccountKind.Cash))
        {
            List<BalanceCheckpoint> checkpoints = all.Where(c => c.AccountId == account.Id).ToList();
            foreach (CheckpointEvaluation evaluation in BalanceCalculator.Evaluate(checkpoints, movements.GetValueOrDefault(account.Id) ?? new List<CashMovement>()).Where(e => !e.Matches))
            {
                BalanceCheckpoint checkpoint = evaluation.Checkpoint;
                warnings.Add(new ValidationError(
                    "BALANCE_MISMATCH",
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Account '{account.Name}' ({checkpoint.Currency}) on {checkpoint.Date:yyyy-MM-dd}: real balance {checkpoint.Amount:0.00}, calculated {evaluation.Calculated:0.00}, difference {evaluation.Difference:0.00}"),
                    "warning",
                    EntityType: "BalanceCheckpoint",
                    EntityIds: new[] { checkpoint.Id },
                    Date: DateOnly.FromDateTime(checkpoint.Date)));
            }
        }

        return warnings.OrderBy(w => w.Date).ThenBy(w => w.Message, StringComparer.Ordinal).ToList();
    }

    public async Task<BalanceImportDto?> ImportFileAsync(string filePath, string source, bool dryRun, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<BalanceReading>? readings = await this._reader.ReadAsync(filePath, cancellationToken);
        if (readings is null)
        {
            return null;
        }

        DateTime? first = readings.Count == 0 ? null : readings.Min(r => r.Date);
        DateTime? last = readings.Count == 0 ? null : readings.Max(r => r.Date);
        AccountBook book = this._accounts.Get();
        Account? account = new AccountAssignment(book.Rules, book.Accounts).Find(source);

        if (account is null)
        {
            return new BalanceImportDto(source, "NoAccount", null, readings.Count, 0, 0, first, last);
        }

        if (account.Kind != AccountKind.Cash && account.Kind != AccountKind.Brokerage)
        {
            return new BalanceImportDto(source, "NotCash", account.Name, readings.Count, 0, 0, first, last);
        }

        if (readings.Count == 0)
        {
            return new BalanceImportDto(source, "NoBalances", account.Name, 0, 0, 0, null, null);
        }

        int added = 0;
        if (dryRun)
        {
            added = NotStored(this._balances.GetAll(), account.Id, readings).Count;
        }
        else
        {
            this._balances.Modify(all =>
            {
                // Read again inside the operation: another request may have stored some in the meantime.
                List<BalanceReading> fresh = NotStored(all, account.Id, readings);
                all.AddRange(fresh.Select(r => new BalanceCheckpoint(Guid.NewGuid(), account.Id, r.Date, r.Amount, r.Currency, BalanceOrigin.Csv, source)));
                added = fresh.Count;
                return added > 0;
            });
        }

        return new BalanceImportDto(source, "Ready", account.Name, readings.Count, added, readings.Count - added, first, last);
    }

    public void EnsureReadable() => _ = this._balances.GetAll();

    /// <summary>
    /// Only a Cash account has a calculated balance and a reconciliation. A Brokerage account keeps the real cash it holds, per
    /// currency, but its movements are not reconciled against it yet.
    /// </summary>
    private static bool HasCalculatedBalance(Account account) => account.Kind == AccountKind.Cash;

    /// <summary>
    /// Cash and Brokerage accounts keep balances in any currency. A property, a liability or a crypto account keeps values typed in
    /// (a crypto account, the quantity of coins), in its own currency, unless it follows a loan, whose capital is read
    /// from the loans module. Other kinds keep none yet.
    /// </summary>
    private static void RequireKeepsEntries(Account account, SaveBalanceCheckpointRequest request)
    {
        switch (account.Kind)
        {
            case AccountKind.Cash:
            case AccountKind.Brokerage:
                return;
            case AccountKind.Property:
            case AccountKind.Liability:
            case AccountKind.Crypto:
                if (account.LoanId.HasValue)
                {
                    throw new ArgumentException("This liability follows a loan: its value is the outstanding capital of the loan, not a value typed in.", nameof(account));
                }

                if (!string.Equals(request.Currency?.Trim(), account.Currency, StringComparison.OrdinalIgnoreCase))
                {
                    throw new ArgumentException($"The value must be in the currency of the account ({account.Currency}).", nameof(request));
                }

                return;
            default:
                throw new ArgumentException("Balances are only kept for cash and brokerage accounts, properties, liabilities and crypto accounts.", nameof(account));
        }
    }

    private static BalanceCheckpointDto ToDto(CheckpointEvaluation evaluation)
    {
        BalanceCheckpoint c = evaluation.Checkpoint;
        return new BalanceCheckpointDto(
            c.Id,
            c.AccountId,
            c.Date,
            c.Amount,
            c.Currency,
            c.Origin.ToString(),
            c.SourceRef,
            c.Note,
            evaluation.Calculated,
            evaluation.Difference,
            evaluation.Matches);
    }

    /// <summary>
    /// The readings that have no checkpoint yet: the same account, currency, day and origin is the same checkpoint.
    /// </summary>
    private static List<BalanceReading> NotStored(IEnumerable<BalanceCheckpoint> stored, Guid accountId, IEnumerable<BalanceReading> readings)
    {
        HashSet<(string Currency, DateTime Date)> keys = stored
            .Where(c => c.AccountId == accountId && c.Origin == BalanceOrigin.Csv)
            .Select(c => (c.Currency, c.Date))
            .ToHashSet();
        return readings.Where(r => !keys.Contains((r.Currency, r.Date.Date))).ToList();
    }

    private static void RequireNoManualOnTheSameDay(IEnumerable<BalanceCheckpoint> all, BalanceCheckpoint checkpoint)
    {
        if (all.Any(c => c.Id != checkpoint.Id
            && c.AccountId == checkpoint.AccountId
            && c.Origin == BalanceOrigin.Manual
            && c.Currency == checkpoint.Currency
            && c.Date == checkpoint.Date))
        {
            throw new ArgumentException(
                $"There is already a manual checkpoint in {checkpoint.Currency} on {checkpoint.Date:yyyy-MM-dd}: edit it instead.");
        }
    }

    private BalanceCheckpointDto? Find(Guid accountId, Guid checkpointId) =>
        this.GetAccountBalance(accountId, DateTime.Today)?.Checkpoints.FirstOrDefault(c => c.Id == checkpointId);

    /// <summary>
    /// The cash movements of every account: each transaction goes to the account its source is assigned to.
    /// </summary>
    private Dictionary<Guid, List<CashMovement>> MovementsByAccount(AccountBook book)
    {
        AccountAssignment assignment = new(book.Rules, book.Accounts);
        Dictionary<Guid, List<CashMovement>> byAccount = new();
        foreach (Transaction transaction in this._transactions.GetAll())
        {
            Account? account = assignment.Find(transaction.Source);
            if (account is null)
            {
                continue;
            }

            if (!byAccount.TryGetValue(account.Id, out List<CashMovement>? list))
            {
                list = new List<CashMovement>();
                byAccount[account.Id] = list;
            }

            list.Add(CashMovement.Of(transaction));
        }

        return byAccount;
    }
}
