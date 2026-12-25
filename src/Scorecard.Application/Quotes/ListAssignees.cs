using System.Globalization;
using Mediator;
using Scorecard.Application.Common;
using Scorecard.Domain.Organizations;

namespace Scorecard.Application.Quotes;

/// <summary>Someone a quote may be handed to. Id, name and role only: no e-mail leaves the server.</summary>
public sealed record Assignee(Guid Id, string Name, Role Role);

/// <summary>Spec 0004 R-4: the organization's Owner and Sales users; only the Owner, who hands quotes over, may list them.</summary>
[AllowRoles(Role.Owner)]
public sealed record ListAssigneesQuery : IQuery<Result<IReadOnlyList<Assignee>>>;

public sealed class ListAssigneesQueryHandler(IQuoteUsers users) : IQueryHandler<ListAssigneesQuery, Result<IReadOnlyList<Assignee>>>
{
    private static readonly StringComparer TurkishOrder = StringComparer.Create(CultureInfo.GetCultureInfo("tr-TR"), false);

    public async ValueTask<Result<IReadOnlyList<Assignee>>> Handle(ListAssigneesQuery query, CancellationToken cancellationToken)
    {
        var assignees = await users.AssignableAsync(cancellationToken).ConfigureAwait(false);
        return Result<IReadOnlyList<Assignee>>.Ok([.. assignees.OrderBy(a => a.Name, TurkishOrder)]);
    }
}
