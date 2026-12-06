using MyAccountingApp.Application.Interfaces;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;
using MyAccountingApp.Domain.Interfaces;

namespace MyAccountingApp.Application.Services;

/// <summary>
/// Manages a generic queue of offline work items waiting to be processed when API quota
/// becomes available, with retry bookkeeping on failure.
/// </summary>
public class PendingWorkQueue : IPendingWorkQueue
{
    private readonly IPendingWorkRepository _repository;

    /// <summary>
    /// Initializes a new instance of the <see cref="PendingWorkQueue"/> class.
    /// </summary>
    /// <param name="repository">The repository backing the queue.</param>
    public PendingWorkQueue(IPendingWorkRepository repository)
    {
        this._repository = repository ?? throw new ArgumentNullException(nameof(repository));
    }

    /// <inheritdoc/>
    public Task EnqueueAsync(string operation, string payloadJson, CancellationToken cancellationToken = default)
    {
        this._repository.Modify(requests =>
        {
            PendingWorkRequest? existing = requests.FirstOrDefault(r =>
                r.Operation == operation
                && r.PayloadJson == payloadJson
                && r.Status != PendingStatus.Processed);

            if (existing == null)
            {
                requests.Add(new PendingWorkRequest(operation, payloadJson, DateTime.UtcNow));
                return true;
            }

            if (existing.Status == PendingStatus.Failed && existing.NextRetryAtUtc == null)
            {
                // The attempts ran out, and the work is requested again: it gets a fresh start.
                existing.Reactivate();
                return true;
            }

            return false;
        });

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task<IReadOnlyList<PendingWorkRequest>> GetPendingAsync(string operation, CancellationToken cancellationToken = default)
    {
        List<PendingWorkRequest> pending = this._repository.GetAll()
            .Where(r => r.Operation == operation
                && (r.Status == PendingStatus.Pending
                    || (r.Status == PendingStatus.Failed && r.NextRetryAtUtc != null)))
            .ToList();

        return Task.FromResult<IReadOnlyList<PendingWorkRequest>>(pending);
    }

    /// <inheritdoc/>
    public Task ReleaseOrphansAsync(string operation, CancellationToken cancellationToken = default)
    {
        this._repository.Modify(requests =>
        {
            bool changed = false;

            foreach (PendingWorkRequest request in requests.Where(r => r.Operation == operation && r.Status == PendingStatus.Processing))
            {
                request.ReleaseClaim();
                changed = true;
            }

            return changed;
        });

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task MarkProcessingAsync(Guid id, CancellationToken cancellationToken = default)
    {
        this.Update(id, request => request.MarkProcessing());

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task MarkProcessedAsync(Guid id, CancellationToken cancellationToken = default)
    {
        this.Update(id, request => request.MarkProcessed(DateTime.UtcNow));

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task MarkFailedAsync(
        Guid id,
        string error,
        TimeSpan retryDelay,
        DateTime failedAtUtc,
        int maxAttempts,
        CancellationToken cancellationToken = default)
    {
        this.Update(id, request => request.MarkFailed(error, failedAtUtc, retryDelay, maxAttempts));

        return Task.CompletedTask;
    }

    private void Update(Guid id, Action<PendingWorkRequest> change)
    {
        this._repository.Modify(requests =>
        {
            PendingWorkRequest? existing = requests.FirstOrDefault(r => r.Id == id);

            if (existing == null)
            {
                return false;
            }

            change(existing);
            return true;
        });
    }
}
