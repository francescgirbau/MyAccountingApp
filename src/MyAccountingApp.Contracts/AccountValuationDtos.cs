namespace MyAccountingApp.Contracts;

/// <summary>
/// What an account is worth on a day, in the currency of the account. The sign is not applied to the value:
/// a mortgage of 200000 has a value of 200000 and a sign of -1.
/// </summary>
/// <param name="AccountId">The account.</param>
/// <param name="Date">The day the value is read at.</param>
/// <param name="Currency">The currency of the account, the one <c>Value</c> is in.</param>
/// <param name="Value">The value as the data gives it, or null when <c>Source</c> is <c>none</c>.</param>
/// <param name="AsOf">The day of the data that backs the value, or null when there is none.</param>
/// <param name="OwnShare"><c>Value</c> times the ownership percent over 100, or null without a value.</param>
/// <param name="Sign">+1 for assets, -1 for a liability.</param>
/// <param name="Source"><c>checkpoint</c> (a balance or a value typed in), <c>loan</c> (the outstanding capital of a linked loan) or <c>none</c>.</param>
public sealed record AccountValuationDto(
    Guid AccountId,
    DateTime Date,
    string Currency,
    decimal? Value,
    DateTime? AsOf,
    decimal? OwnShare,
    int Sign,
    string Source);

/// <summary>
/// A value typed in by hand for a property or a liability: the document figure as it reads, in the account currency.
/// </summary>
/// <param name="Id">The checkpoint that stores it.</param>
/// <param name="Date">The day it holds from.</param>
/// <param name="Amount">The value.</param>
/// <param name="Currency">The currency.</param>
/// <param name="Note">A free note such as "WOZ 2026", or null.</param>
public sealed record AccountValueEntryDto(
    Guid Id,
    DateTime Date,
    decimal Amount,
    string Currency,
    string? Note);

/// <summary>
/// The values of a property or a liability: where it stands today and the entries behind it.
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
