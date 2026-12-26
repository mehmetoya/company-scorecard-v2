using System.Globalization;
using FluentValidation;
using Scorecard.Application.Common;
using Scorecard.Domain.Common;
using Scorecard.Domain.Organizations;
using Scorecard.Domain.Quotes;

namespace Scorecard.Application.Quotes;

public sealed record RevisionView(int Number, Money Amount, DateOnly ValidUntil, string? ScopeNote, DateTimeOffset CreatedAt, DateTimeOffset? SentAt);

/// <summary>A quote with its whole revision chain (R-5: the chain beside the list).</summary>
public sealed record QuoteDetail(
    Guid Id, string Number, string Title, Guid CustomerId, string CustomerTitle, Guid ResponsibleUserId, string ResponsibleName,
    QuoteStatus Status, LossReason? LossReason, Money? WonAmount, int? AgeDays, bool Expired, uint Version, IReadOnlyList<RevisionView> Revisions,
    QuoteJob? Job = null, ApprovalLinkView? ApprovalLink = null);

/// <summary>The customer link in force, never its key (spec 0009, S-2).</summary>
public sealed record ApprovalLinkView(string CreatedByName, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt);

/// <summary>
/// Who may see which quote (spec 0003 R-7, plan R-6) and the shared steps of every quote command:
/// load what the caller may see, refuse a stale version (R-11), apply the domain change, log it
/// (R-9), save with the version check.
/// </summary>
public static class QuoteAccess
{
    public static readonly AppError NotFound = new(ErrorKind.NotFound, "not_found", "Kayıt bulunamadı.");

    public static readonly AppError Changed = new(ErrorKind.Conflict, "quote_changed", "Teklif bu arada değişti; sayfayı yenileyip tekrar deneyin.");

    public static readonly AppError NoOrganization = new(ErrorKind.NotFound, "not_found", "Kayıt bulunamadı.");

    /// <summary>Sales sees only the quotes it is responsible for; Owner and Finance see all.</summary>
    public static Guid? VisibleTo(ITenantContext caller)
    {
        ArgumentNullException.ThrowIfNull(caller);
        return caller.Role == Role.Sales ? caller.UserId : null;
    }

    /// <summary>A rule about one input is a field error (400, S-3); a rule about the state is a conflict (409).</summary>
    public static AppError ToAppError(DomainError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return error.Field is not null && error.Code != Quote.Expired.Code
            ? new AppError(ErrorKind.Validation, "validation", "Girilen bilgiler geçersiz.", new Dictionary<string, string[]>(StringComparer.Ordinal) { [error.Field] = [error.Message] })
            : new AppError(ErrorKind.Conflict, error.Code, error.Message);
    }

    /// <summary>"1250000" → ₺1.250.000; null when the text is not a number. Whole-lira and sign are rules of their own.</summary>
    public static decimal? ParseAmount(string? text) =>
        decimal.TryParse((text ?? string.Empty).Trim(), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value) ? value : null;

    /// <summary>R-2's amount, validity and note rules, checked together so the form shows every field at once (S-3).</summary>
    public static void RevisionTerms<T>(AbstractValidator<T> validator, Func<T, string?> amount, Func<T, DateOnly?> validUntil, Func<T, string?> scopeNote, ICurrentOrganization organization, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(validator);
        Amount(validator, amount);
        validator.RuleFor(c => validUntil(c)).Cascade(CascadeMode.Stop)
            .NotNull().WithMessage("Geçerlilik tarihi girin.")
            .MustAsync(async (d, ct) => d >= (await organization.NowAsync(clock, ct).ConfigureAwait(false))?.Today)
            .WithMessage("Geçerlilik tarihi bugünden önce olamaz.")
            .OverridePropertyName("validUntil");
        ScopeNote(validator, scopeNote);
    }

    public static void Amount<T>(AbstractValidator<T> validator, Func<T, string?> amount)
    {
        ArgumentNullException.ThrowIfNull(validator);
        validator.RuleFor(c => amount(c)).Cascade(CascadeMode.Stop)
            .Must(a => !string.IsNullOrWhiteSpace(a)).WithMessage("Tutar girin.")
            .Must(a => ParseAmount(a) is not null).WithMessage("Tutar sayı olmalı.")
            .Must(a => ParseAmount(a) > 0m).WithMessage("Tutar 0'dan büyük olmalı.")
            .Must(a => ParseAmount(a) is { } v && v == decimal.Truncate(v)).WithMessage("Tutar kuruşsuz, tam lira olmalı.")
            .Must(a => ParseAmount(a) < 1_000_000_000_000m).WithMessage("Tutar çok büyük.")
            .OverridePropertyName("amount");
    }

    public static void ScopeNote<T>(AbstractValidator<T> validator, Func<T, string?> scopeNote)
    {
        ArgumentNullException.ThrowIfNull(validator);
        validator.RuleFor(c => scopeNote(c)).MaximumLength(Quote.ScopeNoteMaxLength).WithMessage("Kapsam notu en çok 2000 karakter olabilir.").OverridePropertyName("scopeNote");
        TypedText.Lines(validator, scopeNote, "scopeNote", "Kapsam notu");
    }

    public static void Title<T>(AbstractValidator<T> validator, Func<T, string?> title)
    {
        ArgumentNullException.ThrowIfNull(validator);
        validator.RuleFor(c => title(c)).Cascade(CascadeMode.Stop)
            .Must(t => !string.IsNullOrWhiteSpace(t)).WithMessage("Başlık girin.")
            .Must(t => t!.Trim().Length <= Quote.TitleMaxLength).WithMessage("Başlık en çok 200 karakter olabilir.")
            .OverridePropertyName("title");
        TypedText.OneLine(validator, title, "title", "Başlık");
    }

    public static void Version<T>(AbstractValidator<T> validator, Func<T, uint?> version)
    {
        ArgumentNullException.ThrowIfNull(validator);
        validator.RuleFor(c => version(c)).NotNull().WithMessage("Teklif sürümü eksik; sayfayı yenileyin.").OverridePropertyName("version");
    }

    public static async Task<QuoteDetail> DetailAsync(Quote quote, IQuoteStore store, IQuoteUsers users, OrganizationNow now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(quote);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(users);
        ArgumentNullException.ThrowIfNull(now);
        var customer = await store.CustomerTitleAsync(quote.CustomerId, cancellationToken).ConfigureAwait(false) ?? string.Empty;
        var link = await store.ActiveLinkAsync(quote.Id, now.Instant, cancellationToken).ConfigureAwait(false);
        Guid[] people = link is null ? [quote.ResponsibleUserId] : [quote.ResponsibleUserId, link.CreatedByUserId];
        var names = await users.NamesAsync([.. people.Distinct()], cancellationToken).ConfigureAwait(false);
        return new QuoteDetail(
            quote.Id,
            quote.Number,
            quote.Title,
            quote.CustomerId,
            customer,
            quote.ResponsibleUserId,
            names.GetValueOrDefault(quote.ResponsibleUserId, string.Empty),
            quote.Status,
            quote.LossReason,
            quote.WonAmount,
            quote.AgeInDays(now.Today, now.TimeZone),
            quote.IsExpired(now.Today),
            quote.Version,
            [.. quote.Revisions.OrderBy(r => r.Number).Select(r => new RevisionView(r.Number, r.Amount, r.ValidUntil, r.ScopeNote, r.CreatedAt, r.SentAt))],
            quote.Status == QuoteStatus.Won ? await store.JobOfAsync(quote.Id, cancellationToken).ConfigureAwait(false) : null,
            link is null ? null : new ApprovalLinkView(names.GetValueOrDefault(link.CreatedByUserId, string.Empty), link.CreatedAt, link.ExpiresAt));
    }

    /// <summary>
    /// One quote command: find (visibility as for reading), check the version, change, log, save.
    /// <paramref name="describe"/> gives the value the event records before and after the change.
    /// </summary>
    public static async Task<Result<QuoteDetail>> ChangeAsync(
        QuoteCommandContext context,
        Guid id,
        uint version,
        Func<Quote, OrganizationNow, DomainError?> change,
        string? eventType,
        Func<Quote, string?> describe,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(change);
        ArgumentNullException.ThrowIfNull(describe);
        var now = await context.Organization.NowAsync(context.Clock, cancellationToken).ConfigureAwait(false);
        if (now is null)
        {
            return Result<QuoteDetail>.Fail(NoOrganization);
        }

        var quote = await context.Store.FindAsync(id, VisibleTo(context.Caller), cancellationToken).ConfigureAwait(false);
        if (quote is null)
        {
            return Result<QuoteDetail>.Fail(NotFound);
        }

        if (quote.Version != version)
        {
            return Result<QuoteDetail>.Fail(Changed);
        }

        var before = describe(quote);
        var error = change(quote, now);
        if (error is not null)
        {
            return Result<QuoteDetail>.Fail(ToAppError(error));
        }

        if (context.BeforeSave is not null && await context.BeforeSave(quote, now, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return Result<QuoteDetail>.Fail(refused);
        }

        if (eventType is not null)
        {
            context.Store.Add(new EventLogEntry(Guid.CreateVersion7(now.Instant), quote.TenantId, "Quote", quote.Id, eventType, before, describe(quote), context.Caller.UserId, now.Instant));
        }

        if (!await context.Store.SaveAsync(quote, version, cancellationToken).ConfigureAwait(false))
        {
            return Result<QuoteDetail>.Fail(Changed);
        }

        return Result<QuoteDetail>.Ok(await DetailAsync(quote, context.Store, context.Users, now, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>The status as the event log records it, with the current revision: "Sent R1".</summary>
    public static string StatusAndRevision(Quote quote)
    {
        ArgumentNullException.ThrowIfNull(quote);
        return string.Create(CultureInfo.InvariantCulture, $"{quote.Status} R{quote.Current.Number}");
    }
}

/// <summary>What every quote command needs; built by each handler from its injected services.</summary>
public sealed record QuoteCommandContext(IQuoteStore Store, IQuoteUsers Users, ITenantContext Caller, ICurrentOrganization Organization, TimeProvider Clock)
{
    /// <summary>Adds what must be saved together with the changed quote (spec 0005: a won quote's job), or refuses the change.</summary>
    public Func<Quote, OrganizationNow, CancellationToken, Task<AppError?>>? BeforeSave { get; init; }
}
