using Scorecard.Domain.Common;

namespace Scorecard.Domain.Tests.Common;

public sealed class MoneyTests
{
    [Fact]
    public void Constructor_MoreThanTwoDecimals_RoundsToKurus()
    {
        Assert.Equal(10.13m, new Money(10.125m).Amount);
    }

    [Fact]
    public void Sum_Empty_IsZero()
    {
        Assert.Equal(Money.Zero, Money.Sum([]));
    }

    [Fact]
    public void ToString_Always_InvariantTwoDecimals()
    {
        Assert.Equal("12500.00", new Money(12500m).ToString());
    }
}
