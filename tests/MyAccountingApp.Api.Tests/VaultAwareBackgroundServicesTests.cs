using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MyAccountingApp.Api.Services;
using MyAccountingApp.Api.Tests.Fakes;
using MyAccountingApp.Application.Interfaces;
using MyAccountingApp.Application.Options;

namespace MyAccountingApp.Api.Tests;

public class VaultAwareBackgroundServicesTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private readonly FakeVaultService _vault = new();
    private readonly FakeCurrencyRateService _rates = new();

    [Fact]
    public async Task CurrencySync_IsNotAttempted_WhileVaultIsLocked()
    {
        VaultUnlockSignal signal = new(this._vault);
        using CurrencyStartupSync service = new(this._rates, new CurrencyApiOptions(), signal);

        // StartAsync runs the service synchronously up to its first wait.
        await service.StartAsync(CancellationToken.None);

        Assert.Equal(0, this._rates.BackfillCalls.CurrentCount);
        await service.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task CurrencySync_RunsOnEveryUnlock()
    {
        VaultUnlockSignal signal = new(this._vault);
        using CurrencyStartupSync service = new(this._rates, new CurrencyApiOptions(), signal);
        await service.StartAsync(CancellationToken.None);

        this.Unlock(signal);
        Assert.True(await this._rates.BackfillCalls.WaitAsync(Timeout));

        this._vault.Lock();
        this.Unlock(signal);
        Assert.True(await this._rates.BackfillCalls.WaitAsync(Timeout));

        await service.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task CurrencySync_RunsAtStartup_WhenStorageIsAccessible()
    {
        this._vault.Unlock("synthetic");
        using CurrencyStartupSync service = new(this._rates, new CurrencyApiOptions(), new VaultUnlockSignal(this._vault));

        await service.StartAsync(CancellationToken.None);

        Assert.Equal(1, this._rates.BackfillCalls.CurrentCount);
        await service.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task CurrencySync_DoesNotLoseAnUnlock_ThatHappensDuringAFailingRun()
    {
        TaskCompletionSource<bool> firstRun = new(TaskCreationOptions.RunContinuationsAsynchronously);
        this._rates.OnBackfill = () => firstRun.Task;
        VaultUnlockSignal signal = new(this._vault);
        using CurrencyStartupSync service = new(this._rates, new CurrencyApiOptions(), signal);
        await service.StartAsync(CancellationToken.None);

        this.Unlock(signal);
        Assert.True(await this._rates.BackfillCalls.WaitAsync(Timeout));
        this.Unlock(signal);
        this._rates.OnBackfill = () => Task.FromResult(true);
        firstRun.SetException(new HttpRequestException("synthetic failure"));

        Assert.True(await this._rates.BackfillCalls.WaitAsync(Timeout));
        await service.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task PendingWork_WaitsForUnlock_ThenRunsWithoutWaitingForTheInterval()
    {
        FakePendingWorkDispatcher dispatcher = new();
        VaultUnlockSignal signal = new(this._vault);
        using PendingWorkBackgroundService service = new(dispatcher, new PendingWorkOptions { IntervalMinutes = 60 }, signal);
        await service.StartAsync(CancellationToken.None);
        Assert.Equal(0, dispatcher.Passes.CurrentCount);

        this.Unlock(signal);

        Assert.True(await dispatcher.Passes.WaitAsync(Timeout));
        await service.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task UnlockEndpoint_TriggersCurrencySync_WithoutWaitingForIt()
    {
        using ApiWebApplicationFactory baseFactory = new();
        using Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory = baseFactory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<ICurrencyRateService>();
                services.AddSingleton<ICurrencyRateService>(this._rates);
                services.AddHostedService<CurrencyStartupSync>();
            }));
        HttpClient client = factory.CreateClient();

        // The vault is not initialized yet, so the startup run happens right away.
        Assert.True(await this._rates.BackfillCalls.WaitAsync(Timeout));
        (await client.PostAsJsonAsync("/api/auth/setup", new { password = "testpassword123" })).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync("/api/auth/lock", new { })).EnsureSuccessStatusCode();

        TaskCompletionSource<bool> slowSync = new(TaskCreationOptions.RunContinuationsAsynchronously);
        this._rates.OnBackfill = () => slowSync.Task;

        HttpResponseMessage unlock = await client.PostAsJsonAsync("/api/auth/unlock", new { password = "testpassword123" }).WaitAsync(Timeout);

        Assert.Equal(HttpStatusCode.OK, unlock.StatusCode);
        Assert.True(await this._rates.BackfillCalls.WaitAsync(Timeout));
        Assert.False(slowSync.Task.IsCompleted);
        slowSync.SetResult(true);
    }

    private void Unlock(VaultUnlockSignal signal)
    {
        this._vault.Unlock("synthetic");
        signal.NotifyUnlocked();
    }
}
