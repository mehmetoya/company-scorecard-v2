using Mediator;
using Scorecard.Application.Common;
using Scorecard.Domain.Organizations;

namespace Scorecard.Application.Identity;

/// <summary>B-33: takes a waiting invitation back. Its link stops working and its e-mail may be invited again, by any organization.</summary>
[AllowRoles(Role.Owner)]
public sealed record CancelInvitationCommand(Guid Id) : ICommand<Result<UserAccount>>;

public sealed class CancelInvitationCommandHandler(IUserAccounts users) : ICommandHandler<CancelInvitationCommand, Result<UserAccount>>
{
    public async ValueTask<Result<UserAccount>> Handle(CancelInvitationCommand command, CancellationToken cancellationToken) =>
        UserRules.ToUser(await users.ChangeAsync(command.Id, (user, _) => UserRules.CancelInvitation(user), cancellationToken).ConfigureAwait(false));
}
