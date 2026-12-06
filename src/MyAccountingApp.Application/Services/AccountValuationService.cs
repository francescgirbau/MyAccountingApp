using MyAccountingApp.Application.Interfaces;
using MyAccountingApp.Contracts;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;
using MyAccountingApp.Domain.Interfaces;

namespace MyAccountingApp.Application.Services;

public sealed class AccountValuationService : IAccountValuationService
{
    /// <summary>The value is the last balance or value typed in up to the day.</summary>
    public const string CheckpointSource = "checkpoint";

    /// <summary>The value is the outstanding capital of the loan the account follows.</summary>
    public const string LoanSource = "loan";

    /// <summary>There is no value: the kind has no valuation yet, or no data up to the day.</summary>
    public const string NoSource = "none";

    private readonly IAccountRepository _accounts;
    private readonly IBalanceRepository _balances;
    private readonly ILoanQuery _loans;

    public AccountValuationService(IAccountRepository accounts, IBalanceRepository balances, ILoanQuery loans)
    {
        this._accounts = accounts;
        this._balances = balances;
        this._loans = loans;
    }

    public AccountValuationDto? Get(Guid accountId, DateTime asOf)
    {
        Account? account = this._accounts.Get().Accounts.FirstOrDefault(a => a.Id == accountId);
        return account is null ? null : this.Valuate(account, asOf.Date, this._balances.GetAll().Where(c => c.AccountId == accountId).ToList());
    }

    public AccountValuesDto? GetValues(Guid accountId, DateTime asOf)
    {
        Account? account = this._accounts.Get().Accounts.FirstOrDefault(a => a.Id == accountId);
        if (account is null)
        {
            return null;
        }

        if (account.Kind != AccountKind.Property && account.Kind != AccountKind.Liability)
        {
            throw new ArgumentException("Values are only kept for properties and liabilities.", nameof(accountId));
        }

        List<BalanceCheckpoint> checkpoints = this._balances.GetAll().Where(c => c.AccountId == accountId).ToList();
        AccountValuationDto valuation = this.Valuate(account, asOf.Date, checkpoints);
        if (account.LoanId is Guid loanId)
        {
            return new AccountValuesDto(accountId, valuation, loanId, this._loans.GetById(loanId)?.Counterparty, new List<AccountValueEntryDto>());
        }

        List<AccountValueEntryDto> entries = checkpoints
            .OrderByDescending(c => c.Date)
            .Select(c => new AccountValueEntryDto(c.Id, c.Date, c.Amount, c.Currency, c.Note))
            .ToList();
        return new AccountValuesDto(accountId, valuation, null, null, entries);
    }

    private static (decimal Value, DateTime AsOf, string Source)? FromCheckpoint(List<BalanceCheckpoint> checkpoints, string currency, DateTime day)
    {
        BalanceCheckpoint? last = BalanceCalculator.Real(checkpoints, currency, day);
        return last is null ? null : (last.Amount, last.Date, CheckpointSource);
    }

    private AccountValuationDto Valuate(Account account, DateTime day, List<BalanceCheckpoint> checkpoints)
    {
        int sign = account.Kind == AccountKind.Liability ? -1 : 1;
        (decimal Value, DateTime AsOf, string Source)? found = account.Kind switch
        {
            AccountKind.Cash or AccountKind.Property or AccountKind.Liability when account.LoanId is null =>
                FromCheckpoint(checkpoints, account.Currency, day),
            AccountKind.Liability => this.FromLoan(account, day),
            _ => null,
        };

        if (found is null)
        {
            return new AccountValuationDto(account.Id, day, account.Currency, null, null, null, sign, NoSource);
        }

        decimal value = found.Value.Value;
        return new AccountValuationDto(
            account.Id,
            day,
            account.Currency,
            value,
            found.Value.AsOf,
            value * account.OwnershipPercent / 100m,
            sign,
            found.Value.Source);
    }

    private (decimal Value, DateTime AsOf, string Source)? FromLoan(Account account, DateTime day)
    {
        LoanOutstandingDto? outstanding = this._loans.GetOutstanding(account.LoanId!.Value, day);

        // A loan in another currency than the account cannot be added to it: it gives no value rather than a wrong one.
        return outstanding is null || !string.Equals(outstanding.Currency, account.Currency, StringComparison.OrdinalIgnoreCase)
            ? null
            : (outstanding.Outstanding, outstanding.AsOf, LoanSource);
    }
}
