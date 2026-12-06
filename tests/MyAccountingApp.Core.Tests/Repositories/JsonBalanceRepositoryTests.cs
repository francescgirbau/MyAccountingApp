using MyAccountingApp.Core.Persistence;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;

namespace MyAccountingApp.Core.Tests.Repositories;

public sealed class JsonBalanceRepositoryTests : IDisposable
{
    private static readonly Guid AccountId = Guid.Parse("70000000-0000-0000-0000-000000000001");

    private readonly string _directory = Directory.CreateTempSubdirectory("json-balances-").FullName;

    private string FilePath => Path.Combine(this._directory, "balances.json");

    public void Dispose()
    {
        Directory.Delete(this._directory, recursive: true);
    }

    private static BalanceCheckpoint Checkpoint(int day, decimal amount = 100m) =>
        new(Guid.NewGuid(), AccountId, new DateTime(2025, 1, day), amount, "EUR", BalanceOrigin.Manual);

    [Fact]
    public void GetAll_ReturnsNothing_WhenTheFileDoesNotExist()
    {
        JsonBalanceRepository repository = new(this.FilePath);

        Assert.Empty(repository.GetAll());
        Assert.False(File.Exists(this.FilePath));
    }

    [Theory]
    [InlineData("not valid json {{{")]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{ \"Checkpoints\": [] }")]
    public void GetAll_Throws_AndKeepsTheFile_WhenItCannotBeInterpreted(string content)
    {
        File.WriteAllText(this.FilePath, content);
        JsonBalanceRepository repository = new(this.FilePath);

        Assert.Throws<DataFileUnreadableException>(() => repository.GetAll());
        Assert.Equal(content, File.ReadAllText(this.FilePath));
    }

    [Fact]
    public void GetAll_Throws_WhenARowIsNotAValidCheckpoint()
    {
        File.WriteAllText(this.FilePath, """[ { "Id": "73000000-0000-0000-0000-000000000001", "AccountId": "70000000-0000-0000-0000-000000000001", "Date": "2025-01-01T00:00:00", "Amount": 1, "Currency": "EU", "Origin": "Manual" } ]""");
        JsonBalanceRepository repository = new(this.FilePath);

        Assert.Throws<DataFileUnreadableException>(() => repository.GetAll());
    }

    [Fact]
    public void Initialize_DoesNotOverwrite_AnUnreadableFile()
    {
        File.WriteAllText(this.FilePath, "garbage");
        JsonBalanceRepository repository = new(this.FilePath);

        Assert.Throws<DataFileUnreadableException>(() => repository.Initialize(new[] { Checkpoint(1) }));
        Assert.Equal("garbage", File.ReadAllText(this.FilePath));
    }

    [Fact]
    public void Modify_StoresTheChange_AndAFreshRepositoryReadsItBack()
    {
        BalanceCheckpoint checkpoint = new(Guid.NewGuid(), AccountId, new DateTime(2025, 3, 31), -12.34m, "EUR", BalanceOrigin.Csv, "ABN_2025.csv", "nota");

        new JsonBalanceRepository(this.FilePath).Modify(all =>
        {
            all.Add(checkpoint);
            return true;
        });

        BalanceCheckpoint loaded = Assert.Single(new JsonBalanceRepository(this.FilePath).GetAll());
        Assert.Equal(checkpoint.Id, loaded.Id);
        Assert.Equal(AccountId, loaded.AccountId);
        Assert.Equal(new DateTime(2025, 3, 31), loaded.Date);
        Assert.Equal(-12.34m, loaded.Amount);
        Assert.Equal(BalanceOrigin.Csv, loaded.Origin);
        Assert.Equal("ABN_2025.csv", loaded.SourceRef);
        Assert.Equal("nota", loaded.Note);
        Assert.Contains("\"Origin\": \"Csv\"", File.ReadAllText(this.FilePath));
    }

    [Fact]
    public void Modify_StoresNothing_WhenTheChangeReturnsFalseOrThrows()
    {
        JsonBalanceRepository repository = new(this.FilePath);

        repository.Modify(all =>
        {
            all.Add(Checkpoint(1));
            return false;
        });
        Assert.False(File.Exists(this.FilePath));

        repository.Initialize(Array.Empty<BalanceCheckpoint>());
        string before = File.ReadAllText(this.FilePath);
        Assert.Throws<InvalidOperationException>(() => repository.Modify(all =>
        {
            all.Add(Checkpoint(2));
            throw new InvalidOperationException("stop");
        }));
        Assert.Equal(before, File.ReadAllText(this.FilePath));
    }

    [Fact]
    public void GetAll_ReturnsACopy()
    {
        JsonBalanceRepository repository = new(this.FilePath);
        repository.Initialize(new[] { Checkpoint(1) });

        ((List<BalanceCheckpoint>)repository.GetAll()).Clear();

        Assert.Single(repository.GetAll());
    }

    [Fact]
    public async Task Modify_KeepsEveryCheckpoint_WhenManyWritesRunAtTheSameTime()
    {
        JsonBalanceRepository repository = new(this.FilePath);

        await Task.WhenAll(Enumerable.Range(1, 28).Select(day => Task.Run(() =>
            repository.Modify(all =>
            {
                all.Add(Checkpoint(day));
                return true;
            }))));

        Assert.Equal(28, repository.GetAll().Count);
    }
}
