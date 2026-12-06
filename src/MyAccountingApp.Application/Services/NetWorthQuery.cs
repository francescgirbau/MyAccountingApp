using MyAccountingApp.Application.Interfaces;
using MyAccountingApp.Contracts;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;
using MyAccountingApp.Domain.Interfaces;

namespace MyAccountingApp.Application.Services;

public sealed class NetWorthQuery : INetWorthQuery
{
    /// <summary>The data of an account older than this many days is flagged as old.</summary>
    public const int StaleAfterDays = 45;

    /// <summary>The account has no value on the day.</summary>
    public const string NoValueReason = "NoValue";

    /// <summary>The account has a value but no rate to convert it to EUR.</summary>
    public const string NoFxRateReason = AccountValuationService.NoFxRateReason;

    /// <summary>The line cannot be read on that day: the positions of the investments are only known today.</summary>
    public const string OnlyAvailableTodayReason = "OnlyAvailableToday";

    /// <summary>The key of the class of the investments.</summary>
    public const string InvestmentsKey = "Investments";

    /// <summary>The name of the line of the positions that belong to no counted account.</summary>
    public const string UnassignedName = "Investments without an account";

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

    public NetWorthQuery(IAccountRepository accounts, IAccountValuationService valuations)
    {
        this._accounts = accounts;
        this._valuations = valuations;
    }

    public async Task<NetWorthDto> GetAsync(DateTime asOf, CancellationToken cancellationToken = default)
    {
        DateTime day = asOf.Date;
        Dictionary<string, List<NetWorthLineDto>> linesByClass = ClassOrder.ToDictionary(c => c.Key, _ => new List<NetWorthLineDto>());

        // A closed account is out, and so is one not opened yet: the value is read at the end of the day.
        List<Account> open = this._accounts.Get().Accounts
            .Where(a => (a.ClosedOn is null || a.ClosedOn.Value.Date > day) && (a.OpenedOn is null || a.OpenedOn.Value.Date <= day))
            .OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        foreach (Account account in open)
        {
            AccountValuationDto? valuation = await this._valuations.GetAsync(account.Id, day, cancellationToken);
            if (valuation is not null)
            {
                // The Funds and Brokerage accounts are the lines of the investments.
                string classKey = IsInvestment(account) ? InvestmentsKey : account.Kind.ToString();
                linesByClass[classKey].Add(AccountLine(account, valuation, day));
            }
        }

        // The positions that no counted account owns still count: nothing is left out of the investments.
        List<Guid> investmentIds = open.Where(IsInvestment).Select(a => a.Id).ToList();
        UnassignedInvestmentsDto? left = await this._valuations.GetUnassignedInvestmentsAsync(day, investmentIds, cancellationToken);
        if (left is not null && (left.Positions.Count > 0 || left.OpenOptionCount > 0))
        {
            linesByClass[InvestmentsKey].Add(UnassignedLine(left, day));
        }

        NetWorthInvestmentsDto? investments = day == DateTime.Today ? InvestmentsSummary(linesByClass[InvestmentsKey]) : null;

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
            accountLines.Count(l => l.OwnShareEur is null && l.Reason != OnlyAvailableTodayReason),
            accountLines.Count(l => l.IsStale),
            StaleAfterDays);
    }

    private static bool IsInvestment(Account account) => account.Kind == AccountKind.Funds || account.Kind == AccountKind.Brokerage;

    private static NetWorthLineDto AccountLine(Account account, AccountValuationDto valuation, DateTime day)
    {
        int? ageDays = valuation.AsOf is DateTime dataDay ? (int)(day - dataDay.Date).TotalDays : null;

        // The positions have a value only today: on another day the investment accounts say so, they are not "without value".
        string? reason = valuation.OwnShareEur is not null
            ? null
            : valuation.Source != AccountValuationService.NoSource ? valuation.EurReason ?? NoFxRateReason : IsInvestment(account) ? OnlyAvailableTodayReason : NoValueReason;
        return new NetWorthLineDto(
            account.Id,
            account.Name,
            account.Kind.ToString(),
            valuation.Currency,
            account.OwnershipPercent,
            valuation.Value,
            valuation.OwnShareEur,
            valuation.AsOf,
            ageDays,
            ageDays > StaleAfterDays,
            reason,
            valuation.Positions,
            valuation.OpenOptionCount,
            valuation.CashBalances);
    }

    private static NetWorthLineDto UnassignedLine(UnassignedInvestmentsDto left, DateTime day)
    {
        int? ageDays = left.AsOf is DateTime dataDay ? (int)(day - dataDay.Date).TotalDays : null;
        return new NetWorthLineDto(
            null,
            UnassignedName,
            InvestmentsKey,
            "EUR",
            100m,
            left.ValueEur,
            left.ValueEur,
            left.AsOf,
            ageDays,
            ageDays > StaleAfterDays,
            null,
            left.Positions,
            left.OpenOptionCount);
    }

    /// <summary>What the investments of every line are made of: the priced positions at the market, the others at cost.</summary>
    private static NetWorthInvestmentsDto InvestmentsSummary(IEnumerable<NetWorthLineDto> lines)
    {
        List<AccountPositionDto> positions = lines.SelectMany(l => l.Positions ?? Array.Empty<AccountPositionDto>()).ToList();
        List<AccountPositionDto> atCost = positions.Where(p => p.AtCost && p.ValueEur is not null).ToList();
        return new NetWorthInvestmentsDto(
            positions.Where(p => !p.AtCost).Sum(p => p.ValueEur ?? 0m),
            atCost.Sum(p => p.ValueEur ?? 0m),
            atCost.Count,
            positions.Count(p => p.ValueEur is null));
    }
}
