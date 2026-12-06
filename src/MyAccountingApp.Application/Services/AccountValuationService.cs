using MyAccountingApp.Application.DTOs;
using MyAccountingApp.Application.Interfaces;
using MyAccountingApp.Contracts;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;
using MyAccountingApp.Domain.Exceptions;
using MyAccountingApp.Domain.Interfaces;
using MyAccountingApp.Domain.ValueObjects;

namespace MyAccountingApp.Application.Services;

public sealed class AccountValuationService : IAccountValuationService
{
    /// <summary>The value is the last balance or value typed in up to the day.</summary>
    public const string CheckpointSource = "checkpoint";

    /// <summary>The value is the outstanding capital of the loan the account follows.</summary>
    public const string LoanSource = "loan";

    /// <summary>There is no value: the kind has no valuation yet, or no data up to the day.</summary>
    public const string NoSource = "none";

    /// <summary>There is a value but no rate to convert it to EUR: <c>ValueEur</c> stays null instead of a made-up 0.</summary>
    public const string NoFxRateReason = "NoFxRate";

    private readonly IAccountRepository _accounts;
    private readonly IBalanceRepository _balances;
    private readonly ILoanQuery _loans;
    private readonly IToEurConverter _toEur;

    public AccountValuationService(IAccountRepository accounts, IBalanceRepository balances, ILoanQuery loans, IToEurConverter toEur)
    {
        this._accounts = accounts;
        this._balances = balances;
        this._loans = loans;
        this._toEur = toEur;
    }

    public async Task<AccountValuationDto?> GetAsync(Guid accountId, DateTime asOf, CancellationToken cancellationToken = default)
    {
        Account? account = this._accounts.Get().Accounts.FirstOrDefault(a => a.Id == accountId);
        return account is null
            ? null
            : await this.ValuateAsync(account, asOf.Date, this._balances.GetAll().Where(c => c.AccountId == accountId).ToList(), cancellationToken);
    }

    public async Task<AccountValuesDto?> GetValuesAsync(Guid accountId, DateTime asOf, CancellationToken cancellationToken = default)
    {
        Account? account = this._accounts.Get().Accounts.FirstOrDefault(a => a.Id == accountId);
        if (account is null)
        {
            return null;
        }

        if (account.Kind != AccountKind.Property && account.Kind != AccountKind.Liability && account.Kind != AccountKind.Crypto)
        {
            throw new ArgumentException("Values are only kept for properties, liabilities and crypto accounts.", nameof(accountId));
        }

        List<BalanceCheckpoint> checkpoints = this._balances.GetAll().Where(c => c.AccountId == accountId).ToList();
        AccountValuationDto valuation = await this.ValuateAsync(account, asOf.Date, checkpoints, cancellationToken);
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

    private async Task<AccountValuationDto> ValuateAsync(Account account, DateTime day, List<BalanceCheckpoint> checkpoints, CancellationToken cancellationToken)
    {
        int sign = account.Kind == AccountKind.Liability ? -1 : 1;

        // A crypto account holds a quantity of coins typed in, read like the value of a property: the last one up to the day.
        (decimal Value, DateTime AsOf, string Source)? found = account.Kind switch
        {
            AccountKind.Cash or AccountKind.Property or AccountKind.Liability or AccountKind.Crypto when account.LoanId is null =>
                FromCheckpoint(checkpoints, account.Currency, day),
            AccountKind.Liability => this.FromLoan(account, day),
            _ => null,
        };

        if (found is null)
        {
            return new AccountValuationDto(account.Id, day, account.Currency, null, null, null, sign, NoSource);
        }

        decimal value = found.Value.Value;
        decimal ownShare = value * account.OwnershipPercent / 100m;
        (decimal? valueEur, decimal? ownShareEur, string? reason) = await this.ToEurAsync(account.Currency, value, ownShare, day, cancellationToken);
        return new AccountValuationDto(
            account.Id,
            day,
            account.Currency,
            value,
            found.Value.AsOf,
            ownShare,
            sign,
            found.Value.Source,
            valueEur,
            ownShareEur,
            reason);
    }

    /// <summary>
    /// Converts at the rate of the day of the valuation, not the day of the data behind it: the quantity or the balance holds
    /// from its last entry, but the price and the exchange rate are those of the day asked. As the rest of the app does, it is
    /// the exact rate or the one up to five days before. Without any, there is no EUR value and the reason says so.
    /// </summary>
    private async Task<(decimal? ValueEur, decimal? OwnShareEur, string? Reason)> ToEurAsync(
        string currency,
        decimal value,
        decimal ownShare,
        DateTime day,
        CancellationToken cancellationToken)
    {
        DateOnly rateDay = DateOnly.FromDateTime(day);
        try
        {
            EurConversionDto whole = await this._toEur.ToEurAsync(new Money(value, currency), rateDay, cancellationToken);
            EurConversionDto share = await this._toEur.ToEurAsync(new Money(ownShare, currency), rateDay, cancellationToken);
            return (whole.AmountEur, share.AmountEur, null);
        }
        catch (ConversionNotAvailableException)
        {
            return (null, null, NoFxRateReason);
        }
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
