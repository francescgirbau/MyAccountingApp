using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Interfaces;

namespace MyAccountingApp.TestUtilities.Fakes;

/// <summary>
/// Decorates a pending work repository to interleave a competing operation after a read has
/// returned, that is, between the read and the write of a caller that does both.
/// </summary>
public sealed class InterleavingPendingWorkRepository : IPendingWorkRepository
{
    private readonly IPendingWorkRepository _inner;

    /// <summary>
    /// Initializes a new instance of the <see cref="InterleavingPendingWorkRepository"/> class.
    /// </summary>
    /// <param name="inner">The repository that stores the requests.</param>
    public InterleavingPendingWorkRepository(IPendingWorkRepository inner)
    {
        this._inner = inner ?? throw new ArgumentNullException(nameof(inner));
    }

    /// <summary>
    /// Gets the interleaving triggered by every read.
    /// </summary>
    public Interleaving Interleaving { get; } = new();

    /// <inheritdoc/>
    public IEnumerable<PendingWorkRequest> GetAll()
    {
        List<PendingWorkRequest> snapshot = this._inner.GetAll().ToList();
        this.Interleaving.OnRead();
        return snapshot;
    }

    /// <inheritdoc/>
    public void AddOrUpdate(PendingWorkRequest request) => this._inner.AddOrUpdate(request);

    /// <inheritdoc/>
    public void Initialize(IEnumerable<PendingWorkRequest> requests) => this._inner.Initialize(requests);
}
