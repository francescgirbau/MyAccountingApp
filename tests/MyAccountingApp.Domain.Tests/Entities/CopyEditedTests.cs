using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;
using MyAccountingApp.Domain.ValueObjects;

namespace MyAccountingApp.Domain.Tests.Entities;

public class CopyEditedTests
{
    [Fact]
    public void Transaction_ShouldReplaceEditableFieldsOnly_AndLeaveTheOriginalUntouched()
    {
        Guid id = Guid.NewGuid();
        Guid pairId = Guid.NewGuid();
        Transaction original = CreateFullTransaction(id, pairId);

        Transaction edited = original.CopyEdited(new DateTime(2026, 8, 3), "Edited", new Money(250.75m, "CHF"), TransactionCategory.FX_CONVERSION);

        Assert.NotSame(original, edited);
        Assert.Equal(new DateTime(2026, 8, 3), edited.Date);
        Assert.Equal("Edited", edited.Description);
        Assert.Equal(new Money(250.75m, "CHF"), edited.Money);
        Assert.Equal(id, edited.Id);
        Assert.Equal("degiro-2026.csv", edited.Source);
        Assert.Equal(pairId, edited.FxPairId);
        Assert.Equal(FxLeg.In, edited.FxLeg);
        Assert.Equal(1.1m, edited.FxBrokerRate);
        Assert.Equal("ORDER-42", edited.FxExternalKey);
        Assert.True(edited.NeedsReview);

        Assert.Equal(new DateTime(2026, 8, 1), original.Date);
        Assert.Equal("Original", original.Description);
        Assert.Equal(new Money(100m, "EUR"), original.Money);
    }

    [Fact]
    public void AssetTransaction_ShouldKeepProvenance_AndNormalizeTheQuantity()
    {
        AssetTransaction original = new(CreateFullTransaction(Guid.NewGuid(), Guid.NewGuid()), "AAPL", 2m, AssetTransactionType.Buy, "lots-2026.csv");
        Transaction transaction = original.Transaction.CopyEdited(new DateTime(2026, 8, 3), "Edited", new Money(300m, "USD"), TransactionCategory.DIVESTMENT);

        AssetTransaction edited = original.CopyEdited(transaction, "MSFT", -5m, AssetTransactionType.Sell);

        Assert.Same(transaction, edited.Transaction);
        Assert.Equal("MSFT", edited.Symbol);
        Assert.Equal(5m, edited.Quantity);
        Assert.Equal(AssetTransactionType.Sell, edited.Type);
        Assert.Equal("lots-2026.csv", edited.Source);

        Assert.Equal("AAPL", original.Symbol);
        Assert.Equal(2m, original.Quantity);
        Assert.Equal(AssetTransactionType.Buy, original.Type);
    }

    [Theory]
    [InlineData("", 1)]
    [InlineData("AAPL", 0)]
    public void AssetTransaction_ShouldThrow_WhenTheEditIsInvalid(string symbol, int quantity)
    {
        AssetTransaction original = new(CreateFullTransaction(Guid.NewGuid(), Guid.NewGuid()), "AAPL", 2m, AssetTransactionType.Buy);

        Assert.Throws<ArgumentException>(() => original.CopyEdited(original.Transaction, symbol, quantity, AssetTransactionType.Buy));
    }

    [Fact]
    public void OptionTransaction_ShouldReplaceEditableFields_AndLeaveTheOriginalUntouched()
    {
        OptionTransaction original = new(CreateFullTransaction(Guid.NewGuid(), Guid.NewGuid()), "AAPL C200", "US0378331005", 2m, AssetTransactionType.Buy);
        Transaction transaction = original.Transaction.CopyEdited(new DateTime(2026, 8, 3), "Edited", new Money(45.5m, "USD"), TransactionCategory.DIVESTMENT);

        OptionTransaction edited = original.CopyEdited(transaction, "AAPL C210", "US0000000001", -3m, AssetTransactionType.Sell);

        Assert.Same(transaction, edited.Transaction);
        Assert.Equal("AAPL C210", edited.Symbol);
        Assert.Equal("US0000000001", edited.Isin);
        Assert.Equal(3m, edited.Quantity);
        Assert.Equal(AssetTransactionType.Sell, edited.Type);

        Assert.Equal("AAPL C200", original.Symbol);
        Assert.Equal("US0378331005", original.Isin);
        Assert.Equal(2m, original.Quantity);
        Assert.Equal(AssetTransactionType.Buy, original.Type);
    }

    [Theory]
    [InlineData("", 1)]
    [InlineData("AAPL", 0)]
    public void OptionTransaction_ShouldThrow_WhenTheEditIsInvalid(string symbol, int quantity)
    {
        OptionTransaction original = new(CreateFullTransaction(Guid.NewGuid(), Guid.NewGuid()), "AAPL", "US0378331005", 2m, AssetTransactionType.Buy);

        Assert.Throws<ArgumentException>(() => original.CopyEdited(original.Transaction, symbol, "US0378331005", quantity, AssetTransactionType.Buy));
    }

    private static Transaction CreateFullTransaction(Guid id, Guid pairId) => new(
        id,
        new DateTime(2026, 8, 1),
        "Original",
        new Money(100m, "EUR"),
        TransactionCategory.FX_CONVERSION,
        "degiro-2026.csv",
        pairId,
        FxLeg.In,
        1.1m,
        "ORDER-42",
        needsReview: true);
}
