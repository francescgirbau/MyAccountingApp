using MyAccountingApp.Domain.Enums;

namespace MyAccountingApp.Domain.Tests.Enums;

public class CurrenciesTests
{
    [Theory]
    [InlineData("BTC", true)]
    [InlineData("ADA", true)]
    [InlineData("EUR", false)]
    [InlineData("USD", false)]
    [InlineData("ISK", false)]
    public void IsCrypto_IsTrueOnlyForTheCryptocurrencies(string code, bool expected)
    {
        Assert.Equal(expected, Enum.Parse<Currencies>(code).IsCrypto());
    }

    [Fact]
    public void Ada_IsAnAdditiveMember_AfterTheExistingOnes()
    {
        // Persisted conversions name the quotes, so a new member never changes what is already stored.
        Assert.Equal(32, (int)Currencies.ADA);
        Assert.Equal(31, (int)Currencies.ISK);
    }

    [Theory]
    [InlineData("PLN")]
    [InlineData("DKK")]
    [InlineData("CZK")]
    [InlineData("HUF")]
    [InlineData("NZD")]
    [InlineData("KRW")]
    [InlineData("THB")]
    [InlineData("IDR")]
    [InlineData("MYR")]
    [InlineData("PHP")]
    [InlineData("RON")]
    [InlineData("ISK")]
    public void Parse_AllFrankfurterCurrencies_AreSupported(string code)
    {
        // Act
        bool parsed = Enum.TryParse<Currencies>(code, out Currencies currency);

        // Assert
        Assert.True(parsed);
        Assert.Equal(code, currency.ToString());
    }
}