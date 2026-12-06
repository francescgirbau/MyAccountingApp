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

    /// <summary>The value is that of the open positions of the account (the market price, or the cost without a price), plus the cash of a Brokerage account.</summary>
    public const string PositionsSource = "positions";

    /// <summary>There is no value: no data up to the day, or the day is not today for positions.</summary>
    public const string NoSource = "none";

    /// <summary>There is a value but no rate to convert it to EUR: <c>ValueEur</c> stays null instead of a made-up 0.</summary>
    public const string NoFxRateReason = "NoFxRate";

    private const string EurCurrency = "EUR";

    private readonly IAccountRepository _accounts;
    private readonly IBalanceRepository _balances;
    private readonly ILoanQuery _loans;
    private readonly IToEurConverter _toEur;
    private readonly IPortfolioOverviewQuery _overview;
    private readonly IOptionTransactionRepository _options;

    public AccountValuationService(
        IAccountRepository accounts,
        IBalanceRepository balances,
        ILoanQuery loans,
        IToEurConverter toEur,
        IPortfolioOverviewQuery overview,
        IOptionTransactionRepository options)
    {
        this._accounts = accounts;
        this._balances = balances;
        this._loans = loans;
        this._toEur = toEur;
        this._overview = overview;
        this._options = options;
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

    public async Task<UnassignedInvestmentsDto?> GetUnassignedInvestmentsAsync(
        DateTime asOf,
        IReadOnlyCollection<Guid> countedAccountIds,
        CancellationToken cancellationToken = default)
    {
        DateTime day = asOf.Date;
        if (day != DateTime.Today)
        {
            return null;
        }

        AccountAssignment assignment = this.Assignment();
        bool IsLeft(string? source) => assignment.Find(source) is not Account owner || !countedAccountIds.Contains(owner.Id);
        (List<AccountPositionDto> positions, DateTime? pricesDay) = await this.PositionsAsync(lot => IsLeft(lot.Source), day, cancellationToken);
        return new UnassignedInvestmentsDto(day, positions.Sum(p => p.ValueEur ?? 0m), pricesDay, positions, this.OpenOptionCount(IsLeft));
    }

    private static (decimal Value, DateTime AsOf, string Source)? FromCheckpoint(List<BalanceCheckpoint> checkpoints, string currency, DateTime day)
    {
        BalanceCheckpoint? last = BalanceCalculator.Real(checkpoints, currency, day);
        return last is null ? null : (last.Amount, last.Date, CheckpointSource);
    }

    private async Task<AccountValuationDto> ValuateAsync(Account account, DateTime day, List<BalanceCheckpoint> checkpoints, CancellationToken cancellationToken)
    {
        if (account.Kind == AccountKind.Funds || account.Kind == AccountKind.Brokerage)
        {
            return await this.ValuateInvestmentsAsync(account, day, checkpoints, cancellationToken);
        }

        if (account.Kind == AccountKind.Cash)
        {
            return await this.ValuateCashAsync(account, day, checkpoints, cancellationToken);
        }

        int sign = account.Kind == AccountKind.Liability ? -1 : 1;

        // A crypto account holds a quantity of coins typed in, read like the value of a property: the last one up to the day.
        (decimal Value, DateTime AsOf, string Source)? found = account.Kind switch
        {
            AccountKind.Property or AccountKind.Liability or AccountKind.Crypto when account.LoanId is null =>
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
    /// A Cash account is worth the real balance of each of its currencies, converted to EUR at the rate of the day. A currency with
    /// no rate does not add up and says so in its own line; the rest still counts.
    /// </summary>
    private async Task<AccountValuationDto> ValuateCashAsync(Account account, DateTime day, List<BalanceCheckpoint> checkpoints, CancellationToken cancellationToken)
    {
        List<AccountCashDto> cash = await this.CashBalancesAsync(account, day, checkpoints, cancellationToken);
        if (cash.Count == 0)
        {
            return new AccountValuationDto(account.Id, day, account.Currency, null, null, null, 1, NoSource);
        }

        // The value in the currency of the account is its own balance; the other currencies only add to the EUR value.
        decimal? value = cash.FirstOrDefault(c => c.Currency == account.Currency)?.Amount;
        List<AccountCashDto> converted = cash.Where(c => c.ValueEur is not null).ToList();
        return new AccountValuationDto(
            account.Id,
            day,
            account.Currency,
            value,
            cash.Max(c => c.AsOf),
            value * account.OwnershipPercent / 100m,
            1,
            CheckpointSource,
            converted.Count == 0 ? null : converted.Sum(c => c.ValueEur),
            converted.Count == 0 ? null : converted.Sum(c => c.OwnShareEur),
            converted.Count == 0 ? NoFxRateReason : null,
            CashBalances: cash);
    }

    /// <summary>
    /// The real balance of each currency of an account up to a day (the last checkpoint of that currency), converted to EUR at the
    /// rate of the day, not that of the balance. A balance of zero is zero in any currency and needs no rate.
    /// </summary>
    private async Task<List<AccountCashDto>> CashBalancesAsync(Account account, DateTime day, List<BalanceCheckpoint> checkpoints, CancellationToken cancellationToken)
    {
        DateOnly rateDay = DateOnly.FromDateTime(day);
        List<AccountCashDto> cash = new();
        IEnumerable<string> currencies = checkpoints
            .Select(c => c.Currency)
            .Distinct()
            .OrderBy(currency => currency != account.Currency)
            .ThenBy(currency => currency, StringComparer.Ordinal);
        foreach (string currency in currencies)
        {
            BalanceCheckpoint? real = BalanceCalculator.Real(checkpoints, currency, day);
            if (real is null)
            {
                continue;
            }

            decimal ownShare = real.Amount * account.OwnershipPercent / 100m;
            if (real.Amount == 0m)
            {
                cash.Add(new AccountCashDto(currency, real.Amount, real.Date, 0m, 0m, null));
                continue;
            }

            try
            {
                EurConversionDto whole = await this._toEur.ToEurAsync(new Money(real.Amount, currency), rateDay, cancellationToken);
                EurConversionDto share = await this._toEur.ToEurAsync(new Money(ownShare, currency), rateDay, cancellationToken);
                cash.Add(new AccountCashDto(currency, real.Amount, real.Date, whole.AmountEur, share.AmountEur, null));
            }
            catch (ConversionNotAvailableException)
            {
                cash.Add(new AccountCashDto(currency, real.Amount, real.Date, null, null, NoFxRateReason));
            }
        }

        return cash;
    }

    /// <summary>
    /// A Funds account is worth its open positions: the lots of its sources, FIFO, at the market price in EUR, or at
    /// cost when the instrument has no price. A Brokerage account is worth those positions plus the cash it holds, per currency,
    /// in EUR. The portfolio knows no past, so only today has a value. The options have no market
    /// price: they are not counted, and only their number is said.
    /// </summary>
    private async Task<AccountValuationDto> ValuateInvestmentsAsync(Account account, DateTime day, List<BalanceCheckpoint> checkpoints, CancellationToken cancellationToken)
    {
        if (day != DateTime.Today)
        {
            return new AccountValuationDto(account.Id, day, EurCurrency, null, null, null, 1, NoSource);
        }

        AccountAssignment assignment = this.Assignment();
        bool IsOwn(string? source) => assignment.Find(source)?.Id == account.Id;
        (List<AccountPositionDto> positions, DateTime? pricesDay) = await this.PositionsAsync(lot => IsOwn(lot.Source), day, cancellationToken);
        List<AccountCashDto>? cash = account.Kind == AccountKind.Brokerage ? await this.CashBalancesAsync(account, day, checkpoints, cancellationToken) : null;
        decimal value = positions.Sum(p => p.ValueEur ?? 0m) + (cash?.Sum(c => c.ValueEur ?? 0m) ?? 0m);

        // The own share is that of the positions plus that of each currency of the cash, each converted on its own.
        decimal ownShare = (positions.Sum(p => p.ValueEur ?? 0m) * account.OwnershipPercent / 100m) + (cash?.Sum(c => c.OwnShareEur ?? 0m) ?? 0m);

        // The data is as old as its oldest part: the prices of the positions or the newest balance of the cash.
        List<DateTime> dataDays = new();
        if (pricesDay is DateTime pricesDate)
        {
            dataDays.Add(pricesDate);
        }

        if (cash is { Count: > 0 })
        {
            dataDays.Add(cash.Max(c => c.AsOf));
        }

        DateTime? asOf = dataDays.Count == 0 ? null : dataDays.Min();
        return new AccountValuationDto(
            account.Id,
            day,
            EurCurrency,
            value,
            asOf,
            ownShare,
            1,
            PositionsSource,
            value,
            ownShare,
            null,
            positions,
            this.OpenOptionCount(IsOwn),
            cash);
    }

    /// <summary>
    /// The positions of the lots a filter accepts, from the same overview the portfolio page shows. A position the overview could
    /// not value in EUR (no price, or no rate to convert it) is valued at its cost; without a rate for the cost either, it has no value.
    /// </summary>
    private async Task<(List<AccountPositionDto> Positions, DateTime? PricesDay)> PositionsAsync(
        Func<AssetTransaction, bool> lotFilter,
        DateTime day,
        CancellationToken cancellationToken)
    {
        DateOnly rateDay = DateOnly.FromDateTime(day);
        PortfolioOverviewDto overview = await this._overview.GetOverviewAsync(rateDay, lotFilter, cancellationToken);
        List<AccountPositionDto> positions = new();
        foreach (PortfolioPositionRowDto row in overview.Positions.OrderBy(p => p.Symbol, StringComparer.OrdinalIgnoreCase))
        {
            if (row.MarketValueEur is decimal marketValueEur)
            {
                positions.Add(new AccountPositionDto(row.Symbol, row.Quantity, row.Currency, marketValueEur, false));
                continue;
            }

            try
            {
                EurConversionDto cost = await this._toEur.ToEurAsync(new Money(row.Cost, row.Currency), rateDay, cancellationToken);
                positions.Add(new AccountPositionDto(row.Symbol, row.Quantity, row.Currency, cost.AmountEur, true));
            }
            catch (ConversionNotAvailableException)
            {
                positions.Add(new AccountPositionDto(row.Symbol, row.Quantity, row.Currency, null, true));
            }
        }

        return (positions, overview.PricesAsOfUtc?.UtcDateTime.Date);
    }

    /// <summary>How many option contracts of the sources a filter accepts are still open: bought and sold quantities do not cancel out.</summary>
    private int OpenOptionCount(Func<string?, bool> ownsSource) =>
        this._options.GetAll()
            .Where(leg => ownsSource(leg.Transaction.Source))
            .GroupBy(OptionPositionService.ContractKey)
            .Count(contract => contract.Sum(leg => leg.Type == AssetTransactionType.Buy ? leg.Quantity : -leg.Quantity) != 0m);

    private AccountAssignment Assignment()
    {
        AccountBook book = this._accounts.Get();
        return new AccountAssignment(book.Rules, book.Accounts);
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
