namespace MyAccountingApp.Api;

/// <summary>
/// Decides which directory holds the persisted data and the vault metadata.
/// Every repository and the vault must build their paths from this single,
/// absolute directory so that the result never depends on the process working
/// directory.
/// </summary>
public static class DataDirectoryPolicy
{
    public const string ConfigurationKey = "Storage:DataDirectory";

    public const string DefaultDirectory = "data";

    private const string VaultMetadataFile = "vault.meta";

    public static string Resolve(string? configuredDirectory, string contentRootPath)
    {
        string directory = string.IsNullOrWhiteSpace(configuredDirectory) ? DefaultDirectory : configuredDirectory;
        return Path.GetFullPath(directory, Path.GetFullPath(contentRootPath));
    }

    /// <summary>
    /// Logs where the data is being looked for. Must run before the vault service is
    /// created, because creating it also creates a missing directory.
    /// </summary>
    /// <param name="logger">The destination logger.</param>
    /// <param name="dataDirectory">The resolved, absolute data directory.</param>
    /// <param name="vaultEnabled">Whether the vault is active.</param>
    public static void ReportStatus(Serilog.ILogger logger, string dataDirectory, bool vaultEnabled)
    {
        if (!Directory.Exists(dataDirectory))
        {
            logger.Warning(
                "Data directory {DataDirectory} does not exist: the app starts without any previous data. Check the {ConfigurationKey} setting.",
                dataDirectory,
                ConfigurationKey);
            return;
        }

        if (vaultEnabled && !File.Exists(Path.Combine(dataDirectory, VaultMetadataFile)))
        {
            logger.Warning(
                "No vault.meta in data directory {DataDirectory}: no vault has been created there. If you expected existing data, check the {ConfigurationKey} setting before running Setup.",
                dataDirectory,
                ConfigurationKey);
            return;
        }

        logger.Information("Using data directory {DataDirectory}", dataDirectory);
    }
}
