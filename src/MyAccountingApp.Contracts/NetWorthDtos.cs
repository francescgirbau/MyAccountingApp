namespace MyAccountingApp.Contracts;

/// <summary>
/// The net worth on a day: what is owned minus what is owed, in EUR, by class of wealth and by account. Only the own share
/// of each account counts (a flat held at 50% counts for half).
/// </summary>
/// <param name="AsOf">The day the net worth is read at.</param>
/// <param name="NetWorthEur">Assets minus liabilities, in EUR.</param>
/// <param name="AssetsEur">The own share, in EUR, of everything owned that has a value.</param>
/// <param name="LiabilitiesEur">The own share, in EUR, of everything owed that has a value, as a positive amount.</param>
/// <param name="Classes">The classes of wealth, always in the same order: <c>Cash</c>, <c>Investments</c>, <c>Crypto</c>, <c>Property</c>, <c>Liability</c>.</param>
/// <param name="Investments">What the investments of all the lines are made of, or null when the day is not today.</param>
/// <param name="NotCountedAccountCount">How many accounts of the classes (not the investments line) do not add up: no value or no exchange rate.</param>
/// <param name="StaleAccountCount">How many accounts have data older than <c>StaleAfterDays</c> days.</param>
/// <param name="StaleAfterDays">The age, in days, past which the data of an account is flagged as old.</param>
public sealed record NetWorthDto(
    DateTime AsOf,
    decimal NetWorthEur,
    decimal AssetsEur,
    decimal LiabilitiesEur,
    IReadOnlyList<NetWorthClassDto> Classes,
    NetWorthInvestmentsDto? Investments,
    int NotCountedAccountCount,
    int StaleAccountCount,
    int StaleAfterDays);

/// <summary>
/// A class of wealth with its total and its lines.
/// </summary>
/// <param name="Key"><c>Cash</c>, <c>Investments</c>, <c>Crypto</c>, <c>Property</c> or <c>Liability</c>.</param>
/// <param name="Sign">+1 for assets, -1 for the liabilities.</param>
/// <param name="TotalEur">The sum of the own share in EUR of its lines that add up, as a positive amount whatever the sign.</param>
/// <param name="PercentOfAssets"><c>TotalEur</c> over the total of the assets, as a fraction (0.25 is 25%), or null when the assets are 0.</param>
/// <param name="Lines">The accounts of the class; for the investments, the Funds and Brokerage accounts and, when there are positions in none of them, the line without an account.</param>
public sealed record NetWorthClassDto(
    string Key,
    int Sign,
    decimal TotalEur,
    decimal? PercentOfAssets,
    IReadOnlyList<NetWorthLineDto> Lines);

/// <summary>
/// One line of a class: an account, or the investments that belong to no account.
/// </summary>
/// <param name="AccountId">The account, or null for the line of the investments without an account.</param>
/// <param name="Name">The name of the account, or <c>Investments without an account</c>.</param>
/// <param name="Kind">The kind of the account, or <c>Investments</c> for the line without an account.</param>
/// <param name="Currency">The currency the value is in: the coin for a crypto account.</param>
/// <param name="OwnershipPercent">The share owned.</param>
/// <param name="Value">The value in its own currency (a quantity of coins for a crypto account), or null when there is none.</param>
/// <param name="OwnShareEur">The own share in EUR, or null when the line does not add up.</param>
/// <param name="AsOf">The day of the data behind the value, or null when there is none.</param>
/// <param name="AgeDays">How many days before the day of the net worth the data is, or null without a date.</param>
/// <param name="IsStale">True when the data is older than <c>StaleAfterDays</c> days.</param>
/// <param name="Reason">Why the line does not add up: <c>NoValue</c>, <c>NoFxRate</c> or <c>OnlyAvailableToday</c>; null when it does.</param>
/// <param name="Positions">For a Funds or Brokerage account and for the line of the investments without an account: the open positions behind the value; null for the other lines.</param>
/// <param name="OpenOptionCount">For those same lines: how many option contracts are still open and not counted.</param>
/// <param name="CashBalances">For a Cash or Brokerage account: the cash of each currency in EUR, with the reason of those that do not add up; null for the other lines.</param>
public sealed record NetWorthLineDto(
    Guid? AccountId,
    string Name,
    string Kind,
    string Currency,
    decimal OwnershipPercent,
    decimal? Value,
    decimal? OwnShareEur,
    DateTime? AsOf,
    int? AgeDays,
    bool IsStale,
    string? Reason,
    IReadOnlyList<AccountPositionDto>? Positions = null,
    int OpenOptionCount = 0,
    IReadOnlyList<AccountCashDto>? CashBalances = null);

/// <summary>
/// What the investments are made of, all their lines together: the market value of the priced positions plus the cost of the others.
/// </summary>
/// <param name="MarketValueEur">The market value in EUR of the positions with a price.</param>
/// <param name="AtCostEur">The cost in EUR of the positions without a price, which are valued at cost.</param>
/// <param name="PositionsAtCost">How many positions are valued at cost.</param>
/// <param name="PositionsWithoutValue">How many positions have neither a price nor a cost that can be converted to EUR: they do not add up.</param>
public sealed record NetWorthInvestmentsDto(
    decimal MarketValueEur,
    decimal AtCostEur,
    int PositionsAtCost,
    int PositionsWithoutValue);
