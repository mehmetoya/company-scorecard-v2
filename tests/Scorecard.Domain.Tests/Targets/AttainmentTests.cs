using Scorecard.Domain.Common;
using Scorecard.Domain.Targets;

namespace Scorecard.Domain.Tests.Targets;

public sealed class AttainmentTests
{
    [Theory]
    [InlineData("500000", "414000.50", 83)]
    [InlineData("200", "1", 1)]
    [InlineData("200", "0.99", 0)]
    [InlineData("500000", "0", 0)]
    [InlineData("100", "250", 250)]
    [InlineData("1", "999999999999", 99_999_999_999_900)]
    public void Percent_RoundsHalfUp_AndMayExceedHundred(string target, string actual, long expected)
    {
        Assert.Equal(expected, Attainment.Percent(Lira(target), Lira(actual)));
    }

    [Fact]
    public void Percent_ZeroOrMissingTarget_IsNull()
    {
        Assert.Null(Attainment.Percent(Money.Zero, new Money(100m)));
        Assert.Null(Attainment.Percent(null, new Money(100m)));
    }

    private static Money Lira(string text) => new(decimal.Parse(text, System.Globalization.CultureInfo.InvariantCulture));
}
