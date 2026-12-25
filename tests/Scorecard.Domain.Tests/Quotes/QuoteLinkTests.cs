using System.Buffers.Text;
using Scorecard.Domain.Quotes;

namespace Scorecard.Domain.Tests.Quotes;

/// <summary>Spec 0009, R-1 and R-7: the key of a customer link and how long the link lives.</summary>
public sealed class QuoteLinkTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 25, 13, 5, 0, TimeSpan.Zero);

    [Fact]
    public void Key_Is256BitsAndNeverPrinted()
    {
        var key = QuoteLinkKey.Create();

        Assert.Equal(32, Base64Url.DecodeFromChars(key.Value).Length);
        Assert.NotEqual(key.Value, QuoteLinkKey.Create().Value);
        Assert.Matches("^[0-9a-f]{64}$", key.Hash);
        Assert.Equal(key.Hash, QuoteLinkKey.Parse(key.Value)!.Hash);
        Assert.DoesNotContain(key.Value, $"{key}", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("short")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")]
    [InlineData("AAAAAAAAAAAAAAAAAAAA AAAAAAAAAAAAAAAAAAAAAA")]
    public void Parse_NotAKey_IsNull(string? text) => Assert.Null(QuoteLinkKey.Parse(text));

    [Fact]
    public void Link_IsValidUntilTwentyOneDaysPass()
    {
        var link = new QuoteApprovalLink(Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), QuoteLinkKey.Create(), Guid.CreateVersion7(), Now);

        Assert.True(link.IsValid(Now));
        Assert.True(link.IsValid(Now.AddDays(21).AddTicks(-1)));
        Assert.False(link.IsValid(Now.AddDays(21)));
    }
}
