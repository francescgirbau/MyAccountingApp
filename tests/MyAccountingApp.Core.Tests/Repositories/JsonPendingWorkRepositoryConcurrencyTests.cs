using MyAccountingApp.Core.Persistence;
using MyAccountingApp.Domain.Constants;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;
using MyAccountingApp.TestUtilities.Fakes;

namespace MyAccountingApp.Core.Tests.Repositories;

public sealed class JsonPendingWorkRepositoryConcurrencyTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("pending-work-").FullName;

    private string FilePath => Path.Combine(this._directory, "pending_conversions.json");

    public void Dispose()
    {
        Directory.Delete(this._directory, recursive: true);
    }

    [Fact]
    public async Task AddOrUpdate_KeepsNewItem_WhenItArrivesDuringAStatusMark()
    {
        // Arrange
        InterleavingVaultService vault = new();
        JsonPendingWorkRepository repo = new(this.FilePath, vault);
        PendingWorkRequest existing = CreateRequest(1);
        repo.AddOrUpdate(existing);
        PendingWorkRequest enqueued = CreateRequest(2);
        existing.MarkProcessed(new DateTime(2026, 7, 3, 10, 0, 0, DateTimeKind.Utc));
        vault.Interleaving.RunDuringNextRead(() => repo.AddOrUpdate(enqueued));

        // Act
        repo.AddOrUpdate(existing);
        await vault.Interleaving.Competing;

        // Assert
        List<PendingWorkRequest> stored = repo.GetAll().ToList();
        Assert.Equal(2, stored.Count);
        Assert.Equal(PendingStatus.Processed, stored.Single(r => r.Id == existing.Id).Status);
        Assert.Equal(PendingStatus.Pending, stored.Single(r => r.Id == enqueued.Id).Status);
    }

    [Fact]
    public async Task AddOrUpdate_KeepsStatusMark_WhenItArrivesDuringAnEnqueue()
    {
        // Arrange
        InterleavingVaultService vault = new();
        JsonPendingWorkRepository repo = new(this.FilePath, vault);
        PendingWorkRequest existing = CreateRequest(1);
        repo.AddOrUpdate(existing);
        PendingWorkRequest marked = repo.GetAll().Single();
        marked.MarkProcessed(new DateTime(2026, 7, 3, 10, 0, 0, DateTimeKind.Utc));
        PendingWorkRequest enqueued = CreateRequest(2);
        vault.Interleaving.RunDuringNextRead(() => repo.AddOrUpdate(marked));

        // Act
        repo.AddOrUpdate(enqueued);
        await vault.Interleaving.Competing;

        // Assert
        List<PendingWorkRequest> stored = repo.GetAll().ToList();
        Assert.Equal(2, stored.Count);
        Assert.Equal(PendingStatus.Processed, stored.Single(r => r.Id == existing.Id).Status);
    }

    [Fact]
    public async Task AddOrUpdate_KeepsEveryItem_UnderParallelWrites()
    {
        // Arrange
        const int Writers = 8;
        const int ItemsPerWriter = 15;
        JsonPendingWorkRepository repo = new(this.FilePath);

        // Act
        IEnumerable<Task> writers = Enumerable.Range(0, Writers).Select(writer => Task.Run(() =>
        {
            for (int item = 0; item < ItemsPerWriter; item++)
            {
                repo.AddOrUpdate(CreateRequest((writer * ItemsPerWriter) + item + 1));
            }
        }));
        await Task.WhenAll(writers);

        // Assert
        Assert.Equal(Writers * ItemsPerWriter, repo.GetAll().Select(r => r.PayloadJson).Distinct().Count());
    }

    private static PendingWorkRequest CreateRequest(int number)
    {
        return new PendingWorkRequest(
            PendingWorkOperations.CurrencyRate,
            $"{{\"number\":{number}}}",
            new DateTime(2026, 7, 2, 10, 0, 0, DateTimeKind.Utc));
    }
}
