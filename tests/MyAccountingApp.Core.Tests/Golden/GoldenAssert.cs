using MyAccountingApp.Domain.Entities;
using MyAccountingApp.Domain.Enums;

namespace MyAccountingApp.Core.Tests.Golden;

/// <summary>
/// Field by field check of a persisted transaction, which several repositories embed.
/// </summary>
internal static class GoldenAssert
{
    internal static void Row(
        Transaction transaction,
        string id,
        DateTime date,
        string description,
        decimal amount,
        string currency,
        TransactionCategory category,
        string? source = null,
        string? fxPairId = null,
        FxLeg? fxLeg = null,
        decimal? fxBrokerRate = null,
        string? fxExternalKey = null,
        bool needsReview = false)
    {
        Assert.Equal(Guid.Parse(id), transaction.Id);
        Assert.Equal(date, transaction.Date);
        Assert.Equal(description, transaction.Description);
        Assert.Equal(amount, transaction.Money.Amount);
        Assert.Equal(currency, transaction.Money.Currency);
        Assert.Equal(category, transaction.Category);
        Assert.Equal(source, transaction.Source);
        Assert.Equal(fxPairId is null ? (Guid?)null : Guid.Parse(fxPairId), transaction.FxPairId);
        Assert.Equal(fxLeg, transaction.FxLeg);
        Assert.Equal(fxBrokerRate, transaction.FxBrokerRate);
        Assert.Equal(fxExternalKey, transaction.FxExternalKey);
        Assert.Equal(needsReview, transaction.NeedsReview);
    }
}
