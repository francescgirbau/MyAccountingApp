using MyAccountingApp.Application.Interfaces;

namespace MyAccountingApp.Api.Tests.Fakes;

/// <summary>
/// Records the dispatch passes so tests can wait for them.
/// </summary>
public sealed class FakePendingWorkDispatcher : IPendingWorkDispatcher
{
    public SemaphoreSlim Passes { get; } = new(0);

    public Task<PendingWorkRunResult> RunOperationAsync(string operation, CancellationToken cancellationToken = default)
    {
        return this.RunAllAsync(cancellationToken);
    }

    public Task<PendingWorkRunResult> RunAllAsync(CancellationToken cancellationToken = default)
    {
        this.Passes.Release();
        return Task.FromResult(new PendingWorkRunResult(0, 0, 0, 0));
    }
}
