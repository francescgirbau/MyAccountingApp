using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;

namespace MyAccountingApp.Domain.Tests.Entities;

public class BalanceCheckpointTests
{
    private static readonly Guid AccountId = Guid.Parse("70000000-0000-0000-0000-000000000001");

    [Fact]
    public void Constructor_KeepsTheDayOnly_UppercasesTheCurrencyAndTrimsTheText()
    {
        BalanceCheckpoint checkpoint = new(Guid.NewGuid(), AccountId, new DateTime(2025, 3, 31, 18, 45, 0), -120.55m, " eur ", BalanceOrigin.Csv, " ABN_2025.csv ", "  ");

        Assert.Equal(new DateTime(2025, 3, 31), checkpoint.Date);
        Assert.Equal(-120.55m, checkpoint.Amount);
        Assert.Equal("EUR", checkpoint.Currency);
        Assert.Equal("ABN_2025.csv", checkpoint.SourceRef);
        Assert.Null(checkpoint.Note);
    }

    [Fact]
    public void Constructor_AcceptsAZeroBalance()
    {
        BalanceCheckpoint checkpoint = new(Guid.NewGuid(), AccountId, new DateTime(2025, 1, 1), 0m, "EUR", BalanceOrigin.Manual);

        Assert.Equal(0m, checkpoint.Amount);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("EU")]
    [InlineData("EURO")]
    public void Constructor_Throws_WhenTheCurrencyIsNotThreeLetters(string currency)
    {
        Assert.Throws<ArgumentException>(() => new BalanceCheckpoint(Guid.NewGuid(), AccountId, new DateTime(2025, 1, 1), 1m, currency, BalanceOrigin.Manual));
    }

    [Fact]
    public void Constructor_Throws_WhenThereIsNoAccount()
    {
        Assert.Throws<ArgumentException>(() => new BalanceCheckpoint(Guid.NewGuid(), Guid.Empty, new DateTime(2025, 1, 1), 1m, "EUR", BalanceOrigin.Manual));
    }

    [Fact]
    public void Constructor_Throws_WhenTheOriginIsUnknown()
    {
        Assert.Throws<ArgumentException>(() => new BalanceCheckpoint(Guid.NewGuid(), AccountId, new DateTime(2025, 1, 1), 1m, "EUR", (BalanceOrigin)9));
    }

    [Fact]
    public void Update_ReplacesTheEditableFields_AndKeepsIdentityAccountAndOrigin()
    {
        Guid id = Guid.NewGuid();
        BalanceCheckpoint checkpoint = new(id, AccountId, new DateTime(2025, 1, 1), 10m, "EUR", BalanceOrigin.Manual, null, "abans");

        checkpoint.Update(new DateTime(2025, 2, 2, 9, 0, 0), 20.5m, "usd", "despres");

        Assert.Equal(id, checkpoint.Id);
        Assert.Equal(AccountId, checkpoint.AccountId);
        Assert.Equal(BalanceOrigin.Manual, checkpoint.Origin);
        Assert.Equal(new DateTime(2025, 2, 2), checkpoint.Date);
        Assert.Equal(20.5m, checkpoint.Amount);
        Assert.Equal("USD", checkpoint.Currency);
        Assert.Equal("despres", checkpoint.Note);
    }

    [Fact]
    public void Update_KeepsEverything_WhenTheNewCurrencyIsNotValid()
    {
        BalanceCheckpoint checkpoint = new(Guid.NewGuid(), AccountId, new DateTime(2025, 1, 1), 10m, "EUR", BalanceOrigin.Manual);

        Assert.Throws<ArgumentException>(() => checkpoint.Update(new DateTime(2025, 2, 2), 99m, "X", null));

        Assert.Equal(new DateTime(2025, 1, 1), checkpoint.Date);
        Assert.Equal(10m, checkpoint.Amount);
    }
}
