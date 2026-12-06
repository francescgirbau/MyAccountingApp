using MyAccountingApp.Application.Services;
using MyAccountingApp.Contracts;

namespace MyAccountingApp.Application.Interfaces;

/// <summary>
/// Accounts, the rules that assign imported data to them, and the sources still unassigned.
/// Nothing stored on a transaction, lot or option changes: the assignment is computed on reading.
/// </summary>
public interface IAccountService
{
    /// <summary>Lists the accounts.</summary>
    /// <returns>Every account.</returns>
    IReadOnlyList<AccountDto> GetAccounts();

    /// <summary>Creates an account.</summary>
    /// <param name="request">The fields of the account.</param>
    /// <returns>The new account.</returns>
    /// <exception cref="ArgumentException">A field is not valid.</exception>
    AccountDto CreateAccount(SaveAccountRequest request);

    /// <summary>Replaces the fields of an account.</summary>
    /// <param name="id">The account.</param>
    /// <param name="request">The new fields.</param>
    /// <returns>The account, or null when it does not exist.</returns>
    /// <exception cref="ArgumentException">A field is not valid.</exception>
    AccountDto? UpdateAccount(Guid id, SaveAccountRequest request);

    /// <summary>Deletes an account that has no rules and no data assigned.</summary>
    /// <param name="id">The account.</param>
    /// <returns>True when deleted, false when it does not exist.</returns>
    /// <exception cref="MyAccountingApp.Domain.Exceptions.AccountInUseException">Rules or data depend on it.</exception>
    bool DeleteAccount(Guid id);

    /// <summary>Lists the rules, in order of precedence.</summary>
    /// <returns>Every rule.</returns>
    IReadOnlyList<SourceRuleDto> GetRules();

    /// <summary>Creates a rule, after the existing ones.</summary>
    /// <param name="request">The pattern and the account.</param>
    /// <returns>The new rule.</returns>
    /// <exception cref="ArgumentException">The pattern is empty or the account does not exist.</exception>
    SourceRuleDto CreateRule(SaveSourceRuleRequest request);

    /// <summary>Replaces the pattern and the account of a rule.</summary>
    /// <param name="id">The rule.</param>
    /// <param name="request">The new pattern and account.</param>
    /// <returns>The rule, or null when it does not exist.</returns>
    /// <exception cref="ArgumentException">The pattern is empty or the account does not exist.</exception>
    SourceRuleDto? UpdateRule(Guid id, SaveSourceRuleRequest request);

    /// <summary>Changes the order of precedence of the rules; nothing else about them changes.</summary>
    /// <param name="ruleIds">Every existing rule exactly once, in the new order.</param>
    /// <returns>The rules in the new order.</returns>
    /// <exception cref="ArgumentException">The list repeats a rule, names one that does not exist or leaves one out.</exception>
    IReadOnlyList<SourceRuleDto> ReorderRules(IReadOnlyList<Guid> ruleIds);

    /// <summary>Deletes a rule; the data it assigned becomes unassigned.</summary>
    /// <param name="id">The rule.</param>
    /// <returns>True when deleted, false when it does not exist.</returns>
    bool DeleteRule(Guid id);

    /// <summary>Lists each source no rule covers, with how many rows carry it and their first and last date.</summary>
    /// <returns>The sources, the oldest data first.</returns>
    IReadOnlyList<UnassignedSourceDto> GetUnassignedSources();

    /// <summary>Reads the rules once, to find the account of many rows.</summary>
    /// <returns>The assignment as it is now.</returns>
    AccountAssignment GetAssignment();
}
