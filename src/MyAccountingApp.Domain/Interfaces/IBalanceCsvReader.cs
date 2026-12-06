using MyAccountingApp.Domain.ValueObjects;

namespace MyAccountingApp.Domain.Interfaces;

/// <summary>
/// Reads the balance column of the bank files that carry one (ABN AMRO and Revolut).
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
