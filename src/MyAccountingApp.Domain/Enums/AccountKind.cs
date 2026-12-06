namespace MyAccountingApp.Domain.Enums;

/// <summary>
/// The kind of an account, which decides how its balance will be read.
/// </summary>
public enum AccountKind
{
    /// <summary>A bank or cash account.</summary>
    Cash = 0,

    /// <summary>A mutual-fund account.</summary>
    Funds = 1,

    /// <summary>A brokerage account.</summary>
    Brokerage = 2,

    /// <summary>Crypto assets, in an exchange or in own custody.</summary>
    Crypto = 3,

    /// <summary>A property.</summary>
    Property = 4,

    /// <summary>A debt: a mortgage or a loan.</summary>
    Liability = 5,
}
