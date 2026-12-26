using Scorecard.Domain.Common;

namespace Scorecard.Domain.Quotes;

/// <summary>
/// A numbered, versioned quote and its state machine (BR-1…BR-3, spec 0003 R-1…R-4). Every change
/// goes through a method that checks the current status; a closed quote (won, lost, abandoned)
/// refuses everything. Each method returns null on success or the broken rule.
/// </summary>
public sealed class Quote : ITenantOwned
{
    public const int TitleMaxLength = 200;
    public const int ScopeNoteMaxLength = 2000;

    public static readonly DomainError Closed = new("quote_closed", "Sonuçlanmış teklif değiştirilemez.");
    public static readonly DomainError RevisionOpen = new("revision_open", "Açık revizyon gönderilmeden yeni revizyon açılamaz.");
    public static readonly DomainError NotSent = new("quote_not_sent", "Bu işlem yalnız gönderilmiş teklifte yapılabilir.");
    public static readonly DomainError NotDraft = new("quote_not_draft", "Gönderilmiş teklif yalnız yeni revizyonla değişir.");
    public static readonly DomainError NoOpenRevision = new("no_open_revision", "Düzenlenecek açık revizyon yok.");
    public static readonly DomainError NothingToSend = new("nothing_to_send", "Gönderilecek yeni sürüm yok.");
    public static readonly DomainError Expired = new("quote_expired", "Geçerlilik tarihi geçmiş; önce tarihi düzenleyin ya da yeni revizyon açın.", "validUntil");
    public static readonly DomainError DraftCannotBeWonOrLost = new("quote_not_sent", "Taslak teklif yalnız vazgeçildi olarak kapanır.");
    public static readonly DomainError LossReasonRequired = new("loss_reason_required", "Kayıp nedeni seçin.", "lossReason");


    // Spec 0009: what the customer's page may be told.
    public static readonly DomainError RevisionChanged = new("quote_changed", "Teklif bu arada güncellendi; güncel hâlini inceleyin.");
    public static readonly DomainError NotApprovable = new("approval_closed", "Bu teklif şu anda onaylanamaz.");

    private readonly List<QuoteRevision> revisions = [];

    private Quote()
    {
        Number = string.Empty;
        Title = string.Empty;
        SearchText = string.Empty;
    }

    private Quote(Guid id, Guid tenantId, QuoteNumber number, Guid customerId, string title, Guid responsibleUserId, DateTimeOffset now)
    {
        Id = id;
        TenantId = tenantId;
        Number = number.ToString();
        Year = number.Year;
        Sequence = number.Sequence;
        CustomerId = customerId;
        Title = title;
        SearchText = TurkishText.Fold(Number + " " + title);
        ResponsibleUserId = responsibleUserId;
        Status = QuoteStatus.Draft;
        CreatedAt = now;
        UpdatedAt = now;
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    /// <summary>"TKF-2026-001"; never reused, kept when the quote is abandoned (BR-11).</summary>
    public string Number { get; private set; }

    public int Year { get; private set; }

    public int Sequence { get; private set; }

    public Guid CustomerId { get; private set; }

    public string Title { get; private set; }

    /// <summary>Number and title, folded by Turkish rules (R-5 search).</summary>
    public string SearchText { get; private set; }

    public Guid ResponsibleUserId { get; private set; }

    public QuoteStatus Status { get; private set; }

    public LossReason? LossReason { get; private set; }

    /// <summary>Set when won: the last revision's amount (R-4).</summary>
    public Money? WonAmount { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? FirstSentAt { get; private set; }

    public DateTimeOffset? ClosedAt { get; private set; }

    /// <summary>Changes with every change of the quote, so the row is always rewritten (R-11).</summary>
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>The import row the quote came from (spec 0012, R-4); null for a quote opened by hand.</summary>
    public string? ImportKey { get; private set; }

    /// <summary>The row version the database keeps (PostgreSQL xmin); a stale one is refused (R-11).</summary>
    public uint Version { get; private set; }

    public IReadOnlyList<QuoteRevision> Revisions => revisions;

    public QuoteRevision Current => revisions.MaxBy(r => r.Number) ?? throw new InvalidOperationException("A quote always has R0.");

    /// <summary>The newest revision the customer has received; an open revision is never shown to them (spec 0009, R-5).</summary>
    public QuoteRevision? LastSent => revisions.Where(r => r.IsSent).MaxBy(r => r.Number);

    public bool IsOpen => Status.IsOpen();

    /// <summary>R-2: whole lira above zero; title 1–200; note up to 2000; valid until today or later.</summary>
    public static DomainError? CheckTerms(string title, Money amount, DateOnly validUntil, string? scopeNote, DateOnly today) =>
        CheckTitle(title) ?? CheckRevisionTerms(amount, validUntil, scopeNote, today);

    public static DomainError? CheckTitle(string title)
    {
        var trimmed = (title ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            return new DomainError("title_required", "Başlık girin.", "title");
        }

        return trimmed.Length > TitleMaxLength ? new DomainError("title_too_long", "Başlık en çok 200 karakter olabilir.", "title") : null;
    }

    public static DomainError? CheckRevisionTerms(Money amount, DateOnly validUntil, string? scopeNote, DateOnly today)
    {
        if (amount <= Money.Zero)
        {
            return new DomainError("amount_not_positive", "Tutar 0'dan büyük olmalı.", "amount");
        }

        if (amount.Amount != decimal.Truncate(amount.Amount))
        {
            return new DomainError("amount_has_cents", "Tutar kuruşsuz, tam lira olmalı.", "amount");
        }

        if (scopeNote is not null && scopeNote.Length > ScopeNoteMaxLength)
        {
            return new DomainError("note_too_long", "Kapsam notu en çok 2000 karakter olabilir.", "scopeNote");
        }

        return validUntil < today ? new DomainError("valid_until_past", "Geçerlilik tarihi bugünden önce olamaz.", "validUntil") : null;
    }

    /// <summary>R-1: a new quote is a draft with R0, numbered at once, owned by whoever opens it.</summary>
    public static (Quote? Quote, DomainError? Error) Open(
        Guid id, Guid tenantId, QuoteNumber number, Guid customerId, string title, Money amount, DateOnly validUntil, string? scopeNote, Guid responsibleUserId, DateTimeOffset now, DateOnly today)
    {
        var error = CheckTerms(title, amount, validUntil, scopeNote, today);
        if (error is not null)
        {
            return (null, error);
        }

        var quote = new Quote(id, tenantId, number, customerId, title.Trim(), responsibleUserId, now);
        quote.revisions.Add(new QuoteRevision(Guid.CreateVersion7(now), tenantId, id, 0, amount, validUntil, Note(scopeNote), now));
        return (quote, null);
    }

    /// <summary>
    /// Spec 0012, R-8: the dates of a quote taken over from Excel. A draft follows the usual rule; one that was
    /// sent may have expired meanwhile, but was valid on the day it was sent.
    /// </summary>
    public static DomainError? CheckImportedDates(DateOnly validUntil, DateOnly? sentOn, DateOnly today)
    {
        if (sentOn is not { } sent)
        {
            return validUntil < today ? new DomainError("valid_until_past", "Gönderilmemiş teklifin geçerlilik tarihi bugünden önce olamaz.", "validUntil") : null;
        }

        if (sent > today)
        {
            return new DomainError("sent_in_future", "Gönderim tarihi bugünden sonra olamaz.", "sentOn");
        }

        return validUntil < sent ? new DomainError("valid_until_before_sent", "Geçerlilik tarihi gönderim tarihinden önce olamaz.", "validUntil") : null;
    }

    /// <summary>
    /// Spec 0012, R-8: an open quote from Excel, a draft or already sent. It is opened, and numbered, now;
    /// only its sending lies in the past.
    /// </summary>
    /// <param name="sentAt">The moment of <paramref name="sentOn"/> in the organization's time zone, at most <paramref name="now"/>.</param>
    public static (Quote? Quote, DomainError? Error) Import(
        Guid id, Guid tenantId, QuoteNumber number, Guid customerId, string title, Money amount, DateOnly validUntil, string? scopeNote, Guid responsibleUserId,
        DateOnly? sentOn, DateTimeOffset? sentAt, string importKey, DateTimeOffset now, DateOnly today)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(importKey);
        if (sentOn is null != sentAt is null || sentAt > now)
        {
            throw new ArgumentException("The day and the moment of sending go together, and not into the future.", nameof(sentAt));
        }

        // The amount, title and note rules are the form's; the validity has its own above.
        var error = CheckTerms(title, amount, today, scopeNote, today) ?? CheckImportedDates(validUntil, sentOn, today);
        if (error is not null)
        {
            return (null, error);
        }

        var quote = new Quote(id, tenantId, number, customerId, title.Trim(), responsibleUserId, now) { ImportKey = importKey };
        var first = new QuoteRevision(Guid.CreateVersion7(now), tenantId, id, 0, amount, validUntil, Note(scopeNote), now);
        quote.revisions.Add(first);
        if (sentAt is { } sent)
        {
            first.MarkSent(sent);
            quote.FirstSentAt = sent;
            quote.Status = QuoteStatus.Sent;
        }

        return (quote, null);
    }

    /// <summary>R-3: a draft's R0 has not reached the customer, so it is edited in place.</summary>
    public DomainError? EditDraft(Guid customerId, string title, Money amount, DateOnly validUntil, string? scopeNote, DateTimeOffset now, DateOnly today)
    {
        if (!IsOpen)
        {
            return Closed;
        }

        if (Status != QuoteStatus.Draft)
        {
            return NotDraft;
        }

        var error = CheckTerms(title, amount, validUntil, scopeNote, today);
        if (error is not null)
        {
            return error;
        }

        CustomerId = customerId;
        Title = title.Trim();
        SearchText = TurkishText.Fold(Number + " " + Title);
        Current.Edit(amount, validUntil, Note(scopeNote));
        UpdatedAt = now;
        return null;
    }

    /// <summary>R-3: the draft or the open revision goes to the customer; an expired one does not.</summary>
    public DomainError? Send(DateTimeOffset now, DateOnly today)
    {
        if (!IsOpen)
        {
            return Closed;
        }

        if (Status == QuoteStatus.Sent)
        {
            return NothingToSend;
        }

        var current = Current;
        if (current.ValidUntil < today)
        {
            return Expired;
        }

        current.MarkSent(now);
        FirstSentAt ??= now;
        Status = QuoteStatus.Sent;
        UpdatedAt = now;
        return null;
    }

    /// <summary>R-3: after sending, a change is a new revision; one open revision at a time.</summary>
    public DomainError? AddRevision(Money amount, DateOnly validUntil, string? scopeNote, DateTimeOffset now, DateOnly today)
    {
        var state = Status switch
        {
            QuoteStatus.Sent => null,
            QuoteStatus.InRevision => RevisionOpen,
            QuoteStatus.Draft => NotSent,
            _ => Closed,
        };
        if (state is not null)
        {
            return state;
        }

        var error = CheckRevisionTerms(amount, validUntil, scopeNote, today);
        if (error is not null)
        {
            return error;
        }

        revisions.Add(new QuoteRevision(Guid.CreateVersion7(now), TenantId, Id, Current.Number + 1, amount, validUntil, Note(scopeNote), now));
        Status = QuoteStatus.InRevision;
        UpdatedAt = now;
        return null;
    }

    /// <summary>R-3: the open revision is edited until it is sent.</summary>
    public DomainError? EditOpenRevision(Money amount, DateOnly validUntil, string? scopeNote, DateTimeOffset now, DateOnly today)
    {
        if (!IsOpen)
        {
            return Closed;
        }

        if (Status != QuoteStatus.InRevision)
        {
            return NoOpenRevision;
        }

        var error = CheckRevisionTerms(amount, validUntil, scopeNote, today);
        if (error is not null)
        {
            return error;
        }

        Current.Edit(amount, validUntil, Note(scopeNote));
        UpdatedAt = now;
        return null;
    }

    /// <summary>R-4: won from sent or in revision; the won amount is the last revision's amount.</summary>
    public DomainError? Win(DateTimeOffset now)
    {
        var error = CloseableAsOutcome();
        if (error is not null)
        {
            return error;
        }

        WonAmount = Current.Amount;
        return Close(QuoteStatus.Won, now);
    }

    /// <summary>Spec 0009, R-1: a customer link is made for a quote that is sent and still valid.</summary>
    public DomainError? CheckLinkable(DateOnly today)
    {
        if (!IsOpen)
        {
            return Closed;
        }

        if (Status != QuoteStatus.Sent)
        {
            return NotSent;
        }

        return IsExpired(today) ? Expired : null;
    }

    /// <summary>
    /// Spec 0009, R-3 and R-5: the customer accepts exactly the revision they were shown. Unlike
    /// <see cref="Win"/>, only a sent, unexpired quote can be won this way.
    /// </summary>
    public DomainError? Approve(int seenRevision, DateTimeOffset now, DateOnly today)
    {
        if (Status != QuoteStatus.Sent)
        {
            return NotApprovable;
        }

        if (Current.Number != seenRevision)
        {
            return RevisionChanged;
        }

        return IsExpired(today) ? NotApprovable : Win(now);
    }

    /// <summary>R-4, BR-3: lost from sent or in revision, only with a reason.</summary>
    public DomainError? Lose(LossReason? reason, DateTimeOffset now)
    {
        var error = CloseableAsOutcome();
        if (error is not null)
        {
            return error;
        }

        if (reason is null || !Enum.IsDefined(reason.Value))
        {
            return LossReasonRequired;
        }

        LossReason = reason;
        return Close(QuoteStatus.Lost, now);
    }

    /// <summary>R-4: any open quote, a draft included, may be abandoned; it keeps its number.</summary>
    public DomainError? Abandon(DateTimeOffset now) => IsOpen ? Close(QuoteStatus.Abandoned, now) : Closed;

    /// <summary>R-7: only an open quote changes hands (a closed one does not change at all).</summary>
    public DomainError? Assign(Guid responsibleUserId, DateTimeOffset now)
    {
        if (!IsOpen)
        {
            return Closed;
        }

        ResponsibleUserId = responsibleUserId;
        UpdatedAt = now;
        return null;
    }

    /// <summary>
    /// R-5: whole days in the organization's time zone since the first send (a draft: since it was
    /// opened); null once the quote is closed.
    /// </summary>
    public int? AgeInDays(DateOnly today, TimeZoneInfo organizationTimeZone) =>
        AgeInDays(Status, CreatedAt, FirstSentAt, today, organizationTimeZone);

    public static int? AgeInDays(QuoteStatus status, DateTimeOffset createdAt, DateTimeOffset? firstSentAt, DateOnly today, TimeZoneInfo organizationTimeZone)
    {
        if (!status.IsOpen())
        {
            return null;
        }

        var start = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(firstSentAt ?? createdAt, organizationTimeZone).DateTime);
        return today.DayNumber - start.DayNumber;
    }

    /// <summary>R-5: an open quote past its validity date is flagged; its status does not change.</summary>
    public bool IsExpired(DateOnly today) => IsExpired(Status, Current.ValidUntil, today);

    public static bool IsExpired(QuoteStatus status, DateOnly validUntil, DateOnly today) => status.IsOpen() && validUntil < today;

    private DomainError? CloseableAsOutcome() => Status switch
    {
        QuoteStatus.Sent or QuoteStatus.InRevision => null,
        QuoteStatus.Draft => DraftCannotBeWonOrLost,
        _ => Closed,
    };

    private DomainError? Close(QuoteStatus outcome, DateTimeOffset now)
    {
        Status = outcome;
        ClosedAt = now;
        UpdatedAt = now;
        return null;
    }

    private static string? Note(string? scopeNote) => string.IsNullOrWhiteSpace(scopeNote) ? null : scopeNote.Trim();
}
