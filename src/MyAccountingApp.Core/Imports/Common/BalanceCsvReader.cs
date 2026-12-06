namespace MyAccountingApp.Core.Imports.Common;

using System.Globalization;
using MyAccountingApp.Domain.Interfaces;
using MyAccountingApp.Domain.ValueObjects;

/// <summary>
/// Reads the balance column of the ABN AMRO (<c>endsaldo</c>) and Revolut (<c>Balance</c>) files.
/// The balance of a day is the one after the last row of that day, in file order.
/// </summary>
public class BalanceCsvReader : IBalanceCsvReader
{
    private const string RevolutHeaderPrefix = "Type,Product,Started Date";
    private const string AbnAmroHeaderPrefix = "accountNumber,mutationcode";

    private const int AbnFieldCount = 8;
    private const int AbnDateField = 2;
    private const int AbnEndBalanceField = 5;

    private const int RevolutFieldCount = 10;
    private const int RevolutStartedField = 2;
    private const int RevolutCurrencyField = 7;
    private const int RevolutStateField = 8;
    private const int RevolutBalanceField = 9;

    /// <inheritdoc/>
    public async Task<IReadOnlyList<BalanceReading>?> ReadAsync(string filePath, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        string[] lines = await File.ReadAllLinesAsync(filePath, cancellationToken);
        string header = lines.FirstOrDefault(line => !string.IsNullOrWhiteSpace(line))?.TrimStart('﻿') ?? string.Empty;
        string fileName = Path.GetFileName(filePath);

        if (fileName.StartsWith("ABN_", StringComparison.OrdinalIgnoreCase) || header.StartsWith(AbnAmroHeaderPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return ReadAbnAmro(lines);
        }

        if (header.StartsWith(RevolutHeaderPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return ReadRevolut(lines);
        }

        return null;
    }

    private static IReadOnlyList<BalanceReading> ReadAbnAmro(string[] lines)
    {
        Dictionary<(DateTime Date, string Currency), decimal> lastOfDay = new();
        foreach (string line in lines.Skip(1).Where(l => !string.IsNullOrWhiteSpace(l)))
        {
            List<string> fields = BankCsvImportService.ParseCsvLine(line);

            // The export writes NaN where it has no balance: such a row says nothing about the balance.
            if (fields.Count < AbnFieldCount
                || !DateTime.TryParseExact(fields[AbnDateField], "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime date)
                || !decimal.TryParse(fields[AbnEndBalanceField], NumberStyles.Any, CultureInfo.InvariantCulture, out decimal balance))
            {
                continue;
            }

            lastOfDay[(date.Date, "EUR")] = balance;
        }

        return ToReadings(lastOfDay);
    }

    private static IReadOnlyList<BalanceReading> ReadRevolut(string[] lines)
    {
        Dictionary<(DateTime Date, string Currency), decimal> lastOfDay = new();
        foreach (string line in lines.Skip(1).Where(l => !string.IsNullOrWhiteSpace(l)))
        {
            List<string> fields = BankCsvImportService.ParseCsvLine(line);

            if (fields.Count < RevolutFieldCount
                || fields[RevolutStateField] != "COMPLETED"
                || !DateTime.TryParse(fields[RevolutStartedField], CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime date)
                || !decimal.TryParse(fields[RevolutBalanceField], NumberStyles.Any, CultureInfo.InvariantCulture, out decimal balance))
            {
                continue;
            }

            string currency = fields[RevolutCurrencyField].ToUpperInvariant();
            if (currency.Length != 3)
            {
                continue;
            }

            lastOfDay[(date.Date, currency)] = balance;
        }

        return ToReadings(lastOfDay);
    }

    private static IReadOnlyList<BalanceReading> ToReadings(Dictionary<(DateTime Date, string Currency), decimal> lastOfDay) =>
        lastOfDay
            .OrderBy(entry => entry.Key.Date)
            .ThenBy(entry => entry.Key.Currency, StringComparer.Ordinal)
            .Select(entry => new BalanceReading(entry.Key.Date, entry.Key.Currency, entry.Value))
            .ToList();
}
