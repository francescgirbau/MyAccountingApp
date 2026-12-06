using MyAccountingApp.Domain.Enums;

namespace MyAccountingApp.Application.Options;

/// <summary>
/// Configuration options for the currency API integration.
/// </summary>
public sealed class CurrencyApiOptions
{
    /// <summary>
    /// Gets or sets the base URL of the currency API.
    /// </summary>
    public string BaseUrl { get; set; } = "https://api.frankfurter.dev";

    /// <summary>
    /// Gets or sets the name of the provider to use ("Frankfurter" or "ExchangeRateHost").
    /// </summary>
    public string Provider { get; set; } = "Frankfurter";

    /// <summary>
    /// Gets or sets the API key.
    /// </summary>
    public string ApiKey { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the monthly request limit.
    /// </summary>
    public int RequestsLimit { get; set; } = 100;

    /// <summary>
    /// Gets or sets the number of requests reserved as a safety margin.
    /// </summary>
    public int SafetyMargin { get; set; } = 10;

    /// <summary>
    /// Gets or sets the number of days to backfill on first run when the repository is empty.
    /// </summary>
    public int BackfillDaysOnFirstRun { get; set; } = 90;

    /// <summary>
    /// Gets or sets the maximum number of days a single timeseries request may cover.
    /// </summary>
    public int MaxTimeseriesDays { get; set; } = 365;

    /// <summary>
    /// Gets or sets the name of the external provider.
    /// </summary>
    public string ProviderName { get; set; } = "frankfurter";

    /// <summary>
    /// Gets or sets the list of currencies to exclude from API requests (e.g. "BTC").
    /// </summary>
    public List<string> ExcludeCurrencies { get; set; } = new();

    /// <summary>
    /// Gets or sets a value indicating whether crypto assets (e.g. BTC) are covered by a dedicated provider.
    /// </summary>
    public bool EnableCrypto { get; set; } = true;

    /// <summary>
    /// Gets or sets the base URL of the CoinGecko API used for crypto assets.
    /// </summary>
    public string CoinGeckoBaseUrl { get; set; } = "https://api.coingecko.com/api/v3";

    /// <summary>
    /// Gets or sets the CoinGecko coin identifier used for the BTC quotes (e.g. "bitcoin"). Kept for the
    /// configurations that predate <see cref="CoinGeckoCoins"/>: it applies to BTC when that list has no BTC entry.
    /// </summary>
    public string CoinGeckoCoinId { get; set; } = "bitcoin";

    /// <summary>
    /// Gets or sets the cryptocurrencies quoted through CoinGecko, as currency code to CoinGecko coin identifier
    /// (e.g. <c>BTC</c> to "bitcoin", <c>ADA</c> to "cardano").
    /// </summary>
    public Dictionary<string, string> CoinGeckoCoins { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Resolves the cryptocurrencies to quote through CoinGecko and their coin identifiers: the entries of
    /// <see cref="CoinGeckoCoins"/> plus BTC with <see cref="CoinGeckoCoinId"/> when the list does not name it,
    /// without the currencies in <see cref="ExcludeCurrencies"/>.
    /// </summary>
    /// <returns>The coin identifier of each currency, empty when <see cref="EnableCrypto"/> is off.</returns>
    /// <exception cref="InvalidOperationException">A code of <see cref="CoinGeckoCoins"/> is not a cryptocurrency the app knows.</exception>
    public IReadOnlyDictionary<Currencies, string> ResolveCoinGeckoCoins()
    {
        Dictionary<Currencies, string> coins = new();
        if (!this.EnableCrypto)
        {
            return coins;
        }

        foreach (KeyValuePair<string, string> entry in this.CoinGeckoCoins)
        {
            if (!Enum.TryParse(entry.Key.Trim(), true, out Currencies currency) || !currency.IsCrypto())
            {
                throw new InvalidOperationException($"CurrencyApi:CoinGeckoCoins has '{entry.Key}', which is not a cryptocurrency the app supports.");
            }

            if (string.IsNullOrWhiteSpace(entry.Value))
            {
                throw new InvalidOperationException($"CurrencyApi:CoinGeckoCoins has no CoinGecko id for '{entry.Key}'.");
            }

            coins[currency] = entry.Value.Trim();
        }

        if (!coins.ContainsKey(Currencies.BTC) && !string.IsNullOrWhiteSpace(this.CoinGeckoCoinId))
        {
            coins[Currencies.BTC] = this.CoinGeckoCoinId.Trim();
        }

        foreach (Currencies excluded in coins.Keys.Where(c => this.ExcludeCurrencies.Contains(c.ToString(), StringComparer.OrdinalIgnoreCase)).ToList())
        {
            coins.Remove(excluded);
        }

        return coins;
    }
}
