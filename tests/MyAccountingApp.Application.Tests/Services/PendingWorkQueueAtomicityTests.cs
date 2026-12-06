using MyAccountingApp.Application.Services;
using MyAccountingApp.Core.Persistence;
using MyAccountingApp.Domain.Constants;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;
using MyAccountingApp.TestUtilities.Fakes;

namespace MyAccountingApp.Application.Tests.Services;

public sealed class PendingWorkQueueAtomicityTests : IDisposable
{
    private const string Operation = PendingWorkOperations.CurrencyRate;
    private static readonly string Payload = CurrencyRatePendingWorkPayload.Create(new DateOnly(2026, 7, 1));
    private static readonly string OtherPayload = CurrencyRatePendingWorkPayload.Create(new DateOnly(2026, 7, 2));
    private static readonly DateTime FailedAt = new(2026, 7, 3, 12, 0, 0, DateTimeKind.Utc);

    private readonly string _directory = Directory.CreateTempSubdirectory("pending-queue-").FullName;
    private readonly InterleavingVaultService _vault = new();
    private readonly JsonPendingWorkRepository _repository;
    private readonly PendingWorkQueue _queue;

    public PendingWorkQueueAtomicityTests()
    {
        this._repository = new JsonPendingWorkRepository(Path.Combine(this._directory, "pending_conversions.json"), this._vault);
        this._queue = new PendingWorkQueue(this._repository);
    }

    public void Dispose()
    {
        Directory.Delete(this._directory, recursive: true);
    }

    [Fact]
    public async Task EnqueueAsync_DoesNotDuplicate_WhenSamePayloadArrivesConcurrently()
    {
        // Arrange: the file must exist for the interleaving to have a read to hook into
        await this._queue.EnqueueAsync(Operation, OtherPayload);
        this._vault.Interleaving.RunDuringNextRead(() => this._queue.EnqueueAsync(Operation, Payload));

        // Act
        await this._queue.EnqueueAsync(Operation, Payload);
        await this._vault.Interleaving.Competing;

        // Assert
        Assert.Equal(2, this._repository.GetAll().Count());
    }

    [Fact]
    public async Task MarkFailedAsync_CountsBothAttempts_WhenCalledConcurrently()
    {
        // Arrange
        await this._queue.EnqueueAsync(Operation, Payload);
        Guid id = this._repository.GetAll().Single().Id;
        this._vault.Interleaving.RunDuringNextRead(
            () => this._queue.MarkFailedAsync(id, "second", TimeSpan.FromMinutes(5), FailedAt, maxAttempts: 5));

        // Act
        await this._queue.MarkFailedAsync(id, "first", TimeSpan.FromMinutes(5), FailedAt, maxAttempts: 5);
        await this._vault.Interleaving.Competing;

        // Assert
        Assert.Equal(2, this._repository.GetAll().Single().Attempts);
    }

    [Fact]
    public async Task EnqueueAsync_KeepsBothItems_WhenAStatusMarkArrivesDuringIt()
    {
        // Arrange
        await this._queue.EnqueueAsync(Operation, Payload);
        Guid id = this._repository.GetAll().Single().Id;
        this._vault.Interleaving.RunDuringNextRead(() => this._queue.MarkProcessedAsync(id));

        // Act
        await this._queue.EnqueueAsync(Operation, OtherPayload);
        await this._vault.Interleaving.Competing;

        // Assert: the new item is not lost and the mark is not reverted
        List<PendingWorkRequest> stored = this._repository.GetAll().ToList();
        Assert.Equal(2, stored.Count);
        Assert.Equal(PendingStatus.Processed, stored.Single(r => r.Id == id).Status);
    }

    [Fact]
    public async Task MarkProcessedAsync_KeepsNewItem_WhenAnEnqueueArrivesDuringIt()
    {
        // Arrange
        await this._queue.EnqueueAsync(Operation, Payload);
        Guid id = this._repository.GetAll().Single().Id;
        this._vault.Interleaving.RunDuringNextRead(() => this._queue.EnqueueAsync(Operation, OtherPayload));

        // Act
        await this._queue.MarkProcessedAsync(id);
        await this._vault.Interleaving.Competing;

        // Assert
        List<PendingWorkRequest> stored = this._repository.GetAll().ToList();
        Assert.Equal(2, stored.Count);
        Assert.Equal(PendingStatus.Processed, stored.Single(r => r.Id == id).Status);
        Assert.Equal(PendingStatus.Pending, stored.Single(r => r.Id != id).Status);
    }

    [Fact]
    public async Task EnqueueAsync_ReactivatesAnExhaustedItem_WithTheAttemptsAtZero()
    {
        // Arrange: two attempts allowed, both spent
        await this._queue.EnqueueAsync(Operation, Payload);
        Guid id = this._repository.GetAll().Single().Id;
        await this._queue.MarkFailedAsync(id, "down", TimeSpan.FromMinutes(5), FailedAt, maxAttempts: 2);
        await this._queue.MarkFailedAsync(id, "down", TimeSpan.FromMinutes(5), FailedAt, maxAttempts: 2);
        PendingWorkRequest exhausted = this._repository.GetAll().Single();
        Assert.Equal(PendingStatus.Failed, exhausted.Status);
        Assert.Null(exhausted.NextRetryAtUtc);
        Assert.Equal(2, exhausted.Attempts);

        // Act
        await this._queue.EnqueueAsync(Operation, Payload);

        // Assert
        PendingWorkRequest reactivated = this._repository.GetAll().Single();
        Assert.Equal(id, reactivated.Id);
        Assert.Equal(PendingStatus.Pending, reactivated.Status);
        Assert.Equal(0, reactivated.Attempts);
        Assert.Null(reactivated.NextRetryAtUtc);
        Assert.Null(reactivated.LastError);
        Assert.Single(await this._queue.GetPendingAsync(Operation));
    }

    [Fact]
    public async Task EnqueueAsync_LeavesAFailedItemWithRetriesLeft_AsItIs()
    {
        // Arrange
        await this._queue.EnqueueAsync(Operation, Payload);
        Guid id = this._repository.GetAll().Single().Id;
        await this._queue.MarkFailedAsync(id, "down", TimeSpan.FromMinutes(5), FailedAt, maxAttempts: 5);

        // Act
        await this._queue.EnqueueAsync(Operation, Payload);

        // Assert: its backoff keeps running
        PendingWorkRequest stored = this._repository.GetAll().Single();
        Assert.Equal(PendingStatus.Failed, stored.Status);
        Assert.Equal(1, stored.Attempts);
        Assert.Equal(FailedAt.AddMinutes(5), stored.NextRetryAtUtc);
    }

    [Fact]
    public async Task EnqueueAsync_DoesNotDuplicate_AnItemBeingProcessed()
    {
        // Arrange
        await this._queue.EnqueueAsync(Operation, Payload);
        await this._queue.MarkProcessingAsync(this._repository.GetAll().Single().Id);

        // Act
        await this._queue.EnqueueAsync(Operation, Payload);

        // Assert
        Assert.Equal(PendingStatus.Processing, this._repository.GetAll().Single().Status);
    }

    [Fact]
    public async Task ReleaseOrphansAsync_ReturnsProcessingItemsToPending_OfTheGivenOperationOnly()
    {
        // Arrange
        await this._queue.EnqueueAsync(Operation, Payload);
        await this._queue.EnqueueAsync("Other", "{}");
        await this._queue.EnqueueAsync(Operation, OtherPayload);
        List<PendingWorkRequest> all = this._repository.GetAll().ToList();
        await this._queue.MarkProcessingAsync(all[0].Id);
        await this._queue.MarkProcessingAsync(all[1].Id);
        await this._queue.MarkFailedAsync(all[2].Id, "down", TimeSpan.FromMinutes(5), FailedAt, maxAttempts: 5);

        // Act
        await this._queue.ReleaseOrphansAsync(Operation);

        // Assert
        List<PendingWorkRequest> stored = this._repository.GetAll().ToList();
        Assert.Equal(PendingStatus.Pending, stored.Single(r => r.Id == all[0].Id).Status);
        Assert.Equal(PendingStatus.Processing, stored.Single(r => r.Id == all[1].Id).Status);
        Assert.Equal(PendingStatus.Failed, stored.Single(r => r.Id == all[2].Id).Status);
    }

    [Fact]
    public async Task EnqueueAsync_Throws_AndKeepsTheFile_WhenTheFileIsUnreadable()
    {
        // Arrange
        string storedPath = EncryptedJsonFileStorage.GetStoredPath(Path.Combine(this._directory, "pending_conversions.json"), this._vault);
        File.WriteAllText(storedPath, "not valid json {{{");

        // Act & Assert
        await Assert.ThrowsAsync<DataFileUnreadableException>(() => this._queue.EnqueueAsync(Operation, Payload));
        Assert.Equal("not valid json {{{", File.ReadAllText(storedPath));
    }

    [Fact]
    public async Task MarkProcessedAsync_LeavesTheFileAsItWas_WhenTheWriteFails()
    {
        // Arrange
        await this._queue.EnqueueAsync(Operation, Payload);
        Guid id = this._repository.GetAll().Single().Id;
        this._vault.FailWrites = true;

        // Act & Assert
        await Assert.ThrowsAsync<IOException>(() => this._queue.MarkProcessedAsync(id));
        this._vault.FailWrites = false;
        Assert.Equal(PendingStatus.Pending, this._repository.GetAll().Single().Status);
    }
}
