namespace MyAccountingApp.Domain.ValueObjects;

/// <summary>
/// The balance a bank file reports at the end of a day, in one currency.
/// </summary>
/// <param name="Date">The day.</param>
/// <param name="Currency">The currency.</param>
/// <param name="Amount">The balance after the last row of that day.</param>
public readonly record struct BalanceReading(DateTime Date, string Currency, decimal Amount);
