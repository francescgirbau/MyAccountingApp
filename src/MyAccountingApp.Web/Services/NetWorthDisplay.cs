using System.Globalization;
using MyAccountingApp.Contracts;

namespace MyAccountingApp.Web.Services;

/// <summary>
/// Words and figures of the net worth page: the names of the classes, the reasons a line does not add up, and the notes of the investments.
/// </summary>
public static class NetWorthDisplay
{
    /// <summary>Gets the title of a class of wealth.</summary>
    /// <param name="key">The key of the class.</param>
    /// <returns>The title.</returns>
    public static string ClassTitle(string key) => key switch
    {
        "Cash" => "Cash",
        "Investments" => "Investments",
        "Crypto" => "Crypto",
        "Property" => "Property",
        "Liability" => "Debts",
        _ => key,
    };

    /// <summary>Writes an amount in EUR with its sign: debts are shown as negative.</summary>
    /// <param name="amountEur">The amount, as a positive number for debts.</param>
    /// <param name="sign">+1 for assets, -1 for debts.</param>
    /// <returns>The amount, two decimals and the euro sign.</returns>
    public static string Eur(decimal amountEur, int sign = 1) =>
        $"{(sign < 0 && amountEur != 0m ? "−" : string.Empty)}{amountEur.ToString("N2", CultureInfo.CurrentCulture)} €";

    /// <summary>Writes the net worth, which can be negative.</summary>
    /// <param name="netWorthEur">The net worth.</param>
    /// <returns>The amount, two decimals and the euro sign.</returns>
    public static string NetWorth(decimal netWorthEur) =>
        $"{netWorthEur.ToString("N2", CultureInfo.CurrentCulture)} €";

    /// <summary>Writes the share of a class over the assets.</summary>
    /// <param name="fraction">The share as a fraction (0.25 is 25%), or null.</param>
    /// <returns>The percentage with one decimal, or a dash.</returns>
    public static string Percent(decimal? fraction) =>
        fraction is decimal value ? value.ToString("P1", CultureInfo.CurrentCulture) : "—";

    /// <summary>Writes the value of a line in its own currency: a quantity of coins for a crypto account.</summary>
    /// <param name="line">The line.</param>
    /// <returns>The value and its currency, or a dash when there is none.</returns>
    public static string Value(NetWorthLineDto line)
    {
        if (line.Value is not decimal value)
        {
            return "—";
        }

        string amount = line.Kind == "Crypto"
            ? value.ToString("0.########", CultureInfo.CurrentCulture)
            : value.ToString("N2", CultureInfo.CurrentCulture);
        return $"{amount} {line.Currency}";
    }

    /// <summary>Writes the own share of a line in EUR, or why there is none.</summary>
    /// <param name="line">The line.</param>
    /// <param name="sign">+1 for assets, -1 for debts.</param>
    /// <returns>The amount in EUR, or the reason it does not add up.</returns>
    public static string OwnShare(NetWorthLineDto line, int sign) =>
        line.OwnShareEur is decimal eur ? Eur(eur, sign) : Reason(line.Reason);

    /// <summary>Says why a line does not add up.</summary>
    /// <param name="reason">The reason the API gives.</param>
    /// <returns>A short text for the table.</returns>
    public static string Reason(string? reason) => reason switch
    {
        "NoValue" => "No value yet",
        "NoFxRate" => "No exchange rate",
        "OnlyAvailableToday" => "Only available today",
        _ => "—",
    };

    /// <summary>Writes the tooltip of data that is old.</summary>
    /// <param name="ageDays">The age of the data in days.</param>
    /// <returns>The tooltip.</returns>
    public static string StaleTooltip(int ageDays) => ageDays == 1 ? "Data from 1 day ago" : $"Data from {ageDays} days ago";

    /// <summary>Writes the notes under the line of the investments.</summary>
    /// <param name="investments">What the line is made of, or null when the day is not today.</param>
    /// <returns>The notes, in the order they are shown.</returns>
    public static IReadOnlyList<string> InvestmentNotes(NetWorthInvestmentsDto? investments)
    {
        List<string> notes = new();
        if (investments is not null && investments.PositionsAtCost > 0)
        {
            notes.Add($"{investments.PositionsAtCost} {(investments.PositionsAtCost == 1 ? "position" : "positions")} valued at cost ({Eur(investments.AtCostEur)}), as they have no price.");
        }

        if (investments is not null && investments.PositionsWithoutValue > 0)
        {
            notes.Add($"{investments.PositionsWithoutValue} {(investments.PositionsWithoutValue == 1 ? "position has" : "positions have")} no price and no exchange rate to convert the cost: not counted.");
        }

        return notes;
    }

    /// <summary>Tells whether a line has a detail to show: positions, or the cash of each currency.</summary>
    /// <param name="line">The line.</param>
    /// <returns>True for a Funds, Brokerage or Cash account and for the investments without an account.</returns>
    public static bool HasDetail(NetWorthLineDto line) => line.Positions is not null || line.CashBalances is { Count: > 0 };

    /// <summary>Warns that some currency of the cash of a line has no exchange rate, so that part does not add up.</summary>
    /// <param name="line">The line.</param>
    /// <returns>The warning, or null when every currency of the cash is counted.</returns>
    public static string? PartialCashWarning(NetWorthLineDto line)
    {
        int missing = line.CashBalances?.Count(c => c.ValueEur is null) ?? 0;
        return missing == 0
            ? null
            : $"{missing} {(missing == 1 ? "currency has" : "currencies have")} no exchange rate: that cash is not counted.";
    }

    /// <summary>Gives a key that tells a line from the others, the one without an account too.</summary>
    /// <param name="line">The line.</param>
    /// <returns>The id of the account, or a fixed key for the line without an account.</returns>
    public static string LineKey(NetWorthLineDto line) => line.AccountId?.ToString() ?? "unassigned";

    /// <summary>Writes the quantity of a position: fractional for funds.</summary>
    /// <param name="quantity">The quantity.</param>
    /// <returns>The quantity with up to four decimals.</returns>
    public static string PositionQuantity(decimal quantity) => quantity.ToString("#,##0.####", CultureInfo.CurrentCulture);

    /// <summary>Writes the value of a position in EUR, or why it has none.</summary>
    /// <param name="position">The position.</param>
    /// <returns>The value, or a text that says it does not add up.</returns>
    public static string PositionValue(AccountPositionDto position) =>
        position.ValueEur is decimal eur ? Eur(eur) : "No price, no exchange rate";

    /// <summary>Says that options are open and not counted.</summary>
    /// <param name="openOptionCount">How many option contracts are open.</param>
    /// <returns>The note, or null when there are none.</returns>
    public static string? OptionsNote(int openOptionCount) => openOptionCount switch
    {
        0 => null,
        1 => "1 open option contract is not counted: options have no market price.",
        _ => $"{openOptionCount} open option contracts are not counted: options have no market price.",
    };

    /// <summary>Warns about the investments that belong to no counted account.</summary>
    /// <param name="netWorth">The net worth.</param>
    /// <returns>The warning, or null when every position is in an account.</returns>
    public static string? UnassignedWarning(NetWorthDto netWorth) =>
        netWorth.Classes.SelectMany(c => c.Lines).Any(l => l.AccountId is null && l.Kind == "Investments")
            ? "Some investments are not in any open Funds or Brokerage account (no source rule assigns them, or their account is closed). They count in the investments, but assign them to an account."
            : null;

    /// <summary>Writes the warning at the top of the page.</summary>
    /// <param name="netWorth">The net worth.</param>
    /// <returns>The warning, or null when there is nothing to warn about.</returns>
    public static string? Warning(NetWorthDto netWorth)
    {
        List<string> parts = new();
        if (netWorth.NotCountedAccountCount > 0)
        {
            parts.Add($"{netWorth.NotCountedAccountCount} {(netWorth.NotCountedAccountCount == 1 ? "account does" : "accounts do")} not add up (no value or no exchange rate)");
        }

        if (netWorth.StaleAccountCount > 0)
        {
            parts.Add($"{netWorth.StaleAccountCount} {(netWorth.StaleAccountCount == 1 ? "account has" : "accounts have")} data older than {netWorth.StaleAfterDays} days");
        }

        return parts.Count == 0 ? null : string.Join("; ", parts) + ".";
    }
}
