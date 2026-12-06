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
    public async Task Modify_KeepsEveryChange_WhenTwoModificationsArriveTogether()
    {
        // Arrange
        InterleavingVaultService vault = new();
        JsonPendingWorkRepository repo = new(this.FilePath, vault);
        repo.AddOrUpdate(CreateRequest(1));
        vault.Interleaving.RunDuringNextRead(() => repo.Modify(rows =>
        {
            rows.Add(CreateRequest(3));
            return true;
        }));

        // Act
        repo.Modify(rows =>
        {
            rows.Add(CreateRequest(2));
            return true;
        });
        await vault.Interleaving.Competing;

        // Assert
        Assert.Equal(3, repo.GetAll().Count());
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

    [Fact]
    public void Modify_WritesNothing_WhenTheChangeReturnsFalse()
    {
        // Arrange
        JsonPendingWorkRepository repo = new(this.FilePath);

        // Act
        repo.Modify(rows =>
        {
            rows.Add(CreateRequest(1));
            return false;
        });

        // Assert
        Assert.Empty(repo.GetAll());
        Assert.False(File.Exists(this.FilePath));
    }

    [Fact]
    public void Modify_Throws_AndKeepsTheFile_WhenTheFileIsUnreadable()
    {
        // Arrange
        File.WriteAllText(this.FilePath, "not valid json {{{");
        JsonPendingWorkRepository repo = new(this.FilePath);

        // Act & Assert
        Assert.Throws<DataFileUnreadableException>(() => repo.Modify(rows =>
        {
            rows.Add(CreateRequest(1));
            return true;
        }));
        Assert.Equal("not valid json {{{", File.ReadAllText(this.FilePath));
    }

    private static PendingWorkRequest CreateRequest(int number)
    {
        return new PendingWorkRequest(
            PendingWorkOperations.CurrencyRate,
            $"{{\"number\":{number}}}",
            new DateTime(2026, 7, 2, 10, 0, 0, DateTimeKind.Utc));
    }
}
