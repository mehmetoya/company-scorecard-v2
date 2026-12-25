using Mediator;
using Scorecard.Application.Common;
using Scorecard.Domain.Organizations;

namespace Scorecard.Application.Identity;

/// <summary>Spec 0010, R-1: only the Owner sees the organization's users.</summary>
[AllowRoles(Role.Owner)]
public sealed record ListUsersQuery : IQuery<Result<IReadOnlyList<UserAccount>>>;

public sealed class ListUsersQueryHandler(IUserAccounts users) : IQueryHandler<ListUsersQuery, Result<IReadOnlyList<UserAccount>>>
{
    public async ValueTask<Result<IReadOnlyList<UserAccount>>> Handle(ListUsersQuery query, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<UserAccount>>.Ok(await users.ListAsync(cancellationToken).ConfigureAwait(false));
}
