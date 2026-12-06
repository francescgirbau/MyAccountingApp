namespace MyAccountingApp.Contracts;

public record SourceRuleDto(
    Guid Id,
    string Pattern,
    Guid AccountId);
