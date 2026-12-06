using MyAccountingApp.Domain.Entities;

namespace MyAccountingApp.Domain.Tests.Entities;

public class SourceRuleTests
{
    [Theory]
    [InlineData("ABN_*.csv", "ABN_2024.csv", true)]
    [InlineData("ABN_*.csv", "abn_2024.CSV", true)]
    [InlineData("ABN_*.csv", "ABN_.csv", true)]
    [InlineData("ABN_*.csv", "ABN_2024.csv.bak", false)]
    [InlineData("ABN_*.csv", "XABN_2024.csv", false)]
    [InlineData("Account (?).csv", "Account (1).csv", true)]
    [InlineData("Account (?).csv", "Account (12).csv", false)]
    [InlineData("Account (?).csv", "Account ().csv", false)]
    [InlineData("*", "qualsevol.csv", true)]
    [InlineData("*2024*", "ABN_2024.csv", true)]
    [InlineData("*2024*", "ABN_2025.csv", false)]
    [InlineData("a*b*c", "aXbYbZc", true)]
    [InlineData("a*b*c", "aXbYbZ", false)]
    [InlineData("Transactions (2).csv", "Transactions (2).csv", true)]
    [InlineData("Transactions (2).csv", "Transactions (3).csv", false)]
    [InlineData("a.b", "aXb", false)]
    [InlineData("ABN*", "ABN", true)]
    public void Matches_AppliesWildcardsIgnoringCase(string pattern, string source, bool expected)
    {
        SourceRule rule = new(Guid.NewGuid(), pattern, Guid.NewGuid());

        Assert.Equal(expected, rule.Matches(source));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Matches_IsFalse_ForARowWithoutSource_EvenWithAStar(string? source)
    {
        SourceRule rule = new(Guid.NewGuid(), "*", Guid.NewGuid());

        Assert.False(rule.Matches(source));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Constructor_Throws_WhenThePatternIsBlank(string pattern)
    {
        Assert.Throws<ArgumentException>(() => new SourceRule(Guid.NewGuid(), pattern, Guid.NewGuid()));
    }

    [Fact]
    public void Update_ReplacesThePatternAndTheAccount_KeepingTheId()
    {
        Guid id = Guid.NewGuid();
        Guid account = Guid.NewGuid();
        SourceRule rule = new(id, "A*", Guid.NewGuid());

        rule.Update("  B* ", account);

        Assert.Equal(id, rule.Id);
        Assert.Equal("B*", rule.Pattern);
        Assert.Equal(account, rule.AccountId);
        Assert.True(rule.Matches("Barcelona"));
        Assert.False(rule.Matches("Alicante"));
    }
}
