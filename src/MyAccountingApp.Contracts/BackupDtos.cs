namespace MyAccountingApp.Contracts;

/// <summary>
/// What a backup restore did. A count is null when the backup format does not hold that section,
/// which means the data of that section was left untouched.
/// </summary>
public sealed record BackupRestoreResultDto(
    string Message,
    int Version,
    int Transactions,
    int AssetTransactions,
    int OptionTransactions,
    int? Loans,
    int? LoanMovements,
    int? Accounts,
    int? Rules,
    int? BalanceCheckpoints,
    string? PreviousCopy);
