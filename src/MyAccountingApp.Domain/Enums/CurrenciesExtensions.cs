namespace MyAccountingApp.Domain.Enums;

/// <summary>
/// Helpers over <see cref="Currencies"/>.
/// </summary>
public static class CurrenciesExtensions
{
    /// <summary>
    /// Tells whether a currency is a cryptocurrency, quoted by a crypto provider and never by a fiat one.
    /// </summary>
    /// <param name="currency">The currency.</param>
    /// <returns>True for BTC and ADA; false for fiat currencies.</returns>
    public static bool IsCrypto(this Currencies currency) =>
        currency is Currencies.BTC or Currencies.ADA;
}
