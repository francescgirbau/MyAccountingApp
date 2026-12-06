using MyAccountingApp.Core.Persistence;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;

namespace MyAccountingApp.Core.Tests.Repositories;

public sealed class JsonAccountRepositoryTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("json-accounts-").FullName;

    private string FilePath => Path.Combine(this._directory, "accounts.json");

    public void Dispose()
    {
        Directory.Delete(this._directory, recursive: true);
    }

    [Fact]
    public void Get_ReturnsAnEmptyBook_WhenTheFileDoesNotExist()
    {
        JsonAccountRepository repository = new(this.FilePath);

        AccountBook book = repository.Get();

        Assert.Empty(book.Accounts);
        Assert.Empty(book.Rules);
        Assert.False(File.Exists(this.FilePath));
    }

    [Fact]
    public void Get_Throws_AndKeepsTheFile_WhenItIsCorrupt()
    {
        File.WriteAllText(this.FilePath, "not valid json {{{");
        JsonAccountRepository repository = new(this.FilePath);

        Assert.Throws<DataFileUnreadableException>(() => repository.Get());
        Assert.Equal("not valid json {{{", File.ReadAllText(this.FilePath));
    }

    [Fact]
    public void Get_Throws_WhenARowIsNotAValidAccount()
    {
        File.WriteAllText(this.FilePath, """{ "Accounts": [ { "Id": "70000000-0000-0000-0000-000000000001", "Name": "", "Kind": "Cash", "Currency": "EUR" } ], "Rules": [] }""");
        JsonAccountRepository repository = new(this.FilePath);

        Assert.Throws<DataFileUnreadableException>(() => repository.Get());
    }

    [Fact]
    public void Modify_StoresTheChange_AndAFreshRepositoryReadsItBack()
    {
        Account account = new(Guid.NewGuid(), "Compte", "Banc", AccountKind.Cash, "EUR", 100m, new DateTime(2020, 1, 1));
        SourceRule rule = new(Guid.NewGuid(), "BANC_*.csv", account.Id);

        new JsonAccountRepository(this.FilePath).Modify(book =>
        {
            book.Accounts.Add(account);
            book.Rules.Add(rule);
            return true;
        });

        AccountBook loaded = new JsonAccountRepository(this.FilePath).Get();
        Account loadedAccount = Assert.Single(loaded.Accounts);
        Assert.Equal(account.Id, loadedAccount.Id);
        Assert.Equal("Compte", loadedAccount.Name);
        Assert.Equal(new DateTime(2020, 1, 1), loadedAccount.OpenedOn);
        SourceRule loadedRule = Assert.Single(loaded.Rules);
        Assert.Equal("BANC_*.csv", loadedRule.Pattern);
        Assert.Equal(account.Id, loadedRule.AccountId);
    }

    [Fact]
    public void Modify_StoresNothing_WhenTheChangeReturnsFalse()
    {
        JsonAccountRepository repository = new(this.FilePath);

        repository.Modify(book =>
        {
            book.Accounts.Add(new Account(Guid.NewGuid(), "Compte", null, AccountKind.Cash, "EUR"));
            return false;
        });

        Assert.False(File.Exists(this.FilePath));
    }

    [Fact]
    public void Modify_StoresNothing_WhenTheChangeThrows()
    {
        JsonAccountRepository repository = new(this.FilePath);
        repository.Initialize(new AccountBook());
        string before = File.ReadAllText(this.FilePath);

        Assert.Throws<InvalidOperationException>(() => repository.Modify(book =>
        {
            book.Accounts.Add(new Account(Guid.NewGuid(), "Compte", null, AccountKind.Cash, "EUR"));
            throw new InvalidOperationException("stop");
        }));

        Assert.Equal(before, File.ReadAllText(this.FilePath));
    }

    [Fact]
    public void Get_ReturnsACopy_SoChangingItDoesNotChangeTheStoredAccounts()
    {
        JsonAccountRepository repository = new(this.FilePath);
        repository.Modify(book =>
        {
            book.Accounts.Add(new Account(Guid.NewGuid(), "Compte", null, AccountKind.Cash, "EUR"));
            return true;
        });

        repository.Get().Accounts.Clear();

        Assert.Single(repository.Get().Accounts);
    }

    [Fact]
    public async Task Modify_KeepsEveryAccount_WhenManyWritesRunAtTheSameTime()
    {
        JsonAccountRepository repository = new(this.FilePath);

        await Task.WhenAll(Enumerable.Range(0, 30).Select(index => Task.Run(() =>
            repository.Modify(book =>
            {
                book.Accounts.Add(new Account(Guid.NewGuid(), $"Compte {index}", null, AccountKind.Cash, "EUR"));
                return true;
            }))));

        Assert.Equal(30, repository.Get().Accounts.Count);
    }
}
