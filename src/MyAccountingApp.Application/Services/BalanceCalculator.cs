using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;

namespace MyAccountingApp.Application.Services;

/// <summary>
/// A checkpoint set against what the transactions add up to.
/// </summary>
/// <param name="Checkpoint">The checkpoint.</param>
/// <param name="Calculated">The balance the transactions give at its day.</param>
/// <param name="Difference">Real minus calculated.</param>
/// <param name="Matches">True when the difference is below the tolerance.</param>
public sealed record CheckpointEvaluation(BalanceCheckpoint Checkpoint, decimal Calculated, decimal Difference, bool Matches);

/// <summary>
/// The rules of the balance of a cash account. The real balance is what the bank says; the calculated one
/// starts from the oldest real balance (the anchor) and adds the transactions after it. Nothing is rounded.
/// </summary>
public static class BalanceCalculator
{
    /// <summary>The difference below which a real and a calculated balance are the same.</summary>
    public const decimal Tolerance = 0.01m;

    /// <summary>
    /// Tells whether a difference is small enough to be no difference.
    /// </summary>
    /// <param name="difference">Real minus calculated.</param>
    /// <returns>True when its absolute value is below the tolerance.</returns>
    public static bool IsWithinTolerance(decimal difference) => Math.Abs(difference) < Tolerance;

    /// <summary>
    /// Finds the oldest checkpoint of a currency. On the same day a manual one wins over one read from a file.
    /// </summary>
    /// <param name="checkpoints">The checkpoints of one account.</param>
    /// <param name="currency">The currency.</param>
    /// <returns>The anchor, or null when the currency has no checkpoint.</returns>
    public static BalanceCheckpoint? Anchor(IEnumerable<BalanceCheckpoint> checkpoints, string currency) =>
        checkpoints
            .Where(c => c.Currency == currency)
            .OrderBy(c => c.Date)
            .ThenByDescending(c => c.Origin == BalanceOrigin.Manual)
            .FirstOrDefault();

    /// <summary>
    /// Finds the real balance on a day: the last checkpoint of the currency on that day or before.
    /// On the same day a manual one wins over one read from a file.
    /// </summary>
    /// <param name="checkpoints">The checkpoints of one account.</param>
    /// <param name="currency">The currency.</param>
    /// <param name="asOf">The day.</param>
    /// <returns>The checkpoint, or null when there is none up to that day.</returns>
    public static BalanceCheckpoint? Real(IEnumerable<BalanceCheckpoint> checkpoints, string currency, DateTime asOf) =>
        checkpoints
            .Where(c => c.Currency == currency && c.Date <= asOf.Date)
            .OrderByDescending(c => c.Date)
            .ThenByDescending(c => c.Origin == BalanceOrigin.Manual)
            .FirstOrDefault();

    /// <summary>
    /// Calculates the balance on a day: the anchor plus the movements after the anchor's day, up to that day.
    /// </summary>
    /// <param name="checkpoints">The checkpoints of one account.</param>
    /// <param name="movements">The movements of that account.</param>
    /// <param name="currency">The currency.</param>
    /// <param name="asOf">The day.</param>
    /// <returns>The balance, or null when the currency has no anchor, or the day is before it.</returns>
    public static decimal? Calculated(IEnumerable<BalanceCheckpoint> checkpoints, IEnumerable<CashMovement> movements, string currency, DateTime asOf)
    {
        BalanceCheckpoint? anchor = Anchor(checkpoints, currency);
        if (anchor is null || asOf.Date < anchor.Date)
        {
            return null;
        }

        decimal after = movements
            .Where(m => m.Currency == currency && m.Date > anchor.Date && m.Date <= asOf.Date)
            .Sum(m => m.Delta);
        return anchor.Amount + after;
    }

    /// <summary>
    /// Sets every checkpoint of an account against what the movements add up to at its day.
    /// </summary>
    /// <param name="checkpoints">The checkpoints of one account.</param>
    /// <param name="movements">The movements of that account.</param>
    /// <returns>One evaluation per checkpoint, the oldest first.</returns>
    public static IReadOnlyList<CheckpointEvaluation> Evaluate(IReadOnlyCollection<BalanceCheckpoint> checkpoints, IReadOnlyCollection<CashMovement> movements) =>
        checkpoints
            .OrderBy(c => c.Date)
            .ThenBy(c => c.Currency, StringComparer.Ordinal)
            .ThenBy(c => c.Origin)
            .Select(c =>
            {
                // The anchor is never after the checkpoint, so there is always a calculated balance.
                decimal calculated = Calculated(checkpoints, movements, c.Currency, c.Date) ?? c.Amount;
                decimal difference = c.Amount - calculated;
                return new CheckpointEvaluation(c, calculated, difference, IsWithinTolerance(difference));
            })
            .ToList();
}
