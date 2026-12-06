using MyAccountingApp.Application.Interfaces;
using MyAccountingApp.Contracts;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;
using MyAccountingApp.Domain.Exceptions;
using MyAccountingApp.Domain.Interfaces;

namespace MyAccountingApp.Application.Services;

public sealed class AccountService : IAccountService
{
    private readonly IAccountRepository _accounts;
    private readonly ITransactionRepository _transactions;
    private readonly IPortfolioRepository _portfolio;
    private readonly IOptionTransactionRepository _options;
    private readonly IBalanceRepository _balances;
    private readonly ILoanRepository _loans;

    public AccountService(
        IAccountRepository accounts,
        ITransactionRepository transactions,
        IPortfolioRepository portfolio,
        IOptionTransactionRepository options,
        IBalanceRepository balances,
        ILoanRepository loans)
    {
        this._accounts = accounts;
        this._transactions = transactions;
        this._portfolio = portfolio;
        this._options = options;
        this._balances = balances;
        this._loans = loans;
    }

    public IReadOnlyList<AccountDto> GetAccounts() =>
        this._accounts.Get().Accounts.Select(ToDto).ToList();

    public AccountDto CreateAccount(SaveAccountRequest request)
    {
        this.RequireLinkableLoan(request);
        Account account = new(
            Guid.NewGuid(),
            request.Name,
            request.Institution,
            ParseKind(request.Kind),
            request.Currency,
            request.OwnershipPercent,
            request.OpenedOn,
            request.ClosedOn,
            request.Notes,
            request.LoanId);
        this._accounts.Modify(book =>
        {
            book.Accounts.Add(account);
            return true;
        });
        return ToDto(account);
    }

    public AccountDto? UpdateAccount(Guid id, SaveAccountRequest request)
    {
        this.RequireLinkableLoan(request);
        Account? updated = null;
        this._accounts.Modify(book =>
        {
            updated = book.Accounts.FirstOrDefault(a => a.Id == id);
            if (updated is null)
            {
                return false;
            }

            updated.Update(
                request.Name,
                request.Institution,
                ParseKind(request.Kind),
                request.Currency,
                request.OwnershipPercent,
                request.OpenedOn,
                request.ClosedOn,
                request.Notes,
                request.LoanId);
            return true;
        });
        return updated is null ? null : ToDto(updated);
    }

    public bool DeleteAccount(Guid id)
    {
        // The rows count is read before the file is locked: the data belongs to other repositories.
        int rows = this.CountRowsOf(id);
        int checkpoints = this._balances.GetAll().Count(c => c.AccountId == id);
        bool deleted = false;
        this._accounts.Modify(book =>
        {
            Account? account = book.Accounts.FirstOrDefault(a => a.Id == id);
            if (account is null)
            {
                return false;
            }

            int rules = book.Rules.Count(r => r.AccountId == id);
            if (rules > 0 || rows > 0 || checkpoints > 0)
            {
                throw new AccountInUseException(
                    $"The account '{account.Name}' cannot be deleted: {rules} rule(s) point to it, {rows} row(s) of data are assigned to it and it has {checkpoints} balance checkpoint(s). " +
                    "Delete its rules and checkpoints first; the data it holds is never deleted, it only becomes unassigned.");
            }

            book.Accounts.Remove(account);
            deleted = true;
            return true;
        });
        return deleted;
    }

    public IReadOnlyList<SourceRuleDto> GetRules() =>
        this._accounts.Get().Rules.Select(ToDto).ToList();

    public SourceRuleDto CreateRule(SaveSourceRuleRequest request)
    {
        SourceRule rule = new(Guid.NewGuid(), request.Pattern, request.AccountId);
        this._accounts.Modify(book =>
        {
            RequireAccount(book, request.AccountId);
            book.Rules.Add(rule);
            return true;
        });
        return ToDto(rule);
    }

    public SourceRuleDto? UpdateRule(Guid id, SaveSourceRuleRequest request)
    {
        SourceRule? updated = null;
        this._accounts.Modify(book =>
        {
            updated = book.Rules.FirstOrDefault(r => r.Id == id);
            if (updated is null)
            {
                return false;
            }

            RequireAccount(book, request.AccountId);
            updated.Update(request.Pattern, request.AccountId);
            return true;
        });
        return updated is null ? null : ToDto(updated);
    }

    public IReadOnlyList<SourceRuleDto> ReorderRules(IReadOnlyList<Guid> ruleIds)
    {
        ArgumentNullException.ThrowIfNull(ruleIds);
        List<SourceRuleDto> reordered = new();
        this._accounts.Modify(book =>
        {
            // The whole list is required, so that an order read before another change is refused instead of dropping or hiding a rule.
            if (ruleIds.Count != book.Rules.Count || ruleIds.Distinct().Count() != ruleIds.Count || book.Rules.Any(r => !ruleIds.Contains(r.Id)))
            {
                throw new ArgumentException("The order must list every existing rule exactly once.", nameof(ruleIds));
            }

            Dictionary<Guid, SourceRule> byId = book.Rules.ToDictionary(r => r.Id);
            bool changed = !book.Rules.Select(r => r.Id).SequenceEqual(ruleIds);
            book.Rules.Clear();
            book.Rules.AddRange(ruleIds.Select(id => byId[id]));
            reordered.AddRange(book.Rules.Select(ToDto));
            return changed;
        });
        return reordered;
    }

    public bool DeleteRule(Guid id)
    {
        bool deleted = false;
        this._accounts.Modify(book =>
        {
            deleted = book.Rules.RemoveAll(r => r.Id == id) > 0;
            return deleted;
        });
        return deleted;
    }

    public IReadOnlyList<UnassignedSourceDto> GetUnassignedSources()
    {
        AccountAssignment assignment = this.GetAssignment();
        return this.ReadRows()
            .Where(row => !string.IsNullOrWhiteSpace(row.Source) && assignment.FindRule(row.Source) is null)
            .GroupBy(row => row.Source!, StringComparer.Ordinal)
            .Select(group => new UnassignedSourceDto(
                group.Key,
                group.Count(),
                group.Min(row => row.Date),
                group.Max(row => row.Date)))
            .OrderBy(source => source.FirstDate)
            .ThenBy(source => source.Source, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public AccountAssignment GetAssignment()
    {
        AccountBook book = this._accounts.Get();
        return new AccountAssignment(book.Rules, book.Accounts);
    }

    private static AccountKind ParseKind(string kind) =>
        Enum.TryParse(kind, ignoreCase: true, out AccountKind parsed) && Enum.IsDefined(parsed)
            ? parsed
            : throw new ArgumentException($"Invalid account kind: {kind}", nameof(kind));

    private static void RequireAccount(AccountBook book, Guid accountId)
    {
        if (book.Accounts.All(a => a.Id != accountId))
        {
            throw new ArgumentException("The account of the rule does not exist.", nameof(accountId));
        }
    }

    private static AccountDto ToDto(Account account) =>
        new(
            account.Id,
            account.Name,
            account.Institution,
            account.Kind.ToString(),
            account.Currency,
            account.OwnershipPercent,
            account.OpenedOn,
            account.ClosedOn,
            account.Notes,
            account.LoanId);

    private static SourceRuleDto ToDto(SourceRule rule) =>
        new(rule.Id, rule.Pattern, rule.AccountId);

    /// <summary>
    /// A linked loan must exist, be a debt of the owner and be in the currency of the account, so that its
    /// outstanding capital can stand for the value of the account. Read before the accounts file is locked.
    /// </summary>
    private void RequireLinkableLoan(SaveAccountRequest request)
    {
        if (request.LoanId is not Guid loanId)
        {
            return;
        }

        Loan loan = this._loans.GetById(loanId)
            ?? throw new ArgumentException("The loan does not exist.", nameof(request));
        if (loan.Direction != LoanDirection.Borrowed)
        {
            throw new ArgumentException("Only a loan you owe can be linked to a liability.", nameof(request));
        }

        if (!string.Equals(loan.Principal.Currency, request.Currency?.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException($"The currency of the account must be the one of the loan ({loan.Principal.Currency}).", nameof(request));
        }
    }

    private int CountRowsOf(Guid accountId)
    {
        AccountAssignment assignment = this.GetAssignment();
        return this.ReadRows().Count(row => assignment.Find(row.Source)?.Id == accountId);
    }

    /// <summary>
    /// The source and date of every transaction, lot and option, which are the rows an account owns.
    /// </summary>
    private IEnumerable<(string? Source, DateTime Date)> ReadRows()
    {
        foreach (Transaction transaction in this._transactions.GetAll())
        {
            yield return (transaction.Source, transaction.Date);
        }

        foreach (AssetTransaction lot in this._portfolio.GetAllTransactions())
        {
            yield return (lot.Source, lot.Transaction.Date);
        }

        foreach (OptionTransaction option in this._options.GetAll())
        {
            yield return (option.Transaction.Source, option.Transaction.Date);
        }
    }
}
