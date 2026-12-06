using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Interfaces;

namespace MyAccountingApp.TestUtilities.Fakes;

public class FakeAccountRepository : IAccountRepository
{
    private AccountBook _book = new();

    public AccountBook Get() => new() { Accounts = this._book.Accounts.ToList(), Rules = this._book.Rules.ToList() };

    public void Modify(Func<AccountBook, bool> change)
    {
        AccountBook copy = this.Get();
        if (change(copy))
        {
            this._book = copy;
        }
    }

    public void Initialize(AccountBook book) => this._book = book;
}
