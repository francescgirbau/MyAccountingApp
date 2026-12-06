using MyAccountingApp.Application.Services;
using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;
using MyAccountingApp.Domain.ValueObjects;

namespace MyAccountingApp.Application.Tests.Services;

public class CashMovementTests
{
    [Theory]
    [InlineData(TransactionCategory.INCOME, 25.40)]
    [InlineData(TransactionCategory.DIVIDEND, 25.40)]
    [InlineData(TransactionCategory.INTEREST, 25.40)]
    [InlineData(TransactionCategory.DEPOSIT, 25.40)]
    [InlineData(TransactionCategory.LOAN_IN, 25.40)]
    [InlineData(TransactionCategory.DIVESTMENT, 25.40)]
    [InlineData(TransactionCategory.EXPENSE, -25.40)]
    [InlineData(TransactionCategory.FEE, -25.40)]
    [InlineData(TransactionCategory.WITHHOLDING_TAX, -25.40)]
    [InlineData(TransactionCategory.TRANSFER, -25.40)]
    [InlineData(TransactionCategory.LOAN_OUT, -25.40)]
    [InlineData(TransactionCategory.INVESTMENT, -25.40)]
    public void Of_TakesTheDirectionFromTheCategory(TransactionCategory category, double expected)
    {
        Transaction transaction = new(new DateTime(2025, 2, 3, 14, 30, 0), "Moviment", new Money(25.40m, "EUR"), category);

        CashMovement movement = CashMovement.Of(transaction);

        Assert.Equal((decimal)expected, movement.Delta);
        Assert.Equal(new DateTime(2025, 2, 3), movement.Date);
        Assert.Equal("EUR", movement.Currency);
    }

    [Fact]
    public void Of_AnFxLegGoesTheWayOfItsLeg()
    {
        Guid pair = Guid.NewGuid();
        Transaction cashOut = new(Guid.NewGuid(), new DateTime(2025, 2, 3), "EUR->USD", new Money(100m, "EUR"), TransactionCategory.FX_CONVERSION, null, pair, FxLeg.Out);
        Transaction cashIn = new(Guid.NewGuid(), new DateTime(2025, 2, 3), "EUR->USD", new Money(108m, "USD"), TransactionCategory.FX_CONVERSION, null, pair, FxLeg.In);

        Assert.Equal(-100m, CashMovement.Of(cashOut).Delta);
        Assert.Equal(108m, CashMovement.Of(cashIn).Delta);
        Assert.Equal("USD", CashMovement.Of(cashIn).Currency);
    }

    [Fact]
    public void Of_IsZero_ForAnFxRowWithoutLeg()
    {
        Transaction transaction = new(Guid.NewGuid(), new DateTime(2025, 2, 3), "FX", new Money(100m, "EUR"), TransactionCategory.FX_CONVERSION);

        Assert.Equal(0m, CashMovement.Of(transaction).Delta);
    }

    [Fact]
    public void Of_IgnoresASignAlreadyOnTheStoredAmount()
    {
        Transaction stored = new(Guid.NewGuid(), new DateTime(2025, 2, 3), "Legacy", new Money(-30m, "EUR"), TransactionCategory.EXPENSE);

        Assert.Equal(-30m, CashMovement.Of(stored).Delta);
    }
}
