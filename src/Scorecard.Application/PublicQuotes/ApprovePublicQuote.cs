using System.Globalization;
using FluentValidation;
using Mediator;
using Scorecard.Application.Common;
using Scorecard.Domain.Common;
using Scorecard.Domain.Quotes;

namespace Scorecard.Application.PublicQuotes;

/// <summary>
/// R-3, R-4: the customer confirms the order for the revision they were shown. The won quote, the
/// approval record, the job with its default plan and the events are saved together or not at all.
/// </summary>
[AllowAnonymousMessage]
public sealed record ApprovePublicQuoteCommand(QuoteLinkKey? Key, int? Revision, string? Name, string IpAddress) : ICommand<Result<PublicQuoteView>>;

public sealed class ApprovePublicQuoteCommandValidator : AbstractValidator<ApprovePublicQuoteCommand>
{
    public ApprovePublicQuoteCommandValidator()
    {
        RuleFor(c => c.Revision).NotNull().WithMessage("Revizyon eksik; sayfayı yenileyin.").OverridePropertyName("revision");
        RuleFor(c => c.Name).Cascade(CascadeMode.Stop)
            .Must(n => !string.IsNullOrWhiteSpace(n)).WithMessage("Ad soyad girin.")
            .Must(n => n!.Trim().Length <= QuoteApproval.NameMaxLength).WithMessage("Ad soyad en çok 200 karakter olabilir.")
            .Must(n => IsPrintable(n!.Trim())).WithMessage("Ad soyad geçersiz karakter içeriyor.")
            .OverridePropertyName("name");
    }

    /// <summary>
    /// The approval record can never be corrected, so a name that breaks a line, a screen or the database
    /// is refused first. The same characters as in the sign-in's e-mail (spec 0011).
    /// </summary>
    private static bool IsPrintable(string name) => !name.Any(c => char.IsControl(c) || c == '\uFFFE');
}

public sealed class ApprovePublicQuoteCommandHandler(IPublicQuoteStore store, IPublicQuoteLimits limits, ICurrentOrganization organization, IWonQuoteJobs jobs, TimeProvider clock)
    : ICommandHandler<ApprovePublicQuoteCommand, Result<PublicQuoteView>>
{
    public async ValueTask<Result<PublicQuoteView>> Handle(ApprovePublicQuoteCommand command, CancellationToken cancellationToken)
    {
        var link = command.Key is null ? null : await store.FindLinkAsync(command.Key, clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        if (link is null)
        {
            return Result<PublicQuoteView>.Fail(PublicQuoteView.LinkInvalid);
        }

        if ((limits.TakeRequest(link.Id) ?? limits.TakeApproval(link.Id)) is { } wait)
        {
            return Result<PublicQuoteView>.Fail(PublicQuoteView.LimitReached(wait));
        }

        var owner = await organization.GetAsync(cancellationToken).ConfigureAwait(false) ?? throw new InvalidOperationException("A link belongs to an organization.");
        var now = OrganizationNow.Of(clock, owner.TimeZone);
        var quote = await store.QuoteAsync(link.QuoteId, cancellationToken).ConfigureAwait(false);
        var before = Describe(quote);
        if (quote.Approve(command.Revision!.Value, now.Instant, now.Today) is { } refused)
        {
            return Conflict(refused);
        }

        if (await jobs.AddAsync(quote, null, EventLogEntry.PublicActor, now, cancellationToken).ConfigureAwait(false) is not null)
        {
            // The default plan of a sent quote is always valid; its reason is not the customer's business.
            throw new InvalidOperationException("The job of an approved quote could not be opened.");
        }

        link.MarkUsed(now.Instant);
        var approval = new QuoteApproval(Guid.CreateVersion7(now.Instant), quote, link.Id, command.Name!, command.IpAddress, now.Instant);
        store.Add(approval);
        store.Add(new EventLogEntry(
            Guid.CreateVersion7(now.Instant), quote.TenantId, "Quote", quote.Id, "quote.approved", before,
            string.Create(CultureInfo.InvariantCulture, $"{Describe(quote)} {quote.WonAmount}"), EventLogEntry.PublicActor, now.Instant, command.IpAddress));
        return await store.SaveAsync(cancellationToken).ConfigureAwait(false)
            ? Result<PublicQuoteView>.Ok(PublicQuoteView.Of(owner.Name, quote, link, approval, now.Today))
            : Conflict(Quote.RevisionChanged);
    }

    private static Result<PublicQuoteView> Conflict(DomainError error) => Result<PublicQuoteView>.Fail(new AppError(ErrorKind.Conflict, error.Code, error.Message));

    /// <summary>As the internal quote events read: "Sent R1".</summary>
    private static string Describe(Quote quote) => string.Create(CultureInfo.InvariantCulture, $"{quote.Status} R{quote.Current.Number}");
}
