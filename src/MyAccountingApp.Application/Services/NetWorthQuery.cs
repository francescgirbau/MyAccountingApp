using MyAccountingApp.Application.DTOs;
using MyAccountingApp.Application.Interfaces;
using MyAccountingApp.Contracts;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;
using MyAccountingApp.Domain.Exceptions;
using MyAccountingApp.Domain.Interfaces;
using MyAccountingApp.Domain.ValueObjects;

namespace MyAccountingApp.Application.Services;

public sealed class NetWorthQuery : INetWorthQuery
{
    /// <summary>The data of an account older than this many days is flagged as old.</summary>
    public const int StaleAfterDays = 45;

    /// <summary>The account has no value on the day.</summary>
    public const string NoValueReason = "NoValue";

    /// <summary>The account has a value but no rate to convert it to EUR.</summary>
    public const string NoFxRateReason = AccountValuationService.NoFxRateReason;

    /// <summary>The line cannot be read on that day: the investments are only known today.</summary>
    public const string OnlyAvailableTodayReason = "OnlyAvailableToday";

    /// <summary>The key of the class of the investments.</summary>
    public const string InvestmentsKey = "Investments";

    private static readonly (string Key, int Sign)[] ClassOrder =
    {
        (nameof(AccountKind.Cash), 1),
        (InvestmentsKey, 1),
        (nameof(AccountKind.Crypto), 1),
        (nameof(AccountKind.Property), 1),
        (nameof(AccountKind.Liability), -1),
    };

    private readonly IAccountRepository _accounts;
    private readonly IAccountValuationService _valuations;
    private readonly IPortfolioOverviewQuery _overview;
    private readonly IToEurConverter _toEur;

    public NetWorthQuery(
        IAccountRepository accounts,
        IAccountValuationService valuations,
        IPortfolioOverviewQuery overview,
        IToEurConverter toEur)
    {
        this._accounts = accounts;
        this._valuations = valuations;
        this._overview = overview;
        this._toEur = toEur;
    }

    public async Task<NetWorthDto> GetAsync(DateTime asOf, CancellationToken cancellationToken = default)
    {
        DateTime day = asOf.Date;
        Dictionary<string, List<NetWorthLineDto>> linesByClass = ClassOrder.ToDictionary(c => c.Key, _ => new List<NetWorthLineDto>());

        // A closed account is out, and so is one not opened yet: the value is read at the end of the day.
        IEnumerable<Account> open = this._accounts.Get().Accounts
            .Where(a => (a.ClosedOn is null || a.ClosedOn.Value.Date > day) && (a.OpenedOn is null || a.OpenedOn.Value.Date <= day))
            .OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase);

        foreach (Account account in open)
        {
            // Funds and brokerage accounts have no value of their own yet: they are the line of the investments.
            if (account.Kind == AccountKind.Funds || account.Kind == AccountKind.Brokerage)
            {
                continue;
            }

            AccountValuationDto? valuation = await this._valuations.GetAsync(account.Id, day, cancellationToken);
            if (valuation is not null)
            {
                linesByClass[account.Kind.ToString()].Add(AccountLine(account, valuation, day));
            }
        }

        (NetWorthLineDto line, NetWorthInvestmentsDto? investments) = await this.InvestmentsAsync(day, cancellationToken);
        linesByClass[InvestmentsKey].Add(line);

        decimal assets = 0m;
        decimal liabilities = 0m;
        Dictionary<string, decimal> totals = new();
        foreach ((string key, int sign) in ClassOrder)
        {
            decimal total = linesByClass[key].Sum(l => l.OwnShareEur ?? 0m);
            totals[key] = total;
            if (sign > 0)
            {
                assets += total;
            }
            else
            {
                liabilities += total;
            }
        }

        List<NetWorthClassDto> classes = ClassOrder
            .Select(c => new NetWorthClassDto(c.Key, c.Sign, totals[c.Key], assets == 0m ? null : totals[c.Key] / assets, linesByClass[c.Key]))
            .ToList();

        List<NetWorthLineDto> accountLines = classes.SelectMany(c => c.Lines).Where(l => l.AccountId is not null).ToList();
        return new NetWorthDto(
            day,
            assets - liabilities,
            assets,
            liabilities,
            classes,
            investments,
            accountLines.Count(l => l.OwnShareEur is null),
            accountLines.Count(l => l.IsStale),
            StaleAfterDays);
    }

    private static NetWorthLineDto AccountLine(Account account, AccountValuationDto valuation, DateTime day)
    {
        int? ageDays = valuation.AsOf is DateTime dataDay ? (int)(day - dataDay.Date).TotalDays : null;
        string? reason = valuation.OwnShareEur is not null
            ? null
            : valuation.Value is null ? NoValueReason : valuation.EurReason ?? NoFxRateReason;
        return new NetWorthLineDto(
            account.Id,
            account.Name,
            account.Kind.ToString(),
            account.Currency,
            account.OwnershipPercent,
            valuation.Value,
            valuation.OwnShareEur,
            valuation.AsOf,
            ageDays,
            ageDays > StaleAfterDays,
            reason);
    }

    private static NetWorthLineDto InvestmentsLine(decimal? valueEur, DateTime? pricesDay, string? reason) =>
        new(null, "Investments", InvestmentsKey, "EUR", 100m, valueEur, valueEur, pricesDay, null, false, reason);

    /// <summary>
    /// The investments are valued as of today: the market value of the priced positions, plus the cost of those with no price.
    /// The overview knows no past, so on any other day the line has no value and says why.
    /// </summary>
    private async Task<(NetWorthLineDto Line, NetWorthInvestmentsDto? Investments)> InvestmentsAsync(DateTime day, CancellationToken cancellationToken)
    {
        if (day != DateTime.Today)
        {
            return (InvestmentsLine(null, null, OnlyAvailableTodayReason), null);
        }

        PortfolioOverviewDto overview = await this._overview.GetOverviewAsync(DateOnly.FromDateTime(day), cancellationToken);
        DateOnly rateDay = DateOnly.FromDateTime(day);
        decimal atCost = 0m;
        int positionsAtCost = 0;
        int withoutValue = 0;

        // A position the overview could not value (no price, or no rate) is valued at its cost.
        foreach (PortfolioPositionRowDto position in overview.Positions.Where(p => p.MarketValueEur is null))
        {
            try
            {
                EurConversionDto cost = await this._toEur.ToEurAsync(new Money(position.Cost, position.Currency), rateDay, cancellationToken);
                atCost += cost.AmountEur;
                positionsAtCost++;
            }
            catch (ConversionNotAvailableException)
            {
                withoutValue++;
            }
        }

        DateTime? pricesDay = overview.PricesAsOfUtc?.UtcDateTime.Date;
        return (
            InvestmentsLine(overview.MarketValueEur + atCost, pricesDay, null),
            new NetWorthInvestmentsDto(overview.MarketValueEur, atCost, positionsAtCost, withoutValue));
    }
}
