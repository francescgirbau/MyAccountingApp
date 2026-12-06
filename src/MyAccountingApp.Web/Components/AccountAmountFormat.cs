using System.Globalization;
using MyAccountingApp.Contracts;

namespace MyAccountingApp.Web.Components;

/// <summary>How the account panels write an amount: money with two decimals, coins with up to eight.</summary>
public static class AccountAmountFormat
{
    /// <summary>Writes an amount of the account: a quantity of coins for a crypto account, money otherwise.</summary>
    /// <param name="amount">The amount.</param>
    /// <param name="account">The account it belongs to.</param>
    /// <returns>The amount as text, without currency.</returns>
    public static string Amount(decimal amount, AccountDto account) =>
        account.Kind == "Crypto"
            ? amount.ToString("0.########", CultureInfo.CurrentCulture)
            : amount.ToString("N2", CultureInfo.CurrentCulture);

    /// <summary>Writes the EUR value of a valuation, or why there is none.</summary>
    /// <param name="amountEur">The EUR amount, or null.</param>
    /// <param name="valuation">The valuation it comes from.</param>
    /// <returns>The amount in EUR, "No rate" when there is a value but no exchange rate, or a dash.</returns>
    public static string Eur(decimal? amountEur, AccountValuationDto valuation) =>
        amountEur is decimal eur
            ? $"{eur.ToString("N2", CultureInfo.CurrentCulture)} EUR"
            : valuation.EurReason == "NoFxRate" ? "No exchange rate" : "—";
}
