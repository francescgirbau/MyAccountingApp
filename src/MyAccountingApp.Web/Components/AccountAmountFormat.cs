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

    /// <summary>Writes the EUR value of the cash held in one currency, or why it does not add up.</summary>
    /// <param name="cash">The cash of one currency.</param>
    /// <returns>The amount in EUR, or "No exchange rate".</returns>
    public static string CashEur(AccountCashDto cash) =>
        cash.ValueEur is decimal eur
            ? $"{eur.ToString("N2", CultureInfo.CurrentCulture)} EUR"
            : cash.Reason == "NoFxRate" ? "No exchange rate" : "—";

    /// <summary>Writes the sum in EUR of the currencies that have a rate, and says how many do not add up.</summary>
    /// <param name="cash">The cash of every currency.</param>
    /// <returns>The sum, with a note when some currency has no rate.</returns>
    public static string CashTotalEur(IReadOnlyList<AccountCashDto> cash)
    {
        decimal total = cash.Sum(c => c.ValueEur ?? 0m);
        int missing = cash.Count(c => c.ValueEur is null);
        string text = $"{total.ToString("N2", CultureInfo.CurrentCulture)} EUR";
        return missing == 0 ? text : $"{text} ({missing} without exchange rate, not counted)";
    }
}
