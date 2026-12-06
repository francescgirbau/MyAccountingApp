using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;

namespace MyAccountingApp.Application.Services;

/// <summary>
/// What one transaction did to the cash of the account it belongs to.
/// </summary>
/// <param name="Date">The day of the transaction.</param>
/// <param name="Currency">The currency.</param>
/// <param name="Delta">The change in cash: positive when money came in, negative when it left.</param>
public readonly record struct CashMovement(DateTime Date, string Currency, decimal Delta)
{
    /// <summary>
    /// Reads the movement of a transaction. A transaction stores its amount without sign: the direction
    /// comes from its category. A <c>TRANSFER</c> is money leaving (the pair of a <c>DEPOSIT</c>, which is
    /// money arriving), and an FX leg goes the way of its <see cref="FxLeg"/>.
    /// </summary>
    /// <param name="transaction">The transaction.</param>
    /// <returns>The movement; its change is zero when the direction cannot be known.</returns>
    public static CashMovement Of(Transaction transaction)
    {
        decimal amount = Math.Abs(transaction.Money.Amount);
        decimal sign = transaction.Category switch
        {
            TransactionCategory.INCOME or TransactionCategory.DIVIDEND or TransactionCategory.INTEREST => 1m,
            TransactionCategory.DEPOSIT or TransactionCategory.LOAN_IN or TransactionCategory.DIVESTMENT => 1m,
            TransactionCategory.EXPENSE or TransactionCategory.FEE or TransactionCategory.WITHHOLDING_TAX => -1m,
            TransactionCategory.TRANSFER or TransactionCategory.LOAN_OUT or TransactionCategory.INVESTMENT => -1m,
            TransactionCategory.FX_CONVERSION => transaction.FxLeg switch
            {
                FxLeg.In => 1m,
                FxLeg.Out => -1m,
                _ => 0m,
            },
            _ => 0m,
        };

        return new CashMovement(transaction.Date.Date, transaction.Money.Currency, sign * amount);
    }
}
