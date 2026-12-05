namespace MyAccountingApp.Core.Persistence;

/// <summary>
/// Tracks whether the in-memory copy of a composite repository could be loaded. While its file is
/// unreadable the copy must not be used, as it would pass for an empty file: every access tries to
/// load again and fails with <see cref="DataFileUnreadableException"/>.
/// </summary>
internal sealed class FileBackedMemory
{
    private readonly Action _load;
    private readonly object _sync = new();
    private bool _unreadable;

    public FileBackedMemory(Action load)
    {
        this._load = load;
    }

    /// <summary>
    /// Loads the file into memory.
    /// </summary>
    public void Load()
    {
        lock (this._sync)
        {
            try
            {
                this._load();
                this._unreadable = false;
            }
            catch (DataFileUnreadableException)
            {
                this._unreadable = true;
                throw;
            }
        }
    }

    /// <summary>
    /// Loads the file when the repository is created, without stopping the application from starting.
    /// </summary>
    public void LoadAtStartup()
    {
        try
        {
            this.Load();
        }
        catch (InvalidOperationException)
        {
            // Vault is locked at startup: memory stays empty until the vault is unlocked and Reload is called.
        }
        catch (DataFileUnreadableException)
        {
            // Remembered: the first access fails with it, and the API reports which file it is.
        }
    }

    /// <summary>
    /// Guarantees that the copy in memory can be used.
    /// </summary>
    public void EnsureLoaded()
    {
        lock (this._sync)
        {
            if (this._unreadable)
            {
                this.Load();
            }
        }
    }

    /// <summary>
    /// Forgets the outcome of the last load, once the copy in memory has been cleared.
    /// </summary>
    public void Forget()
    {
        lock (this._sync)
        {
            this._unreadable = false;
        }
    }
}
