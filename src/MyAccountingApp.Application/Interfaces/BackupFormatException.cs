namespace MyAccountingApp.Application.Interfaces;

/// <summary>
/// The uploaded file is not a backup this app can restore. Nothing was written.
/// </summary>
public sealed class BackupFormatException : Exception
{
    public BackupFormatException(string message)
        : base(message)
    {
    }
}
