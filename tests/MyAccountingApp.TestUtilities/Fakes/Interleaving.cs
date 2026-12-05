namespace MyAccountingApp.TestUtilities.Fakes;

/// <summary>
/// Forces a deterministic interleaving: runs a competing operation on another thread in the
/// middle of the next read of the operation under test, and gives it time to finish. When the
/// code under test is not atomic the competing operation completes inside that window; when it
/// is, the competing operation stays blocked until the first one is done.
/// </summary>
public sealed class Interleaving
{
    private static readonly TimeSpan Window = TimeSpan.FromSeconds(1);

    private Action? _armed;
    private Task? _competing;

    /// <summary>
    /// Gets the task running the competing operation.
    /// </summary>
    public Task Competing => this._competing ?? throw new InvalidOperationException("The competing operation never ran.");

    /// <summary>
    /// Arms the competing operation for the next read.
    /// </summary>
    /// <param name="competing">The operation to interleave.</param>
    public void RunDuringNextRead(Action competing)
    {
        this._armed = competing;
    }

    /// <summary>
    /// Runs the armed operation, if any. It runs only once.
    /// </summary>
    public void OnRead()
    {
        Action? competing = Interlocked.Exchange(ref this._armed, null);
        if (competing == null)
        {
            return;
        }

        this._competing = Task.Factory.StartNew(competing, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

        // WaitAny does not throw: a failure of the competing operation surfaces when it is awaited.
        Task.WaitAny(new[] { this._competing }, Window);
    }
}
