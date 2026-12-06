using MyAccountingApp.Domain.Entities;

namespace MyAccountingApp.Application.Services;

/// <summary>
/// Finds the account of a row from its source: the account of the first rule that matches it.
/// </summary>
public sealed class AccountAssignment
{
    private readonly IReadOnlyList<SourceRule> _rules;
    private readonly IReadOnlyDictionary<Guid, Account> _accounts;

    /// <summary>
    /// Initializes a new instance of the <see cref="AccountAssignment"/> class.
    /// </summary>
    /// <param name="rules">The rules, in order of precedence.</param>
    /// <param name="accounts">The accounts.</param>
    public AccountAssignment(IReadOnlyList<SourceRule> rules, IEnumerable<Account> accounts)
    {
        this._rules = rules;
        this._accounts = accounts.ToDictionary(account => account.Id);
    }

    /// <summary>
    /// Finds the first rule that matches a source.
    /// </summary>
    /// <param name="source">The source of a row, or null.</param>
    /// <returns>The rule, or null when no rule covers the source.</returns>
    public SourceRule? FindRule(string? source) =>
        this._rules.FirstOrDefault(rule => rule.Matches(source));

    /// <summary>
    /// Finds the account of a row.
    /// </summary>
    /// <param name="source">The source of the row, or null.</param>
    /// <returns>The account, or null when no rule covers the source.</returns>
    public Account? Find(string? source)
    {
        SourceRule? rule = this.FindRule(source);
        return rule is not null && this._accounts.TryGetValue(rule.AccountId, out Account? account) ? account : null;
    }
}
