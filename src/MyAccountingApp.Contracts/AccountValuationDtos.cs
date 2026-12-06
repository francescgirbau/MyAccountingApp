namespace MyAccountingApp.Contracts;

/// <summary>
/// What an account is worth on a day, in the currency of the account and in EUR. The sign is not applied to the value:
/// a mortgage of 200000 has a value of 200000 and a sign of -1. For a crypto account the currency is the coin
/// (<c>BTC</c>, <c>ADA</c>) and the value is the quantity of coins. For a Funds or Brokerage account the value is the sum of its
/// positions, which are in several currencies, so it is already in EUR: <c>Currency</c> is <c>EUR</c> whatever the currency of the account.
/// A Cash account is worth the real balance of each of its currencies, converted to EUR; a Brokerage account, that cash plus its positions.
/// </summary>
/// <param name="AccountId">The account.</param>
/// <param name="Date">The day the value is read at.</param>
/// <param name="Currency">The currency of the account, the one <c>Value</c> is in.</param>
/// <param name="Value">The value as the data gives it, or null when <c>Source</c> is <c>none</c>. For a Cash account, the balance in the currency of the account (null when it has none, even if it holds other currencies: see <c>CashBalances</c>); for a Brokerage account, the total in EUR.</param>
/// <param name="AsOf">The day of the data that backs the value, or null when there is none. For a Cash account, the newest of its balances; for a Brokerage account, the older of the day of the prices and the newest cash balance.</param>
/// <param name="OwnShare"><c>Value</c> times the ownership percent over 100, or null without a value.</param>
/// <param name="Sign">+1 for assets, -1 for a liability.</param>
/// <param name="Source"><c>checkpoint</c> (a balance or a value typed in), <c>loan</c> (the outstanding capital of a linked loan), <c>positions</c> (Funds and Brokerage: the open positions valued at the market, or at cost without a price, plus for a Brokerage account its cash; only today) or <c>none</c>.</param>
/// <param name="ValueEur"><c>Value</c> in EUR at the rate of the day of the valuation (<c>Date</c>, not <c>AsOf</c>: the quantity or balance holds from its last entry, the price is that of the day; the exact rate or the one up to 5 days before),
/// or null without a value or without a rate (see <c>EurReason</c>). Never a made-up 0. With several currencies, the sum of those that have a rate.</param>
/// <param name="OwnShareEur"><c>OwnShare</c> in EUR at that same rate, or null under the same conditions as <c>ValueEur</c>.</param>
/// <param name="EurReason"><c>NoFxRate</c> when there is a value but no rate to convert it; null otherwise (also when only some currencies of a Cash or Brokerage account lack a rate: the reason of each is in <c>CashBalances</c>).</param>
/// <param name="Positions">For a Funds or Brokerage account (<c>Source</c> = <c>positions</c>): the open positions behind the value; null for any other account.</param>
/// <param name="OpenOptionCount">For a Funds or Brokerage account: how many option contracts of the account are still open. They have no market price and are not in the value.</param>
/// <param name="CashBalances">For a Cash or Brokerage account: the real balance of each currency up to the day, in EUR; null for any other account.</param>
public sealed record AccountValuationDto(
    Guid AccountId,
    DateTime Date,
    string Currency,
    decimal? Value,
    DateTime? AsOf,
    decimal? OwnShare,
    int Sign,
    string Source,
    decimal? ValueEur = null,
    decimal? OwnShareEur = null,
    string? EurReason = null,
    IReadOnlyList<AccountPositionDto>? Positions = null,
    int OpenOptionCount = 0,
    IReadOnlyList<AccountCashDto>? CashBalances = null);

/// <summary>
/// The cash an account holds in one currency: its last real balance up to the day, converted to EUR at the rate of the day.
/// </summary>
/// <param name="Currency">The currency of the balance.</param>
/// <param name="Amount">The balance as it was entered or read, in its currency.</param>
/// <param name="AsOf">The day of that balance.</param>
/// <param name="ValueEur">The balance in EUR, or null when there is no rate (the part then does not add up).</param>
/// <param name="OwnShareEur"><c>ValueEur</c> times the ownership percent over 100, or null when <c>ValueEur</c> is.</param>
/// <param name="Reason"><c>NoFxRate</c> when the currency has no rate to convert it; null otherwise.</param>
public sealed record AccountCashDto(
    string Currency,
    decimal Amount,
    DateTime AsOf,
    decimal? ValueEur,
    decimal? OwnShareEur,
    string? Reason);

/// <summary>
/// An open position of a Funds or Brokerage account, valued in EUR.
/// </summary>
/// <param name="Symbol">The symbol of the instrument.</param>
/// <param name="Quantity">The open quantity (FIFO of the lots of the account).</param>
/// <param name="Currency">The currency the instrument is traded in.</param>
/// <param name="ValueEur">The market value in EUR, or the cost in EUR when <c>AtCost</c> is true; null when it cannot be converted (no price and no rate for the cost): then it does not add up.</param>
/// <param name="AtCost">True when the instrument has no market price and is valued at its cost.</param>
public sealed record AccountPositionDto(
    string Symbol,
    decimal Quantity,
    string Currency,
    decimal? ValueEur,
    bool AtCost);

/// <summary>
/// The open positions that belong to no Funds or Brokerage account that is counted: the lots whose source no rule assigns,
/// or assigns to another kind of account or to an account that is not counted. They are valued as the accounts are, so nothing is lost.
/// </summary>
/// <param name="Date">The day the value is read at.</param>
/// <param name="ValueEur">The market value of the positions plus the cost of those with no price, in EUR.</param>
/// <param name="AsOf">The day of the latest price behind the value, or null when there is none.</param>
/// <param name="Positions">The open positions.</param>
/// <param name="OpenOptionCount">How many option contracts of those sources are still open: they are not in the value.</param>
public sealed record UnassignedInvestmentsDto(
    DateTime Date,
    decimal ValueEur,
    DateTime? AsOf,
    IReadOnlyList<AccountPositionDto> Positions,
    int OpenOptionCount);

/// <summary>
/// A value typed in by hand for a property, a liability or a crypto account: the document figure as it reads, in the account currency.
/// </summary>
/// <param name="Id">The checkpoint that stores it.</param>
/// <param name="Date">The day it holds from.</param>
/// <param name="Amount">The value, or the quantity of coins for a crypto account.</param>
/// <param name="Currency">The currency.</param>
/// <param name="Note">A free note such as "WOZ 2026", or null.</param>
public sealed record AccountValueEntryDto(
    Guid Id,
    DateTime Date,
    decimal Amount,
    string Currency,
    string? Note);

/// <summary>
/// The values of a property, a liability or a crypto account: where it stands today and the entries behind it.
/// </summary>
/// <param name="AccountId">The account.</param>
/// <param name="Valuation">The valuation today.</param>
/// <param name="LoanId">The loan the account follows, or null when its values are typed in.</param>
/// <param name="LoanName">The counterparty of that loan, or null.</param>
/// <param name="Entries">The values typed in, the newest first; empty for an account that follows a loan.</param>
public sealed record AccountValuesDto(
    Guid AccountId,
    AccountValuationDto Valuation,
    Guid? LoanId,
    string? LoanName,
    List<AccountValueEntryDto> Entries);
