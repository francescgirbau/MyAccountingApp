using MyAccountingApp.Contracts;

namespace MyAccountingApp.Web.Components;

/// <summary>Values captured by the account dialog when the user confirms; <see cref="Id"/> is null for a new account.</summary>
public sealed record AccountFormValue(
    Guid? Id,
    string Name,
    string? Institution,
    string Kind,
    string Currency,
    decimal OwnershipPercent,
    DateTime? OpenedOn,
    DateTime? ClosedOn,
    string? Notes,
    Guid? LoanId = null);

/// <summary>A pattern assigned to an account, emitted by the assign dialog.</summary>
public sealed record AccountAssignValue(string Source, string Pattern, Guid AccountId);

/// <summary>A request to move a rule one place; <see cref="Offset"/> is -1 to move it up (stronger) and +1 to move it down.</summary>
public sealed record AccountRuleMove(Guid RuleId, int Offset);

/// <summary>The new pattern and account of an existing rule, emitted by the rule edit dialog.</summary>
public sealed record AccountRuleEditValue(Guid RuleId, string Pattern, Guid AccountId);

/// <summary>The kinds an account can have, in the order the form shows them.</summary>
public static class AccountKinds
{
    /// <summary>Gets the kind names, as the API spells them.</summary>
    public static IReadOnlyList<string> All { get; } = new[] { "Cash", "Funds", "Brokerage", "Crypto", "Property", "Liability" };
}

/// <summary>An account together with the rules that point to it, used to confirm its deletion.</summary>
public sealed record AccountDeleteTarget(AccountDto Account, int RuleCount);
