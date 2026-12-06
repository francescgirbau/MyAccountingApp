namespace MyAccountingApp.Core.Imports.Common;

using System.Globalization;
using MyAccountingApp.Domain.Interfaces;
using MyAccountingApp.Domain.ValueObjects;

/// <summary>
/// Reads the balance of the files that carry one: the balance column of ABN AMRO (<c>endsaldo</c>), Revolut (<c>Balance</c>)
/// and Degiro (<c>Saldo</c>) files, and the ending cash of each currency of an IBKR annual statement.
/// The balance of a day is the one after the last row of that day, in the order of the events.
/// </summary>
public class BalanceCsvReader : IBalanceCsvReader
{
    private const string RevolutHeaderPrefix = "Type,Product,Started Date";
    private const string AbnAmroHeaderPrefix = "accountNumber,mutationcode";
    private const string DegiroHeaderPrefix = "Fecha,Hora,Fecha valor";
    private const string IbkrFilePrefix = "U8997440_";
    private const string IbkrHeaderPrefix = "Statement,Header,";

    private const int AbnFieldCount = 8;
    private const int AbnDateField = 2;
    private const int AbnEndBalanceField = 5;

    private const int RevolutFieldCount = 10;
    private const int RevolutStartedField = 2;
    private const int RevolutCurrencyField = 7;
    private const int RevolutStateField = 8;
    private const int RevolutBalanceField = 9;

    private const int DegiroFieldCount = 11;
    private const int DegiroDateField = 0;
    private const int DegiroTimeField = 1;
    private const int DegiroBalanceCurrencyField = 9;
    private const int DegiroBalanceField = 10;

    private const string IbkrCashSection = "Cash Report";
    private const string IbkrEndingCash = "Ending Cash";
    private const string IbkrCurrencyColumn = "Currency";
    private const string IbkrTotalColumn = "Total";
    private const string IbkrLabelColumn = "Currency Summary";
    private const int IbkrDefaultLabelField = 2;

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

        if (header.StartsWith(DegiroHeaderPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return ReadDegiro(lines);
        }

        if (fileName.StartsWith(IbkrFilePrefix, StringComparison.OrdinalIgnoreCase) || header.StartsWith(IbkrHeaderPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return ReadIbkr(lines);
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

    /// <summary>
    /// Degiro lists the newest event first, with the balance after it in the currency of the row. The last balance of a day and
    /// currency is the one of its latest event: ties on the minute are broken by the order of the file, read backwards when it is newest first.
    /// </summary>
    private static IReadOnlyList<BalanceReading> ReadDegiro(string[] lines)
    {
        List<(DateTime Date, string Time, string Currency, decimal Balance)> events = new();
        foreach (string line in lines.Skip(1).Where(l => !string.IsNullOrWhiteSpace(l)))
        {
            List<string> fields = BankCsvImportService.ParseCsvLine(line);
            string currency = fields.Count < DegiroFieldCount ? string.Empty : fields[DegiroBalanceCurrencyField].Trim().ToUpperInvariant();
            if (currency.Length != 3
                || !DateTime.TryParseExact(fields[DegiroDateField].Trim(), "dd-MM-yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime date)
                || !TryParseEuropean(fields[DegiroBalanceField], out decimal balance))
            {
                continue;
            }

            events.Add((date.Date, fields[DegiroTimeField].Trim(), currency, balance));
        }

        // The file is newest first when its first event is not older than its last one.
        if (events.Count > 1 && (events[0].Date, events[0].Time).CompareTo((events[^1].Date, events[^1].Time)) >= 0)
        {
            events.Reverse();
        }

        Dictionary<(DateTime Date, string Currency), decimal> lastOfDay = new();
        foreach ((DateTime date, string time, string currency, decimal balance) in events.OrderBy(e => e.Date).ThenBy(e => e.Time, StringComparer.Ordinal))
        {
            lastOfDay[(date, currency)] = balance;
        }

        return ToReadings(lastOfDay);
    }

    /// <summary>
    /// The annual statement of IBKR: the <c>Ending Cash</c> row of each currency of the Cash Report (not the one of the base
    /// currency summary), on the last day of the period of the statement.
    /// </summary>
    private static IReadOnlyList<BalanceReading> ReadIbkr(string[] lines)
    {
        DateTime? periodEnd = null;
        List<string>? header = null;
        Dictionary<(DateTime Date, string Currency), decimal> endingCash = new();
        List<(string Currency, decimal Amount)> rows = new();

        foreach (string line in lines.Where(l => !string.IsNullOrWhiteSpace(l)))
        {
            List<string> fields = BankCsvImportService.ParseCsvLine(line.TrimStart('﻿'));
            if (fields.Count < 2)
            {
                continue;
            }

            if (fields[0] == "Statement" && fields[1] == "Data" && fields.Count >= 4 && fields[2].Trim() == "Period")
            {
                periodEnd = ParseIbkrPeriodEnd(fields[3]);
            }
            else if (fields[0] == IbkrCashSection && fields[1] == "Header")
            {
                header = fields.Select(f => f.Trim()).ToList();
            }
            else if (fields[0] == IbkrCashSection && fields[1] == "Data" && header is not null)
            {
                int labelField = header.IndexOf(IbkrLabelColumn) is int label and >= 0 ? label : IbkrDefaultLabelField;
                int currencyField = header.IndexOf(IbkrCurrencyColumn);
                int totalField = header.IndexOf(IbkrTotalColumn) is int total and >= 0 ? total : currencyField + 1;
                if (currencyField < 0 || fields.Count <= Math.Max(totalField, Math.Max(labelField, currencyField)) || fields[labelField].Trim() != IbkrEndingCash)
                {
                    continue;
                }

                // "Base Currency Summary" and any other label that is not a currency code are not a currency of the account.
                string currency = fields[currencyField].Trim();
                if (currency.Length == 3 && currency.All(char.IsUpper) && decimal.TryParse(fields[totalField], NumberStyles.Any, CultureInfo.InvariantCulture, out decimal amount))
                {
                    rows.Add((currency, amount));
                }
            }
        }

        // Without the period there is no day to date the cash at: it is not guessed.
        if (periodEnd is DateTime day)
        {
            foreach ((string currency, decimal amount) in rows)
            {
                endingCash[(day, currency)] = amount;
            }
        }

        return ToReadings(endingCash);
    }

    /// <summary>The last day of a period such as <c>January 1, 2024 - December 31, 2024</c>; a single day is its own end.</summary>
    private static DateTime? ParseIbkrPeriodEnd(string period)
    {
        string last = period.Split(" - ", StringSplitOptions.TrimEntries)[^1];
        return DateTime.TryParseExact(last, "MMMM d, yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime end) ? end.Date : null;
    }

    private static bool TryParseEuropean(string value, out decimal result)
    {
        try
        {
            result = CsvParsing.ParseEuropeanDecimal(value);
            return !string.IsNullOrWhiteSpace(value);
        }
        catch (FormatException)
        {
            result = 0m;
            return false;
        }
    }

    private static IReadOnlyList<BalanceReading> ToReadings(Dictionary<(DateTime Date, string Currency), decimal> lastOfDay) =>
        lastOfDay
            .OrderBy(entry => entry.Key.Date)
            .ThenBy(entry => entry.Key.Currency, StringComparer.Ordinal)
            .Select(entry => new BalanceReading(entry.Key.Date, entry.Key.Currency, entry.Value))
            .ToList();
}
