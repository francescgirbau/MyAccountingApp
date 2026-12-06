using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using MyAccountingApp.Core.Vault;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Interfaces;

namespace MyAccountingApp.Core.Persistence;

/// <summary>
/// File-backed repository for market quotes, storing at most one quote per symbol per day.
/// It is the single point of exclusion of the file: every operation, reads included, is synchronized.
/// </summary>
public class JsonMarketQuoteRepository : IMarketQuoteRepository
{
    private readonly string _filePath;
    private readonly IVaultService? _vaultService;
    private readonly ILogger? _logger;
    private readonly object _sync = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="JsonMarketQuoteRepository"/> class.
    /// </summary>
    /// <param name="filePath">The path to the JSON file.</param>
    /// <param name="vaultService">Optional vault service for encryption.</param>
    /// <param name="logger">Optional logger, warned when a truncated file is repaired.</param>
    public JsonMarketQuoteRepository(string filePath, IVaultService? vaultService = null, ILogger? logger = null)
    {
        this._filePath = filePath;
        this._vaultService = vaultService;
        this._logger = logger;
    }

    /// <summary>
    /// Gets the most recent quote stored for a symbol, or null when the symbol never had a quote.
    /// </summary>
    /// <param name="symbol">The symbol/ticker to look up.</param>
    /// <returns>The latest stored quote, or null.</returns>
    public MarketQuote? GetLatest(string symbol)
    {
        string normalized = symbol?.Trim().ToUpperInvariant() ?? string.Empty;

        return this.GetAll()
            .Where(q => string.Equals(q.Symbol, normalized, StringComparison.Ordinal))
            .OrderByDescending(q => q.Date)
            .ThenByDescending(q => q.RetrievedAtUtc)
            .FirstOrDefault();
    }

    /// <summary>
    /// Stores a quote, replacing any existing quote for the same symbol on the same day.
    /// </summary>
    /// <param name="quote">The quote to store.</param>
    public void Upsert(MarketQuote quote)
    {
        lock (this._sync)
        {
            string normalized = quote.Symbol;
            List<MarketQuote> quotes = this.GetAll().ToList();
            quotes.RemoveAll(q => string.Equals(q.Symbol, normalized, StringComparison.Ordinal) && q.Date == quote.Date);
            quotes.Add(quote);
            this.WriteAll(quotes);
        }
    }

    /// <summary>
    /// Gets all stored quotes, deduplicating by symbol + day (keeping the newest) in case the
    /// file ever contains duplicates.
    /// </summary>
    /// <returns>All stored quotes.</returns>
    public IReadOnlyList<MarketQuote> GetAll()
    {
        lock (this._sync)
        {
            JsonSerializerOptions options = new()
            {
                PropertyNameCaseInsensitive = true,
                Converters = { new JsonStringEnumConverter() },
            };

            List<MarketQuote> quotes = DataFile.LoadRowsRepairingTruncation<MarketQuote>(
                this._filePath, this._vaultService, options, this.WriteAll, this._logger);

            List<MarketQuote> deduplicated = quotes
                .GroupBy(q => new { q.Symbol, q.Date })
                .Select(g => g.OrderByDescending(q => q.RetrievedAtUtc).First())
                .ToList();

            if (deduplicated.Count != quotes.Count)
            {
                this.WriteAll(deduplicated);
            }

            return deduplicated;
        }
    }

    private void WriteAll(IEnumerable<MarketQuote> quotes)
    {
        JsonSerializerOptions options = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };
        string json = JsonSerializer.Serialize(quotes, options);
        EncryptedJsonFileStorage.WriteText(this._filePath, json, this._vaultService);
    }
}