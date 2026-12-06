using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using MyAccountingApp.Api.Tests.Fakes;
using MyAccountingApp.Application.Interfaces;
using MyAccountingApp.Core.Persistence;
using MyAccountingApp.Core.Vault;
using MyAccountingApp.Domain.Interfaces;
using MyAccountingApp.TestUtilities.Fakes;

namespace MyAccountingApp.Api.Tests;

public class ApiWebApplicationFactory : WebApplicationFactory<Program>
{
    /// <summary>
    /// Gets the throwaway data directory of this host: tests run in the Development
    /// environment, whose settings point at the real data folder of the repository.
    /// </summary>
    public string DataDirectory { get; } = Path.Combine(Path.GetTempPath(), $"api-tests-{Guid.NewGuid():N}");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting(DataDirectoryPolicy.ConfigurationKey, this.DataDirectory);
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IHostedService>();
            services.RemoveAll<IVaultService>();
            services.AddSingleton<IVaultService>(new VaultService(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString())));
            services.RemoveAll<IVaultSessionListener>();
            services.AddSingleton<IVaultSessionListener>(new NoOpVaultSessionListener());
            services.RemoveAll<ICurrencyRateService>();
            services.AddSingleton<ICurrencyRateService>(new FakeCurrencyRateService());
            services.RemoveAll<IConversionRepository>();
            services.AddSingleton<IConversionRepository>(new InMemoryConversionRepository());
            services.RemoveAll<ITransactionRepository>();
            services.AddSingleton<ITransactionRepository>(new InMemoryTransactionRepository());
            services.RemoveAll<IPortfolioRepository>();
            services.AddSingleton<IPortfolioRepository>(new InMemoryPortfolioRepository());
            services.RemoveAll<IOptionTransactionRepository>();
            services.AddSingleton<IOptionTransactionRepository>(new JsonOptionTransactionRepository(Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.json")));
            services.RemoveAll<ILoanRepository>();
            services.AddSingleton<ILoanRepository>(new JsonLoanRepository(Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}-loans.json")));
            services.RemoveAll<ILoanMovementRepository>();
            services.AddSingleton<ILoanMovementRepository>(new JsonLoanMovementRepository(Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}-loan-movements.json")));
            services.RemoveAll<IAccountRepository>();
            services.AddSingleton<IAccountRepository>(new JsonAccountRepository(Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}-accounts.json")));
            services.RemoveAll<IBalanceRepository>();
            services.AddSingleton<IBalanceRepository>(new JsonBalanceRepository(Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}-balances.json")));
            services.RemoveAll<IPendingWorkQueue>();
            services.AddSingleton<IPendingWorkQueue>(new FakePendingWorkQueue());
            services.RemoveAll<IMarketPriceService>();
            services.AddSingleton<IMarketPriceService>(new CountingMarketPriceService());
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        if (disposing && Directory.Exists(this.DataDirectory))
        {
            Directory.Delete(this.DataDirectory, recursive: true);
        }
    }
}
