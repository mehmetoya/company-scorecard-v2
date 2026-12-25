using Mediator;
using Scorecard.Application.Common;

namespace Scorecard.Application.Identity;

/// <summary>Spec 0010, S-4: what a link is for. The key arrives in the request body only (R-7).</summary>
[AllowAnonymousMessage]
public sealed record OpenLinkQuery(string? Key) : IQuery<Result<LinkView>>;

public sealed class OpenLinkQueryHandler(IUserLinks links) : IQueryHandler<OpenLinkQuery, Result<LinkView>>
{
    public async ValueTask<Result<LinkView>> Handle(OpenLinkQuery query, CancellationToken cancellationToken)
    {
        var view = await links.OpenAsync(query.Key ?? string.Empty, cancellationToken).ConfigureAwait(false);
        return view is null ? Result<LinkView>.Fail(UserRules.LinkInvalid) : Result<LinkView>.Ok(view);
    }
}
