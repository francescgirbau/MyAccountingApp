namespace MyAccountingApp.Contracts;

/// <summary>
/// A real balance of an account and whether the transactions add up to it.
/// </summary>
/// <param name="Id">The checkpoint.</param>
/// <param name="AccountId">The account.</param>
/// <param name="Date">The day, at whose end the balance holds.</param>
/// <param name="Amount">The real balance, as the bank reports it.</param>
/// <param name="Currency">The currency.</param>
/// <param name="Origin"><c>Csv</c> or <c>Manual</c>.</param>
/// <param name="SourceRef">The file it was read from, or null.</param>
/// <param name="Note">A free note, or null.</param>
/// <param name="CalculatedAmount">The balance the transactions give at that day, from the oldest checkpoint; null for an account that has no calculated balance (a Brokerage account).</param>
/// <param name="Difference">Real minus calculated, or null without a calculated balance.</param>
/// <param name="Matches">True when the difference is below 0.01, or null without a calculated balance: there is nothing to reconcile.</param>
public record BalanceCheckpointDto(
    Guid Id,
    Guid AccountId,
    DateTime Date,
    decimal Amount,
    string Currency,
    string Origin,
    string? SourceRef,
    string? Note,
    decimal? CalculatedAmount,
    decimal? Difference,
    bool? Matches);

/// <summary>
/// The balance of an account in one currency on a given day.
/// </summary>
/// <param name="Currency">The currency.</param>
/// <param name="RealAmount">The last checkpoint up to that day, or null when there is none.</param>
/// <param name="RealDate">The day of that checkpoint, or null.</param>
/// <param name="CalculatedAmount">The oldest checkpoint plus the transactions after it, or null without one.</param>
public record CurrencyBalanceDto(
    string Currency,
    decimal? RealAmount,
    DateTime? RealDate,
    decimal? CalculatedAmount);

/// <summary>
/// The balances of a Cash or Brokerage account (a Brokerage one has the real balance only): where it stands on a day and every checkpoint it has.
/// </summary>
/// <param name="AccountId">The account.</param>
/// <param name="AsOf">The day the balances are read at.</param>
/// <param name="Balances">One entry per currency with checkpoints.</param>
/// <param name="Checkpoints">Every checkpoint, the oldest first.</param>
public record AccountBalanceDto(
    Guid AccountId,
    DateTime AsOf,
    List<CurrencyBalanceDto> Balances,
    List<BalanceCheckpointDto> Checkpoints);

/// <summary>The fields of a manual checkpoint, to create one or to replace the fields of an existing one.</summary>
public sealed record SaveBalanceCheckpointRequest(
    DateTime Date,
    decimal Amount,
    string Currency,
    string? Note = null);

/// <summary>
/// What a file contributes in balance checkpoints. In a preview, nothing was saved yet:
/// <c>New</c> is what would be saved.
/// </summary>
/// <param name="File">The file name.</param>
/// <param name="Status"><c>Ready</c>, <c>NoAccount</c> (no rule covers the file), <c>NotCash</c> (the account is neither Cash nor Brokerage) or <c>NoBalances</c>.</param>
/// <param name="AccountName">The account the file belongs to, or null.</param>
/// <param name="Readings">How many balances (one per day and currency) the file carries.</param>
/// <param name="New">How many are not stored yet.</param>
/// <param name="Existing">How many were already stored: the same account, currency, day and origin.</param>
/// <param name="FirstDate">The first day of the readings, or null.</param>
/// <param name="LastDate">The last day of the readings, or null.</param>
public record BalanceImportDto(
    string File,
    string Status,
    string? AccountName,
    int Readings,
    int New,
    int Existing,
    DateTime? FirstDate,
    DateTime? LastDate);
