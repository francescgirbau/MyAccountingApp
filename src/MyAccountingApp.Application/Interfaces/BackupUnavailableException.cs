namespace MyAccountingApp.Application.Interfaces;

/// <summary>
/// A backup cannot be made now: it is only produced encrypted, so it needs an unlocked vault.
/// </summary>
public sealed class BackupUnavailableException : Exception
{
    public BackupUnavailableException(string message)
        : base(message)
    {
    }
}
