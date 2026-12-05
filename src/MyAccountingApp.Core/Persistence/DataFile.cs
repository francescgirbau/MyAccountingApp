using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using MyAccountingApp.Core.Vault;

namespace MyAccountingApp.Core.Persistence;

/// <summary>
/// The one rule for loading a data file, shared by every JSON repository: a missing file holds
/// nothing, and a file that exists but cannot be interpreted is never taken for an empty one.
/// Either some rows are recovered, after keeping a copy of the original, or
/// <see cref="DataFileUnreadableException"/> is thrown. No file is ever deleted.
/// </summary>
internal static class DataFile
{
    /// <summary>
    /// Loads a data file.
    /// </summary>
    /// <typeparam name="T">The type held by the file.</typeparam>
    /// <param name="filePath">The path of the plain file; the vault decides which file is stored.</param>
    /// <param name="vaultService">Optional vault service for encryption.</param>
    /// <param name="parse">Interprets the content. It must not write anything.</param>
    /// <returns>The content, or null only when the file does not exist.</returns>
    public static T? Load<T>(string filePath, IVaultService? vaultService, Func<string, T?> parse)
        where T : class
    {
        string storedPath = EncryptedJsonFileStorage.GetStoredPath(filePath, vaultService);
        string? content = ReadContent(filePath, storedPath, vaultService);
        return content is null ? null : Interpret(storedPath, content, parse);
    }

    /// <summary>
    /// Loads a data file holding a list of rows.
    /// </summary>
    /// <typeparam name="T">The row type.</typeparam>
    /// <param name="filePath">The path of the plain file; the vault decides which file is stored.</param>
    /// <param name="vaultService">Optional vault service for encryption.</param>
    /// <param name="options">The serializer options of the repository.</param>
    /// <returns>The rows; empty when the file does not exist.</returns>
    public static List<T> LoadRows<T>(string filePath, IVaultService? vaultService, JsonSerializerOptions? options = null)
        where T : class
    {
        return Load(filePath, vaultService, json => ParseRows<T>(json, options)) ?? new List<T>();
    }

    /// <summary>
    /// Loads a data file holding a list of rows, repairing a truncated one: the complete rows are kept,
    /// the original is copied next to the file and only then the file is rewritten.
    /// </summary>
    /// <typeparam name="T">The row type.</typeparam>
    /// <param name="filePath">The path of the plain file; the vault decides which file is stored.</param>
    /// <param name="vaultService">Optional vault service for encryption.</param>
    /// <param name="options">The serializer options of the repository.</param>
    /// <param name="rewrite">Writes the recovered rows back to the file.</param>
    /// <param name="logger">Receives the warning about a repair.</param>
    /// <returns>The rows; empty when the file does not exist.</returns>
    public static List<T> LoadRowsRepairingTruncation<T>(
        string filePath,
        IVaultService? vaultService,
        JsonSerializerOptions options,
        Action<List<T>> rewrite,
        ILogger? logger)
        where T : class
    {
        string storedPath = EncryptedJsonFileStorage.GetStoredPath(filePath, vaultService);
        string? content = ReadContent(filePath, storedPath, vaultService);
        if (content is null)
        {
            return new List<T>();
        }

        try
        {
            return Interpret(storedPath, content, json => ParseRows<T>(json, options));
        }
        catch (DataFileUnreadableException failure) when (failure.InnerException is JsonException)
        {
            List<T>? recovered = TryRecoverRows<T>(content, options);
            if (recovered is null || recovered.Count == 0)
            {
                throw;
            }

            string copyPath = KeepCorruptCopy(storedPath);
            rewrite(recovered);
            logger?.LogWarning(
                "Data file {FileName} was unreadable: {RowCount} rows recovered and rewritten. The original is kept as {CopyName}",
                Path.GetFileName(storedPath),
                recovered.Count,
                Path.GetFileName(copyPath));
            return recovered;
        }
    }

    private static string? ReadContent(string filePath, string storedPath, IVaultService? vaultService)
    {
        try
        {
            // Reading comes first: it fails on a locked vault and encrypts a plain file left behind.
            string content = EncryptedJsonFileStorage.ReadText(filePath, vaultService);
            return File.Exists(storedPath) ? content : null;
        }
        catch (CryptographicException ex)
        {
            // The vault only unlocks with the right password, so this file itself is damaged.
            throw new DataFileUnreadableException(Path.GetFileName(storedPath), ex);
        }
    }

    private static T Interpret<T>(string storedPath, string content, Func<string, T?> parse)
        where T : class
    {
        try
        {
            return parse(content) ?? throw new JsonException("The file holds no data.");
        }
        catch (Exception ex)
        {
            throw new DataFileUnreadableException(Path.GetFileName(storedPath), ex);
        }
    }

    private static List<T> ParseRows<T>(string json, JsonSerializerOptions? options)
        where T : class
    {
        List<T>? rows = JsonSerializer.Deserialize<List<T>>(json, options);
        if (rows is null || rows.Any(row => row is null))
        {
            throw new JsonException("The file does not hold a list of rows.");
        }

        return rows;
    }

    private static List<T>? TryRecoverRows<T>(string content, JsonSerializerOptions options)
        where T : class
    {
        // A truncated file: keep everything up to the last closed object and close the list.
        int lastBrace = content.LastIndexOf('}');
        if (lastBrace <= 0)
        {
            return null;
        }

        try
        {
            return ParseRows<T>(content[.. (lastBrace + 1)] + "]", options);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static string KeepCorruptCopy(string storedPath)
    {
        string timestamp = DateTime.Now.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
        string baseName = $"{storedPath}.corrupte-{timestamp}";
        string copyPath = baseName;
        for (int attempt = 2; File.Exists(copyPath); attempt++)
        {
            copyPath = $"{baseName}-{attempt}";
        }

        File.Copy(storedPath, copyPath);
        return copyPath;
    }
}
