using MyAccountingApp.Domain.Enums;

namespace MyAccountingApp.Domain.Entities;

/// <summary>
/// The real balance of an account, in one currency, at the end of a day, as the bank reports it.
/// It is a fact: the balance the transactions should add up to is derived from it.
/// </summary>
public class BalanceCheckpoint
{
    /// <summary>
    /// Initializes a new instance of the <see cref="BalanceCheckpoint"/> class.
    /// </summary>
    /// <param name="id">The identifier.</param>
    /// <param name="accountId">The account the balance belongs to.</param>
    /// <param name="date">The day, at whose end the balance holds.</param>
    /// <param name="amount">The balance; it may be zero or negative.</param>
    /// <param name="currency">The currency, as a three-letter code.</param>
    /// <param name="origin">Where the balance comes from.</param>
    /// <param name="sourceRef">The name of the file it was read from, or null.</param>
    /// <param name="note">A free note, or null.</param>
    public BalanceCheckpoint(
        Guid id,
        Guid accountId,
        DateTime date,
        decimal amount,
        string currency,
        BalanceOrigin origin,
        string? sourceRef = null,
        string? note = null)
    {
        if (accountId == Guid.Empty)
        {
            throw new ArgumentException("The checkpoint must belong to an account.", nameof(accountId));
        }

        if (!Enum.IsDefined(origin))
        {
            throw new ArgumentException($"Unknown balance origin: {origin}.", nameof(origin));
        }

        this.Id = id;
        this.AccountId = accountId;
        this.Origin = origin;
        this.SourceRef = NullIfBlank(sourceRef);
        this.Currency = string.Empty;
        this.Apply(date, amount, currency, note);
    }

    /// <summary>
    /// Gets the identifier.
    /// </summary>
    public Guid Id { get; }

    /// <summary>
    /// Gets the account the balance belongs to.
    /// </summary>
    public Guid AccountId { get; }

    /// <summary>
    /// Gets the day, at whose end the balance holds.
    /// </summary>
    public DateTime Date { get; private set; }

    /// <summary>
    /// Gets the balance.
    /// </summary>
    public decimal Amount { get; private set; }

    /// <summary>
    /// Gets the currency, as an upper-case three-letter code.
    /// </summary>
    public string Currency { get; private set; }

    /// <summary>
    /// Gets where the balance comes from.
    /// </summary>
    public BalanceOrigin Origin { get; }

    /// <summary>
    /// Gets the name of the file the balance was read from, or null.
    /// </summary>
    public string? SourceRef { get; }

    /// <summary>
    /// Gets the free note, or null.
    /// </summary>
    public string? Note { get; private set; }

    /// <summary>
    /// Replaces the editable fields. The identifier, the account and the origin never change.
    /// </summary>
    /// <param name="date">The day.</param>
    /// <param name="amount">The balance.</param>
    /// <param name="currency">The currency.</param>
    /// <param name="note">A free note, or null.</param>
    public void Update(DateTime date, decimal amount, string currency, string? note)
    {
        this.Apply(date, amount, currency, note);
    }

    private static string? NullIfBlank(string? text) =>
        string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private void Apply(DateTime date, decimal amount, string currency, string? note)
    {
        if (string.IsNullOrWhiteSpace(currency) || currency.Trim().Length != 3)
        {
            throw new ArgumentException("The currency must be a three-letter code.", nameof(currency));
        }

        this.Date = date.Date;
        this.Amount = amount;
        this.Currency = currency.Trim().ToUpperInvariant();
        this.Note = NullIfBlank(note);
    }
}
