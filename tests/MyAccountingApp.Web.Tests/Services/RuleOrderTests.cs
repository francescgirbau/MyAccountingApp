using MyAccountingApp.Web.Services;

namespace MyAccountingApp.Web.Tests.Services;

public class RuleOrderTests
{
    private static readonly Guid A = Guid.Parse("00000000-0000-0000-0000-00000000000a");
    private static readonly Guid B = Guid.Parse("00000000-0000-0000-0000-00000000000b");
    private static readonly Guid C = Guid.Parse("00000000-0000-0000-0000-00000000000c");

    [Fact]
    public void Move_Up_SwapsWithThePreviousRule()
    {
        Assert.Equal(new[] { A, C, B }, RuleOrder.Move(new[] { A, B, C }, C, -1));
    }

    [Fact]
    public void Move_Down_SwapsWithTheNextRule()
    {
        Assert.Equal(new[] { B, A, C }, RuleOrder.Move(new[] { A, B, C }, A, 1));
    }

    [Fact]
    public void Move_PastEitherEnd_ChangesNothing()
    {
        Assert.Equal(new[] { A, B, C }, RuleOrder.Move(new[] { A, B, C }, A, -1));
        Assert.Equal(new[] { A, B, C }, RuleOrder.Move(new[] { A, B, C }, C, 1));
    }

    [Fact]
    public void Move_ARuleThatIsNotThere_ChangesNothing()
    {
        Assert.Equal(new[] { A, B }, RuleOrder.Move(new[] { A, B }, C, 1));
    }

    [Fact]
    public void Move_DoesNotChangeTheListItWasGiven()
    {
        Guid[] original = { A, B, C };

        _ = RuleOrder.Move(original, A, 1);

        Assert.Equal(new[] { A, B, C }, original);
    }

    [Theory]
    [InlineData(0, -1, false)]
    [InlineData(0, 1, true)]
    [InlineData(1, -1, true)]
    [InlineData(1, 1, true)]
    [InlineData(2, -1, true)]
    [InlineData(2, 1, false)]
    public void CanMove_IsFalseOnlyAtTheEnds(int index, int offset, bool expected)
    {
        Guid[] ids = { A, B, C };

        Assert.Equal(expected, RuleOrder.CanMove(ids, ids[index], offset));
        Assert.False(RuleOrder.CanMove(ids, Guid.NewGuid(), offset));
    }
}
