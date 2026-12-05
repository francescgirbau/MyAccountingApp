using MyAccountingApp.Application.Services;
using MyAccountingApp.Core.Persistence;
using MyAccountingApp.Domain.Constants;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.TestUtilities.Fakes;

namespace MyAccountingApp.Application.Tests.Services;

public sealed class PendingWorkQueueConcurrencyTests : IDisposable
{
    private const string Operation = PendingWorkOperations.CurrencyRate;
    private static readonly string Payload = CurrencyRatePendingWorkPayload.Create(new DateOnly(2026, 7, 1));

    private readonly string _directory = Directory.CreateTempSubdirectory("pending-queue-").FullName;
    private readonly InterleavingPendingWorkRepository _repository;
    private readonly PendingWorkQueue _queue;

    public PendingWorkQueueConcurrencyTests()
    {
        this._repository = new InterleavingPendingWorkRepository(
            new JsonPendingWorkRepository(Path.Combine(this._directory, "pending_conversions.json")));
        this._queue = new PendingWorkQueue(this._repository);
    }

    public void Dispose()
    {
        Directory.Delete(this._directory, recursive: true);
    }

    [Fact]
    public async Task EnqueueAsync_DoesNotDuplicate_WhenSamePayloadArrivesConcurrently()
    {
        // Arrange
        this._repository.Interleaving.RunDuringNextRead(() => this._queue.EnqueueAsync(Operation, Payload));

        // Act
        await this._queue.EnqueueAsync(Operation, Payload);
        await this._repository.Interleaving.Competing;

        // Assert
        Assert.Single(this._repository.GetAll());
    }

    [Fact]
    public async Task MarkFailedAsync_CountsBothAttempts_WhenCalledConcurrently()
    {
        // Arrange
        await this._queue.EnqueueAsync(Operation, Payload);
        Guid id = this._repository.GetAll().Single().Id;
        DateTime failedAt = new(2026, 7, 1, 12, 0, 0, DateTimeKind.Utc);
        this._repository.Interleaving.RunDuringNextRead(
            () => this._queue.MarkFailedAsync(id, "second", TimeSpan.FromMinutes(5), failedAt, maxAttempts: 5));

        // Act
        await this._queue.MarkFailedAsync(id, "first", TimeSpan.FromMinutes(5), failedAt, maxAttempts: 5);
        await this._repository.Interleaving.Competing;

        // Assert
        PendingWorkRequest stored = this._repository.GetAll().Single();
        Assert.Equal(2, stored.Attempts);
    }
}
