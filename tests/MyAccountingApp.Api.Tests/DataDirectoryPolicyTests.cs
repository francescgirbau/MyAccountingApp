using Microsoft.Extensions.Configuration;
using Serilog.Core;
using Serilog.Events;
using Xunit;

namespace MyAccountingApp.Api.Tests;

public class DataDirectoryPolicyTests
{
    private static readonly string ContentRoot = Path.Combine(Path.GetFullPath(Path.GetTempPath()), "content-root");

    [Fact]
    public void Resolve_ShouldMakeRelativePathAbsolute_AgainstContentRoot()
    {
        string resolved = DataDirectoryPolicy.Resolve("my-data", ContentRoot);

        Assert.Equal(Path.Combine(ContentRoot, "my-data"), resolved);
        Assert.True(Path.IsPathFullyQualified(resolved));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Resolve_ShouldUseDataUnderContentRoot_WhenNotConfigured(string? configured)
    {
        string resolved = DataDirectoryPolicy.Resolve(configured, ContentRoot);

        Assert.Equal(Path.Combine(ContentRoot, "data"), resolved);
    }

    [Fact]
    public void Resolve_ShouldKeepAbsolutePath()
    {
        string absolute = Path.Combine(Path.GetFullPath(Path.GetTempPath()), "elsewhere");

        string resolved = DataDirectoryPolicy.Resolve(absolute, ContentRoot);

        Assert.Equal(absolute, resolved);
    }

    [Fact]
    public void DevelopmentSettings_ShouldEnableVault_AndPointToRepositoryRootData()
    {
        string repositoryRoot = FindRepositoryRoot();
        string apiProject = Path.Combine(repositoryRoot, "src", "MyAccountingApp.Api");
        IConfigurationRoot configuration = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(apiProject, "appsettings.json"))
            .AddJsonFile(Path.Combine(apiProject, "appsettings.Development.json"))
            .Build();

        string resolved = DataDirectoryPolicy.Resolve(configuration[DataDirectoryPolicy.ConfigurationKey], apiProject);

        Assert.Equal(Path.Combine(repositoryRoot, "data"), resolved);
        Assert.True(configuration.GetValue<bool>("Vault:Enabled"));
    }

    [Fact]
    public void BaseSettings_ShouldKeepDataUnderContentRoot_AsInDocker()
    {
        string apiProject = Path.Combine(FindRepositoryRoot(), "src", "MyAccountingApp.Api");
        IConfigurationRoot configuration = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(apiProject, "appsettings.json"))
            .Build();

        // In the container the content root is the image WORKDIR (/app), mounted as ./data:/app/data.
        string resolved = DataDirectoryPolicy.Resolve(configuration[DataDirectoryPolicy.ConfigurationKey], ContentRoot);

        Assert.Equal(Path.Combine(ContentRoot, "data"), resolved);
    }

    [Fact]
    public void ReportStatus_ShouldWarnWithPath_WhenDirectoryDoesNotExist()
    {
        string missing = Path.Combine(Path.GetTempPath(), $"missing-{Guid.NewGuid():N}");

        LogEvent logEvent = Report(missing, vaultEnabled: true);

        Assert.Equal(LogEventLevel.Warning, logEvent.Level);
        Assert.Contains("does not exist", logEvent.MessageTemplate.Text);
        Assert.Contains(missing, logEvent.Properties["DataDirectory"].ToString().Replace(@"\\", @"\"));
        Assert.False(Directory.Exists(missing));
    }

    [Theory]
    [InlineData(true, false, LogEventLevel.Warning)]
    [InlineData(true, true, LogEventLevel.Information)]
    [InlineData(false, false, LogEventLevel.Information)]
    public void ReportStatus_ShouldWarn_OnlyWhenVaultIsEnabledAndMetadataIsMissing(bool vaultEnabled, bool hasMetadata, LogEventLevel expected)
    {
        string directory = Directory.CreateTempSubdirectory("data-status-").FullName;
        try
        {
            if (hasMetadata)
            {
                File.WriteAllText(Path.Combine(directory, "vault.meta"), "{}");
            }

            LogEvent logEvent = Report(directory, vaultEnabled);

            Assert.Equal(expected, logEvent.Level);
            Assert.True(logEvent.Properties.ContainsKey("DataDirectory"));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static LogEvent Report(string directory, bool vaultEnabled)
    {
        CollectingSink sink = new();
        using Logger logger = new Serilog.LoggerConfiguration().WriteTo.Sink(sink).CreateLogger();

        DataDirectoryPolicy.ReportStatus(logger, directory, vaultEnabled);

        return Assert.Single(sink.Events);
    }

    private static string FindRepositoryRoot()
    {
        DirectoryInfo? directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "MyAccountingApp.sln")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        return directory.FullName;
    }

    private sealed class CollectingSink : ILogEventSink
    {
        public List<LogEvent> Events { get; } = new();

        public void Emit(LogEvent logEvent) => this.Events.Add(logEvent);
    }
}
