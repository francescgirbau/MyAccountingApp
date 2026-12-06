using MyAccountingApp.Domain.ValueObjects;

namespace MyAccountingApp.Domain.Interfaces;

/// <summary>
/// Reads the balances of the files that carry them: the balance column of ABN AMRO, Revolut and Degiro files and
/// the ending cash of each currency of an IBKR annual statement.
/// It reads only: no transaction is created.
/// </summary>
public interface IBalanceCsvReader
{
    /// <summary>
    /// Reads the balance at the end of each day and currency of a file.
    /// </summary>
    /// <param name="filePath">The file.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>
    /// The readings, the oldest first; empty when the file has no usable balance.
    /// Null when the file is not of a format that carries a balance.
    /// </returns>
    Task<IReadOnlyList<BalanceReading>?> ReadAsync(string filePath, CancellationToken cancellationToken = default);
}
