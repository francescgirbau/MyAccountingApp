using MyAccountingApp.Contracts;

namespace MyAccountingApp.Application.Interfaces;

public interface IBackupService
{
    /// <summary>
    /// Builds the full backup (format version 2), encrypted with the vault.
    /// </summary>
    /// <returns>The encrypted bytes.</returns>
    /// <exception cref="BackupUnavailableException">The vault is not unlocked: there is no backup in clear.</exception>
    byte[] Export();

    /// <summary>
    /// Restores a backup (format version 1 or 2): validates the whole file, copies the current files,
    /// and only then replaces the data.
    /// </summary>
    /// <param name="body">The uploaded file: a vault-encrypted backup or a plain JSON one.</param>
    /// <returns>What was restored and where the previous files were copied.</returns>
    /// <exception cref="BackupFormatException">The file is not a valid backup; nothing was written.</exception>
    BackupRestoreResultDto Restore(byte[] body);
}
