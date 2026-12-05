using MyAccountingApp.Domain.Enums;
using MyAccountingApp.Domain.ValueObjects;

namespace MyAccountingApp.Domain.Entities;
public class AssetTransaction
{
    public Transaction Transaction { get; private set; }
    public string Symbol { get; private set; }
    public decimal Quantity { get; private set; }
    public AssetTransactionType Type { get; private set; }

    /// <summary>
    /// Gets the provenance of the asset transaction (e.g. the imported file name), or null.
    /// </summary>
    public string? Source { get; private set; }

    public AssetTransaction(
        Transaction transaction,
        string symbol,
        decimal quantity,
        AssetTransactionType type,
        string? source = null)
    {
        Transaction = transaction ?? throw new ArgumentNullException(nameof(transaction));
        Symbol = symbol;
        Quantity = quantity < 0 ? -quantity : quantity;
        Type = type;
        this.Source = source;

        this.Validate();
    }

    private void Validate()
    {
        if (string.IsNullOrWhiteSpace(this.Symbol))
        {
            throw new ArgumentException("Symbol cannot be null or empty.");
        }

        if (this.Quantity <= 0)
        {
            throw new ArgumentException("Quantity must be greater than zero.");
        }
    }

    public void UpdateSymbol(string symbol)
    {
        if (string.IsNullOrWhiteSpace(symbol))
        {
            throw new ArgumentException("Symbol cannot be null or empty.");
        }

        this.Symbol = symbol;
    }

    /// <summary>
    /// Applies a split (factor &gt; 1) or reverse split / consolidation (factor &lt; 1) to this lot,
    /// keeping the total invested amount unchanged. The unitary cost is derived from
    /// Amount / Quantity, so it adjusts automatically (e.g. a 5:1 consolidation turns
    /// 1000 shares @ 0.09 into 200 shares @ 0.45 with the same 90.00 total).
    /// </summary>
    public void ApplySplitFactor(decimal factor)
    {
        if (factor <= 0)
        {
            throw new ArgumentException("Split factor must be greater than zero.");
        }

        decimal newQuantity = Math.Round(this.Quantity * factor, 0, MidpointRounding.AwayFromZero);
        if (newQuantity <= 0)
        {
            throw new ArgumentException("Split factor leaves no shares on this lot.");
        }

        this.Quantity = newQuantity;
    }

    public void SetSource(string? source)
    {
        this.Source = source;
    }

    /// <summary>
    /// Returns a copy of this lot with the user-editable fields replaced. Every other field (such as
    /// the provenance) is carried over as it is, and this instance is not modified.
    /// </summary>
    /// <param name="transaction">The edited cash transaction of the lot.</param>
    /// <param name="symbol">The edited symbol.</param>
    /// <param name="quantity">The edited quantity.</param>
    /// <param name="type">The edited type.</param>
    /// <returns>The edited copy.</returns>
    /// <exception cref="ArgumentException">Thrown if the symbol is empty or the quantity is zero.</exception>
    public AssetTransaction CopyEdited(Transaction transaction, string symbol, decimal quantity, AssetTransactionType type)
    {
        AssetTransaction edited = (AssetTransaction)this.MemberwiseClone();
        edited.Transaction = transaction ?? throw new ArgumentNullException(nameof(transaction));
        edited.Symbol = symbol;
        edited.Quantity = Math.Abs(quantity);
        edited.Type = type;
        edited.Validate();
        return edited;
    }

    public Money UnitaryCost()
    {
        if (Quantity == 0)
        {
            return new Money(0, this.Transaction.Money.Currency);
        }

        decimal unitaryAmount = (Transaction.Money.Amount < 0 ? -Transaction.Money.Amount : Transaction.Money.Amount) / Quantity;

        return new Money(unitaryAmount, Transaction.Money.Currency);
    }

    /// <summary>
    /// Computes a stable content fingerprint used to detect duplicate imports of the same
    /// source file. Only fields that are deterministic across re-parses of the same file are
    /// used: GUIDs are regenerated on every parse, so they must not be part of the identity.
    /// </summary>
    public AssetTransactionFingerprint GetFingerprint() => new(
        this.Symbol.Trim().ToUpperInvariant(),
        this.Transaction.Date.Date,
        this.Quantity,
        Math.Abs(this.Transaction.Money.Amount),
        this.Transaction.Money.Currency.ToUpperInvariant(),
        this.Type.ToString().ToUpperInvariant(),
        this.Transaction.Description.Trim().ToUpperInvariant());
}

public record AssetTransactionFingerprint(
    string Symbol,
    DateTime Date,
    decimal Quantity,
    decimal Amount,
    string Currency,
    string Type,
    string Description);
