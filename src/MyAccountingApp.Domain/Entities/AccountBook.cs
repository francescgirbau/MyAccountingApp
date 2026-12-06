namespace MyAccountingApp.Domain.Entities;

/// <summary>
/// Everything stored about accounts: the accounts and the rules that assign data to them.
/// The order of the rules matters: a row belongs to the account of the first rule that matches it.
/// </summary>
public class AccountBook
{
    /// <summary>
    /// Gets or sets the accounts.
    /// </summary>
    public List<Account> Accounts { get; set; } = new();

    /// <summary>
    /// Gets or sets the rules, in order of precedence.
    /// </summary>
    public List<SourceRule> Rules { get; set; } = new();
}
