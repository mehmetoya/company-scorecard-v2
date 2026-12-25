using Mediator;
using Scorecard.Application.Common;
using Scorecard.Domain.Organizations;

namespace Scorecard.Application.Identity;

/// <summary>Spec 0010, R-2: a new invitation link; the previous one stops working.</summary>
[AllowRoles(Role.Owner)]
public sealed record RenewInvitationCommand(Guid Id) : ICommand<Result<UserLinkResult>>;

public sealed class RenewInvitationCommandHandler(IUserAccounts users) : ICommandHandler<RenewInvitationCommand, Result<UserLinkResult>>
{
    public async ValueTask<Result<UserLinkResult>> Handle(RenewInvitationCommand command, CancellationToken cancellationToken) =>
        UserRules.ToLink(await users.ChangeAsync(command.Id, (user, _) => UserRules.RenewInvitation(user), cancellationToken).ConfigureAwait(false));
}
