namespace MyAccountingApp.Domain.Entities;

using System.Text.Json.Serialization;
using MyAccountingApp.Domain.Enums;
using MyAccountingApp.Domain.ValueObjects;

public class OptionTransaction
{
    public Transaction Transaction { get; private set; }

    public string Symbol { get; private set; }

    public string Isin { get; private set; }

    public decimal Quantity { get; private set; }

    public AssetTransactionType Type { get; private set; }

    public OptionTransaction(
        Transaction transaction,
        string symbol,
        string isin,
        decimal quantity,
        AssetTransactionType type)
    {
        Transaction = transaction ?? throw new ArgumentNullException(nameof(transaction));
        Symbol = symbol;
        Isin = isin;
        Quantity = quantity < 0 ? -quantity : quantity;
        Type = type;

        Validate();
    }

    private void Validate()
    {
        if (string.IsNullOrWhiteSpace(Symbol))
        {
            throw new ArgumentException("Symbol cannot be null or empty.");
        }

        if (Quantity <= 0)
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
    /// Returns a copy of this option transaction with the user-editable fields replaced. Every other
    /// field is carried over as it is, and this instance is not modified.
    /// </summary>
    /// <param name="transaction">The edited cash transaction.</param>
    /// <param name="symbol">The edited symbol.</param>
    /// <param name="isin">The edited ISIN.</param>
    /// <param name="quantity">The edited quantity.</param>
    /// <param name="type">The edited type.</param>
    /// <returns>The edited copy.</returns>
    /// <exception cref="ArgumentException">Thrown if the symbol is empty or the quantity is zero.</exception>
    public OptionTransaction CopyEdited(
        Transaction transaction,
        string symbol,
        string isin,
        decimal quantity,
        AssetTransactionType type)
    {
        OptionTransaction edited = (OptionTransaction)this.MemberwiseClone();
        edited.Transaction = transaction ?? throw new ArgumentNullException(nameof(transaction));
        edited.Symbol = symbol;
        edited.Isin = isin;
        edited.Quantity = Math.Abs(quantity);
        edited.Type = type;
        edited.Validate();
        return edited;
    }
}
