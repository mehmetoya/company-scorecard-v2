using FluentValidation;
using Mediator;
using Scorecard.Application.Common;
using Scorecard.Domain.Common;
using Scorecard.Domain.Organizations;
using Scorecard.Domain.Quotes;

namespace Scorecard.Application.Quotes;

public sealed record QuoteRow(
    Guid Id, string Number, int Revision, string Title, Guid CustomerId, string CustomerTitle, Guid ResponsibleUserId, string ResponsibleName,
    Money Amount, QuoteStatus Status, LossReason? LossReason, int? AgeDays, bool Expired, uint Version);

public sealed record PipelineSummary(int OpenCount, Money OpenTotal);

public sealed record Responsible(Guid Id, string Name);

/// <summary>S-1: the header and the win rate (spec 0004 R-2) cover every quote the caller may see, whatever the filters.</summary>
public sealed record Pipeline(PipelineSummary Summary, WinRate WinRate, IReadOnlyList<QuoteRow> Items, IReadOnlyList<Responsible> Responsibles);

/// <summary>R-5 Teklif Hattı; never cached (docs/architecture.md): every load reads the database.</summary>
[AllowRoles(Role.Owner, Role.Sales, Role.Finance)]
public sealed record ListQuotesQuery(StatusFilter Status, Guid? Responsible, string? Search) : IQuery<Result<Pipeline>>;

public sealed class ListQuotesQueryValidator : AbstractValidator<ListQuotesQuery>
{
    public ListQuotesQueryValidator()
    {
        RuleFor(q => q.Status).IsInEnum();
        RuleFor(q => q.Search).MaximumLength(200);
        TypedText.OneLine(this, q => q.Search, "q", "Arama");
    }
}

public sealed class ListQuotesQueryHandler(IQuoteStore store, IQuoteUsers users, ITenantContext caller, ICurrentOrganization organization, TimeProvider clock)
    : IQueryHandler<ListQuotesQuery, Result<Pipeline>>
{
    public async ValueTask<Result<Pipeline>> Handle(ListQuotesQuery query, CancellationToken cancellationToken)
    {
        var now = await organization.NowAsync(clock, cancellationToken).ConfigureAwait(false);
        if (now is null)
        {
            return Result<Pipeline>.Fail(QuoteAccess.NoOrganization);
        }

        var visibleTo = QuoteAccess.VisibleTo(caller);
        var items = await store.ListAsync(visibleTo, new QuoteFilter(query.Status, query.Responsible, query.Search), cancellationToken).ConfigureAwait(false);
        var open = await store.OpenAmountsAsync(visibleTo, cancellationToken).ConfigureAwait(false);
        var closed = await store.ClosedSinceAsync(visibleTo, WinRate.EarliestClosing(now.Today), cancellationToken).ConfigureAwait(false);
        var responsibleIds = await store.ResponsibleIdsAsync(visibleTo, cancellationToken).ConfigureAwait(false);
        var names = await users.NamesAsync([.. responsibleIds.Union(items.Select(i => i.ResponsibleUserId))], cancellationToken).ConfigureAwait(false);

        var rows = items
            .Select(i => new QuoteRow(
                i.Id,
                i.Number,
                i.Revision,
                i.Title,
                i.CustomerId,
                i.CustomerTitle,
                i.ResponsibleUserId,
                names.GetValueOrDefault(i.ResponsibleUserId, string.Empty),
                i.Amount,
                i.Status,
                i.LossReason,
                Quote.AgeInDays(i.Status, i.CreatedAt, i.FirstSentAt, now.Today, now.TimeZone),
                Quote.IsExpired(i.Status, i.ValidUntil, now.Today),
                i.Version))
            .ToList();
        var responsibles = responsibleIds
            .Select(id => new Responsible(id, names.GetValueOrDefault(id, string.Empty)))
            .OrderBy(r => r.Name, StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("tr-TR"), false))
            .ToList();

        return Result<Pipeline>.Ok(new Pipeline(new PipelineSummary(open.Count, Money.Sum(open)), WinRate.Of(closed, now.Today, now.TimeZone), rows, responsibles));
    }
}
