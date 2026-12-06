namespace MyAccountingApp.Contracts;

public record AccountDto(
    Guid Id,
    string Name,
    string? Institution,
    string Kind,
    string Currency,
    decimal OwnershipPercent,
    DateTime? OpenedOn,
    DateTime? ClosedOn,
    string? Notes,
    Guid? LoanId = null);
