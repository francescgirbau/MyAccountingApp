using System.Text;
using System.Text.Json;
using MyAccountingApp.Application.Interfaces;
using MyAccountingApp.Contracts;
using MyAccountingApp.Core.Persistence;
using MyAccountingApp.Core.Vault;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;
using MyAccountingApp.Domain.ValueObjects;

namespace MyAccountingApp.Application.Tests.Services;

public class BackupServiceTests
{
    [Fact]
    public void Export_ThenRestoreIntoEmptyData_GivesIdenticalSections()
    {
        using BackupFixture source = new();
        source.FillWithSample();
        byte[] backup = source.Service.Export();

        using BackupFixture empty = new(source.Vault);
        BackupRestoreResultDto result = empty.Service.Restore(backup);

        empty.AssertSample();
        Assert.Equal(2, result.Version);
        Assert.Equal(1, result.Transactions);
        Assert.Equal(1, result.AssetTransactions);
        Assert.Equal(1, result.OptionTransactions);
        Assert.Equal(1, result.Loans);
        Assert.Equal(1, result.LoanMovements);
        Assert.Equal(2, result.Accounts);
        Assert.Equal(1, result.Rules);
        Assert.Equal(1, result.BalanceCheckpoints);
        Assert.Null(result.PreviousCopy);
        Assert.Contains("Restored 1 transactions, 1 asset transactions, and 1 option transactions, 1 loans, 1 loan movements, 2 accounts, 1 rules and 1 balance checkpoints.", result.Message);
        Assert.Contains("no previous files", result.Message);
    }

    [Fact]
    public void Export_IsEncrypted_AndNeverHoldsClearText()
    {
        using BackupFixture fixture = new();
        fixture.FillWithSample();

        byte[] backup = fixture.Service.Export();

        Assert.DoesNotContain("Nòmina", Encoding.UTF8.GetString(backup));
        Assert.DoesNotContain("version", Encoding.UTF8.GetString(backup));
        Assert.ThrowsAny<JsonException>(() => JsonDocument.Parse(backup));
        using JsonDocument decrypted = JsonDocument.Parse(fixture.Vault.Decrypt(backup));
        Assert.Equal(2, decrypted.RootElement.GetProperty("version").GetInt32());
    }

    [Fact]
    public void Export_Throws_WhenTheVaultIsLocked()
    {
        using BackupFixture fixture = new();
        fixture.FillWithSample();
        fixture.Vault.Lock();

        BackupUnavailableException error = Assert.Throws<BackupUnavailableException>(() => fixture.Service.Export());

        Assert.Contains("vault unlocked", error.Message);
    }

    [Fact]
    public void Export_Throws_WhenThereIsNoVault()
    {
        using BackupFixture fixture = new(new DisabledVaultService());

        Assert.Throws<BackupUnavailableException>(() => fixture.Service.Export());
    }

    [Fact]
    public void Restore_OfAVersion1Backup_ReplacesOnlyTheThreeOldSections()
    {
        using BackupFixture fixture = new();
        fixture.FillWithSample();
        const string version1 = """
            {"transactions":[{"Id":"c0000000-0000-0000-0000-000000000001","Date":"2020-01-05T00:00:00","Description":"Antiga","Money":{"Amount":10.5,"Currency":"EUR"},"Category":0}],
             "assetTransactions":[],
             "optionTransactions":[]}
            """;

        BackupRestoreResultDto result = fixture.Service.Restore(fixture.Vault.Encrypt(Encoding.UTF8.GetBytes(version1)));

        Transaction restored = Assert.Single(fixture.Transactions.GetAll());
        Assert.Equal("Antiga", restored.Description);
        Assert.Equal(10.5m, restored.Money.Amount);
        Assert.Empty(fixture.Portfolio.GetAllTransactions());
        Assert.Empty(fixture.Options.GetAll());
        Assert.Equal(1, result.Version);
        Assert.Null(result.Loans);
        Assert.Null(result.Accounts);
        Assert.Null(result.BalanceCheckpoints);
        Assert.Equal("Germà", Assert.Single(fixture.Loans.GetAll()).Counterparty);
        Assert.Equal(300m, Assert.Single(fixture.LoanMovements.GetAll()).Transaction.Money.Amount);
        Assert.Equal(2, fixture.Accounts.Get().Accounts.Count);
        Assert.Single(fixture.Accounts.Get().Rules);
        Assert.Equal(410000.75m, Assert.Single(fixture.Balances.GetAll()).Amount);
        Assert.Contains("were not in this older backup", result.Message);
    }

    [Fact]
    public void Restore_AcceptsAVersion1BackupWritten_ByTheOldExport()
    {
        // The shape the app wrote before version 2: numeric enums, no version property, plain JSON.
        using BackupFixture fixture = new();
        string old = """{"transactions":[{"Id":"c0000000-0000-0000-0000-000000000002","Date":"2021-06-01T00:00:00","Description":"Dividend","Money":{"Amount":4.2,"Currency":"USD"},"Category":4}],"assetTransactions":[],"optionTransactions":[]}""";

        BackupRestoreResultDto result = fixture.Service.Restore(Encoding.UTF8.GetBytes(old));

        Transaction restored = Assert.Single(fixture.Transactions.GetAll());
        Assert.Equal("Dividend", restored.Description);
        Assert.Equal(1, result.Version);
    }

    [Fact]
    public void Restore_CopiesTheCurrentFilesFirst_WithTheSameBytes()
    {
        FixedTime time = new(new DateTime(2026, 12, 6, 15, 30, 12));
        using BackupFixture fixture = new(null, time);
        fixture.FillWithSample();
        byte[] backup = fixture.Service.Export();
        Dictionary<string, byte[]> before = StoredFilesOf(fixture);
        Assert.Equal(7, before.Count);

        BackupRestoreResultDto result = fixture.Service.Restore(backup);

        Assert.Equal("backups/pre-restore-20261206-153012", result.PreviousCopy);
        Assert.Contains("backups/pre-restore-20261206-153012", result.Message);
        string folder = Path.Combine(fixture.DataDirectory, "backups", "pre-restore-20261206-153012");
        Assert.Equal(7, Directory.GetFiles(folder).Length);
        foreach (KeyValuePair<string, byte[]> file in before)
        {
            Assert.Equal(file.Value, File.ReadAllBytes(Path.Combine(folder, file.Key)));
        }

        Assert.All(Directory.GetFiles(folder), path => Assert.EndsWith(".json.enc", path));
    }

    [Fact]
    public void Restore_NeverOverwritesAPreviousCopy_WhenTwoShareTheSecond()
    {
        FixedTime time = new(new DateTime(2026, 12, 6, 15, 30, 12));
        using BackupFixture fixture = new(null, time);
        fixture.FillWithSample();
        byte[] backup = fixture.Service.Export();

        BackupRestoreResultDto first = fixture.Service.Restore(backup);
        string firstFile = Path.Combine(fixture.DataDirectory, "backups", "pre-restore-20261206-153012", "transactions.json.enc");
        byte[] firstBytes = File.ReadAllBytes(firstFile);
        fixture.Transactions.Initialize(Array.Empty<Transaction>());
        BackupRestoreResultDto second = fixture.Service.Restore(backup);

        Assert.Equal("backups/pre-restore-20261206-153012", first.PreviousCopy);
        Assert.Equal("backups/pre-restore-20261206-153012-2", second.PreviousCopy);
        Assert.Equal(firstBytes, File.ReadAllBytes(firstFile));
    }

    [Theory]
    [InlineData("garbage")]
    [InlineData("""{"transactions":[],"assetTransactions":[],"optionTransactions":[] """)]
    [InlineData("""{"assetTransactions":[]}""")]
    [InlineData("""[1,2,3]""")]
    [InlineData("""{"version":3,"transactions":[]}""")]
    [InlineData("""{"version":"2","transactions":[]}""")]
    [InlineData("""{"version":2,"transactions":[],"assetTransactions":[],"optionTransactions":[],"loans":[],"loanMovements":[],"accounts":[],"rules":[]}""")]
    [InlineData("""{"version":2,"transactions":[null],"assetTransactions":[],"optionTransactions":[],"loans":[],"loanMovements":[],"accounts":[],"rules":[],"balanceCheckpoints":[]}""")]
    [InlineData("""{"version":2,"transactions":[],"assetTransactions":[],"optionTransactions":[],"loans":[{"Id":"22222222-2222-2222-2222-222222222222","Counterparty":"X","Direction":"Lent","Principal":{"Amount":0,"Currency":"EUR"},"StartDate":"2024-01-01T00:00:00","IsClosed":false}],"loanMovements":[],"accounts":[],"rules":[],"balanceCheckpoints":[]}""")]
    public void Restore_WithAnInvalidFile_WritesNothingAndCopiesNothing(string content)
    {
        using BackupFixture fixture = new();
        fixture.FillWithSample();
        Dictionary<string, byte[]> before = StoredFilesOf(fixture);

        Assert.Throws<BackupFormatException>(() => fixture.Service.Restore(fixture.Vault.Encrypt(Encoding.UTF8.GetBytes(content))));

        AssertUntouched(fixture, before);
    }

    [Fact]
    public void Restore_WithBytesFromAnotherVault_WritesNothing()
    {
        using BackupFixture other = new();
        other.FillWithSample();
        byte[] foreign = other.Service.Export();
        using BackupFixture fixture = new();
        fixture.FillWithSample();
        Dictionary<string, byte[]> before = StoredFilesOf(fixture);

        BackupFormatException error = Assert.Throws<BackupFormatException>(() => fixture.Service.Restore(foreign));

        Assert.Contains("neither valid JSON nor a vault-encrypted backup", error.Message);
        AssertUntouched(fixture, before);
    }

    [Fact]
    public void Restore_WithALockedVault_RefusesAnEncryptedFile()
    {
        using BackupFixture fixture = new();
        fixture.FillWithSample();
        byte[] backup = fixture.Service.Export();
        fixture.Vault.Lock();

        Assert.Throws<BackupFormatException>(() => fixture.Service.Restore(backup));
    }

    [Theory]
    [InlineData("loans.json")]
    [InlineData("balances.json")]
    public void Restore_WithAnUnreadableCurrentFile_WritesNothing(string damagedFile)
    {
        using BackupFixture fixture = new();
        fixture.FillWithSample();
        byte[] backup = fixture.Service.Export();
        EncryptedJsonFileStorage.WriteText(fixture.PathOf(damagedFile), "this is not json", fixture.Vault);
        Dictionary<string, byte[]> before = StoredFilesOf(fixture);

        Assert.Throws<DataFileUnreadableException>(() => fixture.Service.Restore(backup));

        AssertUntouched(fixture, before);
    }

    [Fact]
    public void Export_MatchesTheGoldenVersion2File()
    {
        using BackupFixture fixture = new();
        fixture.FillWithSample();

        string json = Encoding.UTF8.GetString(fixture.Vault.Decrypt(fixture.Service.Export()));

        Assert.Equal(Normalize(File.ReadAllText(GoldenPath("v2-complete.json"))), Normalize(json));
    }

    [Fact]
    public void Restore_OfTheGoldenVersion2File_GivesTheSampleData()
    {
        using BackupFixture fixture = new();

        fixture.Service.Restore(File.ReadAllBytes(GoldenPath("v2-complete.json")));

        fixture.AssertSample();
    }

    [Fact]
    public void Restore_OfTheGoldenVersion2File_AfterAReexport_StaysIdentical()
    {
        using BackupFixture fixture = new();
        fixture.Service.Restore(File.ReadAllBytes(GoldenPath("v2-complete.json")));

        string json = Encoding.UTF8.GetString(fixture.Vault.Decrypt(fixture.Service.Export()));

        Assert.Equal(Normalize(File.ReadAllText(GoldenPath("v2-complete.json"))), Normalize(json));
    }

    [Fact]
    public void Restore_OfTheGoldenVersion1File_KeepsTheRest()
    {
        using BackupFixture fixture = new();
        fixture.FillWithSample();

        BackupRestoreResultDto result = fixture.Service.Restore(File.ReadAllBytes(GoldenPath("v1-legacy.json")));

        Assert.Equal(1, result.Version);
        Transaction legacy = Assert.Single(fixture.Transactions.GetAll());
        Assert.Equal("Compra antiga", legacy.Description);
        Assert.Equal(55.25m, legacy.Money.Amount);
        Assert.Equal(TransactionCategory.EXPENSE, legacy.Category);
        Assert.Single(fixture.Loans.GetAll());
        Assert.Equal(2, fixture.Accounts.Get().Accounts.Count);
        Assert.Single(fixture.Balances.GetAll());
    }

    private static string GoldenPath(string name) => Path.Combine(AppContext.BaseDirectory, "Golden", "full-export", name);

    private static string Normalize(string text) => text.Replace("\r\n", "\n").Trim();

    private static Dictionary<string, byte[]> StoredFilesOf(BackupFixture fixture) =>
        DataFilesSnapshot.FactFiles.ToDictionary(
            name => Path.GetFileName(fixture.StoredPathOf(name)),
            name => File.ReadAllBytes(fixture.StoredPathOf(name)));

    private static void AssertUntouched(BackupFixture fixture, Dictionary<string, byte[]> before)
    {
        foreach (KeyValuePair<string, byte[]> file in before)
        {
            Assert.Equal(file.Value, File.ReadAllBytes(Path.Combine(fixture.DataDirectory, file.Key)));
        }

        Assert.False(Directory.Exists(Path.Combine(fixture.DataDirectory, "backups")));
    }

    private sealed class FixedTime : TimeProvider
    {
        private readonly DateTime _now;

        public FixedTime(DateTime now) => this._now = now;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

        public override DateTimeOffset GetUtcNow() => new(DateTime.SpecifyKind(this._now, DateTimeKind.Utc));
    }
}
