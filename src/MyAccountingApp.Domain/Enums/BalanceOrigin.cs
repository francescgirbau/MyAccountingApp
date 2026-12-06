namespace MyAccountingApp.Domain.Enums;

/// <summary>
/// Where a balance checkpoint comes from.
/// </summary>
public enum BalanceOrigin
{
    /// <summary>The balance column of an imported CSV file.</summary>
    Csv = 0,

    /// <summary>Typed in by hand, from a statement or an app.</summary>
    Manual = 1,
}
