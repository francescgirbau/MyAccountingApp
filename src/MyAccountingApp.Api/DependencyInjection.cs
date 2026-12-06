using Microsoft.Extensions.Configuration;
using MyAccountingApp.Api.Http;
using MyAccountingApp.Api.Services;
using MyAccountingApp.Application.Interfaces;
using MyAccountingApp.Application.Options;
using MyAccountingApp.Application.Services;
using MyAccountingApp.Core.Http.Currency;
using MyAccountingApp.Core.Http.Market;
using MyAccountingApp.Core.Imports.AbnAmro;
using MyAccountingApp.Core.Imports.Cobas;
using MyAccountingApp.Core.Imports.Coinbase;
using MyAccountingApp.Core.Imports.Common;
using MyAccountingApp.Core.Imports.Degiro;
using MyAccountingApp.Core.Imports.IBKR;
using MyAccountingApp.Core.Imports.MyInvestor;
using MyAccountingApp.Core.Imports.Revolut;
using MyAccountingApp.Core.Imports.SelfBank;
using MyAccountingApp.Core.Persistence;
using MyAccountingApp.Core.Vault;
using MyAccountingApp.Domain.Enums;
using MyAccountingApp.Domain.Interfaces;
using Serilog;
using Serilog.Extensions.Logging;

namespace MyAccountingApp.Api;

public static class DependencyInjection
{
    public static void AddApplicationServices(this WebApplicationBuilder builder)
    {
        bool vaultEnabled = VaultStartupPolicy.ResolveEnabled(builder.Environment.EnvironmentName, builder.Configuration.GetValue<bool>("Vault:Enabled"));
        string dataDirectory = DataDirectoryPolicy.Resolve(builder.Configuration[DataDirectoryPolicy.ConfigurationKey], builder.Environment.ContentRootPath);
        DataDirectoryPolicy.ReportStatus(Log.Logger, dataDirectory, vaultEnabled);
        IVaultService vaultService = vaultEnabled ? new VaultService(dataDirectory) : new DisabledVaultService();
        builder.Services.AddSingleton<IVaultService>(vaultService);

        // Repositories are built here, before the host exists, so their logger comes straight from Serilog.
        Microsoft.Extensions.Logging.ILogger storageLogger = new SerilogLoggerFactory().CreateLogger("MyAccountingApp.Storage");

        CurrencyApiOptions currencyOptions = builder.Configuration.GetSection("CurrencyApi").Get<CurrencyApiOptions>() ?? new CurrencyApiOptions();
        PendingWorkOptions pendingWorkOptions = builder.Configuration.GetSection("PendingWork").Get<PendingWorkOptions>() ?? new PendingWorkOptions();
        builder.Services.AddSingleton(pendingWorkOptions);

        bool useFrankfurter = string.Equals(currencyOptions.Provider, "Frankfurter", StringComparison.OrdinalIgnoreCase);
        bool useSelfHosted = string.Equals(currencyOptions.Provider, "SelfHosted", StringComparison.OrdinalIgnoreCase);

        CompositeConversionRepository repo = new CompositeConversionRepository(Path.Combine(dataDirectory, "conversions.json"), vaultService);

        builder.Services.AddHttpClient("Frankfurter", client =>
        {
            client.BaseAddress = new Uri(currencyOptions.BaseUrl.TrimEnd('/') + "/");
            client.Timeout = TimeSpan.FromSeconds(30);
        }).AddHttpMessageHandler<FxRetryHandler>();
        builder.Services.AddHttpClient("ExchangeRateHost", client =>
        {
            client.Timeout = TimeSpan.FromSeconds(30);
        }).AddHttpMessageHandler<FxRetryHandler>();
        builder.Services.AddHttpClient("CoinGecko", client =>
        {
            client.BaseAddress = new Uri(currencyOptions.CoinGeckoBaseUrl.TrimEnd('/') + "/");
            client.Timeout = TimeSpan.FromSeconds(30);
        }).AddHttpMessageHandler<FxRetryHandler>();
        builder.Services.AddTransient<FxRetryHandler>();

        IApiQuotaManager quotaManager;
        JsonApiQuotaRepository? quotaRepo = null;

        if (useFrankfurter || useSelfHosted)
        {
            quotaManager = new UnlimitedApiQuotaManager(currencyOptions.ProviderName);
        }
        else
        {
            string currencyApiKey = !string.IsNullOrEmpty(currencyOptions.ApiKey)
                ? currencyOptions.ApiKey
                : builder.Configuration["CurrencyApi:ApiKey"]
                    ?? Environment.GetEnvironmentVariable("CURRENCY_API_KEY")
                    ?? throw new InvalidOperationException(
                        "CurrencyApi:ApiKey not found. Set it in appsettings.json or the CURRENCY_API_KEY environment variable.");

            quotaRepo = new JsonApiQuotaRepository(Path.Combine(dataDirectory, "api_quota.json"), currencyOptions.RequestsLimit, currencyOptions.SafetyMargin, currencyOptions.ProviderName, vaultService);
            quotaManager = new ApiQuotaManager(quotaRepo);
        }

        Currencies source = Currencies.EUR;
        JsonPendingWorkRepository pendingRepo = new JsonPendingWorkRepository(Path.Combine(dataDirectory, "pending_conversions.json"), vaultService);
        PendingWorkQueue pendingQueue = new PendingWorkQueue(pendingRepo);

        builder.Services.AddSingleton<ICurrencyConverter>(sp =>
        {
            IHttpClientFactory httpClientFactory = sp.GetRequiredService<IHttpClientFactory>();

            ICurrencyConverter fiatProvider;

            if (useFrankfurter)
            {
                fiatProvider = new FrankfurterCurrencyConverter(httpClientFactory.CreateClient("Frankfurter"), currencyOptions.ExcludeCurrencies, currencyOptions.BaseUrl);
            }
            else if (useSelfHosted)
            {
                ICurrencyConverter seedProvider = new FrankfurterCurrencyConverter(
                    httpClientFactory.CreateClient("Frankfurter"),
                    currencyOptions.ExcludeCurrencies,
                    currencyOptions.BaseUrl);
                fiatProvider = new CachedCurrencyConverter(repo, seedProvider, currencyOptions.ExcludeCurrencies);
            }
            else
            {
                string currencyApiKey = !string.IsNullOrEmpty(currencyOptions.ApiKey)
                    ? currencyOptions.ApiKey
                    : builder.Configuration["CurrencyApi:ApiKey"]
                        ?? Environment.GetEnvironmentVariable("CURRENCY_API_KEY")
                        ?? throw new InvalidOperationException(
                            "CurrencyApi:ApiKey not found. Set it in appsettings.json or the CURRENCY_API_KEY environment variable.");

                fiatProvider = new CurrencyConverter(currencyApiKey, httpClientFactory.CreateClient("ExchangeRateHost"), currencyOptions.ExcludeCurrencies);
            }

            // One CoinGecko converter per cryptocurrency (BTC, ADA...), each quoting its own coin.
            Dictionary<Currencies, ICurrencyConverter> cryptoProviders = new();
            foreach (KeyValuePair<Currencies, string> coin in currencyOptions.ResolveCoinGeckoCoins())
            {
                cryptoProviders[coin.Key] = new CoinGeckoCurrencyConverter(
                    httpClientFactory.CreateClient("CoinGecko"),
                    coin.Value,
                    currencyOptions.CoinGeckoBaseUrl,
                    coin.Key);
            }

            if (cryptoProviders.Count > 0)
            {
                return new CompositeCurrencyConverter(fiatProvider, cryptoProviders, currencyOptions.ExcludeCurrencies);
            }

            return fiatProvider;
        });

        builder.Services.AddSingleton<IConversionRepository>(repo);
        builder.Services.AddSingleton<FrankfurterSelfHostService>();
        if (quotaRepo != null)
        {
            builder.Services.AddSingleton<IApiQuotaRepository>(quotaRepo);
        }

        builder.Services.AddSingleton<IPendingWorkRepository>(pendingRepo);
        builder.Services.AddSingleton<IApiQuotaManager>(quotaManager);
        builder.Services.AddSingleton<IPendingWorkQueue>(pendingQueue);
        builder.Services.AddSingleton<CurrencyRatePendingWorkProcessor>(sp => new CurrencyRatePendingWorkProcessor(
            repo,
            sp.GetRequiredService<ICurrencyConverter>(),
            quotaManager,
            source,
            currencyOptions.ProviderName,
            currencyOptions.MaxTimeseriesDays,
            sp.GetRequiredService<ILogger<CurrencyRatePendingWorkProcessor>>()));
        builder.Services.AddSingleton<IPendingWorkProcessor>(sp => sp.GetRequiredService<CurrencyRatePendingWorkProcessor>());
        builder.Services.AddSingleton<IPendingWorkDispatcher>(sp => new PendingWorkDispatcher(
            sp.GetRequiredService<IPendingWorkQueue>(),
            sp.GetServices<IPendingWorkProcessor>(),
            pendingWorkOptions,
            TimeProvider.System,
            sp.GetRequiredService<ILogger<PendingWorkDispatcher>>()));
        builder.Services.AddSingleton<ICurrencyRateService>(sp =>
        {
            ICurrencyConverter api = sp.GetRequiredService<ICurrencyConverter>();
            IApiQuotaManager quota = sp.GetRequiredService<IApiQuotaManager>();
            IPendingWorkQueue queue = sp.GetRequiredService<IPendingWorkQueue>();
            return new CurrencyRateService(
                repo,
                api,
                source,
                quota,
                queue,
                currencyOptions.MaxTimeseriesDays,
                currencyOptions.ProviderName,
                sp.GetRequiredService<ILogger<CurrencyRateService>>(),
                sp.GetRequiredService<IPendingWorkDispatcher>());
        });
        CompositeTransactionRepository transactionRepo = new CompositeTransactionRepository(Path.Combine(dataDirectory, "transactions.json"), vaultService, storageLogger);
        CompositePortfolioRepository portfolioRepo = new CompositePortfolioRepository(Path.Combine(dataDirectory, "portfolio.json"), vaultService, storageLogger);
        builder.Services.AddSingleton<ITransactionRepository>(transactionRepo);
        builder.Services.AddSingleton<IPortfolioRepository>(portfolioRepo);
        builder.Services.AddSingleton<IVaultSessionListener>(new VaultSessionService(repo, transactionRepo, portfolioRepo, storageLogger));
        builder.Services.AddSingleton<IOptionTransactionRepository>(
            new JsonOptionTransactionRepository(Path.Combine(dataDirectory, "options.json"), vaultService));
        builder.Services.AddSingleton<ILoanRepository>(
            new JsonLoanRepository(Path.Combine(dataDirectory, "loans.json"), vaultService));
        builder.Services.AddSingleton<ILoanMovementRepository>(
            new JsonLoanMovementRepository(Path.Combine(dataDirectory, "loan-movements.json"), vaultService));
        builder.Services.AddSingleton<IAccountRepository>(
            new JsonAccountRepository(Path.Combine(dataDirectory, "accounts.json"), vaultService));
        builder.Services.AddSingleton<IBalanceRepository>(
            new JsonBalanceRepository(Path.Combine(dataDirectory, "balances.json"), vaultService));
        builder.Services.AddSingleton<IBalanceCsvReader, BalanceCsvReader>();
        builder.Services.AddSingleton(sp => new DataFilesSnapshot(dataDirectory, sp.GetRequiredService<IVaultService>()));
        builder.Services.AddSingleton<IBackupService, BackupService>();
        builder.Services.AddSingleton<InteractiveBrokersImportService>(sp =>
        {
            ICsvParser csvParser = new InteractiveBrokersCsvParser();
            ILogger<InteractiveBrokersImportService> logger = sp.GetRequiredService<ILogger<InteractiveBrokersImportService>>();
            return new InteractiveBrokersImportService(csvParser, logger);
        });
        builder.Services.AddSingleton<IBKRFlexQueryImportService>(sp =>
        {
            IEnumerable<IIBKRStatementAgent> agents = sp.GetServices<IIBKRStatementAgent>();
            return new IBKRFlexQueryImportService(agents);
        });
        builder.Services.AddSingleton<IIBKRStatementAgent, TradeAgent>();
        builder.Services.AddSingleton<IIBKRStatementAgent, DividendAgent>();
        builder.Services.AddSingleton<IIBKRStatementAgent, DepositWithdrawalAgent>();
        builder.Services.AddSingleton<IIBKRStatementAgent, CorporateActionAgent>();
        builder.Services.AddSingleton<IIBKRStatementAgent, FeeAgent>();
        builder.Services.AddSingleton<IIBKRStatementAgent, WithholdingTaxAgent>();
        builder.Services.AddSingleton<IIBKRStatementAgent, InterestAgent>();
        builder.Services.AddSingleton<BankCsvImportService>();
        builder.Services.AddSingleton<AssetTransactionCsvImportService>();
        builder.Services.AddSingleton<DegiroImportService>();
        builder.Services.AddSingleton<DegiroTransactionImportService>();
        builder.Services.AddSingleton<RevolutImportService>();
        builder.Services.AddSingleton<AbnAmroImportService>();
        builder.Services.AddSingleton<CobasImportService>();
        builder.Services.AddSingleton<MyInvestorAccountImportService>();
        builder.Services.AddSingleton<MyInvestorFundImportService>();
        builder.Services.AddSingleton<SelfBankAccountImportService>();
        builder.Services.AddSingleton<SelfBankFundImportService>();
        builder.Services.AddSingleton<CoinbaseImportService>();
        builder.Services.AddSingleton<IBrokerImportService, BrokerImportDispatcher>();
        builder.Services.AddEndpointsApiExplorer();
        builder.Services.AddSwaggerGen();
        builder.Services.AddSingleton<IMarketQuoteRepository>(new JsonMarketQuoteRepository(Path.Combine(dataDirectory, "market_quotes.json"), vaultService, storageLogger));
        builder.Services.AddSingleton<IMarketPriceService, YahooMarketPriceService>();
        builder.Services.AddSingleton<IImportService, ImportService>();
        builder.Services.AddSingleton<ITransactionValidator, TransactionValidator>();
        builder.Services.AddSingleton<ITransferMatchingService, TransferMatchingService>();
        builder.Services.AddSingleton<IAssetTransactionCommandService, AssetTransactionCommandService>();
        builder.Services.AddSingleton<IOptionTransactionCommandService, OptionTransactionCommandService>();
        builder.Services.AddSingleton<IOptionPositionService, OptionPositionService>();
        builder.Services.AddSingleton<IAccountService, AccountService>();
        builder.Services.AddSingleton<IBalanceService, BalanceService>();
        builder.Services.AddSingleton<IAccountValuationService, AccountValuationService>();
        builder.Services.AddSingleton<INetWorthQuery, NetWorthQuery>();
        builder.Services.AddSingleton<ILoanQuery, LoanQuery>();
        builder.Services.AddSingleton<ILoanCommandService, LoanCommandService>();
        builder.Services.AddSingleton<ITransactionCommandService, TransactionCommandService>();
        builder.Services.AddSingleton<IPortfolioQuery, PortfolioQuery>();
        builder.Services.AddSingleton<IPortfolioOverviewQuery, PortfolioOverviewQuery>();
        builder.Services.AddSingleton<IPositionEngine, PositionEngine>();
        builder.Services.AddSingleton<IToEurConverter, ToEurConverter>();
        builder.Services.AddSingleton<IPositionValuationService, PositionValuationService>();
        builder.Services.AddSingleton<IPortfolioReturnService, PortfolioReturnService>();
        builder.Services.AddSingleton<IRealizedGainsReportService, RealizedGainsReportService>();
        builder.Services.AddSingleton<IValidationQuery, ValidationQuery>();
        builder.Services.AddSingleton<IAnnualSummaryService, AnnualSummaryService>();
        builder.Services.AddSingleton<IDashboardQuery, DashboardQuery>();
        builder.Services.AddSingleton(currencyOptions);
        builder.Services.AddSingleton<VaultUnlockSignal>();
        builder.Services.AddHostedService<CurrencyStartupSync>();
        builder.Services.AddHostedService<PendingWorkBackgroundService>();

        builder.Host.UseSerilog();
    }
}
