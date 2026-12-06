using MyAccountingApp.Core.Persistence;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;

namespace MyAccountingApp.Core.Tests.Golden;

/// <summary>
/// Compatibility of <c>balances.json</c>, a new file: there is no legacy sample. Enums are stored as text.
/// </summary>
public class BalancesGoldenTests : GoldenTestBase
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Current_RoundTripsEveryCheckpoint(bool encrypted)
    {
        this.Check("current.json", encrypted, checkpoints =>
        {
            Assert.Equal(3, checkpoints.Count);
            AssertCheckpoint(checkpoints[0], "73000000-0000-0000-0000-000000000001", "70000000-0000-0000-0000-000000000001", new DateTime(2021, 1, 1), 1250.75m, "EUR", BalanceOrigin.Manual, null, "Saldo inicial de l'extracte");
            AssertCheckpoint(checkpoints[1], "73000000-0000-0000-0000-000000000002", "70000000-0000-0000-0000-000000000001", new DateTime(2025, 3, 31), -42.10m, "EUR", BalanceOrigin.Csv, "FICTICI_2025.csv", null);
            AssertCheckpoint(checkpoints[2], "73000000-0000-0000-0000-000000000003", "70000000-0000-0000-0000-000000000002", new DateTime(2025, 3, 31), 310.005m, "USD", BalanceOrigin.Csv, "Account (9).csv", null);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OptionalFieldsAbsent_LoadWithDefaults(bool encrypted)
    {
        this.Check("optional-fields-absent.json", encrypted, checkpoints =>
        {
            AssertCheckpoint(Assert.Single(checkpoints), "73000000-0000-0000-0000-000000000010", "70000000-0000-0000-0000-000000000001", new DateTime(2022, 6, 30), 0m, "EUR", BalanceOrigin.Manual, null, null);
        });
    }

    [Fact]
    public void Saved_StoresTheOriginAsText()
    {
        string path = this.CopySample("balances", "current.json", "balances.json");
        JsonBalanceRepository repository = new(path);

        repository.Initialize(repository.GetAll());

        string stored = File.ReadAllText(path);
        Assert.Contains("\"Origin\": \"Csv\"", stored);
        Assert.DoesNotContain("\"Origin\": 0", stored);
    }

    private static void AssertCheckpoint(BalanceCheckpoint checkpoint, string id, string accountId, DateTime date, decimal amount, string currency, BalanceOrigin origin, string? sourceRef, string? note)
    {
        Assert.Equal(Guid.Parse(id), checkpoint.Id);
        Assert.Equal(Guid.Parse(accountId), checkpoint.AccountId);
        Assert.Equal(date, checkpoint.Date);
        Assert.Equal(amount, checkpoint.Amount);
        Assert.Equal(currency, checkpoint.Currency);
        Assert.Equal(origin, checkpoint.Origin);
        Assert.Equal(sourceRef, checkpoint.SourceRef);
        Assert.Equal(note, checkpoint.Note);
    }

    private void Check(string sample, bool encrypted, Action<IReadOnlyList<BalanceCheckpoint>> verify) =>
        this.RoundTrip(
            "balances",
            sample,
            "balances.json",
            encrypted,
            (path, vault) => new JsonBalanceRepository(path, vault).GetAll(),
            (path, vault, checkpoints) => new JsonBalanceRepository(path, vault).Initialize(checkpoints),
            verify);
}
