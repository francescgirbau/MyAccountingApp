using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;

namespace MyAccountingApp.Application.Services;

/// <summary>
/// Tells which rows of an imported cash file are already stored, so importing the same rows again adds nothing.
/// Rows are compared as a multiset of fingerprints (day, absolute amount, currency, normalized description)
/// within the account of the file; a file without account is compared with the rows of the same source.
/// For each fingerprint, a file with N rows and an account that already holds M of them adds max(0, N - M).
/// </summary>
internal sealed class CashImportLedger
{
    private readonly AccountAssignment? _assignment;
    private readonly Dictionary<string, Guid?> _accountBySource = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Dictionary<TransactionFingerprint, int>> _countsByScope = new(StringComparer.Ordinal);
    private readonly HashSet<(string ExternalKey, FxLeg? Leg, string Currency, decimal Amount, DateTime Date)> _fxLegs = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="CashImportLedger"/> class.
    /// </summary>
    /// <param name="stored">The rows already stored.</param>
    /// <param name="assignment">The assignment of sources to accounts, or null when accounts are not available.</param>
    public CashImportLedger(IEnumerable<Transaction> stored, AccountAssignment? assignment)
    {
        this._assignment = assignment;
        foreach (Transaction tx in stored)
        {
            if (IsFxLeg(tx))
            {
                this._fxLegs.Add(ToFxLegKey(tx));
            }
            else
            {
                this.Count(this.ScopeOf(tx.Source), tx);
            }
        }
    }

    /// <summary>
    /// Splits the rows of one file into the new ones and the ones already stored, and remembers the new
    /// ones so the next file sees them as stored.
    /// </summary>
    /// <param name="source">The source (file name) of the rows.</param>
    /// <param name="rows">All the rows of the file, in file order.</param>
    /// <param name="existing">The rows already stored, which will not be added.</param>
    /// <returns>The new rows, in file order.</returns>
    public List<Transaction> Take(string source, IReadOnlyList<Transaction> rows, out List<Transaction> existing)
    {
        string? scope = this.ScopeOf(source);

        // The counts are only updated after the whole file is read, so M is what was stored before this file.
        Dictionary<TransactionFingerprint, int> stored = scope is not null && this._countsByScope.TryGetValue(scope, out Dictionary<TransactionFingerprint, int>? found)
            ? found
            : new Dictionary<TransactionFingerprint, int>();

        Dictionary<TransactionFingerprint, int> inFile = new();
        List<Transaction> fresh = new();
        existing = new List<Transaction>();

        foreach (Transaction tx in rows)
        {
            if (IsFxLeg(tx))
            {
                // Currency conversion legs have their own identity: they never go through the fingerprint.
                if (this._fxLegs.Add(ToFxLegKey(tx)))
                {
                    fresh.Add(tx);
                }
                else
                {
                    existing.Add(tx);
                }

                continue;
            }

            TransactionFingerprint fingerprint = tx.GetFingerprint();
            int position = inFile.GetValueOrDefault(fingerprint) + 1;
            inFile[fingerprint] = position;

            if (position <= stored.GetValueOrDefault(fingerprint))
            {
                existing.Add(tx);
            }
            else
            {
                fresh.Add(tx);
            }
        }

        foreach (Transaction tx in fresh.Where(t => !IsFxLeg(t)))
        {
            this.Count(scope, tx);
        }

        return fresh;
    }

    private static bool IsFxLeg(Transaction tx) =>
        tx.Category == TransactionCategory.FX_CONVERSION && tx.FxPairId is not null && tx.FxLeg is not null;

    private static (string ExternalKey, FxLeg? Leg, string Currency, decimal Amount, DateTime Date) ToFxLegKey(Transaction tx) =>
        (
            tx.FxExternalKey ?? string.Empty,
            tx.FxLeg,
            tx.Money.Currency,
            tx.Money.Amount,
            tx.Date.Date);

    private void Count(string? scope, Transaction tx)
    {
        if (scope is null)
        {
            return;
        }

        if (!this._countsByScope.TryGetValue(scope, out Dictionary<TransactionFingerprint, int>? counts))
        {
            counts = new Dictionary<TransactionFingerprint, int>();
            this._countsByScope[scope] = counts;
        }

        TransactionFingerprint fingerprint = tx.GetFingerprint();
        counts[fingerprint] = counts.GetValueOrDefault(fingerprint) + 1;
    }

    /// <summary>
    /// The comparison scope of a source: its account when a rule covers it, otherwise the source itself.
    /// A row without source and without account has no scope and is never compared.
    /// </summary>
    private string? ScopeOf(string? source)
    {
        if (string.IsNullOrWhiteSpace(source))
        {
            return null;
        }

        if (!this._accountBySource.TryGetValue(source, out Guid? accountId))
        {
            accountId = this._assignment?.Find(source)?.Id;
            this._accountBySource[source] = accountId;
        }

        return accountId is not null
            ? "account:" + accountId.Value.ToString("N")
            : "source:" + source.ToUpperInvariant();
    }
}
