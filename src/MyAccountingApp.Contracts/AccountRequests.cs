namespace MyAccountingApp.Contracts;

/// <summary>The fields of an account, to create one or to replace the fields of an existing one.</summary>
public sealed record SaveAccountRequest(
    string Name,
    string Kind,
    string Currency,
    string? Institution = null,
    decimal OwnershipPercent = 100m,
    DateTime? OpenedOn = null,
    DateTime? ClosedOn = null,
    string? Notes = null,
    Guid? LoanId = null);

/// <summary>A rule assigning every row whose source matches the pattern to an account.</summary>
public sealed record SaveSourceRuleRequest(
    string Pattern,
    Guid AccountId);
