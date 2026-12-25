using Scorecard.Domain.Common;
using Scorecard.Domain.Quotes;

namespace Scorecard.Domain.Tests.Quotes;

public sealed class QuoteTests
{
    private static readonly TimeZoneInfo Istanbul = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 20);
    private static readonly Guid Tenant = Guid.CreateVersion7();
    private static readonly Guid Seller = Guid.CreateVersion7();

    private static Quote Draft(decimal amount = 450_000m, DateOnly? validUntil = null)
    {
        var (quote, error) = Quote.Open(Guid.CreateVersion7(), Tenant, new QuoteNumber(2026, 1), Guid.CreateVersion7(), "Depo Otomasyon Sistemi", new Money(amount), validUntil ?? Today.AddDays(30), "60 gün teslim", Seller, Now, Today);
        Assert.Null(error);
        return quote!;
    }

    private static Quote Sent()
    {
        var quote = Draft();
        Assert.Null(quote.Send(Now, Today));
        return quote;
    }

    [Fact]
    public void Open_ValidTerms_IsDraftWithR0AndNumber()
    {
        var quote = Draft();

        Assert.Equal(QuoteStatus.Draft, quote.Status);
        Assert.Equal("TKF-2026-001", quote.Number);
        Assert.Equal(Seller, quote.ResponsibleUserId);
        var r0 = Assert.Single(quote.Revisions);
        Assert.Equal(0, r0.Number);
        Assert.Equal(new Money(450_000m), r0.Amount);
        Assert.False(r0.IsSent);
    }

    [Theory]
    [InlineData("0", 0, 30, "amount")]
    [InlineData("-5", 0, 30, "amount")]
    [InlineData("100.50", 0, 30, "amount")]
    [InlineData("100", 0, -1, "validUntil")]
    [InlineData("100", 2001, 30, "scopeNote")]
    public void CheckTerms_Invalid_NamesTheField(string amount, int noteLength, int validInDays, string field)
    {
        var error = Quote.CheckTerms("Başlık", new Money(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture)), Today.AddDays(validInDays), new string('n', noteLength), Today);

        Assert.NotNull(error);
        Assert.Equal(field, error.Field);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void CheckTitle_Blank_IsRejected(string title)
    {
        Assert.Equal("title", Quote.CheckTitle(title)?.Field);
    }

    [Fact]
    public void CheckTerms_Boundaries_AreAccepted()
    {
        Assert.Null(Quote.CheckTerms(new string('t', 200), new Money(1m), Today, new string('n', 2000), Today));
        Assert.Equal("title", Quote.CheckTitle(new string('t', 201))?.Field);
    }

    [Fact]
    public void EditDraft_ChangesR0InPlace()
    {
        var quote = Draft();

        Assert.Null(quote.EditDraft(quote.CustomerId, "Yeni başlık", new Money(500_000m), Today.AddDays(10), null, Now, Today));

        var r0 = Assert.Single(quote.Revisions);
        Assert.Equal(new Money(500_000m), r0.Amount);
        Assert.Equal("Yeni başlık", quote.Title);
    }

    [Fact]
    public void Send_Draft_IsSentAndR0IsSent()
    {
        var quote = Sent();

        Assert.Equal(QuoteStatus.Sent, quote.Status);
        Assert.True(quote.Revisions[0].IsSent);
        Assert.Equal(Now, quote.FirstSentAt);
        Assert.Equal(Quote.NotDraft, quote.EditDraft(quote.CustomerId, "x", new Money(1m), Today, null, Now, Today));
    }

    [Fact]
    public void Send_ExpiredDraft_IsRefused_UntilTheDateIsEdited()
    {
        var quote = Draft(validUntil: Today);
        var tomorrow = Today.AddDays(1);

        Assert.Equal(Quote.Expired, quote.Send(Now.AddDays(1), tomorrow));
        Assert.Equal(QuoteStatus.Draft, quote.Status);

        Assert.Null(quote.EditDraft(quote.CustomerId, quote.Title, quote.Current.Amount, tomorrow.AddDays(7), null, Now.AddDays(1), tomorrow));
        Assert.Null(quote.Send(Now.AddDays(1), tomorrow));
    }

    [Fact]
    public void AddRevision_AfterSend_OpensR1_KeepsR0_AndSendingMakesItCurrent()
    {
        var quote = Sent();

        Assert.Null(quote.AddRevision(new Money(420_000m), Today.AddDays(40), "saha eğitimi çıktı", Now, Today));
        Assert.Equal(QuoteStatus.InRevision, quote.Status);
        Assert.Equal(new Money(450_000m), quote.Revisions[0].Amount);
        Assert.Equal("60 gün teslim", quote.Revisions[0].ScopeNote);

        Assert.Null(quote.EditOpenRevision(new Money(395_000m), Today.AddDays(40), "3 taksit", Now, Today));
        Assert.Null(quote.Send(Now, Today));

        Assert.Equal(QuoteStatus.Sent, quote.Status);
        Assert.Equal(1, quote.Current.Number);
        Assert.Equal(new Money(395_000m), quote.Current.Amount);
        Assert.Equal(new Money(450_000m), quote.Revisions[0].Amount);
    }

    [Fact]
    public void AddRevision_WhileOneIsOpen_IsRefused()
    {
        var quote = Sent();
        Assert.Null(quote.AddRevision(new Money(420_000m), Today.AddDays(40), null, Now, Today));

        Assert.Equal(Quote.RevisionOpen, quote.AddRevision(new Money(400_000m), Today.AddDays(40), null, Now, Today));
        Assert.Equal(2, quote.Revisions.Count);
    }

    [Fact]
    public void AddRevision_OnDraft_IsRefused()
    {
        Assert.Equal(Quote.NotSent, Draft().AddRevision(new Money(1m), Today, null, Now, Today));
    }

    [Fact]
    public void Win_RecordsLastRevisionAmount()
    {
        var quote = Sent();
        Assert.Null(quote.AddRevision(new Money(395_000m), Today.AddDays(40), null, Now, Today));

        Assert.Null(quote.Win(Now));

        Assert.Equal(QuoteStatus.Won, quote.Status);
        Assert.Equal(new Money(395_000m), quote.WonAmount);
    }

    [Fact]
    public void Lose_WithoutReason_IsRefused_WithReason_Closes()
    {
        var quote = Sent();

        Assert.Equal(Quote.LossReasonRequired, quote.Lose(null, Now));
        Assert.Equal(QuoteStatus.Sent, quote.Status);

        Assert.Null(quote.Lose(LossReason.Competitor, Now));
        Assert.Equal(QuoteStatus.Lost, quote.Status);
        Assert.Equal(LossReason.Competitor, quote.LossReason);
    }

    [Fact]
    public void Draft_CanOnlyBeAbandoned()
    {
        var quote = Draft();

        Assert.Equal(Quote.DraftCannotBeWonOrLost, quote.Win(Now));
        Assert.Equal(Quote.DraftCannotBeWonOrLost, quote.Lose(LossReason.Price, Now));
        Assert.Null(quote.Abandon(Now));
        Assert.Equal(QuoteStatus.Abandoned, quote.Status);
        Assert.Equal("TKF-2026-001", quote.Number);
    }

    [Fact]
    public void Closed_RefusesEveryChange()
    {
        var quote = Sent();
        Assert.Null(quote.Win(Now));

        Assert.Equal(Quote.Closed, quote.AddRevision(new Money(1m), Today, null, Now, Today));
        Assert.Equal(Quote.Closed, quote.EditDraft(quote.CustomerId, "x", new Money(1m), Today, null, Now, Today));
        Assert.Equal(Quote.Closed, quote.EditOpenRevision(new Money(1m), Today, null, Now, Today));
        Assert.Equal(Quote.Closed, quote.Send(Now, Today));
        Assert.Equal(Quote.Closed, quote.Lose(LossReason.Price, Now));
        Assert.Equal(Quote.Closed, quote.Abandon(Now));
        Assert.Equal(Quote.Closed, quote.Assign(Guid.CreateVersion7(), Now));
        Assert.Equal(QuoteStatus.Won, quote.Status);
    }

    [Fact]
    public void AgeInDays_FromFirstSend_InTenantDays_NullWhenClosed()
    {
        var quote = Draft();
        Assert.Equal(3, quote.AgeInDays(Today.AddDays(3), Istanbul));

        Assert.Null(quote.Send(Now.AddDays(5), Today.AddDays(5)));
        Assert.Equal(21, quote.AgeInDays(Today.AddDays(26), Istanbul));

        Assert.Null(quote.Abandon(Now.AddDays(30)));
        Assert.Null(quote.AgeInDays(Today.AddDays(30), Istanbul));
    }

    [Fact]
    public void AgeInDays_SentLateEvening_CountsTheTenantsCalendarDay()
    {
        // 21:30 UTC is already the next day in Istanbul: the first day is that next day.
        Assert.Equal(0, Quote.AgeInDays(QuoteStatus.Sent, Now, new DateTimeOffset(2026, 12, 20, 21, 30, 0, TimeSpan.Zero), new DateOnly(2026, 12, 21), Istanbul));
    }

    [Fact]
    public void IsExpired_OpenPastValidity_StatusUnchanged()
    {
        var quote = Sent();

        Assert.True(quote.IsExpired(Today.AddDays(31)));
        Assert.False(quote.IsExpired(Today.AddDays(30)));
        Assert.Equal(QuoteStatus.Sent, quote.Status);
    }

    [Fact]
    public void Approve_OnlyTheSentUnexpiredRevisionSeen()
    {
        // Spec 0009, R-3 and R-5.
        var draft = Draft();
        Assert.Equal(Quote.NotApprovable, draft.Approve(0, Now, Today));

        var revised = Sent();
        Assert.Null(revised.AddRevision(new Money(395_000m), Today.AddDays(30), null, Now, Today));
        Assert.Equal(Quote.NotApprovable, revised.Approve(0, Now, Today));
        Assert.Equal(Quote.NotApprovable, revised.Approve(1, Now, Today));
        Assert.Equal(0, revised.LastSent!.Number);
        Assert.Null(revised.Send(Now, Today));
        Assert.Equal(Quote.RevisionChanged, revised.Approve(0, Now, Today));
        Assert.Equal(Quote.NotApprovable, revised.Approve(1, Now, Today.AddDays(31)));
        Assert.Equal(QuoteStatus.Sent, revised.Status);

        Assert.Null(revised.Approve(1, Now, Today.AddDays(30)));
        Assert.Equal((QuoteStatus.Won, new Money(395_000m)), (revised.Status, revised.WonAmount!.Value));
        Assert.Equal(Quote.NotApprovable, revised.Approve(1, Now, Today));
    }

    [Fact]
    public void CheckLinkable_OnlySentAndUnexpired()
    {
        var quote = Draft();
        Assert.Equal(Quote.NotSent, quote.CheckLinkable(Today));
        Assert.Null(quote.Send(Now, Today));
        Assert.Null(quote.CheckLinkable(Today.AddDays(30)));
        Assert.Equal(Quote.Expired, quote.CheckLinkable(Today.AddDays(31)));
        Assert.Null(quote.AddRevision(new Money(1m), Today.AddDays(30), null, Now, Today));
        Assert.Equal(Quote.NotSent, quote.CheckLinkable(Today));
        Assert.Null(quote.Abandon(Now));
        Assert.Equal(Quote.Closed, quote.CheckLinkable(Today));
    }
}
