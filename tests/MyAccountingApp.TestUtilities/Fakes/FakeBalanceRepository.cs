using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Interfaces;

namespace MyAccountingApp.TestUtilities.Fakes;

public class FakeBalanceRepository : IBalanceRepository
{
    private List<BalanceCheckpoint> _checkpoints = new();

    public IReadOnlyList<BalanceCheckpoint> GetAll() => this._checkpoints.ToList();

    public void Modify(Func<List<BalanceCheckpoint>, bool> change)
    {
        List<BalanceCheckpoint> copy = this._checkpoints.ToList();
        if (change(copy))
        {
            this._checkpoints = copy;
        }
    }

    public void Initialize(IEnumerable<BalanceCheckpoint> checkpoints) => this._checkpoints = checkpoints.ToList();
}
