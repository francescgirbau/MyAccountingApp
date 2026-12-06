using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using MyAccountingApp.Core.Vault;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Interfaces;
using MyAccountingApp.Domain.ValueObjects;
using Xunit;

namespace MyAccountingApp.Api.Tests;

public class DataDirectoryWiringTests
{
    [Fact]
    public void AddApplicationServices_ShouldBuildVaultAndEveryRepositoryPath_FromConfiguredDirectory()
    {
        string contentRoot = Directory.CreateTempSubdirectory("di-data-").FullName;
        try
        {
            WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                EnvironmentName = Environments.Development,
                ContentRootPath = contentRoot,
            });
            builder.Configuration[DataDirectoryPolicy.ConfigurationKey] = "custom-data";
            builder.Configuration["Vault:Enabled"] = "true";

            // The metered provider is the only one that registers the quota repository.
            builder.Configuration["CurrencyApi:Provider"] = "ExchangeRateHost";
            builder.Configuration["CurrencyApi:ApiKey"] = "fake-key";

            builder.AddApplicationServices();
            using ServiceProvider provider = builder.Services.BuildServiceProvider();

            provider.GetRequiredService<IVaultService>().Initialize("fake-test-password");
            provider.GetRequiredService<ITransactionRepository>().Initialize(Array.Empty<Transaction>());
            provider.GetRequiredService<IPortfolioRepository>().Initialize(Array.Empty<AssetTransaction>());
            provider.GetRequiredService<IOptionTransactionRepository>().Initialize(Array.Empty<OptionTransaction>());
            provider.GetRequiredService<IAccountRepository>().Initialize(new AccountBook());
            provider.GetRequiredService<IBalanceRepository>().Initialize(Array.Empty<BalanceCheckpoint>());
            provider.GetRequiredService<ILoanRepository>().Initialize(Array.Empty<Loan>());
            provider.GetRequiredService<ILoanMovementRepository>().Initialize(Array.Empty<LoanMovement>());
            provider.GetRequiredService<IConversionRepository>().Initialize(Array.Empty<Conversion>());
            provider.GetRequiredService<IPendingWorkRepository>().Initialize(Array.Empty<PendingWorkRequest>());
            IApiQuotaRepository quotaRepository = provider.GetRequiredService<IApiQuotaRepository>();
            quotaRepository.Save(quotaRepository.Get());
            provider.GetRequiredService<IMarketQuoteRepository>().Upsert(
                new MarketQuote("TEST", new DateOnly(2026, 1, 2), new Money(1m, "EUR"), "fake", DateTimeOffset.UnixEpoch));

            string[] expected =
            {
                "accounts.json.enc",
                "api_quota.json.enc",
                "balances.json.enc",
                "conversions.json.enc",
                "loan-movements.json.enc",
                "loans.json.enc",
                "market_quotes.json.enc",
                "options.json.enc",
                "pending_conversions.json.enc",
                "portfolio.json.enc",
                "transactions.json.enc",
                "vault.meta",
            };
            string[] actual = Directory.GetFiles(Path.Combine(contentRoot, "custom-data"))
                .Select(path => Path.GetFileName(path))
                .OrderBy(name => name, StringComparer.Ordinal)
                .ToArray();

            Assert.Equal(expected, actual);
            Assert.False(Directory.Exists(Path.Combine(contentRoot, "data")));
        }
        finally
        {
            Directory.Delete(contentRoot, recursive: true);
        }
    }

    [Fact]
    public void ApiWebApplicationFactory_ShouldKeepTestsAwayFromRepositoryData()
    {
        using ApiWebApplicationFactory factory = new();

        factory.Services.GetRequiredService<IMarketQuoteRepository>().Upsert(
            new MarketQuote("TEST", new DateOnly(2026, 1, 2), new Money(1m, "EUR"), "fake", DateTimeOffset.UnixEpoch));

        Assert.True(File.Exists(Path.Combine(factory.DataDirectory, "market_quotes.json")));
    }
}
