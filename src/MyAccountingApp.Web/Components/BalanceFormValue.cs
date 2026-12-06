namespace MyAccountingApp.Web.Components;

/// <summary>Values captured by the balance dialog when the user confirms; <see cref="Id"/> is null for a new checkpoint.</summary>
public sealed record BalanceFormValue(
    Guid? Id,
    DateTime Date,
    decimal Amount,
    string Currency,
    string? Note);
