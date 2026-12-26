using Scorecard.Domain.Common;
using Scorecard.Domain.Quotes;

namespace Scorecard.Domain.Tests.Quotes;

/// <summary>Spec 0012 AC-8 (R-8): a quote taken over from Excel, a draft or already sent.</summary>
public sealed class QuoteImportTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 20);

    [Fact]
    public void WithoutSentDate_IsADraft()
    {
        var quote = Imported(Today, null);

        Assert.Equal((QuoteStatus.Draft, null, "key"), (quote.Status, quote.FirstSentAt, quote.ImportKey));
        Assert.False(quote.Current.IsSent);
    }

    [Fact]
    public void WithSentDate_IsSentOnThatDay_ButOpenedNow()
    {
        var sentAt = Now.AddDays(-18);

        var quote = Imported(new DateOnly(2027, 1, 15), new DateOnly(2026, 12, 2), sentAt);

        Assert.Equal((QuoteStatus.Sent, sentAt, sentAt, Now), (quote.Status, quote.FirstSentAt, quote.Current.SentAt, quote.CreatedAt));
        Assert.Equal(18, quote.AgeInDays(Today, TimeZoneInfo.Utc));
    }

    [Fact]
    public void SentQuote_MayHaveExpiredMeanwhile()
    {
        var quote = Imported(Today.AddDays(-1), Today.AddDays(-30), Now.AddDays(-30));

        Assert.True(quote.IsExpired(Today));
    }

    [Theory]
    [InlineData(-1, null, "valid_until_past")]
    [InlineData(0, null, null)]
    [InlineData(10, 1, "sent_in_future")]
    [InlineData(10, 0, null)]
    [InlineData(-6, -5, "valid_until_before_sent")]
    [InlineData(-5, -5, null)]
    public void Dates_AreChecked(int validInDays, int? sentInDays, string? expected)
    {
        var error = Quote.CheckImportedDates(Today.AddDays(validInDays), sentInDays is { } days ? Today.AddDays(days) : null, Today);

        Assert.Equal(expected, error?.Code);
    }

    [Fact]
    public void TermsOfTheForm_HoldToo()
    {
        var (quote, error) = Quote.Import(
            Guid.CreateVersion7(), Guid.CreateVersion7(), new QuoteNumber(2026, 1), Guid.CreateVersion7(), "Teklif", new Money(100.5m), Today, null, Guid.CreateVersion7(), null, null, "key", Now, Today);

        Assert.Null(quote);
        Assert.Equal("amount_has_cents", error?.Code);
    }

    [Fact]
    public void MomentOfSending_BelongsToTheDay_AndIsNotInTheFuture()
    {
        Assert.Throws<ArgumentException>(() => Imported(Today, null, Now));
        Assert.Throws<ArgumentException>(() => Imported(Today, Today));
        Assert.Throws<ArgumentException>(() => Imported(Today, Today, Now.AddMinutes(1)));
    }

    private static Quote Imported(DateOnly validUntil, DateOnly? sentOn, DateTimeOffset? sentAt = null)
    {
        var (quote, error) = Quote.Import(
            Guid.CreateVersion7(), Guid.CreateVersion7(), new QuoteNumber(2026, 1), Guid.CreateVersion7(), "Hat kontrol yazılımı", new Money(480_000m), validUntil, null, Guid.CreateVersion7(),
            sentOn, sentAt, "key", Now, Today);
        Assert.Null(error);
        return quote!;
    }
}
