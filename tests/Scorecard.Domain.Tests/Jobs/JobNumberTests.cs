using Scorecard.Domain.Jobs;

namespace Scorecard.Domain.Tests.Jobs;

public sealed class JobNumberTests
{
    [Theory]
    [InlineData(1, "İŞ-001")]
    [InlineData(42, "İŞ-042")]
    [InlineData(1000, "İŞ-1000")]
    public void Format_PadsToThreeDigits_AndGrows(int sequence, string expected)
    {
        Assert.Equal(expected, new JobNumber(sequence).ToString());
    }

    [Fact]
    public void Sequence_BelowOne_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new JobNumber(0));
    }
}
