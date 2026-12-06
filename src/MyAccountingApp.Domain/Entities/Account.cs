using MyAccountingApp.Domain.Enums;

namespace MyAccountingApp.Domain.Entities;

/// <summary>
/// A place where wealth is held or owed: a bank account, a broker, a wallet, a property, a mortgage.
/// </summary>
public class Account
{
    /// <summary>
    /// Initializes a new instance of the <see cref="Account"/> class.
    /// </summary>
    /// <param name="id">The identifier.</param>
    /// <param name="name">The name, e.g. "ABN AMRO corrent".</param>
    /// <param name="institution">The institution holding it, or null.</param>
    /// <param name="kind">The kind of account.</param>
    /// <param name="currency">The main currency, as a three-letter code.</param>
    /// <param name="ownershipPercent">The share owned, above 0 and up to 100.</param>
    /// <param name="openedOn">The day it was opened, or null.</param>
    /// <param name="closedOn">The day it was closed, or null while it is open.</param>
    /// <param name="notes">Free notes, or null.</param>
    /// <param name="loanId">The loan of the loans module a <see cref="AccountKind.Liability"/> follows, or null.</param>
    public Account(
        Guid id,
        string name,
        string? institution,
        AccountKind kind,
        string currency,
        decimal ownershipPercent = 100m,
        DateTime? openedOn = null,
        DateTime? closedOn = null,
        string? notes = null,
        Guid? loanId = null)
    {
        this.Id = id;
        this.Name = string.Empty;
        this.Currency = string.Empty;
        this.OwnershipPercent = ownershipPercent;
        this.Apply(name, institution, kind, currency, ownershipPercent, openedOn, closedOn, notes, loanId);
    }

    /// <summary>
    /// Gets the identifier.
    /// </summary>
    public Guid Id { get; }

    /// <summary>
    /// Gets the name.
    /// </summary>
    public string Name { get; private set; }

    /// <summary>
    /// Gets the institution holding the account, or null.
    /// </summary>
    public string? Institution { get; private set; }

    /// <summary>
    /// Gets the kind of account.
    /// </summary>
    public AccountKind Kind { get; private set; }

    /// <summary>
    /// Gets the main currency, as an upper-case three-letter code.
    /// </summary>
    public string Currency { get; private set; }

    /// <summary>
    /// Gets the share owned: 100 for an own account, 50 for a flat and a mortgage held in two.
    /// </summary>
    public decimal OwnershipPercent { get; private set; }

    /// <summary>
    /// Gets the day the account was opened, or null.
    /// </summary>
    public DateTime? OpenedOn { get; private set; }

    /// <summary>
    /// Gets the day the account was closed, or null while it is open.
    /// </summary>
    public DateTime? ClosedOn { get; private set; }

    /// <summary>
    /// Gets the free notes, or null.
    /// </summary>
    public string? Notes { get; private set; }

    /// <summary>
    /// Gets the loan of the loans module this account follows, or null. Only a liability can follow one: its
    /// value is then the outstanding capital of the loan, not a value typed in by hand.
    /// </summary>
    public Guid? LoanId { get; private set; }

    /// <summary>
    /// Replaces every editable field. The identifier never changes.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="institution">The institution, or null.</param>
    /// <param name="kind">The kind of account.</param>
    /// <param name="currency">The main currency.</param>
    /// <param name="ownershipPercent">The share owned.</param>
    /// <param name="openedOn">The day it was opened, or null.</param>
    /// <param name="closedOn">The day it was closed, or null.</param>
    /// <param name="notes">Free notes, or null.</param>
    /// <param name="loanId">The loan the account follows, or null.</param>
    public void Update(
        string name,
        string? institution,
        AccountKind kind,
        string currency,
        decimal ownershipPercent,
        DateTime? openedOn,
        DateTime? closedOn,
        string? notes,
        Guid? loanId = null)
    {
        this.Apply(name, institution, kind, currency, ownershipPercent, openedOn, closedOn, notes, loanId);
    }

    private static string? NullIfBlank(string? text) =>
        string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private void Apply(
        string name,
        string? institution,
        AccountKind kind,
        string currency,
        decimal ownershipPercent,
        DateTime? openedOn,
        DateTime? closedOn,
        string? notes,
        Guid? loanId)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("The account name cannot be empty.", nameof(name));
        }

        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentException($"Unknown account kind: {kind}.", nameof(kind));
        }

        if (string.IsNullOrWhiteSpace(currency) || currency.Trim().Length != 3)
        {
            throw new ArgumentException("The currency must be a three-letter code.", nameof(currency));
        }

        if (ownershipPercent <= 0m || ownershipPercent > 100m)
        {
            throw new ArgumentException("The ownership percent must be above 0 and at most 100.", nameof(ownershipPercent));
        }

        if (loanId.HasValue && (kind != AccountKind.Liability || loanId.Value == Guid.Empty))
        {
            throw new ArgumentException("Only a liability can follow a loan.", nameof(loanId));
        }

        DateTime? opened = openedOn?.Date;
        DateTime? closed = closedOn?.Date;
        if (opened.HasValue && closed.HasValue && closed.Value < opened.Value)
        {
            throw new ArgumentException("The account cannot be closed before it was opened.", nameof(closedOn));
        }

        this.Name = name.Trim();
        this.Institution = NullIfBlank(institution);
        this.Kind = kind;
        this.Currency = currency.Trim().ToUpperInvariant();
        this.OwnershipPercent = ownershipPercent;
        this.OpenedOn = opened;
        this.ClosedOn = closed;
        this.Notes = NullIfBlank(notes);
        this.LoanId = loanId;
    }
}
